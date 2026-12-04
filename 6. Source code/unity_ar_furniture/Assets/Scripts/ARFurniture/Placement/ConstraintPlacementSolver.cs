using System;
using System.Collections.Generic;
using UnityEngine;
using ARFurniture.Data;
using ARFurniture.Geometry;
using ARFurniture.Experiment;

namespace ARFurniture.Placement
{
    public struct PlacementEvaluation
    {
        public bool IsValid;
        public bool HasCollision;
        public bool IsOutOfBounds;
        public bool HasSupportViolation;

        public float EnergyCol;
        public float EnergyBound;
        public float EnergySupp;
        public float EnergyDist;
        public float TotalEnergy;

        public Vector3 SuggestedPosition;
        public Quaternion FinalRotation;
        public bool WasAutoSnapped;
        public float SolveTimeMs;
    }

    public struct PlacedItemOBB
    {
        public int InstanceId;
        public WorldOBB Obb;
        public float ClearanceFrontMeters;
    }

    /// <summary>
    /// Cong doan 3 - Thuat toan 3.4:
    /// Tinh ham nang luong rang buoc E(L, S) = w_col*E_col + w_bound*E_bound + w_supp*E_supp + w_dist*E_dist
    /// va tim kiem cuc bo goi y vi tri hop le gan nhat (MTV + 2 vong 24 diem) cho Proposed C.
    /// </summary>
    public class ConstraintPlacementSolver : MonoBehaviour
    {
        [Header("Trong so ham nang luong E(L, S) (Muc 3.4.2)")]
        public float wCol = 10.0f;
        public float wBound = 10.0f;
        public float wSupp = 10.0f;
        public float wDist = 1.0f;
        public float alphaMove = 0.5f;

        [Header("Tham so kiem tra va tim kiem cuc bo (Thuat toan 3.4)")]
        [Tooltip("Khoang dem an toan giua 2 mon do khi day MTV (met).")]
        public float safetyMargin = 0.02f;

        [Tooltip("Nguong sai so chieu cao cho phep voi mat san (met).")]
        public float supportHeightTolerance = 0.01f;

        [Tooltip("Hai ban kinh vong tron tim kiem cuc bo (met).")]
        public float[] searchRadii = { 0.15f, 0.30f };

        [Tooltip("So huong chia deu tren moi vong (12 huong x 2 vong = 24 ung vien).")]
        public int angularDirections = 12;

        private const float HardViolationThreshold = 1e-4f;

