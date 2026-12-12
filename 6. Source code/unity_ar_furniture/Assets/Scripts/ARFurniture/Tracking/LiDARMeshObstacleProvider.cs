using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using ARFurniture.Geometry;

namespace ARFurniture.Tracking
{
    /// <summary>
    /// Lop 4 tu dong kich hoat tren iPhone / iPad dong Pro co cam bien LiDAR (ARKit Scene Reconstruction):
    /// - Lang nghe luoi 3D moi truong that tu ARMeshManager (khong render len man hinh, dat tren layer Ignore Raycast).
    /// - Loc bo san (y < y_floor + 0.14m) va tran nha (y > y_floor + 1.80m), kiem tra truc tiep dinh luoi
    ///   roi vao trong OBB vat the ao de bat chinh xac ca do vat chan thap / tuong trang tron.
    /// - Cung cap Raycast truc tiep len luoi LiDAR cho thuoc do ARRulerController ([LiDAR Mesh]).
    /// - Tren Android hoac iPhone khong co LiDAR (nhu iPhone 14 ban thuong), ARMeshManager tu tat nhe nhang,
    ///   he thong van hoat dong tron tru bang 3 lop hien co ma khong phat sinh loi hay ton CPU.
    /// </summary>
    public class LiDARMeshObstacleProvider : MonoBehaviour
    {
        [Header("Thanh phan AR Foundation")]
        [SerializeField] private ARMeshManager meshManager;
        [SerializeField] private RoomPlaneTracker planeTracker;
        [SerializeField] private RoomModelBuilder roomModel;

        [Header("Nguong loc do cao vat can that tu luoi LiDAR")]
        [SerializeField] private float minObstacleHeightAboveFloor = 0.14f;
        [SerializeField] private float maxObstacleHeightAboveFloor = 1.80f;
        [SerializeField] private int minHitVerticesForCollision = 5;
        [SerializeField] private float obbEdgeMargin = 0.02f;

        private readonly List<MeshFilter> m_ActiveMeshes = new List<MeshFilter>();
        private readonly List<Vector3> m_VertexScratch = new List<Vector3>();

        public bool IsLiDARAvailable =>
            meshManager != null
            && meshManager.enabled
            && meshManager.subsystem != null
            && meshManager.subsystem.running;

        public int ActiveMeshCount => m_ActiveMeshes.Count;

        private void Awake()
        {
            if (meshManager == null) meshManager = FindAnyObjectByType<ARMeshManager>();
            if (planeTracker == null) planeTracker = FindAnyObjectByType<RoomPlaneTracker>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
        }

        private void OnEnable()
        {
            if (meshManager != null)
            {
                meshManager.meshesChanged += OnMeshesChanged;
                SyncActiveMeshes();
            }
        }

        private void OnDisable()
        {
            if (meshManager != null)
                meshManager.meshesChanged -= OnMeshesChanged;
        }

        private void OnMeshesChanged(ARMeshesChangedEventArgs args)
        {
            SyncActiveMeshes();
        }

        private void SyncActiveMeshes()
        {
            m_ActiveMeshes.Clear();
            if (meshManager == null) return;

            IList<MeshFilter> current = meshManager.meshes;
            if (current == null) return;

            for (int i = 0; i < current.Count; i++)
            {
                MeshFilter mf = current[i];
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0)
                {
                    // Dam bao moi luoi LiDAR luon nam tren Layer 2 (Ignore Raycast) de khong chan cham chon do ao
                    if (mf.gameObject.layer != 2)
                        mf.gameObject.layer = 2;
                    m_ActiveMeshes.Add(mf);
                }
            }
        }

