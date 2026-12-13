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
using UnityEngine.XR.ARKit;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;
using UnityEngine.XR.Simulation;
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
        private const string TexturesDir = "Assets/Textures/ARFurniture";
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
            { "bed_double",   new Color(0.46f, 0.35f, 0.27f, 1f) },
            { "nightstand",   new Color(0.48f, 0.34f, 0.24f, 1f) },
        };

        [MenuItem("AR Furniture/1. Create Prefabs & AR Demo Scene")]
        public static void CreatePrefabsAndDemoScene()
        {
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(SettingsDir);
            EnsureFolder(ScenesDir);
            AssetDatabase.Refresh();
            ConfigureImportedNormalMaps();
            ARFurnitureUIEditorTools.ConfigureUISpriteAssets();

            // 1. Cau hinh URP kem ARBackgroundRendererFeature de hien thi hinh camera AR
            SetupURPWithARBackground();

            // 2. Tao 6 Prefab noi that tu mo hinh .obj va Metadata JSON
            List<GameObject> furniturePrefabs = BuildFurniturePrefabs();

            // 3. Tao Prefab va 3 vat lieu hien thi mat phang AR (luoi cham bi nhe tren san, khong to xanh dac tuong)
            Material floorPlaneMat = EnsureFloorDotGridMaterial(
                $"{MaterialsDir}/ARPlaneTranslucent.mat");
            Material obstaclePlaneMat = EnsureTranslucentPlaneMaterial(
                $"{MaterialsDir}/ARObstaclePlane.mat",
                new Color(0.95f, 0.30f, 0.14f, 0.22f));
            Material wallPlaneMat = EnsureTranslucentPlaneMaterial(
                $"{MaterialsDir}/ARWallPlane.mat",
                new Color(0.55f, 0.80f, 0.98f, 0.035f));
            GameObject planePrefab = BuildPlaneVisualPrefab(floorPlaneMat);
            MeshFilter lidarMeshPrefab = BuildLiDARMeshPrefab();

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
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

            ARPointCloudManager pointCloudManager = originObj.AddComponent<ARPointCloudManager>();
            ARRaycastManager raycastManager = originObj.AddComponent<ARRaycastManager>();
            ARAnchorManager anchorManager = originObj.AddComponent<ARAnchorManager>();

            // ARMeshManager (bat tu dong khi chay tren iPhone/iPad dong Pro co cam bien LiDAR; tu tat nhe tren may khong LiDAR)
            GameObject lidarObj = new GameObject("AR LiDAR Meshing");
            lidarObj.transform.SetParent(originObj.transform, false);
            lidarObj.transform.localScale = new Vector3(10f, 4f, 10f);
            ARMeshManager meshManager = lidarObj.AddComponent<ARMeshManager>();
            meshManager.meshPrefab = lidarMeshPrefab;
            meshManager.density = 0.5f;
            meshManager.normals = false;
            meshManager.tangents = false;
            meshManager.textureCoordinates = false;
            meshManager.colors = false;

            // 5. Tao Directional Light + DepthOcclusionSetup (Environmental HDR + Early-Z)
            GameObject lightObj = new GameObject("Directional Light");
            lightObj.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light dirLight = lightObj.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 0.78f;
            DepthOcclusionSetup depthSetup = lightObj.AddComponent<DepthOcclusionSetup>();
            SetSerializedRef(depthSetup, "cameraManager", camManager);
            SetSerializedRef(depthSetup, "occlusionManager", occlusionManager);

            // 6. Tao EventSystem
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<StandaloneInputModule>();

            // 7. Tao ARFurnitureManager va noi du cac thanh phan he thong (bao gom Y1-Y4)
            Material shadowCatcherMat = EnsureRealTimeShadowCatcherMaterial();
            GameObject mgrObj = new GameObject("ARFurnitureManager");
            ARCameraGeometryInfo cameraGeo = mgrObj.AddComponent<ARCameraGeometryInfo>();
            RoomPlaneTracker tracker = mgrObj.AddComponent<RoomPlaneTracker>();
            RoomModelBuilder roomModel = mgrObj.AddComponent<RoomModelBuilder>();
            LiDARMeshObstacleProvider lidarProvider = mgrObj.AddComponent<LiDARMeshObstacleProvider>();
            FloorShadowReceiver shadowReceiver = mgrObj.AddComponent<FloorShadowReceiver>();
            DimensionGizmoRenderer dimGizmo = mgrObj.AddComponent<DimensionGizmoRenderer>();
            WorldSpacePlacementGuides worldGuides = mgrObj.AddComponent<WorldSpacePlacementGuides>();
            ConstraintPlacementSolver solver = mgrObj.AddComponent<ConstraintPlacementSolver>();
            ExperimentModeSwitcher switcher = mgrObj.AddComponent<ExperimentModeSwitcher>();
            ExperimentMetricsLogger logger = mgrObj.AddComponent<ExperimentMetricsLogger>();
            ARRulerController ruler = mgrObj.AddComponent<ARRulerController>();
            FurniturePlacementController controller = mgrObj.AddComponent<FurniturePlacementController>();
            ARFurnitureHUD hud = mgrObj.AddComponent<ARFurnitureHUD>();

            SetSerializedRef(cameraGeo, "arCamera", arCam);
            SetSerializedRef(cameraGeo, "cameraManager", camManager);

            SetSerializedRef(tracker, "arCamera", arCam);
            SetSerializedRef(tracker, "planeManager", planeManager);
            SetSerializedRef(tracker, "pointCloudManager", pointCloudManager);
            SetSerializedRef(tracker, "floorPlaneMaterial", floorPlaneMat);
            SetSerializedRef(tracker, "obstaclePlaneMaterial", obstaclePlaneMat);
            SetSerializedRef(tracker, "wallPlaneMaterial", wallPlaneMat);

            SetSerializedRef(shadowReceiver, "arCamera", arCam);
            SetSerializedRef(shadowReceiver, "planeTracker", tracker);
            SetSerializedRef(shadowReceiver, "roomModel", roomModel);
            SetSerializedRef(shadowReceiver, "shadowReceiverMaterial", shadowCatcherMat);

            SetSerializedRef(lidarProvider, "meshManager", meshManager);
            SetSerializedRef(lidarProvider, "planeTracker", tracker);
            SetSerializedRef(lidarProvider, "roomModel", roomModel);

            SetSerializedRef(ruler, "arCamera", arCam);
            SetSerializedRef(ruler, "cameraManager", camManager);
            SetSerializedRef(ruler, "occlusionManager", occlusionManager);
            SetSerializedRef(ruler, "raycastManager", raycastManager);
            SetSerializedRef(ruler, "metricsLogger", logger);
            SetSerializedRef(ruler, "cameraGeometry", cameraGeo);
            SetSerializedRef(ruler, "lidarMeshProvider", lidarProvider);

            SetSerializedRef(controller, "arCamera", arCam);
            SetSerializedRef(controller, "raycastManager", raycastManager);
            SetSerializedRef(controller, "anchorManager", anchorManager);
            SetSerializedRef(controller, "occlusionManager", occlusionManager);
            SetSerializedRef(controller, "cameraGeometry", cameraGeo);
            SetSerializedRef(controller, "planeTracker", tracker);
            SetSerializedRef(controller, "roomModel", roomModel);
            SetSerializedRef(controller, "solver", solver);
            SetSerializedRef(controller, "modeSwitcher", switcher);
            SetSerializedRef(controller, "metricsLogger", logger);
            SetSerializedRef(controller, "arRuler", ruler);
            SetSerializedRef(controller, "dimensionGizmo", dimGizmo);
            SetSerializedRef(controller, "lidarMeshProvider", lidarProvider);
            SetSerializedRef(controller, "worldGuides", worldGuides);
            SetSerializedObjectList(controller, "furniturePrefabs", furniturePrefabs);

            SetSerializedRef(hud, "arCamera", arCam);
            SetSerializedRef(hud, "placementController", controller);
            SetSerializedRef(hud, "modeSwitcher", switcher);
            SetSerializedRef(hud, "metricsLogger", logger);
            SetSerializedRef(hud, "arRuler", ruler);
            SetSerializedRef(hud, "roomModel", roomModel);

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
            ApplyPortraitLockSettings();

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
        /// Cau hinh san build iOS (Apple ARKit, iOS 15+, ARM64, Metal, quyen Camera) de mo tren MacBook + Xcode build thang len iPhone 14.
        /// </summary>
        [MenuItem("AR Furniture/5. Configure iOS ARKit Build Settings")]
        public static void ConfigureIOSBuildSettings()
        {
            SetupIOSARKitXR();

            PlayerSettings.companyName = "HCMUS_K2024";
            PlayerSettings.productName = "AR Furniture Placement";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.hcmus.arfurniture");
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.cameraUsageDescription = "Ung dung can quyen Camera de quet khong gian AR va bo tri noi that 3D.";
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, 1); // ARM64
            EnsureScriptingDefine(NamedBuildTarget.iOS, "UNITY_XR_ARKIT_LOADER_ENABLED");
            ApplyPortraitLockSettings();

            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });

            AssetDatabase.SaveAssets();
            Debug.Log("[ARFurnitureSceneBuilder] Da cau hinh xong iOS ARKit (iOS 15+, IL2CPP ARM64, Metal).");

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "iOS ARKit Settings",
                    "Da tu dong bat Apple ARKit Loader, Metal, ARM64, iOS 15+ va Camera Usage Description.\nMo File -> Build Profiles -> iOS de xuat Xcode Project tren macOS.",
                    "OK");
            }
        }

        [MenuItem("AR Furniture/6. Build iOS Xcode Project (Run on macOS)")]
        public static void BuildIOSXcodeProjectBatch()
        {
            CreatePrefabsAndDemoScene();
            ConfigureIOSBuildSettings();

            string envOut = System.Environment.GetEnvironmentVariable("AR_IOS_XCODE_OUTPUT_DIR");
            string outDir = !string.IsNullOrEmpty(envOut)
                ? envOut
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds", "iOS_Xcode"));
            Directory.CreateDirectory(outDir);

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outDir,
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };

            // Dam bao ARKitBuildProcessor.loaderEnabled = true ke ca khi chay Unity CLI -batchmode
            ForceEnableARKitBuildProcessorFlag();

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result == BuildResult.Succeeded)
            {
                bool hasLibArkit = Directory.GetFiles(outDir, "libUnityARKit.a", SearchOption.AllDirectories).Length > 0;
                if (!hasLibArkit)
                {
                    Debug.LogError($"[ARFurnitureSceneBuilder] LOI NGHIEM TRONG: Thu muc Xcode khong chua libUnityARKit.a! Kiem tra Scripting Define UNITY_XR_ARKIT_LOADER_ENABLED.");
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                    return;
                }
                Debug.Log($"[ARFurnitureSceneBuilder] XUAT XCODE PROJECT THANH CONG (da xac thuc libUnityARKit.a): {outDir}");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[ARFurnitureSceneBuilder] XUAT XCODE THAT BAI: {report.summary.result}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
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
            urpAsset.useSRPBatcher = true;

            // Bat bong do mem thoi gian thuc (Y1) + OpaqueTexture 2xBilinear cho Kawase Blur Spatial Glass (Lop 3)
            SerializedObject urpSo = new SerializedObject(urpAsset);
            SetBoolProp(urpSo, "m_MainLightShadowsSupported", true);
            SetBoolProp(urpSo, "m_SoftShadowsSupported", true);
            SetIntProp(urpSo, "m_MainLightShadowmapResolution", 2048);
            SetFloatProp(urpSo, "m_ShadowDistance", 12.0f);
            SetIntProp(urpSo, "m_ShadowCascadeCount", 2);
            SetBoolProp(urpSo, "m_RequireOpaqueTexture", true);
            SetIntProp(urpSo, "m_OpaqueDownsampling", 1);
            urpSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(urpAsset);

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

            // 2. Cau hinh XR Simulation cho Standalone (chay thu ngay trong Unity Editor Play Mode tren laptop)
            if (!perBuildTarget.HasSettingsForBuildTarget(BuildTargetGroup.Standalone))
                perBuildTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (!perBuildTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);

            XRGeneralSettings standaloneGeneral = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            standaloneGeneral.InitManagerOnStart = true;

            XRManagerSettings standaloneManager = perBuildTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            string simLoaderType = typeof(SimulationLoader).FullName;
            if (!XRPackageMetadataStore.IsLoaderAssigned(simLoaderType, BuildTargetGroup.Standalone))
            {
                bool simAssigned = XRPackageMetadataStore.AssignLoader(standaloneManager, simLoaderType, BuildTargetGroup.Standalone);
                Debug.Log($"[ARFurnitureSceneBuilder] Gan SimulationLoader cho Laptop Play Mode: {simAssigned}");
            }

            // 3. Cau hinh ARCoreSettings (ARCore Required, Depth Optional de tuong thich nhieu may Android)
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
            EditorUtility.SetDirty(standaloneGeneral);
            EditorUtility.SetDirty(standaloneManager);
            EditorUtility.SetDirty(arcoreSettings);
            AssetDatabase.SaveAssets();
        }

        private static void SetupIOSARKitXR()
        {
            EnsureFolder("Assets/XR");
            EnsureFolder(XRSettingsDir);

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

            if (!perBuildTarget.HasSettingsForBuildTarget(BuildTargetGroup.iOS))
                perBuildTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.iOS);
            if (!perBuildTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.iOS))
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.iOS);

            XRGeneralSettings iosGeneral = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.iOS);
            iosGeneral.InitManagerOnStart = true;

            XRManagerSettings iosManager = perBuildTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.iOS);
            string arkitLoaderType = typeof(ARKitLoader).FullName;
            if (!XRPackageMetadataStore.IsLoaderAssigned(arkitLoaderType, BuildTargetGroup.iOS))
            {
                bool assigned = XRPackageMetadataStore.AssignLoader(iosManager, arkitLoaderType, BuildTargetGroup.iOS);
                Debug.Log($"[ARFurnitureSceneBuilder] Gan ARKitLoader cho iOS: {assigned}");
            }

            // Dam bao ARKitSettings yeu cau ARKit de PostProcessor ghi "arkit" vao Info.plist
            string arkitSettingsPath = $"{XRSettingsDir}/ARKitSettings.asset";
            UnityEditor.XR.ARKit.ARKitSettings arkitSettings = AssetDatabase.LoadAssetAtPath<UnityEditor.XR.ARKit.ARKitSettings>(arkitSettingsPath);
            if (arkitSettings == null)
            {
                arkitSettings = ScriptableObject.CreateInstance<UnityEditor.XR.ARKit.ARKitSettings>();
                AssetDatabase.CreateAsset(arkitSettings, arkitSettingsPath);
            }
            arkitSettings.requirement = UnityEditor.XR.ARKit.ARKitSettings.Requirement.Required;
            EditorUtility.SetDirty(arkitSettings);

            EditorUtility.SetDirty(perBuildTarget);
            EditorUtility.SetDirty(iosGeneral);
            EditorUtility.SetDirty(iosManager);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureScriptingDefine(NamedBuildTarget target, string symbol)
        {
            string current = PlayerSettings.GetScriptingDefineSymbols(target);
            var list = new List<string>(string.IsNullOrEmpty(current) ? System.Array.Empty<string>() : current.Split(';'));
            list.RemoveAll(string.IsNullOrWhiteSpace);
            if (!list.Contains(symbol))
            {
                list.Add(symbol);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
            }
        }

        private static void ForceEnableARKitBuildProcessorFlag()
        {
            var t = System.Type.GetType("UnityEditor.XR.ARKit.ARKitBuildProcessor, Unity.XR.ARKit.Editor");
            if (t != null)
            {
                var field = t.GetField("loaderEnabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (field != null) field.SetValue(null, true);
            }
        }

        private static void ApplyPortraitLockSettings()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
        }

        private static Material EnsureRealTimeShadowCatcherMaterial()
        {
            string matPath = $"{MaterialsDir}/ARShadowCatcher.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader sh = Shader.Find("ARFurniture/TransparentShadowReceiver");
            if (mat == null && sh != null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            if (mat != null && sh != null && mat.shader != sh)
            {
                mat.shader = sh;
            }
            if (mat != null)
            {
                if (mat.HasProperty("_ShadowColor"))
                    mat.SetColor("_ShadowColor", new Color(0.04f, 0.05f, 0.08f, 0.45f));
                if (mat.HasProperty("_EdgeFade"))
                    mat.SetFloat("_EdgeFade", 0.22f);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static void ConfigureImportedNormalMaps()
        {
            if (!Directory.Exists(TexturesDir)) return;
            string[] files = Directory.GetFiles(TexturesDir, "*_nor.jpg");
            foreach (string f in files)
            {
                string assetPath = f.Replace("\\", "/");
                TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (imp != null && imp.textureType != TextureImporterType.NormalMap)
                {
                    imp.textureType = TextureImporterType.NormalMap;
                    imp.maxTextureSize = 512;
                    imp.SaveAndReimport();
                }
            }
        }

        private static Material EnsureContactShadowMaterial()
        {
            string texPath = $"{TexturesDir}/contact_shadow.png";
            if (!File.Exists(texPath))
            {
                int sz = 128;
                Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                for (int y = 0; y < sz; y++)
                {
                    float ny = (y / (float)(sz - 1)) * 2f - 1f;
                    for (int x = 0; x < sz; x++)
                    {
                        float nx = (x / (float)(sz - 1)) * 2f - 1f;
                        // Bong tiep xuc ambient occlusion nhe ket hop voi bong do dong ARShadowCatcher
                        float rx = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(nx), 2.4f));
                        float ry = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(ny), 2.4f));
                        float alpha = rx * ry * 0.20f;
                        tex.SetPixel(x, y, new Color(0f, 0f, 0f, alpha));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
            }

            string matPath = $"{MaterialsDir}/ContactShadow.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Texture2D shadowTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (mat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
                mat = new Material(sh);
                if (mat.HasProperty("_Surface"))
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                }
                AssetDatabase.CreateAsset(mat, matPath);
            }
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
            }
            mat.renderQueue = (int)RenderQueue.Transparent - 2; // 2998: tren bong dong URP (2995) va san AR (2990)
            if (shadowTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", shadowTex);
                else mat.mainTexture = shadowTex;
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static List<GameObject> BuildFurniturePrefabs()
        {
            List<GameObject> result = new List<GameObject>();
            FurnitureCatalog catalog = FurnitureMetadata.LoadCatalog();
            if (catalog == null || catalog.items == null) return result;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material shadowMat = EnsureContactShadowMaterial();

            foreach (var item in catalog.items)
            {
                string objPath = $"{ModelsDir}/{item.id}.obj";
                string lod2Path = $"{ModelsDir}/{item.id}_lod2.obj";
                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(objPath);
                GameObject lod2Asset = AssetDatabase.LoadAssetAtPath<GameObject>(lod2Path);

                Texture2D diffTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{item.id}_diff.jpg");
                Texture2D normTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{item.id}_nor.jpg");

                string matPath = $"{MaterialsDir}/{item.id}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(litShader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }

                Color fallbackCol = DefaultColors.TryGetValue(item.id, out Color c) ? c : new Color(0.55f, 0.45f, 0.35f, 1f);
                if (diffTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", diffTex);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    else mat.color = Color.white;
                }
                else
                {
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", fallbackCol);
                    else mat.color = fallbackCol;
                }

                if (normTex != null && mat.HasProperty("_BumpMap"))
                {
                    mat.SetTexture("_BumpMap", normTex);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);

                GameObject root = new GameObject(item.id);
                FurnitureMetadata metaComp = root.AddComponent<FurnitureMetadata>();
                metaComp.ApplyFromMetadata(item);

                // Gan BoxCollider dung theo OBB de Physics.Raycast chon lai mon da dat
                BoxCollider bc = root.AddComponent<BoxCollider>();
                bc.center = metaComp.localCenter;
                bc.size = metaComp.halfExtents * 2f;

                if (modelAsset != null)
                {
                    GameObject lod0Obj = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                    lod0Obj.name = $"{item.id}_LOD0";
                    lod0Obj.transform.SetParent(root.transform, false);
                    lod0Obj.transform.localPosition = Vector3.zero;
                    lod0Obj.transform.localRotation = Quaternion.identity;
                    lod0Obj.transform.localScale = Vector3.one;
                    Renderer[] lod0Renderers = lod0Obj.GetComponentsInChildren<MeshRenderer>();
                    foreach (var r in lod0Renderers)
                        r.sharedMaterial = mat;

                    if (lod2Asset != null)
                    {
                        GameObject lod1Obj = (GameObject)PrefabUtility.InstantiatePrefab(lod2Asset);
                        lod1Obj.name = $"{item.id}_LOD1";
                        lod1Obj.transform.SetParent(root.transform, false);
                        lod1Obj.transform.localPosition = Vector3.zero;
                        lod1Obj.transform.localRotation = Quaternion.identity;
                        lod1Obj.transform.localScale = Vector3.one;
                        Renderer[] lod1Renderers = lod1Obj.GetComponentsInChildren<MeshRenderer>();
                        foreach (var r in lod1Renderers)
                            r.sharedMaterial = mat;

                        LODGroup lodGroup = root.AddComponent<LODGroup>();
                        lodGroup.SetLODs(new[]
                        {
                            new LOD(0.20f, lod0Renderers),
                            new LOD(0.02f, lod1Renderers)
                        });
                        lodGroup.RecalculateBounds();
                    }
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

                // Them mat phang bong tiep xuc (Shadow-only quad) sat mat san y=0.003m (tranh Z-fighting voi ShadowReceiver 0.001m)
                GameObject shadowQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                shadowQuad.name = "ContactShadowPlane";
                shadowQuad.transform.SetParent(root.transform, false);
                shadowQuad.transform.localPosition = new Vector3(0f, 0.003f, 0f);
                shadowQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shadowQuad.transform.localScale = new Vector3(metaComp.halfExtents.x * 2.25f, metaComp.halfExtents.z * 2.25f, 1f);
                Object.DestroyImmediate(shadowQuad.GetComponent<Collider>());
                MeshRenderer shadowMr = shadowQuad.GetComponent<MeshRenderer>();
                shadowMr.sharedMaterial = shadowMat;
                shadowMr.shadowCastingMode = ShadowCastingMode.Off;
                shadowMr.receiveShadows = false;

                string prefabPath = $"{PrefabsDir}/{item.id}.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                if (saved != null) result.Add(saved);
            }
            return result;
        }

        private static Material EnsureFloorDotGridMaterial(string matPath)
        {
            Shader dotShader = Shader.Find("ARFurniture/ARFloorDotGrid");
            if (dotShader == null)
                return EnsureTranslucentPlaneMaterial(matPath, new Color(0.12f, 0.72f, 0.48f, 0.09f));

            Material planeMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (planeMat == null)
            {
                planeMat = new Material(dotShader);
                AssetDatabase.CreateAsset(planeMat, matPath);
            }
            else if (planeMat.shader != dotShader)
            {
                planeMat.shader = dotShader;
            }
            planeMat.SetColor("_DotColor", new Color(0.14f, 0.88f, 0.60f, 0.72f));
            planeMat.SetColor("_FillColor", new Color(0.10f, 0.72f, 0.50f, 0.045f));
            planeMat.SetFloat("_GridSpacing", 0.18f);
            planeMat.SetFloat("_DotRadius", 0.085f);
            planeMat.SetFloat("_FadeStart", 2.6f);
            planeMat.SetFloat("_FadeEnd", 5.2f);
            planeMat.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(planeMat);
            return planeMat;
        }

        private static Material EnsureTranslucentPlaneMaterial(string matPath, Color color)
        {
            Material planeMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (planeMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                planeMat = new Material(sh);
                AssetDatabase.CreateAsset(planeMat, matPath);
            }

            if (planeMat.HasProperty("_BaseColor")) planeMat.SetColor("_BaseColor", color);
            else planeMat.color = color;

            if (planeMat.HasProperty("_Surface"))
            {
                planeMat.SetFloat("_Surface", 1f);
                planeMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                planeMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                planeMat.SetInt("_ZWrite", 0);
            }
            planeMat.renderQueue = (int)RenderQueue.Transparent - 10; // 2990: duoi bong do URP (2995) va bong tiep xuc (2998)
            EditorUtility.SetDirty(planeMat);
            return planeMat;
        }

        private static GameObject BuildPlaneVisualPrefab(Material floorPlaneMat)
        {
            GameObject go = new GameObject("ARPlaneVisual");
            go.AddComponent<ARPlane>();
            go.AddComponent<ARPlaneMeshVisualizer>();
            go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = floorPlaneMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            string prefabPath = $"{PrefabsDir}/ARPlaneVisual.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return saved;
        }

        private static MeshFilter BuildLiDARMeshPrefab()
        {
            GameObject go = new GameObject("ARLiDARMeshChunk");
            // Layer 2 = Ignore Raycast de luoi LiDAR vo hinh KHONG chan thao tac cham chon do ao
            go.layer = 2;
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshCollider>();

            string prefabPath = $"{PrefabsDir}/ARLiDARMeshChunk.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return saved != null ? saved.GetComponent<MeshFilter>() : null;
        }

        private static void SetBoolProp(SerializedObject so, string propName, bool val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.boolValue = val;
        }

        private static void SetIntProp(SerializedObject so, string propName, int val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.intValue = val;
        }

        private static void SetFloatProp(SerializedObject so, string propName, float val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.floatValue = val;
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
