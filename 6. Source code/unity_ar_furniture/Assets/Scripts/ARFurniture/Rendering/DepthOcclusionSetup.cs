using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARFurniture.Rendering
{
    /// <summary>
    /// Cong doan 4 (Muc 3.3.3):
    /// 1. Mo rong BasicLightEstimation (arfoundation-samples) sang Environmental HDR
    ///    (huong/cuong do nguon sang chinh + 9 he so Spherical Harmonics).
    /// 2. Cau hinh AROcclusionManager (Depth Occlusion Early-Z) va nap texture do sau D_t
    ///    tuong thich shader OcclusionSimpleLit / AttachDepthTexture (DepthLab).
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class DepthOcclusionSetup : MonoBehaviour
    {
        private static readonly int DepthTexPropId = Shader.PropertyToID("_CurrentDepthTexture");
        private static readonly int DisplayMatPropId = Shader.PropertyToID("_DepthDisplayMatrix");

        [Header("Tham chieu AR Foundation")]
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private AROcclusionManager occlusionManager;

        [Header("Cau hinh anh sang HDR & Che khuat")]
        [SerializeField] private bool enableHdrLighting = true;
        [SerializeField] private bool enableDepthOcclusion = true;
        [SerializeField] private float defaultDirectionalIntensity = 1.0f;

        [Tooltip("Danh sach material su dung DepthLab custom shader (neu khong dung URP AR Background Occlusion).")]
        [SerializeField] private Material[] customDepthMaterials;

        private Light m_MainLight;

        public bool IsDepthSupported =>
            occlusionManager != null &&
            occlusionManager.descriptor != null &&
            occlusionManager.descriptor.environmentDepthImageSupported != Supported.Unsupported;

        private void Awake()
        {
            m_MainLight = GetComponent<Light>();
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
        }

        private void OnEnable()
        {
            ConfigureLightAndOcclusion();
            if (cameraManager != null)
                cameraManager.frameReceived += OnCameraFrameReceived;
        }

        private void OnDisable()
        {
            if (cameraManager != null)
                cameraManager.frameReceived -= OnCameraFrameReceived;
        }

        public void ConfigureLightAndOcclusion()
        {
            if (cameraManager != null)
            {
                cameraManager.requestedLightEstimation = enableHdrLighting
                    ? (LightEstimation.MainLightDirection |
                       LightEstimation.MainLightIntensity |
                       LightEstimation.AmbientSphericalHarmonics |
                       LightEstimation.AmbientIntensity |
                       LightEstimation.AmbientColor)
                    : LightEstimation.None;
            }

            if (occlusionManager != null)
            {
                occlusionManager.requestedEnvironmentDepthMode = enableDepthOcclusion
                    ? EnvironmentDepthMode.Best
                    : EnvironmentDepthMode.Disabled;
                occlusionManager.requestedOcclusionPreferenceMode = enableDepthOcclusion
                    ? OcclusionPreferenceMode.PreferEnvironmentOcclusion
                    : OcclusionPreferenceMode.NoOcclusion;
            }
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            if (enableHdrLighting)
                ApplyLightEstimation(args.lightEstimation);

            if (enableDepthOcclusion && occlusionManager != null && customDepthMaterials != null)
            {
                Texture depthTex = occlusionManager.environmentDepthTexture;
                if (depthTex != null)
                {
                    Matrix4x4 displayMat = args.displayMatrix.GetValueOrDefault(Matrix4x4.identity);
                    for (int i = 0; i < customDepthMaterials.Length; i++)
                    {
                        if (customDepthMaterials[i] == null) continue;
                        customDepthMaterials[i].SetTexture(DepthTexPropId, depthTex);
                        customDepthMaterials[i].SetMatrix(DisplayMatPropId, displayMat);
                    }
                }
            }
        }

        private void ApplyLightEstimation(ARLightEstimationData lightData)
        {
            if (m_MainLight == null) return;

            // 1. Nguon sang dinh huong chinh (Environmental HDR)
            // Dam bao huong den luon chieu xuong san it nhat ~20 do (y <= -0.35) de bong do URP khong bi mat/keo dai vo han
            if (lightData.mainLightDirection.HasValue)
            {
                Vector3 dir = lightData.mainLightDirection.Value;
                if (dir.sqrMagnitude > 1e-4f)
                {
                    dir.Normalize();
                    if (dir.y > -0.35f)
                    {
                        dir.y = -0.35f;
                        dir.Normalize();
                    }
                    m_MainLight.transform.rotation = Quaternion.LookRotation(dir);
                }
            }

            if (lightData.mainLightColor.HasValue)
            {
                m_MainLight.color = lightData.mainLightColor.Value;
            }
            else if (lightData.colorCorrection.HasValue)
            {
                m_MainLight.color = lightData.colorCorrection.Value;
            }

            if (lightData.averageMainLightBrightness.HasValue)
            {
                m_MainLight.intensity = Mathf.Clamp(lightData.averageMainLightBrightness.Value, 0.25f, 2.5f);
            }
            else if (lightData.mainLightIntensityLumens.HasValue)
            {
                // Chuan hoa luong quang thong sang he so intensity phu hop URP
                m_MainLight.intensity = Mathf.Clamp(lightData.mainLightIntensityLumens.Value / 1000f, 0.25f, 2.5f);
            }
            else if (lightData.averageBrightness.HasValue)
            {
                m_MainLight.intensity = Mathf.Clamp(lightData.averageBrightness.Value, 0.25f, 2.0f);
            }
            else
            {
                m_MainLight.intensity = defaultDirectionalIntensity;
            }

            // 2. Anh sang moi truong xung quanh bang 9 he so Spherical Harmonics (SH bac 2)
            if (lightData.ambientSphericalHarmonics.HasValue)
            {
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientProbe = lightData.ambientSphericalHarmonics.Value;
            }
        }
    }
}