        /// <summary>
        /// Danh gia va (neu o Proposed C) toi uu cuc bo vi tri dat mon do theo 3 che do A/B/C.
        /// </summary>
        public PlacementEvaluation EvaluatePlacement(
            ExperimentMode mode,
            Vector3 userTargetPos,
            Quaternion rotation,
            FurnitureMetadata metadata,
            float hostPlaneY,
            string hostSurfaceType,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            int ignoreInstanceId = -1)
        {
            float tStart = Time.realtimeSinceStartup;

            // Bam mat day mon do xuong mat phang do (y_base = y_floor)
            Vector3 snappedBase = new Vector3(userTargetPos.x, hostPlaneY, userTargetPos.z);

            // Baseline A: dat tu do theo Raycast, chi ghi nhan trang thai va cham de do Collision Rate
            PlacementEvaluation initial = EvaluateAtPose(
                snappedBase, rotation, metadata, hostPlaneY, hostSurfaceType, floorPolygonXZ, existingItems, ignoreInstanceId);

            if (mode == ExperimentMode.BaselineA)
            {
                initial.SuggestedPosition = snappedBase;
                initial.FinalRotation = rotation;
                initial.WasAutoSnapped = false;
                initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                return initial;
            }

            // Proposed B: kiem tra rang buoc va tra ve ket qua xanh/do (khong tu dich chuyen)
            if (mode == ExperimentMode.ProposedB || initial.IsValid)
            {
                initial.SuggestedPosition = snappedBase;
                initial.FinalRotation = rotation;
                initial.WasAutoSnapped = false;
                initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                return initial;
            }

            // Proposed C: Thuat toan 3.4 - Thu day nhanh bang MTV / keo vao bien truoc, sau do quet 24 diem
            PlacementEvaluation best = initial;
            best.SuggestedPosition = snappedBase;
            best.FinalRotation = rotation;

            // Buoc 1: Thu day mot buoc theo MTV ngang (neu va cham) va/hoac keo vao bien san (neu vuot bien)
            Vector3 mtvPos = ComputeQuickCorrection(snappedBase, rotation, metadata, floorPolygonXZ, existingItems, ignoreInstanceId);
            if ((mtvPos - snappedBase).sqrMagnitude > 1e-6f)
            {
                PlacementEvaluation mtvEval = EvaluateAtPose(
                    mtvPos, rotation, metadata, hostPlaneY, hostSurfaceType, floorPolygonXZ, existingItems, ignoreInstanceId);
                if (mtvEval.IsValid)
                {
                    mtvEval.SuggestedPosition = mtvPos;
                    mtvEval.FinalRotation = rotation;
                    mtvEval.WasAutoSnapped = true;
                    mtvEval.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                    return mtvEval;
                }
            }

            // Buoc 2: Quet lan can 2 vong tron dong tam (toi da 24 diem), dung som khi tim thay nghiem hop le o vong gan nhat
            bool foundValid = false;
            float bestObjective = float.PositiveInfinity;
            PlacementEvaluation bestValidEval = initial;
            Vector3 bestValidPos = snappedBase;

            int dirs = Mathf.Max(4, angularDirections);
            for (int rIdx = 0; rIdx < searchRadii.Length; rIdx++)
            {
                float radius = searchRadii[rIdx];
                for (int m = 0; m < dirs; m++)
                {
                    float phi = (2f * Mathf.PI * m) / dirs;
                    Vector3 candPos = new Vector3(
                        snappedBase.x + radius * Mathf.Cos(phi),
                        hostPlaneY,
                        snappedBase.z + radius * Mathf.Sin(phi));

                    PlacementEvaluation candEval = EvaluateAtPose(
                        candPos, rotation, metadata, hostPlaneY, hostSurfaceType, floorPolygonXZ, existingItems, ignoreInstanceId);

                    if (candEval.IsValid)
                    {
                        float moveDist = Vector3.Distance(candPos, snappedBase);
                        float objective = candEval.TotalEnergy + alphaMove * moveDist;
                        if (objective < bestObjective)
                        {
                            bestObjective = objective;
                            bestValidEval = candEval;
                            bestValidPos = candPos;
                            foundValid = true;
                        }
                    }
                }

                // Dung som ngay khi co nghiem hop le o vong gan nhat
                if (foundValid)
                    break;
            }

            if (foundValid)
            {
                bestValidEval.SuggestedPosition = bestValidPos;
                bestValidEval.FinalRotation = rotation;
                bestValidEval.WasAutoSnapped = true;
                bestValidEval.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                return bestValidEval;
            }

            // Khong co vi tri hop le trong ban kinh tim kiem -> giu bao do va chan dat
            best.WasAutoSnapped = false;
            best.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
            return best;
        }

