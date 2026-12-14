using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ARFurniture.Data;
using ARFurniture.Experiment;
using ARFurniture.Measurement;
using ARFurniture.Placement;
using ARFurniture.Rendering;
using ARFurniture.Tracking;

namespace ARFurniture.UI
{
    /// <summary>
    /// Giao dien AR Spatial Glass Pro (v5.1 - Android ARCore & iOS ARKit):
    /// - Lop 1: Contextual Floating Bar (an khi ngam san -> 85-88% camera thoang, truot len 200ms khi chon/va cham),
    ///   Che do Bao ve GVHD (nut gat goc phai hoac vuot 3 ngon), Danh muc 3 nac (Dong / Peek 96px / Mo rong).
    /// - Lop 2: Nhan noi World-Space (0 do Song song tuong, canh bao thieu cm cham Khop khe) + Ban do 2D Top-Down Phong S.
    /// - Lop 3: Kinh mo Kawase Blur URP + anh chup xem truoc Phuong an JSON (ngay gio + so mon) + Haptics + Spring bounce.
    /// </summary>
    public class ARFurnitureHUD : MonoBehaviour
    {
        public enum CatalogSheetState
        {
            Closed = 0,
            Peek = 1,
            Expanded = 2
        }

        private enum CatalogFilterTab
        {
            All = 0,
            LivingRoom = 1,
            Dining = 2,
            Bedroom = 3
        }

        [SerializeField] private Camera arCamera;
        [SerializeField] private FurniturePlacementController placementController;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;
        [SerializeField] private RoomModelBuilder roomModel;

        private readonly ARFurnitureUITheme m_Theme = new ARFurnitureUITheme();
        private readonly List<Vector3> m_CatalogDimsScratch = new List<Vector3>();

        private bool m_DefenseMode;
        private float m_RotateStepDeg = 15f;
        private bool m_ManualTransformOpen;
        private CatalogSheetState m_CatalogState = CatalogSheetState.Closed;
        private bool m_ShowLayoutSheet;
        private int m_LayoutSheetTab; // 0 = Phuong an luu, 1 = Danh sach do & kich thuoc chot
        private bool m_ShowSettingsPopover;
        private bool m_ShowCameraDebugCard;
        private CatalogFilterTab m_ActiveFilter = CatalogFilterTab.All;
        private bool m_PendingClearAllPlaced;
        private float m_PendingClearAllExpiresAt = -10f;
        private readonly List<PlacedItemSummaryInfo> m_PlacedSummaryScratch = new List<PlacedItemSummaryInfo>();

        // Animation thanh tinh chinh ngu canh (200ms)
        private float m_TransformAnimT;
        private const float TransformAnimDurationSec = 0.20f;

        // Vuot 3 ngon bat/tat nhanh Che do Bao ve GVHD
        private bool m_ThreeFingerActive;
        private float m_ThreeFingerStartY;
        private bool m_ThreeFingerConsumed;

        // Canvas & Safe Area
        private Canvas m_Canvas;
        private RectTransform m_SafeRoot;
        private Rect m_LastSafeArea;
        private Vector2Int m_LastScreenSize;

        // Top Bars
        private GameObject m_TopPlacementRow;
        private GameObject m_TopRulerRow;
        private GameObject m_TopRoomRow;
        private GameObject m_ModeSegmentedObj;
        private Image[] m_ModeChipBgs = new Image[3];
        private Text[] m_ModeChipLabels = new Text[3];
        private GameObject m_BrandBadgeObj;
        private GameObject m_RecBtnObj;
        private Image m_RecBtnBg;
        private Image m_RecBtnIcon;
        private Text m_RecBtnLabel;
        private RectTransform m_RecBtnRect;
        private HorizontalLayoutGroup m_RecBtnLayout;
        private Image m_ViewModeBtnBg;
        private Image m_ViewModeBtnIcon;
        private Image m_SlidersBtnBg;
        private Image m_SlidersBtnIcon;
        private GameObject m_ViewModeBarObj;
        private Text m_ViewModeListTxt;
        private GameObject m_RulerGtBtnObj;
        private Text m_RulerGtLabel;
        private Image m_RulerGridBg;
        private Text m_RoomTopTitle;
        private Image m_RoomGridBg;
        private GameObject m_RoomGeoBtnObj;
        private Image m_RoomGeoBg;

        // Dynamic Status & Top Alerts Stack
        private RectTransform m_StatusPillRect;
        private Image m_StatusDot;
        private Text m_StatusLabel;
        private GameObject m_GeoCardObj;
        private Text m_GeoBadgeTxt;
        private Text m_GeoValK;
        private Text m_GeoValProj;
        private Text m_GeoValCenter;
        private Text m_GeoValPersp;
        private GameObject m_WarnPillObj;
        private Text m_WarnPillTxt;
        private GameObject m_ToastPillObj;
        private Text m_ToastPillTxt;

        // 2D Top-Down Minimap (Lop 2C - Phong S)
        private RoomMinimapRenderer m_MinimapRenderer;
        private GameObject m_MinimapCardObj;
        private RawImage m_MinimapRawImage;
        private Text m_MinimapDimsTxt;
        private float m_NextMinimapRefreshTime;

        // Settings Popover
        private GameObject m_PopoverRoot;
        private RectTransform m_PopoverCardRect;
        private ARFurnitureUITheme.SwitchRowRefs m_SwDefense;
        private ARFurnitureUITheme.SwitchRowRefs m_SwPlanes;
        private ARFurnitureUITheme.SwitchRowRefs m_SwDim3D;
        private ARFurnitureUITheme.SwitchRowRefs m_SwCamGeo;
        private GameObject m_SwCamGeoRowObj;
        private Image m_Rot90Bg;
        private Text m_Rot90Txt;
        private Image m_Rot15Bg;
        private Text m_Rot15Txt;
        private Image m_Rot1Bg;
        private Text m_Rot1Txt;
        private Text m_ClearAllPlacedTxt;
        private Image m_ClearAllPlacedIc;
        private Text m_PopoverTelemetryTxt;

        // Placement Bottom Dock + Contextual Floating Bar (200ms) + Peek Strip (96px)
        private GameObject m_PlacementDockRoot;
        private RectTransform m_TransformBarRect;
        private CanvasGroup m_TransformBarGroup;
        private GameObject m_QuickTuneChipObj;
        private GameObject m_GestureHintObj;
        private Image m_ScaleMinusBg;
        private Image m_ScaleMinusIcon;
        private Image m_ScaleResetBg;
        private Text m_ScaleResetTxt;
        private Image m_ScalePlusBg;
        private Image m_ScalePlusIcon;
        private Image m_FitBtnBg;
        private Image m_FitBtnIcon;
        private Text m_FitBtnTxt;
        private Image m_DimToggleBg;
        private Image m_DimToggleIcon;

        private GameObject m_CatalogPeekObj;
        private RectTransform m_PeekScrollContent;
        private readonly List<PeekCardRefs> m_PeekCards = new List<PeekCardRefs>();
        private int m_BuiltPeekCount = -1;

        private Image m_ActiveItemThumb;
        private Text m_ActiveItemNameTxt;
        private Text m_ActiveItemMetaTxt;
        private Image m_HeroOuterRing;
        private Image m_HeroInnerCircle;
        private Image m_HeroIcon;
        private Text m_HeroCaptionTxt;
        private CanvasGroup m_HeroBtnGroup;
        private GameObject m_RightNormalGroup;
        private GameObject m_RightSelectedGroup;
        private Image m_LayoutBtnBg;
        private Image m_LayoutBtnIcon;
        private GameObject m_PlacedCountBadgeObj;
        private Text m_PlacedCountBadgeTxt;

        // AR Ruler UI
        private GameObject m_RulerCrosshairObj;
        private GameObject m_RulerDockRoot;
        private GameObject m_RulerAimBarObj;
        private GameObject m_RulerCancelABtnObj;
        private Text m_RulerDropCaptionTxt;
        private GameObject m_RulerActionRowObj;
        private GameObject m_RulerFitCardObj;
        private Text m_RulerHeroMeasureTxt;
        private Text m_RulerSubMeasureTxt;
        private RectTransform m_RulerAccBadgeRect;
        private Text m_RulerAccuracyBadgeTxt;
        private Image m_RulerFitDot;
        private Text m_RulerFitSummaryTxt;
        private GameObject m_RulerApplyBtnObj;
        private Image m_RulerApplyBtnBg;
        private Text m_RulerApplyBtnTxt;
        private GameObject m_RulerSuggestBlockObj;
        private Text m_RulerSuggestHeaderTxt;
        private readonly List<RulerSuggestChip> m_RulerSuggestChips = new List<RulerSuggestChip>();

        private int m_CachedRulerApplyIdx = -1;
        private float m_CachedRulerApplyScale = 1f;
        private float m_CachedRulerApplyYaw;
        private float m_CachedRulerApplySpan;
        private readonly int[] m_CachedSuggestCatIdx = new int[4];

        // Room Setup UI
        private GameObject m_RoomDockRoot;
        private Text m_RoomDropBtnTxt;
        private Image m_RoomUndoBg;
        private Text m_RoomUndoTxt;
        private Image[] m_RoomStepBgs = new Image[3];
        private Text[] m_RoomStepLabels = new Text[3];

        // Full Catalog Bottom Sheet (Expanded state)
        private GameObject m_CatalogSheetRoot;
        private Text m_CatalogSubtitleTxt;
        private Image[] m_FilterTabBgs = new Image[4];
        private Text[] m_FilterTabLabels = new Text[4];
        private RectTransform m_CatalogGridContent;
        private readonly List<CatalogCardRefs> m_CatalogCards = new List<CatalogCardRefs>();
        private int m_BuiltCatalogCount = -1;

        // Layout Save/Load + Placed Items Summary Sheet (2 tabs)
        private GameObject m_LayoutSheetRoot;
        private Text m_LayoutSheetTitleTxt;
        private Text m_LayoutSheetSubTxt;
        private Image m_LayoutTab0Bg;
        private Text m_LayoutTab0Txt;
        private Image m_LayoutTab1Bg;
        private Text m_LayoutTab1Txt;
        private GameObject m_LayoutSlotsPaneObj;
        private GameObject m_PlacedSummaryPaneObj;
        private RectTransform m_PlacedSummaryContent;
        private GameObject m_PlacedSummaryEmptyObj;
        private string m_LastPlacedSummaryHash = "";
        private LayoutSlotVisualRefs m_Slot1Refs;
        private LayoutSlotVisualRefs m_Slot2Refs;
        private Texture2D m_Slot1ThumbTex;
        private Texture2D m_Slot2ThumbTex;
        private int m_LoadedLayoutVersion = -1;
        private int m_PendingDeleteSlot = -1;
        private float m_PendingDeleteExpiresAt = -10f;

        // World-Space Floating Pills (3D Dimensions + Wall-Snap 0 deg + Collision Reason + AR Ruler)
        private readonly DimPillRefs[] m_DimPills = new DimPillRefs[3];
        private readonly List<Rect> m_DimPlacedRects = new List<Rect>(3);
        private RectTransform m_WallBadgeRect;
        private RectTransform m_CollisionPillRect;
        private Text m_CollisionPillTxt;
        private RectTransform m_RulerWorldPillRect;
        private Text m_RulerWorldPillTxt;

        // AR Onboarding Pill (tu hien khi moi mo camera chua quet xong san, tu mo di ngay khi thay san)
        private CanvasGroup m_OnboardingGroup;
        private float m_OnboardingAlpha;
        private bool m_ForceShowOnboardingPreview;

        private bool m_IsBuilt;
        private bool m_UseSafeAreaOverride;
        private bool m_SuppressEditorTrackingWarn;
        private bool m_SnapAnimationsInstant;
        private Vector2 m_SafeOverrideAnchorMin;
        private Vector2 m_SafeOverrideAnchorMax;

        private struct CatalogCardRefs
        {
            public int CatalogIndex;
            public string ItemId;
            public GameObject Root;
            public Image BorderImg;
            public GameObject CheckBadge;
            public Image ThumbImg;
            public Text NameTxt;
            public Text DimsTxt;
        }

        private struct PeekCardRefs
        {
            public int CatalogIndex;
            public Image BorderImg;
            public Image ThumbImg;
            public Text NameTxt;
        }

        private struct LayoutSlotVisualRefs
        {
            public RawImage ThumbRaw;
            public GameObject EmptyIconObj;
            public Image BadgeBg;
            public Text BadgeTxt;
            public Text MetaTxt;
            public GameObject DeleteBtnObj;
            public RectTransform DeleteHitRect;
            public Image DeleteVisBg;
            public Image DeleteIcon;
            public Text DeleteConfirmTxt;
            public Image SaveBg;
            public Image SaveBorder;
            public Text SaveTxt;
            public Image LoadBg;
            public Text LoadTxt;
        }

        private struct RulerSuggestChip
        {
            public GameObject Root;
            public Image ThumbImg;
            public Text NameTxt;
            public Text WidthTxt;
        }

        private struct DimPillRefs
        {
            public RectTransform Rect;
            public Image DotImg;
            public Text LabelTxt;
        }

        public bool IsDefenseMode => m_DefenseMode;
        public CatalogSheetState CurrentCatalogState => m_CatalogState;

        private void Awake()
        {
            ResolveReferences();
            EnsureEventSystem();
            m_Theme.LoadAssets();
            m_MinimapRenderer = new RoomMinimapRenderer();
            BuildCanvasHierarchy();
        }

        private void OnDestroy()
        {
            m_MinimapRenderer?.Dispose();
            if (m_Slot1ThumbTex != null) Destroy(m_Slot1ThumbTex);
            if (m_Slot2ThumbTex != null) Destroy(m_Slot2ThumbTex);
            if (m_Canvas != null) Destroy(m_Canvas.gameObject);
        }

        private void Update()
        {
            if (!m_IsBuilt) return;
            HandleThreeFingerDefenseSwipe();
            UpdateSafeAreaIfNeeded();
            RefreshAllUI();
            UpdateFloatingWorldSpacePills();
            UpdateMinimapIfVisible();
            UpdateHudBlockedBounds();
        }

        private void ResolveReferences()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (placementController == null) placementController = FindAnyObjectByType<FurniturePlacementController>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        /// <summary>
        /// Chuyen doi che do Bao ve Do an (Defense / Inspector Mode):
        /// Tat = giao dien thuong mai toi gian (~86% camera thoang);
        /// Bat = hien thi day du che do A/B/C, Ghi Log CSV, Tam chieu K/P_t va FPS/Solver.
        /// </summary>
        public void SetDefenseMode(bool enabled)
        {
            m_DefenseMode = enabled;
            m_ShowCameraDebugCard = enabled;
            if (!enabled && modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.FurniturePlacement)
                modeSwitcher.SetMode(ExperimentMode.ProposedC);
        }

        /// <summary>
        /// Ho tro cong cu Editor chup anh giao dien thuc te tren khung hinh iPhone 14.
        /// </summary>
        public void InitializeForEditorPreview(
            Camera targetCamera,
            bool defenseMode = false,
            CatalogSheetState catalogState = CatalogSheetState.Closed,
            bool showLayout = false,
            bool showPopover = false,
            bool showCamGeo = false,
            bool manualTransformOpen = false,
            bool showOnboarding = false,
            int layoutSheetTab = 0,
            float safeTopFrac = 0.055f,
            float safeBottomFrac = 0.036f,
            bool suppressEditorTrackingWarn = true)
        {
            ResolveReferences();
            if (m_MinimapRenderer == null) m_MinimapRenderer = new RoomMinimapRenderer();
            if (!m_IsBuilt)
            {
                m_Theme.LoadAssets();
                BuildCanvasHierarchy();
            }
            if (targetCamera != null && m_Canvas != null)
            {
                m_Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                m_Canvas.worldCamera = targetCamera;
                m_Canvas.planeDistance = 1.0f;
            }
            m_UseSafeAreaOverride = true;
            m_SuppressEditorTrackingWarn = suppressEditorTrackingWarn;
            m_SnapAnimationsInstant = true;
            m_ForceShowOnboardingPreview = showOnboarding;
            m_SafeOverrideAnchorMin = new Vector2(0f, safeBottomFrac);
            m_SafeOverrideAnchorMax = new Vector2(1f, 1f - safeTopFrac);

            m_DefenseMode = defenseMode;
            m_CatalogState = catalogState;
            m_ShowLayoutSheet = showLayout;
            m_LayoutSheetTab = layoutSheetTab;
            m_ShowSettingsPopover = showPopover;
            m_ShowCameraDebugCard = showCamGeo;
            m_ManualTransformOpen = manualTransformOpen;
            m_LoadedLayoutVersion = -1;
            m_LastPlacedSummaryHash = "";

            UpdateSafeAreaIfNeeded(force: true);
            RefreshAllUI();
            UpdateFloatingWorldSpacePills();
            UpdateMinimapIfVisible(forceNow: true);
            Canvas.ForceUpdateCanvases();
            RebuildActiveLayouts();
            Canvas.ForceUpdateCanvases();
        }

        public Canvas GetHudCanvas() => m_Canvas;

        private void RebuildActiveLayouts()
        {
            if (m_BrandBadgeObj != null && m_BrandBadgeObj.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_BrandBadgeObj.GetComponent<RectTransform>());
            if (m_StatusPillRect != null && m_StatusPillRect.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_StatusPillRect);
            if (m_RulerFitCardObj != null && m_RulerFitCardObj.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_RulerFitCardObj.GetComponent<RectTransform>());
            if (m_RulerDockRoot != null && m_RulerDockRoot.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_RulerDockRoot.GetComponent<RectTransform>());
            if (m_RoomDockRoot != null && m_RoomDockRoot.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_RoomDockRoot.GetComponent<RectTransform>());
            if (m_LayoutSheetRoot != null && m_LayoutSheetRoot.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_LayoutSheetRoot.GetComponent<RectTransform>());
            if (m_PopoverCardRect != null && m_PopoverCardRect.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_PopoverCardRect);
            if (m_PlacedSummaryContent != null && m_PlacedSummaryContent.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_PlacedSummaryContent);
            if (m_SafeRoot != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_SafeRoot);
            if (m_Canvas != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_Canvas.GetComponent<RectTransform>());
        }

        private void HandleThreeFingerDefenseSwipe()
        {
            if (Input.touchCount == 3)
            {
                float avgY = (Input.GetTouch(0).position.y + Input.GetTouch(1).position.y + Input.GetTouch(2).position.y) / 3f;
                if (!m_ThreeFingerActive)
                {
                    m_ThreeFingerActive = true;
                    m_ThreeFingerStartY = avgY;
                    m_ThreeFingerConsumed = false;
                }
                else if (!m_ThreeFingerConsumed)
                {
                    float dy = avgY - m_ThreeFingerStartY;
                    if (dy < -55f)
                    {
                        m_ThreeFingerConsumed = true;
                        SetDefenseMode(true);
                        HapticFeedbackHelper.TriggerWallSnap();
                        placementController?.ShowStatusNotice("Đã bật Chế độ Thực nghiệm (A/B/C · Tâm chiếu · FPS)", 2.8f);
                    }
                    else if (dy > 55f)
                    {
                        m_ThreeFingerConsumed = true;
                        SetDefenseMode(false);
                        HapticFeedbackHelper.TriggerRotateTick();
                        placementController?.ShowStatusNotice("Đã tắt Chế độ Thực nghiệm", 2.5f);
                    }
                }
            }
            else
            {
                m_ThreeFingerActive = false;
                m_ThreeFingerConsumed = false;
            }
        }

        private void NotifyHudClick()
        {
            placementController?.NotifyHudButtonClicked(0.25f);
        }

        private void SwitchPlacementModeSafe(ExperimentMode targetMode)
        {
            NotifyHudClick();
            bool changedMode = modeSwitcher != null && modeSwitcher.CurrentMode != targetMode;
            if (changedMode && metricsLogger != null && metricsLogger.IsTrialRunning)
            {
                metricsLogger.CancelTrial();
                placementController?.ShowStatusNotice("Đã hủy phiên đo cũ do đổi chế độ - bấm ghi Log lại", 3.5f);
            }
            m_ShowSettingsPopover = false;
            modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            modeSwitcher?.SetMode(targetMode);
        }

        // =====================================================================
        // XAY DUNG CAY CANVAS UGUI SPATIAL GLASS PRO (390x844 RETINA)
        // =====================================================================
        private void BuildCanvasHierarchy()
        {
            if (m_IsBuilt) return;

            GameObject canvasGo = new GameObject("ARFurnitureHUDCanvas");
            m_Canvas = canvasGo.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_Canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(390f, 844f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Lop World-Space UI noi (nhan kich thuoc 3D, nhan goc 0 do hut tuong, nhan canh bao thieu cm)
            BuildWorldSpacePillsLayer(canvasGo.transform);

            // Vung an toan (Screen.safeArea)
            m_SafeRoot = ARFurnitureUITheme.CreateRect("SafeAreaRoot", canvasGo.transform);
            ARFurnitureUITheme.StretchFill(m_SafeRoot);

            BuildRulerCrosshair(m_SafeRoot);
            BuildOnboardingPill(m_SafeRoot);
            BuildTopArea(m_SafeRoot);
            BuildRoomMinimapOverlay(m_SafeRoot);
            BuildPlacementBottomDock(m_SafeRoot);
            BuildViewModeOverlay(m_SafeRoot);
            BuildRulerBottomDock(m_SafeRoot);
            BuildRoomSetupBottomDock(m_SafeRoot);
            BuildSettingsPopover(m_SafeRoot);
            BuildCatalogSheet(canvasGo.transform);
            BuildLayoutSheet(canvasGo.transform);

            m_IsBuilt = true;
            UpdateSafeAreaIfNeeded(force: true);
        }

        private void UpdateSafeAreaIfNeeded(bool force = false)
        {
            if (m_SafeRoot == null) return;
            if (m_UseSafeAreaOverride)
            {
                m_SafeRoot.anchorMin = m_SafeOverrideAnchorMin;
                m_SafeRoot.anchorMax = m_SafeOverrideAnchorMax;
                m_SafeRoot.offsetMin = Vector2.zero;
                m_SafeRoot.offsetMax = Vector2.zero;
                return;
            }
            Rect safe = Screen.safeArea;
            Vector2Int sz = new Vector2Int(Screen.width, Screen.height);
            if (!force && safe == m_LastSafeArea && sz == m_LastScreenSize) return;
            m_LastSafeArea = safe;
            m_LastScreenSize = sz;

            if (sz.x <= 0 || sz.y <= 0) return;
            m_SafeRoot.anchorMin = new Vector2(safe.xMin / sz.x, safe.yMin / sz.y);
            m_SafeRoot.anchorMax = new Vector2(safe.xMax / sz.x, safe.yMax / sz.y);
            m_SafeRoot.offsetMin = Vector2.zero;
            m_SafeRoot.offsetMax = Vector2.zero;
        }

        // ---------------------------------------------------------------------
        // LOP 2: NHAN NOI WORLD-SPACE (3D DIMS, 0 DEG WALL-SNAP, COLLISION CM)
        // ---------------------------------------------------------------------
        private void BuildWorldSpacePillsLayer(Transform root)
        {
            RectTransform layer = ARFurnitureUITheme.CreateRect("WorldSpacePillsLayer", root);
            ARFurnitureUITheme.StretchFill(layer);
            Color[] colors =
            {
                ARFurnitureUITheme.Cyan,
                ARFurnitureUITheme.Amber,
                ARFurnitureUITheme.Emerald
            };

            for (int i = 0; i < 3; i++)
            {
                Image bg = m_Theme.CreateSlicedImage($"DimPill_{i}", layer, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(26f), false);
                RectTransform rt = bg.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(96f, 26f);

                HorizontalLayoutGroup hlg = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.childAlignment = TextAnchor.MiddleCenter;
                hlg.spacing = 5f;
                hlg.padding = new RectOffset(12, 12, 0, 0);
                hlg.childControlWidth = false;
                hlg.childControlHeight = false;

                Image dot = m_Theme.CreateSimpleImage("Dot", rt, m_Theme.StatusDot, colors[i], true, false);
                dot.rectTransform.sizeDelta = new Vector2(9f, 9f);

                Text lbl = m_Theme.CreateLabel("Txt", rt, "0.00m", 11, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
                lbl.rectTransform.sizeDelta = new Vector2(64f, 20f);

                rt.gameObject.SetActive(false);
                m_DimPills[i] = new DimPillRefs { Rect = rt, DotImg = dot, LabelTxt = lbl };
            }

            // Nhan noi "0° Song song tuong" chu trang sac net tren nen xanh #0A84FF
            Image wallBg = m_Theme.CreateSlicedImage("WallSnapBadge", layer, m_Theme.PillSolid, ARFurnitureUITheme.AppleBlue, ARFurnitureUITheme.CapsulePpu(28f), false);
            m_WallBadgeRect = wallBg.rectTransform;
            m_WallBadgeRect.anchorMin = Vector2.zero;
            m_WallBadgeRect.anchorMax = Vector2.zero;
            m_WallBadgeRect.pivot = new Vector2(0.5f, 0.5f);
            m_WallBadgeRect.sizeDelta = new Vector2(146f, 28f);

            HorizontalLayoutGroup whlg = m_WallBadgeRect.gameObject.AddComponent<HorizontalLayoutGroup>();
            whlg.childAlignment = TextAnchor.MiddleCenter;
            whlg.spacing = 6f;
            whlg.padding = new RectOffset(14, 14, 0, 0);
            whlg.childControlWidth = false;
            whlg.childControlHeight = false;

            Image wDot = m_Theme.CreateSimpleImage("Dot", m_WallBadgeRect, m_Theme.StatusDot, Color.white, true, false);
            wDot.rectTransform.sizeDelta = new Vector2(9f, 9f);
            Text wTxt = m_Theme.CreateLabel("Txt", m_WallBadgeRect, "0° Song song tường", 11, m_Theme.FontBold, Color.white, TextAnchor.MiddleCenter);
            wTxt.rectTransform.sizeDelta = new Vector2(108f, 20f);
            m_WallBadgeRect.gameObject.SetActive(false);

            // The vien thuoc noi canh bao va cham ngay phia tren mon do: ngan gon "Thieu 12 cm" (cham de Khop khe)
            Image colBg = m_Theme.CreateSlicedImage("CollisionReasonPill", layer, m_Theme.PillSolid, ARFurnitureUITheme.Coral, ARFurnitureUITheme.CapsulePpu(32f), true);
            m_CollisionPillRect = colBg.rectTransform;
            m_CollisionPillRect.anchorMin = Vector2.zero;
            m_CollisionPillRect.anchorMax = Vector2.zero;
            m_CollisionPillRect.pivot = new Vector2(0.5f, 0.5f);
            m_CollisionPillRect.sizeDelta = new Vector2(138f, 32f);

            Button colBtn = colBg.gameObject.AddComponent<Button>();
            colBtn.transition = Selectable.Transition.None;
            colBg.gameObject.AddComponent<UIPressFeedback>();
            colBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                placementController?.AutoFitActiveItemToSpace();
            });

            HorizontalLayoutGroup chlg = m_CollisionPillRect.gameObject.AddComponent<HorizontalLayoutGroup>();
            chlg.childAlignment = TextAnchor.MiddleCenter;
            chlg.spacing = 6f;
            chlg.padding = new RectOffset(16, 18, 0, 0);
            chlg.childControlWidth = true;
            chlg.childControlHeight = false;
            chlg.childForceExpandWidth = false;

            ContentSizeFitter ccsf = m_CollisionPillRect.gameObject.AddComponent<ContentSizeFitter>();
            ccsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            ccsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            Image cDot = m_Theme.CreateSimpleImage("Dot", m_CollisionPillRect, m_Theme.StatusDot, Color.white, true, false);
            cDot.rectTransform.sizeDelta = new Vector2(9f, 9f);
            LayoutElement cdLe = cDot.gameObject.AddComponent<LayoutElement>();
            cdLe.minWidth = 9f;
            cdLe.preferredWidth = 9f;
            cdLe.preferredHeight = 9f;

            m_CollisionPillTxt = m_Theme.CreateLabel("Txt", m_CollisionPillRect, "Thiếu 12 cm", 12, m_Theme.FontBold, Color.white, TextAnchor.MiddleCenter);
            m_CollisionPillTxt.rectTransform.sizeDelta = new Vector2(88f, 20f);
            m_CollisionPillRect.gameObject.SetActive(false);

            // Nhan doan do 3D noi ngay phia tren trung diem day thuoc AR Ruler
            Image rulerPillBg = m_Theme.CreateSlicedImage("RulerMidpointPill", layer, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(30f), false);
            m_RulerWorldPillRect = rulerPillBg.rectTransform;
            m_RulerWorldPillRect.anchorMin = Vector2.zero;
            m_RulerWorldPillRect.anchorMax = Vector2.zero;
            m_RulerWorldPillRect.pivot = new Vector2(0.5f, 0.5f);
            m_RulerWorldPillRect.sizeDelta = new Vector2(94f, 30f);

            HorizontalLayoutGroup rhlg = m_RulerWorldPillRect.gameObject.AddComponent<HorizontalLayoutGroup>();
            rhlg.childAlignment = TextAnchor.MiddleCenter;
            rhlg.spacing = 6f;
            rhlg.padding = new RectOffset(14, 16, 0, 0);
            rhlg.childControlWidth = false;
            rhlg.childControlHeight = false;

            Image rDot = m_Theme.CreateSimpleImage("Dot", m_RulerWorldPillRect, m_Theme.StatusDot, ARFurnitureUITheme.EmeraldBright, true, false);
            rDot.rectTransform.sizeDelta = new Vector2(8f, 8f);
            m_RulerWorldPillTxt = m_Theme.CreateLabel("Txt", m_RulerWorldPillRect, "1.84 m", 12, m_Theme.FontBold, Color.white, TextAnchor.MiddleCenter);
            m_RulerWorldPillTxt.rectTransform.sizeDelta = new Vector2(52f, 20f);
            m_RulerWorldPillRect.gameObject.SetActive(false);
        }

