#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Data;
using ARFurniture.Experiment;
using ARFurniture.Geometry;
using ARFurniture.Placement;
using ARFurniture.Tracking;

namespace ARFurniture.Editor
{
    /// <summary>
    /// Bo Unit Test C# (Unity Test Framework - EditMode) kiem thu truc tiep chinh ma C# chay trong app:
    /// OBBSATCollision (15 truc + MTV), FloorBoundaryChecker (phong chu L + tim tuong),
    /// RoomModelBuilder (B_room + trung vi y + vung cam + lan di + JSON),
    /// ConstraintPlacementSolver (Omega vs E, Mode B chan, Mode C PBD/MTV & hut sat tuong),
    /// va ExperimentMetricsLogger (FPS dieu hoa frameCount/dt & 1% low).
    /// </summary>
    [TestFixture]
    public class ARFurnitureEditModeTests
    {
        private static readonly Vector2[] RectRoom4x5 =
        {
            new Vector2(-2.0f, -2.5f),
            new Vector2( 2.0f, -2.5f),
            new Vector2( 2.0f,  2.5f),
            new Vector2(-2.0f,  2.5f)
        };

        private static readonly Vector2[] LShapeRoom =
        {
            new Vector2(-2.5f, -2.5f),
            new Vector2( 2.5f, -2.5f),
            new Vector2( 2.5f,  0.2f),
            new Vector2( 0.0f,  0.2f),
            new Vector2( 0.0f,  2.5f),
            new Vector2(-2.5f,  2.5f)
        };

        [Test]
        public void OBBSAT_OverlapAndHorizontalMTV_SeparatesCleanly()
        {
            Vector3 lc = new Vector3(0f, 0.45f, 0f);
            Vector3 he = new Vector3(0.60f, 0.45f, 0.40f);

            WorldOBB a = OBBTransformHelper.FromPose(Vector3.zero, Quaternion.Euler(0f, 45f, 0f), lc, he);
            WorldOBB b = OBBTransformHelper.FromPose(new Vector3(0.75f, 0f, 0.15f), Quaternion.Euler(0f, 15f, 0f), lc, he);

            SATCollisionResult res = OBBSATCollision.TestOBB(a, b, 0f);
            Assert.IsTrue(res.IsColliding, "Hai OBB xoay chong len nhau phai bao va cham");
            Assert.Greater(res.MinPenetration, 0f);

            Vector3 mtv = OBBSATCollision.GetHorizontalMTV(a, b, 0.02f);
            WorldOBB aPushed = OBBTransformHelper.FromPose(mtv, Quaternion.Euler(0f, 45f, 0f), lc, he);
            SATCollisionResult after = OBBSATCollision.TestOBB(aPushed, b, 0f);
            Assert.IsFalse(after.IsColliding, "Sau khi day theo MTV ngang, 2 OBB phai het va cham");
        }

        [Test]
        public void OBBSAT_ParallelRotatedBars_NoFalsePositive()
        {
            Vector3 lc = new Vector3(0f, 0.30f, 0f);
            Vector3 he = new Vector3(1.20f, 0.30f, 0.20f);
            WorldOBB bar1 = OBBTransformHelper.FromPose(Vector3.zero, Quaternion.Euler(0f, 45f, 0f), lc, he);
            WorldOBB bar2 = OBBTransformHelper.FromPose(new Vector3(0.55f, 0f, 0.55f), Quaternion.Euler(0f, 45f, 0f), lc, he);

            SATCollisionResult res = OBBSATCollision.TestOBB(bar1, bar2, 0f);
            Assert.IsFalse(res.IsColliding, "OBB-SAT 15 truc khong bao va cham gia voi 2 thanh xoay 45 do song song");
        }

