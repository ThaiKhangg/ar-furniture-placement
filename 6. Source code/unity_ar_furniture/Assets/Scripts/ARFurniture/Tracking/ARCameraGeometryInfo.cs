
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARFurniture.Tracking
{
    /// <summary>
    /// Y2: Doc va kiem chung truc tiep Tam chieu (Extrinsics V_t = T_cam^-1) va Mat phang chieu
    /// (Intrinsics K -> Off-axis Projection Matrix P_t + displayMatrix) cua camera ARCore / ARKit.
    /// Dong thoi cung cap ham doi chieu UV man hinh -> diem anh do sau chuan cho ca Android va iOS.
    /// </summary>
    public class ARCameraGeometryInfo : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARCameraManager cameraManager;

        public bool HasIntrinsics { get; private set; }
        public Vector2 FocalLengthPx { get; private set; }
        public Vector2 PrincipalPointPx { get; private set; }
        public Vector2Int SensorResolution { get; private set; }

        public bool HasDisplayMatrix { get; private set; }
        public Matrix4x4 DisplayMatrix { get; private set; } = Matrix4x4.identity;
        public bool HasNativeProjection { get; private set; }

        public float VerticalFovDeg { get; private set; }
        public float HorizontalFovDeg { get; private set; }
        public Vector2 OffAxisShiftNdc { get; private set; }
        public Vector3 OpticalCenterWorld { get; private set; }
        public Vector3 CameraEulerDeg { get; private set; }

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
        }

        private void OnEnable()
        {
            if (cameraManager != null)
                cameraManager.frameReceived += OnCameraFrameReceived;
        }

        private void OnDisable()
        {
            if (cameraManager != null)
                cameraManager.frameReceived -= OnCameraFrameReceived;
        }

        private void LateUpdate()
        {
            if (arCamera == null) return;

            OpticalCenterWorld = arCamera.transform.position;
            CameraEulerDeg = arCamera.transform.eulerAngles;

            Matrix4x4 p = arCamera.projectionMatrix;
            if (Mathf.Abs(p.m11) > 1e-4f)
                VerticalFovDeg = 2f * Mathf.Atan(1f / Mathf.Abs(p.m11)) * Mathf.Rad2Deg;
            if (Mathf.Abs(p.m00) > 1e-4f)
                HorizontalFovDeg = 2f * Mathf.Atan(1f / Mathf.Abs(p.m00)) * Mathf.Rad2Deg;

            // Thanh phan lech tam diem chinh (c_x, c_y) tren mat phang chieu NDC
            OffAxisShiftNdc = new Vector2(p.m02, p.m12);
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            if (args.displayMatrix.HasValue)
            {
                DisplayMatrix = args.displayMatrix.Value;
                HasDisplayMatrix = true;
            }
            if (args.projectionMatrix.HasValue)
            {
                HasNativeProjection = true;
            }
            if (cameraManager != null && cameraManager.TryGetIntrinsics(out XRCameraIntrinsics intr))
            {
                HasIntrinsics = true;
                FocalLengthPx = intr.focalLength;
                PrincipalPointPx = intr.principalPoint;
                SensorResolution = intr.resolution;
            }
        }

        /// <summary>
        /// Xay dung ma tran chieu phoi canh bat doi xung P_t tu ma tran noi tai K(fx, fy, cx, cy)
        /// (dung de kiem chung cong thuc Chuong 3 trong Unit Test C#).
        /// </summary>
        public static Matrix4x4 BuildOffAxisProjectionMatrix(
            float fx, float fy, float cx, float cy,
            float width, float height, float zNear, float zFar)
        {
            Matrix4x4 m = Matrix4x4.zero;
            m.m00 = (2f * fx) / Mathf.Max(1f, width);
            m.m02 = 1f - (2f * cx) / Mathf.Max(1f, width);
            m.m11 = (2f * fy) / Mathf.Max(1f, height);
            m.m12 = (2f * cy) / Mathf.Max(1f, height) - 1f;
            m.m22 = -(zFar + zNear) / Mathf.Max(1e-4f, zFar - zNear);
            m.m23 = -(2f * zFar * zNear) / Mathf.Max(1e-4f, zFar - zNear);
            m.m32 = -1f;
            return m;
        }

        /// <summary>
        /// Chieu rong hien thi (pixel) cua vat co chieu rong that realWidthMeters dat cach camera distanceMeters.
        /// w_px = fx * (w_real / z_c).
        /// </summary>
        public static float EstimateProjectedPixelWidth(float fxScreenPixels, float realWidthMeters, float distanceMeters)
        {
            if (distanceMeters <= 0.05f || fxScreenPixels <= 1f) return 0f;
            return fxScreenPixels * (realWidthMeters / distanceMeters);
        }

        /// <summary>
        /// Chuyen toa do viewport man hinh [0..1]x[0..1] sang toa do pixel (px, py) tren ban do do sau
        /// tuong thich ca Android ARCore (portrait/landscape) lan iOS ARKit bang displayMatrix.
        /// </summary>
        public static bool ViewportToDepthPixel(
            Vector2 viewportUV,
            Matrix4x4 displayMatrix,
            bool hasDisplayMatrix,
            int depthWidth,
            int depthHeight,
            out int px,
            out int py)
        {
            px = 0;
            py = 0;
            if (depthWidth <= 0 || depthHeight <= 0) return false;

            float du;
            float dv;
            if (hasDisplayMatrix)
            {
                // _UnityDisplayTransform (displayMatrix) trong ARCore/ARKit la row-major:
                // Shader chinh thuc dung: mul(float4(u, v, 1.0, 0.0), _UnityDisplayTransform).xy
                // Tuong duong v^T * M trong C# (m00/m10/m20 cho du, m01/m11/m21 cho dv)
                du = viewportUV.x * displayMatrix.m00 + viewportUV.y * displayMatrix.m10 + displayMatrix.m20;
                dv = viewportUV.x * displayMatrix.m01 + viewportUV.y * displayMatrix.m11 + displayMatrix.m21;
            }
            else
            {
                // Du phong khi chua co displayMatrix (vi du Editor Simulation)
                bool screenPortrait = Screen.height > Screen.width;
                bool depthLandscape = depthWidth > depthHeight;
                if (screenPortrait && depthLandscape)
                {
                    du = 1f - viewportUV.y;
                    dv = 1f - viewportUV.x;
                }
                else
                {
                    du = viewportUV.x;
                    dv = 1f - viewportUV.y;
                }
            }

            if (du < 0f || du > 1f || dv < 0f || dv > 1f)
                return false;

            px = Mathf.Clamp(Mathf.RoundToInt(du * (depthWidth - 1)), 0, depthWidth - 1);
            py = Mathf.Clamp(Mathf.RoundToInt(dv * (depthHeight - 1)), 0, depthHeight - 1);
            return true;
        }
    }
}