        private void BuildOnboardingPill(Transform parent)
        {
            Image pill = m_Theme.CreateSlicedImage("AROnboardingPill", parent, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(44f), false);
            RectTransform rt = pill.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.28f);
            rt.anchorMax = new Vector2(0.5f, 0.28f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(304f, 44f);
            rt.anchoredPosition = Vector2.zero;

            HorizontalLayoutGroup hlg = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 9f;
            hlg.padding = new RectOffset(18, 20, 0, 0);
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            Image ic = m_Theme.CreateSimpleImage("ScanIcon", rt, m_Theme.GetIcon("ic_grid"), ARFurnitureUITheme.EmeraldBright, true, false);
            ic.rectTransform.sizeDelta = new Vector2(18f, 18f);

            Text txt = m_Theme.CreateLabel("ScanTxt", rt, "Di chuyển chậm điện thoại để quét sàn", 12, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
            txt.rectTransform.sizeDelta = new Vector2(236f, 22f);

            m_OnboardingGroup = pill.gameObject.AddComponent<CanvasGroup>();
            m_OnboardingGroup.alpha = 0f;
            m_OnboardingGroup.interactable = false;
            m_OnboardingGroup.blocksRaycasts = false;
        }

        private void BuildRulerCrosshair(Transform parent)
        {
            Image ch = m_Theme.CreateSimpleImage("MeasureCrosshair", parent, m_Theme.MeasureCrosshair, Color.white, true, false);
            ch.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            ch.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ch.rectTransform.sizeDelta = new Vector2(44f, 44f);
            ch.rectTransform.anchoredPosition = Vector2.zero;
            m_RulerCrosshairObj = ch.gameObject;
            m_RulerCrosshairObj.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // LOP 2C: BAN DO MAT BANG 2D THU NHO (114x114px) CHO PHONG S
        // ---------------------------------------------------------------------
        private void BuildRoomMinimapOverlay(Transform parent)
        {
            Image card = m_Theme.CreateSlicedImage("RoomMinimapCard", parent, m_Theme.GlassCard, Color.white, 2.8f, false);
            card.rectTransform.anchorMin = new Vector2(1f, 1f);
            card.rectTransform.anchorMax = new Vector2(1f, 1f);
            card.rectTransform.pivot = new Vector2(1f, 1f);
            card.rectTransform.sizeDelta = new Vector2(118f, 134f);
            card.rectTransform.anchoredPosition = new Vector2(-16f, -104f);
            m_MinimapCardObj = card.gameObject;
            m_MinimapCardObj.SetActive(false);

            // Vung ban do vuong 104x104 ben trong khung kinh bo tron
            RectTransform mapWrap = ARFurnitureUITheme.CreateRect("MapWrap", card.rectTransform);
            mapWrap.anchorMin = new Vector2(0.5f, 1f);
            mapWrap.anchorMax = new Vector2(0.5f, 1f);
            mapWrap.pivot = new Vector2(0.5f, 1f);
            mapWrap.sizeDelta = new Vector2(102f, 102f);
            mapWrap.anchoredPosition = new Vector2(0f, -8f);

            Image maskImg = mapWrap.gameObject.AddComponent<Image>();
            maskImg.sprite = m_Theme.RectSolid;
            maskImg.type = Image.Type.Sliced;
            maskImg.pixelsPerUnitMultiplier = 4.0f;
            maskImg.color = Color.white;
            Mask m = mapWrap.gameObject.AddComponent<Mask>();
            m.showMaskGraphic = false;

            RectTransform rawRt = ARFurnitureUITheme.CreateRect("MapRaw", mapWrap);
            ARFurnitureUITheme.StretchFill(rawRt);
            m_MinimapRawImage = rawRt.gameObject.AddComponent<RawImage>();
            m_MinimapRawImage.texture = m_MinimapRenderer != null ? m_MinimapRenderer.Texture : null;
            m_MinimapRawImage.raycastTarget = false;

            m_MinimapDimsTxt = m_Theme.CreateLabel("Dims", card.rectTransform, "2D Top-Down", 9, m_Theme.FontSemiBold, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter);
            m_MinimapDimsTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_MinimapDimsTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            m_MinimapDimsTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            m_MinimapDimsTxt.rectTransform.sizeDelta = new Vector2(-8f, 18f);
            m_MinimapDimsTxt.rectTransform.anchoredPosition = new Vector2(0f, 5f);
        }

        // ---------------------------------------------------------------------
        // TOP FLOATING BAR (CHE DO THUONG MAI GONG GANG vs CHE DO BAO VE GVHD)
        // ---------------------------------------------------------------------
        private void BuildTopArea(Transform parent)
        {
            RectTransform topStack = ARFurnitureUITheme.CreateRect("TopArea", parent);
            topStack.anchorMin = new Vector2(0f, 1f);
            topStack.anchorMax = new Vector2(1f, 1f);
            topStack.pivot = new Vector2(0.5f, 1f);
            topStack.offsetMin = new Vector2(16f, -320f);
            topStack.offsetMax = new Vector2(-16f, -8f);

            VerticalLayoutGroup vlg = topStack.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BuildTopPlacementRow(topStack);
            BuildTopRulerRow(topStack);
            BuildTopRoomRow(topStack);

            // Dynamic Status Capsule (100% bo ban nguyet sac net + padding 18px)
            RectTransform statusWrap = ARFurnitureUITheme.CreateRect("StatusWrap", topStack);
            statusWrap.sizeDelta = new Vector2(0f, 34f);

            Image statusBg = m_Theme.CreateSlicedImage("StatusPill", statusWrap, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(34f), false);
            m_StatusPillRect = statusBg.rectTransform;
            m_StatusPillRect.anchorMin = new Vector2(0.5f, 0.5f);
            m_StatusPillRect.anchorMax = new Vector2(0.5f, 0.5f);
            m_StatusPillRect.pivot = new Vector2(0.5f, 0.5f);
            m_StatusPillRect.sizeDelta = new Vector2(260f, 34f);

            HorizontalLayoutGroup shlg = statusBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            shlg.childAlignment = TextAnchor.MiddleCenter;
            shlg.spacing = 7f;
            shlg.padding = new RectOffset(18, 20, 0, 0);
            shlg.childControlWidth = true;
            shlg.childControlHeight = false;
            shlg.childForceExpandWidth = false;
            shlg.childForceExpandHeight = false;

            ContentSizeFitter scsf = statusBg.gameObject.AddComponent<ContentSizeFitter>();
            scsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            m_StatusDot = m_Theme.CreateSimpleImage("Dot", m_StatusPillRect, m_Theme.StatusDot, ARFurnitureUITheme.Emerald, true, false);
            m_StatusDot.rectTransform.sizeDelta = new Vector2(12f, 12f);
            LayoutElement dotLe = m_StatusDot.gameObject.AddComponent<LayoutElement>();
            dotLe.minWidth = 12f;
            dotLe.preferredWidth = 12f;
            dotLe.preferredHeight = 12f;

            m_StatusLabel = m_Theme.CreateLabel("StatusText", m_StatusPillRect, "Sẵn sàng đặt nội thất", 12, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleLeft);
            m_StatusLabel.rectTransform.sizeDelta = new Vector2(180f, 20f);

            // Camera Geometry Telemetry Card (hien trong Che do Bao ve GVHD)
            BuildCameraGeoCard(topStack);

            // Tracking Guidance Alert Pill
            Image warnBg = m_Theme.CreateSlicedImage("WarnPill", topStack, m_Theme.GlassPill, new Color(1f, 0.88f, 0.65f, 1f), ARFurnitureUITheme.CapsulePpu(36f), false);
            warnBg.rectTransform.sizeDelta = new Vector2(0f, 36f);
            Image warnTint = m_Theme.CreateSlicedImage("Tint", warnBg.rectTransform, m_Theme.PillSolid, ARFurnitureUITheme.AmberSoft, ARFurnitureUITheme.CapsulePpu(28f), false);
            ARFurnitureUITheme.StretchFill(warnTint.rectTransform, 4f, 4f, 4f, 4f);
            m_WarnPillTxt = m_Theme.CreateLabel("Txt", warnBg.rectTransform, "", 11, m_Theme.FontSemiBold, new Color(1f, 0.94f, 0.78f, 1f), TextAnchor.MiddleCenter, true);
            ARFurnitureUITheme.StretchFill(m_WarnPillTxt.rectTransform, 18f, 4f, 18f, 4f);
            m_WarnPillObj = warnBg.gameObject;
            m_WarnPillObj.SetActive(false);

            // Transient Toast Notification Pill
            Image toastBg = m_Theme.CreateSlicedImage("ToastPill", topStack, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(36f), false);
            toastBg.rectTransform.sizeDelta = new Vector2(0f, 36f);
            Image toastTint = m_Theme.CreateSlicedImage("Tint", toastBg.rectTransform, m_Theme.PillSolid, ARFurnitureUITheme.CyanSoft, ARFurnitureUITheme.CapsulePpu(28f), false);
            ARFurnitureUITheme.StretchFill(toastTint.rectTransform, 4f, 4f, 4f, 4f);
            m_ToastPillTxt = m_Theme.CreateLabel("Txt", toastBg.rectTransform, "", 11, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter, true);
            ARFurnitureUITheme.StretchFill(m_ToastPillTxt.rectTransform, 18f, 4f, 18f, 4f);
            m_ToastPillObj = toastBg.gameObject;
            m_ToastPillObj.SetActive(false);
        }

        private void BuildTopPlacementRow(Transform parent)
        {
            RectTransform row = ARFurnitureUITheme.CreateRect("TopPlacementRow", parent);
            row.sizeDelta = new Vector2(0f, 52f);
            m_TopPlacementRow = row.gameObject;

            // 1A. Trai (Che do Thuong mai): Nhan tinh gon "AR Studio" (bo ban nguyet chuan + du padding ngang)
            Button brandBtn = m_Theme.CreatePillButton("BrandPill", row, "AR Studio", "ic_dim3d", 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = !m_ShowSettingsPopover;
            }, out Image brandBg, out _, out Image brandIc, true, ARFurnitureUITheme.CapsulePpu(36f));
            brandIc.color = ARFurnitureUITheme.EmeraldBright;
            LayoutElement bicLe = brandIc.GetComponent<LayoutElement>();
            if (bicLe != null) { bicLe.minWidth = 14f; bicLe.preferredWidth = 14f; bicLe.preferredHeight = 14f; }
            brandIc.rectTransform.sizeDelta = new Vector2(14f, 14f);
            brandBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            brandBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            brandBg.rectTransform.pivot = new Vector2(0f, 1f);
            brandBg.rectTransform.sizeDelta = new Vector2(110f, 36f);
            brandBg.rectTransform.anchoredPosition = Vector2.zero;
            HorizontalLayoutGroup brHlg = brandBtn.GetComponent<HorizontalLayoutGroup>();
            if (brHlg != null) { brHlg.padding = new RectOffset(12, 12, 0, 0); brHlg.spacing = 5f; }
            m_BrandBadgeObj = brandBtn.gameObject;

            // 1B. Trai (Che do Bao ve GVHD): Thanh chuyen [ A | B | C ] (bo ban nguyet chuan 36pt)
            Image segGlass = m_Theme.CreateSlicedImage("ModeSegmented", row, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(36f), true);
            segGlass.rectTransform.anchorMin = new Vector2(0f, 1f);
            segGlass.rectTransform.anchorMax = new Vector2(0f, 1f);
            segGlass.rectTransform.pivot = new Vector2(0f, 1f);
            segGlass.rectTransform.sizeDelta = new Vector2(106f, 36f);
            segGlass.rectTransform.anchoredPosition = Vector2.zero;
            m_ModeSegmentedObj = segGlass.gameObject;

            HorizontalLayoutGroup segHlg = segGlass.gameObject.AddComponent<HorizontalLayoutGroup>();
            segHlg.padding = new RectOffset(3, 3, 3, 3);
            segHlg.spacing = 2f;
            segHlg.childAlignment = TextAnchor.MiddleCenter;
            segHlg.childControlWidth = true;
            segHlg.childControlHeight = true;
            segHlg.childForceExpandWidth = true;
            segHlg.childForceExpandHeight = true;

            string[] modeTitles = { "A", "B", "C" };
            ExperimentMode[] modes = { ExperimentMode.BaselineA, ExperimentMode.ProposedB, ExperimentMode.ProposedC };
            for (int i = 0; i < 3; i++)
            {
                ExperimentMode capturedMode = modes[i];
                m_Theme.CreateSegmentButton(
                    $"Mode_{modeTitles[i]}",
                    segGlass.rectTransform,
                    modeTitles[i],
                    11,
                    Color.clear,
                    ARFurnitureUITheme.InkSecondary,
                    () => SwitchPlacementModeSafe(capturedMode),
                    out m_ModeChipBgs[i],
                    out m_ModeChipLabels[i],
                    ARFurnitureUITheme.CapsulePpu(30f));
            }

            // 2. Phai: 4 nut chinh de hieu ngay (Xem phong | Thuoc | Phong S | Cai dat) - an han GVHD vao trong Cai dat
            RectTransform rightGroup = ARFurnitureUITheme.CreateRect("TopRightTools", row);
            rightGroup.anchorMin = new Vector2(1f, 1f);
            rightGroup.anchorMax = new Vector2(1f, 1f);
            rightGroup.pivot = new Vector2(1f, 1f);
            rightGroup.sizeDelta = new Vector2(248f, 52f);
            rightGroup.anchoredPosition = Vector2.zero;

            HorizontalLayoutGroup rhlg = rightGroup.gameObject.AddComponent<HorizontalLayoutGroup>();
            rhlg.childAlignment = TextAnchor.UpperRight;
            rhlg.spacing = 6f;
            rhlg.childControlWidth = false;
            rhlg.childControlHeight = false;

            m_Theme.CreateLabeledCircleButton("BtnViewRoom", rightGroup, "ic_eye", "Xem phòng", 35f, 48f, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = false;
                m_ShowSettingsPopover = false;
                placementController?.ToggleViewRoomMode();
                HapticFeedbackHelper.TriggerRotateTick();
            }, out m_ViewModeBtnBg, out m_ViewModeBtnIcon, out _);

            m_Theme.CreateLabeledCircleButton("BtnRuler", rightGroup, "ic_ruler", "Thước", 35f, 38f, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = false;
                m_ShowSettingsPopover = false;
                roomModel?.CancelPendingTap();
                modeSwitcher?.ToggleRulerTool();
            }, out _, out _, out _);

            m_Theme.CreateLabeledCircleButton("BtnRoomS", rightGroup, "ic_room", "Phòng S", 35f, 42f, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = false;
                m_ShowSettingsPopover = false;
                roomModel?.CancelPendingTap();
                modeSwitcher?.ToggleRoomSetupTool();
            }, out _, out _, out _);

            // Nut ghi Log (chi hien khi bat Che do Thuc nghiem trong Cai dat hoac khi dang ghi log)
            Button recBtn = m_Theme.CreatePillButton(
                "BtnRecord",
                rightGroup,
                "",
                "ic_rec",
                10,
                Color.white,
                ARFurnitureUITheme.InkPrimary,
                ToggleExperimentTrial,
                out m_RecBtnBg,
                out m_RecBtnLabel,
                out m_RecBtnIcon,
                true,
                ARFurnitureUITheme.CapsulePpu(35f));
            m_RecBtnRect = recBtn.GetComponent<RectTransform>();
            m_RecBtnRect.sizeDelta = new Vector2(35f, 35f);
            m_RecBtnLayout = recBtn.GetComponent<HorizontalLayoutGroup>();
            if (m_RecBtnLayout != null) m_RecBtnLayout.padding = new RectOffset(0, 0, 0, 0);
            m_RecBtnLabel.gameObject.SetActive(false);
            m_RecBtnObj = recBtn.gameObject;

