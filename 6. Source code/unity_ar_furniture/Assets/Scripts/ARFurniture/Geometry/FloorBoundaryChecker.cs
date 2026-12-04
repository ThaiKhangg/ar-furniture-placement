using System.Collections.Generic;
using UnityEngine;

namespace ARFurniture.Geometry
{
    /// <summary>
    /// Thuat toan 3.3: Kiem tra 4 goc day cua OBB nam trong da giac bien san B_floor (2D Ray-Casting)
    /// va tinh do phat vuot bien E_bound(L, S) theo khoang cach tu goc vuot ra toi canh bien gan nhat.
    /// </summary>
    public static class FloorBoundaryChecker
    {
        private static readonly Vector2[] s_CornersBuffer = new Vector2[4];

        /// <summary>
        /// Kiem tra mot diem 2D co nam ben trong da giac khep kin (ho tro ca da giac lom nhu phong chu L).
        /// </summary>
        public static bool PointInPolygon(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            if (poly == null || poly.Count < 3)
                return true;

            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = poly[i];
                Vector2 pj = poly[j];

                bool intersects = ((pi.y > p.y) != (pj.y > p.y)) &&
                                  (p.x < (pj.x - pi.x) * (p.y - pi.y) / ((pj.y - pi.y) + 1e-12f) + pi.x);
                if (intersects)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Tinh khoang cach ngan nhat tu diem p den bien cua da giac poly.
        /// </summary>
        public static float DistanceToBoundary(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            if (poly == null || poly.Count < 3)
                return 0f;

            float minDistSq = float.PositiveInfinity;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                float dSq = DistancePointToSegmentSq(p, a, b);
                if (dSq < minDistSq)
                    minDistSq = dSq;
            }
            return Mathf.Sqrt(minDistSq);
        }

        /// <summary>
        /// Kiem tra toan bo 4 goc day OBB va tra ve chi so phat E_bound (bang 0 neu hop le hoan toan).
        /// </summary>
        public static float ComputeBoundaryPenalty(in WorldOBB obb, IReadOnlyList<Vector2> floorPolygonXZ, out bool isInside)
        {
            if (floorPolygonXZ == null || floorPolygonXZ.Count < 3)
            {
                isInside = true;
                return 0f;
            }

            obb.GetBottomCornersXZ(s_CornersBuffer);
            float penalty = 0f;
            isInside = true;

            for (int r = 0; r < 4; r++)
            {
                Vector2 corner = s_CornersBuffer[r];
                if (!PointInPolygon(corner, floorPolygonXZ))
                {
                    isInside = false;
                    penalty += DistanceToBoundary(corner, floorPolygonXZ);
                }
            }
            return penalty;
        }

        /// <summary>
        /// Tim vector huong vao trong san de keo mot OBB dang bi loi ra ngoai bien quay lai vung hop le.
        /// </summary>
        public static Vector3 ComputeInwardPullVector(in WorldOBB obb, IReadOnlyList<Vector2> floorPolygonXZ)
        {
            if (floorPolygonXZ == null || floorPolygonXZ.Count < 3)
                return Vector3.zero;

            // Tinh tam da giac san lam huong keo uu tien vao trong
            Vector2 centroid = Vector2.zero;
            for (int i = 0; i < floorPolygonXZ.Count; i++)
                centroid += floorPolygonXZ[i];
            centroid /= floorPolygonXZ.Count;

            obb.GetBottomCornersXZ(s_CornersBuffer);
            float maxOutside = 0f;
            for (int r = 0; r < 4; r++)
            {
                if (!PointInPolygon(s_CornersBuffer[r], floorPolygonXZ))
                {
                    float d = DistanceToBoundary(s_CornersBuffer[r], floorPolygonXZ);
                    if (d > maxOutside) maxOutside = d;
                }
            }

            if (maxOutside <= 0f)
                return Vector3.zero;

            Vector2 toCenter = centroid - new Vector2(obb.Center.x, obb.Center.z);
            if (toCenter.sqrMagnitude < 1e-6f)
                return Vector3.zero;

            toCenter.Normalize();
            float step = maxOutside + 0.03f;
            return new Vector3(toCenter.x * step, 0f, toCenter.y * step);
        }

        private static float DistancePointToSegmentSq(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-12f)
                return (p - a).sqrMagnitude;

            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            Vector2 proj = a + t * ab;
            return (p - proj).sqrMagnitude;
        }
    }
}

