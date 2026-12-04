#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;
using ARFurniture.Data;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Rendering;
using ARFurniture.Tracking;
using ARFurniture.UI;

namespace ARFurniture.Editor
{
    /// <summary>
    /// Cong cu Unity Editor ho tro cau hinh URP (ARBackgroundRendererFeature), XR Plug-in Management (ARCore),
    /// tao 6 Prefab noi that + Scene AR hoan chinh va build tu dong ra tep ARFurniturePlacement.apk.
    /// </summary>
    public static class ARFurnitureSceneBuilder
    {
        private const string ModelsDir = "Assets/Models/ARFurniture";
        private const string MaterialsDir = "Assets/Materials/ARFurniture";
        private const string PrefabsDir = "Assets/Prefabs/ARFurniture";
        private const string SettingsDir = "Assets/Settings";
        private const string XRSettingsDir = "Assets/XR/Settings";
        private const string ScenesDir = "Assets/Scenes";
        private const string ScenePath = "Assets/Scenes/ARFurnitureDemo.unity";

        private static readonly Dictionary<string, Color> DefaultColors = new Dictionary<string, Color>
        {
            { "sofa_3seat",   new Color(0.34f, 0.42f, 0.47f, 1f) },
            { "coffee_table", new Color(0.56f, 0.41f, 0.28f, 1f) },
            { "armchair",     new Color(0.68f, 0.54f, 0.36f, 1f) },
            { "tv_cabinet",   new Color(0.46f, 0.33f, 0.23f, 1f) },
            { "dining_table", new Color(0.62f, 0.46f, 0.30f, 1f) },
            { "bookshelf",    new Color(0.50f, 0.38f, 0.27f, 1f) },
        };

        [MenuItem("AR Furniture/1. Create Prefabs & AR Demo Scene")]
        public static void CreatePrefabsAndDemoScene()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(SettingsDir);
            EnsureFolder(ScenesDir);
            AssetDatabase.Refresh();

            // 1. Cau hinh URP kem ARBackgroundRendererFeature de hien thi hinh camera AR
            SetupURPWithARBackground();

            // 2. Tao 6 Prefab noi that tu mo hinh .obj va Metadata JSON
            List<GameObject> furniturePrefabs = BuildFurniturePrefabs();

            // 3. Tao Prefab hien thi mat phang san AR
            GameObject planePrefab = BuildPlaneVisualPrefab();

            // 4. Tao Scene AR moi voi day du AR Session, XR Origin va TrackedPoseDriver chuan Mobile AR
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject sessionObj = new GameObject("AR Session");
            sessionObj.AddComponent<ARSession>();
            sessionObj.AddComponent<ARInputManager>();

            GameObject originObj = new GameObject("XR Origin");
            XROrigin xrOrigin = originObj.AddComponent<XROrigin>();
            GameObject camOffset = new GameObject("Camera Offset");
            camOffset.transform.SetParent(originObj.transform, false);

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(camOffset.transform, false);

            Camera arCam = camObj.AddComponent<Camera>();
            arCam.clearFlags = CameraClearFlags.Color;
            arCam.backgroundColor = Color.black;
            arCam.nearClipPlane = 0.1f;
            arCam.farClipPlane = 20f;
            camObj.AddComponent<AudioListener>();

            ARCameraManager camManager = camObj.AddComponent<ARCameraManager>();
            camObj.AddComponent<ARCameraBackground>();
            AROcclusionManager occlusionManager = camObj.AddComponent<AROcclusionManager>();

            // Cau hinh TrackedPoseDriver giong chuan XROriginCreateUtil cua AR Foundation 6
            TrackedPoseDriver poseDriver = camObj.AddComponent<TrackedPoseDriver>();
            var posAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            poseDriver.positionInput = new InputActionProperty(posAction);
            poseDriver.rotationInput = new InputActionProperty(rotAction);

            xrOrigin.CameraFloorOffsetObject = camOffset;
            xrOrigin.Camera = arCam;

            ARPlaneManager planeManager = originObj.AddComponent<ARPlaneManager>();
            planeManager.planePrefab = planePrefab;

