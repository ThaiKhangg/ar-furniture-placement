#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ARFurniture.Data;
using ARFurniture.Experiment;
using ARFurniture.Geometry;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Rendering;
using ARFurniture.Tracking;
using ARFurniture.UI;

namespace ARFurniture.Editor
{
    /// <summary>
    /// Cong cu Unity Editor tao anh thumbnail 3D studio, luu vat lieu shader URP (Kawase Blur & Fresnel Rim),
    /// cau hinh 9-slice Sprite Retina chuan ban nguyet va chup 9 anh giao dien thuc te v5.2 Spatial Glass Pro.
    /// </summary>
    public static class ARFurnitureUIEditorTools
    {
        private const string PrefabsDir = "Assets/Prefabs/ARFurniture";
        private const string ResourcesUiDir = "Assets/Resources/UI";
        private const string SpritesDir = "Assets/Resources/UI/Sprites";
        private const string IconsDir = "Assets/Resources/UI/Icons";
        private const string ThumbsDir = "Assets/Resources/UI/Thumbs";

        private static readonly Dictionary<string, float> CatalogYawOverrides = new Dictionary<string, float>
        {
            { "sofa_3seat",   214f },
            { "coffee_table", 34f  },
            { "armchair",     214f },
            { "tv_cabinet",   212f },
            { "dining_table", 32f  },
            { "bookshelf",    214f },
            { "bed_double",   216f },
            { "nightstand",   214f },
        };

        [MenuItem("AR Furniture/UI/1. Configure UI Sprites, Icons & Shader Materials")]
        public static void ConfigureUISpriteAssets()
        {
            AssetDatabase.Refresh();
            EnsureShaderMaterialsInResources();

            var sliceBorders = new Dictionary<string, Vector4>
            {
                { "glass_pill",     new Vector4(62f, 62f, 62f, 62f) },
                { "glass_card",     new Vector4(52f, 52f, 52f, 52f) },
                { "glass_sheet",    new Vector4(62f, 10f, 62f, 62f) },
                { "pill_solid",     new Vector4(62f, 62f, 62f, 62f) },
                { "rect_solid",     new Vector4(46f, 46f, 46f, 46f) },
                { "rect_border",    new Vector4(46f, 46f, 46f, 46f) },
                { "studio_card_bg", new Vector4(44f, 44f, 44f, 44f) },
            };

            ConfigureFolderSprites(SpritesDir, sliceBorders, 100f);
            ConfigureFolderSprites(IconsDir, null, 100f);
            ConfigureFolderSprites(ThumbsDir, null, 100f);

            // Dam bao contact_shadow.png khong nen lam vo gradient bong mem duoi chan do noi that
            TextureImporter shadowImp = AssetImporter.GetAtPath("Assets/Textures/ARFurniture/contact_shadow.png") as TextureImporter;
            if (shadowImp != null)
            {
                bool ch = false;
                if (!shadowImp.alphaIsTransparency) { shadowImp.alphaIsTransparency = true; ch = true; }
                if (shadowImp.mipmapEnabled) { shadowImp.mipmapEnabled = false; ch = true; }
                if (shadowImp.textureCompression != TextureImporterCompression.Uncompressed) { shadowImp.textureCompression = TextureImporterCompression.Uncompressed; ch = true; }
                if (ch) shadowImp.SaveAndReimport();
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ARFurnitureUIEditorTools] Da cau hinh xong Sprite/Icon/Thumb va Shader Materials trong Resources/UI.");
        }

        private static void EnsureShaderMaterialsInResources()
        {
            Directory.CreateDirectory(ResourcesUiDir);

            // 1. SpatialGlassBlurMat (Kawase Blur URP + Veil toi 0.52 + Top Rim 25%)
            string blurMatPath = $"{ResourcesUiDir}/SpatialGlassBlurMat.mat";
            Shader blurSh = Shader.Find("ARFurniture/SpatialGlassBlur");
            if (blurSh != null)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(blurMatPath);
                if (mat == null)
                {
                    mat = new Material(blurSh);
                    AssetDatabase.CreateAsset(mat, blurMatPath);
                }
                else
                {
                    mat.shader = blurSh;
                }
                mat.SetColor("_VeilColor", new Color(0.059f, 0.090f, 0.165f, 0.76f));
                mat.SetFloat("_BlurRadius", 2.6f);
                mat.SetFloat("_TopRimAlpha", 0.22f);
                EditorUtility.SetDirty(mat);
            }

