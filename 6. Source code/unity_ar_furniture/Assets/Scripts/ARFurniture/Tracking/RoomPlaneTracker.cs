using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Geometry;
using ARFurniture.Placement;

namespace ARFurniture.Tracking
{
    /// <summary>
    /// Cong doan 2 (v3): Phan loai thong minh giua SAN THUC TE va DO VAT THUC TE da co trong phong:
    /// 1. San chinh (PrimaryFloorPlane): mat phang HorizontalUp co do cao Y THAP NHAT (khong chon nham mat ban/giuong cao).
    /// 2. Mat phang cao hon san > elevatedObstacleThreshold (0.16m): tu dong phan loai la do vat that (ban/giuong/ghe that),
    ///    doi mau cam/do canh bao va sinh OBB vat can thuc (IsRealObstacle = true) keo tu san len toi do cao mat do.
    /// 3. Dam may diem dac trung 3D (ARPointCloudManager): thu thap cac diem 3D lo lung trong khoang [y_floor+0.14m, y_floor+1.45m]
    ///    de phat hien vat can thuc ke ca khi khong co Depth API hoac vat can khong tao thanh mat phang phang.
    /// </summary>
    public class RoomPlaneTracker : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARPointCloudManager pointCloudManager;

        [Header("Nguong phan loai san vs vat can thuc")]
        [Tooltip("Dien tich toi thieu (m^2) de mot mat phang ngang duoc coi la san chinh.")]
        [SerializeField] private float minFloorArea = 0.20f;

        [Tooltip("Khoang cach thang dung toi thieu (m) tu camera xuong mat phang de uu tien nhan la san (tranh nhan nham mat ban/ke bep).")]
        [SerializeField] private float minCameraHeightAboveFloor = 0.60f;

        [Tooltip("Chenh lech do cao toi da (m) giua cac manh cung thuoc mat san.")]
        [SerializeField] private float floorElevationTolerance = 0.14f;

        [Tooltip("Mat phang ngang cao hon san qua nguong nay (m) duoc coi la mat do vat thuc te (ban, giuong, ghe).")]
        [SerializeField] private float elevatedObstacleMinHeight = 0.15f;

        [Header("Vat lieu phan biet truc quan: Xanh = San trong, Cam/Do = Do that, Xanh nhat = Tuong")]
        [SerializeField] private Material floorPlaneMaterial;
        [SerializeField] private Material obstaclePlaneMaterial;
        [SerializeField] private Material wallPlaneMaterial;

        [Header("Dam may diem 3D phat hien vat can thuc (hoat dong tren moi may ARCore)")]
        [SerializeField] private float minFeatureHeightAboveFloor = 0.14f;
        [SerializeField] private float maxFeatureHeightAboveFloor = 1.45f;
        [SerializeField] private int featurePointObstacleThreshold = 6;

        private readonly List<ARPlane> m_FloorPlanes = new List<ARPlane>();
        private readonly List<ARPlane> m_ElevatedObstaclePlanes = new List<ARPlane>();
        private readonly List<ARPlane> m_VerticalPlanes = new List<ARPlane>();
        private readonly List<Vector2> m_PrimaryFloorBoundaryXZ = new List<Vector2>();
        private readonly List<PlacedItemOBB> m_AutoRealObstacles = new List<PlacedItemOBB>();

        private const int MaxStoredFeaturePoints = 600;
        private readonly Vector3[] m_FeaturePoints = new Vector3[MaxStoredFeaturePoints];
        private int m_FeaturePointWriteIdx;
        private int m_FeaturePointCount;
        private bool m_ShowPlaneVisuals = true;
        private bool m_HasEstablishedFloor;
        private float m_LastEstablishedFloorY;

        public event Action<float> OnFloorElevationDropped;

