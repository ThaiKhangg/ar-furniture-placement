using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Experiment;
using ARFurniture.Tracking;

namespace ARFurniture.Measurement
{
    public enum RulerMeasurementSource
    {
        Raycast = 0,
        DepthApi = 1,
        LiDARMesh = 2
    }

    public struct SpanFitAssessment
    {
        public string ItemId;
        public string DisplayName;
        public float MeasuredSpanMeters;
        public float ItemFullWidthMeters;
        public float ItemFullHeightMeters;
        public float ItemFullDepthMeters;
        public bool FitsAtFullScale;
        public bool CanFitByScaling;
        public float SuggestedScale;
        public float MarginOrShortfallCm;
        public Vector3 SuggestedDimsMeters;
    }

    /// <summary>
    /// Cong doan 3 - Thuat toan 3.5 (AR Ruler v4.1 - da nen tang Android ARCore + iOS ARKit / LiDAR):
    /// - Uu tien nguon do theo do chinh xac: (1) LiDAR 3D Mesh tren iPhone Pro, (2) Depth API loc trung vi 3x3
    ///   ket hop displayMatrix + tia camera P_t, (3) du phong ARRaycastManager tren mat phang.
    /// - Ho tro chon moc groundtruth de ghi sai so (cm) vao CSV.
    /// - Noi truc tiep ket qua do khe trong (d_AB) voi bai toan chon & tinh chinh kich thuoc noi that:
    ///   danh gia mon dang chon vua 1:1 hay can thu nho trong [s_min, 1:1], va goi y cac mon vua nguyen ban 1:1.
    /// </summary>
    public class ARRulerController : MonoBehaviour
    {
        [Header("Thanh phan AR Foundation")]
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARCameraGeometryInfo cameraGeometry;
        [SerializeField] private LiDARMeshObstacleProvider lidarMeshProvider;

        [Header("Hien thi thuoc do 3D")]
        [SerializeField] private LineRenderer rulerLine;
        [SerializeField] private float lineWidth = 0.0042f;
        [SerializeField] private Color lineColor = new Color(0.12f, 0.92f, 0.60f, 1f);

        [Header("Cac moc do chuan (met) de danh gia sai so tren may that")]
        [SerializeField] private float[] groundtruthPresetsMeters = { 0.50f, 0.80f, 1.00f, 1.20f, 1.50f, 2.00f, 2.50f, 3.00f };

        private readonly List<ARRaycastHit> m_RaycastHits = new List<ARRaycastHit>();
        private readonly float[] m_MedianBuffer = new float[9];
        private readonly byte[] m_FloatBytes = new byte[4];

        private int m_PresetIndex = 2; // Mac dinh 1.00 m
        private bool m_HasPointA;
        private bool m_HasPointB;
        private Vector3 m_PointA;
        private Vector3 m_PointB;
        private float m_LastPickTime = -10f;
        private LineRenderer m_BackLine;
        private GameObject m_MarkerA;
        private GameObject m_MarkerB;
        private bool m_VisualsVisible = true;
        private bool m_HasLivePreview;
        private Vector3 m_LivePreviewPoint;
        private float m_LivePreviewSpanMeters;

        private const float MinTapIntervalSec = 0.22f;
        public const float MinValidSpanMeters = 0.05f;
        public const float DotMarkerDiameterMeters = 0.018f;

        public bool HasMeasurement => m_HasPointA && m_HasPointB;
        public bool HasPointAOnly => m_HasPointA && !m_HasPointB;
        public bool HasLivePreview => m_VisualsVisible && HasPointAOnly && m_HasLivePreview;
        public Vector3 PointA => m_PointA;
        public Vector3 PointB => m_PointB;
        public Vector3 LivePreviewPoint => m_LivePreviewPoint;
        public float LivePreviewSpanMeters => m_LivePreviewSpanMeters;
        public Vector3 MidpointWorld => 0.5f * (m_PointA + m_PointB);
        public Vector3 ActiveMidpointWorld => HasMeasurement
            ? MidpointWorld
            : (HasLivePreview ? 0.5f * (m_PointA + m_LivePreviewPoint) : m_PointA);
        public float LastDistanceMeters { get; private set; }
        public float HorizontalSpanMeters => HasMeasurement
            ? Vector2.Distance(new Vector2(m_PointA.x, m_PointA.z), new Vector2(m_PointB.x, m_PointB.z))
            : 0f;
        public float PrimarySpanMeters => HorizontalSpanMeters > MinValidSpanMeters ? HorizontalSpanMeters : LastDistanceMeters;
        public bool HasSignificantHeightDelta => HasMeasurement && Mathf.Abs(LastDistanceMeters - PrimarySpanMeters) >= 0.04f;
        public bool VisualsVisible => m_VisualsVisible;
        public float SpanAlignYawDeg => HasMeasurement ? ComputeSpanAlignYawDeg(m_PointA, m_PointB) : 0f;
        public float LastErrorCm { get; private set; }
        public bool LastUsedDepthApi { get; private set; }
        public RulerMeasurementSource LastSource { get; private set; } = RulerMeasurementSource.Raycast;