        [Test]
        public void FloorBoundary_ConcaveLRoom_AndNearestWallNormal()
        {
            Assert.IsTrue(FloorBoundaryChecker.PointInPolygon(new Vector2(-1.2f, 1.2f), LShapeRoom));
            Assert.IsFalse(FloorBoundaryChecker.PointInPolygon(new Vector2(1.2f, 1.5f), LShapeRoom));

            WorldOBB sofa = OBBTransformHelper.FromPose(
                new Vector3(0.10f, 0f, 1.20f),
                Quaternion.identity,
                new Vector3(0f, 0.44f, 0f),
                new Vector3(1.05f, 0.44f, 0.40f));

            float pen = FloorBoundaryChecker.ComputeBoundaryPenalty(sofa, LShapeRoom, out bool inside);
            Assert.IsFalse(inside);
            Assert.Greater(pen, 0.5f);

            bool foundWall = FloorBoundaryChecker.FindNearestBoundaryWall(
                new Vector2(0f, -2.1f), RectRoom4x5, out _, out Vector2 inward, out float dist);
            Assert.IsTrue(foundWall);
            Assert.AreEqual(0.4f, dist, 1e-3f);
            Assert.Greater(inward.y, 0.99f, "Phap tuyen huong vao cua tuong duoi (z=-2.5) phai la (0, +1)");
        }

