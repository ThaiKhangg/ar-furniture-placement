using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Experiment;

namespace ARFurniture.Measurement
{
    /// <summary>
    /// Cong doan 3 - Thuat toan 3.5 (AR Ruler):
    /// Doc ban do do sau D_t tu ARCore Depth API (AROcclusionManager), loc trung vi cua so 3x3,
    /// chieu nguoc sang toa do 3D bang noi tai camera K^-1 (tuong tu DepthSource.cs cua DepthLab),
    /// co co che du phong sang ARRaycastManager khi thiet bi khong ho tro Depth API.
    /// </summary>
    public class ARRulerController : MonoBehaviour
    {
        [Header("Thanh phan AR Foundation")]
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;

        [Header("Hien thi thuoc do 3D")]
        [SerializeField] private LineRenderer rulerLine;
        [SerializeField] private float lineWidth = 0.008f;
        [SerializeField] private Color lineColor = new Color(0.11f, 0.72f, 0.45f, 1f);

        private readonly List<ARRaycastHit> m_RaycastHits = new List<ARRaycastHit>();
        private readonly float[] m_MedianBuffer = new float[9];
        private readonly byte[] m_FloatBytes = new byte[4];

        private bool m_HasPointA;
        private bool m_HasPointB;
        private Vector3 m_PointA;
        private Vector3 m_PointB;

        public bool HasMeasurement => m_HasPointA && m_HasPointB;
        public float LastDistanceMeters { get; private set; }
        public bool LastUsedDepthApi { get; private set; }

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();

            EnsureLineRenderer();
        }

        /// <summary>
        /// Xu ly cham man hinh de chon diem A hoac diem B trong che do thuoc do AR Ruler.
        /// </summary>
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
                UpdateVisuals();
            }
            else
            {
                m_PointB = worldPt;
                m_HasPointB = true;
                LastDistanceMeters = Vector3.Distance(m_PointA, m_PointB);
                UpdateVisuals();

                if (metricsLogger != null)
                    metricsLogger.LogRulerMeasurement(LastDistanceMeters, 0f, usedDepth);
            }
            return true;
        }

        public void ClearMeasurement()
        {
            m_HasPointA = false;
            m_HasPointB = false;
            LastDistanceMeters = 0f;
            if (rulerLine != null) rulerLine.positionCount = 0;
        }

        /// <summary>
        /// Thuat toan 3.5: Uu tien doc D_t + loc trung vi 3x3 + chieu nguoc 3D bang K^-1;
        /// neu du lieu sau khong hop le thi tu dong fallback ve Raycast mat phang san.
        /// </summary>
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
                if (!cameraManager.TryGetIntrinsics(out XRCameraIntrinsics intrinsics))
                    return false;

                float uNorm = Mathf.Clamp01(screenPos.x / Mathf.Max(1, Screen.width));
                float vNorm = Mathf.Clamp01(screenPos.y / Mathf.Max(1, Screen.height));

                int depthX = Mathf.Clamp(Mathf.RoundToInt(uNorm * (depthImage.width - 1)), 0, depthImage.width - 1);
                // Anh depth cua camera goc tren-trai, man hinh Unity goc duoi-trai
                int depthY = Mathf.Clamp(Mathf.RoundToInt((1f - vNorm) * (depthImage.height - 1)), 0, depthImage.height - 1);

                float medianDepthMeters = SampleMedian3x3Meters(depthImage, depthX, depthY);
                if (medianDepthMeters <= 0.1f || medianDepthMeters > 8.0f)
                    return false;

                // Quy doi noi tai tu do phan giai anh camera sang do phan giai ban do do sau
                float scaleX = (float)depthImage.width / Mathf.Max(1, intrinsics.resolution.x);
                float scaleY = (float)depthImage.height / Mathf.Max(1, intrinsics.resolution.y);

                float fx = intrinsics.focalLength.x * scaleX;
                float fy = intrinsics.focalLength.y * scaleY;
                float cx = intrinsics.principalPoint.x * scaleX;
                float cy = intrinsics.principalPoint.y * scaleY;

                // Cong thuc chieu nguoc P_cam = z * K^-1 [u, v, 1]^T (dong bo voi DepthSource.ComputeVertex)
                float camX = (depthX - cx) * medianDepthMeters / Mathf.Max(fx, 1e-4f);
                float camY = -(depthY - cy) * medianDepthMeters / Mathf.Max(fy, 1e-4f);
                Vector3 camPoint = new Vector3(camX, camY, medianDepthMeters);

                worldPoint = arCamera.transform.TransformPoint(camPoint);
                return true;
            }
        }

        private float SampleMedian3x3Meters(XRCpuImage depthImage, int cx, int cy)
        {
            XRCpuImage.Plane plane = depthImage.GetPlane(0);
            NativeArray<byte> raw = plane.data;
            int rowStride = plane.rowStride;
            int pixelStride = plane.pixelStride;
            bool isFloat32 = depthImage.format == XRCpuImage.Format.DepthFloat32;

            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                int py = Mathf.Clamp(cy + dy, 0, depthImage.height - 1);
                for (int dx = -1; dx <= 1; dx++)
                {
                    int px = Mathf.Clamp(cx + dx, 0, depthImage.width - 1);
                    int byteIdx = py * rowStride + px * pixelStride;

                    float zMeters;
                    if (isFloat32)
                    {
                        m_FloatBytes[0] = raw[byteIdx];
                        m_FloatBytes[1] = raw[byteIdx + 1];
                        m_FloatBytes[2] = raw[byteIdx + 2];
                        m_FloatBytes[3] = raw[byteIdx + 3];
                        zMeters = BitConverter.ToSingle(m_FloatBytes, 0);
                    }
                    else
                    {
                        // DepthUint16 luu don vi milimet -> doi sang met (* 0.001)
                        ushort mm = (ushort)(raw[byteIdx] | (raw[byteIdx + 1] << 8));
                        zMeters = mm * 0.001f;
                    }

                    if (zMeters > 0.05f && !float.IsNaN(zMeters) && !float.IsInfinity(zMeters))
                        m_MedianBuffer[count++] = zMeters;
                }
            }

            if (count == 0) return 0f;
            Array.Sort(m_MedianBuffer, 0, count);
            return m_MedianBuffer[count / 2];
        }

        private void EnsureLineRenderer()
        {
            if (rulerLine != null) return;
            GameObject lineObj = new GameObject("ARRulerLine");
            lineObj.transform.SetParent(transform, false);
            rulerLine = lineObj.AddComponent<LineRenderer>();
            rulerLine.startWidth = lineWidth;
            rulerLine.endWidth = lineWidth;
            rulerLine.useWorldSpace = true;
            rulerLine.positionCount = 0;
            rulerLine.material = new Material(Shader.Find("Sprites/Default"));
            rulerLine.startColor = lineColor;
            rulerLine.endColor = lineColor;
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

