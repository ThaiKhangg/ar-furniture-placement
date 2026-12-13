using System;
using System.Collections.Generic;
using Unity.Profiling;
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
        public bool HasVirtualCollision;
        public bool HasRealObstacleCollision;
        public bool IsOutOfBounds;
        public bool HasSupportViolation;

        // Rang buoc cung (dung de thong ke) & rang buoc mem E
        public float EnergyCol;
        public float EnergyBound;
        public float EnergySupp;
        public float EnergyDist;
        public float EnergyRel;
        public float EnergyPref;
        public float TotalEnergy;

        public Vector3 SuggestedPosition;
        public Quaternion FinalRotation;
        public bool WasAutoSnapped;
        public bool WasWallSnapped;
        public bool HasSnappedWallSegment;
        public Vector3 SnappedWallPoint;
        public Vector3 SnappedWallTangent;
        public float SolveTimeMs;

        /// <summary>Do xuyen sau va cham (cm) dung cho nhan canh bao truc quan.</summary>
        public float CollisionShortfallCm => EnergyCol * 100f;

        /// <summary>Do lech/xuyen sau va cham hoac vuot bien (cm) dung cho nhan canh bao truc quan.</summary>
        public float ShortfallCm => Mathf.Max(EnergyCol, EnergyBound) * 100f;
    }

    public struct PlacedItemOBB
    {
        public int InstanceId;
        public WorldOBB Obb;
        public float ClearanceFrontMeters;
        public float ClearanceBackMeters;
        public float ClearanceLeftMeters;
        public float ClearanceRightMeters;
        public bool IsRealObstacle;
        public bool IsWalkway;
    }

    /// <summary>
    /// Cong doan 3 - Thuat toan 3.4 (v2):
    /// Tach biet rang buoc cung Omega (va cham ao-ao, ao-vung cam/lan di, nam trong B_room, dung be mat do)
    /// va ham nang luong mem E = sqrt(w_dist*E_dist^2 + w_rel*E_rel^2 + w_pref*E_pref^2).
    /// Proposed C ket hop chieu PBD (Position-Based projection + hut sat tuong/song song tuong)
    /// voi lop an toan MTV + quet 24 diem 2 vong va kiem dinh lai Omega bang SAT 15 truc.
    /// </summary>
    public class ConstraintPlacementSolver : MonoBehaviour
    {
        private static readonly ProfilerMarker s_SolverMarker = new ProfilerMarker("ARFurniture.ConstraintSolver");

        [Header("Trong so rang buoc mem E (Position-Based Layout Synthesis)")]
        public float wDist = 20.0f;
        public float wRel = 15.0f;
        public float wPref = 1.0f;

        [Header("Trong so phat rang buoc cung (khi danh gia trang thai khong hop le)")]
        public float wHardPenalty = 150.0f;

        [Header("Tham so kiem tra va toi uu cuc bo / PBD")]
        [Tooltip("Khoang dem an toan giua 2 mon do khi day MTV / PBD (met).")]
        public float safetyMargin = 0.02f;

        [Tooltip("Nguong sai so chieu cao cho phep voi mat san (met).")]
        public float supportHeightTolerance = 0.01f;

        [Tooltip("Khoang cach toi da de tu dong hut mon against_wall vao sat canh tuong (met).")]
        public float wallSnapDistance = 0.35f;

        [Tooltip("So vong lap chieu PBD toi da cho Proposed C.")]
        public int pbdIterations = 8;

        [Tooltip("Hai ban kinh vong tron tim kiem cuc bo du phong (met).")]
        public float[] searchRadii = { 0.15f, 0.30f };

        [Tooltip("So huong chia deu tren moi vong (12 huong x 2 vong = 24 ung vien).")]
        public int angularDirections = 12;

        private const float HardViolationThreshold = 1e-4f;

        /// <summary>
        /// Danh gia va (neu o Proposed C) toi uu vi tri/huong dat mon do theo 3 che do A/B/C,
        /// ho tro ty le kich thuoc uniformScale (mac dinh 1.0 = ty le thuc 1:1) va ham kiem tra
        /// vat can moi truong thuc (dam may diem 3D / Depth).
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
            int ignoreInstanceId = -1,
            bool depthClear = true,
            float uniformScale = 1.0f,
            Func<WorldOBB, bool> realEnvClearCheck = null)
        {
            using (s_SolverMarker.Auto())
            {
                float tStart = Time.realtimeSinceStartup;
                float scale = Mathf.Clamp(uniformScale, 0.25f, 3.0f);
                Vector3 snappedBase = new Vector3(userTargetPos.x, hostPlaneY, userTargetPos.z);

                PlacementEvaluation initial = EvaluateAtPose(
                    snappedBase, rotation, snappedBase, metadata, hostPlaneY, hostSurfaceType,
                    floorPolygonXZ, existingItems, ignoreInstanceId, depthClear, scale, realEnvClearCheck);

                if (mode == ExperimentMode.BaselineA)
                {
                    initial.SuggestedPosition = snappedBase;
                    initial.FinalRotation = rotation;
                    initial.WasAutoSnapped = false;
                    initial.WasWallSnapped = false;
                    initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                    return initial;
                }

                if (mode == ExperimentMode.ProposedB)
                {
                    initial.SuggestedPosition = snappedBase;
                    initial.FinalRotation = rotation;
                    initial.WasAutoSnapped = false;
                    initial.WasWallSnapped = false;
                    initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                    return initial;
                }

                // Proposed C: neu mon la against_wall va dang o gan tuong, thu hut sat + xoay song song tuong
                if (metadata != null && metadata.againstWall && floorPolygonXZ != null && floorPolygonXZ.Count >= 3)
                {
                    if (TryComputeWallSnapPose(snappedBase, rotation, metadata, hostPlaneY, floorPolygonXZ, scale,
                        out Vector3 wallPos, out Quaternion wallRot, out Vector3 wallPt, out Vector3 wallTangent))
                    {
                        bool wallDepthOk = depthClear || (wallPos - snappedBase).sqrMagnitude > 0.02f;
                        PlacementEvaluation wallEval = EvaluateAtPose(
                            wallPos, wallRot, snappedBase, metadata, hostPlaneY, hostSurfaceType,
                            floorPolygonXZ, existingItems, ignoreInstanceId, wallDepthOk, scale, realEnvClearCheck);
                        if (wallEval.IsValid)
                        {
                            wallEval.SuggestedPosition = wallPos;
                            wallEval.FinalRotation = wallRot;
                            wallEval.WasAutoSnapped = true;
                            wallEval.WasWallSnapped = true;
                            wallEval.HasSnappedWallSegment = true;
                            wallEval.SnappedWallPoint = wallPt;
                            wallEval.SnappedWallTangent = wallTangent;
                            wallEval.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                            return wallEval;
                        }
                    }
                }

                if (initial.IsValid)
                {
                    initial.SuggestedPosition = snappedBase;
                    initial.FinalRotation = rotation;
                    initial.WasAutoSnapped = false;
                    initial.WasWallSnapped = false;
                    initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                    return initial;
                }

                // Buoc 1 (Proposed C): Chieu PBD nhieu vong (giai va cham + keo vao B_room + hut tuong)
                Vector3 pbdPos = RunPBDProjection(
                    snappedBase, rotation, metadata, hostPlaneY, floorPolygonXZ, existingItems, ignoreInstanceId, scale);

                if ((pbdPos - snappedBase).sqrMagnitude > 1e-6f)
                {
                    bool pbdDepthOk = depthClear || (pbdPos - snappedBase).sqrMagnitude > 0.02f;
                    PlacementEvaluation pbdEval = EvaluateAtPose(
                        pbdPos, rotation, snappedBase, metadata, hostPlaneY, hostSurfaceType,
                        floorPolygonXZ, existingItems, ignoreInstanceId, pbdDepthOk, scale, realEnvClearCheck);
                    if (pbdEval.IsValid)
                    {
                        pbdEval.SuggestedPosition = pbdPos;
                        pbdEval.FinalRotation = rotation;
                        pbdEval.WasAutoSnapped = true;
                        pbdEval.WasWallSnapped = false;
                        pbdEval.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                        return pbdEval;
                    }
                }

                // Buoc 2 (Lop an toan): Quet 24 diem tren 2 vong tron dong tam quanh vi tri nguoi dung
                bool foundValid = false;
                float bestSoftEnergy = float.PositiveInfinity;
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
                            candPos, rotation, snappedBase, metadata, hostPlaneY, hostSurfaceType,
                            floorPolygonXZ, existingItems, ignoreInstanceId, true, scale, realEnvClearCheck);

                        if (candEval.IsValid && candEval.TotalEnergy < bestSoftEnergy)
                        {
                            bestSoftEnergy = candEval.TotalEnergy;
                            bestValidEval = candEval;
                            bestValidPos = candPos;
                            foundValid = true;
                        }
                    }

                    if (foundValid)
                        break;
                }

                if (foundValid)
                {
                    bestValidEval.SuggestedPosition = bestValidPos;
                    bestValidEval.FinalRotation = rotation;
                    bestValidEval.WasAutoSnapped = true;
                    bestValidEval.WasWallSnapped = false;
                    bestValidEval.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                    return bestValidEval;
                }

                // Khong tim duoc vi tri thoa Omega -> bao do va chan dat
                initial.SuggestedPosition = snappedBase;
                initial.FinalRotation = rotation;
                initial.WasAutoSnapped = false;
                initial.WasWallSnapped = false;
                initial.SolveTimeMs = (Time.realtimeSinceStartup - tStart) * 1000f;
                return initial;
            }
        }

        /// <summary>
        /// Thuat toan 3.6 (Y3 - Auto-Fit to Space):
        /// Tim kiem nhi phan 8 buoc tren mien ty le s thuoc [minScale, maxScale] (mac dinh [1/3, 1.0])
        /// de tim ty le LON NHAT s* sao cho mon noi that thoa man toan bo rang buoc cung Omega
        /// (OBB-SAT ao-ao, vat can that 3 lop, bien da giac phong, be mat do) tai vi tri hien tai.
        /// </summary>
        public bool FindMaxValidScale(
            Vector3 targetPos,
            Quaternion rotation,
            FurnitureMetadata metadata,
            float hostPlaneY,
            string hostSurfaceType,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            float minScale,
            float maxScale,
            out float bestScale,
            out PlacementEvaluation bestEval,
            int ignoreInstanceId = -1,
            Func<WorldOBB, bool> realEnvClearCheck = null)
        {
            using (s_SolverMarker.Auto())
            {
                float lo = Mathf.Clamp(minScale, 0.25f, 1.0f);
                float hi = Mathf.Clamp(maxScale, lo, 1.0f);
                Vector3 basePos = new Vector3(targetPos.x, hostPlaneY, targetPos.z);

                // Kiem tra ngay ty le toi da 1:1
                PlacementEvaluation maxEval = EvaluateAtPose(
                    basePos, rotation, basePos, metadata, hostPlaneY, hostSurfaceType,
                    floorPolygonXZ, existingItems, ignoreInstanceId, true, hi, realEnvClearCheck);
                if (maxEval.IsValid)
                {
                    bestScale = hi;
                    maxEval.SuggestedPosition = basePos;
                    maxEval.FinalRotation = rotation;
                    bestEval = maxEval;
                    return true;
                }

                // Kiem tra ty le toi thieu (mac dinh 1/3)
                PlacementEvaluation minEval = EvaluateAtPose(
                    basePos, rotation, basePos, metadata, hostPlaneY, hostSurfaceType,
                    floorPolygonXZ, existingItems, ignoreInstanceId, true, lo, realEnvClearCheck);
                if (!minEval.IsValid)
                {
                    bestScale = lo;
                    minEval.SuggestedPosition = basePos;
                    minEval.FinalRotation = rotation;
                    bestEval = minEval;
                    return false;
                }

                // Tim kiem nhi phan 8 buoc (do chinh xac < 0.3%, chi phi < 0.5ms)
                PlacementEvaluation validEval = minEval;
                for (int iter = 0; iter < 8; iter++)
                {
                    float mid = 0.5f * (lo + hi);
                    PlacementEvaluation midEval = EvaluateAtPose(
                        basePos, rotation, basePos, metadata, hostPlaneY, hostSurfaceType,
                        floorPolygonXZ, existingItems, ignoreInstanceId, true, mid, realEnvClearCheck);
                    if (midEval.IsValid)
                    {
                        lo = mid;
                        validEval = midEval;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                // Lam tron xuong muc 1% an toan de dam bao chac chan nam trong Omega
                float safeScale = Mathf.Max(minScale, Mathf.Floor(lo * 100f) / 100f);
                PlacementEvaluation finalEval = EvaluateAtPose(
                    basePos, rotation, basePos, metadata, hostPlaneY, hostSurfaceType,
                    floorPolygonXZ, existingItems, ignoreInstanceId, true, safeScale, realEnvClearCheck);

                if (finalEval.IsValid)
                {
                    bestScale = safeScale;
                    finalEval.SuggestedPosition = basePos;
                    finalEval.FinalRotation = rotation;
                    bestEval = finalEval;
                }
                else
                {
                    bestScale = lo;
                    validEval.SuggestedPosition = basePos;
                    validEval.FinalRotation = rotation;
                    bestEval = validEval;
                }
                return true;
            }
        }

        private PlacementEvaluation EvaluateAtPose(
            Vector3 pos,
            Quaternion rot,
            Vector3 userAnchorPos,
            FurnitureMetadata metadata,
            float hostPlaneY,
            string hostSurfaceType,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            int ignoreInstanceId,
            bool depthClear,
            float uniformScale,
            Func<WorldOBB, bool> realEnvClearCheck)
        {
            WorldOBB candOBB = OBBTransformHelper.FromPoseScaled(pos, rot, metadata.localCenter, metadata.halfExtents, uniformScale);

            // === PHAN 1: RANG BUOC CUNG OMEGA ===
            float eCol = 0f;
            bool hasVirtualCol = false;
            bool envClear = depthClear && (realEnvClearCheck == null || realEnvClearCheck(candOBB));
            bool hasRealCol = !envClear;
            float eDist = 0f;

            if (existingItems != null)
            {
                for (int i = 0; i < existingItems.Count; i++)
                {
                    PlacedItemOBB other = existingItems[i];
                    if (other.InstanceId == ignoreInstanceId)
                        continue;

                    SATCollisionResult sat = OBBSATCollision.TestOBB(candOBB, other.Obb, 0f);
                    if (sat.IsColliding)
                    {
                        if (other.IsRealObstacle || other.IsWalkway)
                            hasRealCol = true;
                        else
                            hasVirtualCol = true;
                        eCol += sat.MinPenetration;
                    }
                    else if (!other.IsWalkway)
                    {
                        // Rang buoc mem E_dist: kiem tra khoang ho 4 phia (front/back/left/right)
                        float gap = EstimateHorizontalGap(candOBB, other.Obb);
                        float reqClearance = ComputeDirectionalClearance(candOBB, metadata, other);
                        if (gap < reqClearance)
                            eDist += (reqClearance - gap);
                    }
                }
            }

            float eBound = FloorBoundaryChecker.ComputeBoundaryPenalty(candOBB, floorPolygonXZ, out bool isInside);

            float yBase = candOBB.Center.y - candOBB.HalfExtents.y;
            float heightDiff = Mathf.Abs(yBase - hostPlaneY);
            float eSupp = heightDiff > supportHeightTolerance ? heightDiff : 0f;
            if (!metadata.AllowsSupport(hostSurfaceType))
                eSupp += 1.0f;

            bool hasSuppViolation = eSupp > HardViolationThreshold;
            bool hasAnyCol = hasVirtualCol || hasRealCol;
            bool isValid = !hasAnyCol && isInside && !hasSuppViolation;

            // === PHAN 2: RANG BUOC MEM E (E_dist, E_rel, E_pref) ===
            float eRel = ComputeWallRelationEnergy(candOBB, metadata, floorPolygonXZ);
            Vector2 moveXZ = new Vector2(pos.x - userAnchorPos.x, pos.z - userAnchorPos.z);
            float ePref = moveXZ.sqrMagnitude;

            float softEnergy = Mathf.Sqrt(
                wDist * eDist * eDist +
                wRel * eRel * eRel +
                wPref * ePref * ePref);

            float totalEnergy = isValid
                ? softEnergy
                : softEnergy + wHardPenalty * (eCol + eBound + eSupp + (envClear ? 0f : 0.25f));

            return new PlacementEvaluation
            {
                IsValid = isValid,
                HasCollision = hasAnyCol,
                HasVirtualCollision = hasVirtualCol,
                HasRealObstacleCollision = hasRealCol,
                IsOutOfBounds = !isInside,
                HasSupportViolation = hasSuppViolation,
                EnergyCol = eCol,
                EnergyBound = eBound,
                EnergySupp = eSupp,
                EnergyDist = eDist,
                EnergyRel = eRel,
                EnergyPref = ePref,
                TotalEnergy = totalEnergy
            };
        }

        /// <summary>
        /// Vong lap chieu PBD (Position-Based Dynamics) day vat ra khoi vung va cham va keo vao trong B_room.
        /// </summary>
        private Vector3 RunPBDProjection(
            Vector3 startPos,
            Quaternion rot,
            FurnitureMetadata metadata,
            float hostPlaneY,
            IReadOnlyList<Vector2> floorPolygonXZ,
            IReadOnlyList<PlacedItemOBB> existingItems,
            int ignoreInstanceId,
            float uniformScale)
        {
            Vector3 cur = startPos;
            int iters = Mathf.Clamp(pbdIterations, 1, 20);
            float relax = 0.85f;

            for (int iter = 0; iter < iters; iter++)
            {
                WorldOBB obb = OBBTransformHelper.FromPoseScaled(cur, rot, metadata.localCenter, metadata.halfExtents, uniformScale);
                Vector3 delta = Vector3.zero;

                if (existingItems != null)
                {
                    for (int i = 0; i < existingItems.Count; i++)
                    {
                        if (existingItems[i].InstanceId == ignoreInstanceId)
                            continue;
                        SATCollisionResult sat = OBBSATCollision.TestOBB(obb, existingItems[i].Obb, 0f);
                        if (sat.IsColliding)
                            delta += OBBSATCollision.GetHorizontalMTV(obb, existingItems[i].Obb, safetyMargin);
                    }
                }

                WorldOBB afterCol = OBBTransformHelper.FromPoseScaled(cur + delta, rot, metadata.localCenter, metadata.halfExtents, uniformScale);
                Vector3 inward = FloorBoundaryChecker.ComputeInwardPullVector(afterCol, floorPolygonXZ);
                delta += inward;
                delta.y = 0f;

                if (delta.sqrMagnitude < 1e-7f)
                    break;

                cur += delta * (iter == 0 ? 1.0f : relax);
                cur.y = hostPlaneY;
            }

            return cur;
        }

        private bool TryComputeWallSnapPose(
            Vector3 pos,
            Quaternion currentRot,
            FurnitureMetadata metadata,
            float hostPlaneY,
            IReadOnlyList<Vector2> floorPolygonXZ,
            float uniformScale,
            out Vector3 wallPos,
            out Quaternion wallRot,
            out Vector3 wallPoint,
            out Vector3 wallTangent)
        {
            wallPos = pos;
            wallRot = currentRot;
            wallPoint = pos;
            wallTangent = Vector3.right;

            Vector2 pXZ = new Vector2(pos.x, pos.z);
            if (!FloorBoundaryChecker.FindNearestBoundaryWall(pXZ, floorPolygonXZ, out Vector2 closest, out Vector2 inwardN, out float dist))
                return false;

            // Khoang cach tu mat lung mon do den tuong (tinh theo halfExtents.z da nhan scale)
            float scaledHalfZ = metadata.halfExtents.z * uniformScale;
            float backExtent = scaledHalfZ + Mathf.Max(0.02f, metadata.clearanceBackMeters);
            float gapToBack = dist - backExtent;
            if (gapToBack > wallSnapDistance || gapToBack < -scaledHalfZ * 1.5f)
                return false;

            // Huong mat chinh dien (+Z) quay vao trong phong song song phap tuyen tuong inwardN
            float targetYaw = Mathf.Atan2(inwardN.x, inwardN.y) * Mathf.Rad2Deg;
            wallRot = Quaternion.Euler(0f, targetYaw, 0f);

            Vector2 snappedXZ = closest + inwardN * backExtent;
            wallPos = new Vector3(snappedXZ.x, hostPlaneY, snappedXZ.y);
            wallPoint = new Vector3(closest.x, hostPlaneY, closest.y);
            wallTangent = new Vector3(-inwardN.y, 0f, inwardN.x).normalized;
            return true;
        }

        private static float ComputeWallRelationEnergy(in WorldOBB obb, FurnitureMetadata meta, IReadOnlyList<Vector2> floorPoly)
        {
            if (meta == null || !meta.againstWall || floorPoly == null || floorPoly.Count < 3)
                return 0f;

            Vector2 centerXZ = new Vector2(obb.Center.x, obb.Center.z);
            if (!FloorBoundaryChecker.FindNearestBoundaryWall(centerXZ, floorPoly, out _, out Vector2 inwardN, out float dist))
                return 0f;

            float backGap = Mathf.Max(0f, dist - (obb.HalfExtents.z + meta.clearanceBackMeters));
            Vector2 fwdXZ = new Vector2(obb.AxisZ.x, obb.AxisZ.z).normalized;
            // 1 - dot(fwd, inwardN) = 0 khi mat lung song song hoan hao voi tuong
            float alignErr = 1f - Mathf.Clamp(Vector2.Dot(fwdXZ, inwardN), -1f, 1f);
            return backGap + 0.35f * alignErr;
        }

        private static float ComputeDirectionalClearance(in WorldOBB a, FurnitureMetadata metaA, in PlacedItemOBB b)
        {
            Vector3 toB = b.Obb.Center - a.Center;
            toB.y = 0f;
            if (toB.sqrMagnitude < 1e-6f)
                return metaA.clearanceFrontMeters;
            toB.Normalize();

            float dotZ = Vector3.Dot(a.AxisZ, toB);
            float dotX = Vector3.Dot(a.AxisX, toB);
            float clearA;
            if (Mathf.Abs(dotZ) >= Mathf.Abs(dotX))
                clearA = dotZ >= 0f ? metaA.clearanceFrontMeters : metaA.clearanceBackMeters;
            else
                clearA = dotX >= 0f ? metaA.clearanceRightMeters : metaA.clearanceLeftMeters;

            return Mathf.Max(clearA, b.ClearanceFrontMeters * 0.5f);
        }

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
