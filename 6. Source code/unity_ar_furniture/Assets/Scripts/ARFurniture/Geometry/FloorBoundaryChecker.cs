using System.Collections.Generic;
using UnityEngine;

namespace ARFurniture.Geometry
{
    /// <summary>
    /// Thuat toan 3.3: Kiem tra 4 goc day cua OBB nam trong da giac bien phong B_room / B_floor (2D Ray-Casting),
    /// tinh do phat vuot bien E_bound(L, S), vector keo vao trong va tim canh tuong gan nhat cho rang buoc sat tuong.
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
                float dSq = DistancePointToSegmentSq(p, a, b, out _);
                if (dSq < minDistSq)
                    minDistSq = dSq;
            }
            return Mathf.Sqrt(minDistSq);
        }

        /// <summary>
        /// Tim canh tuong gan nhat trong da giac phong: tra ve diem gan nhat, phap tuyen huong vao trong phong
        /// va khoang cach den canh tuong do (phuc vu rang buoc sat tuong va song song tuong).
        /// </summary>
        public static bool FindNearestBoundaryWall(
            Vector2 p,
            IReadOnlyList<Vector2> poly,
            out Vector2 closestPoint,
            out Vector2 inwardNormal,
            out float distance)
        {
            closestPoint = p;
            inwardNormal = Vector2.up;
            distance = float.PositiveInfinity;

            if (poly == null || poly.Count < 3)
                return false;

            float minDistSq = float.PositiveInfinity;
            Vector2 bestA = Vector2.zero;
            Vector2 bestB = Vector2.zero;
            Vector2 bestProj = p;

            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                float dSq = DistancePointToSegmentSq(p, a, b, out Vector2 proj);
                if (dSq < minDistSq)
                {
                    minDistSq = dSq;
                    bestA = a;
                    bestB = b;
                    bestProj = proj;
                }
            }

            Vector2 edge = bestB - bestA;
            if (edge.sqrMagnitude < 1e-10f)
                return false;

            edge.Normalize();
            // Hai ung vien phap tuyen vuong goc canh tuong
            Vector2 n1 = new Vector2(-edge.y, edge.x);
            Vector2 mid = 0.5f * (bestA + bestB);
            // Xac dinh chieu huong vao trong da giac bang diem thu cach canh 5 cm
            if (!PointInPolygon(mid + n1 * 0.05f, poly))
                n1 = -n1;

            closestPoint = bestProj;
            inwardNormal = n1;
            distance = Mathf.Sqrt(minDistSq);
            return true;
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
        /// Tim vector huong vao trong phong de keo mot OBB dang bi loi ra ngoai bien quay lai vung hop le.
        /// Dung phap tuyen huong vao cua canh bien gan nhat (chinh xac hon cho ca phong chu L lom).
        /// </summary>
        public static Vector3 ComputeInwardPullVector(in WorldOBB obb, IReadOnlyList<Vector2> floorPolygonXZ)
        {
            if (floorPolygonXZ == null || floorPolygonXZ.Count < 3)
                return Vector3.zero;

            obb.GetBottomCornersXZ(s_CornersBuffer);
            Vector2 pullXZ = Vector2.zero;
            int outCount = 0;

            for (int r = 0; r < 4; r++)
            {
                Vector2 c = s_CornersBuffer[r];
                if (!PointInPolygon(c, floorPolygonXZ))
                {
                    outCount++;
                    if (FindNearestBoundaryWall(c, floorPolygonXZ, out Vector2 closest, out Vector2 inward, out float d))
                    {
                        Vector2 push = (closest - c) + inward * 0.03f;
                        if (push.sqrMagnitude > pullXZ.sqrMagnitude)
                            pullXZ = push;
                    }
                }
            }

            if (outCount == 0)
                return Vector3.zero;

            return new Vector3(pullXZ.x, 0f, pullXZ.y);
        }

        private static float DistancePointToSegmentSq(Vector2 p, Vector2 a, Vector2 b, out Vector2 proj)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-12f)
            {
                proj = a;
                return (p - a).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            proj = a + t * ab;
            return (p - proj).sqrMagnitude;
        }
    }
}