        public string LastSourceLabel => LastSource switch
        {
            RulerMeasurementSource.LiDARMesh => "LiDAR Mesh",
            RulerMeasurementSource.DepthApi => "Depth API",
            _ => "Raycast"
        };

        public float SelectedGroundtruthMeters =>
            (groundtruthPresetsMeters != null && groundtruthPresetsMeters.Length > 0)
                ? groundtruthPresetsMeters[m_PresetIndex % groundtruthPresetsMeters.Length]
                : 1.00f;

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (cameraGeometry == null) cameraGeometry = FindAnyObjectByType<ARCameraGeometryInfo>();
            if (lidarMeshProvider == null) lidarMeshProvider = FindAnyObjectByType<LiDARMeshObstacleProvider>();

            EnsureLineRenderer();
        }

        public void CycleGroundtruthPreset()
        {
            if (groundtruthPresetsMeters == null || groundtruthPresetsMeters.Length == 0) return;
            m_PresetIndex = (m_PresetIndex + 1) % groundtruthPresetsMeters.Length;
            if (HasMeasurement)
                LastErrorCm = Mathf.Abs(LastDistanceMeters - SelectedGroundtruthMeters) * 100f;
        }

        public bool TryPickScreenCenter()
        {
            return TryPickScreenPoint(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        }

        /// <summary>
        /// Cap nhat day do keo truc tiep theo thoi gian thuc tu Diem A den tam ngam giua man hinh (kieu Apple Measure).
        /// </summary>
        public void UpdateLivePreviewFromScreenCenter()
        {
            if (!m_VisualsVisible || !HasPointAOnly)
            {
                if (m_HasLivePreview)
                {
                    m_HasLivePreview = false;
                    m_LivePreviewSpanMeters = 0f;
                    UpdateVisuals();
                }
                return;
            }

            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (TryGetWorldPoint(center, out Vector3 curPt, out _))
            {
                float dHoriz = Vector2.Distance(new Vector2(m_PointA.x, m_PointA.z), new Vector2(curPt.x, curPt.z));
                float d3d = Vector3.Distance(m_PointA, curPt);
                m_LivePreviewPoint = curPt;
                m_LivePreviewSpanMeters = dHoriz > MinValidSpanMeters ? dHoriz : d3d;
                m_HasLivePreview = d3d >= 0.02f;
            }
            else
            {
                m_HasLivePreview = false;
                m_LivePreviewSpanMeters = 0f;
            }
            UpdateVisuals();
        }

        public bool TryPickScreenPoint(Vector2 screenPos)
        {
            if (Time.realtimeSinceStartup - m_LastPickTime < MinTapIntervalSec)
                return false;

            if (!TryGetWorldPoint(screenPos, out Vector3 worldPt, out RulerMeasurementSource source))
                return false;

            m_LastPickTime = Time.realtimeSinceStartup;
            LastSource = source;
            LastUsedDepthApi = source == RulerMeasurementSource.DepthApi || source == RulerMeasurementSource.LiDARMesh;

            if (!m_HasPointA || m_HasPointB)
            {
                m_PointA = worldPt;
                m_HasPointA = true;
                m_HasPointB = false;
                m_HasLivePreview = false;
                m_LivePreviewSpanMeters = 0f;
                LastDistanceMeters = 0f;
                LastErrorCm = 0f;
                UpdateVisuals();
            }
            else
            {
                float dist = Vector3.Distance(m_PointA, worldPt);
                // Bo qua cu cham dup sat diem A (< 5cm) de khong lam nhieu file CSV thuoc do
                if (dist < MinValidSpanMeters)
                    return false;

                m_PointB = worldPt;
                m_HasPointB = true;
                m_HasLivePreview = false;
                m_LivePreviewSpanMeters = 0f;
                LastDistanceMeters = dist;
                float gt = SelectedGroundtruthMeters;
                LastErrorCm = Mathf.Abs(LastDistanceMeters - gt) * 100f;
                UpdateVisuals();

                if (metricsLogger != null)
                    metricsLogger.LogRulerMeasurement(LastDistanceMeters, gt, LastSourceLabel);
            }
            return true;
        }

        public void ClearMeasurement()
        {
            m_HasPointA = false;
            m_HasPointB = false;
            m_HasLivePreview = false;
            m_LivePreviewSpanMeters = 0f;
            LastDistanceMeters = 0f;
            LastErrorCm = 0f;
            if (rulerLine != null)
            {
                rulerLine.positionCount = 0;
                rulerLine.enabled = false;
            }
            if (m_BackLine != null)
            {
                m_BackLine.positionCount = 0;
                m_BackLine.enabled = false;
            }
            if (m_MarkerA != null) m_MarkerA.SetActive(false);
            if (m_MarkerB != null) m_MarkerB.SetActive(false);
        }

        public void RefreshVisuals()
        {
            EnsureLineRenderer();
            UpdateVisuals();
        }

        public void SetVisualsVisible(bool visible)
        {
            if (m_VisualsVisible == visible) return;
            m_VisualsVisible = visible;
            UpdateVisuals();
        }

        public bool TryGetWorldPoint(Vector2 screenPos, out Vector3 worldPoint, out RulerMeasurementSource source)
        {
            // Uu tien 1: Luoi 3D LiDAR (iPhone Pro / iPad Pro) - chinh xac ca tuong trang tron
            if (lidarMeshProvider != null && lidarMeshProvider.IsLiDARAvailable && arCamera != null)
            {
                Ray ray = arCamera.ScreenPointToRay(screenPos);
                if (lidarMeshProvider.TryRaycastLiDARMesh(ray, out worldPoint, 10.0f))
                {
                    source = RulerMeasurementSource.LiDARMesh;
                    return true;
                }
            }

            // Uu tien 2: Ban do do sau Depth API (Android ARCore Depth / iOS Scene Depth)
            if (TryUnprojectFromDepthMap(screenPos, out worldPoint))
            {
                source = RulerMeasurementSource.DepthApi;
                return true;
            }

            // Uu tien 3: Raycast mat phang ARPlane (da giac xac nhan -> uoc luong tren gach trang bong)
            source = RulerMeasurementSource.Raycast;
            if (raycastManager != null)
            {
                if (raycastManager.Raycast(screenPos, m_RaycastHits, TrackableType.PlaneWithinPolygon) && m_RaycastHits.Count > 0)
                {
                    worldPoint = m_RaycastHits[0].pose.position;
                    return true;
                }
                if (raycastManager.Raycast(screenPos, m_RaycastHits, TrackableType.PlaneWithinBounds | TrackableType.PlaneEstimated) && m_RaycastHits.Count > 0)
                {
                    worldPoint = m_RaycastHits[0].pose.position;
                    return true;
                }
            }

            worldPoint = Vector3.zero;
            return false;
        }

        /// <summary>
        /// Tinh goc xoay quanh truc +Y (do) sao cho truc chieu rong cuc bo (+X) cua mon noi that
        /// song song voi doan khe vua do (A -> B) tren mat phang ngang XZ.
        /// </summary>
        public static float ComputeSpanAlignYawDeg(Vector3 pointA, Vector3 pointB)
        {
            Vector2 d = new Vector2(pointB.x - pointA.x, pointB.z - pointA.z);
            if (d.sqrMagnitude < 1e-6f)
                return 0f;
            d.Normalize();
            // Trong Unity: Quaternion.Euler(0, yaw, 0) * Vector3.right = (cos(yaw), 0, -sin(yaw))
            return Mathf.Repeat(Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg, 360f);
        }

        /// <summary>
        /// Doi chieu kich thuoc thuc 1:1 cua mot mon noi that voi doan khe thuc te vua do (measuredSpanMeters).
        /// Tra ve trang thai vua nguyen ban 1:1, can thu nho (trong [minScale, maxScale]), hay khe qua hep.
        /// </summary>
        public static SpanFitAssessment EvaluateFitForSpan(
            string itemId,
            string displayName,
            Vector3 fullDimsMeters,
            float measuredSpanMeters,
            float minScale,
            float maxScale = 1.0f)
        {
            float fullW = Mathf.Max(0.05f, fullDimsMeters.x);
            float span = Mathf.Max(0f, measuredSpanMeters);
            float clampedMin = Mathf.Clamp(minScale, 0.20f, maxScale);
            float diffCm = (span - fullW) * 100f;

            // Vua nguyen ban 1:1 (cho phep dung sai 5 mm)
            if (span + 0.005f >= fullW)
            {
                return new SpanFitAssessment
                {
                    ItemId = itemId,
                    DisplayName = displayName,
                    MeasuredSpanMeters = span,
                    ItemFullWidthMeters = fullW,
                    ItemFullHeightMeters = fullDimsMeters.y,
                    ItemFullDepthMeters = fullDimsMeters.z,
                    FitsAtFullScale = true,
                    CanFitByScaling = true,
                    SuggestedScale = maxScale,
                    MarginOrShortfallCm = Mathf.Max(0f, diffCm),
                    SuggestedDimsMeters = fullDimsMeters * maxScale
                };
            }

            float rawRatio = span / fullW;
            if (rawRatio + 0.002f >= clampedMin)
            {
                // Lam tron xuong muc 1% an toan de chieu rong sau thu nho <= khe do duoc
                float floored = Mathf.Floor(rawRatio * 100f) / 100f;
                float suggested = Mathf.Clamp(floored, clampedMin, maxScale);
                return new SpanFitAssessment
                {
                    ItemId = itemId,
                    DisplayName = displayName,
                    MeasuredSpanMeters = span,
                    ItemFullWidthMeters = fullW,
                    ItemFullHeightMeters = fullDimsMeters.y,
                    ItemFullDepthMeters = fullDimsMeters.z,
                    FitsAtFullScale = false,
                    CanFitByScaling = true,
                    SuggestedScale = suggested,
                    MarginOrShortfallCm = diffCm, // gia tri am: thieu bao nhieu cm o 1:1
                    SuggestedDimsMeters = fullDimsMeters * suggested
                };
            }

            return new SpanFitAssessment
            {
                ItemId = itemId,
                DisplayName = displayName,
                MeasuredSpanMeters = span,
                ItemFullWidthMeters = fullW,
                ItemFullHeightMeters = fullDimsMeters.y,
                ItemFullDepthMeters = fullDimsMeters.z,
                FitsAtFullScale = false,
                CanFitByScaling = false,
                SuggestedScale = clampedMin,
                MarginOrShortfallCm = diffCm,
                SuggestedDimsMeters = fullDimsMeters * clampedMin
            };
        }

        /// <summary>
        /// Tim tat ca chi so mon noi that trong danh muc vua nguyen ban ty le 1:1 voi khe do duoc,
        /// sap xep theo chieu rong giam dan (uu tien mon tan dung tot nhat khoang trong).
        /// </summary>
        public static List<int> FindCatalogIndicesFittingAtFullScale(IReadOnlyList<Vector3> catalogFullDims, float measuredSpanMeters)
        {
            var matches = new List<int>();
            if (catalogFullDims == null || measuredSpanMeters <= 0.05f)
                return matches;

            for (int i = 0; i < catalogFullDims.Count; i++)
            {
                if (catalogFullDims[i].x <= measuredSpanMeters + 0.005f)
                    matches.Add(i);
            }

            matches.Sort((a, b) => catalogFullDims[b].x.CompareTo(catalogFullDims[a].x));
            return matches;
        }

        private bool TryUnprojectFromDepthMap(Vector2 screenPos, out Vector3 worldPoint)
        {
            worldPoint = Vector3.zero;
            if (occlusionManager == null || cameraManager == null || arCamera == null)
                return false;

            if (!occlusionManager.TryAcquireEnvironmentDepthCpuImage(out XRCpuImage depthImage))
                return false;

            using (depthImage)
            {
                float uNorm = Mathf.Clamp01(screenPos.x / Mathf.Max(1, Screen.width));
                float vNorm = Mathf.Clamp01(screenPos.y / Mathf.Max(1, Screen.height));

                Matrix4x4 dispMat = cameraGeometry != null ? cameraGeometry.DisplayMatrix : Matrix4x4.identity;
                bool hasDisp = cameraGeometry != null && cameraGeometry.HasDisplayMatrix;
                if (!ARCameraGeometryInfo.ViewportToDepthPixel(
                    new Vector2(uNorm, vNorm), dispMat, hasDisp, depthImage.width, depthImage.height, out int depthX, out int depthY))
                {
                    return false;
                }

                float medianDepthMeters = SampleMedian3x3Meters(depthImage, depthX, depthY);
                if (medianDepthMeters <= 0.1f || medianDepthMeters > 8.0f)
                    return false;

                // Dung truc tiep tia camera da dong bo projectionMatrix (P_t tu K & displayMatrix) de chieu nguoc
                // dam bao chinh xac dong nhat cho ca man hinh doc/ngang tren ca Android ARCore va iOS ARKit
                Ray screenRay = arCamera.ScreenPointToRay(screenPos);
                Vector3 rayDirCam = arCamera.transform.InverseTransformDirection(screenRay.direction);
                if (rayDirCam.z <= 1e-4f)
                    return false;

                Vector3 camPt = rayDirCam * (medianDepthMeters / rayDirCam.z);
                worldPoint = arCamera.transform.TransformPoint(camPt);
                return true;
            }
        }

        private float SampleMedian3x3Meters(XRCpuImage depthImage, int cx, int cy)
        {
            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                int py = Mathf.Clamp(cy + dy, 0, depthImage.height - 1);
                for (int dx = -1; dx <= 1; dx++)
                {
                    int px = Mathf.Clamp(cx + dx, 0, depthImage.width - 1);
                    float d = ReadDepthPixelMeters(depthImage, px, py);
                    if (d > 0.1f && d < 10.0f)
                        m_MedianBuffer[count++] = d;
                }
            }

            if (count == 0) return 0f;
            Array.Sort(m_MedianBuffer, 0, count);
            return m_MedianBuffer[count / 2];
        }