        private PlacementEvaluation EvaluateAtPose(
            Vector3 pos,
            Quaternion rot,
            FurnitureMetadata metadata,
            float hostPlaneY,
            string hostSurfaceType,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            int ignoreInstanceId)
        {
            WorldOBB candOBB = OBBTransformHelper.FromPose(pos, rot, metadata.localCenter, metadata.halfExtents);

            // 1. E_col(L): tong do tham nhap va cham OBB-SAT (Thuat toan 3.2)
            float eCol = 0f;
            bool hasCol = false;
            float eDist = 0f;

            if (existingItems != null)
            {
                for (int i = 0; i < existingItems.Count; i++)
                {
                    if (existingItems[i].InstanceId == ignoreInstanceId)
                        continue;

                    SATCollisionResult sat = OBBSATCollision.TestOBB(candOBB, existingItems[i].Obb, 0f);
                    if (sat.IsColliding)
                    {
                        hasCol = true;
                        eCol += sat.MinPenetration;
                    }
                    else
                    {
                        // 4. E_dist(L): rang buoc mem loi di cong nang (clearance_front_m)
                        float gap = EstimateHorizontalGap(candOBB, existingItems[i].Obb);
                        float reqClearance = Mathf.Max(metadata.clearanceFrontMeters, existingItems[i].ClearanceFrontMeters);
                        if (gap < reqClearance)
                            eDist += (reqClearance - gap);
                    }
                }
            }

            // 2. E_bound(L, S): kiem tra 4 goc day trong da giac san B_floor (Thuat toan 3.3)
            float eBound = FloorBoundaryChecker.ComputeBoundaryPenalty(candOBB, floorPolygonXZ, out bool isInside);

            // 3. E_supp(L, S): kiem tra do cao bam san va loai be mat do hop le
            float yBase = candOBB.Center.y - candOBB.HalfExtents.y;
            float heightDiff = Mathf.Abs(yBase - hostPlaneY);
            float eSupp = heightDiff > supportHeightTolerance ? heightDiff : 0f;
            bool surfaceOk = metadata.AllowsSupport(hostSurfaceType);
            if (!surfaceOk)
                eSupp += 1.0f;

            bool hasSuppViolation = eSupp > HardViolationThreshold;
            float totalEnergy = wCol * eCol + wBound * eBound + wSupp * eSupp + wDist * eDist;

            return new PlacementEvaluation
            {
                IsValid = !hasCol && isInside && !hasSuppViolation,
                HasCollision = hasCol,
                IsOutOfBounds = !isInside,
                HasSupportViolation = hasSuppViolation,
                EnergyCol = eCol,
                EnergyBound = eBound,
                EnergySupp = eSupp,
                EnergyDist = eDist,
                TotalEnergy = totalEnergy
            };
        }

        private Vector3 ComputeQuickCorrection(
            Vector3 pos,
            Quaternion rot,
            FurnitureMetadata metadata,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            int ignoreInstanceId)
        {
            WorldOBB candOBB = OBBTransformHelper.FromPose(pos, rot, metadata.localCenter, metadata.halfExtents);
            Vector3 totalShift = Vector3.zero;

            if (existingItems != null)
            {
                for (int i = 0; i < existingItems.Count; i++)
                {
                    if (existingItems[i].InstanceId == ignoreInstanceId)
                        continue;

                    SATCollisionResult sat = OBBSATCollision.TestOBB(candOBB, existingItems[i].Obb, 0f);
                    if (sat.IsColliding)
                    {
                        totalShift += OBBSATCollision.GetHorizontalMTV(candOBB, existingItems[i].Obb, safetyMargin);
                    }
                }
            }

            // Neu van bi loi ra ngoai bien san, cong them vector keo vao trong
            WorldOBB shiftedOBB = OBBTransformHelper.FromPose(pos + totalShift, rot, metadata.localCenter, metadata.halfExtents);
            Vector3 inward = FloorBoundaryChecker.ComputeInwardPullVector(shiftedOBB, floorPolygonXZ);
            totalShift += inward;
            totalShift.y = 0f;

            return pos + totalShift;
        }

        /// <summary>
        /// Uoc luong khoang ho ngang XZ giua hai OBB khong giao nhau de tinh rang buoc mem E_dist.
        /// </summary>
        private static float EstimateHorizontalGap(in WorldOBB a, in WorldOBB b)
        {
            Vector2 da = new Vector2(b.Center.x - a.Center.x, b.Center.z - a.Center.z);
            float centerDist = da.magnitude;
            if (centerDist < 1e-5f) return 0f;

            Vector3 dir = new Vector3(da.x / centerDist, 0f, da.y / centerDist);
            float ra = a.HalfExtents.x * Mathf.Abs(Vector3.Dot(a.AxisX, dir))
                     + a.HalfExtents.z * Mathf.Abs(Vector3.Dot(a.AxisZ, dir));
            float rb = b.HalfExtents.x * Mathf.Abs(Vector3.Dot(b.AxisX, dir))
                     + b.HalfExtents.z * Mathf.Abs(Vector3.Dot(b.AxisZ, dir));

            return Mathf.Max(0f, centerDist - (ra + rb));
        }
    }
}