            m_Theme.CreateLabeledCircleButton("BtnSliders", rightGroup, "ic_sliders", "Cài đặt", 35f, 40f, () =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = !m_ShowSettingsPopover;
                if (m_ShowSettingsPopover)
                {
                    m_CatalogState = CatalogSheetState.Closed;
                    m_ShowLayoutSheet = false;
                    m_PendingClearAllPlaced = false;
                }
            }, out m_SlidersBtnBg, out m_SlidersBtnIcon, out _);
        }

        private void BuildTopRulerRow(Transform parent)
        {
            RectTransform row = ARFurnitureUITheme.CreateRect("TopRulerRow", parent);
            row.sizeDelta = new Vector2(0f, 52f);
            m_TopRulerRow = row.gameObject;
            m_TopRulerRow.SetActive(false);

            m_Theme.CreateCircleIconButton("Back", row, "ic_back", 38f, () =>
            {
                NotifyHudClick();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }, out Image backBg, out _);
            backBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            backBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            backBg.rectTransform.pivot = new Vector2(0f, 1f);

            Image titlePill = m_Theme.CreateSlicedImage("TitlePill", row, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(38f), false);
            titlePill.rectTransform.anchorMin = new Vector2(0f, 1f);
            titlePill.rectTransform.anchorMax = new Vector2(0f, 1f);
            titlePill.rectTransform.pivot = new Vector2(0f, 1f);
            titlePill.rectTransform.sizeDelta = new Vector2(118f, 38f);
            titlePill.rectTransform.anchoredPosition = new Vector2(44f, 0f);
            Text tt = m_Theme.CreateLabel("Title", titlePill.rectTransform, "Thước đo AR", 12, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(tt.rectTransform);

            RectTransform rightG = ARFurnitureUITheme.CreateRect("Right", row);
            rightG.anchorMin = new Vector2(1f, 1f);
            rightG.anchorMax = new Vector2(1f, 1f);
            rightG.pivot = new Vector2(1f, 1f);
            rightG.sizeDelta = new Vector2(174f, 52f);
            HorizontalLayoutGroup rhlg = rightG.gameObject.AddComponent<HorizontalLayoutGroup>();
            rhlg.childAlignment = TextAnchor.UpperRight;
            rhlg.spacing = 6f;
            rhlg.childControlWidth = false;
            rhlg.childControlHeight = false;

            // Moc chuan groundtruth chi hien khi bat che do GVHD (nguoi dung thuong khong bi nham voi ket qua do)
            Button gtBtn = m_Theme.CreatePillButton("BtnGT", rightG, "Mốc 1.00m", null, 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                arRuler?.CycleGroundtruthPreset();
            }, out _, out m_RulerGtLabel, out _, true, ARFurnitureUITheme.CapsulePpu(36f));
            gtBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(114f, 36f);
            m_RulerGtBtnObj = gtBtn.gameObject;

            m_Theme.CreateLabeledCircleButton("BtnGrid", rightG, "ic_grid", "Lưới sàn", 36f, 42f, () =>
            {
                NotifyHudClick();
                placementController?.TogglePlaneVisuals();
            }, out m_RulerGridBg, out _, out _);
        }

        private void BuildTopRoomRow(Transform parent)
        {
            RectTransform row = ARFurnitureUITheme.CreateRect("TopRoomRow", parent);
            row.sizeDelta = new Vector2(0f, 52f);
            m_TopRoomRow = row.gameObject;
            m_TopRoomRow.SetActive(false);

            m_Theme.CreateCircleIconButton("Back", row, "ic_back", 38f, () =>
            {
                NotifyHudClick();
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }, out Image backBg, out _);
            backBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            backBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            backBg.rectTransform.pivot = new Vector2(0f, 1f);

            Image titlePill = m_Theme.CreateSlicedImage("TitlePill", row, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(38f), false);
            titlePill.rectTransform.anchorMin = new Vector2(0f, 1f);
            titlePill.rectTransform.anchorMax = new Vector2(0f, 1f);
            titlePill.rectTransform.pivot = new Vector2(0f, 1f);
            titlePill.rectTransform.sizeDelta = new Vector2(174f, 38f);
            titlePill.rectTransform.anchoredPosition = new Vector2(44f, 0f);
            m_RoomTopTitle = m_Theme.CreateLabel("Title", titlePill.rectTransform, "Phòng S · 0 góc", 12, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(m_RoomTopTitle.rectTransform);

            RectTransform rightG = ARFurnitureUITheme.CreateRect("Right", row);
            rightG.anchorMin = new Vector2(1f, 1f);
            rightG.anchorMax = new Vector2(1f, 1f);
            rightG.pivot = new Vector2(1f, 1f);
            rightG.sizeDelta = new Vector2(96f, 52f);
            HorizontalLayoutGroup rhlg = rightG.gameObject.AddComponent<HorizontalLayoutGroup>();
            rhlg.childAlignment = TextAnchor.UpperRight;
            rhlg.spacing = 6f;
            rhlg.childControlWidth = false;
            rhlg.childControlHeight = false;

            Button geoBtn = m_Theme.CreateLabeledCircleButton("BtnGeo", rightG, "ic_camera", "Camera", 36f, 40f, () =>
            {
                NotifyHudClick();
                m_ShowCameraDebugCard = !m_ShowCameraDebugCard;
            }, out m_RoomGeoBg, out _, out _);
            m_RoomGeoBtnObj = geoBtn.transform.parent.gameObject;

            m_Theme.CreateLabeledCircleButton("BtnGrid", rightG, "ic_grid", "Lưới sàn", 36f, 42f, () =>
            {
                NotifyHudClick();
                placementController?.TogglePlaneVisuals();
            }, out m_RoomGridBg, out _, out _);
        }

        private void BuildCameraGeoCard(Transform parent)
        {
            Image card = m_Theme.CreateSlicedImage("CameraGeoCard", parent, m_Theme.GlassCard, Color.white, 2.5f, true);
            card.rectTransform.sizeDelta = new Vector2(0f, 118f);
            m_GeoCardObj = card.gameObject;
            m_GeoCardObj.SetActive(false);

            RectTransform inner = ARFurnitureUITheme.CreateRect("Inner", card.rectTransform);
            ARFurnitureUITheme.StretchFill(inner, 14f, 12f, 14f, 12f);

            Image camIc = m_Theme.CreateSimpleImage("Ic", inner, m_Theme.GetIcon("ic_camera"), ARFurnitureUITheme.Cyan, true, false);
            camIc.rectTransform.anchorMin = new Vector2(0f, 1f);
            camIc.rectTransform.anchorMax = new Vector2(0f, 1f);
            camIc.rectTransform.pivot = new Vector2(0f, 1f);
            camIc.rectTransform.sizeDelta = new Vector2(15f, 15f);
            camIc.rectTransform.anchoredPosition = new Vector2(0f, -2f);

            Text title = m_Theme.CreateLabel("Title", inner, "Hình học Camera & Tâm chiếu", 12, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.offsetMin = new Vector2(21f, -20f);
            title.rectTransform.offsetMax = new Vector2(-104f, 0f);

            Image badgeBg = m_Theme.CreateSlicedImage("Badge", inner, m_Theme.PillSolid, ARFurnitureUITheme.CyanSoft, ARFurnitureUITheme.CapsulePpu(20f), false);
            badgeBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            badgeBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            badgeBg.rectTransform.pivot = new Vector2(1f, 1f);
            badgeBg.rectTransform.sizeDelta = new Vector2(74f, 20f);
            badgeBg.rectTransform.anchoredPosition = new Vector2(-26f, 0f);
            m_GeoBadgeTxt = m_Theme.CreateLabel("BadgeTxt", badgeBg.rectTransform, "Depth API", 10, m_Theme.FontSemiBold, new Color(0.76f, 0.94f, 1.00f, 1f), TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(m_GeoBadgeTxt.rectTransform);

            m_Theme.CreateCircleIconButton("Close", inner, "ic_close", 22f, () =>
            {
                NotifyHudClick();
                m_ShowCameraDebugCard = false;
            }, out Image cbBg, out _, false);
            cbBg.color = ARFurnitureUITheme.ChipIdle;
            cbBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            cbBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            cbBg.rectTransform.pivot = new Vector2(1f, 1f);
            cbBg.rectTransform.anchoredPosition = Vector2.zero;

            RectTransform grid = ARFurnitureUITheme.CreateRect("Grid", inner);
            grid.anchorMin = Vector2.zero;
            grid.anchorMax = Vector2.one;
            grid.offsetMin = Vector2.zero;
            grid.offsetMax = new Vector2(0f, -26f);

            m_GeoValK = CreateGeoTile(grid, "Nội tại K (fx, fy / cx, cy)", new Vector2(0f, 0.52f), new Vector2(0.49f, 1f));
            m_GeoValProj = CreateGeoTile(grid, "Mặt phẳng chiếu P_t", new Vector2(0.51f, 0.52f), new Vector2(1f, 1f));
            m_GeoValCenter = CreateGeoTile(grid, "Tâm chiếu O_c (m)", new Vector2(0f, 0f), new Vector2(0.49f, 0.48f));
            m_GeoValPersp = CreateGeoTile(grid, "Phối cảnh z_c → px", new Vector2(0.51f, 0f), new Vector2(1f, 0.48f));
        }

        private Text CreateGeoTile(Transform parent, string caption, Vector2 aMin, Vector2 aMax)
        {
            Image tile = m_Theme.CreateSlicedImage($"Tile_{caption}", parent, m_Theme.RectSolid, new Color(1f, 1f, 1f, 0.06f), 3.0f, false);
            tile.rectTransform.anchorMin = aMin;
            tile.rectTransform.anchorMax = aMax;
            tile.rectTransform.offsetMin = Vector2.zero;
            tile.rectTransform.offsetMax = Vector2.zero;

            Text cap = m_Theme.CreateLabel("Cap", tile.rectTransform, caption, 9, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary);
            cap.rectTransform.anchorMin = new Vector2(0f, 0.54f);
            cap.rectTransform.anchorMax = new Vector2(1f, 1f);
            cap.rectTransform.offsetMin = new Vector2(8f, 0f);
            cap.rectTransform.offsetMax = new Vector2(-6f, -2f);

            Text val = m_Theme.CreateLabel("Val", tile.rectTransform, "--", 11, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary);
            val.rectTransform.anchorMin = new Vector2(0f, 0f);
            val.rectTransform.anchorMax = new Vector2(1f, 0.58f);
            val.rectTransform.offsetMin = new Vector2(8f, 2f);
            val.rectTransform.offsetMax = new Vector2(-6f, 0f);
            return val;
        }

        // ---------------------------------------------------------------------
        // QUICK SETTINGS POPOVER (Top Right iOS Glass Menu)
        // ---------------------------------------------------------------------
        private void BuildSettingsPopover(Transform parent)
        {
            RectTransform root = ARFurnitureUITheme.CreateRect("SettingsPopoverRoot", parent);
            ARFurnitureUITheme.StretchFill(root);
            m_PopoverRoot = root.gameObject;
            m_PopoverRoot.SetActive(false);

            Image dismiss = root.gameObject.AddComponent<Image>();
            dismiss.color = new Color(0f, 0f, 0f, 0.001f);
            Button dismissBtn = root.gameObject.AddComponent<Button>();
            dismissBtn.transition = Selectable.Transition.None;
            dismissBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = false;
            });

            Image card = m_Theme.CreateSlicedImage("PopoverCard", root, m_Theme.RectSolid, new Color(0.055f, 0.086f, 0.155f, 0.94f), 2.4f, true);
            m_PopoverCardRect = card.rectTransform;
            card.rectTransform.anchorMin = new Vector2(1f, 1f);
            card.rectTransform.anchorMax = new Vector2(1f, 1f);
            card.rectTransform.pivot = new Vector2(1f, 1f);
            card.rectTransform.sizeDelta = new Vector2(292f, 368f);
            card.rectTransform.anchoredPosition = new Vector2(-14f, -60f);
            Image cardBorder = m_Theme.CreateSlicedImage("Border", card.rectTransform, m_Theme.RectBorder, new Color(1f, 1f, 1f, 0.18f), 2.4f, false);
            ARFurnitureUITheme.StretchFill(cardBorder.rectTransform);
            LayoutElement cbLe = cardBorder.gameObject.AddComponent<LayoutElement>();
            cbLe.ignoreLayout = true;

            VerticalLayoutGroup vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 14, 12);
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter pcsf = card.gameObject.AddComponent<ContentSizeFitter>();
            pcsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            pcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text head = m_Theme.CreateLabel("Head", card.rectTransform, "Cài đặt hiển thị", 13, m_Theme.FontBold, ARFurnitureUITheme.InkSecondary);
            LayoutElement hle = head.gameObject.AddComponent<LayoutElement>();
            hle.minHeight = 22f;
            hle.preferredHeight = 22f;

            m_SwPlanes = m_Theme.CreateSwitchRow(card.rectTransform, "ic_grid", "Lưới mặt phẳng AR", () =>
            {
                NotifyHudClick();
                placementController?.TogglePlaneVisuals();
            });
            m_SwDim3D = m_Theme.CreateSwitchRow(card.rectTransform, "ic_dim3d", "Thước kích thước 3D", () =>
            {
                NotifyHudClick();
                placementController?.ToggleDimensionGizmo();
            });

            RectTransform rotRow = ARFurnitureUITheme.CreateRect("RotStepRow", card.rectTransform);
            LayoutElement rle = rotRow.gameObject.AddComponent<LayoutElement>();
            rle.minHeight = 40f;
            rle.preferredHeight = 40f;
            Image rotIc = m_Theme.CreateSimpleImage("Ic", rotRow, m_Theme.GetIcon("ic_rot_r"), ARFurnitureUITheme.InkSecondary, true, false);
            rotIc.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            rotIc.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            rotIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
            rotIc.rectTransform.anchoredPosition = new Vector2(14f, 0f);
            Text rotLbl = m_Theme.CreateLabel("Lbl", rotRow, "Bước xoay", 13, m_Theme.FontMedium, ARFurnitureUITheme.InkPrimary);
            rotLbl.rectTransform.anchorMin = Vector2.zero;
            rotLbl.rectTransform.anchorMax = Vector2.one;
            rotLbl.rectTransform.offsetMin = new Vector2(36f, 0f);
            rotLbl.rectTransform.offsetMax = new Vector2(-124f, 0f);

            Image rotSegBg = m_Theme.CreateSlicedImage("RotSeg", rotRow, m_Theme.PillSolid, ARFurnitureUITheme.ChipIdle, ARFurnitureUITheme.CapsulePpu(26f), false);
            rotSegBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            rotSegBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            rotSegBg.rectTransform.pivot = new Vector2(1f, 0.5f);
            rotSegBg.rectTransform.sizeDelta = new Vector2(116f, 26f);
            rotSegBg.rectTransform.anchoredPosition = new Vector2(-4f, 0f);
            HorizontalLayoutGroup rshlg = rotSegBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            rshlg.padding = new RectOffset(2, 2, 2, 2);
            rshlg.spacing = 2f;
            rshlg.childControlWidth = true;
            rshlg.childControlHeight = true;
            rshlg.childForceExpandWidth = true;
            rshlg.childForceExpandHeight = true;

            m_Theme.CreateSegmentButton("R90", rotSegBg.rectTransform, "90°", 10, Color.clear, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_RotateStepDeg = 90f;
            }, out m_Rot90Bg, out m_Rot90Txt, ARFurnitureUITheme.CapsulePpu(22f));
            m_Theme.CreateSegmentButton("R15", rotSegBg.rectTransform, "15°", 10, Color.clear, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_RotateStepDeg = 15f;
            }, out m_Rot15Bg, out m_Rot15Txt, ARFurnitureUITheme.CapsulePpu(22f));
            m_Theme.CreateSegmentButton("R1", rotSegBg.rectTransform, "1°", 10, Color.clear, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_RotateStepDeg = 1f;
            }, out m_Rot1Bg, out m_Rot1Txt, ARFurnitureUITheme.CapsulePpu(22f));

            m_Theme.CreateHorizontalDivider(card.rectTransform);

            RectTransform layRow = ARFurnitureUITheme.CreateRect("LayoutRow", card.rectTransform);
            LayoutElement lle = layRow.gameObject.AddComponent<LayoutElement>();
            lle.minHeight = 38f;
            lle.preferredHeight = 38f;
            Image layHit = layRow.gameObject.AddComponent<Image>();
            layHit.color = new Color(1f, 1f, 1f, 0.001f);
            Button layBtn = layRow.gameObject.AddComponent<Button>();
            layBtn.transition = Selectable.Transition.None;
            layBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = false;
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = true;
            });
            Image layIc = m_Theme.CreateSimpleImage("Ic", layRow, m_Theme.GetIcon("ic_layout"), ARFurnitureUITheme.Cyan, true, false);
            layIc.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            layIc.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            layIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
            layIc.rectTransform.anchoredPosition = new Vector2(14f, 0f);
            Text layTxt = m_Theme.CreateLabel("Txt", layRow, "Phương án & Danh sách đồ", 13, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary);
            layTxt.rectTransform.anchorMin = Vector2.zero;
            layTxt.rectTransform.anchorMax = Vector2.one;
            layTxt.rectTransform.offsetMin = new Vector2(36f, 0f);
            layTxt.rectTransform.offsetMax = new Vector2(-24f, 0f);
            Text chev = m_Theme.CreateLabel("Chev", layRow, ">", 14, m_Theme.FontBold, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleRight);
            chev.rectTransform.anchorMin = Vector2.zero;
            chev.rectTransform.anchorMax = Vector2.one;
            chev.rectTransform.offsetMin = Vector2.zero;
            chev.rectTransform.offsetMax = new Vector2(-8f, 0f);

            // Nut Xoa het do da dat (2 nhip xac nhan, giu nguyen mat san AR)
            RectTransform clrRow = ARFurnitureUITheme.CreateRect("ClearPlacedRow", card.rectTransform);
            LayoutElement clle = clrRow.gameObject.AddComponent<LayoutElement>();
            clle.minHeight = 38f;
            clle.preferredHeight = 38f;
            Image clrHit = clrRow.gameObject.AddComponent<Image>();
            clrHit.color = new Color(1f, 1f, 1f, 0.001f);
            Button clrBtn = clrRow.gameObject.AddComponent<Button>();
            clrBtn.transition = Selectable.Transition.None;
            clrBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                if (placementController == null || placementController.PlacedCount == 0) return;
                if (m_PendingClearAllPlaced && Time.realtimeSinceStartup <= m_PendingClearAllExpiresAt)
                {
                    m_PendingClearAllPlaced = false;
                    m_ShowSettingsPopover = false;
                    placementController.ClearAllPlaced();
                    HapticFeedbackHelper.TriggerCollisionWarning();
                    placementController.ShowStatusNotice("Đã xóa toàn bộ đồ đã đặt (giữ nguyên mặt sàn)", 3.0f);
                }
                else
                {
                    m_PendingClearAllPlaced = true;
                    m_PendingClearAllExpiresAt = Time.realtimeSinceStartup + 3.2f;
                    HapticFeedbackHelper.TriggerRotateTick();
                }
            });
            m_ClearAllPlacedIc = m_Theme.CreateSimpleImage("Ic", clrRow, m_Theme.GetIcon("ic_trash"), ARFurnitureUITheme.CoralBright, true, false);
            m_ClearAllPlacedIc.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            m_ClearAllPlacedIc.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            m_ClearAllPlacedIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
            m_ClearAllPlacedIc.rectTransform.anchoredPosition = new Vector2(14f, 0f);
            m_ClearAllPlacedTxt = m_Theme.CreateLabel("Txt", clrRow, "Xóa hết đồ đã đặt", 13, m_Theme.FontSemiBold, ARFurnitureUITheme.CoralBright);
            m_ClearAllPlacedTxt.rectTransform.anchorMin = Vector2.zero;
            m_ClearAllPlacedTxt.rectTransform.anchorMax = Vector2.one;
            m_ClearAllPlacedTxt.rectTransform.offsetMin = new Vector2(36f, 0f);
            m_ClearAllPlacedTxt.rectTransform.offsetMax = new Vector2(-10f, 0f);

            RectTransform rescanRow = ARFurnitureUITheme.CreateRect("RescanRow", card.rectTransform);
            LayoutElement rsle = rescanRow.gameObject.AddComponent<LayoutElement>();
            rsle.minHeight = 38f;
            rsle.preferredHeight = 38f;
            Image rsHit = rescanRow.gameObject.AddComponent<Image>();
            rsHit.color = new Color(1f, 1f, 1f, 0.001f);
            Button rsBtn = rescanRow.gameObject.AddComponent<Button>();
            rsBtn.transition = Selectable.Transition.None;
            rsBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = false;
                m_PendingClearAllPlaced = false;
                placementController?.ResetARSessionAndRescan();
            });
            Image rsIc = m_Theme.CreateSimpleImage("Ic", rescanRow, m_Theme.GetIcon("ic_rot_l"), ARFurnitureUITheme.Amber, true, false);
            rsIc.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            rsIc.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            rsIc.rectTransform.sizeDelta = new Vector2(18f, 18f);
            rsIc.rectTransform.anchoredPosition = new Vector2(14f, 0f);
            Text rsTxt = m_Theme.CreateLabel("Txt", rescanRow, "Quét lại mặt sàn (Reset AR)", 13, m_Theme.FontSemiBold, ARFurnitureUITheme.Amber);
            rsTxt.rectTransform.anchorMin = Vector2.zero;
            rsTxt.rectTransform.anchorMax = Vector2.one;
            rsTxt.rectTransform.offsetMin = new Vector2(36f, 0f);
            rsTxt.rectTransform.offsetMax = new Vector2(-10f, 0f);

            m_Theme.CreateHorizontalDivider(card.rectTransform);

            // Muc phu o day danh rieng cho thuc nghiem Chuong 4 & bao ve (mac dinh TAT -> sach bong cho nguoi dung thuong)
            m_SwDefense = m_Theme.CreateSwitchRow(card.rectTransform, "ic_camera", "Chế độ Thực nghiệm", () =>
            {
                NotifyHudClick();
                SetDefenseMode(!m_DefenseMode);
            });
            m_SwCamGeo = m_Theme.CreateSwitchRow(card.rectTransform, "ic_sliders", "Thẻ Tâm chiếu (K, P_t)", () =>
            {
                NotifyHudClick();
                m_ShowCameraDebugCard = !m_ShowCameraDebugCard;
            });
            m_SwCamGeoRowObj = m_SwCamGeo.RowButton.gameObject;
            m_SwCamGeoRowObj.SetActive(false);

            m_PopoverTelemetryTxt = m_Theme.CreateLabel("Telemetry", card.rectTransform, "FPS 60 · 0.4ms · Vuốt 3 ngón: Thực nghiệm", 10, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter);
            LayoutElement tle = m_PopoverTelemetryTxt.gameObject.AddComponent<LayoutElement>();
            tle.minHeight = 20f;
            tle.preferredHeight = 20f;
        }

        // ---------------------------------------------------------------------
        // PLACEMENT BOTTOM DOCK (CONTEXTUAL BAR 200ms + PEEK 96px + HERO SHUTTER)
        // ---------------------------------------------------------------------
        private void BuildPlacementBottomDock(Transform parent)
        {
            RectTransform dock = ARFurnitureUITheme.CreateRect("PlacementBottomDock", parent);
            dock.anchorMin = new Vector2(0f, 0f);
            dock.anchorMax = new Vector2(1f, 0f);
            dock.pivot = new Vector2(0.5f, 0f);
            dock.offsetMin = new Vector2(16f, 6f);
            dock.offsetMax = new Vector2(-16f, 210f);
            m_PlacementDockRoot = dock.gameObject;

            // Nut mo nhanh thanh Chinh co / Xoay khi thanh ngu canh dang an (giup nguoi dung mo chinh co ngay truoc khi dat)
            Button quickTuneBtn = m_Theme.CreatePillButton("QuickTuneChip", dock, "Chỉnh cỡ · Xoay ▴", "ic_sliders", 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_ManualTransformOpen = true;
                HapticFeedbackHelper.TriggerRotateTick();
            }, out Image qtBg, out _, out Image qtIc, true, ARFurnitureUITheme.CapsulePpu(28f));
            qtBg.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            qtBg.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            qtBg.rectTransform.pivot = new Vector2(0.5f, 0f);
            qtBg.rectTransform.sizeDelta = new Vector2(146f, 28f);
            qtBg.rectTransform.anchoredPosition = new Vector2(0f, 88f);
            if (qtIc != null)
            {
                qtIc.color = ARFurnitureUITheme.Cyan;
                qtIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
                LayoutElement qle = qtIc.GetComponent<LayoutElement>();
                if (qle != null) { qle.minWidth = 12f; qle.preferredWidth = 12f; qle.preferredHeight = 12f; }
            }
            m_QuickTuneChipObj = quickTuneBtn.gameObject;

            // Hang phia tren thanh Contextual Bar khi dang chon mon da dat: nut Nhan ban (1 cham) + goi y cu chi gon
            RectTransform selSubRow = ARFurnitureUITheme.CreateRect("SelectedSubRow", dock);
            selSubRow.anchorMin = new Vector2(0.5f, 0f);
            selSubRow.anchorMax = new Vector2(0.5f, 0f);
            selSubRow.pivot = new Vector2(0.5f, 0f);
            selSubRow.sizeDelta = new Vector2(340f, 28f);
            selSubRow.anchoredPosition = new Vector2(0f, 138f);
            HorizontalLayoutGroup srhlg = selSubRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            srhlg.childAlignment = TextAnchor.MiddleCenter;
            srhlg.spacing = 6f;
            srhlg.childControlWidth = false;
            srhlg.childControlHeight = false;

            Button dupBtn = m_Theme.CreatePillButton("BtnDuplicate", selSubRow, "Nhân bản", "ic_copy", 10, ARFurnitureUITheme.AppleBlue, Color.white, () =>
            {
                NotifyHudClick();
                placementController?.DuplicateSelectedPlacedItem();
            }, out Image dupBg, out _, out Image dupIc, false, ARFurnitureUITheme.CapsulePpu(26f));
            dupBg.rectTransform.sizeDelta = new Vector2(96f, 26f);
            HorizontalLayoutGroup dupHlg = dupBtn.GetComponent<HorizontalLayoutGroup>();
            if (dupHlg != null) { dupHlg.padding = new RectOffset(9, 10, 0, 0); dupHlg.spacing = 4f; }
            if (dupIc != null)
            {
                dupIc.rectTransform.sizeDelta = new Vector2(12f, 12f);
                LayoutElement dle = dupIc.GetComponent<LayoutElement>();
                if (dle != null) { dle.minWidth = 12f; dle.preferredWidth = 12f; dle.preferredHeight = 12f; }
            }

            Image hintBg = m_Theme.CreateSlicedImage("GestureHintPill", selSubRow, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(26f), false);
            hintBg.rectTransform.sizeDelta = new Vector2(228f, 26f);
            Text hintTxt = m_Theme.CreateLabel("Txt", hintBg.rectTransform, "Kéo 1 ngón: Dời · 2 ngón: Xoay/Cỡ", 10, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(hintTxt.rectTransform, 10f, 0f, 10f, 0f);
            m_GestureHintObj = selSubRow.gameObject;
            m_GestureHintObj.SetActive(false);

            // Layer 1A: Contextual Floating Transform Capsule (bo ban nguyet chuan 44pt)
            Image transBar = m_Theme.CreateSlicedImage("TransformCapsule", dock, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(44f), true);
            m_TransformBarRect = transBar.rectTransform;
            m_TransformBarRect.anchorMin = new Vector2(0.5f, 0f);
            m_TransformBarRect.anchorMax = new Vector2(0.5f, 0f);
            m_TransformBarRect.pivot = new Vector2(0.5f, 0f);
            m_TransformBarRect.sizeDelta = new Vector2(358f, 44f);
            m_TransformBarRect.anchoredPosition = new Vector2(0f, 88f);
            m_TransformBarGroup = transBar.gameObject.AddComponent<CanvasGroup>();

            HorizontalLayoutGroup thlg = transBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            thlg.padding = new RectOffset(10, 10, 6, 6);
            thlg.spacing = 4f;
            thlg.childAlignment = TextAnchor.MiddleCenter;
            thlg.childControlWidth = false;
            thlg.childControlHeight = false;

            m_Theme.CreateCircleIconButton("ScaleMinus", transBar.rectTransform, "ic_minus", 30f, () =>
            {
                NotifyHudClick();
                placementController?.AdjustActiveScale(-0.10f);
            }, out m_ScaleMinusBg, out m_ScaleMinusIcon, false);

            Button scaleBtn = m_Theme.CreateSegmentButton("ScaleReset", transBar.rectTransform, "1:1", 12, ARFurnitureUITheme.EmeraldSoft, ARFurnitureUITheme.EmeraldBright, () =>
            {
                NotifyHudClick();
                placementController?.ResetActiveScaleTo1To1();
            }, out m_ScaleResetBg, out m_ScaleResetTxt, ARFurnitureUITheme.CapsulePpu(30f));
            scaleBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(46f, 30f);

            m_Theme.CreateCircleIconButton("ScalePlus", transBar.rectTransform, "ic_plus", 30f, () =>
            {
                NotifyHudClick();
                placementController?.AdjustActiveScale(0.10f);
            }, out m_ScalePlusBg, out m_ScalePlusIcon, false);

            m_Theme.CreateVerticalDivider(transBar.rectTransform, 18f);

            Button fitBtn = m_Theme.CreatePillButton("AutoFit", transBar.rectTransform, "Khớp khe", "ic_fit", 11, ARFurnitureUITheme.ChipIdle, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                placementController?.AutoFitActiveItemToSpace();
            }, out m_FitBtnBg, out m_FitBtnTxt, out m_FitBtnIcon, false, ARFurnitureUITheme.CapsulePpu(30f));
            fitBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(96f, 30f);
            HorizontalLayoutGroup fhlg = fitBtn.GetComponent<HorizontalLayoutGroup>();
            if (fhlg != null) { fhlg.padding = new RectOffset(8, 10, 0, 0); fhlg.spacing = 4f; }
            if (m_FitBtnIcon != null)
            {
                m_FitBtnIcon.rectTransform.sizeDelta = new Vector2(13f, 13f);
                LayoutElement fle = m_FitBtnIcon.GetComponent<LayoutElement>();
                if (fle != null) { fle.minWidth = 13f; fle.preferredWidth = 13f; fle.preferredHeight = 13f; }
            }

            m_Theme.CreateVerticalDivider(transBar.rectTransform, 18f);

            m_Theme.CreateCircleIconButton("RotL", transBar.rectTransform, "ic_rot_l", 30f, () =>
            {
                NotifyHudClick();
                placementController?.RotateActiveItem(-m_RotateStepDeg);
            }, out Image rlBg, out _, false);
            rlBg.color = ARFurnitureUITheme.ChipIdle;

            m_Theme.CreateCircleIconButton("RotR", transBar.rectTransform, "ic_rot_r", 30f, () =>
            {
                NotifyHudClick();
                placementController?.RotateActiveItem(m_RotateStepDeg);
            }, out Image rrBg, out _, false);
            rrBg.color = ARFurnitureUITheme.ChipIdle;

            m_Theme.CreateVerticalDivider(transBar.rectTransform, 18f);

            m_Theme.CreateCircleIconButton("Dim3D", transBar.rectTransform, "ic_dim3d", 30f, () =>
            {
                NotifyHudClick();
                placementController?.ToggleDimensionGizmo();
            }, out m_DimToggleBg, out m_DimToggleIcon, false);

            // Layer 1B: Danh muc thu gon Peek Strip (cao ~102pt, cuon ngang 8 anh 3D studio doi do 1 cham)
            BuildCatalogPeekStrip(dock);

            // Layer 2: Hero Action Row (Active Product Pill | Hero Shutter + Label | Phuong an & Hoan tac + Labels)
            RectTransform heroRow = ARFurnitureUITheme.CreateRect("HeroRow", dock);
            heroRow.anchorMin = new Vector2(0f, 0f);
            heroRow.anchorMax = new Vector2(1f, 0f);
            heroRow.pivot = new Vector2(0.5f, 0f);
            heroRow.sizeDelta = new Vector2(0f, 82f);
            heroRow.anchoredPosition = Vector2.zero;

            // Left: Active Furniture Pill (bo ban nguyet chuan 54pt + goi y "Doi mau")
            Image catPill = m_Theme.CreateSlicedImage("ActiveItemPill", heroRow, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(54f), true);
            catPill.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            catPill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            catPill.rectTransform.pivot = new Vector2(0f, 0.5f);
            catPill.rectTransform.sizeDelta = new Vector2(134f, 54f);
            catPill.rectTransform.anchoredPosition = new Vector2(0f, 5f);

            Button catBtn = catPill.gameObject.AddComponent<Button>();
            catBtn.transition = Selectable.Transition.None;
            catPill.gameObject.AddComponent<UIPressFeedback>();
            catBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = false;
                m_ShowLayoutSheet = false;
                m_CatalogState = m_CatalogState == CatalogSheetState.Closed
                    ? CatalogSheetState.Peek
                    : CatalogSheetState.Closed;
            });

            Image miniFrame = m_Theme.CreateSlicedImage("ThumbBg", catPill.rectTransform, m_Theme.StudioCardBg, Color.white, 4.0f, false);
            miniFrame.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            miniFrame.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            miniFrame.rectTransform.pivot = new Vector2(0f, 0.5f);
            miniFrame.rectTransform.sizeDelta = new Vector2(36f, 36f);
            miniFrame.rectTransform.anchoredPosition = new Vector2(9f, 0f);

            m_ActiveItemThumb = m_Theme.CreateSimpleImage("Thumb", miniFrame.rectTransform, null, Color.white, true, false);
            ARFurnitureUITheme.StretchFill(m_ActiveItemThumb.rectTransform, 3f, 3f, 3f, 3f);

            m_ActiveItemNameTxt = m_Theme.CreateLabel("Name", catPill.rectTransform, "Ghế đơn", 11, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
            m_ActiveItemNameTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            m_ActiveItemNameTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_ActiveItemNameTxt.rectTransform.offsetMin = new Vector2(50f, 0f);
            m_ActiveItemNameTxt.rectTransform.offsetMax = new Vector2(-10f, -7f);

            m_ActiveItemMetaTxt = m_Theme.CreateLabel("Meta", catPill.rectTransform, "Đổi mẫu ▴ · 1:1", 9, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary);
            m_ActiveItemMetaTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_ActiveItemMetaTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            m_ActiveItemMetaTxt.rectTransform.offsetMin = new Vector2(50f, 7f);
            m_ActiveItemMetaTxt.rectTransform.offsetMax = new Vector2(-10f, 0f);

            // Center: HERO Circular Shutter Button (64x64) + Nhan chu ro rang ben duoi
            RectTransform heroWrap = ARFurnitureUITheme.CreateRect("HeroPlaceWrap", heroRow);
            heroWrap.anchorMin = new Vector2(0.5f, 0.5f);
            heroWrap.anchorMax = new Vector2(0.5f, 0.5f);
            heroWrap.sizeDelta = new Vector2(72f, 80f);
            heroWrap.anchoredPosition = Vector2.zero;

            RectTransform heroBtnRt = ARFurnitureUITheme.CreateRect("HeroPlaceButton", heroWrap);
            heroBtnRt.anchorMin = new Vector2(0.5f, 1f);
            heroBtnRt.anchorMax = new Vector2(0.5f, 1f);
            heroBtnRt.pivot = new Vector2(0.5f, 1f);
            heroBtnRt.sizeDelta = new Vector2(64f, 64f);
            heroBtnRt.anchoredPosition = Vector2.zero;

            m_HeroOuterRing = heroBtnRt.gameObject.AddComponent<Image>();
            m_HeroOuterRing.sprite = m_Theme.CircleRing;
            m_HeroOuterRing.color = ARFurnitureUITheme.Emerald;
            m_HeroOuterRing.raycastTarget = true;
            m_HeroBtnGroup = heroBtnRt.gameObject.AddComponent<CanvasGroup>();

            Button heroBtn = heroBtnRt.gameObject.AddComponent<Button>();
            heroBtn.transition = Selectable.Transition.None;
            heroBtnRt.gameObject.AddComponent<UIPressFeedback>();
            heroBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = false;
                m_ShowSettingsPopover = false;
                m_ManualTransformOpen = false;
                placementController?.ConfirmCurrentPlacement();
            });

            m_HeroInnerCircle = m_Theme.CreateSimpleImage("Inner", heroBtnRt, m_Theme.CircleSolidShadow, Color.white, true, false);
            m_HeroInnerCircle.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            m_HeroInnerCircle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            m_HeroInnerCircle.rectTransform.sizeDelta = new Vector2(53f, 53f);

            m_HeroIcon = m_Theme.CreateSimpleImage("Icon", m_HeroInnerCircle.rectTransform, m_Theme.GetIcon("ic_plus"), ARFurnitureUITheme.InkDark, true, false);
            m_HeroIcon.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            m_HeroIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            m_HeroIcon.rectTransform.sizeDelta = new Vector2(22f, 22f);

            m_HeroCaptionTxt = m_Theme.CreateLabel("HeroCap", heroWrap, "Đặt đồ", 10, m_Theme.FontBold, Color.white, TextAnchor.UpperCenter, false);
            m_HeroCaptionTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_HeroCaptionTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            m_HeroCaptionTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            m_HeroCaptionTxt.rectTransform.sizeDelta = new Vector2(10f, 15f);
            m_HeroCaptionTxt.rectTransform.anchoredPosition = Vector2.zero;
            Outline heroOl = m_HeroCaptionTxt.gameObject.AddComponent<Outline>();
            heroOl.effectColor = new Color(0.03f, 0.06f, 0.12f, 0.85f);
            heroOl.effectDistance = new Vector2(0.85f, -0.85f);

            // Right (Normal state): Phuong an + Hoan tac (kem nhan tieng Viet ben duoi)
            RectTransform rNorm = ARFurnitureUITheme.CreateRect("RightNormal", heroRow);
            rNorm.anchorMin = new Vector2(1f, 0.5f);
            rNorm.anchorMax = new Vector2(1f, 0.5f);
            rNorm.pivot = new Vector2(1f, 0.5f);
            rNorm.sizeDelta = new Vector2(114f, 62f);
            rNorm.anchoredPosition = new Vector2(0f, 2f);
            m_RightNormalGroup = rNorm.gameObject;

            HorizontalLayoutGroup rnhlg = rNorm.gameObject.AddComponent<HorizontalLayoutGroup>();
            rnhlg.childAlignment = TextAnchor.UpperRight;
            rnhlg.spacing = 6f;
            rnhlg.childControlWidth = false;
            rnhlg.childControlHeight = false;

            m_Theme.CreateLabeledCircleButton("BtnLayouts", rNorm, "ic_layout", "Phương án", 44f, 52f, () =>
            {
                NotifyHudClick();
                m_ShowSettingsPopover = false;
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = !m_ShowLayoutSheet;
            }, out m_LayoutBtnBg, out m_LayoutBtnIcon, out _);

            m_Theme.CreateLabeledCircleButton("BtnUndo", rNorm, "ic_undo", "Hoàn tác", 44f, 50f, () =>
            {
                NotifyHudClick();
                placementController?.UndoLastPlaced();
            }, out Image undoBg, out _, out _);

            Image badge = m_Theme.CreateSimpleImage("CountBadge", undoBg.rectTransform, m_Theme.CircleSolidShadow, ARFurnitureUITheme.Emerald, true, false);
            badge.rectTransform.anchorMin = new Vector2(1f, 1f);
            badge.rectTransform.anchorMax = new Vector2(1f, 1f);
            badge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            badge.rectTransform.sizeDelta = new Vector2(19f, 19f);
            badge.rectTransform.anchoredPosition = new Vector2(-3f, -3f);
            m_PlacedCountBadgeTxt = m_Theme.CreateLabel("Num", badge.rectTransform, "0", 10, m_Theme.FontBold, Color.white, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(m_PlacedCountBadgeTxt.rectTransform);
            m_PlacedCountBadgeObj = badge.gameObject;
            m_PlacedCountBadgeObj.SetActive(false);

            // Right (Selected placed item state): Bo chon + Xoa (kem nhan tieng Viet ben duoi)
            RectTransform rSel = ARFurnitureUITheme.CreateRect("RightSelected", heroRow);
            rSel.anchorMin = new Vector2(1f, 0.5f);
            rSel.anchorMax = new Vector2(1f, 0.5f);
            rSel.pivot = new Vector2(1f, 0.5f);
            rSel.sizeDelta = new Vector2(114f, 62f);
            rSel.anchoredPosition = new Vector2(0f, 2f);
            m_RightSelectedGroup = rSel.gameObject;
            m_RightSelectedGroup.SetActive(false);

            HorizontalLayoutGroup rshlg = rSel.gameObject.AddComponent<HorizontalLayoutGroup>();
            rshlg.childAlignment = TextAnchor.UpperRight;
            rshlg.spacing = 6f;
            rshlg.childControlWidth = false;
            rshlg.childControlHeight = false;

            m_Theme.CreateLabeledCircleButton("BtnDeselect", rSel, "ic_close", "Bỏ chọn", 44f, 50f, () =>
            {
                NotifyHudClick();
                placementController?.DeselectPlacedItem();
            }, out _, out _, out _);

            m_Theme.CreateLabeledCircleButton("BtnDelete", rSel, "ic_trash", "Xóa", 44f, 50f, () =>
            {
                NotifyHudClick();
                placementController?.DeleteSelectedPlacedItem();
            }, out Image delBg, out _, out _, false);
            delBg.color = ARFurnitureUITheme.Coral;
        }

        // ---------------------------------------------------------------------
        // CHE DO XEM PHONG (VIEW MODE - ~96% MAN HINH THOANG DE NGAM TONG THE)
        // ---------------------------------------------------------------------
        private void BuildViewModeOverlay(Transform parent)
        {
            RectTransform bar = ARFurnitureUITheme.CreateRect("ViewModeBottomBar", parent);
            bar.anchorMin = new Vector2(0.5f, 0f);
            bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.sizeDelta = new Vector2(286f, 44f);
            bar.anchoredPosition = new Vector2(0f, 12f);
            m_ViewModeBarObj = bar.gameObject;
            m_ViewModeBarObj.SetActive(false);

            HorizontalLayoutGroup hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            m_Theme.CreatePillButton("BtnExitView", bar, "Đặt tiếp", "ic_plus", 12, ARFurnitureUITheme.Emerald, Color.white, () =>
            {
                NotifyHudClick();
                placementController?.SetViewRoomMode(false);
            }, out _, out _, out _, false, ARFurnitureUITheme.CapsulePpu(44f));

            m_Theme.CreatePillButton("BtnViewSummary", bar, "Danh sách (0)", "ic_layout", 12, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_LayoutSheetTab = 1;
                m_ShowLayoutSheet = true;
            }, out _, out m_ViewModeListTxt, out _, true, ARFurnitureUITheme.CapsulePpu(44f));
        }

        // ---------------------------------------------------------------------
        // LOP 1C: DANH MUC THU GON (PEEK 96px) NGAY TREN NUT DAT DO
        // ---------------------------------------------------------------------
        private void BuildCatalogPeekStrip(Transform dock)
        {
            Image peekCard = m_Theme.CreateSlicedImage("CatalogPeekStrip", dock, m_Theme.GlassCard, Color.white, 2.5f, true);
            peekCard.rectTransform.anchorMin = new Vector2(0f, 0f);
            peekCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            peekCard.rectTransform.pivot = new Vector2(0.5f, 0f);
            peekCard.rectTransform.sizeDelta = new Vector2(0f, 102f);
            peekCard.rectTransform.anchoredPosition = new Vector2(0f, 88f);
            m_CatalogPeekObj = peekCard.gameObject;
            m_CatalogPeekObj.SetActive(false);

            // Header bar (24pt): "Chọn nhanh 3D" | nut "Mở rộng" (len Expanded Sheet)
            Text hdr = m_Theme.CreateLabel("PeekHdr", peekCard.rectTransform, "Đổi nhanh nội thất (1 chạm)", 10, m_Theme.FontSemiBold, ARFurnitureUITheme.InkSecondary);
            hdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            hdr.rectTransform.anchorMax = new Vector2(0.65f, 1f);
            hdr.rectTransform.pivot = new Vector2(0f, 1f);
            hdr.rectTransform.offsetMin = new Vector2(14f, -24f);
            hdr.rectTransform.offsetMax = new Vector2(0f, -6f);

            Button expBtn = m_Theme.CreateSegmentButton("BtnExpandCatalog", peekCard.rectTransform, "Mở rộng ▴", 10, ARFurnitureUITheme.ChipElevated, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Expanded;
            }, out Image expBg, out _, ARFurnitureUITheme.CapsulePpu(22f));
            expBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            expBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            expBg.rectTransform.pivot = new Vector2(1f, 1f);
            expBg.rectTransform.sizeDelta = new Vector2(82f, 22f);
            expBg.rectTransform.anchoredPosition = new Vector2(-10f, -5f);

            // Horizontal ScrollRect cua 8 anh 3D studio
            RectTransform scrollRt = ARFurnitureUITheme.CreateRect("PeekScroll", peekCard.rectTransform);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(10f, 7f);
            scrollRt.offsetMax = new Vector2(-10f, -28f);

            Image maskImg = scrollRt.gameObject.AddComponent<Image>();
            maskImg.color = Color.white;
            Mask mask = scrollRt.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            ScrollRect sr = scrollRt.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = true;
            sr.vertical = false;
            sr.movementType = ScrollRect.MovementType.Elastic;

            m_PeekScrollContent = ARFurnitureUITheme.CreateRect("Content", scrollRt);
            m_PeekScrollContent.anchorMin = new Vector2(0f, 0f);
            m_PeekScrollContent.anchorMax = new Vector2(0f, 1f);
            m_PeekScrollContent.pivot = new Vector2(0f, 0.5f);
            m_PeekScrollContent.offsetMin = Vector2.zero;
            m_PeekScrollContent.offsetMax = Vector2.zero;

            HorizontalLayoutGroup phlg = m_PeekScrollContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            phlg.spacing = 7f;
            phlg.padding = new RectOffset(2, 6, 0, 0);
            phlg.childAlignment = TextAnchor.MiddleLeft;
            phlg.childControlWidth = false;
            phlg.childControlHeight = false;

            ContentSizeFitter pcsf = m_PeekScrollContent.gameObject.AddComponent<ContentSizeFitter>();
            pcsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            pcsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            sr.viewport = scrollRt;
            sr.content = m_PeekScrollContent;
        }

        private void EnsurePeekCardsBuilt()
        {
            if (placementController == null) return;
            int count = placementController.CatalogCount;
            if (count <= 0 || count == m_BuiltPeekCount) return;

            for (int i = m_PeekScrollContent.childCount - 1; i >= 0; i--)
            {
                GameObject ch = m_PeekScrollContent.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(ch);
                else DestroyImmediate(ch);
            }
            m_PeekCards.Clear();
            m_BuiltPeekCount = count;

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                string itemId = placementController.GetCatalogItemId(i);
                string itemName = placementController.GetCatalogItemDisplayName(i);

                Image cardBg = m_Theme.CreateSlicedImage($"Peek_{itemId}", m_PeekScrollContent, m_Theme.StudioCardBg, Color.white, 3.6f, true);
                cardBg.rectTransform.sizeDelta = new Vector2(68f, 66f);

                Button btn = cardBg.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                cardBg.gameObject.AddComponent<UIPressFeedback>();
                btn.onClick.AddListener(() =>
                {
                    NotifyHudClick();
                    placementController.SelectFurnitureByIndex(idx);
                    // Tu dong dong thanh Doi nhanh de mo rong man hinh camera & cho phep thanh Khop khe hien ngay neu va cham
                    m_CatalogState = CatalogSheetState.Closed;
                    HapticFeedbackHelper.TriggerRotateTick();
                });

                Image border = m_Theme.CreateSlicedImage("Border", cardBg.rectTransform, m_Theme.RectBorder, ARFurnitureUITheme.Emerald, 3.6f, false);
                ARFurnitureUITheme.StretchFill(border.rectTransform, 1f, 1f, 1f, 1f);
                border.gameObject.SetActive(false);

                Image thumb = m_Theme.CreateSimpleImage("Thumb", cardBg.rectTransform, m_Theme.GetFurnitureThumb(itemId), Color.white, true, false);
                thumb.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                thumb.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                thumb.rectTransform.pivot = new Vector2(0.5f, 1f);
                thumb.rectTransform.sizeDelta = new Vector2(44f, 44f);
                thumb.rectTransform.anchoredPosition = new Vector2(0f, -3f);

                Text nm = m_Theme.CreateLabel("Name", cardBg.rectTransform, itemName, 9, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
                nm.rectTransform.anchorMin = new Vector2(0f, 0f);
                nm.rectTransform.anchorMax = new Vector2(1f, 0f);
                nm.rectTransform.pivot = new Vector2(0.5f, 0f);
                nm.rectTransform.sizeDelta = new Vector2(-4f, 16f);
                nm.rectTransform.anchoredPosition = new Vector2(0f, 3f);

                m_PeekCards.Add(new PeekCardRefs
                {
                    CatalogIndex = idx,
                    BorderImg = border,
                    ThumbImg = thumb,
                    NameTxt = nm
                });
            }
        }

        // ---------------------------------------------------------------------
        // AR RULER BOTTOM DOCK + SMART FIT CARD
        // ---------------------------------------------------------------------
        private void BuildRulerBottomDock(Transform parent)
        {
            RectTransform root = ARFurnitureUITheme.CreateRect("RulerBottomDock", parent);
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.offsetMin = new Vector2(16f, 8f);
            root.offsetMax = new Vector2(-16f, 400f);
            m_RulerDockRoot = root.gameObject;
            m_RulerDockRoot.SetActive(false);

            VerticalLayoutGroup vlg = root.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.LowerCenter;
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Image fitCard = m_Theme.CreateSlicedImage("RulerFitCard", root, m_Theme.GlassCard, Color.white, 2.4f, true);
            ContentSizeFitter fcsf = fitCard.gameObject.AddComponent<ContentSizeFitter>();
            fcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            m_RulerFitCardObj = fitCard.gameObject;
            m_RulerFitCardObj.SetActive(false);

            VerticalLayoutGroup fvlg = fitCard.gameObject.AddComponent<VerticalLayoutGroup>();
            fvlg.padding = new RectOffset(16, 16, 14, 14);
            fvlg.spacing = 8f;
            fvlg.childControlWidth = true;
            fvlg.childControlHeight = true;
            fvlg.childForceExpandWidth = true;
            fvlg.childForceExpandHeight = false;

            RectTransform readRow = ARFurnitureUITheme.CreateRect("ReadRow", fitCard.rectTransform);
            LayoutElement readLe = readRow.gameObject.AddComponent<LayoutElement>();
            readLe.minHeight = 36f;
            readLe.preferredHeight = 36f;

            m_RulerHeroMeasureTxt = m_Theme.CreateLabel("HeroM", readRow, "1.84 m", 24, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleLeft);
            m_RulerHeroMeasureTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_RulerHeroMeasureTxt.rectTransform.anchorMax = new Vector2(0f, 1f);
            m_RulerHeroMeasureTxt.rectTransform.pivot = new Vector2(0f, 0.5f);
            m_RulerHeroMeasureTxt.rectTransform.sizeDelta = new Vector2(92f, 0f);
            m_RulerHeroMeasureTxt.rectTransform.anchoredPosition = Vector2.zero;

            m_RulerSubMeasureTxt = m_Theme.CreateLabel("SubCm", readRow, "184.0 cm", 11, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleLeft);
            m_RulerSubMeasureTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_RulerSubMeasureTxt.rectTransform.anchorMax = new Vector2(0f, 1f);
            m_RulerSubMeasureTxt.rectTransform.pivot = new Vector2(0f, 0.5f);
            m_RulerSubMeasureTxt.rectTransform.sizeDelta = new Vector2(96f, 0f);
            m_RulerSubMeasureTxt.rectTransform.anchoredPosition = new Vector2(92f, -2f);

            Image accBg = m_Theme.CreateSlicedImage("AccBadge", readRow, m_Theme.PillSolid, ARFurnitureUITheme.CyanSoft, ARFurnitureUITheme.CapsulePpu(24f), false);
            m_RulerAccBadgeRect = accBg.rectTransform;
            accBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            accBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            accBg.rectTransform.pivot = new Vector2(1f, 0.5f);
            accBg.rectTransform.sizeDelta = new Vector2(118f, 24f);
            accBg.rectTransform.anchoredPosition = Vector2.zero;
            m_RulerAccuracyBadgeTxt = m_Theme.CreateLabel("AccTxt", accBg.rectTransform, "Raycast", 10, m_Theme.FontSemiBold, new Color(0.76f, 0.94f, 1.00f, 1f), TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(m_RulerAccuracyBadgeTxt.rectTransform, 6f, 0f, 6f, 0f);

            RectTransform verdRow = ARFurnitureUITheme.CreateRect("VerdRow", fitCard.rectTransform);
            LayoutElement verdLe = verdRow.gameObject.AddComponent<LayoutElement>();
            verdLe.minHeight = 32f;
            verdLe.preferredHeight = 32f;
            m_RulerFitDot = m_Theme.CreateSimpleImage("Dot", verdRow, m_Theme.StatusDot, ARFurnitureUITheme.Emerald, true, false);
            m_RulerFitDot.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            m_RulerFitDot.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            m_RulerFitDot.rectTransform.sizeDelta = new Vector2(11f, 11f);
            m_RulerFitDot.rectTransform.anchoredPosition = new Vector2(5f, 0f);
            m_RulerFitSummaryTxt = m_Theme.CreateLabel("Summary", verdRow, "", 11, m_Theme.FontMedium, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleLeft, true);
            m_RulerFitSummaryTxt.rectTransform.anchorMin = Vector2.zero;
            m_RulerFitSummaryTxt.rectTransform.anchorMax = Vector2.one;
            m_RulerFitSummaryTxt.rectTransform.offsetMin = new Vector2(18f, 0f);
            m_RulerFitSummaryTxt.rectTransform.offsetMax = Vector2.zero;

            Button applyBtn = m_Theme.CreatePillButton("ApplyFitBtn", fitCard.rectTransform, "Áp dụng kích thước vừa khe", "ic_fit", 12, ARFurnitureUITheme.AppleBlue, Color.white, () =>
            {
                NotifyHudClick();
                if (m_CachedRulerApplyIdx >= 0)
                    placementController?.ApplyMeasuredSpanToItem(m_CachedRulerApplyIdx, m_CachedRulerApplyScale, m_CachedRulerApplyYaw, m_CachedRulerApplySpan);
            }, out m_RulerApplyBtnBg, out m_RulerApplyBtnTxt, out _, false, ARFurnitureUITheme.CapsulePpu(40f));
            LayoutElement ale = applyBtn.gameObject.AddComponent<LayoutElement>();
            ale.minHeight = 40f;
            ale.preferredHeight = 40f;
            m_RulerApplyBtnObj = applyBtn.gameObject;

            RectTransform sugBlock = ARFurnitureUITheme.CreateRect("SuggestBlock", fitCard.rectTransform);
            LayoutElement sugLe = sugBlock.gameObject.AddComponent<LayoutElement>();
            sugLe.minHeight = 98f;
            sugLe.preferredHeight = 98f;
            VerticalLayoutGroup svlg = sugBlock.gameObject.AddComponent<VerticalLayoutGroup>();
            svlg.spacing = 6f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandWidth = true;
            svlg.childForceExpandHeight = false;
            m_RulerSuggestBlockObj = sugBlock.gameObject;

            m_RulerSuggestHeaderTxt = m_Theme.CreateLabel("SugHead", sugBlock, "Mẫu vừa nguyên bản 1:1 (chạm đặt ngay):", 10, m_Theme.FontSemiBold, ARFurnitureUITheme.InkSecondary);
            LayoutElement shLe = m_RulerSuggestHeaderTxt.gameObject.AddComponent<LayoutElement>();
            shLe.minHeight = 16f;
            shLe.preferredHeight = 16f;

            RectTransform chipRow = ARFurnitureUITheme.CreateRect("ChipRow", sugBlock);
            LayoutElement crLe = chipRow.gameObject.AddComponent<LayoutElement>();
            crLe.minHeight = 76f;
            crLe.preferredHeight = 76f;
            HorizontalLayoutGroup chlg = chipRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            chlg.spacing = 6f;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            chlg.childForceExpandWidth = true;
            chlg.childForceExpandHeight = true;

            for (int k = 0; k < 4; k++)
            {
                int slotIdx = k;
                Image chipBg = m_Theme.CreateSlicedImage($"SugChip_{k}", chipRow, m_Theme.StudioCardBg, Color.white, 3.8f, true);
                Button cBtn = chipBg.gameObject.AddComponent<Button>();
                cBtn.transition = Selectable.Transition.None;
                chipBg.gameObject.AddComponent<UIPressFeedback>();
                cBtn.onClick.AddListener(() =>
                {
                    NotifyHudClick();
                    int catIdx = m_CachedSuggestCatIdx[slotIdx];
                    if (catIdx >= 0)
                        placementController?.ApplyMeasuredSpanToItem(catIdx, FurniturePlacementController.MaxScale, m_CachedRulerApplyYaw, m_CachedRulerApplySpan);
                });

                Image th = m_Theme.CreateSimpleImage("Thumb", chipBg.rectTransform, null, Color.white, true, false);
                th.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                th.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                th.rectTransform.pivot = new Vector2(0.5f, 1f);
                th.rectTransform.sizeDelta = new Vector2(36f, 36f);
                th.rectTransform.anchoredPosition = new Vector2(0f, -5f);

                Text nm = m_Theme.CreateLabel("Name", chipBg.rectTransform, "", 10, m_Theme.FontSemiBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
                nm.rectTransform.anchorMin = new Vector2(0f, 0.22f);
                nm.rectTransform.anchorMax = new Vector2(1f, 0.44f);
                nm.rectTransform.offsetMin = Vector2.zero;
                nm.rectTransform.offsetMax = Vector2.zero;

                Text wd = m_Theme.CreateLabel("Width", chipBg.rectTransform, "", 9, m_Theme.FontMedium, ARFurnitureUITheme.Emerald, TextAnchor.MiddleCenter);
                wd.rectTransform.anchorMin = new Vector2(0f, 0.04f);
                wd.rectTransform.anchorMax = new Vector2(1f, 0.24f);
                wd.rectTransform.offsetMin = Vector2.zero;
                wd.rectTransform.offsetMax = Vector2.zero;

                chipBg.gameObject.SetActive(false);
                m_RulerSuggestChips.Add(new RulerSuggestChip { Root = chipBg.gameObject, ThumbImg = th, NameTxt = nm, WidthTxt = wd });
            }

            // Thanh ngam tam Apple Measure khi dang cham Diem A hoac Diem B (nut + tron o giua de khong bi ngon tay che)
            RectTransform aimBar = ARFurnitureUITheme.CreateRect("RulerAimBar", root);
            LayoutElement aimLe = aimBar.gameObject.AddComponent<LayoutElement>();
            aimLe.minHeight = 84f;
            aimLe.preferredHeight = 84f;
            aimLe.flexibleHeight = 0f;
            m_RulerAimBarObj = aimBar.gameObject;

            // Trai: nut Huy diem A (chi hien sau khi da cham A)
            Button cancelABtn = m_Theme.CreatePillButton("BtnCancelA", aimBar, "Hủy A", "ic_close", 11, Color.white, ARFurnitureUITheme.CoralBright, () =>
            {
                NotifyHudClick();
                arRuler?.ClearMeasurement();
            }, out Image caBg, out _, out Image caIc, true, ARFurnitureUITheme.CapsulePpu(40f));
            caBg.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            caBg.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            caBg.rectTransform.pivot = new Vector2(0f, 0.5f);
            caBg.rectTransform.sizeDelta = new Vector2(96f, 40f);
            caBg.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            if (caIc != null)
            {
                caIc.rectTransform.sizeDelta = new Vector2(13f, 13f);
                LayoutElement cale = caIc.GetComponent<LayoutElement>();
                if (cale != null) { cale.minWidth = 13f; cale.preferredWidth = 13f; cale.preferredHeight = 13f; }
            }
            m_RulerCancelABtnObj = cancelABtn.gameObject;

            // Giua: Nut tron + cham diem theo tam ngam ( • )
            RectTransform dropWrap = ARFurnitureUITheme.CreateRect("RulerDropWrap", aimBar);
            dropWrap.anchorMin = new Vector2(0.5f, 0.5f);
            dropWrap.anchorMax = new Vector2(0.5f, 0.5f);
            dropWrap.sizeDelta = new Vector2(100f, 82f);
            dropWrap.anchoredPosition = Vector2.zero;

            RectTransform dropBtnRt = ARFurnitureUITheme.CreateRect("RulerDropButton", dropWrap);
            dropBtnRt.anchorMin = new Vector2(0.5f, 1f);
            dropBtnRt.anchorMax = new Vector2(0.5f, 1f);
            dropBtnRt.pivot = new Vector2(0.5f, 1f);
            dropBtnRt.sizeDelta = new Vector2(64f, 64f);
            dropBtnRt.anchoredPosition = Vector2.zero;

            Image dropRing = dropBtnRt.gameObject.AddComponent<Image>();
            dropRing.sprite = m_Theme.CircleRing;
            dropRing.color = ARFurnitureUITheme.Cyan;
            dropRing.raycastTarget = true;

            Button dropBtn = dropBtnRt.gameObject.AddComponent<Button>();
            dropBtn.transition = Selectable.Transition.None;
            dropBtnRt.gameObject.AddComponent<UIPressFeedback>();
            dropBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                placementController?.DropRulerPointAtScreenCenter();
            });

            Image dropInner = m_Theme.CreateSimpleImage("Inner", dropBtnRt, m_Theme.CircleSolidShadow, Color.white, true, false);
            dropInner.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            dropInner.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dropInner.rectTransform.sizeDelta = new Vector2(53f, 53f);

            Image dropIc = m_Theme.CreateSimpleImage("Icon", dropInner.rectTransform, m_Theme.GetIcon("ic_plus"), ARFurnitureUITheme.InkDark, true, false);
            dropIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            dropIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dropIc.rectTransform.sizeDelta = new Vector2(22f, 22f);

            m_RulerDropCaptionTxt = m_Theme.CreateLabel("DropCap", dropWrap, "Chấm điểm A", 10, m_Theme.FontBold, Color.white, TextAnchor.UpperCenter, false);
            m_RulerDropCaptionTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            m_RulerDropCaptionTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            m_RulerDropCaptionTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            m_RulerDropCaptionTxt.rectTransform.sizeDelta = new Vector2(10f, 15f);
            m_RulerDropCaptionTxt.rectTransform.anchoredPosition = Vector2.zero;
            Outline dOl = m_RulerDropCaptionTxt.gameObject.AddComponent<Outline>();
            dOl.effectColor = new Color(0.03f, 0.06f, 0.12f, 0.85f);
            dOl.effectDistance = new Vector2(0.85f, -0.85f);

            // Phai: Quay lai dat do
            Button aimBackBtn = m_Theme.CreatePillButton("BtnAimBack", aimBar, "Đặt đồ", "ic_back", 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }, out Image abBg, out _, out Image abIc, true, ARFurnitureUITheme.CapsulePpu(40f));
            abBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            abBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            abBg.rectTransform.pivot = new Vector2(1f, 0.5f);
            abBg.rectTransform.sizeDelta = new Vector2(96f, 40f);
            abBg.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            if (abIc != null)
            {
                abIc.rectTransform.sizeDelta = new Vector2(13f, 13f);
                LayoutElement able = abIc.GetComponent<LayoutElement>();
                if (able != null) { able.minWidth = 13f; able.preferredWidth = 13f; able.preferredHeight = 13f; }
            }

            RectTransform actRow = ARFurnitureUITheme.CreateRect("RulerActionRow", root);
            m_RulerActionRowObj = actRow.gameObject;
            LayoutElement actLe = actRow.gameObject.AddComponent<LayoutElement>();
            actLe.minHeight = 48f;
            actLe.preferredHeight = 48f;
            actLe.flexibleHeight = 0f;
            HorizontalLayoutGroup ahlg = actRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 10f;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true;
            ahlg.childForceExpandHeight = true;

            m_Theme.CreatePillButton("BtnClearRuler", actRow, "Đo đoạn mới", "ic_trash", 13, Color.white, ARFurnitureUITheme.CoralBright, () =>
            {
                NotifyHudClick();
                arRuler?.ClearMeasurement();
            }, out _, out _, out _, true, ARFurnitureUITheme.CapsulePpu(48f));

            m_Theme.CreatePillButton("BtnBackPlace", actRow, "Quay lại đặt đồ", "ic_check", 13, ARFurnitureUITheme.Emerald, Color.white, () =>
            {
                NotifyHudClick();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }, out _, out _, out _, false, ARFurnitureUITheme.CapsulePpu(48f));
        }

        // ---------------------------------------------------------------------
        // ROOM SETUP (PHONG S) BOTTOM DOCK (CHAM TAM CHINH XAC + HOAN TAC)
        // ---------------------------------------------------------------------
        private void BuildRoomSetupBottomDock(Transform parent)
        {
            RectTransform root = ARFurnitureUITheme.CreateRect("RoomSetupBottomDock", parent);
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.offsetMin = new Vector2(16f, 8f);
            root.offsetMax = new Vector2(-16f, 168f);
            m_RoomDockRoot = root.gameObject;
            m_RoomDockRoot.SetActive(false);

            VerticalLayoutGroup vlg = root.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.LowerCenter;
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            // Nut cham goc / diem ngay tai tam ngam ( • )
            RectTransform dropWrap = ARFurnitureUITheme.CreateRect("RoomDropWrap", root);
            dropWrap.sizeDelta = new Vector2(0f, 38f);
            Button dropRoomBtn = m_Theme.CreatePillButton("BtnDropRoomPoint", dropWrap, "Chấm góc sàn tại tâm", "ic_plus", 12, ARFurnitureUITheme.AppleBlue, Color.white, () =>
            {
                NotifyHudClick();
                placementController?.DropRoomSetupPointAtScreenCenter();
            }, out Image drBg, out m_RoomDropBtnTxt, out Image drIc, false, ARFurnitureUITheme.CapsulePpu(38f));
            drBg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            drBg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            drBg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            drBg.rectTransform.sizeDelta = new Vector2(214f, 38f);
            if (drIc != null)
            {
                drIc.rectTransform.sizeDelta = new Vector2(14f, 14f);
                LayoutElement drle = drIc.GetComponent<LayoutElement>();
                if (drle != null) { drle.minWidth = 14f; drle.preferredWidth = 14f; drle.preferredHeight = 14f; }
            }

            Image stepper = m_Theme.CreateSlicedImage("RoomStepper", root, m_Theme.GlassPill, Color.white, ARFurnitureUITheme.CapsulePpu(40f), true);
            stepper.rectTransform.sizeDelta = new Vector2(0f, 40f);
            HorizontalLayoutGroup shlg = stepper.gameObject.AddComponent<HorizontalLayoutGroup>();
            shlg.padding = new RectOffset(4, 4, 4, 4);
            shlg.spacing = 4f;
            shlg.childControlWidth = true;
            shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true;
            shlg.childForceExpandHeight = true;

            string[] labels = { "1. Góc sàn", "2. Vùng cấm", "3. Làn đi 0.9m" };
            RoomSetupStep[] steps = { RoomSetupStep.RoomCorners, RoomSetupStep.ForbiddenZone, RoomSetupStep.WalkwayLane };
            for (int i = 0; i < 3; i++)
            {
                RoomSetupStep capStep = steps[i];
                m_Theme.CreateSegmentButton($"Step_{i}", stepper.rectTransform, labels[i], 11, Color.clear, ARFurnitureUITheme.InkSecondary, () =>
                {
                    NotifyHudClick();
                    roomModel?.CancelPendingTap();
                    modeSwitcher?.SetRoomStep(capStep);
                }, out m_RoomStepBgs[i], out m_RoomStepLabels[i], ARFurnitureUITheme.CapsulePpu(32f));
            }

            RectTransform actRow = ARFurnitureUITheme.CreateRect("RoomActions", root);
            actRow.sizeDelta = new Vector2(0f, 46f);
            HorizontalLayoutGroup ahlg = actRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 6f;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true;
            ahlg.childForceExpandHeight = true;

            Button btnCloseRoom = m_Theme.CreatePillButton("BtnCloseRoom", actRow, "Đóng", "ic_check", 11, ARFurnitureUITheme.Emerald, Color.white, () =>
            {
                NotifyHudClick();
                if (roomModel != null && roomModel.CloseRoomPolygon())
                {
                    HapticFeedbackHelper.TriggerPlaceImpact();
                    placementController?.ShowStatusNotice("Đã đóng đa giác phòng S", 2.5f);
                }
                else
                {
                    placementController?.ShowStatusNotice("Cần chấm tối thiểu 3 góc sàn trước khi đóng phòng", 2.5f);
                }
            }, out _, out _, out Image icCloseR, false, ARFurnitureUITheme.CapsulePpu(44f));
            ConfigureCompactRoomActionButton(btnCloseRoom, icCloseR, 1.0f);

            Button btnUndoRoom = m_Theme.CreatePillButton("BtnUndoRoom", actRow, "Hoàn tác", "ic_undo", 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                if (roomModel != null && roomModel.UndoLastAction(out string msg))
                {
                    HapticFeedbackHelper.TriggerRotateTick();
                    placementController?.ShowStatusNotice(msg, 2.5f);
                }
            }, out m_RoomUndoBg, out m_RoomUndoTxt, out Image icUndoR, true, ARFurnitureUITheme.CapsulePpu(44f));
            ConfigureCompactRoomActionButton(btnUndoRoom, icUndoR, 1.15f);

            Button btnClearRoom = m_Theme.CreatePillButton("BtnClearRoom", actRow, "Xóa hết", "ic_trash", 11, Color.white, ARFurnitureUITheme.CoralBright, () =>
            {
                NotifyHudClick();
                roomModel?.ClearAllRoomData();
                placementController?.ShowStatusNotice("Đã xóa dữ liệu phòng S", 2.5f);
            }, out _, out _, out Image icClearR, true, ARFurnitureUITheme.CapsulePpu(44f));
            ConfigureCompactRoomActionButton(btnClearRoom, icClearR, 1.05f);

            Button btnDoneRoom = m_Theme.CreatePillButton("BtnDoneRoom", actRow, "Đặt đồ", null, 11, Color.white, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                roomModel?.CancelPendingTap();
                modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);
            }, out _, out _, out Image icDoneR, true, ARFurnitureUITheme.CapsulePpu(44f));
            ConfigureCompactRoomActionButton(btnDoneRoom, icDoneR, 0.85f);
        }

        private static void ConfigureCompactRoomActionButton(Button btn, Image icon, float flexWeight)
        {
            HorizontalLayoutGroup hlg = btn.GetComponent<HorizontalLayoutGroup>();
            if (hlg != null) { hlg.padding = new RectOffset(6, 6, 0, 0); hlg.spacing = 4f; }
            if (icon != null)
            {
                icon.rectTransform.sizeDelta = new Vector2(12f, 12f);
                LayoutElement ile = icon.GetComponent<LayoutElement>();
                if (ile != null) { ile.minWidth = 12f; ile.preferredWidth = 12f; ile.preferredHeight = 12f; }
            }
            LayoutElement le = btn.gameObject.AddComponent<LayoutElement>();
            le.minWidth = 0f;
            le.preferredWidth = 0f;
            le.flexibleWidth = flexWeight;
            le.minHeight = 44f;
            le.preferredHeight = 44f;
        }

        // ---------------------------------------------------------------------
        // EXPANDED CATALOG BOTTOM SHEET (8 Studio 3D Thumbnails + Room Filter)
        // ---------------------------------------------------------------------
        private void BuildCatalogSheet(Transform canvasRoot)
        {
            RectTransform overlay = ARFurnitureUITheme.CreateRect("CatalogSheetOverlay", canvasRoot);
            ARFurnitureUITheme.StretchFill(overlay);
            m_CatalogSheetRoot = overlay.gameObject;
            m_CatalogSheetRoot.SetActive(false);

            Image dim = overlay.gameObject.AddComponent<Image>();
            dim.color = ARFurnitureUITheme.BackdropDim;
            Button dimBtn = overlay.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
            });

            Image sheet = m_Theme.CreateSlicedImage("Sheet", overlay, m_Theme.GlassSheet, Color.white, 2.2f, true);
            sheet.rectTransform.anchorMin = new Vector2(0f, 0f);
            sheet.rectTransform.anchorMax = new Vector2(1f, 0.72f);
            sheet.rectTransform.offsetMin = Vector2.zero;
            sheet.rectTransform.offsetMax = Vector2.zero;

            Image grabber = m_Theme.CreateSlicedImage("Grabber", sheet.rectTransform, m_Theme.PillSolid, new Color(1f, 1f, 1f, 0.28f), ARFurnitureUITheme.CapsulePpu(4f), false);
            grabber.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            grabber.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            grabber.rectTransform.pivot = new Vector2(0.5f, 1f);
            grabber.rectTransform.sizeDelta = new Vector2(40f, 4f);
            grabber.rectTransform.anchoredPosition = new Vector2(0f, -12f);

            Text title = m_Theme.CreateLabel("Title", sheet.rectTransform, "Danh mục nội thất", 18, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.offsetMin = new Vector2(20f, -50f);
            title.rectTransform.offsetMax = new Vector2(-132f, -24f);

            m_CatalogSubtitleTxt = m_Theme.CreateLabel("Sub", sheet.rectTransform, "8 mẫu 3D thực tế · Tỷ lệ chuẩn 1:1", 11, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary);
            m_CatalogSubtitleTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            m_CatalogSubtitleTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_CatalogSubtitleTxt.rectTransform.pivot = new Vector2(0f, 1f);
            m_CatalogSubtitleTxt.rectTransform.offsetMin = new Vector2(20f, -68f);
            m_CatalogSubtitleTxt.rectTransform.offsetMax = new Vector2(-132f, -50f);

            // Nut thu gon ve Peek 96px
            Button peekBtn = m_Theme.CreateSegmentButton("BtnToPeek", sheet.rectTransform, "Thu gọn", 11, ARFurnitureUITheme.ChipElevated, ARFurnitureUITheme.InkPrimary, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Peek;
            }, out Image pkBg, out _, ARFurnitureUITheme.CapsulePpu(32f));
            pkBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            pkBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            pkBg.rectTransform.pivot = new Vector2(1f, 1f);
            pkBg.rectTransform.sizeDelta = new Vector2(68f, 32f);
            pkBg.rectTransform.anchoredPosition = new Vector2(-60f, -27f);

            m_Theme.CreateCircleIconButton("CloseSheet", sheet.rectTransform, "ic_close", 34f, () =>
            {
                NotifyHudClick();
                m_CatalogState = CatalogSheetState.Closed;
            }, out Image clBg, out _, false);
            clBg.color = ARFurnitureUITheme.ChipElevated;
            clBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            clBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            clBg.rectTransform.pivot = new Vector2(1f, 1f);
            clBg.rectTransform.anchoredPosition = new Vector2(-18f, -26f);

            RectTransform tabsRow = ARFurnitureUITheme.CreateRect("FilterTabs", sheet.rectTransform);
            tabsRow.anchorMin = new Vector2(0f, 1f);
            tabsRow.anchorMax = new Vector2(1f, 1f);
            tabsRow.pivot = new Vector2(0.5f, 1f);
            tabsRow.offsetMin = new Vector2(20f, -110f);
            tabsRow.offsetMax = new Vector2(-20f, -78f);

            HorizontalLayoutGroup thlg = tabsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 7f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = true;
            thlg.childForceExpandHeight = true;

            string[] tabTitles = { "Tất cả", "Phòng khách", "Phòng ăn", "Phòng ngủ" };
            for (int i = 0; i < 4; i++)
            {
                CatalogFilterTab tab = (CatalogFilterTab)i;
                m_Theme.CreateSegmentButton($"Tab_{i}", tabsRow, tabTitles[i], 11, ARFurnitureUITheme.ChipIdle, ARFurnitureUITheme.InkSecondary, () =>
                {
                    NotifyHudClick();
                    m_ActiveFilter = tab;
                    ApplyCatalogFilter();
                }, out m_FilterTabBgs[i], out m_FilterTabLabels[i], ARFurnitureUITheme.CapsulePpu(32f));
            }

            RectTransform scrollRt = ARFurnitureUITheme.CreateRect("ScrollView", sheet.rectTransform);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(16f, 24f);
            scrollRt.offsetMax = new Vector2(-16f, -120f);

            Image maskImg = scrollRt.gameObject.AddComponent<Image>();
            maskImg.color = Color.white;
            Mask mask = scrollRt.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            ScrollRect sr = scrollRt.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 25f;

            m_CatalogGridContent = ARFurnitureUITheme.CreateRect("Content", scrollRt);
            m_CatalogGridContent.anchorMin = new Vector2(0f, 1f);
            m_CatalogGridContent.anchorMax = new Vector2(1f, 1f);
            m_CatalogGridContent.pivot = new Vector2(0.5f, 1f);
            m_CatalogGridContent.offsetMin = Vector2.zero;
            m_CatalogGridContent.offsetMax = Vector2.zero;

            GridLayoutGroup glg = m_CatalogGridContent.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(170f, 140f);
            glg.spacing = new Vector2(12f, 12f);
            glg.padding = new RectOffset(1, 1, 6, 40);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.childAlignment = TextAnchor.UpperCenter;

            ContentSizeFitter gcsf = m_CatalogGridContent.gameObject.AddComponent<ContentSizeFitter>();
            gcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.viewport = scrollRt;
            sr.content = m_CatalogGridContent;
        }

        private void EnsureCatalogCardsBuilt()
        {
            if (placementController == null) return;
            int count = placementController.CatalogCount;
            if (count <= 0 || count == m_BuiltCatalogCount) return;

            for (int i = m_CatalogGridContent.childCount - 1; i >= 0; i--)
                Destroy(m_CatalogGridContent.GetChild(i).gameObject);
            m_CatalogCards.Clear();
            m_BuiltCatalogCount = count;

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                string itemId = placementController.GetCatalogItemId(i);
                string itemName = placementController.GetCatalogItemDisplayName(i);
                string footprint = placementController.GetCatalogItemFootprintText(i);

                Image cardBg = m_Theme.CreateSlicedImage($"Card_{itemId}", m_CatalogGridContent, m_Theme.StudioCardBg, Color.white, 2.8f, true);
                Button btn = cardBg.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                cardBg.gameObject.AddComponent<UIPressFeedback>();
                btn.onClick.AddListener(() =>
                {
                    NotifyHudClick();
                    placementController.SelectFurnitureByIndex(idx);
                    m_CatalogState = CatalogSheetState.Closed;
                });

                Image border = m_Theme.CreateSlicedImage("SelBorder", cardBg.rectTransform, m_Theme.RectBorder, ARFurnitureUITheme.Emerald, 2.8f, false);
                ARFurnitureUITheme.StretchFill(border.rectTransform, 1f, 1f, 1f, 1f);
                border.gameObject.SetActive(false);

                Image chkBg = m_Theme.CreateSimpleImage("CheckBadge", cardBg.rectTransform, m_Theme.CircleSolidShadow, ARFurnitureUITheme.Emerald, true, false);
                chkBg.rectTransform.anchorMin = new Vector2(1f, 1f);
                chkBg.rectTransform.anchorMax = new Vector2(1f, 1f);
                chkBg.rectTransform.pivot = new Vector2(1f, 1f);
                chkBg.rectTransform.sizeDelta = new Vector2(22f, 22f);
                chkBg.rectTransform.anchoredPosition = new Vector2(-8f, -8f);
                Image chkIc = m_Theme.CreateSimpleImage("Ic", chkBg.rectTransform, m_Theme.GetIcon("ic_check"), Color.white, true, false);
                ARFurnitureUITheme.StretchFill(chkIc.rectTransform, 5f, 5f, 5f, 5f);
                chkBg.gameObject.SetActive(false);

                Image thumb = m_Theme.CreateSimpleImage("Thumb", cardBg.rectTransform, m_Theme.GetFurnitureThumb(itemId), Color.white, true, false);
                thumb.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                thumb.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                thumb.rectTransform.pivot = new Vector2(0.5f, 1f);
                thumb.rectTransform.sizeDelta = new Vector2(92f, 92f);
                thumb.rectTransform.anchoredPosition = new Vector2(0f, -8f);

                Text nm = m_Theme.CreateLabel("Name", cardBg.rectTransform, itemName, 13, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary, TextAnchor.MiddleCenter);
                nm.rectTransform.anchorMin = new Vector2(0f, 0f);
                nm.rectTransform.anchorMax = new Vector2(1f, 0f);
                nm.rectTransform.pivot = new Vector2(0.5f, 0f);
                nm.rectTransform.sizeDelta = new Vector2(-12f, 20f);
                nm.rectTransform.anchoredPosition = new Vector2(0f, 26f);

                Text dm = m_Theme.CreateLabel("Dims", cardBg.rectTransform, footprint, 10, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter);
                dm.rectTransform.anchorMin = new Vector2(0f, 0f);
                dm.rectTransform.anchorMax = new Vector2(1f, 0f);
                dm.rectTransform.pivot = new Vector2(0.5f, 0f);
                dm.rectTransform.sizeDelta = new Vector2(-12f, 16f);
                dm.rectTransform.anchoredPosition = new Vector2(0f, 9f);

                m_CatalogCards.Add(new CatalogCardRefs
                {
                    CatalogIndex = idx,
                    ItemId = itemId,
                    Root = cardBg.gameObject,
                    BorderImg = border,
                    CheckBadge = chkBg.gameObject,
                    ThumbImg = thumb,
                    NameTxt = nm,
                    DimsTxt = dm
                });
            }

            ApplyCatalogFilter();
        }

        private void ApplyCatalogFilter()
        {
            for (int i = 0; i < m_CatalogCards.Count; i++)
                m_CatalogCards[i].Root.SetActive(MatchesRoomFilter(m_CatalogCards[i].ItemId, m_ActiveFilter));
            for (int i = 0; i < 4; i++)
            {
                bool active = (CatalogFilterTab)i == m_ActiveFilter;
                m_FilterTabBgs[i].color = active ? Color.white : ARFurnitureUITheme.ChipIdle;
                m_FilterTabLabels[i].color = active ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
            }
        }

        private static bool MatchesRoomFilter(string itemId, CatalogFilterTab tab)
        {
            if (tab == CatalogFilterTab.All) return true;
            switch (itemId)
            {
                case "dining_table":
                    return tab == CatalogFilterTab.Dining;
                case "bed_double":
                case "nightstand":
                    return tab == CatalogFilterTab.Bedroom;
                default:
                    return tab == CatalogFilterTab.LivingRoom;
            }
        }

        // ---------------------------------------------------------------------
        // LOP 3B: BANG PHUONG AN BO TRI KEM ANH CHUP CAMERA + NGAY GIO + SO MON
        // ---------------------------------------------------------------------
        private void BuildLayoutSheet(Transform canvasRoot)
        {
            RectTransform overlay = ARFurnitureUITheme.CreateRect("LayoutSheetOverlay", canvasRoot);
            ARFurnitureUITheme.StretchFill(overlay);
            m_LayoutSheetRoot = overlay.gameObject;
            m_LayoutSheetRoot.SetActive(false);

            Image dim = overlay.gameObject.AddComponent<Image>();
            dim.color = ARFurnitureUITheme.BackdropDim;
            Button dimBtn = overlay.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                m_ShowLayoutSheet = false;
            });

            Image sheet = m_Theme.CreateSlicedImage("LayoutSheet", overlay, m_Theme.GlassSheet, Color.white, 2.2f, true);
            sheet.rectTransform.anchorMin = new Vector2(0f, 0f);
            sheet.rectTransform.anchorMax = new Vector2(1f, 0f);
            sheet.rectTransform.pivot = new Vector2(0.5f, 0f);
            sheet.rectTransform.sizeDelta = new Vector2(0f, 416f);

            Image grabber = m_Theme.CreateSlicedImage("Grabber", sheet.rectTransform, m_Theme.PillSolid, new Color(1f, 1f, 1f, 0.28f), ARFurnitureUITheme.CapsulePpu(4f), false);
            grabber.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            grabber.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            grabber.rectTransform.pivot = new Vector2(0.5f, 1f);
            grabber.rectTransform.sizeDelta = new Vector2(40f, 4f);
            grabber.rectTransform.anchoredPosition = new Vector2(0f, -12f);

            m_LayoutSheetTitleTxt = m_Theme.CreateLabel("Title", sheet.rectTransform, "Phương án & Danh sách đồ", 17, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
            m_LayoutSheetTitleTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            m_LayoutSheetTitleTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_LayoutSheetTitleTxt.rectTransform.pivot = new Vector2(0f, 1f);
            m_LayoutSheetTitleTxt.rectTransform.offsetMin = new Vector2(20f, -48f);
            m_LayoutSheetTitleTxt.rectTransform.offsetMax = new Vector2(-64f, -24f);

            m_LayoutSheetSubTxt = m_Theme.CreateLabel("Sub", sheet.rectTransform, "Lưu phương án bố trí hoặc xem kích thước chốt mua đồ", 11, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary);
            m_LayoutSheetSubTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            m_LayoutSheetSubTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            m_LayoutSheetSubTxt.rectTransform.pivot = new Vector2(0f, 1f);
            m_LayoutSheetSubTxt.rectTransform.offsetMin = new Vector2(20f, -66f);
            m_LayoutSheetSubTxt.rectTransform.offsetMax = new Vector2(-64f, -48f);

            m_Theme.CreateCircleIconButton("CloseLayout", sheet.rectTransform, "ic_close", 34f, () =>
            {
                NotifyHudClick();
                m_ShowLayoutSheet = false;
            }, out Image clBg, out _, false);
            clBg.color = ARFurnitureUITheme.ChipElevated;
            clBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            clBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            clBg.rectTransform.pivot = new Vector2(1f, 1f);
            clBg.rectTransform.anchoredPosition = new Vector2(-18f, -26f);

            // 2-Tab Bar: [ Phuong an luu | Danh sach do (N) ]
            Image tabBarBg = m_Theme.CreateSlicedImage("LayoutTabs", sheet.rectTransform, m_Theme.PillSolid, ARFurnitureUITheme.ChipIdle, ARFurnitureUITheme.CapsulePpu(36f), false);
            tabBarBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            tabBarBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            tabBarBg.rectTransform.pivot = new Vector2(0.5f, 1f);
            tabBarBg.rectTransform.offsetMin = new Vector2(20f, -108f);
            tabBarBg.rectTransform.offsetMax = new Vector2(-20f, -72f);

            HorizontalLayoutGroup tabHlg = tabBarBg.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabHlg.padding = new RectOffset(3, 3, 3, 3);
            tabHlg.spacing = 4f;
            tabHlg.childControlWidth = true;
            tabHlg.childControlHeight = true;
            tabHlg.childForceExpandWidth = true;
            tabHlg.childForceExpandHeight = true;

            m_Theme.CreateSegmentButton("TabSlots", tabBarBg.rectTransform, "Phương án lưu", 11, Color.white, ARFurnitureUITheme.InkDark, () =>
            {
                NotifyHudClick();
                m_LayoutSheetTab = 0;
            }, out m_LayoutTab0Bg, out m_LayoutTab0Txt, ARFurnitureUITheme.CapsulePpu(30f));

            m_Theme.CreateSegmentButton("TabPlaced", tabBarBg.rectTransform, "Danh sách đồ (0)", 11, Color.clear, ARFurnitureUITheme.InkSecondary, () =>
            {
                NotifyHudClick();
                m_LayoutSheetTab = 1;
            }, out m_LayoutTab1Bg, out m_LayoutTab1Txt, ARFurnitureUITheme.CapsulePpu(30f));

            // Pane 0: Phuong an 1 & 2
            RectTransform slotsPane = ARFurnitureUITheme.CreateRect("SlotsPane", sheet.rectTransform);
            slotsPane.anchorMin = Vector2.zero;
            slotsPane.anchorMax = Vector2.one;
            slotsPane.offsetMin = new Vector2(0f, 0f);
            slotsPane.offsetMax = new Vector2(0f, -118f);
            m_LayoutSlotsPaneObj = slotsPane.gameObject;

            m_Slot1Refs = BuildLayoutSlotCard(slotsPane, 1, -4f);
            m_Slot2Refs = BuildLayoutSlotCard(slotsPane, 2, -126f);

            // Pane 1: Danh sach do da dat & kich thuoc chot mua do
            RectTransform sumPane = ARFurnitureUITheme.CreateRect("PlacedSummaryPane", sheet.rectTransform);
            sumPane.anchorMin = Vector2.zero;
            sumPane.anchorMax = Vector2.one;
            sumPane.offsetMin = new Vector2(20f, 18f);
            sumPane.offsetMax = new Vector2(-20f, -118f);
            m_PlacedSummaryPaneObj = sumPane.gameObject;
            m_PlacedSummaryPaneObj.SetActive(false);

            Text emptyTxt = m_Theme.CreateLabel("EmptyHint", sumPane, "Chưa có món nội thất nào được đặt trong phòng.", 12, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter, true);
            ARFurnitureUITheme.StretchFill(emptyTxt.rectTransform, 16f, 16f, 16f, 16f);
            m_PlacedSummaryEmptyObj = emptyTxt.gameObject;

            RectTransform srRt = ARFurnitureUITheme.CreateRect("SummaryScroll", sumPane);
            ARFurnitureUITheme.StretchFill(srRt);
            Image srMask = srRt.gameObject.AddComponent<Image>();
            srMask.color = Color.white;
            Mask msk = srRt.gameObject.AddComponent<Mask>();
            msk.showMaskGraphic = false;

            ScrollRect sr = srRt.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 25f;

            m_PlacedSummaryContent = ARFurnitureUITheme.CreateRect("Content", srRt);
            m_PlacedSummaryContent.anchorMin = new Vector2(0f, 1f);
            m_PlacedSummaryContent.anchorMax = new Vector2(1f, 1f);
            m_PlacedSummaryContent.pivot = new Vector2(0.5f, 1f);
            m_PlacedSummaryContent.offsetMin = Vector2.zero;
            m_PlacedSummaryContent.offsetMax = Vector2.zero;

            VerticalLayoutGroup svlg = m_PlacedSummaryContent.gameObject.AddComponent<VerticalLayoutGroup>();
            svlg.spacing = 8f;
            svlg.padding = new RectOffset(0, 0, 2, 16);
            svlg.childControlWidth = true;
            svlg.childControlHeight = false;
            svlg.childForceExpandWidth = true;
            svlg.childForceExpandHeight = false;

            ContentSizeFitter scsf = m_PlacedSummaryContent.gameObject.AddComponent<ContentSizeFitter>();
            scsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.viewport = srRt;
            sr.content = m_PlacedSummaryContent;
        }

        private LayoutSlotVisualRefs BuildLayoutSlotCard(Transform parent, int slotNum, float topOffset)
        {
            Image card = m_Theme.CreateSlicedImage($"SlotCard_{slotNum}", parent, m_Theme.StudioCardBg, Color.white, 2.8f, false);
            card.rectTransform.anchorMin = new Vector2(0f, 1f);
            card.rectTransform.anchorMax = new Vector2(1f, 1f);
            card.rectTransform.pivot = new Vector2(0.5f, 1f);
            card.rectTransform.sizeDelta = new Vector2(-40f, 110f);
            card.rectTransform.anchoredPosition = new Vector2(0f, topOffset);

            // Trai: Anh chup xem truoc can phong (100x86 bo tron)
            RectTransform thumbWrap = ARFurnitureUITheme.CreateRect("ThumbWrap", card.rectTransform);
            thumbWrap.anchorMin = new Vector2(0f, 0.5f);
            thumbWrap.anchorMax = new Vector2(0f, 0.5f);
            thumbWrap.pivot = new Vector2(0f, 0.5f);
            thumbWrap.sizeDelta = new Vector2(98f, 86f);
            thumbWrap.anchoredPosition = new Vector2(12f, 0f);

            Image tMask = thumbWrap.gameObject.AddComponent<Image>();
            tMask.sprite = m_Theme.RectSolid;
            tMask.type = Image.Type.Sliced;
            tMask.pixelsPerUnitMultiplier = 3.6f;
            tMask.color = new Color(0.11f, 0.14f, 0.21f, 1f);
            Mask mask = thumbWrap.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            RectTransform rawRt = ARFurnitureUITheme.CreateRect("ThumbRaw", thumbWrap);
            ARFurnitureUITheme.StretchFill(rawRt);
            RawImage raw = rawRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.gameObject.SetActive(false);

            Image emptyIc = m_Theme.CreateSimpleImage("EmptyIcon", thumbWrap, m_Theme.GetIcon("ic_layout"), ARFurnitureUITheme.InkMuted, true, false);
            emptyIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            emptyIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            emptyIc.rectTransform.sizeDelta = new Vector2(26f, 26f);

            // Phai tren: Ten phuong an + Badge + Nut thung rac xoa slot + Thong so (2 mon · 12/12 · 17:08)
            Text nm = m_Theme.CreateLabel("Title", card.rectTransform, $"Phương án {slotNum}", 14, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
            nm.rectTransform.anchorMin = new Vector2(0f, 1f);
            nm.rectTransform.anchorMax = new Vector2(1f, 1f);
            nm.rectTransform.pivot = new Vector2(0f, 1f);
            nm.rectTransform.offsetMin = new Vector2(122f, -34f);
            nm.rectTransform.offsetMax = new Vector2(-112f, -12f);

            Image badgeBg = m_Theme.CreateSlicedImage("Badge", card.rectTransform, m_Theme.PillSolid, ARFurnitureUITheme.ChipIdle, ARFurnitureUITheme.CapsulePpu(20f), false);
            badgeBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            badgeBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            badgeBg.rectTransform.pivot = new Vector2(1f, 1f);
            badgeBg.rectTransform.sizeDelta = new Vector2(56f, 20f);
            badgeBg.rectTransform.anchoredPosition = new Vector2(-46f, -13f);
            Text badgeTxt = m_Theme.CreateLabel("BadgeTxt", badgeBg.rectTransform, "Trống", 10, m_Theme.FontSemiBold, ARFurnitureUITheme.InkSecondary, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(badgeTxt.rectTransform);

            // Nut xoa slot: hit-box toi thieu 42x40pt + co che xac nhan 2 nhip ("Xóa?") tranh bam nham khi demo
            int capturedSlot = slotNum;
            RectTransform delHitRt = ARFurnitureUITheme.CreateRect("DeleteSlotHit", card.rectTransform);
            delHitRt.anchorMin = new Vector2(1f, 1f);
            delHitRt.anchorMax = new Vector2(1f, 1f);
            delHitRt.pivot = new Vector2(1f, 1f);
            delHitRt.sizeDelta = new Vector2(42f, 40f);
            delHitRt.anchoredPosition = new Vector2(-4f, -3f);

            Image delHitImg = delHitRt.gameObject.AddComponent<Image>();
            delHitImg.color = new Color(1f, 1f, 1f, 0.001f);
            delHitImg.raycastTarget = true;

            Button delSlotBtn = delHitRt.gameObject.AddComponent<Button>();
            delSlotBtn.transition = Selectable.Transition.None;
            delHitRt.gameObject.AddComponent<UIPressFeedback>();
            delSlotBtn.onClick.AddListener(() =>
            {
                NotifyHudClick();
                if (m_PendingDeleteSlot == capturedSlot && Time.realtimeSinceStartup <= m_PendingDeleteExpiresAt)
                {
                    m_PendingDeleteSlot = -1;
                    placementController?.DeleteLayoutSlot(capturedSlot);
                    HapticFeedbackHelper.TriggerCollisionWarning();
                }
                else
                {
                    m_PendingDeleteSlot = capturedSlot;
                    m_PendingDeleteExpiresAt = Time.realtimeSinceStartup + 3.2f;
                    HapticFeedbackHelper.TriggerRotateTick();
                }
            });

            Image dsBg = m_Theme.CreateSlicedImage("VisPill", delHitRt, m_Theme.PillSolid, ARFurnitureUITheme.CoralSoft, ARFurnitureUITheme.CapsulePpu(28f), false);
            dsBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            dsBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            dsBg.rectTransform.pivot = new Vector2(1f, 0.5f);
            dsBg.rectTransform.sizeDelta = new Vector2(28f, 28f);
            dsBg.rectTransform.anchoredPosition = new Vector2(-6f, 0f);

            Image dsIc = m_Theme.CreateSimpleImage("Icon", dsBg.rectTransform, m_Theme.GetIcon("ic_trash"), ARFurnitureUITheme.CoralBright, true, false);
            dsIc.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            dsIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dsIc.rectTransform.sizeDelta = new Vector2(14f, 14f);

            Text dsConfirmTxt = m_Theme.CreateLabel("ConfirmTxt", dsBg.rectTransform, "Xóa?", 11, m_Theme.FontBold, Color.white, TextAnchor.MiddleCenter);
            ARFurnitureUITheme.StretchFill(dsConfirmTxt.rectTransform, 6f, 0f, 6f, 0f);
            dsConfirmTxt.gameObject.SetActive(false);

            delHitRt.gameObject.SetActive(false);

            Text metaTxt = m_Theme.CreateLabel("Meta", card.rectTransform, "Chưa có dữ liệu", 11, m_Theme.FontMedium, ARFurnitureUITheme.InkSecondary);
            metaTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            metaTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            metaTxt.rectTransform.pivot = new Vector2(0f, 1f);
            metaTxt.rectTransform.offsetMin = new Vector2(122f, -54f);
            metaTxt.rectTransform.offsetMax = new Vector2(-12f, -36f);

            // Phai duoi: Phan cap ro rang (Slot da luu: Tai lai [chinh] + Luu de [phu kinh toi vien manh])
            RectTransform btnRow = ARFurnitureUITheme.CreateRect("Btns", card.rectTransform);
            btnRow.anchorMin = new Vector2(0f, 0f);
            btnRow.anchorMax = new Vector2(1f, 0f);
            btnRow.pivot = new Vector2(0.5f, 0f);
            btnRow.offsetMin = new Vector2(122f, 12f);
            btnRow.offsetMax = new Vector2(-12f, 46f);

            HorizontalLayoutGroup hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Button loadBtn = m_Theme.CreateSegmentButton("Load", btnRow, "Tải lại", 11, ARFurnitureUITheme.AppleBlue, Color.white, () =>
            {
                NotifyHudClick();
                placementController?.LoadLayoutFromSlot(capturedSlot);
                m_ShowLayoutSheet = false;
            }, out Image loadBg, out Text loadTxt, ARFurnitureUITheme.CapsulePpu(34f));

            Button saveBtn = m_Theme.CreateSegmentButton("Save", btnRow, "Lưu đè", 11, ARFurnitureUITheme.SlateDark, ARFurnitureUITheme.InkSecondary, () =>
            {
                NotifyHudClick();
                placementController?.SaveLayoutToSlot(capturedSlot);
                m_ShowLayoutSheet = false;
            }, out Image saveBg, out Text saveTxt, ARFurnitureUITheme.CapsulePpu(34f));
            Image saveBorder = m_Theme.CreateSlicedImage("Border", saveBtn.transform, m_Theme.RectBorder, new Color(1f, 1f, 1f, 0.22f), 3.6f, false);
            ARFurnitureUITheme.StretchFill(saveBorder.rectTransform);

            return new LayoutSlotVisualRefs
            {
                ThumbRaw = raw,
                EmptyIconObj = emptyIc.gameObject,
                BadgeBg = badgeBg,
                BadgeTxt = badgeTxt,
                MetaTxt = metaTxt,
                DeleteBtnObj = delHitRt.gameObject,
                DeleteHitRect = delHitRt,
                DeleteVisBg = dsBg,
                DeleteIcon = dsIc,
                DeleteConfirmTxt = dsConfirmTxt,
                SaveBg = saveBg,
                SaveBorder = saveBorder,
                SaveTxt = saveTxt,
                LoadBg = loadBg,
                LoadTxt = loadTxt
            };
        }

        // =====================================================================
        // CAP NHAT TRANG THAI MOI KHUNG HINH
        // =====================================================================
        private void RefreshAllUI()
        {
            InteractionTool tool = modeSwitcher != null ? modeSwitcher.CurrentTool : InteractionTool.FurniturePlacement;
            bool inPlace = tool == InteractionTool.FurniturePlacement;
            bool inRuler = tool == InteractionTool.ARRuler;
            bool inRoom = tool == InteractionTool.RoomSetup;

            if (!inPlace)
            {
                m_CatalogState = CatalogSheetState.Closed;
                m_ShowLayoutSheet = false;
                m_ShowSettingsPopover = false;
                if (placementController != null && placementController.IsViewRoomMode)
                    placementController.SetViewRoomMode(false);
            }

            if (!m_ShowLayoutSheet)
                m_PendingDeleteSlot = -1;
            if (!m_ShowSettingsPopover || Time.realtimeSinceStartup > m_PendingClearAllExpiresAt)
                m_PendingClearAllPlaced = false;

            bool inViewRoom = inPlace && placementController != null && placementController.IsViewRoomMode;

            m_TopPlacementRow.SetActive(inPlace && !inViewRoom);
            m_TopRulerRow.SetActive(inRuler);
            m_TopRoomRow.SetActive(inRoom);

            // An tam cum nut day khi mo Danh muc mo rong, Bang Phuong an hoac che do Xem phong
            bool bottomSheetCovering = m_CatalogState == CatalogSheetState.Expanded || m_ShowLayoutSheet;
            m_PlacementDockRoot.SetActive(inPlace && !inViewRoom && !bottomSheetCovering);
            m_RulerDockRoot.SetActive(inRuler);
            m_RoomDockRoot.SetActive(inRoom);

            if (m_ViewModeBarObj != null)
            {
                m_ViewModeBarObj.SetActive(inViewRoom && !m_ShowLayoutSheet);
                if (m_ViewModeListTxt != null)
                {
                    int cnt = placementController != null ? placementController.PlacedCount : 0;
                    m_ViewModeListTxt.text = $"Danh sách ({cnt})";
                }
            }

            m_PopoverRoot.SetActive(m_ShowSettingsPopover && inPlace && !inViewRoom);
            m_CatalogPeekObj.SetActive(inPlace && !inViewRoom && m_CatalogState == CatalogSheetState.Peek);
            m_CatalogSheetRoot.SetActive(inPlace && !inViewRoom && m_CatalogState == CatalogSheetState.Expanded);
            m_LayoutSheetRoot.SetActive(inPlace && m_ShowLayoutSheet);

            // The Tam chieu chi hien khi bat Che do Thuc nghiem
            bool showGeoCard = m_DefenseMode && m_ShowCameraDebugCard && !m_ShowSettingsPopover && !inViewRoom;
            m_GeoCardObj.SetActive(showGeoCard);
            if (m_StatusPillRect != null)
                m_StatusPillRect.gameObject.SetActive(!m_ShowSettingsPopover && !inViewRoom);

            // Tam ngam chinh giua man hinh ( • ): hien khi ngam cham diem o Thuoc do AR hoac Phong S
            bool showCrosshair = !m_ShowSettingsPopover && !m_ShowLayoutSheet
                && ((inRuler && (arRuler == null || !arRuler.HasMeasurement)) || inRoom);
            if (m_RulerCrosshairObj != null && m_RulerCrosshairObj.activeSelf != showCrosshair)
                m_RulerCrosshairObj.SetActive(showCrosshair);

            bool showMinimap = !inViewRoom && (inRoom || (m_DefenseMode && !showGeoCard && !m_ShowSettingsPopover && roomModel != null && roomModel.RoomCornerCount >= 2));
            m_MinimapCardObj.SetActive(showMinimap);

            // AR Onboarding Pill: chi hien luc moi mo app chua quet duoc san va chua dat mon nao
            bool showOnboarding = m_ForceShowOnboardingPreview
                || (inPlace && !inViewRoom && m_CatalogState == CatalogSheetState.Closed && !m_ShowLayoutSheet && !m_ShowSettingsPopover
                    && placementController != null && !placementController.HasFloorDetected
                    && placementController.PlacedCount == 0
                    && !placementController.HasPreviewTarget && !placementController.HasSelectedPlacedItem);
            float onbTarget = showOnboarding ? 1f : 0f;
            m_OnboardingAlpha = m_SnapAnimationsInstant
                ? onbTarget
                : Mathf.MoveTowards(m_OnboardingAlpha, onbTarget, Time.unscaledDeltaTime / 0.35f);
            if (m_OnboardingGroup != null)
                m_OnboardingGroup.alpha = m_OnboardingAlpha;

            if (inPlace && !inViewRoom) RefreshTopPlacementState();
            else if (inRuler) RefreshTopRulerState();
            else if (inRoom) RefreshTopRoomState();

            RefreshStatusAndAlerts(tool, inViewRoom);
            if (showGeoCard) RefreshCameraGeoCard();
            if (m_ShowSettingsPopover && !inViewRoom) RefreshSettingsPopover();

            if (inPlace && !inViewRoom) RefreshPlacementDock();
            else if (inRuler) RefreshRulerDock();
            else if (inRoom) RefreshRoomSetupDock();

            if (inPlace && !inViewRoom && m_CatalogState == CatalogSheetState.Peek) RefreshCatalogPeekStrip();
            if (inPlace && !inViewRoom && m_CatalogState == CatalogSheetState.Expanded) RefreshCatalogSheet();
            if (inPlace && m_ShowLayoutSheet) RefreshLayoutSheet();
        }

        private void RefreshTopPlacementState()
        {
            // Thanh tren toi gian cho nguoi dung: A/B/C va REC chi hien khi bat Che do Thuc nghiem trong Cai dat
            bool running = metricsLogger != null && metricsLogger.IsTrialRunning;
            m_ModeSegmentedObj.SetActive(m_DefenseMode);
            m_BrandBadgeObj.SetActive(!m_DefenseMode);
            m_RecBtnObj.SetActive(m_DefenseMode || running);

            if (m_DefenseMode)
            {
                ExperimentMode cur = modeSwitcher != null ? modeSwitcher.CurrentMode : ExperimentMode.ProposedC;
                for (int i = 0; i < 3; i++)
                {
                    bool active = (ExperimentMode)i == cur;
                    m_ModeChipBgs[i].color = active ? (i == 0 ? Color.white : ARFurnitureUITheme.Emerald) : Color.clear;
                    m_ModeChipLabels[i].color = active ? (i == 0 ? ARFurnitureUITheme.InkDark : Color.white) : ARFurnitureUITheme.InkSecondary;
                }
            }

            if (m_ViewModeBtnBg != null && m_ViewModeBtnIcon != null)
            {
                bool hasItems = placementController != null && placementController.PlacedCount > 0;
                m_ViewModeBtnBg.color = Color.white;
                m_ViewModeBtnIcon.color = hasItems ? ARFurnitureUITheme.EmeraldBright : ARFurnitureUITheme.InkPrimary;
            }

            if (running)
            {
                float sec = metricsLogger.ElapsedTrialSeconds;
                int mins = Mathf.FloorToInt(sec / 60f);
                int rem = Mathf.FloorToInt(sec % 60f);
                m_RecBtnRect.sizeDelta = new Vector2(62f, 35f);
                if (m_RecBtnLayout != null) m_RecBtnLayout.padding = new RectOffset(6, 8, 0, 0);
                m_RecBtnBg.sprite = m_Theme.PillSolid;
                m_RecBtnBg.material = null;
                m_RecBtnBg.type = Image.Type.Sliced;
                m_RecBtnBg.pixelsPerUnitMultiplier = ARFurnitureUITheme.CapsulePpu(35f);
                m_RecBtnBg.color = ARFurnitureUITheme.Coral;
                m_RecBtnIcon.sprite = m_Theme.GetIcon("ic_stop");
                m_RecBtnIcon.color = Color.white;
                m_RecBtnLabel.gameObject.SetActive(true);
                m_RecBtnLabel.text = $"{mins}:{rem:D2}";
                m_RecBtnLabel.color = Color.white;
            }
            else if (m_RecBtnObj.activeSelf)
            {
                m_RecBtnRect.sizeDelta = new Vector2(35f, 35f);
                if (m_RecBtnLayout != null) m_RecBtnLayout.padding = new RectOffset(0, 0, 0, 0);
                m_RecBtnBg.sprite = m_Theme.CircleGlass;
                m_RecBtnBg.material = m_Theme.GlassBlurMaterial;
                m_RecBtnBg.type = Image.Type.Simple;
                m_RecBtnBg.color = Color.white;
                m_RecBtnIcon.sprite = m_Theme.GetIcon("ic_rec");
                m_RecBtnIcon.color = ARFurnitureUITheme.Coral;
                m_RecBtnLabel.gameObject.SetActive(false);
            }

            m_SlidersBtnBg.color = m_ShowSettingsPopover ? new Color(0.60f, 0.96f, 0.85f, 1f) : Color.white;
            m_SlidersBtnIcon.color = m_ShowSettingsPopover ? ARFurnitureUITheme.Emerald : ARFurnitureUITheme.InkPrimary;
        }

        private void RefreshTopRulerState()
        {
            if (m_RulerGtBtnObj != null)
                m_RulerGtBtnObj.SetActive(m_DefenseMode);
            float gt = arRuler != null ? arRuler.SelectedGroundtruthMeters : 1.0f;
            m_RulerGtLabel.text = $"Mốc {gt:F2}m";
            bool planesOn = placementController == null || placementController.ShowPlaneVisuals;
            m_RulerGridBg.color = planesOn ? new Color(0.65f, 0.96f, 0.86f, 1f) : Color.white;
        }

        private void RefreshTopRoomState()
        {
            int corners = roomModel != null ? roomModel.RoomCornerCount : 0;
            int obs = roomModel != null ? roomModel.StaticObstacleCount : 0;
            bool closed = roomModel != null && roomModel.IsRoomClosed;
            m_RoomTopTitle.text = closed ? $"Phòng S · Đóng ({corners}g, {obs}v)" : $"Phòng S · {corners} góc · {obs} vùng";
            bool planesOn = placementController == null || placementController.ShowPlaneVisuals;
            m_RoomGridBg.color = planesOn ? new Color(0.65f, 0.96f, 0.86f, 1f) : Color.white;
            if (m_RoomGeoBtnObj != null)
                m_RoomGeoBtnObj.SetActive(m_DefenseMode);
            if (m_RoomGeoBg != null)
                m_RoomGeoBg.color = m_ShowCameraDebugCard ? new Color(0.65f, 0.90f, 1f, 1f) : Color.white;
        }

        private void RefreshStatusAndAlerts(InteractionTool tool, bool inViewRoom)
        {
            if (!inViewRoom)
            {
                string statusTxt = BuildConciseStatusText(tool, out Color dotCol);
                m_StatusDot.color = dotCol;
                if (m_StatusLabel.text != statusTxt)
                {
                    m_StatusLabel.text = statusTxt;
                    if (m_StatusPillRect != null)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(m_StatusPillRect);
                }
            }

            string guide = (m_SuppressEditorTrackingWarn || inViewRoom) ? "" : FurniturePlacementController.GetTrackingGuidanceText();
            bool hasGuide = !string.IsNullOrEmpty(guide);
            m_WarnPillObj.SetActive(hasGuide);
            if (hasGuide) m_WarnPillTxt.text = guide;

            string toast = placementController != null ? placementController.TransientStatusMessage : "";
            bool hasToast = !string.IsNullOrEmpty(toast);
            m_ToastPillObj.SetActive(hasToast);
            if (hasToast) m_ToastPillTxt.text = toast;
        }

        private string BuildConciseStatusText(InteractionTool tool, out Color dotColor)
        {
            float fps = metricsLogger != null ? metricsLogger.RollingFps : 60f;
            float ms = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
            string perfSuffix = m_DefenseMode ? $" · {fps:F0} FPS · {ms:F1}ms" : "";

            if (tool == InteractionTool.ARRuler)
            {
                dotColor = ARFurnitureUITheme.Cyan;
                if (arRuler != null && arRuler.HasMeasurement)
                    return "Đã đo xong · Xem gợi ý kích thước bên dưới";
                if (arRuler != null && arRuler.HasPointAOnly)
                    return "Lia vòng tâm sang Điểm B rồi bấm + để chốt";
                return "Ngắm vòng tâm vào Điểm A rồi bấm +";
            }

            if (tool == InteractionTool.RoomSetup)
            {
                dotColor = ARFurnitureUITheme.Amber;
                if (roomModel != null && roomModel.HasPendingSecondTap)
                    return "Đã chấm Điểm 1 · Lia sang góc đối diện rồi bấm +";
                RoomSetupStep step = modeSwitcher != null ? modeSwitcher.CurrentRoomStep : RoomSetupStep.RoomCorners;
                return step switch
                {
                    RoomSetupStep.RoomCorners => "Ngắm vòng tâm góc sàn rồi bấm + · Xong bấm Đóng",
                    RoomSetupStep.ForbiddenZone => "Ngắm 2 góc chéo đồ thật rồi bấm + để khóa vùng",
                    _ => "Ngắm 2 điểm từ cửa vào rồi bấm + giữ làn đi 0.9m"
                };
            }

            if (placementController == null)
            {
                dotColor = ARFurnitureUITheme.Emerald;
                return "Sẵn sàng";
            }

            var ev = placementController.LastEvaluation;
            if (!placementController.HasPreviewTarget && !placementController.HasSelectedPlacedItem)
            {
                dotColor = ARFurnitureUITheme.Amber;
                return "Đang quét mặt sàn...";
            }

            if (modeSwitcher != null && modeSwitcher.CurrentMode == ExperimentMode.BaselineA)
            {
                dotColor = ARFurnitureUITheme.InkPrimary;
                return $"Chế độ A (Tự do){perfSuffix}";
            }

            if (!ev.IsValid)
            {
                dotColor = ARFurnitureUITheme.Coral;
                // Khong lap lai cum "Cham Khop khe" (da co nut Khop khe noi bat ben duoi va the Thieu X cm tren vat the)
                if (ev.HasRealObstacleCollision) return "Va chạm đồ thật";
                if (ev.HasVirtualCollision) return "Va chạm đồ ảo";
                if (ev.IsOutOfBounds) return "Vượt biên sàn";
                return "Chỉ đặt được trên mặt phẳng sàn";
            }

            if (ev.WasWallSnapped)
            {
                dotColor = ARFurnitureUITheme.Cyan;
                return $"Đã hút sát tường song song (0°){perfSuffix}";
            }

            if (ev.WasAutoSnapped)
            {
                dotColor = ARFurnitureUITheme.Cyan;
                return $"Đã tự né vật cản gần nhất{perfSuffix}";
            }

            Vector3 d = placementController.ActiveScaledDimensions;
            if (placementController.HasSelectedPlacedItem)
            {
                dotColor = ARFurnitureUITheme.Amber;
                return $"Đang chỉnh · {d.x:F2}×{d.y:F2}×{d.z:F2}m{perfSuffix}";
            }

            dotColor = ARFurnitureUITheme.Emerald;
            return $"Hợp lệ · {d.x:F2}×{d.y:F2}×{d.z:F2}m{perfSuffix}";
        }

        private void RefreshCameraGeoCard()
        {
            ARCameraGeometryInfo geo = placementController != null ? placementController.CameraGeometry : null;
            string sensorTag = (placementController != null && placementController.IsLiDARAvailable)
                ? $"LiDAR ({placementController.LiDARMeshCount})"
                : (placementController != null && placementController.IsDepthApiLive ? "Depth API" : "3 lớp AR");
            m_GeoBadgeTxt.text = sensorTag;

            if (geo != null && geo.HasIntrinsics)
                m_GeoValK.text = $"f={geo.FocalLengthPx.x:F0} · c=({geo.PrincipalPointPx.x:F0},{geo.PrincipalPointPx.y:F0})";
            else
                m_GeoValK.text = "Đang đồng bộ ARCamera";

            m_GeoValProj.text = geo != null
                ? $"FOV {geo.VerticalFovDeg:F0}°×{geo.HorizontalFovDeg:F0}° · {(geo.HasNativeProjection ? "AR" : "Sim")}"
                : "--";

            m_GeoValCenter.text = geo != null
                ? $"({geo.OpticalCenterWorld.x:F2}, {geo.OpticalCenterWorld.y:F2}, {geo.OpticalCenterWorld.z:F2})"
                : "--";

            float dist = placementController != null ? placementController.ActiveItemDistanceMeters : 0f;
            float widthM = placementController != null ? placementController.ActiveScaledDimensions.x : 0f;
            float fxScreen = (arCamera != null && Mathf.Abs(arCamera.projectionMatrix.m00) > 1e-4f)
                ? arCamera.projectionMatrix.m00 * Screen.width * 0.5f
                : 800f;
            float projPx = ARCameraGeometryInfo.EstimateProjectedPixelWidth(fxScreen, widthM, dist);
            m_GeoValPersp.text = $"z={dist:F2}m · ~{projPx:F0}px";
        }

        private void RefreshSettingsPopover()
        {
            bool planesOn = placementController == null || placementController.ShowPlaneVisuals;
            bool gizmoOn = placementController != null && placementController.ShowDimensionGizmo;
            ARFurnitureUITheme.UpdateSwitchVisual(m_SwDefense, m_DefenseMode);
            ARFurnitureUITheme.UpdateSwitchVisual(m_SwPlanes, planesOn);
            ARFurnitureUITheme.UpdateSwitchVisual(m_SwDim3D, gizmoOn);
            ARFurnitureUITheme.UpdateSwitchVisual(m_SwCamGeo, m_ShowCameraDebugCard);

            if (m_SwCamGeoRowObj != null && m_SwCamGeoRowObj.activeSelf != m_DefenseMode)
            {
                m_SwCamGeoRowObj.SetActive(m_DefenseMode);
                if (m_PopoverCardRect != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(m_PopoverCardRect);
            }

            bool is90 = Mathf.Abs(m_RotateStepDeg - 90f) < 0.5f;
            bool is1 = Mathf.Abs(m_RotateStepDeg - 1f) < 0.5f;
            bool is15 = !is90 && !is1;

            if (m_Rot90Bg != null)
            {
                m_Rot90Bg.color = is90 ? Color.white : Color.clear;
                m_Rot90Txt.color = is90 ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
            }
            m_Rot15Bg.color = is15 ? Color.white : Color.clear;
            m_Rot15Txt.color = is15 ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
            m_Rot1Bg.color = is1 ? Color.white : Color.clear;
            m_Rot1Txt.color = is1 ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;

            int placed = placementController != null ? placementController.PlacedCount : 0;
            if (m_ClearAllPlacedTxt != null && m_ClearAllPlacedIc != null)
            {
                if (placed == 0)
                {
                    m_ClearAllPlacedTxt.text = "Xóa hết đồ đã đặt (0)";
                    m_ClearAllPlacedTxt.color = ARFurnitureUITheme.InkMuted;
                    m_ClearAllPlacedIc.color = ARFurnitureUITheme.InkMuted;
                }
                else if (m_PendingClearAllPlaced)
                {
                    m_ClearAllPlacedTxt.text = $"Bấm lại để xóa hết? ({placed} món)";
                    m_ClearAllPlacedTxt.color = ARFurnitureUITheme.Coral;
                    m_ClearAllPlacedIc.color = ARFurnitureUITheme.Coral;
                }
                else
                {
                    m_ClearAllPlacedTxt.text = $"Xóa hết đồ đã đặt ({placed} món)";
                    m_ClearAllPlacedTxt.color = ARFurnitureUITheme.CoralBright;
                    m_ClearAllPlacedIc.color = ARFurnitureUITheme.CoralBright;
                }
            }

            if (m_DefenseMode)
            {
                float fps = metricsLogger != null ? metricsLogger.RollingFps : 60f;
                float fps1 = metricsLogger != null ? metricsLogger.ComputeFps1PercentLow() : 60f;
                float ms = placementController != null ? placementController.LastEvaluation.SolveTimeMs : 0f;
                m_PopoverTelemetryTxt.text = $"FPS {fps:F0} (1%: {fps1:F0}) · {ms:F1}ms · Vuốt 3 ngón";
            }
            else
            {
                m_PopoverTelemetryTxt.text = "Vuốt 3 ngón: Bật/tắt chế độ Thực nghiệm";
            }
        }

        private void RefreshPlacementDock()
        {
            if (placementController == null) return;

            bool blocked = modeSwitcher != null
                && modeSwitcher.CurrentMode != ExperimentMode.BaselineA
                && (placementController.HasPreviewTarget || placementController.HasSelectedPlacedItem)
                && !placementController.LastEvaluation.IsValid;
            bool hasSel = placementController.HasSelectedPlacedItem;
            bool is1To1 = placementController.IsActiveScaleDefault;

            // Lop 1A: Thanh tinh chinh theo ngu canh (an khi ngam san binh thuong -> 85-88% camera thoang)
            bool shouldShowContextualBar = m_CatalogState == CatalogSheetState.Closed
                && (hasSel || blocked || m_ManualTransformOpen || !is1To1 || placementController.ActiveTwoFingerMode != TwoFingerGestureMode.Undecided);

            float targetT = shouldShowContextualBar ? 1f : 0f;
            if (m_SnapAnimationsInstant)
            {
                m_TransformAnimT = targetT;
            }
            else
            {
                float step = Time.unscaledDeltaTime / TransformAnimDurationSec;
                m_TransformAnimT = Mathf.MoveTowards(m_TransformAnimT, targetT, step);
            }

            // Ease-out cubic 200ms
            float ease = 1f - Mathf.Pow(1f - m_TransformAnimT, 3f);
            m_TransformBarGroup.alpha = ease;
            m_TransformBarGroup.interactable = m_TransformAnimT > 0.5f;
            m_TransformBarGroup.blocksRaycasts = m_TransformAnimT > 0.5f;
            m_TransformBarRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(70f, 88f, ease));

            bool showQuickTune = m_CatalogState == CatalogSheetState.Closed
                && !shouldShowContextualBar
                && placementController.HasPreviewTarget
                && !hasSel
                && !m_ForceShowOnboardingPreview;
            if (m_QuickTuneChipObj != null)
                m_QuickTuneChipObj.SetActive(showQuickTune);
            if (m_GestureHintObj != null)
                m_GestureHintObj.SetActive(hasSel && m_CatalogState == CatalogSheetState.Closed && m_TransformAnimT > 0.7f);

            int pct = Mathf.RoundToInt(placementController.ActiveScale * 100f);
            float minSc = placementController.MinScale;
            bool atMin = placementController.ActiveScale <= minSc + 0.005f;
            bool atMax = placementController.ActiveScale >= FurniturePlacementController.MaxScale - 0.005f;

            m_ScaleMinusBg.color = atMin ? ARFurnitureUITheme.ChipDisabled : ARFurnitureUITheme.ChipIdle;
            m_ScaleMinusIcon.color = atMin ? ARFurnitureUITheme.InkMuted : ARFurnitureUITheme.InkPrimary;
            m_ScalePlusBg.color = atMax ? ARFurnitureUITheme.ChipDisabled : ARFurnitureUITheme.ChipIdle;
            m_ScalePlusIcon.color = atMax ? ARFurnitureUITheme.InkMuted : ARFurnitureUITheme.InkPrimary;

            m_ScaleResetTxt.text = is1To1 ? "1:1" : $"{pct}%";
            m_ScaleResetBg.color = is1To1 ? ARFurnitureUITheme.EmeraldSoft : ARFurnitureUITheme.AmberSoft;
            m_ScaleResetTxt.color = is1To1 ? ARFurnitureUITheme.EmeraldBright : ARFurnitureUITheme.Amber;

            m_FitBtnBg.color = blocked ? ARFurnitureUITheme.AppleBlue : ARFurnitureUITheme.ChipIdle;
            m_FitBtnTxt.color = Color.white;
            m_FitBtnIcon.color = blocked ? Color.white : ARFurnitureUITheme.Cyan;

            bool dimOn = placementController.ShowDimensionGizmo;
            m_DimToggleBg.color = dimOn ? ARFurnitureUITheme.CyanSoft : ARFurnitureUITheme.ChipIdle;
            m_DimToggleIcon.color = dimOn ? ARFurnitureUITheme.Cyan : ARFurnitureUITheme.InkPrimary;

            // Co dinh nut tron goc phai la Phuong an bo cuc o moi man (1 cham luu/tai, giu tri nho vi tri)
            m_LayoutBtnBg.color = m_ShowLayoutSheet ? new Color(0.60f, 0.85f, 1.00f, 1f) : Color.white;
            m_LayoutBtnIcon.color = m_ShowLayoutSheet ? ARFurnitureUITheme.AppleBlue : ARFurnitureUITheme.InkPrimary;

            // Active item pill: dong bo DUNG anh thumbnail cua mon dang chon (ke ca mon da dat)
            int idx = placementController.SelectedIndex;
            string itemId = (hasSel && !string.IsNullOrEmpty(placementController.SelectedPlacedItemId))
                ? placementController.SelectedPlacedItemId
                : placementController.GetCatalogItemId(idx);
            string displayName = hasSel
                ? placementController.CurrentItemName.Replace("[Đang chọn] ", "")
                : placementController.GetCatalogItemDisplayName(idx);
            Sprite th = m_Theme.GetFurnitureThumb(itemId);
            if (th != null) m_ActiveItemThumb.sprite = th;
            m_ActiveItemNameTxt.text = displayName;
            if (hasSel)
                m_ActiveItemMetaTxt.text = is1To1 ? "Đang chọn · 1:1" : $"Đang chọn · {pct}%";
            else if (m_CatalogState == CatalogSheetState.Peek)
                m_ActiveItemMetaTxt.text = "Đổi mẫu ▾";
            else
                m_ActiveItemMetaTxt.text = $"Đổi mẫu ▴ · {(is1To1 ? "1:1" : $"{pct}%")}";

            m_RightNormalGroup.SetActive(!hasSel);
            m_RightSelectedGroup.SetActive(hasSel);

            bool scanningLocked = !placementController.HasPreviewTarget && !placementController.HasSelectedPlacedItem;
            if (m_HeroBtnGroup != null)
            {
                m_HeroBtnGroup.alpha = scanningLocked ? 0.45f : 1f;
                m_HeroBtnGroup.interactable = !scanningLocked;
            }

            if (scanningLocked)
            {
                m_HeroOuterRing.color = new Color(0.58f, 0.64f, 0.72f, 0.85f);
                m_HeroInnerCircle.color = new Color(0.86f, 0.89f, 0.93f, 1f);
                m_HeroIcon.sprite = m_Theme.GetIcon("ic_plus");
                m_HeroIcon.color = new Color(0.24f, 0.30f, 0.39f, 1f);
                if (m_HeroCaptionTxt != null) m_HeroCaptionTxt.text = "Quét sàn";
            }
            else if (hasSel)
            {
                m_HeroOuterRing.color = ARFurnitureUITheme.Amber;
                m_HeroInnerCircle.color = ARFurnitureUITheme.Emerald;
                m_HeroIcon.sprite = m_Theme.GetIcon("ic_check");
                m_HeroIcon.color = Color.white;
                if (m_HeroCaptionTxt != null) m_HeroCaptionTxt.text = "Xong";
            }
            else if (blocked)
            {
                m_HeroOuterRing.color = ARFurnitureUITheme.Coral;
                m_HeroInnerCircle.color = ARFurnitureUITheme.Coral;
                m_HeroIcon.sprite = m_Theme.GetIcon("ic_close");
                m_HeroIcon.color = Color.white;
                if (m_HeroCaptionTxt != null) m_HeroCaptionTxt.text = "Bị chặn";
            }
            else
            {
                var ev = placementController.LastEvaluation;
                m_HeroOuterRing.color = (ev.WasWallSnapped || ev.WasAutoSnapped)
                    ? ARFurnitureUITheme.Cyan
                    : ARFurnitureUITheme.Emerald;
                m_HeroInnerCircle.color = Color.white;
                m_HeroIcon.sprite = m_Theme.GetIcon("ic_plus");
                m_HeroIcon.color = ARFurnitureUITheme.InkDark;
                if (m_HeroCaptionTxt != null) m_HeroCaptionTxt.text = "Đặt đồ";
            }

            int placed = placementController.PlacedCount;
            m_PlacedCountBadgeObj.SetActive(placed > 0);
            if (placed > 0) m_PlacedCountBadgeTxt.text = placed.ToString();
        }

        private void RefreshCatalogPeekStrip()
        {
            EnsurePeekCardsBuilt();
            if (placementController == null) return;
            int selIdx = placementController.SelectedIndex;
            for (int i = 0; i < m_PeekCards.Count; i++)
                m_PeekCards[i].BorderImg.gameObject.SetActive(m_PeekCards[i].CatalogIndex == selIdx);
        }

        private void RefreshRulerDock()
        {
            bool showCard = arRuler != null && arRuler.HasMeasurement && placementController != null;
            m_RulerFitCardObj.SetActive(showCard);
            if (m_RulerActionRowObj != null) m_RulerActionRowObj.SetActive(showCard);
            if (m_RulerAimBarObj != null) m_RulerAimBarObj.SetActive(!showCard);

            if (!showCard)
            {
                bool hasA = arRuler != null && arRuler.HasPointAOnly;
                if (m_RulerCancelABtnObj != null) m_RulerCancelABtnObj.SetActive(hasA);
                if (m_RulerDropCaptionTxt != null) m_RulerDropCaptionTxt.text = hasA ? "Chấm điểm B" : "Chấm điểm A";
                return;
            }

            // Dong bo 100% chieu ngang khe do (PrimarySpanMeters) cho ca so to, dong goi y du/thieu cm va danh sach mau vua 1:1
            float spanM = arRuler.PrimarySpanMeters;
            m_RulerHeroMeasureTxt.text = $"{spanM:F2} m";
            m_RulerSubMeasureTxt.text = arRuler.HasSignificantHeightDelta
                ? $"3D: {arRuler.LastDistanceMeters:F2}m"
                : $"{spanM * 100f:F1} cm";

            // Chi hien sai so so voi moc groundtruth khi bat che do GVHD (nguoi dung thuong chi xem nguon do cam bien)
            if (m_DefenseMode)
            {
                m_RulerAccuracyBadgeTxt.text = $"Lệch mốc ±{arRuler.LastErrorCm:F1}cm";
                if (m_RulerAccBadgeRect != null) m_RulerAccBadgeRect.sizeDelta = new Vector2(128f, 24f);
            }
            else
            {
                m_RulerAccuracyBadgeTxt.text = $"Nguồn: {arRuler.LastSourceLabel}";
                if (m_RulerAccBadgeRect != null) m_RulerAccBadgeRect.sizeDelta = new Vector2(108f, 24f);
            }

            int activeIdx = placementController.SelectedIndex;
            string itemId = placementController.GetCatalogItemId(activeIdx);
            string itemName = placementController.GetCatalogItemDisplayName(activeIdx);
            Vector3 fullDims = placementController.GetCatalogItemFullDimensions(activeIdx);
            float minScale = placementController.MinScale;

            SpanFitAssessment fit = ARRulerController.EvaluateFitForSpan(
                itemId, itemName, fullDims, spanM, minScale, FurniturePlacementController.MaxScale);

            int fitPct = Mathf.RoundToInt(fit.SuggestedScale * 100f);
            m_CachedRulerApplyIdx = activeIdx;
            m_CachedRulerApplyScale = fit.SuggestedScale;
            m_CachedRulerApplyYaw = arRuler.SpanAlignYawDeg;
            m_CachedRulerApplySpan = spanM;

            if (fit.FitsAtFullScale)
            {
                m_RulerFitDot.color = ARFurnitureUITheme.Emerald;
                m_RulerFitSummaryTxt.text = $"{fit.DisplayName} ({fit.ItemFullWidthMeters:F2}m) vừa nguyên bản 1:1 (dư {fit.MarginOrShortfallCm:F0} cm)";
                m_RulerApplyBtnObj.SetActive(true);
                m_RulerApplyBtnBg.color = ARFurnitureUITheme.Emerald;
                m_RulerApplyBtnTxt.text = $"Đặt {fit.DisplayName} (1:1) thẳng hàng khe";
            }
            else if (fit.CanFitByScaling)
            {
                Vector3 sd = fit.SuggestedDimsMeters;
                m_RulerFitDot.color = ARFurnitureUITheme.Cyan;
                m_RulerFitSummaryTxt.text = $"{fit.DisplayName} thiếu {Mathf.Abs(fit.MarginOrShortfallCm):F0} cm ở 1:1 · Gợi ý thu {fitPct}% ({sd.x:F2}×{sd.z:F2}m)";
                m_RulerApplyBtnObj.SetActive(true);
                m_RulerApplyBtnBg.color = ARFurnitureUITheme.AppleBlue;
                m_RulerApplyBtnTxt.text = $"Đặt {fit.DisplayName} cỡ {fitPct}% ({sd.x:F2}m)";
            }
            else
            {
                m_RulerFitDot.color = ARFurnitureUITheme.Coral;
                m_RulerFitSummaryTxt.text = $"Khe {spanM:F2}m hẹp hơn mức tối thiểu {Mathf.RoundToInt(minScale * 100f)}% của {fit.DisplayName}";
                m_RulerApplyBtnObj.SetActive(false);
            }
            if (m_RulerApplyBtnObj.activeSelf && m_RulerApplyBtnBg != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_RulerApplyBtnBg.rectTransform);

            int catCount = placementController.CatalogCount;
            m_CatalogDimsScratch.Clear();
            for (int i = 0; i < catCount; i++)
                m_CatalogDimsScratch.Add(placementController.GetCatalogItemFullDimensions(i));
            List<int> fitFullList = ARRulerController.FindCatalogIndicesFittingAtFullScale(m_CatalogDimsScratch, spanM);

            m_RulerSuggestHeaderTxt.text = fitFullList.Count > 0
                ? $"Mẫu vừa nguyên bản 1:1 với khe {spanM:F2}m:"
                : $"Không có mẫu nào rộng <= {spanM:F2}m ở tỷ lệ 1:1.";
            m_RulerSuggestBlockObj.SetActive(true);

            for (int k = 0; k < 4; k++)
            {
                if (k < fitFullList.Count)
                {
                    int catIdx = fitFullList[k];
                    m_CachedSuggestCatIdx[k] = catIdx;
                    string cId = placementController.GetCatalogItemId(catIdx);
                    string cName = placementController.GetCatalogItemDisplayName(catIdx);
                    float cw = m_CatalogDimsScratch[catIdx].x;
                    m_RulerSuggestChips[k].Root.SetActive(true);
                    m_RulerSuggestChips[k].ThumbImg.sprite = m_Theme.GetFurnitureThumb(cId);
                    m_RulerSuggestChips[k].NameTxt.text = cName;
                    m_RulerSuggestChips[k].WidthTxt.text = $"{cw:F2} m";
                }
                else
                {
                    m_CachedSuggestCatIdx[k] = -1;
                    m_RulerSuggestChips[k].Root.SetActive(false);
                }
            }
        }

        private void RefreshRoomSetupDock()
        {
            RoomSetupStep cur = modeSwitcher != null ? modeSwitcher.CurrentRoomStep : RoomSetupStep.RoomCorners;
            for (int i = 0; i < 3; i++)
            {
                bool active = (RoomSetupStep)i == cur;
                m_RoomStepBgs[i].color = active ? ARFurnitureUITheme.Amber : Color.clear;
                m_RoomStepLabels[i].color = active ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
            }

            if (m_RoomDropBtnTxt != null)
            {
                bool pending2 = roomModel != null && roomModel.HasPendingSecondTap;
                if (pending2)
                    m_RoomDropBtnTxt.text = "Chấm điểm đối diện tại tâm";
                else
                    m_RoomDropBtnTxt.text = cur switch
                    {
                        RoomSetupStep.RoomCorners => "Chấm góc sàn tại tâm",
                        RoomSetupStep.ForbiddenZone => "Chấm điểm vùng cấm tại tâm",
                        _ => "Chấm điểm làn đi 0.9m tại tâm"
                    };
            }

            bool canUndo = roomModel != null && roomModel.CanUndo;
            if (m_RoomUndoBg != null && m_RoomUndoTxt != null)
            {
                m_RoomUndoBg.color = canUndo ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                m_RoomUndoTxt.color = canUndo ? ARFurnitureUITheme.InkPrimary : ARFurnitureUITheme.InkMuted;
            }
        }

        private void RefreshCatalogSheet()
        {
            EnsureCatalogCardsBuilt();
            if (placementController == null) return;
            m_CatalogSubtitleTxt.text = $"{placementController.CatalogCount} mẫu 3D thực tế · Tỷ lệ chuẩn 1:1";

            int selIdx = placementController.SelectedIndex;
            bool hasPlacedSel = placementController.HasSelectedPlacedItem;
            for (int i = 0; i < m_CatalogCards.Count; i++)
            {
                bool isSel = !hasPlacedSel && m_CatalogCards[i].CatalogIndex == selIdx;
                m_CatalogCards[i].BorderImg.gameObject.SetActive(isSel);
                m_CatalogCards[i].CheckBadge.SetActive(isSel);
            }
        }

        private void RefreshLayoutSheet()
        {
            if (placementController == null) return;
            int placedCount = placementController.PlacedCount;
            bool isTab0 = m_LayoutSheetTab == 0;

            if (m_LayoutTab0Bg != null && m_LayoutTab0Txt != null)
            {
                m_LayoutTab0Bg.color = isTab0 ? Color.white : Color.clear;
                m_LayoutTab0Txt.color = isTab0 ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
            }
            if (m_LayoutTab1Bg != null && m_LayoutTab1Txt != null)
            {
                m_LayoutTab1Bg.color = !isTab0 ? Color.white : Color.clear;
                m_LayoutTab1Txt.color = !isTab0 ? ARFurnitureUITheme.InkDark : ARFurnitureUITheme.InkSecondary;
                m_LayoutTab1Txt.text = $"Danh sách đồ ({placedCount})";
            }
            if (m_LayoutSlotsPaneObj != null) m_LayoutSlotsPaneObj.SetActive(isTab0);
            if (m_PlacedSummaryPaneObj != null) m_PlacedSummaryPaneObj.SetActive(!isTab0);

            if (isTab0)
            {
                int ver = placementController.LayoutStorageVersion;
                if (ver != m_LoadedLayoutVersion)
                {
                    m_LoadedLayoutVersion = ver;
                    if (m_Slot1ThumbTex != null)
                    {
                        if (Application.isPlaying) Destroy(m_Slot1ThumbTex);
                        else DestroyImmediate(m_Slot1ThumbTex);
                        m_Slot1ThumbTex = null;
                    }
                    if (m_Slot2ThumbTex != null)
                    {
                        if (Application.isPlaying) Destroy(m_Slot2ThumbTex);
                        else DestroyImmediate(m_Slot2ThumbTex);
                        m_Slot2ThumbTex = null;
                    }
                    m_Slot1ThumbTex = placementController.LoadLayoutSlotThumbnail(1);
                    m_Slot2ThumbTex = placementController.LoadLayoutSlotThumbnail(2);
                }

                if (m_PendingDeleteSlot != -1 && Time.realtimeSinceStartup > m_PendingDeleteExpiresAt)
                    m_PendingDeleteSlot = -1;

                UpdateSlotCard(placementController.GetLayoutSlotSummary(1), m_Slot1ThumbTex, m_Slot1Refs, m_PendingDeleteSlot == 1);
                UpdateSlotCard(placementController.GetLayoutSlotSummary(2), m_Slot2ThumbTex, m_Slot2Refs, m_PendingDeleteSlot == 2);
            }
            else
            {
                RebuildPlacedSummaryListIfChanged();
            }
        }

        private void RebuildPlacedSummaryListIfChanged()
        {
            if (placementController == null || m_PlacedSummaryContent == null) return;
            placementController.GetPlacedItemsSummary(m_PlacedSummaryScratch);

            System.Text.StringBuilder hb = new System.Text.StringBuilder(64);
            hb.Append(m_PlacedSummaryScratch.Count);
            for (int i = 0; i < m_PlacedSummaryScratch.Count; i++)
            {
                var it = m_PlacedSummaryScratch[i];
                hb.Append('|').Append(it.ItemId).Append(':')
                  .Append(Mathf.RoundToInt(it.ScaleRatio * 100f)).Append(':')
                  .Append(it.IsSelected ? '1' : '0');
            }
            string hash = hb.ToString();
            if (hash == m_LastPlacedSummaryHash) return;
            m_LastPlacedSummaryHash = hash;

            for (int i = m_PlacedSummaryContent.childCount - 1; i >= 0; i--)
            {
                GameObject ch = m_PlacedSummaryContent.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(ch);
                else DestroyImmediate(ch);
            }

            bool empty = m_PlacedSummaryScratch.Count == 0;
            if (m_PlacedSummaryEmptyObj != null) m_PlacedSummaryEmptyObj.SetActive(empty);
            if (empty) return;

            for (int i = 0; i < m_PlacedSummaryScratch.Count; i++)
            {
                PlacedItemSummaryInfo info = m_PlacedSummaryScratch[i];
                int capturedIndex = info.Index;
                int pct = Mathf.RoundToInt(info.ScaleRatio * 100f);
                bool isFull = Mathf.Abs(info.ScaleRatio - FurniturePlacementController.MaxScale) < 0.015f;

                Image rowCard = m_Theme.CreateSlicedImage($"PlacedRow_{i}", m_PlacedSummaryContent, m_Theme.StudioCardBg, Color.white, 3.2f, false);
                LayoutElement rle = rowCard.gameObject.AddComponent<LayoutElement>();
                rle.minHeight = 72f;
                rle.preferredHeight = 72f;

                if (info.IsSelected)
                {
                    Image selBd = m_Theme.CreateSlicedImage("SelBorder", rowCard.rectTransform, m_Theme.RectBorder, ARFurnitureUITheme.Emerald, 3.2f, false);
                    ARFurnitureUITheme.StretchFill(selBd.rectTransform, 1f, 1f, 1f, 1f);
                }

                Image thumbWrap = m_Theme.CreateSlicedImage("ThumbBg", rowCard.rectTransform, m_Theme.RectSolid, new Color(0.11f, 0.14f, 0.21f, 1f), 3.6f, false);
                thumbWrap.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                thumbWrap.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                thumbWrap.rectTransform.pivot = new Vector2(0f, 0.5f);
                thumbWrap.rectTransform.sizeDelta = new Vector2(54f, 54f);
                thumbWrap.rectTransform.anchoredPosition = new Vector2(10f, 0f);

                Image thumb = m_Theme.CreateSimpleImage("Thumb", thumbWrap.rectTransform, m_Theme.GetFurnitureThumb(info.ItemId), Color.white, true, false);
                ARFurnitureUITheme.StretchFill(thumb.rectTransform, 4f, 4f, 4f, 4f);

                Text title = m_Theme.CreateLabel("Title", rowCard.rectTransform, $"{i + 1}. {info.DisplayName}", 13, m_Theme.FontBold, ARFurnitureUITheme.InkPrimary);
                title.rectTransform.anchorMin = new Vector2(0f, 1f);
                title.rectTransform.anchorMax = new Vector2(1f, 1f);
                title.rectTransform.pivot = new Vector2(0f, 1f);
                title.rectTransform.offsetMin = new Vector2(74f, -35f);
                title.rectTransform.offsetMax = new Vector2(-104f, -13f);

                Vector3 d = info.ScaledDimensionsMeters;
                Text dims = m_Theme.CreateLabel("Dims", rowCard.rectTransform, $"R {d.x:F2} × C {d.y:F2} × S {d.z:F2} m · {(isFull ? "1:1" : $"{pct}%")}", 11, m_Theme.FontMedium, isFull ? ARFurnitureUITheme.EmeraldBright : ARFurnitureUITheme.Amber);
                dims.rectTransform.anchorMin = new Vector2(0f, 0f);
                dims.rectTransform.anchorMax = new Vector2(1f, 0f);
                dims.rectTransform.pivot = new Vector2(0f, 0f);
                dims.rectTransform.offsetMin = new Vector2(74f, 14f);
                dims.rectTransform.offsetMax = new Vector2(-104f, 36f);

                Button selBtn = m_Theme.CreateSegmentButton("BtnSelect", rowCard.rectTransform, info.IsSelected ? "Đang sửa" : "Chọn", 10,
                    info.IsSelected ? ARFurnitureUITheme.Emerald : ARFurnitureUITheme.AppleBlue, Color.white, () =>
                {
                    NotifyHudClick();
                    m_ShowLayoutSheet = false;
                    placementController?.SelectPlacedItemByIndex(capturedIndex);
                }, out Image sbBg, out _, ARFurnitureUITheme.CapsulePpu(28f));
                sbBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
                sbBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                sbBg.rectTransform.pivot = new Vector2(1f, 0.5f);
                sbBg.rectTransform.sizeDelta = new Vector2(56f, 28f);
                sbBg.rectTransform.anchoredPosition = new Vector2(-42f, 0f);

                m_Theme.CreateCircleIconButton("BtnDelItem", rowCard.rectTransform, "ic_trash", 28f, () =>
                {
                    NotifyHudClick();
                    m_LastPlacedSummaryHash = "";
                    placementController?.DeletePlacedItemByIndex(capturedIndex);
                }, out Image dbBg, out Image dbIc, false);
                dbBg.color = ARFurnitureUITheme.CoralSoft;
                dbIc.color = ARFurnitureUITheme.CoralBright;
                dbBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
                dbBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                dbBg.rectTransform.pivot = new Vector2(1f, 0.5f);
                dbBg.rectTransform.anchoredPosition = new Vector2(-8f, 0f);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(m_PlacedSummaryContent);
        }

        private static void UpdateSlotCard(LayoutSlotSummary sum, Texture2D thumbTex, LayoutSlotVisualRefs r, bool pendingDelete)
        {
            bool hasThumb = sum.HasData && thumbTex != null;
            r.ThumbRaw.gameObject.SetActive(hasThumb);
            r.EmptyIconObj.SetActive(!hasThumb);
            if (hasThumb) r.ThumbRaw.texture = thumbTex;

            r.BadgeBg.color = sum.HasData ? ARFurnitureUITheme.EmeraldSoft : ARFurnitureUITheme.ChipIdle;
            r.BadgeTxt.text = sum.HasData ? "Đã lưu" : "Trống";
            r.BadgeTxt.color = sum.HasData ? ARFurnitureUITheme.EmeraldBright : ARFurnitureUITheme.InkSecondary;
            r.MetaTxt.text = sum.HasData ? $"{sum.ItemCount} món · {sum.DateDisplay}" : "Chưa có dữ liệu";
            r.DeleteBtnObj.SetActive(sum.HasData);

            // Trang thai nut xoa 2 nhip: nhip 1 mo rong sang "Xóa?" mau do tuoi, nhip 2 moi xoa that
            bool confirmState = sum.HasData && pendingDelete;
            if (r.DeleteHitRect != null)
                r.DeleteHitRect.sizeDelta = confirmState ? new Vector2(60f, 40f) : new Vector2(42f, 40f);
            if (r.DeleteVisBg != null)
            {
                r.DeleteVisBg.rectTransform.sizeDelta = confirmState ? new Vector2(52f, 26f) : new Vector2(28f, 28f);
                r.DeleteVisBg.pixelsPerUnitMultiplier = ARFurnitureUITheme.CapsulePpu(confirmState ? 26f : 28f);
                r.DeleteVisBg.color = confirmState ? ARFurnitureUITheme.Coral : ARFurnitureUITheme.CoralSoft;
            }
            if (r.DeleteIcon != null) r.DeleteIcon.gameObject.SetActive(!confirmState);
            if (r.DeleteConfirmTxt != null) r.DeleteConfirmTxt.gameObject.SetActive(confirmState);
            r.BadgeBg.rectTransform.anchoredPosition = confirmState ? new Vector2(-68f, -13f) : new Vector2(-46f, -13f);

            if (sum.HasData)
            {
                // Slot da luu: Tai lai la nut chinh duy nhat (#0A84FF chu trang), Luu de la nut phu kinh toi vien manh
                r.LoadBg.color = ARFurnitureUITheme.AppleBlue;
                r.LoadTxt.text = "Tải lại";
                r.LoadTxt.color = Color.white;

                r.SaveBg.color = ARFurnitureUITheme.SlateDark;
                r.SaveTxt.text = "Lưu đè";
                r.SaveTxt.color = ARFurnitureUITheme.InkSecondary;
                r.SaveBorder.gameObject.SetActive(true);
            }
            else
            {
                // Slot trong: Luu moi la nut chinh (Emerald), Tai lai vo hieu hoa mo
                r.LoadBg.color = ARFurnitureUITheme.ChipDisabled;
                r.LoadTxt.text = "Tải lại";
                r.LoadTxt.color = ARFurnitureUITheme.InkMuted;

                r.SaveBg.color = ARFurnitureUITheme.Emerald;
                r.SaveTxt.text = "Lưu mới";
                r.SaveTxt.color = Color.white;
                r.SaveBorder.gameObject.SetActive(false);
            }
        }

        private void ToggleExperimentTrial()
        {
            NotifyHudClick();
            if (metricsLogger == null || modeSwitcher == null) return;
            if (metricsLogger.IsTrialRunning)
            {
                metricsLogger.EndTrialAndSave(modeSwitcher.CurrentMode);
                placementController?.ShowStatusNotice("Đã lưu kết quả phiên đo vào file CSV", 3.5f);
            }
            else
            {
                placementController?.ClearAllPlaced();
                placementController?.ResetActiveScaleTo1To1();
                metricsLogger.StartTrial(modeSwitcher.CurrentMode);
                placementController?.ShowStatusNotice($"Bắt đầu ghi Log {modeSwitcher.GetModeDisplayName()}", 2.5f);
            }
        }

        // ---------------------------------------------------------------------
        // CAP NHAT NHAN WORLD-SPACE (3D DIMS + WALL 0 DEG + COLLISION REASON)
        // ---------------------------------------------------------------------
        private void UpdateFloatingWorldSpacePills()
        {
            bool inViewRoom = placementController != null && placementController.IsViewRoomMode;
            bool overlayBlocking = inViewRoom || m_CatalogState == CatalogSheetState.Expanded || m_ShowLayoutSheet || m_ShowSettingsPopover;
            InteractionTool activeTool = modeSwitcher != null ? modeSwitcher.CurrentTool : InteractionTool.FurniturePlacement;
            bool inPlace = activeTool == InteractionTool.FurniturePlacement;
            bool inRuler = activeTool == InteractionTool.ARRuler;

            float scale = m_Canvas.scaleFactor > 0.01f ? m_Canvas.scaleFactor : 1f;

            // 0. Nhan doan do 3D noi tren day thuoc AR Ruler (ca luc do xong lan luc keo day xem truoc live)
            if (!overlayBlocking && inRuler && arRuler != null && arCamera != null && m_RulerWorldPillRect != null
                && (arRuler.HasMeasurement || arRuler.HasLivePreview))
            {
                float span = arRuler.HasMeasurement ? arRuler.PrimarySpanMeters : arRuler.LivePreviewSpanMeters;
                m_RulerWorldPillTxt.text = $"{span:F2} m";
                PositionWorldPill(m_RulerWorldPillRect, arRuler.ActiveMidpointWorld + Vector3.up * 0.08f, scale, 0.34f, 0.80f);
            }
            else if (m_RulerWorldPillRect != null)
            {
                m_RulerWorldPillRect.gameObject.SetActive(false);
            }

            if (overlayBlocking || !inPlace || placementController == null || arCamera == null)
            {
                for (int i = 0; i < 3; i++) m_DimPills[i].Rect.gameObject.SetActive(false);
                m_WallBadgeRect.gameObject.SetActive(false);
                m_CollisionPillRect.gameObject.SetActive(false);
                return;
            }

            // 1. Nhan kich thuoc 3D (chi hien khi bat thuoc 3D hoac dang chum 2 ngon)
            bool showDims = placementController.ShowDimensionGizmo || placementController.ActiveTwoFingerMode == TwoFingerGestureMode.PinchScale;
            DimensionGizmoRenderer gizmo = showDims ? placementController.DimensionGizmo : null;
            if (gizmo != null && gizmo.IsVisible)
            {
                m_DimPlacedRects.Clear();
                PositionDimPill(0, gizmo.WidthLabelWorldPos, $"Rộng {gizmo.WidthMeters:F2}m", scale);
                PositionDimPill(1, gizmo.DepthLabelWorldPos, $"Sâu {gizmo.DepthMeters:F2}m", scale);
                PositionDimPill(2, gizmo.HeightLabelWorldPos, $"Cao {gizmo.HeightMeters:F2}m", scale);
            }
            else
            {
                for (int i = 0; i < 3; i++) m_DimPills[i].Rect.gameObject.SetActive(false);
            }

            // 2. Nhan goc 0 do ben canh tia laser hut tuong (noi cao tren dinh lung vat the, duoi the Tam chieu)
            float maxPillY = m_ShowCameraDebugCard ? 0.662f : 0.78f;
            if (placementController.IsWallLaserVisible)
            {
                PositionWorldPill(m_WallBadgeRect, placementController.WallBadgeWorldPos, scale, 0.22f, maxPillY);
            }
            else
            {
                m_WallBadgeRect.gameObject.SetActive(false);
            }

            // 3. The canh bao va cham ngay phia tren mon do dang dung (Lop 2B)
            var ev = placementController.LastEvaluation;
            bool blocked = modeSwitcher != null
                && modeSwitcher.CurrentMode != ExperimentMode.BaselineA
                && (placementController.HasPreviewTarget || placementController.HasSelectedPlacedItem)
                && !ev.IsValid;

            if (blocked)
            {
                string reason;
                if (ev.IsOutOfBounds && !ev.HasCollision)
                {
                    // Khong bao gio in "Thieu 1616 cm" khi vuot bien san
                    reason = "Ngoài vùng sàn";
                }
                else
                {
                    int cm = Mathf.RoundToInt(ev.CollisionShortfallCm);
                    if (cm >= 2 && cm <= 200)
                        reason = $"Thiếu {cm} cm";
                    else if (ev.HasRealObstacleCollision)
                        reason = "Chạm đồ thật";
                    else if (ev.IsOutOfBounds)
                        reason = "Ngoài vùng sàn";
                    else
                        reason = "Trùng đồ ảo";
                }

                if (m_CollisionPillTxt.text != reason)
                {
                    m_CollisionPillTxt.text = reason;
                    LayoutRebuilder.ForceRebuildLayoutImmediate(m_CollisionPillRect);
                }
                PositionWorldPill(m_CollisionPillRect, placementController.ActiveTargetWorldTopPos, scale, 0.24f, maxPillY);
            }
            else
            {
                m_CollisionPillRect.gameObject.SetActive(false);
            }
        }

        private void PositionWorldPill(RectTransform rt, Vector3 worldPos, float canvasScale, float minYFrac, float maxYFrac)
        {
            Vector3 vp = arCamera.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.15f)
            {
                rt.gameObject.SetActive(false);
                return;
            }
            Rect canvasRect = m_Canvas.GetComponent<RectTransform>().rect;
            float refW = canvasRect.width > 10f ? canvasRect.width : (Screen.width / canvasScale);
            float refH = canvasRect.height > 10f ? canvasRect.height : (Screen.height / canvasScale);
            float halfW = rt.sizeDelta.x * 0.5f + 12f;
            float cx = Mathf.Clamp(vp.x * refW, halfW, Mathf.Max(halfW, refW - halfW));
            float cy = Mathf.Clamp(vp.y * refH, refH * minYFrac, refH * maxYFrac);
            rt.gameObject.SetActive(true);
            rt.anchoredPosition = new Vector2(cx, cy);
        }

        private void PositionDimPill(int idx, Vector3 worldPos, string text, float canvasScale)
        {
            Vector3 vp = arCamera.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.15f)
            {
                m_DimPills[idx].Rect.gameObject.SetActive(false);
                return;
            }

            Rect canvasRect = m_Canvas.GetComponent<RectTransform>().rect;
            float refW = canvasRect.width > 10f ? canvasRect.width : (Screen.width / canvasScale);
            float refH = canvasRect.height > 10f ? canvasRect.height : (Screen.height / canvasScale);
            float cx = vp.x * refW;
            float cy = vp.y * refH;

            if (cx < 52f || cx > refW - 52f || cy < refH * 0.24f || cy > refH * 0.80f)
            {
                m_DimPills[idx].Rect.gameObject.SetActive(false);
                return;
            }

            Rect r = new Rect(cx - 46f, cy - 12f, 92f, 24f);
            for (int tries = 0; tries < 4; tries++)
            {
                bool overlaps = false;
                for (int j = 0; j < m_DimPlacedRects.Count; j++)
                {
                    if (r.Overlaps(m_DimPlacedRects[j]))
                    {
                        r.y = m_DimPlacedRects[j].yMin - 28f;
                        overlaps = true;
                        break;
                    }
                }
                if (!overlaps) break;
            }

            m_DimPlacedRects.Add(r);
            m_DimPills[idx].Rect.gameObject.SetActive(true);
            m_DimPills[idx].Rect.anchoredPosition = new Vector2(r.center.x, r.center.y);
            m_DimPills[idx].LabelTxt.text = text;
        }

        private void UpdateMinimapIfVisible(bool forceNow = false)
        {
            if (m_MinimapRenderer == null || m_MinimapCardObj == null || !m_MinimapCardObj.activeSelf)
                return;
            if (!forceNow && Time.realtimeSinceStartup < m_NextMinimapRefreshTime)
                return;
            m_NextMinimapRefreshTime = Time.realtimeSinceStartup + 0.10f;

            IReadOnlyList<PlacedItemOBB> placed = placementController != null ? placementController.AllObstaclesReadOnly : null;
            m_MinimapRenderer.Render(roomModel, arCamera, placed);
            m_MinimapRawImage.texture = m_MinimapRenderer.Texture;
            m_MinimapDimsTxt.text = m_MinimapRenderer.RoomDimensionsLabel;
        }

        private void UpdateHudBlockedBounds()
        {
            if (placementController == null) return;
            float scale = m_Canvas.scaleFactor > 0.01f ? m_Canvas.scaleFactor : 1f;
            Rect safe = Screen.safeArea;
            float safeTopPx = Mathf.Max(0f, Screen.height - safe.yMax);
            float safeBotPx = Mathf.Max(0f, safe.yMin);

            bool inViewRoom = placementController.IsViewRoomMode;
            float topDp = inViewRoom
                ? (12f + (m_ToastPillObj.activeSelf ? 44f : 0f))
                : (104f
                    + ((m_DefenseMode && m_ShowCameraDebugCard && !m_ShowSettingsPopover) ? 126f : 0f)
                    + (m_WarnPillObj.activeSelf ? 44f : 0f)
                    + (m_ToastPillObj.activeSelf ? 44f : 0f));

            float botDp = 94f;
            if (inViewRoom)
                botDp = 64f;
            else if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.ARRuler)
                botDp = m_RulerFitCardObj.activeSelf ? 320f : 96f;
            else if (modeSwitcher != null && modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
                botDp = 166f;
            else if (m_CatalogState == CatalogSheetState.Peek)
                botDp = 200f;
            else if (m_TransformAnimT > 0.2f)
                botDp = 152f;
            else if (m_QuickTuneChipObj != null && m_QuickTuneChipObj.activeSelf)
                botDp = 122f;

            placementController.HudTopBlockedHeightPx = safeTopPx + topDp * scale;
            placementController.HudBottomBlockedHeightPx = safeBotPx + botDp * scale;
            placementController.BlockWorldInput = m_CatalogState == CatalogSheetState.Expanded
                || m_ShowLayoutSheet
                || m_ShowSettingsPopover;
        }
    }
}
