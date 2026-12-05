#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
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
