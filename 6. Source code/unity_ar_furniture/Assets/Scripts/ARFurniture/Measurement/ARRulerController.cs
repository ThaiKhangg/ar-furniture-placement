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
    /// <summary>
    /// Cong doan 3 - Thuat toan 3.5 (AR Ruler v2):
    /// Doc ban do do sau D_t tu ARCore Depth API (AROcclusionManager), loc trung vi cua so 3x3,
    /// chieu nguoc sang toa do 3D bang noi tai camera K^-1, co du phong sang ARRaycastManager,
    /// va cho phep chon moc chuan groundtruth ngay tren UI de tinh & luu sai so thuc (cm) vao CSV.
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

        [Header("Hien thi thuoc do 3D")]
        [SerializeField] private LineRenderer rulerLine;
        [SerializeField] private float lineWidth = 0.008f;
        [SerializeField] private Color lineColor = new Color(0.11f, 0.72f, 0.45f, 1f);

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

        public bool HasMeasurement => m_HasPointA && m_HasPointB;
        public float LastDistanceMeters { get; private set; }
        public float LastErrorCm { get; private set; }
        public bool LastUsedDepthApi { get; private set; }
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

            EnsureLineRenderer();
        }

        public void CycleGroundtruthPreset()
        {
            if (groundtruthPresetsMeters == null || groundtruthPresetsMeters.Length == 0) return;
            m_PresetIndex = (m_PresetIndex + 1) % groundtruthPresetsMeters.Length;
            if (HasMeasurement)
                LastErrorCm = Mathf.Abs(LastDistanceMeters - SelectedGroundtruthMeters) * 100f;
        }

        public bool TryPickScreenPoint(Vector2 screenPos)
        {
            if (!TryGetWorldPoint(screenPos, out Vector3 worldPt, out bool usedDepth))
                return false;

            LastUsedDepthApi = usedDepth;

            if (!m_HasPointA || m_HasPointB)
            {
                m_PointA = worldPt;
                m_HasPointA = true;
                m_HasPointB = false;
                LastDistanceMeters = 0f;
                LastErrorCm = 0f;
                UpdateVisuals();
            }
            else
            {
                m_PointB = worldPt;
                m_HasPointB = true;
                LastDistanceMeters = Vector3.Distance(m_PointA, m_PointB);
                float gt = SelectedGroundtruthMeters;
                LastErrorCm = Mathf.Abs(LastDistanceMeters - gt) * 100f;
                UpdateVisuals();

                if (metricsLogger != null)
                    metricsLogger.LogRulerMeasurement(LastDistanceMeters, gt, usedDepth);
            }
            return true;
        }

        public void ClearMeasurement()
        {
            m_HasPointA = false;
            m_HasPointB = false;
            LastDistanceMeters = 0f;
            LastErrorCm = 0f;
            if (rulerLine != null) rulerLine.positionCount = 0;
        }

        public bool TryGetWorldPoint(Vector2 screenPos, out Vector3 worldPoint, out bool usedDepthApi)
        {
            if (TryUnprojectFromDepthMap(screenPos, out worldPoint))
            {
                usedDepthApi = true;
                return true;
            }

            usedDepthApi = false;
            if (raycastManager != null &&
                raycastManager.Raycast(screenPos, m_RaycastHits, TrackableType.PlaneWithinPolygon))
            {
                worldPoint = m_RaycastHits[0].pose.position;
                return true;
            }

            worldPoint = Vector3.zero;
            return false;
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
            if (rulerLine != null) return;
            GameObject go = new GameObject("ARRulerLine");
            go.transform.SetParent(transform, false);
            rulerLine = go.AddComponent<LineRenderer>();
            rulerLine.useWorldSpace = true;
            rulerLine.startWidth = lineWidth;
            rulerLine.endWidth = lineWidth;
            rulerLine.material = new Material(Shader.Find("Sprites/Default"));
            rulerLine.startColor = lineColor;
            rulerLine.endColor = lineColor;
            rulerLine.positionCount = 0;
        }

        private void UpdateVisuals()
        {
            if (rulerLine == null) return;
            if (m_HasPointA && m_HasPointB)
            {
                rulerLine.positionCount = 2;
                rulerLine.SetPosition(0, m_PointA);
                rulerLine.SetPosition(1, m_PointB);
            }
            else
            {
                rulerLine.positionCount = 0;
            }
        }
    }
}