        private float ReadDepthPixelMeters(XRCpuImage depthImage, int x, int y)
        {
            XRCpuImage.Plane plane = depthImage.GetPlane(0);
            int pixelStride = plane.pixelStride;
            int rowStride = plane.rowStride;
            NativeArray<byte> data = plane.data;

            int byteIndex = y * rowStride + x * pixelStride;
            if (byteIndex < 0 || byteIndex + pixelStride > data.Length)
                return 0f;

            if (depthImage.format == XRCpuImage.Format.DepthUint16 && pixelStride >= 2)
            {
                ushort mm = (ushort)(data[byteIndex] | (data[byteIndex + 1] << 8));
                return mm * 0.001f;
            }
            if (depthImage.format == XRCpuImage.Format.DepthFloat32 && pixelStride >= 4)
            {
                m_FloatBytes[0] = data[byteIndex];
                m_FloatBytes[1] = data[byteIndex + 1];
                m_FloatBytes[2] = data[byteIndex + 2];
                m_FloatBytes[3] = data[byteIndex + 3];
                return BitConverter.ToSingle(m_FloatBytes, 0);
            }
            return 0f;
        }

        private void EnsureLineRenderer()
        {
            if (m_BackLine == null)
            {
                GameObject bg = new GameObject("ARRulerBackLine");
                bg.transform.SetParent(transform, false);
                m_BackLine = bg.AddComponent<LineRenderer>();
                m_BackLine.useWorldSpace = true;
                m_BackLine.startWidth = lineWidth * 1.85f;
                m_BackLine.endWidth = lineWidth * 1.85f;
                m_BackLine.numCapVertices = 6;
                m_BackLine.material = new Material(Shader.Find("Sprites/Default"));
                Color darkBg = new Color(0.04f, 0.07f, 0.14f, 0.78f);
                m_BackLine.startColor = darkBg;
                m_BackLine.endColor = darkBg;
                m_BackLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_BackLine.receiveShadows = false;
                m_BackLine.positionCount = 0;
            }
            if (rulerLine == null)
            {
                GameObject go = new GameObject("ARRulerLine");
                go.transform.SetParent(transform, false);
                rulerLine = go.AddComponent<LineRenderer>();
                rulerLine.useWorldSpace = true;
                rulerLine.startWidth = lineWidth;
                rulerLine.endWidth = lineWidth;
                rulerLine.numCapVertices = 6;
                rulerLine.material = new Material(Shader.Find("Sprites/Default"));
                rulerLine.startColor = lineColor;
                rulerLine.endColor = lineColor;
                rulerLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rulerLine.receiveShadows = false;
                rulerLine.positionCount = 0;
            }
            if (m_MarkerA == null) m_MarkerA = CreateEndpointMarker("RulerMarkerA", new Color(0.10f, 0.90f, 0.56f, 1f));
            if (m_MarkerB == null) m_MarkerB = CreateEndpointMarker("RulerMarkerB", new Color(0.10f, 0.90f, 0.56f, 1f));
        }