            // 2. CollisionFresnelRimMat (HDR Fresnel do tuoi #FF3B30 nhap nhay tren mo hinh 3D khi cham bien)
            string rimMatPath = $"{ResourcesUiDir}/CollisionFresnelRimMat.mat";
            Shader rimSh = Shader.Find("ARFurniture/CollisionFresnelRim");
            if (rimSh != null)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(rimMatPath);
                if (mat == null)
                {
                    mat = new Material(rimSh);
                    AssetDatabase.CreateAsset(mat, rimMatPath);
                }
                else
                {
                    mat.shader = rimSh;
                }
                mat.SetColor("_RimColor", new Color(1.55f, 0.24f, 0.19f, 1.0f));
                mat.SetFloat("_RimPower", 1.85f);
                mat.SetFloat("_PulseSpeed", 6.5f);
                mat.SetFloat("_BaseTintAlpha", 0.20f);
                EditorUtility.SetDirty(mat);
            }

            // Dam bao URP Asset da bat OpaqueTexture (2xBilinear) cho Kawase Blur
            UniversalRenderPipelineAsset urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/ARFurnitureURPAsset.asset");
            if (urp != null)
            {
                SerializedObject so = new SerializedObject(urp);
                var p1 = so.FindProperty("m_RequireOpaqueTexture");
                if (p1 != null) p1.boolValue = true;
                var p2 = so.FindProperty("m_OpaqueDownsampling");
                if (p2 != null) p2.intValue = 1;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urp);
            }
        }

        [MenuItem("AR Furniture/UI/2. Render 3D Studio Furniture Thumbnails")]
        public static void RenderCatalogThumbnails()
        {
            string prevScene = EditorSceneManager.GetActiveScene().path;
            Directory.CreateDirectory(ThumbsDir);
            EnsureShaderMaterialsInResources();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.70f, 0.72f, 0.76f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.60f, 0.58f, 0.55f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.36f, 0.33f, 1f);
            DynamicGI.UpdateEnvironment();

            CreateStudioDirLight("KeyLight", Quaternion.Euler(38f, -28f, 0f), new Color(1.0f, 0.97f, 0.92f), 0.92f);
            CreateStudioPointLight("FrontFill", new Vector3(-2.4f, 1.8f, -3.2f), new Color(1.0f, 0.97f, 0.94f), 2.2f, 16f);
            CreateStudioPointLight("CoolRim", new Vector3(2.8f, 2.4f, 2.2f), new Color(0.82f, 0.90f, 1.0f), 2.6f, 16f);

            GameObject camGo = new GameObject("ThumbCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 28f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 50f;
            cam.allowMSAA = true;
            cam.allowHDR = true;

            const int rtSize = 384;
            RenderTexture rt = new RenderTexture(rtSize, rtSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            rt.Create();
            cam.targetTexture = rt;
            cam.Render();

            FurnitureCatalog catalog = FurnitureMetadata.LoadCatalog();
            int rendered = 0;

            if (catalog != null && catalog.items != null)
            {
                for (int i = 0; i < catalog.items.Count; i++)
                {
                    string itemId = catalog.items[i].id;
                    string prefabPath = $"{PrefabsDir}/{itemId}.prefab";
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null) continue;

                    GameObject inst = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
                    Transform shadow = inst.transform.Find("ContactShadowPlane");
                    if (shadow != null) shadow.gameObject.SetActive(false);

                    LODGroup lodGroup = inst.GetComponent<LODGroup>();
                    if (lodGroup != null) lodGroup.ForceLOD(0);

                    float yaw = CatalogYawOverrides.TryGetValue(itemId, out float yv) ? yv : 35f;
                    inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                    Bounds b = ComputeMeshBounds(inst);
                    float radius = Mathf.Max(0.2f, b.extents.magnitude);
                    float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                    float dist = (radius / Mathf.Sin(halfFovRad)) * 0.88f;

                    Vector3 dir = Quaternion.Euler(21f, 0f, 0f) * Vector3.back;
                    cam.transform.position = b.center + dir * dist;
                    cam.transform.LookAt(b.center, Vector3.up);

                    RenderTexture prevActive = RenderTexture.active;
                    RenderTexture.active = rt;
                    GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                    cam.Render();
                    GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                    cam.Render();

                    Texture2D tex = new Texture2D(rtSize, rtSize, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, rtSize, rtSize), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prevActive;

                    File.WriteAllBytes($"{ThumbsDir}/{itemId}.png", tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    Object.DestroyImmediate(inst);
                    rendered++;
                }
            }

            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);

            if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);

            AssetDatabase.Refresh();
            ConfigureUISpriteAssets();
            Debug.Log($"[ARFurnitureUIEditorTools] Da render xong {rendered} anh 3D studio thumbnail.");
        }

        [MenuItem("AR Furniture/UI/3. Capture Live Unity Spatial Glass v5.2 Previews")]
        public static void RenderThumbnailsAndCaptureUIPreviews()
        {
            ConfigureUISpriteAssets();

            string envOut = System.Environment.GetEnvironmentVariable("AR_UI_PREVIEW_OUT_DIR");
            string outDir = !string.IsNullOrEmpty(envOut)
                ? envOut
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "UI_Preview_v52"));
            Directory.CreateDirectory(outDir);
            string prevScene = EditorSceneManager.GetActiveScene().path;

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.84f, 0.86f, 0.90f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.74f, 0.72f, 0.68f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.42f, 0.38f, 1f);
            DynamicGI.UpdateEnvironment();

            CreateStudioDirLight("SunLight", Quaternion.Euler(42f, -32f, 0f), new Color(1.0f, 0.96f, 0.90f), 0.92f, true);
            CreateStudioPointLight("RoomBounce", new Vector3(-2.0f, 2.2f, -1.8f), new Color(0.95f, 0.96f, 1.0f), 1.8f, 12f);

            BuildMockLivingRoomBackdrop();

            GameObject camGo = new GameObject("PreviewCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.66f, 0.65f, 0.62f, 1f);
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 30f;
            cam.transform.position = new Vector3(0.42f, 1.82f, -3.25f);
            cam.transform.LookAt(new Vector3(0.0f, 0.40f, 0.42f));

            GameObject sofaInst = SpawnPreviewFurniture("sofa_3seat", new Vector3(-0.08f, 0f, 0.88f), Quaternion.Euler(0f, 180f, 0f));
            GameObject tableInst = SpawnPreviewFurniture("coffee_table", new Vector3(1.18f, 0f, -0.58f), Quaternion.Euler(0f, -14f, 0f));
            FurnitureMetadata sofaMeta = sofaInst.GetComponent<FurnitureMetadata>();
            WorldOBB sofaObb = OBBTransformHelper.FromTransform(sofaInst.transform, sofaMeta);

            GameObject mgr = new GameObject("PreviewManager");
            var camGeo = mgr.AddComponent<ARCameraGeometryInfo>();
            var switcher = mgr.AddComponent<ExperimentModeSwitcher>();
            var logger = mgr.AddComponent<ExperimentMetricsLogger>();
            var ruler = mgr.AddComponent<ARRulerController>();
            var roomModel = mgr.AddComponent<RoomModelBuilder>();
            var guides = mgr.AddComponent<WorldSpacePlacementGuides>();
            var ctrl = mgr.AddComponent<FurniturePlacementController>();
            var hud = mgr.AddComponent<ARFurnitureHUD>();

            var prefabs = new List<GameObject>();
            FurnitureCatalog catalog = FurnitureMetadata.LoadCatalog();
            if (catalog != null && catalog.items != null)
            {
                foreach (var it in catalog.items)
                {
                    var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/{it.id}.prefab");
                    if (pf != null) prefabs.Add(pf);
                }
            }

            SetPrivateField(ctrl, "arCamera", cam);
            SetPrivateField(ctrl, "cameraGeometry", camGeo);
            SetPrivateField(ctrl, "modeSwitcher", switcher);
            SetPrivateField(ctrl, "metricsLogger", logger);
            SetPrivateField(ctrl, "arRuler", ruler);
            SetPrivateField(ctrl, "roomModel", roomModel);
            SetPrivateField(ctrl, "worldGuides", guides);
            SetPrivateField(ctrl, "furniturePrefabs", prefabs);
            SetPrivateField(ctrl, "m_Catalog", catalog);
            SetPrivateField(ctrl, "m_HasValidPreviewTarget", true);
            SetPrivateField(ctrl, "m_PreviewObject", sofaInst);
            SetPrivateField(ctrl, "m_PreviewMeta", sofaMeta);
            SetPrivateField(ctrl, "m_PlacedObjects", new List<GameObject> { sofaInst, tableInst });

            for (int f = 0; f < 30; f++) logger.RecordFrameDelta(1f / 60f);
            SetPrivateProperty(camGeo, "HasIntrinsics", true);
            SetPrivateProperty(camGeo, "FocalLengthPx", new Vector2(1434f, 1434f));
            SetPrivateProperty(camGeo, "PrincipalPointPx", new Vector2(960f, 721f));
            SetPrivateProperty(camGeo, "VerticalFovDeg", 53.3f);
            SetPrivateProperty(camGeo, "HorizontalFovDeg", 26.1f);
            SetPrivateProperty(camGeo, "HasNativeProjection", true);
            SetPrivateProperty(camGeo, "OpticalCenterWorld", cam.transform.position);

            // Tao truoc phong chu L mau + Vung cam + Lan di 0.9m cho Minimap 2D
            roomModel.AddRoomCorner(new Vector3(-2.3f, 0f, -1.8f));
            roomModel.AddRoomCorner(new Vector3( 2.1f, 0f, -1.8f));
            roomModel.AddRoomCorner(new Vector3( 2.1f, 0f,  0.5f));
            roomModel.AddRoomCorner(new Vector3( 0.6f, 0f,  0.5f));
            roomModel.AddRoomCorner(new Vector3( 0.6f, 0f,  1.8f));
            roomModel.AddRoomCorner(new Vector3(-2.3f, 0f,  1.8f));
            roomModel.CloseRoomPolygon();
            roomModel.AddForbiddenZoneFromCorners(new Vector3(-2.1f, 0f, 0.3f), new Vector3(-0.9f, 0f, 1.5f));
            roomModel.AddWalkwayFromEndpoints(new Vector3(1.4f, 0f, -1.5f), new Vector3(1.4f, 0f, 0.1f));

            SetPrivateField(hud, "arCamera", cam);
            SetPrivateField(hud, "placementController", ctrl);
            SetPrivateField(hud, "modeSwitcher", switcher);
            SetPrivateField(hud, "metricsLogger", logger);
            SetPrivateField(hud, "arRuler", ruler);
            SetPrivateField(hud, "roomModel", roomModel);

            // Warm-up 1 khung URP truoc khi chup anh xem truoc cho Phuong an 1 (tranh anh toi frame 0)
            const int W = 780;
            const int H = 1688;
            RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            rt.Create();
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;

            // Chup va luu san Phuong an 1 voi anh chup thuc te sang net tu camera (khong dinh HUD) cho Screen 8
            ctrl.SaveLayoutToSlot(1);
            // Xoa thong bao toast tam thoi de khong che cac anh preview 1..7
            SetPrivateField(ctrl, "m_TransientMessageUntilTime", 0f);
            cam.targetTexture = rt;

            var validEval = new PlacementEvaluation { IsValid = true, SolveTimeMs = 0.36f };

            // 1. Commercial Clean Mode (86%+ camera thoang: an thanh 4 nut, an A/B/C, an FPS/Tam chieu)
            switcher.SetTool(InteractionTool.FurniturePlacement);
            switcher.SetMode(ExperimentMode.ProposedC);
            SetPrivateField(ctrl, "m_LastEval", validEval);
            guides.HideAll();
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "01_commercial_clean.png"));

            // 2. Catalog Peek Strip (96px cuon ngang 8 anh 3D studio doi do 1 cham)
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Peek);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "02_catalog_peek_96px.png"));

            // 3. Catalog Expanded Sheet (4 tab phong + 8 the 3D studio)
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Expanded);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "03_catalog_expanded.png"));

            // 4. Defense Mode (GVHD ON) + Vong chia do 15 do day kem bong nen + Tia laser xanh lam hut tuong + Nhan 0 do + The Tam chieu
            Vector3 defaultCamPos = cam.transform.position;
            Quaternion defaultCamRot = cam.transform.rotation;
            cam.transform.position = new Vector3(0.42f, 2.28f, -3.82f);
            cam.transform.LookAt(new Vector3(0.0f, 0.44f, 0.45f));
            var wallEval = new PlacementEvaluation
            {
                IsValid = true,
                WasAutoSnapped = true,
                WasWallSnapped = true,
                HasSnappedWallSegment = true,
                SnappedWallPoint = new Vector3(-0.08f, 0f, 1.32f),
                SnappedWallTangent = Vector3.right,
                SolveTimeMs = 0.42f
            };
            SetPrivateField(ctrl, "m_LastEval", wallEval);
            guides.UpdateGuides(sofaInst, sofaObb, 0f, true, new Color(0.04f, 0.56f, 1f, 0.98f), wallEval, false);
            hud.InitializeForEditorPreview(cam, defenseMode: true, catalogState: ARFurnitureHUD.CatalogSheetState.Closed, showCamGeo: true, manualTransformOpen: true);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "04_defense_wall_snap.png"));
            cam.transform.position = defaultCamPos;
            cam.transform.rotation = defaultCamRot;

            // 5. Collision Visual Alert: Fresnel Rim do tren Sofa 3D + The vien thuoc noi "Thieu 12 cm" + Thanh ngu canh tu truot len
            var colEval = new PlacementEvaluation
            {
                IsValid = false,
                HasCollision = true,
                HasRealObstacleCollision = true,
                EnergyCol = 0.12f,
                SolveTimeMs = 0.48f
            };
            SetPrivateField(ctrl, "m_LastEval", colEval);
            guides.UpdateGuides(sofaInst, sofaObb, 0f, true, new Color(0.95f, 0.25f, 0.22f, 0.92f), colEval, true);
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "05_collision_fresnel_rim.png"));

            // 6. Room Setup (Phong S) + Ban do mat bang 2D Top-Down (118x134px) goc tren phai
            guides.HideAll();
            switcher.SetTool(InteractionTool.RoomSetup);
            switcher.SetRoomStep(RoomSetupStep.RoomCorners);
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "06_room_setup_minimap.png"));

            // 7. AR Ruler + Duong do 3D manh 4mm + 2 cham diem 1.8cm (hien ro phia tren the Smart-Fit)
            switcher.SetTool(InteractionTool.ARRuler);
            Vector3 origSofaPos = sofaInst.transform.position;
            Vector3 origTablePos = tableInst.transform.position;
            sofaInst.transform.position = new Vector3(0.0f, 0f, 1.35f);
            tableInst.transform.position = new Vector3(1.65f, 0f, 0.35f);
            cam.transform.position = new Vector3(0.0f, 2.20f, -3.15f);
            cam.transform.LookAt(new Vector3(0.0f, 0.05f, 0.15f));
            SetPrivateField(ruler, "m_HasPointA", true);
            SetPrivateField(ruler, "m_HasPointB", true);
            SetPrivateField(ruler, "m_PointA", new Vector3(-0.92f, 0f, 0.56f));
            SetPrivateField(ruler, "m_PointB", new Vector3( 0.92f, 0f, 0.56f));
            SetPrivateProperty(ruler, "LastDistanceMeters", 1.84f);
            SetPrivateProperty(ruler, "LastErrorCm", 0.4f);
            SetPrivateProperty(ruler, "LastSource", RulerMeasurementSource.DepthApi);
            ruler.RefreshVisuals();
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "07_ar_ruler_fit.png"));

            // 7b. AR Ruler Apple Measure Aiming (da cham A, day xem truoc live keo ra tam ngam + nut tron +)
            SetPrivateField(ruler, "m_HasPointA", true);
            SetPrivateField(ruler, "m_HasPointB", false);
            SetPrivateField(ruler, "m_PointA", new Vector3(-0.88f, 0f, 0.15f));
            SetPrivateField(ruler, "m_HasLivePreview", true);
            SetPrivateField(ruler, "m_LivePreviewPoint", new Vector3(0.0f, 0f, 0.15f));
            SetPrivateField(ruler, "m_LivePreviewSpanMeters", 0.88f);
            ruler.RefreshVisuals();
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "07b_ar_ruler_aim.png"));

            ruler.ClearMeasurement();
            sofaInst.transform.position = origSofaPos;
            tableInst.transform.position = origTablePos;
            cam.transform.position = defaultCamPos;
            cam.transform.rotation = defaultCamRot;

            // 8. Saved Layout Sheet (Tab 0: Phuong an luu)
            switcher.SetTool(InteractionTool.FurniturePlacement);
            switcher.SetMode(ExperimentMode.ProposedC);
            SetPrivateField(ctrl, "m_LastEval", validEval);
            hud.InitializeForEditorPreview(cam, defenseMode: false, showLayout: true, layoutSheetTab: 0);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "08_layout_snapshots.png"));

            // 8b. Placed Items Summary Sheet (Tab 1: Danh sach do & kich thuoc chot mua do)
            sofaInst.transform.localScale = Vector3.one * 0.85f;
            hud.InitializeForEditorPreview(cam, defenseMode: false, showLayout: true, layoutSheetTab: 1);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "08b_placed_items_summary.png"));
            sofaInst.transform.localScale = Vector3.one;

            // 9. AR Onboarding Pill (camera moi mo chua quet xong san)
            sofaInst.SetActive(false);
            tableInst.SetActive(false);
            guides.HideAll();
            SetPrivateField(ctrl, "m_HasValidPreviewTarget", false);
            SetPrivateField(ctrl, "m_PlacedObjects", new List<GameObject>());
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed, showOnboarding: true);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "09_ar_onboarding_scan.png"));

            // 10. Settings Popover (nguoi dung thuong: 90/15/1, Xoa het do, Quet lai san, Thuc nghiem TAT gon)
            sofaInst.SetActive(true);
            tableInst.SetActive(true);
            SetPrivateField(ctrl, "m_HasValidPreviewTarget", true);
            SetPrivateField(ctrl, "m_PlacedObjects", new List<GameObject> { sofaInst, tableInst });
            hud.InitializeForEditorPreview(cam, defenseMode: false, showPopover: true, showCamGeo: false);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "10_settings_popover.png"));

            // 11. View Room Mode (~96% man hinh thoang de ngam tong the phong)
            SetPrivateField(ctrl, "m_PreviewObject", null);
            ctrl.SetViewRoomMode(true);
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "11_view_room_mode.png"));
            ctrl.SetViewRoomMode(false);
            SetPrivateField(ctrl, "m_PreviewObject", sofaInst);

            // 12. Selected Placed Item Bar (hien nut Nhan ban + goi y thao tac phia tren thanh ngu canh)
            SetPrivateField(ctrl, "m_SelectedPlacedObject", sofaInst);
            SetPrivateField(ctrl, "m_SelectedPlacedMeta", sofaMeta);
            hud.InitializeForEditorPreview(cam, defenseMode: false, catalogState: ARFurnitureHUD.CatalogSheetState.Closed);
            CaptureCameraToPng(cam, rt, Path.Combine(outDir, "12_selected_duplicate_bar.png"));
            SetPrivateField(ctrl, "m_SelectedPlacedObject", null);
            SetPrivateField(ctrl, "m_SelectedPlacedMeta", null);

            // Xoa slot tam khoi persistentDataPath de khong de lai du lieu gia
            RoomLayoutStorage.DeleteSlot(1);

            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(hud.GetHudCanvas().gameObject);

            if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);

            Debug.Log($"[ARFurnitureUIEditorTools] Da chup xong 13 anh Spatial Glass Pro v5.4 tai {outDir}");
        }

        private static void BuildMockLivingRoomBackdrop()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "MockOakFloor";
            floor.transform.position = Vector3.zero;
            floor.transform.localScale = new Vector3(1.4f, 1f, 1.4f);
            Material floorMat = new Material(lit);
            floorMat.SetColor("_BaseColor", new Color(0.56f, 0.47f, 0.37f, 1f));
            floorMat.SetFloat("_Smoothness", 0.22f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            GameObject backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.transform.position = new Vector3(0f, 1.8f, 1.85f);
            backWall.transform.localScale = new Vector3(8f, 3.8f, 0.1f);
            Material wallMat = new Material(lit);
            wallMat.SetColor("_BaseColor", new Color(0.74f, 0.72f, 0.68f, 1f));
            wallMat.SetFloat("_Smoothness", 0.06f);
            backWall.GetComponent<MeshRenderer>().sharedMaterial = wallMat;

            GameObject leftWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWall.transform.position = new Vector3(-2.6f, 1.8f, 0f);
            leftWall.transform.localScale = new Vector3(0.1f, 3.8f, 8f);
            Material leftMat = new Material(lit);
            leftMat.SetColor("_BaseColor", new Color(0.66f, 0.66f, 0.63f, 1f));
            leftMat.SetFloat("_Smoothness", 0.06f);
            leftWall.GetComponent<MeshRenderer>().sharedMaterial = leftMat;

            GameObject rug = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rug.transform.position = new Vector3(0f, 0.0005f, 0.1f);
            rug.transform.localScale = new Vector3(2.8f, 0.001f, 2.2f);
            Material rugMat = new Material(lit);
            rugMat.SetColor("_BaseColor", new Color(0.68f, 0.65f, 0.59f, 1f));
            rugMat.SetFloat("_Smoothness", 0.04f);
            rug.GetComponent<MeshRenderer>().sharedMaterial = rugMat;
        }

        private static GameObject SpawnPreviewFurniture(string itemId, Vector3 pos, Quaternion rot)
        {
            GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/{itemId}.prefab");
            if (pf == null) return null;
            GameObject inst = Object.Instantiate(pf, pos, rot);
            LODGroup lg = inst.GetComponent<LODGroup>();
            if (lg != null) lg.ForceLOD(0);
            return inst;
        }

        private static void CaptureCameraToPng(Camera cam, RenderTexture rt, string filePath)
        {
            Canvas.ForceUpdateCanvases();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            cam.Render();
            Texture2D tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void CreateStudioDirLight(string name, Quaternion rot, Color col, float intensity, bool shadows = false)
        {
            GameObject go = new GameObject(name);
            go.transform.rotation = rot;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = col;
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.45f;
        }

        private static void CreateStudioPointLight(string name, Vector3 pos, Color col, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            if (target == null) return;
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fi != null) fi.SetValue(target, value);
        }

        private static void SetPrivateProperty(object target, string propName, object value)
        {
            if (target == null) return;
            PropertyInfo pi = target.GetType().GetProperty(propName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (pi != null && pi.SetMethod != null) pi.SetValue(target, value);
            else SetPrivateField(target, $"<{propName}>k__BackingField", value);
        }

        private static Bounds ComputeMeshBounds(GameObject root)
        {
            MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>();
            bool has = false;
            Bounds total = new Bounds(root.transform.position, Vector3.one * 0.5f);
            for (int i = 0; i < mrs.Length; i++)
            {
                if (!mrs[i].gameObject.activeInHierarchy) continue;
                if (mrs[i].gameObject.name.Contains("ContactShadow")) continue;
                if (!has)
                {
                    total = mrs[i].bounds;
                    has = true;
                }
                else
                {
                    total.Encapsulate(mrs[i].bounds);
                }
            }
            return total;
        }

        private static void ConfigureFolderSprites(string folder, Dictionary<string, Vector4> borders, float ppu)
        {
            if (!Directory.Exists(folder)) return;
            string[] files = Directory.GetFiles(folder, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace("\\", "/");
                TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (imp == null) continue;

                string stem = Path.GetFileNameWithoutExtension(assetPath);
                Vector4 targetBorder = (borders != null && borders.TryGetValue(stem, out Vector4 b)) ? b : Vector4.zero;

                bool changed = false;
                if (imp.textureType != TextureImporterType.Sprite) { imp.textureType = TextureImporterType.Sprite; changed = true; }
                if (imp.spriteImportMode != SpriteImportMode.Single) { imp.spriteImportMode = SpriteImportMode.Single; changed = true; }
                if (imp.spritePixelsPerUnit != ppu) { imp.spritePixelsPerUnit = ppu; changed = true; }
                if (imp.spriteBorder != targetBorder) { imp.spriteBorder = targetBorder; changed = true; }
                if (imp.mipmapEnabled) { imp.mipmapEnabled = false; changed = true; }
                if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; changed = true; }
                if (imp.filterMode != FilterMode.Bilinear) { imp.filterMode = FilterMode.Bilinear; changed = true; }
                if (imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (imp.textureCompression != TextureImporterCompression.Uncompressed) { imp.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }

                if (changed)
                    imp.SaveAndReimport();
            }
        }
    }
}
#endif