        /// <summary>
        /// Kiem tra xem hop bao OBB cua mon noi that ao co giao cat voi vat the that tren luoi 3D LiDAR hay khong.
        /// Dung loc nhanh AABB truoc khi kiem tra dinh nam trong OBB de giu chi phi < 0.3 ms/khung.
        /// </summary>
        public bool HasLiDARMeshObstacle(in WorldOBB candidateObb, out int hitVertexCount)
        {
            hitVertexCount = 0;
            if (!IsLiDARAvailable || m_ActiveMeshes.Count == 0)
                return false;

            float floorY = ResolveFloorY(candidateObb.Center.y - candidateObb.HalfExtents.y);
            Bounds obbAabb = ComputeWorldAABB(candidateObb);

            float minY = floorY + minObstacleHeightAboveFloor;
            float maxY = floorY + maxObstacleHeightAboveFloor;
            float hx = Mathf.Max(0.02f, candidateObb.HalfExtents.x - obbEdgeMargin);
            float hy = Mathf.Max(0.02f, candidateObb.HalfExtents.y);
            float hz = Mathf.Max(0.02f, candidateObb.HalfExtents.z - obbEdgeMargin);

            for (int i = 0; i < m_ActiveMeshes.Count; i++)
            {
                MeshFilter mf = m_ActiveMeshes[i];
                if (mf == null) continue;
                Mesh mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;

                Bounds chunkWorldBounds = TransformBounds(mf.transform, mesh.bounds);
                if (!chunkWorldBounds.Intersects(obbAabb))
                    continue;

                m_VertexScratch.Clear();
                mesh.GetVertices(m_VertexScratch);
                int count = m_VertexScratch.Count;
                if (count == 0) continue;

                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                int stride = count > 450 ? 2 : 1;

                for (int v = 0; v < count; v += stride)
                {
                    Vector3 wp = l2w.MultiplyPoint3x4(m_VertexScratch[v]);
                    if (wp.y < minY || wp.y > maxY)
                        continue;

                    Vector3 d = wp - candidateObb.Center;
                    if (Mathf.Abs(Vector3.Dot(d, candidateObb.AxisX)) <= hx &&
                        Mathf.Abs(Vector3.Dot(d, candidateObb.AxisY)) <= hy &&
                        Mathf.Abs(Vector3.Dot(d, candidateObb.AxisZ)) <= hz)
                    {
                        hitVertexCount++;
                        if (hitVertexCount >= minHitVerticesForCollision)
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Ban tia Raycast truc tiep vao cac MeshCollider cua luoi 3D LiDAR (dung cho Thuoc do AR).
        /// Goi MeshCollider.Raycast truc tiep nen van hoat dong chinh xac du collider o Layer 2 (Ignore Raycast).
        /// </summary>
        public bool TryRaycastLiDARMesh(Ray ray, out Vector3 hitPoint, float maxDistance = 10.0f)
        {
            hitPoint = Vector3.zero;
            if (!IsLiDARAvailable || m_ActiveMeshes.Count == 0)
                return false;

            bool found = false;
            float bestDist = maxDistance;

            for (int i = 0; i < m_ActiveMeshes.Count; i++)
            {
                MeshFilter mf = m_ActiveMeshes[i];
                if (mf == null) continue;

                MeshCollider col = mf.GetComponent<MeshCollider>();
                if (col == null || !col.enabled || col.sharedMesh == null)
                    continue;

                if (col.Raycast(ray, out RaycastHit hit, bestDist))
                {
                    bestDist = hit.distance;
                    hitPoint = hit.point;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Ham tinh phuc vu Unit Test va kiem dinh doc lap: dem so dinh luoi 3D (toa do the gioi)
        /// nam trong khoang cao do vat can [floorY + minAbove, floorY + maxAbove] va lot vao ben trong OBB.
        /// </summary>
        public static int CountElevatedMeshVerticesInsideOBB(
            IReadOnlyList<Vector3> worldVertices,
            in WorldOBB obb,
            float floorY,
            float minAboveFloor = 0.14f,
            float maxAboveFloor = 1.80f,
            float edgeMargin = 0.02f)
        {
            if (worldVertices == null || worldVertices.Count == 0)
                return 0;

            float minY = floorY + minAboveFloor;
            float maxY = floorY + maxAboveFloor;
            float hx = Mathf.Max(0.02f, obb.HalfExtents.x - edgeMargin);
            float hy = Mathf.Max(0.02f, obb.HalfExtents.y);
            float hz = Mathf.Max(0.02f, obb.HalfExtents.z - edgeMargin);

            int hits = 0;
            for (int i = 0; i < worldVertices.Count; i++)
            {
                Vector3 wp = worldVertices[i];
                if (wp.y < minY || wp.y > maxY)
                    continue;

                Vector3 d = wp - obb.Center;
                if (Mathf.Abs(Vector3.Dot(d, obb.AxisX)) <= hx &&
                    Mathf.Abs(Vector3.Dot(d, obb.AxisY)) <= hy &&
                    Mathf.Abs(Vector3.Dot(d, obb.AxisZ)) <= hz)
                {
                    hits++;
                }
            }

            return hits;
        }

        private float ResolveFloorY(float fallbackY)
        {
            if (roomModel != null && roomModel.IsRoomClosed)
                return roomModel.MedianFloorY;
            if (planeTracker != null && planeTracker.HasFloorPlane)
                return planeTracker.FloorY;
            return fallbackY;
        }

        private static Bounds ComputeWorldAABB(in WorldOBB obb)
        {
            Vector3 ex = new Vector3(
                Mathf.Abs(obb.AxisX.x) * obb.HalfExtents.x + Mathf.Abs(obb.AxisY.x) * obb.HalfExtents.y + Mathf.Abs(obb.AxisZ.x) * obb.HalfExtents.z,
                Mathf.Abs(obb.AxisX.y) * obb.HalfExtents.x + Mathf.Abs(obb.AxisY.y) * obb.HalfExtents.y + Mathf.Abs(obb.AxisZ.y) * obb.HalfExtents.z,
                Mathf.Abs(obb.AxisX.z) * obb.HalfExtents.x + Mathf.Abs(obb.AxisY.z) * obb.HalfExtents.y + Mathf.Abs(obb.AxisZ.z) * obb.HalfExtents.z);
            return new Bounds(obb.Center, ex * 2f);
        }

        private static Bounds TransformBounds(Transform tr, Bounds localBounds)
        {
            Vector3 c = tr.TransformPoint(localBounds.center);
            Vector3 e = localBounds.extents;
            Vector3 ax = tr.TransformVector(new Vector3(e.x, 0f, 0f));
            Vector3 ay = tr.TransformVector(new Vector3(0f, e.y, 0f));
            Vector3 az = tr.TransformVector(new Vector3(0f, 0f, e.z));
            Vector3 we = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, we * 2f);
        }
    }
}