            ARRaycastManager raycastManager = originObj.AddComponent<ARRaycastManager>();
            ARAnchorManager anchorManager = originObj.AddComponent<ARAnchorManager>();

            // 5. Tao Directional Light + DepthOcclusionSetup (Environmental HDR + Early-Z)
            GameObject lightObj = new GameObject("Directional Light");
            lightObj.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light dirLight = lightObj.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.shadows = LightShadows.Soft;
            DepthOcclusionSetup depthSetup = lightObj.AddComponent<DepthOcclusionSetup>();
            SetSerializedRef(depthSetup, "cameraManager", camManager);
            SetSerializedRef(depthSetup, "occlusionManager", occlusionManager);

            // 6. Tao EventSystem
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<StandaloneInputModule>();

            // 7. Tao ARFurnitureManager va noi du 7 component he thong
            GameObject mgrObj = new GameObject("ARFurnitureManager");
            RoomPlaneTracker tracker = mgrObj.AddComponent<RoomPlaneTracker>();
            ConstraintPlacementSolver solver = mgrObj.AddComponent<ConstraintPlacementSolver>();
            ExperimentModeSwitcher switcher = mgrObj.AddComponent<ExperimentModeSwitcher>();
            ExperimentMetricsLogger logger = mgrObj.AddComponent<ExperimentMetricsLogger>();
            ARRulerController ruler = mgrObj.AddComponent<ARRulerController>();
            FurniturePlacementController controller = mgrObj.AddComponent<FurniturePlacementController>();
            ARFurnitureHUD hud = mgrObj.AddComponent<ARFurnitureHUD>();

            SetSerializedRef(tracker, "planeManager", planeManager);

            SetSerializedRef(ruler, "arCamera", arCam);
            SetSerializedRef(ruler, "cameraManager", camManager);
            SetSerializedRef(ruler, "occlusionManager", occlusionManager);
            SetSerializedRef(ruler, "raycastManager", raycastManager);
            SetSerializedRef(ruler, "metricsLogger", logger);

            SetSerializedRef(controller, "raycastManager", raycastManager);
            SetSerializedRef(controller, "anchorManager", anchorManager);
            SetSerializedRef(controller, "planeTracker", tracker);
            SetSerializedRef(controller, "solver", solver);
            SetSerializedRef(controller, "modeSwitcher", switcher);
            SetSerializedRef(controller, "metricsLogger", logger);
            SetSerializedRef(controller, "arRuler", ruler);
            SetSerializedObjectList(controller, "furniturePrefabs", furniturePrefabs);

            SetSerializedRef(hud, "placementController", controller);
            SetSerializedRef(hud, "modeSwitcher", switcher);
            SetSerializedRef(hud, "metricsLogger", logger);
            SetSerializedRef(hud, "arRuler", ruler);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();