        private GameObject CreateEndpointMarker(string markerName, Color accentColor)
        {
            // Dung 1 cham don nho gon (1.8cm) kieu Apple Measure kem vien toi manh 2mm de nhin ro ca tren gach trang
            GameObject root = new GameObject(markerName);
            root.transform.SetParent(transform, false);

            CreateFloorDisc(root.transform, "PinRim", DotMarkerDiameterMeters + 0.004f, 0.007f, new Color(0.05f, 0.08f, 0.16f, 0.85f));
            CreateFloorDisc(root.transform, "PinDot", DotMarkerDiameterMeters,          0.009f, Color.white);

            root.SetActive(false);
            return root;
        }

        private static Mesh s_DiscMesh;

        private static Mesh GetOrCreateFlatDiscMesh()
        {
            if (s_DiscMesh != null) return s_DiscMesh;
            const int segs = 28;
            Vector3[] verts = new Vector3[segs + 1];
            int[] tris = new int[segs * 3];
            verts[0] = Vector3.zero;
            for (int i = 0; i < segs; i++)
            {
                float a = (2f * Mathf.PI * i) / segs;
                verts[i + 1] = new Vector3(Mathf.Sin(a) * 0.5f, 0f, Mathf.Cos(a) * 0.5f);
                int next = (i + 1) % segs + 1;
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = next;
            }
            s_DiscMesh = new Mesh { name = "RulerFloorDiscMesh" };
            s_DiscMesh.vertices = verts;
            s_DiscMesh.triangles = tris;
            s_DiscMesh.RecalculateNormals();
            s_DiscMesh.RecalculateBounds();
            return s_DiscMesh;
        }

