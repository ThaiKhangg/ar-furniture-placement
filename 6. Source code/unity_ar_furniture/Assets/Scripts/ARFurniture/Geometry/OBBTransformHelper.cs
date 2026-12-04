using UnityEngine;
using ARFurniture.Data;

namespace ARFurniture.Geometry
{
    /// <summary>
    /// Hop bao dinh huong OBB trong he toa do the gioi (Muc 3.2.3 & 3.3.2):
    /// Center c^(w), 3 truc truc chuan U^(w) = [AxisX, AxisY, AxisZ] va nua kich thuoc e.
    /// </summary>
    public struct WorldOBB
    {
        public Vector3 Center;
        public Vector3 AxisX;
        public Vector3 AxisY;
        public Vector3 AxisZ;
        public Vector3 HalfExtents;

        public Vector3 GetAxis(int index)
        {
            return index switch
            {
                0 => AxisX,
                1 => AxisY,
                _ => AxisZ
            };
        }

        public float GetExtent(int index)
        {
            return index switch
            {
                0 => HalfExtents.x,
                1 => HalfExtents.y,
                _ => HalfExtents.z
            };
        }

        /// <summary>
        /// Tra ve 4 goc mat day cua OBB chieu tren mat phang ngang (X, Z) theo thu tu nguoc chieu kim dong ho.
        /// Dung cho Thuat toan 3.3 (kiem tra bien da giac san).
        /// </summary>
        public void GetBottomCornersXZ(Vector2[] outCorners4)
        {
            Vector3 bottomCenter = Center - AxisY * HalfExtents.y;
            Vector3 dx = AxisX * HalfExtents.x;
            Vector3 dz = AxisZ * HalfExtents.z;

            Vector3 c0 = bottomCenter - dx - dz;
            Vector3 c1 = bottomCenter + dx - dz;
            Vector3 c2 = bottomCenter + dx + dz;
            Vector3 c3 = bottomCenter - dx + dz;

            outCorners4[0] = new Vector2(c0.x, c0.z);
            outCorners4[1] = new Vector2(c1.x, c1.z);
            outCorners4[2] = new Vector2(c2.x, c2.z);
            outCorners4[3] = new Vector2(c3.x, c3.z);
        }

        /// <summary>
        /// Tra ve 8 dinh 3D cua OBB de ve khung canh bao xanh/do tren man hinh.
        /// </summary>
        public void GetAllCorners3D(Vector3[] outCorners8)
        {
            Vector3 dx = AxisX * HalfExtents.x;
            Vector3 dy = AxisY * HalfExtents.y;
            Vector3 dz = AxisZ * HalfExtents.z;

            // 4 goc day
            outCorners8[0] = Center - dx - dy - dz;
            outCorners8[1] = Center + dx - dy - dz;
            outCorners8[2] = Center + dx - dy + dz;
            outCorners8[3] = Center - dx - dy + dz;
            // 4 goc dinh
            outCorners8[4] = Center - dx + dy - dz;
            outCorners8[5] = Center + dx + dy - dz;
            outCorners8[6] = Center + dx + dy + dz;
            outCorners8[7] = Center - dx + dy + dz;
        }
    }

    /// <summary>
    /// Tinh toan va cap nhat OBB theo ma tran bien doi Transform trong O(1).
    /// </summary>
    public static class OBBTransformHelper
    {
        public static WorldOBB FromPose(Vector3 position, Quaternion rotation, Vector3 localCenter, Vector3 halfExtents)
        {
            return new WorldOBB
            {
                Center = position + rotation * localCenter,
                AxisX = (rotation * Vector3.right).normalized,
                AxisY = (rotation * Vector3.up).normalized,
                AxisZ = (rotation * Vector3.forward).normalized,
                HalfExtents = halfExtents
            };
        }

        public static WorldOBB FromTransform(Transform tr, FurnitureMetadata meta)
        {
            return FromPose(tr.position, tr.rotation, meta.localCenter, meta.halfExtents);
        }
    }
}