        [Test]
        public void RoomModelBuilder_PolygonMedianY_Obstacles_AndJsonRoundTrip()
        {
            GameObject go = new GameObject("TestRoomModel");
            try
            {
                RoomModelBuilder builder = go.AddComponent<RoomModelBuilder>();
                builder.AddRoomCorner(new Vector3(-2f, 0.02f, -2f));
                builder.AddRoomCorner(new Vector3( 2f, 0.00f, -2f));
                builder.AddRoomCorner(new Vector3( 2f, 0.08f,  2f));
                builder.AddRoomCorner(new Vector3(-2f, 0.01f,  2f));
                Assert.IsTrue(builder.CloseRoomPolygon());
                // Trung vi cua {0.00, 0.01, 0.02, 0.08} = 0.015
                Assert.AreEqual(0.015f, builder.MedianFloorY, 1e-4f);

                builder.AddForbiddenZoneFromCorners(new Vector3(1.0f, 0f, 1.0f), new Vector3(1.8f, 0f, 1.8f));
                builder.AddWalkwayFromEndpoints(new Vector3(0f, 0f, -2.0f), new Vector3(0f, 0f, -0.5f));
                Assert.AreEqual(2, builder.StaticObstacleCount);
                Assert.IsTrue(builder.StaticObstacles[0].IsRealObstacle);
                Assert.IsFalse(builder.StaticObstacles[0].IsWalkway);
                Assert.IsTrue(builder.StaticObstacles[1].IsWalkway);

                string json = builder.ToJson();
                builder.ClearAllRoomData();
                Assert.IsFalse(builder.IsRoomClosed);
                Assert.IsTrue(builder.FromJson(json));
                Assert.IsTrue(builder.IsRoomClosed);
                Assert.AreEqual(4, builder.RoomCornerCount);
                Assert.AreEqual(2, builder.StaticObstacleCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Solver_ModeB_BlocksRealObstacle_AndModeC_AutoSnapsAndWallSnaps()
        {
            GameObject go = new GameObject("TestSolver");
            try
            {
                ConstraintPlacementSolver solver = go.AddComponent<ConstraintPlacementSolver>();
                FurnitureMetadata shelfMeta = go.AddComponent<FurnitureMetadata>();
                shelfMeta.itemId = "bookshelf";
                shelfMeta.localCenter = new Vector3(0f, 0.90f, 0f);
                shelfMeta.halfExtents = new Vector3(0.50f, 0.90f, 0.25f);
                shelfMeta.againstWall = true;
                shelfMeta.clearanceBackMeters = 0.02f;
                shelfMeta.clearanceFrontMeters = 0.65f;
                shelfMeta.allowedSupportTypes = new[] { "HorizontalUp" };

                // 1. Vung cam do that dat tai (0, 0)
                var obstacles = new List<PlacedItemOBB>
                {
                    new PlacedItemOBB
                    {
                        InstanceId = -1001,
                        Obb = OBBTransformHelper.FromPose(Vector3.zero, Quaternion.identity, new Vector3(0f, 0.9f, 0f), new Vector3(0.5f, 0.9f, 0.5f)),
                        IsRealObstacle = true,
                        IsWalkway = false
                    }
                };

                // Mode B phai chan khi chong vao vung cam
                PlacementEvaluation evB = solver.EvaluatePlacement(
                    ExperimentMode.ProposedB, new Vector3(0.2f, 0f, 0.1f), Quaternion.identity,
                    shelfMeta, 0f, "HorizontalUp", RectRoom4x5, obstacles);
                Assert.IsFalse(evB.IsValid);
                Assert.IsTrue(evB.HasRealObstacleCollision);

                // Mode C phai tu day thoat khoi vung cam va tra ve nghiem thoa Omega
                PlacementEvaluation evC = solver.EvaluatePlacement(
                    ExperimentMode.ProposedC, new Vector3(0.65f, 0f, 0.1f), Quaternion.identity,
                    shelfMeta, 0f, "HorizontalUp", RectRoom4x5, obstacles);
                Assert.IsTrue(evC.IsValid, "Mode C phai tim duoc vi tri hop le canh vung cam");
                Assert.IsTrue(evC.WasAutoSnapped);
                Assert.IsFalse(evC.HasCollision);
                Assert.IsFalse(evC.IsOutOfBounds);

                // Mode C voi ke sach (againstWall=true) dat cach tuong z=-2.5 khoang 0.45m -> tu hut sat tuong
                PlacementEvaluation evWall = solver.EvaluatePlacement(
                    ExperimentMode.ProposedC, new Vector3(-0.8f, 0f, -2.05f), Quaternion.Euler(0f, 18f, 0f),
                    shelfMeta, 0f, "HorizontalUp", RectRoom4x5, obstacles);
                Assert.IsTrue(evWall.IsValid);
                Assert.IsTrue(evWall.WasWallSnapped, "Ke sach gan tuong phai tu hut sat va song song tuong");
                Assert.AreEqual(-2.5f + 0.25f + 0.02f, evWall.SuggestedPosition.z, 0.02f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MetricsLogger_HarmonicMeanFPS_And1PercentLow_Accurate()
        {
            GameObject go = new GameObject("TestLogger");
            try
            {
                ExperimentMetricsLogger logger = go.AddComponent<ExperimentMetricsLogger>();
                logger.StartTrial();

                // 98 khung o 60 FPS (1/60s) + 2 khung giat nang o 10 FPS (0.1s)
                for (int i = 0; i < 98; i++) logger.RecordFrameDelta(1f / 60f);
                logger.RecordFrameDelta(0.10f);
                logger.RecordFrameDelta(0.10f);

                // Tong thoi gian = 98/60 + 0.2 = 1.83333s -> FPS thuc = 100 / 1.83333 = 54.545 (thap hon trung binh cong 59.0)
                float expectedFps = 100f / (98f / 60f + 0.20f);
                Assert.AreEqual(expectedFps, logger.AverageFps, 0.1f);
                Assert.AreEqual(expectedFps, logger.RollingFps, 0.1f);
                Assert.AreEqual(10f, logger.ComputeFps1PercentLow(), 0.2f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RoomPlaneTracker_FloorVsElevatedRealObstacle_AndFeatureCloud_Accurate()
        {
            // Phan biet cao do san (y=0) voi mat ban (y=0.75m), mat giuong (y=0.45m) va nhieu tham (y=0.05m)
            Assert.IsTrue(RoomPlaneTracker.IsElevationOnFloor(0.03f, 0.0f));
            Assert.IsFalse(RoomPlaneTracker.IsElevationOnFloor(0.45f, 0.0f));
            Assert.IsFalse(RoomPlaneTracker.IsElevationOnFloor(0.75f, 0.0f));

            Assert.IsTrue(RoomPlaneTracker.IsElevatedRealObstacle(0.45f, 0.0f));
            Assert.IsTrue(RoomPlaneTracker.IsElevatedRealObstacle(0.75f, 0.0f));
            Assert.IsFalse(RoomPlaneTracker.IsElevatedRealObstacle(0.05f, 0.0f));

            // Kiem tra loc dam may diem 3D ben trong hop OBB ung vien (bo qua diem sat san y < 0.14m va diem ngoai OBB)
            WorldOBB sofaObb = OBBTransformHelper.FromPose(
                Vector3.zero, Quaternion.identity,
                new Vector3(0f, 0.44f, 0f), new Vector3(1.0f, 0.44f, 0.40f));

            Vector3[] cloud =
            {
                new Vector3(0.0f, 0.05f, 0.0f),   // sat san -> phai bo qua
                new Vector3(0.1f, 0.08f, 0.1f),   // sat san -> phai bo qua
                new Vector3(2.5f, 0.50f, 0.0f),   // ngoai OBB -> phai bo qua
                new Vector3(-0.3f, 0.25f, 0.0f),  // trong vat that 1
                new Vector3(-0.1f, 0.35f, 0.1f),  // trong vat that 2
                new Vector3(0.0f, 0.45f, -0.1f),  // trong vat that 3
                new Vector3(0.2f, 0.50f, 0.05f),  // trong vat that 4
                new Vector3(0.4f, 0.60f, 0.0f),   // trong vat that 5
                new Vector3(0.5f, 0.70f, -0.15f), // trong vat that 6
            };

            int insideHits = RoomPlaneTracker.CountPointsInsideOBB(cloud, cloud.Length, sofaObb, 0.14f, 0.03f);
            Assert.AreEqual(6, insideHits, "Phai dem dung 6 diem 3D cua vat that trong OBB va bo qua diem san/ngoai OBB");
        }

        [Test]
        public void ScaledOBB_AndSolver_RespectsScaleFactor_AndRealEnvCallback()
        {
            GameObject go = new GameObject("TestScaledSolver");
            try
            {
                ConstraintPlacementSolver solver = go.AddComponent<ConstraintPlacementSolver>();
                FurnitureMetadata chairMeta = go.AddComponent<FurnitureMetadata>();
                chairMeta.itemId = "armchair";
                chairMeta.localCenter = new Vector3(0f, 0.40f, 0f);
                chairMeta.halfExtents = new Vector3(0.40f, 0.40f, 0.40f);
                chairMeta.againstWall = false;
                chairMeta.allowedSupportTypes = new[] { "HorizontalUp" };

                // Khoa tran ty le toi da dung 1:1 (100%), chi cho thu nho trong [1/3, 100%]
                Assert.AreEqual(1.0f, FurniturePlacementController.MaxScale, 1e-4f);
                Assert.AreEqual(1f / 3f, FurniturePlacementController.DefaultMinScale, 1e-4f);
                Assert.AreEqual(1.0f, FurniturePlacementController.ClampScale(1.40f), 1e-4f, "Khong duoc phong to vuot qua ty le thuc 1:1");
                Assert.AreEqual(1f / 3f, FurniturePlacementController.ClampScale(0.15f), 1e-4f);

                // Day cua OBB sau khi thu nho 0.6x phai van nam sat san y=0
                WorldOBB scaled = OBBTransformHelper.FromPoseScaled(
                    Vector3.zero, Quaternion.identity, chairMeta.localCenter, chairMeta.halfExtents, 0.6f);
                Assert.AreEqual(0f, scaled.Center.y - scaled.HalfExtents.y, 1e-4f);
                Assert.AreEqual(0.24f, scaled.HalfExtents.x, 1e-4f);

                // Vat can ao nam tai x = 0.72m (halfExtent.x = 0.40m -> mep trai tai x = 0.32m)
                var items = new List<PlacedItemOBB>
                {
                    new PlacedItemOBB
                    {
                        InstanceId = 101,
                        Obb = OBBTransformHelper.FromPose(new Vector3(0.72f, 0f, 0f), Quaternion.identity, chairMeta.localCenter, chairMeta.halfExtents),
                        IsRealObstacle = false
                    }
                };

                // Tai x = 0.00m, thu nho 60% -> mep phai 0.24m < 0.32m -> HOP LE
                PlacementEvaluation ev06x = solver.EvaluatePlacement(
                    ExperimentMode.ProposedB, Vector3.zero, Quaternion.identity,
                    chairMeta, 0f, "HorizontalUp", RectRoom4x5, items, uniformScale: 0.6f);
                Assert.IsTrue(ev06x.IsValid, "Khi thu nho 60% phai vua khe va hop le");

                // Khi phong to tro lai toi da 1:1 (100%) tai x = 0.00m -> mep phai 0.40m > 0.32m -> VA CHAM
                PlacementEvaluation ev1xB = solver.EvaluatePlacement(
                    ExperimentMode.ProposedB, Vector3.zero, Quaternion.identity,
                    chairMeta, 0f, "HorizontalUp", RectRoom4x5, items, uniformScale: 1.0f);
                Assert.IsFalse(ev1xB.IsValid, "Khi phong lai 1:1 (100%) phai phat hien va cham OBB-SAT");
                Assert.IsTrue(ev1xB.HasVirtualCollision);

                // Mode C khi phong to lai 1:1 phai tu day PBD ra khoi vung va cham
                PlacementEvaluation ev1xC = solver.EvaluatePlacement(
                    ExperimentMode.ProposedC, Vector3.zero, Quaternion.identity,
                    chairMeta, 0f, "HorizontalUp", RectRoom4x5, items, uniformScale: 1.0f);
                Assert.IsTrue(ev1xC.IsValid, "Mode C phai day duoc vat o ty le 1:1 ve vi tri hop le");
                Assert.IsTrue(ev1xC.WasAutoSnapped);

                // Callback dam may diem 3D: gia lap co vat that trong ban kinh 0.12m quanh (-1.0, 0)
                Func<WorldOBB, bool> realCloudClear = obb =>
                    Vector2.Distance(new Vector2(obb.Center.x, obb.Center.z), new Vector2(-1.0f, 0f)) > 0.12f;

                PlacementEvaluation evCloudB = solver.EvaluatePlacement(
                    ExperimentMode.ProposedB, new Vector3(-1.0f, 0f, 0f), Quaternion.identity,
                    chairMeta, 0f, "HorizontalUp", RectRoom4x5, items, realEnvClearCheck: realCloudClear);
                Assert.IsFalse(evCloudB.IsValid);
                Assert.IsTrue(evCloudB.HasRealObstacleCollision, "Mode B phai chan khi dam may diem 3D bao co vat that");

                PlacementEvaluation evCloudC = solver.EvaluatePlacement(
                    ExperimentMode.ProposedC, new Vector3(-1.0f, 0f, 0f), Quaternion.identity,
                    chairMeta, 0f, "HorizontalUp", RectRoom4x5, items, realEnvClearCheck: realCloudClear);
                Assert.IsTrue(evCloudC.IsValid, "Mode C phai tu ne dam may diem 3D sang vi tri trong gan nhat");
                Assert.IsTrue(evCloudC.WasAutoSnapped);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CameraGeometry_OffAxisProjection_AndViewportDepthMapping_Accurate()
        {
            // Ma tran noi tai K: fx=fy=1000px, cx=560, cy=360 tren anh 1280x720 (lech tam quang hoc)
            Matrix4x4 p = ARCameraGeometryInfo.BuildOffAxisProjectionMatrix(1000f, 1000f, 560f, 360f, 1280f, 720f, 0.1f, 20f);
            Assert.AreEqual(2000f / 1280f, p.m00, 1e-4f);
            Assert.AreEqual(2000f / 720f, p.m11, 1e-4f);
            Assert.AreEqual(1f - (1120f / 1280f), p.m02, 1e-4f);
            Assert.AreEqual(0f, p.m12, 1e-4f);
            Assert.AreEqual(-1f, p.m32, 1e-4f);

            // Chieu rong anh chieu phoi canh: sofa rong 2.0m dat cach 4.0m voi fx=1000px -> 500px
            float wPx = ARCameraGeometryInfo.EstimateProjectedPixelWidth(1000f, 2.0f, 4.0f);
            Assert.AreEqual(500f, wPx, 1e-3f);

            // Kiem tra doi chieu UV man hinh -> pixel do sau voi ma tran dong nhat
            bool ok = ARCameraGeometryInfo.ViewportToDepthPixel(
                new Vector2(0.5f, 0.5f), Matrix4x4.identity, true, 160, 120, out int px, out int py);
            Assert.IsTrue(ok);
            Assert.AreEqual(80, px);
            Assert.AreEqual(60, py);
        }

        [Test]
        public void AutoFitBinarySearch_AndTwoFingerGestureDisambiguation_Accurate()
        {
            // 1. Kiem tra bo tach y dinh cu chi 2 ngon (Pinch-to-Scale vs Xoay)
            Assert.AreEqual(TwoFingerGestureMode.Undecided, FurniturePlacementController.ClassifyTwoFingerGesture(0.02f, 2.5f));
            Assert.AreEqual(TwoFingerGestureMode.PinchScale, FurniturePlacementController.ClassifyTwoFingerGesture(0.11f, 2.0f));
            Assert.AreEqual(TwoFingerGestureMode.RotateYaw, FurniturePlacementController.ClassifyTwoFingerGesture(0.02f, 9.5f));

            // 2. Kiem tra Thuat toan 3.6 (FindMaxValidScale): khe rong 1.60m giua 2 vat can tai x=-1.10 va x=+1.10 (moi vat nua rong 0.30m -> mep trong -0.80 va +0.80)
            GameObject go = new GameObject("TestAutoFit");
            try
            {
                ConstraintPlacementSolver solver = go.AddComponent<ConstraintPlacementSolver>();
                FurnitureMetadata sofaMeta = go.AddComponent<FurnitureMetadata>();
                sofaMeta.itemId = "sofa_3seat";
                sofaMeta.localCenter = new Vector3(0f, 0.44f, 0f);
                sofaMeta.halfExtents = new Vector3(1.075f, 0.44f, 0.365f); // Rong 2.15m o 1:1
                sofaMeta.allowedSupportTypes = new[] { "HorizontalUp" };

                var obs = new List<PlacedItemOBB>
                {
                    new PlacedItemOBB
                    {
                        InstanceId = 1,
                        Obb = OBBTransformHelper.FromPose(new Vector3(-1.10f, 0f, 0f), Quaternion.identity, new Vector3(0f, 0.5f, 0f), new Vector3(0.30f, 0.5f, 0.50f)),
                        IsRealObstacle = true
                    },
                    new PlacedItemOBB
                    {
                        InstanceId = 2,
                        Obb = OBBTransformHelper.FromPose(new Vector3( 1.10f, 0f, 0f), Quaternion.identity, new Vector3(0f, 0.5f, 0f), new Vector3(0.30f, 0.5f, 0.50f)),
                        IsRealObstacle = true
                    }
                };

                bool fitted = solver.FindMaxValidScale(
                    Vector3.zero, Quaternion.identity, sofaMeta, 0f, "HorizontalUp", RectRoom4x5, obs,
                    FurniturePlacementController.DefaultMinScale, FurniturePlacementController.MaxScale,
                    out float bestScale, out PlacementEvaluation fitEval);

                Assert.IsTrue(fitted, "Phai tim duoc ty le vua khe rong 1.60m cho sofa 2.15m");
                Assert.IsTrue(fitEval.IsValid);
                // Ty le ly thuyet toi da = 1.60 / 2.15 = 0.744 -> bestScale phai nam trong [0.71, 0.745]
                Assert.GreaterOrEqual(bestScale, 0.71f);
                Assert.LessOrEqual(bestScale, 0.745f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RoomLayoutStorage_JsonRoundTrip_AndARKitClassification_Accurate()
        {
            var layout = new SavedRoomLayout { slotName = "Phuong an 1" };
            layout.items.Add(new SavedFurnitureItem { itemId = "sofa_3seat", px = 0.5f, py = 0f, pz = -1.2f, yawDeg = 90f, uniformScale = 0.80f });
            layout.items.Add(new SavedFurnitureItem { itemId = "bed_double", px = -1.1f, py = 0f, pz = 0.8f, yawDeg = 180f, uniformScale = 1.00f });

            string json = RoomLayoutStorage.SerializeLayout(layout);
            SavedRoomLayout loaded = RoomLayoutStorage.DeserializeLayout(json);
            Assert.IsNotNull(loaded);
            Assert.AreEqual(2, loaded.items.Count);
            Assert.AreEqual("sofa_3seat", loaded.items[0].itemId);
            Assert.AreEqual(0.80f, loaded.items[0].uniformScale, 1e-4f);
            Assert.AreEqual("bed_double", loaded.items[1].itemId);
            Assert.AreEqual(180f, loaded.items[1].yawDeg, 1e-3f);

            // Kiem tra phan loai mat phang ngu nghia ARKit (iOS)
            Assert.IsTrue(RoomPlaneTracker.IsClassifiedRealFurniture(PlaneClassifications.Table));
            Assert.IsTrue(RoomPlaneTracker.IsClassifiedRealFurniture(PlaneClassifications.Couch));
            Assert.IsTrue(RoomPlaneTracker.IsClassifiedRealFurniture(PlaneClassifications.Seat));
            Assert.IsFalse(RoomPlaneTracker.IsClassifiedRealFurniture(PlaneClassifications.Floor));
        }

        [MenuItem("AR Furniture/4. Run C# EditMode Self-Tests")]
        public static void RunEditModeSelfTestsBatch()
        {
            var suite = new ARFurnitureEditModeTests();
            var tests = new (string name, Action fn)[]
            {
                (nameof(OBBSAT_OverlapAndHorizontalMTV_SeparatesCleanly), suite.OBBSAT_OverlapAndHorizontalMTV_SeparatesCleanly),
                (nameof(OBBSAT_ParallelRotatedBars_NoFalsePositive), suite.OBBSAT_ParallelRotatedBars_NoFalsePositive),
                (nameof(FloorBoundary_ConcaveLRoom_AndNearestWallNormal), suite.FloorBoundary_ConcaveLRoom_AndNearestWallNormal),
                (nameof(RoomModelBuilder_PolygonMedianY_Obstacles_AndJsonRoundTrip), suite.RoomModelBuilder_PolygonMedianY_Obstacles_AndJsonRoundTrip),
                (nameof(Solver_ModeB_BlocksRealObstacle_AndModeC_AutoSnapsAndWallSnaps), suite.Solver_ModeB_BlocksRealObstacle_AndModeC_AutoSnapsAndWallSnaps),
                (nameof(MetricsLogger_HarmonicMeanFPS_And1PercentLow_Accurate), suite.MetricsLogger_HarmonicMeanFPS_And1PercentLow_Accurate),
                (nameof(RoomPlaneTracker_FloorVsElevatedRealObstacle_AndFeatureCloud_Accurate), suite.RoomPlaneTracker_FloorVsElevatedRealObstacle_AndFeatureCloud_Accurate),
                (nameof(ScaledOBB_AndSolver_RespectsScaleFactor_AndRealEnvCallback), suite.ScaledOBB_AndSolver_RespectsScaleFactor_AndRealEnvCallback),
                (nameof(CameraGeometry_OffAxisProjection_AndViewportDepthMapping_Accurate), suite.CameraGeometry_OffAxisProjection_AndViewportDepthMapping_Accurate),
                (nameof(AutoFitBinarySearch_AndTwoFingerGestureDisambiguation_Accurate), suite.AutoFitBinarySearch_AndTwoFingerGestureDisambiguation_Accurate),
                (nameof(RoomLayoutStorage_JsonRoundTrip_AndARKitClassification_Accurate), suite.RoomLayoutStorage_JsonRoundTrip_AndARKitClassification_Accurate),
            };

            int passed = 0;
            foreach (var (name, fn) in tests)
            {
                try
                {
                    fn();
                    passed++;
                    Debug.Log($"[CSharpEditModeTest] PASS: {name}");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[CSharpEditModeTest] FAIL: {name} -> {ex}");
                    if (Application.isBatchMode)
                        EditorApplication.Exit(1);
                    return;
                }
            }

            Debug.Log($"[CSharpEditModeTest] TAT CA {passed}/{tests.Length} UNIT TEST C# DEU DAT (PASS 100%).");
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }
    }
}
#endif