        private static void CreateFloorDisc(Transform parent, string name, float diameter, float yOffset, Color color)
        {
            // Dung luoi dia tron thuan (khong dung PrimitiveType.Cylinder de tranh loi strip CapsuleCollider tren iOS IL2CPP)
            GameObject disc = new GameObject(name);
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, yOffset, 0f);
            disc.transform.localScale = new Vector3(diameter, 1f, diameter);

            MeshFilter mf = disc.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateFlatDiscMesh();

            MeshRenderer mr = disc.AddComponent<MeshRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Cull")) m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void UpdateVisuals()
        {
            bool showA = m_VisualsVisible && m_HasPointA;
            bool showB = m_VisualsVisible && m_HasPointB;
            if (m_MarkerA != null)
            {
                m_MarkerA.SetActive(showA);
                if (showA) m_MarkerA.transform.position = m_PointA;
            }
            if (m_MarkerB != null)
            {
                m_MarkerB.SetActive(showB);
                if (showB) m_MarkerB.transform.position = m_PointB;
            }
            if (rulerLine == null) return;

            bool drawFinal = m_VisualsVisible && m_HasPointA && m_HasPointB;
            bool drawLive = m_VisualsVisible && HasPointAOnly && m_HasLivePreview;

            if (drawFinal || drawLive)
            {
                Vector3 endPt = drawFinal ? m_PointB : m_LivePreviewPoint;
                Vector3 aBack = m_PointA + Vector3.up * 0.006f;
                Vector3 bBack = endPt + Vector3.up * 0.006f;
                Vector3 aCore = m_PointA + Vector3.up * 0.008f;
                Vector3 bCore = endPt + Vector3.up * 0.008f;

                Color activeCol = drawFinal ? lineColor : new Color(1f, 1f, 1f, 0.92f);
                rulerLine.startColor = activeCol;
                rulerLine.endColor = activeCol;

                if (m_BackLine != null)
                {
                    m_BackLine.enabled = true;
                    m_BackLine.positionCount = 2;
                    m_BackLine.SetPosition(0, aBack);
                    m_BackLine.SetPosition(1, bBack);
                }
                rulerLine.enabled = true;
                rulerLine.positionCount = 2;
                rulerLine.SetPosition(0, aCore);
                rulerLine.SetPosition(1, bCore);
            }
            else
            {
                if (m_BackLine != null)
                {
                    m_BackLine.positionCount = 0;
                    m_BackLine.enabled = false;
                }
                rulerLine.positionCount = 0;
                rulerLine.enabled = false;
            }
        }
    }
}