        public ARPlane PrimaryFloorPlane { get; private set; }
        public bool HasFloorPlane => PrimaryFloorPlane != null;
        public bool HasEstablishedFloor => m_HasEstablishedFloor;
        public bool HasAnyFloor => PrimaryFloorPlane != null || m_HasEstablishedFloor;
        public float FloorY { get; private set; }
        public bool ShowPlaneVisuals => m_ShowPlaneVisuals;
        public int AutoRealObstacleCount => m_AutoRealObstacles.Count;
        public int TrackedElevatedFeatureCount => m_FeaturePointCount;
        public IReadOnlyList<Vector2> PrimaryFloorBoundaryXZ => m_PrimaryFloorBoundaryXZ;
        public IReadOnlyList<ARPlane> VerticalWallPlanes => m_VerticalPlanes;
        public IReadOnlyList<PlacedItemOBB> AutoRealObstacles => m_AutoRealObstacles;

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (planeManager == null) planeManager = FindAnyObjectByType<ARPlaneManager>();
            if (pointCloudManager == null) pointCloudManager = FindAnyObjectByType<ARPointCloudManager>();
        }

        private void OnEnable()
        {
            if (planeManager != null)
                planeManager.trackablesChanged.AddListener(OnPlanesChanged);
            if (pointCloudManager != null)
                pointCloudManager.trackablesChanged.AddListener(OnPointCloudsChanged);
        }

        private void OnDisable()
        {
            if (planeManager != null)
                planeManager.trackablesChanged.RemoveListener(OnPlanesChanged);
            if (pointCloudManager != null)
                pointCloudManager.trackablesChanged.RemoveListener(OnPointCloudsChanged);
        }

        private void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            RefreshPlaneLists();
        }

        private void OnPointCloudsChanged(ARTrackablesChangedEventArgs<ARPointCloud> args)
        {
            if (!HasAnyFloor) return;

            foreach (var pc in args.added)
                IngestPointCloud(pc);
            foreach (var pc in args.updated)
                IngestPointCloud(pc);
        }

        private void IngestPointCloud(ARPointCloud pc)
        {
            if (pc == null || !pc.positions.HasValue) return;
            var positions = pc.positions.Value;
            var confidences = pc.confidenceValues;
            bool hasConf = confidences.HasValue && confidences.Value.Length == positions.Length;

            float yMin = FloorY + minFeatureHeightAboveFloor;
            float yMax = FloorY + maxFeatureHeightAboveFloor;

            for (int i = 0; i < positions.Length; i++)
            {
                if (hasConf && confidences.Value[i] < 0.25f)
                    continue;
                Vector3 pt = positions[i];
                if (pt.y < yMin || pt.y > yMax)
                    continue;

                m_FeaturePoints[m_FeaturePointWriteIdx] = pt;
                m_FeaturePointWriteIdx = (m_FeaturePointWriteIdx + 1) % MaxStoredFeaturePoints;
                if (m_FeaturePointCount < MaxStoredFeaturePoints)
                    m_FeaturePointCount++;
            }
        }

        public void TogglePlaneVisuals()
        {
            SetPlaneVisualsVisible(!m_ShowPlaneVisuals);
        }

        public void SetPlaneVisualsVisible(bool visible)
        {
            m_ShowPlaneVisuals = visible;
            RefreshPlaneLists();
        }

        /// <summary>
        /// Ghi nhan nhanh cao do san uoc luong tu PlaneEstimated tren nen gach trang bong (khi ARKit chua dung xong da giac ARPlane).
        /// </summary>
        public void RegisterEstimatedFloorElevation(float estimatedFloorY)
        {
            if (PrimaryFloorPlane != null) return;
            if (!m_HasEstablishedFloor)
            {
                m_HasEstablishedFloor = true;
                m_LastEstablishedFloorY = estimatedFloorY;
                FloorY = estimatedFloorY;
            }
            else if (estimatedFloorY < m_LastEstablishedFloorY - 0.05f)
            {
                m_LastEstablishedFloorY = estimatedFloorY;
                FloorY = estimatedFloorY;
                OnFloorElevationDropped?.Invoke(estimatedFloorY);
            }
        }

        /// <summary>
        /// Xoa sach du lieu mat phang va cao do san cu de quet lai tu dau (goi cung ARSession.Reset).
        /// </summary>
        public void ResetTrackedFloor()
        {
            PrimaryFloorPlane = null;
            m_HasEstablishedFloor = false;
            m_LastEstablishedFloorY = 0f;
            FloorY = 0f;
            m_FloorPlanes.Clear();
            m_ElevatedObstaclePlanes.Clear();
            m_VerticalPlanes.Clear();
            m_PrimaryFloorBoundaryXZ.Clear();
            m_AutoRealObstacles.Clear();
            m_FeaturePointCount = 0;
            m_FeaturePointWriteIdx = 0;
        }

        /// <summary>
        /// Kiem tra chieu cao tu camera xuong mat phang ngang co hop ly cho mat san hay khong (tranh chon nham mat ban/ke bep).
        /// </summary>
        public static bool IsLikelyFloorHeight(float cameraY, float planeY, float minCamAboveFloor = 0.60f, float maxCamAboveFloor = 2.60f)
        {
            float drop = cameraY - planeY;
            return drop >= minCamAboveFloor && drop <= maxCamAboveFloor;
        }

        /// <summary>
        /// Phan loai toan bo mat phang theo do cao:
        /// - Uu tien mat phang ARKit phan loai Floor hoac HorizontalUp nam duoi camera >= 0.60m va co do cao Y thap nhat -> SAN CHINH.
        /// - Cac mat phang HorizontalUp cao hon san > elevatedObstacleMinHeight -> VAT CAN THUC TU DONG (ban/giuong that).
        /// </summary>
        public void RefreshPlaneLists()
        {
            m_FloorPlanes.Clear();
            m_ElevatedObstaclePlanes.Clear();
            m_VerticalPlanes.Clear();
            m_AutoRealObstacles.Clear();
            if (planeManager == null) return;

            if (arCamera == null) arCamera = Camera.main;
            bool hasCam = arCamera != null;
            float camY = hasCam ? arCamera.transform.position.y : 0f;

            // Buoc 1: Tim do cao thap nhat trong cac mat phang ngang hop le (uu tien Floor ARKit & mat phang duoi camera >= 0.60m)
            float lowestSemanticFloorY = float.PositiveInfinity;
            float lowestLikelyFloorY = float.PositiveInfinity;
            float lowestAnyLargeY = float.PositiveInfinity;
            ARPlane fallbackAnyFloor = null;
            float fallbackLowestY = float.PositiveInfinity;

            foreach (var plane in planeManager.trackables)
            {
                if (plane == null) continue;
                if (plane.trackingState == TrackingState.None)
                {
                    SetPlaneVisualState(plane, false, null);
                    continue;
                }

                if (plane.alignment == PlaneAlignment.HorizontalUp)
                {
                    if (IsClassifiedRealFurniture(plane.classifications))
                    {
                        // Khong de mat ban/ghe lo mau xanh san
                        SetPlaneVisualState(plane, m_ShowPlaneVisuals, obstaclePlaneMaterial);
                        continue;
                    }

                    float area = plane.size.x * plane.size.y;
                    float y = plane.transform.position.y;
                    bool likelyFloor = !hasCam || IsLikelyFloorHeight(camY, y, minCameraHeightAboveFloor);

                    if (likelyFloor && y < fallbackLowestY)
                    {
                        fallbackLowestY = y;
                        fallbackAnyFloor = plane;
                    }
                    else if (fallbackAnyFloor == null && area >= 0.45f && y < fallbackLowestY)
                    {
                        fallbackLowestY = y;
                        fallbackAnyFloor = plane;
                    }

                    if ((plane.classifications & PlaneClassifications.Floor) != 0 && y < lowestSemanticFloorY)
                        lowestSemanticFloorY = y;
                    if (likelyFloor && area >= minFloorArea && y < lowestLikelyFloorY)
                        lowestLikelyFloorY = y;
                    if (area >= 0.45f && y < lowestAnyLargeY)
                        lowestAnyLargeY = y;
                }
                else if (plane.alignment == PlaneAlignment.Vertical)
                {
                    m_VerticalPlanes.Add(plane);
                    ApplyVerticalWallVisual(plane);
                }
                else
                {
                    SetPlaneVisualState(plane, false, null);
                }
            }

            float lowestY = !float.IsPositiveInfinity(lowestLikelyFloorY) ? lowestLikelyFloorY : lowestAnyLargeY;
            if (!float.IsPositiveInfinity(lowestSemanticFloorY))
                lowestY = float.IsPositiveInfinity(lowestY) ? lowestSemanticFloorY : Mathf.Min(lowestY, lowestSemanticFloorY);

            if (float.IsPositiveInfinity(lowestY))
            {
                if (fallbackAnyFloor == null)
                {
                    PrimaryFloorPlane = null;
                    m_PrimaryFloorBoundaryXZ.Clear();
                    // Giu nguyen cao do san da xac lap (m_HasEstablishedFloor / FloorY) de khong bi ket quet lai tren gach bong
                    return;
                }
                lowestY = fallbackLowestY;
            }

            // Buoc 2: Chon manh san lon nhat trong dai do cao [lowestY, lowestY + floorElevationTolerance]
            ARPlane bestFloor = null;
            float bestFloorScore = -1f;
            int autoObsId = -5000;

            foreach (var plane in planeManager.trackables)
            {
                if (plane == null || plane.trackingState == TrackingState.None)
                    continue;
                if (plane.alignment != PlaneAlignment.HorizontalUp)
                    continue;

                float y = plane.transform.position.y;
                float area = plane.size.x * plane.size.y;
                bool semanticFurniture = IsClassifiedRealFurniture(plane.classifications);
                bool semanticFloor = (plane.classifications & PlaneClassifications.Floor) != 0;

                if (!semanticFurniture && (semanticFloor || y <= lowestY + floorElevationTolerance))
                {
                    m_FloorPlanes.Add(plane);
                    ApplyPlaneVisualMaterial(plane, isObstacle: false);
                    float score = area + (semanticFloor ? 2.0f : 0f);
                    if (score > bestFloorScore)
                    {
                        bestFloorScore = score;
                        bestFloor = plane;
                    }
                }
                else if ((semanticFurniture || y >= lowestY + elevatedObstacleMinHeight) && area >= 0.04f)
                {
                    // Mat ban / mat giuong / mat ghe that cao hon san (hoac ARKit phan loai Table/Seat/Couch) -> OBB vat can thuc!
                    m_ElevatedObstaclePlanes.Add(plane);
                    ApplyPlaneVisualMaterial(plane, isObstacle: true);

                    WorldOBB obsObb = BuildElevatedObstacleOBB(plane, lowestY);
                    m_AutoRealObstacles.Add(new PlacedItemOBB
                    {
                        InstanceId = autoObsId--,
                        Obb = obsObb,
                        ClearanceFrontMeters = 0f,
                        ClearanceBackMeters = 0f,
                        ClearanceLeftMeters = 0f,
                        ClearanceRightMeters = 0f,
                        IsRealObstacle = true,
                        IsWalkway = false
                    });
                }
                else
                {
                    SetPlaneVisualState(plane, false, null);
                }
            }

            PrimaryFloorPlane = bestFloor ?? fallbackAnyFloor;
            float newFloorY = PrimaryFloorPlane != null ? PrimaryFloorPlane.transform.position.y : lowestY;
            FloorY = newFloorY;
            UpdateFloorBoundaryPolygon(PrimaryFloorPlane);

            if (PrimaryFloorPlane != null)
            {
                if (m_HasEstablishedFloor && newFloorY < m_LastEstablishedFloorY - 0.035f)
                {
                    m_LastEstablishedFloorY = newFloorY;
                    OnFloorElevationDropped?.Invoke(newFloorY);
                }
                else if (!m_HasEstablishedFloor)
                {
                    m_HasEstablishedFloor = true;
                    m_LastEstablishedFloorY = newFloorY;
                }
            }
        }

        /// <summary>
        /// Kiem tra mot ARPlane co thuoc mat san thuc te khong (loai bo mat ban/giuong cao hon san).
        /// </summary>
        public bool IsFloorPlane(ARPlane plane)
        {
            if (plane == null || plane.alignment != PlaneAlignment.HorizontalUp)
                return false;
            if (IsClassifiedRealFurniture(plane.classifications))
                return false;
            if ((plane.classifications & PlaneClassifications.Floor) != 0)
                return true;
            if (!HasAnyFloor)
                return arCamera == null || IsLikelyFloorHeight(arCamera.transform.position.y, plane.transform.position.y, minCameraHeightAboveFloor);
            return IsElevationOnFloor(plane.transform.position.y, FloorY, floorElevationTolerance);
        }

        public static bool IsClassifiedRealFurniture(PlaneClassifications c)
        {
            const PlaneClassifications furnitureMask =
                PlaneClassifications.Table | PlaneClassifications.Seat | PlaneClassifications.Couch;
            return (c & furnitureMask) != 0;
        }

        /// <summary>
        /// Kiem tra dam may diem dac trung 3D thuc te co nam day dac ben trong hop bao OBB ung vien khong.
        /// Dung de chan dat do ao xuyen vao chan ghe/ban/thung hang thuc te ngay ca tren may khong co Depth API.
        /// </summary>
        public bool HasRealFeaturePointObstacle(in WorldOBB candidateObb, out int hitCount)
        {
            hitCount = CountPointsInsideOBB(
                m_FeaturePoints, m_FeaturePointCount, candidateObb, FloorY + minFeatureHeightAboveFloor, 0.03f);
            return hitCount >= featurePointObstacleThreshold;
        }

        /// <summary>
        /// Ham tinh thuan tuy (phuc vu ca runtime lan Unit Test C# EditMode).
        /// </summary>
        public static bool IsElevationOnFloor(float planeY, float floorY, float tolerance = 0.14f)
        {
            return Mathf.Abs(planeY - floorY) <= tolerance;
        }

        public static bool IsElevatedRealObstacle(float planeY, float floorY, float minHeight = 0.16f)
        {
            return planeY >= floorY + minHeight;
        }

        public static int CountPointsInsideOBB(
            Vector3[] points,
            int count,
            in WorldOBB obb,
            float minWorldY,
            float insetMargin = 0.03f)
        {
            if (points == null || count <= 0) return 0;
            float hx = Mathf.Max(0.02f, obb.HalfExtents.x - insetMargin);
            float hy = Mathf.Max(0.02f, obb.HalfExtents.y - insetMargin);
            float hz = Mathf.Max(0.02f, obb.HalfExtents.z - insetMargin);

            int hits = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = points[i];
                if (p.y < minWorldY) continue;
                Vector3 d = p - obb.Center;
                if (Mathf.Abs(Vector3.Dot(d, obb.AxisX)) <= hx &&
                    Mathf.Abs(Vector3.Dot(d, obb.AxisY)) <= hy &&
                    Mathf.Abs(Vector3.Dot(d, obb.AxisZ)) <= hz)
                {
                    hits++;
                }
            }
            return hits;
        }

        private static WorldOBB BuildElevatedObstacleOBB(ARPlane plane, float floorY)
        {
            float topY = plane.transform.position.y + 0.05f;
            float height = Mathf.Max(0.20f, topY - floorY);
            Vector3 planeCenter = plane.center;
            Vector3 obbCenter = new Vector3(planeCenter.x, floorY + 0.5f * height, planeCenter.z);

            Vector3 fwd = plane.transform.forward;
            fwd.y = 0f;
            Quaternion flatRot = fwd.sqrMagnitude > 1e-5f
                ? Quaternion.LookRotation(fwd.normalized, Vector3.up)
                : Quaternion.identity;

            return new WorldOBB
            {
                Center = obbCenter,
                AxisX = flatRot * Vector3.right,
                AxisY = Vector3.up,
                AxisZ = flatRot * Vector3.forward,
                HalfExtents = new Vector3(
                    Mathf.Max(0.10f, plane.size.x * 0.5f),
                    0.5f * height,
                    Mathf.Max(0.10f, plane.size.y * 0.5f))
            };
        }

        private static void SetPlaneVisualState(ARPlane plane, bool visible, Material mat)
        {
            if (plane == null) return;
            // Phai tat/bat ca ARPlaneMeshVisualizer de AR Foundation khong tu dong bat lai MeshRenderer moi khung hinh
            ARPlaneMeshVisualizer vis = plane.GetComponent<ARPlaneMeshVisualizer>();
            if (vis != null)
                vis.enabled = visible;

            MeshRenderer mr = plane.GetComponent<MeshRenderer>();
            if (mr == null) return;
            if (visible && mat != null)
                mr.sharedMaterial = mat;
            mr.enabled = visible;
        }

        private void ApplyPlaneVisualMaterial(ARPlane plane, bool isObstacle)
        {
            Material targetMat = isObstacle ? obstaclePlaneMaterial : floorPlaneMaterial;
            SetPlaneVisualState(plane, m_ShowPlaneVisuals, targetMat);
        }

        private void ApplyVerticalWallVisual(ARPlane plane)
        {
            // Khong to xanh tuong/cua khi tat luoi mat phang, chi hien vien mong khi bat
            bool showWall = m_ShowPlaneVisuals && wallPlaneMaterial != null;
            SetPlaneVisualState(plane, showWall, wallPlaneMaterial);
        }

        public void UpdateFloorBoundaryPolygon(ARPlane plane)
        {
            m_PrimaryFloorBoundaryXZ.Clear();
            if (plane == null) return;

            var boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return;

            Transform planeTr = plane.transform;
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector3 localPt = new Vector3(boundary[i].x, 0f, boundary[i].y);
                Vector3 worldPt = planeTr.TransformPoint(localPt);
                m_PrimaryFloorBoundaryXZ.Add(new Vector2(worldPt.x, worldPt.z));
            }
        }

        public void GetPlaneBoundaryXZ(ARPlane plane, List<Vector2> outPoly)
        {
            outPoly.Clear();
            if (plane == null) return;

            var boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return;

            Transform planeTr = plane.transform;
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector3 worldPt = planeTr.TransformPoint(new Vector3(boundary[i].x, 0f, boundary[i].y));
                outPoly.Add(new Vector2(worldPt.x, worldPt.z));
            }
        }

        public static string GetSurfaceTypeName(ARPlane plane)
        {
            if (plane == null) return "HorizontalUp";
            return plane.alignment switch
            {
                PlaneAlignment.HorizontalUp => "HorizontalUp",
                PlaneAlignment.HorizontalDown => "HorizontalDown",
                PlaneAlignment.Vertical => "Vertical",
                _ => "Other"
            };
        }
    }
}