            Debug.Log($"[ARFurnitureSceneBuilder] Da tao xong {furniturePrefabs.Count} Prefab va Scene {ScenePath}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "AR Furniture Setup",
                    $"Da tao xong {furniturePrefabs.Count} Prefab, URP ARBackground va Scene:\n{ScenePath}",
                    "OK");
            }
        }

        [MenuItem("AR Furniture/2. Configure Android ARCore Build Settings")]
        public static void ConfigureAndroidBuildSettings()
        {
            SetupAndroidARCoreXR();

            PlayerSettings.companyName = "HCMUS_K2024";
            PlayerSettings.productName = "AR Furniture Placement";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.hcmus.arfurniture");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.useCustomKeystore = false;

            // ARCore on dinh nhat voi OpenGLES3 tren da so dien thoai Android
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            AssetDatabase.SaveAssets();
            Debug.Log("[ARFurnitureSceneBuilder] Da cau hinh xong Android ARCore (API 24, IL2CPP ARM64, OpenGLES3).");

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Android ARCore Settings",
                    "Da tu dong bat Google ARCore Loader, URP ARBackground, API 24, IL2CPP ARM64, OpenGLES3.",
                    "OK");
            }
        }

        /// <summary>
        /// Diem vao batchmode: dung toan bo tai nguyen, cau hinh ARCore/URP va xuat thang tep .apk.
        /// </summary>
        [MenuItem("AR Furniture/3. Build Android APK")]
        public static void BuildAndroidApkBatch()
        {
            CreatePrefabsAndDemoScene();
            ConfigureAndroidBuildSettings();

            string envOut = System.Environment.GetEnvironmentVariable("AR_APK_OUTPUT_PATH");
            string apkPath;
            if (!string.IsNullOrEmpty(envOut))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(envOut));
                apkPath = envOut;
            }
            else
            {
                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string buildsDir = Path.GetFullPath(Path.Combine(projectRoot, "..", "builds"));
                Directory.CreateDirectory(buildsDir);
                apkPath = Path.Combine(buildsDir, "ARFurniturePlacement.apk");
            }

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            Debug.Log($"[ARFurnitureSceneBuilder] Bat dau build Android APK tai: {apkPath}");
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[ARFurnitureSceneBuilder] BUILD THANH CONG: {apkPath} ({summary.totalSize / (1024f * 1024f):F2} MB, {summary.totalTime.TotalSeconds:F1}s)");
                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[ARFurnitureSceneBuilder] BUILD THAT BAI: {summary.result} (errors={summary.totalErrors})");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        private static void SetupURPWithARBackground()
        {
            EnsureFolder(SettingsDir);

            string rendererPath = $"{SettingsDir}/ARFurnitureURPRenderer.asset";
            string urpAssetPath = $"{SettingsDir}/ARFurnitureURPAsset.asset";

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, rendererPath);
            }

            // Dam bao da gan ARBackgroundRendererFeature de camera AR hien thi dung tren URP
            bool hasArBg = false;
            if (rendererData.rendererFeatures != null)
            {
                foreach (var feat in rendererData.rendererFeatures)
                {
                    if (feat is ARBackgroundRendererFeature)
                    {
                        hasArBg = true;
                        break;
                    }
                }
            }

            if (!hasArBg)
            {
                ARBackgroundRendererFeature bgFeature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
                bgFeature.name = "ARBackgroundRendererFeature";
                AssetDatabase.AddObjectToAsset(bgFeature, rendererData);

                SerializedObject so = new SerializedObject(rendererData);
                SerializedProperty featuresProp = so.FindProperty("m_RendererFeatures");
                SerializedProperty mapProp = so.FindProperty("m_RendererFeatureMap");
                int idx = featuresProp.arraySize;
                featuresProp.InsertArrayElementAtIndex(idx);
                featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue = bgFeature;
                if (mapProp != null)
                {
                    mapProp.InsertArrayElementAtIndex(idx);
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(bgFeature, out _, out long localId))
                        mapProp.GetArrayElementAtIndex(idx).longValue = localId;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rendererData);
            }

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, urpAssetPath);
            }

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            int prevQuality = QualitySettings.GetQualityLevel();
            for (int q = 0; q < QualitySettings.names.Length; q++)
            {
                QualitySettings.SetQualityLevel(q, false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(prevQuality, false);
            AssetDatabase.SaveAssets();
        }

        private static void SetupAndroidARCoreXR()
        {
            EnsureFolder("Assets/XR");
            EnsureFolder(XRSettingsDir);

            // 1. Tao/nap XRGeneralSettingsPerBuildTarget va dang ky vao EditorBuildSettings
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perBuildTarget) ||
                perBuildTarget == null)
            {
                string generalPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
                perBuildTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(generalPath);
                if (perBuildTarget == null)
                {
                    perBuildTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perBuildTarget, generalPath);
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perBuildTarget, true);
            }

            if (!perBuildTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perBuildTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);

            if (!perBuildTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            XRGeneralSettings androidGeneral = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            androidGeneral.InitManagerOnStart = true;

            XRManagerSettings androidManager = perBuildTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            string loaderType = typeof(ARCoreLoader).FullName;
            if (!XRPackageMetadataStore.IsLoaderAssigned(loaderType, BuildTargetGroup.Android))
            {
                bool assigned = XRPackageMetadataStore.AssignLoader(androidManager, loaderType, BuildTargetGroup.Android);
                Debug.Log($"[ARFurnitureSceneBuilder] Gan ARCoreLoader cho Android: {assigned}");
            }

            // 2. Cau hinh ARCoreSettings (ARCore Required, Depth Optional de tuong thich nhieu may Android)
            string arcoreSettingsPath = $"{XRSettingsDir}/ARCoreSettings.asset";
            ARCoreSettings arcoreSettings = AssetDatabase.LoadAssetAtPath<ARCoreSettings>(arcoreSettingsPath);
            if (arcoreSettings == null)
            {
                arcoreSettings = ScriptableObject.CreateInstance<ARCoreSettings>();
                AssetDatabase.CreateAsset(arcoreSettings, arcoreSettingsPath);
            }
            arcoreSettings.requirement = ARCoreSettings.Requirement.Required;
            arcoreSettings.depth = ARCoreSettings.Requirement.Optional;
            ARCoreSettings.currentSettings = arcoreSettings;

            EditorUtility.SetDirty(perBuildTarget);
            EditorUtility.SetDirty(androidGeneral);
            EditorUtility.SetDirty(androidManager);
            EditorUtility.SetDirty(arcoreSettings);
            AssetDatabase.SaveAssets();
        }

        private static List<GameObject> BuildFurniturePrefabs()
        {
            List<GameObject> result = new List<GameObject>();
            FurnitureCatalog catalog = FurnitureMetadata.LoadCatalog();
            if (catalog == null || catalog.items == null) return result;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            foreach (var item in catalog.items)
            {
                string objPath = $"{ModelsDir}/{item.id}.obj";
                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(objPath);

                string matPath = $"{MaterialsDir}/{item.id}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(litShader);
                    Color col = DefaultColors.TryGetValue(item.id, out Color c) ? c : new Color(0.55f, 0.45f, 0.35f, 1f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                    else mat.color = col;
                    AssetDatabase.CreateAsset(mat, matPath);
                }

                GameObject root = new GameObject(item.id);
                FurnitureMetadata metaComp = root.AddComponent<FurnitureMetadata>();
                metaComp.ApplyFromMetadata(item);

                if (modelAsset != null)
                {
                    GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                    visual.transform.SetParent(root.transform, false);
                    visual.transform.localPosition = Vector3.zero;
                    visual.transform.localRotation = Quaternion.identity;
                    visual.transform.localScale = Vector3.one;
                    foreach (var r in visual.GetComponentsInChildren<MeshRenderer>())
                        r.sharedMaterial = mat;
                }
                else
                {
                    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.transform.SetParent(root.transform, false);
                    box.transform.localPosition = metaComp.localCenter;
                    box.transform.localScale = metaComp.halfExtents * 2f;
                    box.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    Object.DestroyImmediate(box.GetComponent<Collider>());
                }

                string prefabPath = $"{PrefabsDir}/{item.id}.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                if (saved != null) result.Add(saved);
            }
            return result;
        }

        private static GameObject BuildPlaneVisualPrefab()
        {
            string matPath = $"{MaterialsDir}/ARPlaneTranslucent.mat";
            Material planeMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (planeMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                planeMat = new Material(sh);
                Color c = new Color(0.11f, 0.58f, 0.44f, 0.25f);
                if (planeMat.HasProperty("_BaseColor")) planeMat.SetColor("_BaseColor", c);
                else planeMat.color = c;

                if (planeMat.HasProperty("_Surface"))
                {
                    planeMat.SetFloat("_Surface", 1f);
                    planeMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    planeMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    planeMat.SetInt("_ZWrite", 0);
                    planeMat.renderQueue = (int)RenderQueue.Transparent;
                }
                AssetDatabase.CreateAsset(planeMat, matPath);
            }

            GameObject go = new GameObject("ARPlaneVisual");
            go.AddComponent<ARPlane>();
            go.AddComponent<ARPlaneMeshVisualizer>();
            go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = planeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            string prefabPath = $"{PrefabsDir}/ARPlaneVisual.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return saved;
        }

        private static void SetSerializedRef(Object target, string fieldName, Object value)
        {
            if (target == null || value == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectList(Object target, string fieldName, List<GameObject> items)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = items.Count;
                for (int i = 0; i < items.Count; i++)
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
#endif
