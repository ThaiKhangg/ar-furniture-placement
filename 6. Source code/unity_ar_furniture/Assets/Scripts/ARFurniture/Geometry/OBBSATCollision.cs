using UnityEngine;

namespace ARFurniture.Geometry
{
    public struct SATCollisionResult
    {
        public bool IsColliding;
        public float MinPenetration;
        public Vector3 PushAxis;
        public Vector3 Mtv;
    }

    /// <summary>
    /// Thuat toan 3.2: Kiem tra va cham 2 hop bao dinh huong OBB bang dinh ly truc phan tach
    /// (Separating Axis Theorem - SAT) tren toi da 15 truc, co thoat som va tinh vector day MTV.
    /// </summary>
    public static class OBBSATCollision
    {
        private const float AxisEpsilon = 1e-6f;
        private const float OverlapEpsilon = 1e-4f;

        public static SATCollisionResult TestOBB(in WorldOBB a, in WorldOBB b, float safetyMargin = 0f)
        {
            Vector3 d = b.Center - a.Center;
            float minOverlap = float.PositiveInfinity;
            Vector3 bestAxis = Vector3.zero;

            // 1. 3 truc dia phuong cua A
            for (int i = 0; i < 3; i++)
            {
                if (!TestAxis(a.GetAxis(i), a, b, d, safetyMargin, ref minOverlap, ref bestAxis))
                    return NoCollision();
            }

            // 2. 3 truc dia phuong cua B
            for (int j = 0; j < 3; j++)
            {
                if (!TestAxis(b.GetAxis(j), a, b, d, safetyMargin, ref minOverlap, ref bestAxis))
                    return NoCollision();
            }

            // 3. 9 tich co huong giua cac cap truc cua A va B
            for (int i = 0; i < 3; i++)
            {
                Vector3 ai = a.GetAxis(i);
                for (int j = 0; j < 3; j++)
                {
                    Vector3 cross = Vector3.Cross(ai, b.GetAxis(j));
                    float sqrLen = cross.sqrMagnitude;
                    if (sqrLen < AxisEpsilon)
                        continue;

                    Vector3 axis = cross / Mathf.Sqrt(sqrLen);
                    if (!TestAxis(axis, a, b, d, safetyMargin, ref minOverlap, ref bestAxis))
                        return NoCollision();
                }
            }

            // Huong vector day tu B ra A (de day mon A dang keo ra khoi mon B da co dinh)
            if (Vector3.Dot(bestAxis, d) > 0f)
                bestAxis = -bestAxis;

            return new SATCollisionResult
            {
                IsColliding = true,
                MinPenetration = minOverlap,
                PushAxis = bestAxis,
                Mtv = bestAxis * minOverlap
            };
        }

        /// <summary>
        /// Chi lay thanh phan MTV nam ngang tren mat san XZ de day mon do ma khong nhac khoi san.
        /// </summary>
        public static Vector3 GetHorizontalMTV(in WorldOBB movingBox, in WorldOBB staticBox, float safetyMargin = 0.02f)
        {
            // Chi xet cac truc nam trong mat phang ngang XZ (AxisX, AxisZ cua A va B) de tim huong day truot tren san
            Vector3 d = staticBox.Center - movingBox.Center;
            Vector3[] horizAxes =
            {
                ProjectXZ(movingBox.AxisX),
                ProjectXZ(movingBox.AxisZ),
                ProjectXZ(staticBox.AxisX),
                ProjectXZ(staticBox.AxisZ)
            };

            float minOverlap = float.PositiveInfinity;
            Vector3 bestAxis = Vector3.right;

            for (int i = 0; i < horizAxes.Length; i++)
            {
                Vector3 axis = horizAxes[i];
                if (axis.sqrMagnitude < AxisEpsilon) continue;
                axis.Normalize();

                float ra = ProjectRadius(movingBox, axis) + safetyMargin;
                float rb = ProjectRadius(staticBox, axis);
                float overlap = (ra + rb) - Mathf.Abs(Vector3.Dot(d, axis));
                if (overlap <= OverlapEpsilon)
                    return Vector3.zero;

                if (overlap < minOverlap)
                {
                    minOverlap = overlap;
                    bestAxis = axis;
                }
            }

            if (Vector3.Dot(bestAxis, d) > 0f)
                bestAxis = -bestAxis;

            return bestAxis * minOverlap;
        }

        private static bool TestAxis(
            Vector3 unitAxis,
            in WorldOBB a,
            in WorldOBB b,
            Vector3 centerDelta,
            float margin,
            ref float minOverlap,
            ref Vector3 bestAxis)
        {
            float ra = ProjectRadius(a, unitAxis) + margin;
            float rb = ProjectRadius(b, unitAxis);
            float dist = Mathf.Abs(Vector3.Dot(centerDelta, unitAxis));
            float overlap = (ra + rb) - dist;

            if (overlap <= OverlapEpsilon)
                return false;

            if (overlap < minOverlap)
            {
                minOverlap = overlap;
                bestAxis = unitAxis;
            }
            return true;
        }

        private static float ProjectRadius(in WorldOBB box, Vector3 unitAxis)
        {
            return box.HalfExtents.x * Mathf.Abs(Vector3.Dot(box.AxisX, unitAxis))
                 + box.HalfExtents.y * Mathf.Abs(Vector3.Dot(box.AxisY, unitAxis))
                 + box.HalfExtents.z * Mathf.Abs(Vector3.Dot(box.AxisZ, unitAxis));
        }

        private static Vector3 ProjectXZ(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static SATCollisionResult NoCollision() => new SATCollisionResult
        {
            IsColliding = false,
            MinPenetration = 0f,
            PushAxis = Vector3.zero,
            Mtv = Vector3.zero
        };
    }
}

