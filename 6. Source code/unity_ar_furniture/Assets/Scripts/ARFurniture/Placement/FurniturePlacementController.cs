using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Data;
using ARFurniture.Experiment;
using ARFurniture.Geometry;
using ARFurniture.Measurement;
using ARFurniture.Rendering;
using ARFurniture.Tracking;
using ARFurniture.UI;

namespace ARFurniture.Placement
{
    public enum TwoFingerGestureMode
    {
        Undecided = 0,
        PinchScale = 1,
        RotateYaw = 2
    }

    public struct PlacedItemSummaryInfo
    {
        public int Index;
        public string ItemId;
        public string DisplayName;
        public float ScaleRatio;
        public Vector3 ScaledDimensionsMeters;
        public bool IsSelected;
    }

    /// <summary>
    /// Bo dieu khien chinh cua ung dung AR noi that (v4 - da nen tang Android ARCore + iOS ARKit):
    /// - Phan biet san thuc te (do cao thap nhat / ARKit Floor) va do vat thuc te qua 3 lop:
    ///   (1) Mat phang ngang cao hon san >= 16cm (hoac ARKit Table/Seat/Couch) sinh OBB vat can thuc;
    ///   (2) Dam may diem 3D (ARPointCloudManager) trong khoang [14cm, 145cm];
    ///   (3) Luoi 18 diem Depth API (dung displayMatrix) + vung cam thu cong tu Phong S.
    /// - Cu chi 2 ngon co bo tach y dinh (Pinch-to-Scale [1/3..1:1] vs Xoay atan2 quanh truc Y).
    /// - Thuat toan "Khop khe" (Auto-Fit Binary Search 8 buoc tren Omega) goi y kich thuoc mua do vua khoang trong.
    /// - Thuoc kich thuoc 3D truc tiep doc canh OBB + Luu/tai phuong an bo tri phong (Layout JSON).
    /// </summary>
    public class FurniturePlacementController : MonoBehaviour
    {
        public const float DefaultMinScale = 1f / 3f;
        public const float MaxScale = 1.00f;
        public const float DefaultScale = 1.00f;

        [Header("Thanh phan AR Foundation")]
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private ARCameraGeometryInfo cameraGeometry;
        [SerializeField] private RoomPlaneTracker planeTracker;
        [SerializeField] private RoomModelBuilder roomModel;
        [SerializeField] private ConstraintPlacementSolver solver;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;
        [SerializeField] private DimensionGizmoRenderer dimensionGizmo;
        [SerializeField] private LiDARMeshObstacleProvider lidarMeshProvider;
        [SerializeField] private WorldSpacePlacementGuides worldGuides;

        [Header("Cau hinh ty le thu nho chu dong (mac dinh 1/3 -> 1:1)")]
        [Tooltip("Ty le thu nho nho nhat cho phep (mac dinh 1/3 = 0.333, co the thay doi trong Inspector).")]
        [Range(0.20f, 0.80f)]
        [SerializeField] private float minScaleRatio = DefaultMinScale;

        [Header("Kho Prefab noi that (co gan FurnitureMetadata & BoxCollider)")]
        [SerializeField] private List<GameObject> furniturePrefabs = new List<GameObject>();

        [Header("Mau khung canh bao OBB")]
        [SerializeField] private Color validBoxColor = new Color(0.10f, 0.78f, 0.38f, 1f);
        [SerializeField] private Color invalidBoxColor = new Color(0.88f, 0.20f, 0.18f, 1f);
        [SerializeField] private Color snappedBoxColor = new Color(0.12f, 0.65f, 0.92f, 1f);
        [SerializeField] private Color selectedBoxColor = new Color(0.98f, 0.72f, 0.12f, 1f);

        private readonly List<ARRaycastHit> m_Hits = new List<ARRaycastHit>();
        private readonly List<GameObject> m_PlacedObjects = new List<GameObject>();
        private readonly List<PlacedItemOBB> m_AllObstacleOBBs = new List<PlacedItemOBB>();
        private readonly List<Vector2> m_HostPlaneBoundary = new List<Vector2>();
        private readonly Vector3[] m_WireCorners = new Vector3[8];
        private Func<WorldOBB, bool> m_FeaturePointClearCheck;

        private FurnitureCatalog m_Catalog;
        private int m_SelectedCatalogIndex;
        private float m_PreviewYawDeg;
        private float m_PreviewScale = DefaultScale;
        private bool m_AngleSnapEnabled = true;
        private bool m_ShowDimensionGizmo = false;

        private GameObject m_PreviewObject;
        private FurnitureMetadata m_PreviewMeta;
        private LineRenderer m_ObbWireframe;
        private LineRenderer m_FloorReticle;
        private PlacementEvaluation m_LastEval;
        private ARPlane m_LastHitPlane;
        private bool m_HasValidPreviewTarget;

        // Trang thai chon lai & keo co nguong deadzone 18px + bu lech delta cho mon da dat
        private GameObject m_SelectedPlacedObject;
        private FurnitureMetadata m_SelectedPlacedMeta;
        private Vector3 m_DragOffsetXZ;
        private Vector2 m_DragStartScreenPos;
        private bool m_PendingDragSelected;
        private bool m_IsDraggingSelected;
        private Vector3 m_LastValidSelectedPos;
        private Quaternion m_LastValidSelectedRot;
        private float m_LastValidSelectedScale = DefaultScale;

        // Chong cham xuyen nut IMGUI HUD va chong cham dup nut Dat do
        private float m_HudTouchCooldownUntil;
        private float m_LastConfirmTime = -10f;
        private const float DragDeadzonePx = 18f;
        private const float ConfirmCooldownSec = 0.32f;

        // Trang thai tach y dinh cu chi 2 ngon (Pinch-to-Scale vs RotateYaw)
        private bool m_TwoFingerActive;
        private TwoFingerGestureMode m_TwoFingerMode = TwoFingerGestureMode.Undecided;
        private float m_TwoFingerStartDist;
        private float m_TwoFingerStartScale = DefaultScale;
        private float m_TwoFingerAccumAngleDeg;

        // Bo dem giam tan suat goi Mode C khi vi tri thay doi < 1cm
        private Vector3 m_LastSolvedInputPos = new Vector3(9999f, 9999f, 9999f);
        private float m_LastSolvedYaw = -999f;
        private float m_LastSolvedScale = -1f;
        private ExperimentMode m_LastSolvedMode = ExperimentMode.BaselineA;
        private int m_LastSolvedItemKey = -1;
        private const float ReSolveMoveThresholdSq = 0.01f * 0.01f;

        // Theo doi chuyen trang thai de kich hoat phan hoi rung nhe dung thoi diem (tranh rung lien tuc)
        private bool m_WasWallSnappedPrev;
        private bool m_WasBlockedPrev;
        private float m_LastEdgeCollisionHapticTime = -10f;
        private int m_LastRotateBucket = int.MinValue;
        private int m_LayoutStorageVersion;
        private bool m_HasSmoothedPreviewPos;
        private Vector3 m_SmoothedPreviewPos;
        private bool m_IsViewRoomMode;
        private bool m_PlaneVisualsBeforeViewMode = true;
        // Thong bao ngan gon cho thao tac Khop khe / Luu tai bo cuc
        private string m_TransientStatusMessage = "";
        private float m_TransientMessageUntilTime;

        // Vung HUD do ARFurnitureHUD cap nhat moi khung de chan raycast xuyen qua nut bam
        public bool BlockWorldInput { get; set; }
        public float HudTopBlockedHeightPx { get; set; }
        public float HudBottomBlockedHeightPx { get; set; }

        public float MinScale => Mathf.Clamp(minScaleRatio, 0.20f, 0.85f);
        public int SelectedIndex => m_SelectedCatalogIndex;
        public int CatalogCount => GetCatalogCount();
        public int PlacedCount => m_PlacedObjects.Count;
        public PlacementEvaluation LastEvaluation => m_LastEval;
        public bool HasPreviewTarget => m_HasValidPreviewTarget;
        public bool IsViewRoomMode => m_IsViewRoomMode;
        public bool HasSelectedPlacedItem => m_SelectedPlacedObject != null;
        public string SelectedPlacedItemId => m_SelectedPlacedMeta != null ? m_SelectedPlacedMeta.itemId : null;
        public bool AngleSnapEnabled => m_AngleSnapEnabled;
        public bool ShowDimensionGizmo => m_ShowDimensionGizmo;
        public bool ShowPlaneVisuals => planeTracker == null || planeTracker.ShowPlaneVisuals;
        public TwoFingerGestureMode ActiveTwoFingerMode => m_TwoFingerMode;
        public bool HasFloorDetected => planeTracker != null && planeTracker.HasAnyFloor;
        public int AutoDetectedRealObstacleCount => planeTracker != null ? planeTracker.AutoRealObstacleCount : 0;
        public int TrackedElevatedFeatureCount => planeTracker != null ? planeTracker.TrackedElevatedFeatureCount : 0;
        public bool IsDepthApiLive => roomModel != null && roomModel.IsDepthApiLive;
        public bool IsLiDARAvailable => lidarMeshProvider != null && lidarMeshProvider.IsLiDARAvailable;
        public int LiDARMeshCount => lidarMeshProvider != null ? lidarMeshProvider.ActiveMeshCount : 0;
        public ARCameraGeometryInfo CameraGeometry => cameraGeometry;
        public DimensionGizmoRenderer DimensionGizmo => dimensionGizmo;
        public WorldSpacePlacementGuides WorldGuides => worldGuides;
        public IReadOnlyList<PlacedItemOBB> AllObstaclesReadOnly => m_AllObstacleOBBs;
        public int LayoutStorageVersion => m_LayoutStorageVersion;
        public bool IsWallLaserVisible => worldGuides != null && worldGuides.IsWallLaserVisible;
        public Vector3 WallBadgeWorldPos => worldGuides != null ? worldGuides.WallBadgeWorldPos : Vector3.zero;

        public Vector3 ActiveTargetWorldTopPos
        {
            get
            {
                GameObject active = m_SelectedPlacedObject != null ? m_SelectedPlacedObject : (m_HasValidPreviewTarget ? m_PreviewObject : null);
                FurnitureMetadata meta = m_SelectedPlacedMeta != null ? m_SelectedPlacedMeta : m_PreviewMeta;
                if (active == null) return Vector3.zero;
                float topH = meta != null ? (meta.halfExtents.y * 2f * ActiveScale) : ActiveScale;
                return active.transform.position + Vector3.up * (topH + 0.14f);
            }
        }

        public string TransientStatusMessage =>
            Time.realtimeSinceStartup <= m_TransientMessageUntilTime ? m_TransientStatusMessage : "";

        public float ActiveScale
        {
            get
            {
                if (m_SelectedPlacedObject != null)
                    return ClampScale(m_SelectedPlacedObject.transform.localScale.x, MinScale);
                return m_PreviewScale;
            }
        }

        public bool IsActiveScaleDefault => Mathf.Abs(ActiveScale - DefaultScale) < 0.015f;

        public Vector3 ActiveScaledDimensions
        {
            get
            {
                FurnitureMetadata meta = m_SelectedPlacedMeta != null ? m_SelectedPlacedMeta : m_PreviewMeta;
                if (meta != null)
                    return meta.halfExtents * (2f * ActiveScale);
                return Vector3.one * ActiveScale;
            }
        }

        public float ActiveItemDistanceMeters
        {
            get
            {
                if (arCamera == null) return 0f;
                GameObject active = m_SelectedPlacedObject != null ? m_SelectedPlacedObject : (m_HasValidPreviewTarget ? m_PreviewObject : null);
                if (active == null) return 0f;
                return Vector3.Distance(arCamera.transform.position, active.transform.position);
            }
        }

        public string CurrentItemName
        {
            get
            {
                if (m_SelectedPlacedMeta != null)
                    return $"[Đang chọn] {m_SelectedPlacedMeta.displayName}";
                return GetCatalogItemDisplayName(m_SelectedCatalogIndex);
            }
        }

        public static float ClampScale(float scale, float minScale = DefaultMinScale)
        {
            float clampedMin = Mathf.Clamp(minScale, 0.20f, MaxScale);
            return Mathf.Clamp(scale, clampedMin, MaxScale);
        }

        /// <summary>
        /// Ham tinh phan loai y dinh cu chi 2 ngon (Pinch-to-Scale vs Xoay quanh truc Y).
        /// Tach biet 2 phep bien doi de thu nho khong bi xoay lech va nguoc lai.
        /// </summary>
        public static TwoFingerGestureMode ClassifyTwoFingerGesture(float distChangeRatio, float absAccumAngleDeg)
        {
            bool scaleTriggered = distChangeRatio >= 0.06f;
            bool rotTriggered = absAccumAngleDeg >= 6.0f;

            if (!scaleTriggered && !rotTriggered)
                return TwoFingerGestureMode.Undecided;

            // Quy doi 10% thay doi khoang cach tuong duong ~10 do xoay de so sanh cong bang
            if (scaleTriggered && (!rotTriggered || distChangeRatio * 100f >= absAccumAngleDeg))
                return TwoFingerGestureMode.PinchScale;

            return TwoFingerGestureMode.RotateYaw;
        }

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (anchorManager == null) anchorManager = FindAnyObjectByType<ARAnchorManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
            if (cameraGeometry == null) cameraGeometry = FindAnyObjectByType<ARCameraGeometryInfo>();
            if (planeTracker == null) planeTracker = FindAnyObjectByType<RoomPlaneTracker>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
            if (solver == null) solver = FindAnyObjectByType<ConstraintPlacementSolver>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();
            if (dimensionGizmo == null) dimensionGizmo = FindAnyObjectByType<DimensionGizmoRenderer>();
            if (lidarMeshProvider == null) lidarMeshProvider = FindAnyObjectByType<LiDARMeshObstacleProvider>();
            if (worldGuides == null)
            {
                worldGuides = FindAnyObjectByType<WorldSpacePlacementGuides>();
                if (worldGuides == null) worldGuides = gameObject.AddComponent<WorldSpacePlacementGuides>();
            }

            m_FeaturePointClearCheck = CheckFeaturePointClearance;
            m_Catalog = FurnitureMetadata.LoadCatalog();

            // Mac dinh mo ung dung bang mon gon gang (Ghe don 0.77m) de khong bi tran man hinh trong phong nho
            int compactStarter = FindCatalogIndexById("armchair");
            if (compactStarter >= 0)
                m_SelectedCatalogIndex = compactStarter;

            // Dam bao 60 FPS muot ma tren iPhone 14 va giu man hinh sang khi quet AR
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            CreateWireframeRenderer();
            CreateFloorReticleRenderer();
            RebuildPreviewObject();
        }

        private void OnEnable()
        {
            if (planeTracker != null)
                planeTracker.OnFloorElevationDropped += ReGroundPlacedItemsToFloorY;
        }

        private void OnDisable()
        {
            if (planeTracker != null)
                planeTracker.OnFloorElevationDropped -= ReGroundPlacedItemsToFloorY;
        }

        /// <summary>
        /// Goi ngay khi nguoi dung bam bat ky nut IMGUI HUD nao de chan tuyet doi cham xuyen vao san/thuoc do.
        /// </summary>
        public void NotifyHudButtonClicked(float cooldownSec = 0.25f)
        {
            m_HudTouchCooldownUntil = Mathf.Max(m_HudTouchCooldownUntil, Time.realtimeSinceStartup + cooldownSec);
            m_PendingDragSelected = false;
            m_IsDraggingSelected = false;
        }

        public void TogglePlaneVisuals()
        {
            planeTracker?.TogglePlaneVisuals();
        }

        public void ShowStatusNotice(string message, float durationSeconds = 3.5f)
        {
            ShowTransientMessage(message, durationSeconds);
        }

        /// <summary>
        /// Che do Xem phong (View Mode): an sach mon xem truoc, khung OBB, vong san va tam an luoi cham bi
        /// de nguoi dung di vong quanh ngam tong the can phong; cham truc tiep vao do van chon chinh duoc ngay.
        /// </summary>
        public void SetViewRoomMode(bool enabled)
        {
            if (m_IsViewRoomMode == enabled) return;
            m_IsViewRoomMode = enabled;
            if (enabled)
            {
                m_PlaneVisualsBeforeViewMode = ShowPlaneVisuals;
                DeselectPlacedItem();
                m_HasValidPreviewTarget = false;
                m_HasSmoothedPreviewPos = false;
                SetPreviewVisible(false);
                if (dimensionGizmo != null) dimensionGizmo.Hide();
                if (worldGuides != null) worldGuides.HideAll();
                planeTracker?.SetPlaneVisualsVisible(false);
            }
            else
            {
                planeTracker?.SetPlaneVisualsVisible(m_PlaneVisualsBeforeViewMode);
                m_HasSmoothedPreviewPos = false;
                InvalidateSolverCache();
            }
        }

        public void ToggleViewRoomMode() => SetViewRoomMode(!m_IsViewRoomMode);

        /// <summary>
        /// Cham diem Thuoc do AR ngay tai tam ngam ( • ) giua man hinh (chuan Apple Measure).
        /// </summary>
        public bool DropRulerPointAtScreenCenter()
        {
            if (arRuler == null) return false;
            bool wasAOnly = arRuler.HasPointAOnly;
            bool ok = arRuler.TryPickScreenCenter();
            if (ok)
            {
                if (wasAOnly && arRuler.HasMeasurement)
                    HapticFeedbackHelper.TriggerPlaceImpact();
                else
                    HapticFeedbackHelper.TriggerRotateTick();
            }
            else
            {
                ShowTransientMessage("Hướng vòng tâm vào mặt sàn hoặc tường đã quét rồi bấm lại", 2.5f);
            }
            return ok;
        }

        /// <summary>
        /// Cham goc san / vung cam / lan di trong Phong S ngay tai tam ngam ( • ) giua man hinh.
        /// </summary>
        public bool DropRoomSetupPointAtScreenCenter()
        {
            if (roomModel == null || modeSwitcher == null) return false;
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (!TryRaycastRealFloor(center, out Vector3 pt, out _))
            {
                ShowTransientMessage("Hướng vòng tâm xuống mặt sàn thực rồi bấm chấm", 2.5f);
                return false;
            }

            switch (modeSwitcher.CurrentRoomStep)
            {
                case RoomSetupStep.RoomCorners:
                    roomModel.AddRoomCorner(pt);
                    break;
                case RoomSetupStep.ForbiddenZone:
                    roomModel.AddForbiddenZoneTap(pt);
                    break;
                case RoomSetupStep.WalkwayLane:
                    roomModel.AddWalkwayTap(pt);
                    break;
            }
            HapticFeedbackHelper.TriggerRotateTick();
            return true;
        }

        /// <summary>
        /// Nhan ban nhanh mon noi that dang chon (giu nguyen mau, goc xoay va ty le thu nho) de dat ke ben bang 1 cham.
        /// </summary>
        public bool DuplicateSelectedPlacedItem()
        {
            if (m_SelectedPlacedObject == null || m_SelectedPlacedMeta == null)
                return false;

            int idx = FindCatalogIndexById(m_SelectedPlacedMeta.itemId);
            if (idx < 0) return false;

            float yaw = m_SelectedPlacedObject.transform.eulerAngles.y;
            float sc = ActiveScale;
            string name = m_SelectedPlacedMeta.displayName;

            if (m_IsViewRoomMode) SetViewRoomMode(false);
            DeselectPlacedItem();
            m_SelectedCatalogIndex = idx;
            m_PreviewYawDeg = Mathf.Repeat(yaw, 360f);
            m_PreviewScale = ClampScale(sc, MinScale);
            m_HasSmoothedPreviewPos = false;
            InvalidateSolverCache();
            RebuildPreviewObject();
            if (m_PreviewObject != null)
                m_PreviewObject.transform.localScale = Vector3.one * m_PreviewScale;

            HapticFeedbackHelper.TriggerRotateTick();
            int pct = Mathf.RoundToInt(m_PreviewScale * 100f);
            string scTag = pct >= 99 ? "1:1" : $"{pct}%";
            ShowTransientMessage($"Đang nhân bản {name} ({scTag}) · Lia sang chỗ mới rồi Đặt đồ", 3.2f);
            return true;
        }

        public void GetPlacedItemsSummary(List<PlacedItemSummaryInfo> outList)
        {
            if (outList == null) return;
            outList.Clear();
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                GameObject go = m_PlacedObjects[i];
                if (go == null) continue;
                FurnitureMetadata meta = go.GetComponent<FurnitureMetadata>();
                float sc = ClampScale(go.transform.localScale.x, MinScale);
                Vector3 dims = meta != null ? (meta.halfExtents * (2f * sc)) : Vector3.one * sc;
                outList.Add(new PlacedItemSummaryInfo
                {
                    Index = i,
                    ItemId = meta != null ? meta.itemId : go.name,
                    DisplayName = meta != null && !string.IsNullOrEmpty(meta.displayName) ? meta.displayName : go.name,
                    ScaleRatio = sc,
                    ScaledDimensionsMeters = dims,
                    IsSelected = go == m_SelectedPlacedObject
                });
            }
        }

        public bool SelectPlacedItemByIndex(int index)
        {
            if (index < 0 || index >= m_PlacedObjects.Count) return false;
            GameObject go = m_PlacedObjects[index];
            if (go == null) return false;
            if (m_IsViewRoomMode) SetViewRoomMode(false);
            SelectPlacedObject(go, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            m_PendingDragSelected = false;
            m_IsDraggingSelected = false;
            return true;
        }

        public bool DeletePlacedItemByIndex(int index)
        {
            if (index < 0 || index >= m_PlacedObjects.Count) return false;
            GameObject go = m_PlacedObjects[index];
            if (go == m_SelectedPlacedObject)
                DeselectPlacedItem();
            if (go != null)
            {
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
            m_PlacedObjects.RemoveAt(index);
            RebuildPlacedOBBList();
            InvalidateSolverCache();
            return true;
        }

        /// <summary>
        /// Dat lai phien AR (ARSession.Reset) va xoa cao do san cu de quet lai mat san sach se khi doi phong hoac bi troi toa do.
        /// </summary>
        public void ResetARSessionAndRescan()
        {
            if (m_IsViewRoomMode) SetViewRoomMode(false);
            DeselectPlacedItem();
            ClearAllPlaced();
            arRuler?.ClearMeasurement();
            roomModel?.CancelPendingTap();
            planeTracker?.ResetTrackedFloor();
            m_HasValidPreviewTarget = false;
            m_HasSmoothedPreviewPos = false;
            m_LastHitPlane = null;
            SetPreviewVisible(false);
            if (dimensionGizmo != null) dimensionGizmo.Hide();
            if (worldGuides != null) worldGuides.HideAll();

            ARSession session = FindAnyObjectByType<ARSession>();
            if (session != null)
                session.Reset();

            InvalidateSolverCache();
            ShowTransientMessage("Đã đặt lại AR · Lia chậm xuống sàn để quét mới", 3.5f);
        }

        private void ReGroundPlacedItemsToFloorY(float newFloorY)
        {
            if (roomModel != null && roomModel.IsRoomClosed)
                return;
            int moved = 0;
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                GameObject go = m_PlacedObjects[i];
                if (go == null) continue;
                Vector3 p = go.transform.position;
                if (Mathf.Abs(p.y - newFloorY) > 0.03f)
                {
                    go.transform.position = new Vector3(p.x, newFloorY, p.z);
                    moved++;
                }
            }
            if (moved > 0)
            {
                RebuildPlacedOBBList();
                InvalidateSolverCache();
                ShowTransientMessage($"Đã tự động hạ {moved} món xuống đúng mặt sàn thực", 3.0f);
            }
        }

        private void Update()
        {
            if (modeSwitcher == null) return;

            RebuildPlacedOBBList();

            bool isRulerTool = modeSwitcher.CurrentTool == InteractionTool.ARRuler;
            bool isRoomTool = modeSwitcher.CurrentTool == InteractionTool.RoomSetup;

            // Dong bo hien/an marker 3D cua Thuoc do AR & Phong S ngay khi chuyen che do (tranh dinh marker tren man dat do)
            if (arRuler != null)
                arRuler.SetVisualsVisible(isRulerTool);
            if (!isRoomTool && roomModel != null && roomModel.HasPendingSecondTap)
                roomModel.CancelPendingTap();

            if (isRulerTool)
            {
                if (m_IsViewRoomMode) SetViewRoomMode(false);
                SetPreviewVisible(false);
                if (dimensionGizmo != null) dimensionGizmo.Hide();
                arRuler?.UpdateLivePreviewFromScreenCenter();
                if (!BlockWorldInput)
                    HandleRulerInput();
                return;
            }

            if (isRoomTool)
            {
                if (m_IsViewRoomMode) SetViewRoomMode(false);
                SetPreviewVisible(false);
                if (dimensionGizmo != null) dimensionGizmo.Hide();
                if (!BlockWorldInput)
                    HandleRoomSetupInput();
                return;
            }

            if (!BlockWorldInput)
                HandlePlacementTouchInput();

            if (m_IsViewRoomMode)
            {
                m_HasValidPreviewTarget = false;
                SetPreviewVisible(false);
                if (dimensionGizmo != null) dimensionGizmo.Hide();
                if (worldGuides != null) worldGuides.HideAll();
                return;
            }

            if (m_SelectedPlacedObject != null)
            {
                SetPreviewVisible(false);
                UpdateSelectedPlacedWireframe();
            }
            else
            {
                UpdatePreviewFromScreenCenterOrTouch();
            }
        }

        public void ToggleDimensionGizmo()
        {
            m_ShowDimensionGizmo = !m_ShowDimensionGizmo;
            if (!m_ShowDimensionGizmo && dimensionGizmo != null)
                dimensionGizmo.Hide();
        }

        public void SelectNextFurniture()
        {
            int count = GetCatalogCount();
            if (count == 0) return;
            SelectFurnitureByIndex((m_SelectedCatalogIndex + 1) % count);
        }

        public void SelectFurnitureByIndex(int index)
        {
            int count = GetCatalogCount();
            if (count == 0) return;
            if (m_IsViewRoomMode) SetViewRoomMode(false);
            DeselectPlacedItem();
            m_SelectedCatalogIndex = Mathf.Clamp(index, 0, count - 1);
            m_PreviewScale = DefaultScale;
            m_HasSmoothedPreviewPos = false;
            InvalidateSolverCache();
            RebuildPreviewObject();
        }

        public string GetCatalogItemDisplayName(int index)
        {
            if (furniturePrefabs.Count > 0 && index >= 0 && index < furniturePrefabs.Count && furniturePrefabs[index] != null)
            {
                var meta = furniturePrefabs[index].GetComponent<FurnitureMetadata>();
                if (meta != null && !string.IsNullOrEmpty(meta.displayName))
                    return meta.displayName;
                return furniturePrefabs[index].name;
            }
            if (m_Catalog != null && m_Catalog.items.Count > 0)
                return m_Catalog.items[Mathf.Clamp(index, 0, m_Catalog.items.Count - 1)].name;
            return "Sofa 3 chỗ";
        }

        public string GetCatalogItemId(int index)
        {
            if (furniturePrefabs.Count > 0 && index >= 0 && index < furniturePrefabs.Count && furniturePrefabs[index] != null)
            {
                var meta = furniturePrefabs[index].GetComponent<FurnitureMetadata>();
                if (meta != null && !string.IsNullOrEmpty(meta.itemId))
                    return meta.itemId;
                return furniturePrefabs[index].name;
            }
            if (m_Catalog != null && m_Catalog.items.Count > 0)
                return m_Catalog.items[Mathf.Clamp(index, 0, m_Catalog.items.Count - 1)].id;
            return "sofa_3seat";
        }

        public Vector3 GetCatalogItemFullDimensions(int index)
        {
            if (furniturePrefabs.Count > 0 && index >= 0 && index < furniturePrefabs.Count && furniturePrefabs[index] != null)
            {
                var meta = furniturePrefabs[index].GetComponent<FurnitureMetadata>();
                if (meta != null)
                    return meta.halfExtents * 2f;
            }
            if (m_Catalog != null && m_Catalog.items.Count > 0)
                return m_Catalog.items[Mathf.Clamp(index, 0, m_Catalog.items.Count - 1)].real_dimensions_m.ToVector3();
            return Vector3.one;
        }

        /// <summary>
        /// Noi ket qua do khoang trong tu Thuoc do AR (ARRulerController) truc tiep vao mon noi that:
        /// chon mon (hoac giu mon hien tai), dat ty le vua khit doan vua do, xoay song song doan do
        /// va chuyen ve che do dat do de nguoi dung dat ngay.
        /// </summary>
        public void ApplyMeasuredSpanToItem(int catalogIndex, float targetScale, float alignYawDeg, float measuredSpanMeters)
        {
            int count = GetCatalogCount();
            if (count <= 0) return;

            int idx = Mathf.Clamp(catalogIndex, 0, count - 1);
            DeselectPlacedItem();
            if (idx != m_SelectedCatalogIndex)
            {
                m_SelectedCatalogIndex = idx;
                RebuildPreviewObject();
            }

            m_PreviewScale = ClampScale(targetScale, MinScale);
            m_PreviewYawDeg = Mathf.Repeat(alignYawDeg, 360f);
            if (m_PreviewObject != null)
                m_PreviewObject.transform.localScale = Vector3.one * m_PreviewScale;

            InvalidateSolverCache();
            modeSwitcher?.SetTool(InteractionTool.FurniturePlacement);

            string itemName = GetCatalogItemDisplayName(idx);
            Vector3 dims = GetCatalogItemFullDimensions(idx) * m_PreviewScale;
            int pct = Mathf.RoundToInt(m_PreviewScale * 100f);
            string msg = pct >= 99
                ? $"Đã chọn {itemName} (1:1 - {dims.x:F2}m) vừa khe {measuredSpanMeters:F2}m"
                : $"Đã khớp {itemName} {pct}% ({dims.x:F2}x{dims.y:F2}x{dims.z:F2}m) theo khe {measuredSpanMeters:F2}m";
            ShowTransientMessage(msg, 4.5f);
        }

        public string GetCatalogItemFootprintText(int index)
        {
            if (furniturePrefabs.Count > 0 && index >= 0 && index < furniturePrefabs.Count && furniturePrefabs[index] != null)
            {
                var meta = furniturePrefabs[index].GetComponent<FurnitureMetadata>();
                if (meta != null)
                    return $"{meta.halfExtents.x * 2f:F2} x {meta.halfExtents.z * 2f:F2} m";
            }
            if (m_Catalog != null && m_Catalog.items.Count > 0)
            {
                var d = m_Catalog.items[Mathf.Clamp(index, 0, m_Catalog.items.Count - 1)].real_dimensions_m;
                return $"{d.w:F2} x {d.l:F2} m";
            }
            return "1.00 x 1.00 m";
        }

        public void AdjustActiveScale(float delta)
        {
            float rawNext = ActiveScale + delta;
            float snappedNext = Mathf.Abs(rawNext - DefaultScale) < 0.04f
                ? DefaultScale
                : Mathf.Round(rawNext * 100f) / 100f;
            SetActiveScale(snappedNext, allowInvalidWhileInteracting: false);
        }

        public void ResetActiveScaleTo1To1()
        {
            SetActiveScale(DefaultScale, allowInvalidWhileInteracting: false);
        }

        public void SetActiveScale(float targetScale, bool allowInvalidWhileInteracting = false)
        {
            float clamped = ClampScale(targetScale, MinScale);

            if (m_SelectedPlacedObject != null && m_SelectedPlacedMeta != null)
            {
                float prevScale = m_SelectedPlacedObject.transform.localScale.x;
                Vector3 prevPos = m_SelectedPlacedObject.transform.position;
                Quaternion prevRot = m_SelectedPlacedObject.transform.rotation;

                m_SelectedPlacedObject.transform.localScale = Vector3.one * clamped;
                ApplyMoveToSelectedPlaced(prevPos, prevRot, forceSolve: true);

                if (!allowInvalidWhileInteracting && modeSwitcher != null && modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                {
                    m_SelectedPlacedObject.transform.localScale = Vector3.one * prevScale;
                    m_SelectedPlacedObject.transform.SetPositionAndRotation(prevPos, prevRot);
                    InvalidateSolverCache();
                    ApplyMoveToSelectedPlaced(prevPos, prevRot, forceSolve: true);
                    ShowTransientMessage("Phóng lớn gây va chạm - bấm 'Khớp khe' để chọn cỡ lớn nhất vừa khe");
                }
                else if (m_LastEval.IsValid)
                {
                    m_LastValidSelectedScale = clamped;
                }
                return;
            }

            m_PreviewScale = clamped;
            if (m_PreviewObject != null)
                m_PreviewObject.transform.localScale = Vector3.one * m_PreviewScale;
            InvalidateSolverCache();
        }

        /// <summary>
        /// Y3 (Thuat toan 3.6): Tu dong tim ty le LON NHAT s* trong [MinScale, 1.0] sao cho
        /// mon do dang chon/xem truoc vua khit khoang trong thuc te (khong va cham ao/that, khong vuot bien).
        /// </summary>
        public bool AutoFitActiveItemToSpace()
        {
            if (solver == null) return false;

            FurnitureMetadata meta;
            Vector3 targetPos;
            Quaternion rot;
            int ignoreId;
            ARPlane refPlane;

            if (m_SelectedPlacedObject != null && m_SelectedPlacedMeta != null)
            {
                meta = m_SelectedPlacedMeta;
                targetPos = m_SelectedPlacedObject.transform.position;
                rot = m_SelectedPlacedObject.transform.rotation;
                ignoreId = m_SelectedPlacedObject.GetInstanceID();
                refPlane = null;
            }
            else if (m_HasValidPreviewTarget && m_PreviewObject != null && m_PreviewMeta != null)
            {
                meta = m_PreviewMeta;
                targetPos = m_PreviewObject.transform.position;
                rot = m_PreviewObject.transform.rotation;
                ignoreId = -1;
                refPlane = m_LastHitPlane;
            }
            else
            {
                ShowTransientMessage("Hãy hướng camera vào mặt sàn trước khi bấm Khớp khe");
                return false;
            }

            float hostY = ResolveFloorElevationY(targetPos.y);
            string surfaceType = RoomPlaneTracker.GetSurfaceTypeName(refPlane);
            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(refPlane);

            Func<WorldOBB, bool> combinedRealCheck = obb =>
            {
                if (!CheckFeaturePointClearance(obb)) return false;
                if (roomModel != null && !roomModel.CheckDepthObstacleClearance(obb, arCamera, occlusionManager, out _, cameraGeometry))
                    return false;
                return true;
            };

            bool ok = solver.FindMaxValidScale(
                targetPos, rot, meta, hostY, surfaceType, boundaryPoly, m_AllObstacleOBBs,
                MinScale, MaxScale, out float bestScale, out PlacementEvaluation fitEval,
                ignoreInstanceId: ignoreId, realEnvClearCheck: combinedRealCheck);

            if (!ok)
            {
                ShowTransientMessage($"Khe quá hẹp (nhỏ hơn {Mathf.RoundToInt(MinScale * 100f)}% kích thước gốc)");
                return false;
            }

            if (m_SelectedPlacedObject != null)
            {
                m_SelectedPlacedObject.transform.localScale = Vector3.one * bestScale;
                m_LastValidSelectedScale = bestScale;
                m_LastEval = fitEval;
                InvalidateSolverCache();
            }
            else
            {
                m_PreviewScale = bestScale;
                m_PreviewObject.transform.localScale = Vector3.one * bestScale;
                m_LastEval = fitEval;
                InvalidateSolverCache();
            }

            Vector3 fullDims = meta.halfExtents * 2f;
            Vector3 fitDims = fullDims * bestScale;
            int pct = Mathf.RoundToInt(bestScale * 100f);
            if (pct >= 99)
            {
                ShowTransientMessage($"Đã đặt vừa nguyên bản 1:1 ({fitDims.x:F2}x{fitDims.y:F2}x{fitDims.z:F2}m)");
            }
            else
            {
                int savedCm = Mathf.RoundToInt((fullDims.x - fitDims.x) * 100f);
                ShowTransientMessage($"Khớp khe {pct}%: {fitDims.x:F2}x{fitDims.y:F2}x{fitDims.z:F2}m (gọn hơn {savedCm}cm)");
            }
            return true;
        }

        /// <summary>
        /// Y4: Luu toan bo cac mon noi that da dat (kem vi tri, goc xoay, ty le) vao slot JSON.
        /// </summary>
        public bool SaveLayoutToSlot(int slotIndex)
        {
            var layout = new SavedRoomLayout { slotName = $"Phương án {slotIndex}" };
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                GameObject go = m_PlacedObjects[i];
                if (go == null) continue;
                FurnitureMetadata meta = go.GetComponent<FurnitureMetadata>();
                if (meta == null) continue;

                Vector3 p = go.transform.position;
                layout.items.Add(new SavedFurnitureItem
                {
                    itemId = meta.itemId,
                    px = p.x,
                    py = p.y,
                    pz = p.z,
                    yawDeg = go.transform.eulerAngles.y,
                    uniformScale = ClampScale(go.transform.localScale.x, MinScale)
                });
            }

            byte[] snapshotJpeg = CaptureRoomSnapshotJpeg();
            bool saved = RoomLayoutStorage.SaveSlot(slotIndex, layout, snapshotJpeg);
            if (saved)
            {
                m_LayoutStorageVersion++;
                HapticFeedbackHelper.TriggerPlaceImpact();
            }
            ShowTransientMessage(saved
                ? $"Đã lưu Phương án {slotIndex} ({layout.items.Count} món)"
                : $"Lỗi khi lưu Phương án {slotIndex}");
            return saved;
        }

        private byte[] CaptureRoomSnapshotJpeg()
        {
            if (arCamera == null) return null;
            RenderTexture prevRt = arCamera.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture rt = null;
            Texture2D tex = null;
            try
            {
                const int w = 320;
                const int h = 200;
                rt = RenderTexture.GetTemporary(w, h, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                arCamera.targetTexture = rt;
                arCamera.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex.EncodeToJPG(82);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                arCamera.targetTexture = prevRt;
                RenderTexture.active = prevActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (tex != null) Destroy(tex);
            }
        }

        /// <summary>
        /// Y4: Tai lai toan bo phuong an bo tri phong tu slot JSON.
        /// </summary>
        public bool LoadLayoutFromSlot(int slotIndex)
        {
            SavedRoomLayout layout = RoomLayoutStorage.LoadSlot(slotIndex);
            if (layout == null || layout.items == null || layout.items.Count == 0)
            {
                ShowTransientMessage($"Chưa có dữ liệu ở Phương án {slotIndex}");
                return false;
            }

            ClearAllPlaced();
            int prevCatIdx = m_SelectedCatalogIndex;
            float floorY = ResolveFloorElevationY(0f);
            int restored = 0;

            for (int i = 0; i < layout.items.Count; i++)
            {
                SavedFurnitureItem rec = layout.items[i];
                int prefabIdx = FindCatalogIndexById(rec.itemId);
                if (prefabIdx < 0) continue;

                m_SelectedCatalogIndex = prefabIdx;
                float y = HasFloorDetected ? floorY : rec.py;
                Vector3 pos = new Vector3(rec.px, y, rec.pz);
                Quaternion rot = Quaternion.Euler(0f, rec.yawDeg, 0f);
                float sc = ClampScale(rec.uniformScale, MinScale);

                GameObject placed = InstantiateCurrentFurniture(pos, rot, sc, isPreview: false);
                AttachARAnchor(placed, planeTracker != null ? planeTracker.PrimaryFloorPlane : null, new Pose(pos, rot));
                m_PlacedObjects.Add(placed);
                restored++;
            }

            m_SelectedCatalogIndex = prevCatIdx;
            RebuildPreviewObject();
            RebuildPlacedOBBList();
            InvalidateSolverCache();
            ShowTransientMessage($"Đã nạp Phương án {slotIndex} ({restored} món)");
            return restored > 0;
        }

        public bool HasSavedLayoutSlot(int slotIndex) => RoomLayoutStorage.HasSavedSlot(slotIndex);
        public LayoutSlotSummary GetLayoutSlotSummary(int slotIndex) => RoomLayoutStorage.GetSlotSummary(slotIndex);
        public Texture2D LoadLayoutSlotThumbnail(int slotIndex) => RoomLayoutStorage.LoadSlotThumbnail(slotIndex);

        public bool DeleteLayoutSlot(int slotIndex)
        {
            bool ok = RoomLayoutStorage.DeleteSlot(slotIndex);
            if (ok)
            {
                m_LayoutStorageVersion++;
                HapticFeedbackHelper.TriggerRotateTick();
                ShowTransientMessage($"Đã xóa Phương án {slotIndex}");
            }
            return ok;
        }

        public void ToggleAngleSnap()
        {
            m_AngleSnapEnabled = !m_AngleSnapEnabled;
        }

        public void RotateActiveItem(float deltaDegrees)
        {
            if (m_SelectedPlacedObject != null && m_SelectedPlacedMeta != null)
            {
                float curYaw = m_SelectedPlacedObject.transform.eulerAngles.y;
                float nextYaw = Mathf.Repeat(curYaw + deltaDegrees, 360f);
                if (m_AngleSnapEnabled && Mathf.Abs(deltaDegrees) >= 10f)
                {
                    nextYaw = Mathf.Round(nextYaw / 15f) * 15f;
                    HapticFeedbackHelper.TriggerRotateTick();
                }

                ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, Quaternion.Euler(0f, nextYaw, 0f), forceSolve: true);
                return;
            }

            m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg + deltaDegrees, 360f);
            if (m_AngleSnapEnabled && Mathf.Abs(deltaDegrees) >= 10f)
            {
                m_PreviewYawDeg = Mathf.Round(m_PreviewYawDeg / 15f) * 15f;
                HapticFeedbackHelper.TriggerRotateTick();
            }
            InvalidateSolverCache();
        }

        public void RotatePreview(float deltaDegrees) => RotateActiveItem(deltaDegrees);

        public void DeselectPlacedItem()
        {
            m_SelectedPlacedObject = null;
            m_SelectedPlacedMeta = null;
            m_PendingDragSelected = false;
            m_IsDraggingSelected = false;
            InvalidateSolverCache();
        }

        public bool DeleteSelectedPlacedItem()
        {
            if (m_SelectedPlacedObject == null) return false;
            m_PlacedObjects.Remove(m_SelectedPlacedObject);
            Destroy(m_SelectedPlacedObject);
            DeselectPlacedItem();
            RebuildPlacedOBBList();
            return true;
        }

        public bool ConfirmCurrentPlacement()
        {
            if (m_SelectedPlacedObject != null)
            {
                DeselectPlacedItem();
                return true;
            }

            if (Time.realtimeSinceStartup - m_LastConfirmTime < ConfirmCooldownSec)
                return false;

            if (!m_HasValidPreviewTarget || m_PreviewObject == null || m_PreviewMeta == null || solver == null)
                return false;

            // Kiem dinh lai tuoi truc tiep ngay tai thoi diem bam Dat do (tranh dung ket qua cache cu)
            RebuildPlacedOBBList();
            ExperimentMode mode = modeSwitcher != null ? modeSwitcher.CurrentMode : ExperimentMode.ProposedC;
            float hostY = ResolveFloorElevationY(m_PreviewObject.transform.position.y);
            string surfaceType = RoomPlaneTracker.GetSurfaceTypeName(m_LastHitPlane);
            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(m_LastHitPlane);
            Vector3 freshBase = new Vector3(m_PreviewObject.transform.position.x, hostY, m_PreviewObject.transform.position.z);
            Quaternion freshRot = Quaternion.Euler(0f, m_PreviewYawDeg, 0f);
            WorldOBB freshObb = OBBTransformHelper.FromPoseScaled(
                freshBase, freshRot, m_PreviewMeta.localCenter, m_PreviewMeta.halfExtents, m_PreviewScale);
            bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(freshObb, arCamera, occlusionManager, out _, cameraGeometry);

            PlacementEvaluation freshEval = solver.EvaluatePlacement(
                mode, freshBase, freshRot, m_PreviewMeta, hostY, surfaceType,
                boundaryPoly, m_AllObstacleOBBs, ignoreInstanceId: -1, depthClear: depthClear,
                uniformScale: m_PreviewScale, realEnvClearCheck: m_FeaturePointClearCheck);
            m_LastEval = freshEval;

            if (mode != ExperimentMode.BaselineA && !freshEval.IsValid)
            {
                HapticFeedbackHelper.TriggerCollisionWarning();
                if (metricsLogger != null) metricsLogger.RecordBlockedAttempt();
                return false;
            }

            m_LastConfirmTime = Time.realtimeSinceStartup;
            Vector3 finalPos = freshEval.SuggestedPosition;
            Quaternion finalRot = freshEval.FinalRotation;

            GameObject placed = InstantiateCurrentFurniture(finalPos, finalRot, m_PreviewScale, isPreview: false);
            AttachARAnchor(placed, m_LastHitPlane, new Pose(finalPos, finalRot));
            SpringDropBounce.Play(placed, m_PreviewScale);
            HapticFeedbackHelper.TriggerPlaceImpact();

            m_PlacedObjects.Add(placed);
            RebuildPlacedOBBList();
            InvalidateSolverCache();

            if (metricsLogger != null)
            {
                metricsLogger.RecordConfirmedPlacement(
                    freshEval.HasVirtualCollision,
                    freshEval.HasRealObstacleCollision,
                    freshEval.IsOutOfBounds,
                    freshEval.WasAutoSnapped);
            }
            return true;
        }

        public void UndoLastPlaced()
        {
            if (m_PlacedObjects.Count == 0) return;
            int last = m_PlacedObjects.Count - 1;
            if (m_PlacedObjects[last] == m_SelectedPlacedObject)
                DeselectPlacedItem();
            if (m_PlacedObjects[last] != null)
                Destroy(m_PlacedObjects[last]);
            m_PlacedObjects.RemoveAt(last);
            RebuildPlacedOBBList();
            InvalidateSolverCache();
        }

        public void ClearAllPlaced()
        {
            DeselectPlacedItem();
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                if (m_PlacedObjects[i] != null)
                    Destroy(m_PlacedObjects[i]);
            }
            m_PlacedObjects.Clear();
            RebuildPlacedOBBList();
            InvalidateSolverCache();
        }

        public static string GetTrackingGuidanceText()
        {
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    return "Thiết bị không hỗ trợ ARCore / ARKit";
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    return "Cần cài Google Play Services for AR";
                case ARSessionState.CheckingAvailability:
                case ARSessionState.Ready:
                case ARSessionState.SessionInitializing:
                    return "Đang khởi tạo AR... Hướng camera xuống sàn trống và lia chậm";
                case ARSessionState.SessionTracking:
                    break;
                default:
                    return "Đang chờ AR Session khởi động...";
            }

            switch (ARSession.notTrackingReason)
            {
                case NotTrackingReason.InsufficientLight:
                    return "Ánh sáng yếu - hãy bật thêm đèn";
                case NotTrackingReason.InsufficientFeatures:
                    return "Mặt sàn ít chi tiết - lia camera rộng ra xung quanh";
                case NotTrackingReason.ExcessiveMotion:
                    return "Di chuyển quá nhanh - hãy giữ điện thoại chậm lại";
                case NotTrackingReason.Initializing:
                case NotTrackingReason.Relocalizing:
                    return "Đang định vị lại không gian phòng...";
                default:
                    return "";
            }
        }

        private void ShowTransientMessage(string msg, float durationSeconds = 4.0f)
        {
            m_TransientStatusMessage = msg;
            m_TransientMessageUntilTime = Time.realtimeSinceStartup + durationSeconds;
        }

        private int FindCatalogIndexById(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return -1;
            for (int i = 0; i < furniturePrefabs.Count; i++)
            {
                if (furniturePrefabs[i] == null) continue;
                var m = furniturePrefabs[i].GetComponent<FurnitureMetadata>();
                if (m != null && string.Equals(m.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            if (m_Catalog != null && m_Catalog.items != null)
            {
                for (int i = 0; i < m_Catalog.items.Count; i++)
                {
                    if (string.Equals(m_Catalog.items[i].id, itemId, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Kiem tra tia chieu du phong xuong mat phang toan hoc co an toan khong:
        /// chan tia ngang/ngang mat (dir.y > -0.18) va gioi han khoang cach <= 4.0m de do vat KHONG bay xuyen tuong ra ngoai phong.
        /// </summary>
        public static bool IsSafeMathFloorRay(Vector3 rayDir, float hitDistance, float maxFallbackDist = 4.0f)
        {
            return rayDir.y <= -0.18f && hitDistance >= 0.40f && hitDistance <= maxFallbackDist;
        }

        /// <summary>
        /// Khoang cach xem truoc toi thieu ty le theo kich thuoc mon do de tranh do lon xuat hien sat mat tran man hinh.
        /// </summary>
        public static float ComputeMinPreviewDistance(Vector3 halfExtents, float uniformScale)
        {
            float maxHorizHalf = Mathf.Max(halfExtents.x, halfExtents.z) * Mathf.Clamp(uniformScale, 0.25f, 1.0f);
            return Mathf.Clamp(maxHorizHalf * 1.15f + 0.42f, 0.85f, 1.55f);
        }

        private bool TryRaycastRealFloor(Vector2 screenPos, out Vector3 floorPos, out ARPlane floorPlane)
        {
            floorPos = Vector3.zero;
            floorPlane = null;

            float refFloorY = ResolveFloorElevationY(0f);
            bool hasCam = arCamera != null;
            float camY = hasCam ? arCamera.transform.position.y : 0f;

            // Tang 1 (uu tien cao nhat): Da giac mat phang ARPlane da xac nhan (PlaneWithinPolygon)
            if (raycastManager != null && raycastManager.Raycast(screenPos, m_Hits, TrackableType.PlaneWithinPolygon))
            {
                for (int i = 0; i < m_Hits.Count; i++)
                {
                    if (m_Hits[i].distance > 6.0f) continue;
                    ARPlane hitPlane = m_Hits[i].trackable as ARPlane;
                    if (hitPlane == null) continue;
                    if (planeTracker == null || planeTracker.IsFloorPlane(hitPlane))
                    {
                        floorPlane = hitPlane;
                        Vector3 p = m_Hits[i].pose.position;
                        float y = (roomModel != null && roomModel.IsRoomClosed)
                            ? roomModel.MedianFloorY
                            : (planeTracker != null && planeTracker.HasAnyFloor ? planeTracker.FloorY : p.y);
                        floorPos = new Vector3(p.x, y, p.z);
                        return true;
                    }
                }
            }

            // Tang 2 (bat san nhanh tren nen gach trang bong / khong LiDAR): PlaneWithinBounds | PlaneEstimated
            if (raycastManager != null && raycastManager.Raycast(screenPos, m_Hits, TrackableType.PlaneWithinBounds | TrackableType.PlaneEstimated))
            {
                for (int i = 0; i < m_Hits.Count; i++)
                {
                    if (m_Hits[i].distance < 0.40f || m_Hits[i].distance > 4.8f) continue;
                    Pose hp = m_Hits[i].pose;
                    if (hp.up.y < 0.85f) continue;

                    ARPlane hitPlane = m_Hits[i].trackable as ARPlane;
                    if (hitPlane != null && planeTracker != null && !planeTracker.IsFloorPlane(hitPlane))
                        continue;

                    if (hasCam && !RoomPlaneTracker.IsLikelyFloorHeight(camY, hp.position.y, 0.55f, 2.50f))
                        continue;

                    if (planeTracker != null && planeTracker.HasAnyFloor && !RoomPlaneTracker.IsElevationOnFloor(hp.position.y, planeTracker.FloorY, 0.22f))
                        continue;

                    if (planeTracker != null && !planeTracker.HasFloorPlane)
                        planeTracker.RegisterEstimatedFloorElevation(hp.position.y);

                    floorPlane = hitPlane ?? (planeTracker != null ? planeTracker.PrimaryFloorPlane : null);
                    float y = ResolveFloorElevationY(hp.position.y);
                    floorPos = new Vector3(hp.position.x, y, hp.position.z);
                    return true;
                }
            }

            // Tang 3 (du phong muot khi lia qua khoang gach trang giua 2 vung da quet): mat phang toan hoc co gioi han goc & khoang cach
            bool hasKnownFloor = (planeTracker != null && planeTracker.HasAnyFloor)
                || (roomModel != null && roomModel.IsRoomClosed);
            if (hasKnownFloor && hasCam)
            {
                Ray ray = arCamera.ScreenPointToRay(screenPos);
                Plane mathFloor = new Plane(Vector3.up, new Vector3(0f, refFloorY, 0f));
                if (mathFloor.Raycast(ray, out float enter) && IsSafeMathFloorRay(ray.direction, enter, 4.0f))
                {
                    Vector3 projected = ray.GetPoint(enter);
                    floorPos = new Vector3(projected.x, refFloorY, projected.z);
                    floorPlane = planeTracker != null ? planeTracker.PrimaryFloorPlane : null;
                    return true;
                }
            }

            return false;
        }

        private float ResolveFloorElevationY(float fallbackY)
        {
            if (roomModel != null && roomModel.IsRoomClosed)
                return roomModel.MedianFloorY;
            if (planeTracker != null && planeTracker.HasAnyFloor)
                return planeTracker.FloorY;
            return fallbackY;
        }

        private bool CheckFeaturePointClearance(WorldOBB obb)
        {
            if (planeTracker != null && planeTracker.HasRealFeaturePointObstacle(obb, out _))
                return false;
            if (lidarMeshProvider != null && lidarMeshProvider.HasLiDARMeshObstacle(obb, out _))
                return false;
            return true;
        }

        private void HandleRulerInput()
        {
            if (arRuler == null) return;
            if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                Touch touch = Input.GetTouch(0);
                if (!IsTouchInHudArea(touch.position) && !IsPointerOverUI(touch.fingerId))
                    arRuler.TryPickScreenPoint(touch.position);
            }
#if UNITY_EDITOR
            else if (Input.GetMouseButtonDown(0))
            {
                Vector2 mPos = Input.mousePosition;
                if (!IsTouchInHudArea(mPos) && !IsPointerOverUI(-1))
                    arRuler.TryPickScreenPoint(mPos);
            }
#endif
        }

        private void HandleRoomSetupInput()
        {
            if (roomModel == null || raycastManager == null) return;
            bool tapped = false;
            Vector2 tapPos = Vector2.zero;

            if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                Touch touch = Input.GetTouch(0);
                if (!IsTouchInHudArea(touch.position) && !IsPointerOverUI(touch.fingerId))
                {
                    tapped = true;
                    tapPos = touch.position;
                }
            }
#if UNITY_EDITOR
            else if (Input.GetMouseButtonDown(0))
            {
                Vector2 mPos = Input.mousePosition;
                if (!IsTouchInHudArea(mPos) && !IsPointerOverUI(-1))
                {
                    tapped = true;
                    tapPos = mPos;
                }
            }
#endif
            if (!tapped) return;

            if (TryRaycastRealFloor(tapPos, out Vector3 pt, out _))
            {
                switch (modeSwitcher.CurrentRoomStep)
                {
                    case RoomSetupStep.RoomCorners:
                        roomModel.AddRoomCorner(pt);
                        break;
                    case RoomSetupStep.ForbiddenZone:
                        roomModel.AddForbiddenZoneTap(pt);
                        break;
                    case RoomSetupStep.WalkwayLane:
                        roomModel.AddWalkwayTap(pt);
                        break;
                }
            }
        }

        private void HandlePlacementTouchInput()
        {
            // Cu chi 2 ngon: tu dong tach y dinh giua Chum/Tach chinh co [1/3..1:1] va Xoay quanh truc Y (khong chay trong che do Xem phong)
            if (!m_IsViewRoomMode && Input.touchCount == 2)
            {
                Touch t0 = Input.GetTouch(0);
                Touch t1 = Input.GetTouch(1);

                if (IsTouchInHudArea(t0.position) || IsTouchInHudArea(t1.position))
                    return;

                float currDist = Vector2.Distance(t0.position, t1.position);

                if (!m_TwoFingerActive || t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began)
                {
                    m_TwoFingerActive = true;
                    m_TwoFingerMode = TwoFingerGestureMode.Undecided;
                    m_TwoFingerStartDist = Mathf.Max(20f, currDist);
                    m_TwoFingerStartScale = ActiveScale;
                    m_TwoFingerAccumAngleDeg = 0f;
                    m_IsDraggingSelected = false;
                    return;
                }

                Vector2 prev0 = t0.position - t0.deltaPosition;
                Vector2 prev1 = t1.position - t1.deltaPosition;
                float prevAngle = Mathf.Atan2(prev1.y - prev0.y, prev1.x - prev0.x) * Mathf.Rad2Deg;
                float currAngle = Mathf.Atan2(t1.position.y - t0.position.y, t1.position.x - t0.position.x) * Mathf.Rad2Deg;
                float deltaAngle = Mathf.DeltaAngle(prevAngle, currAngle);
                m_TwoFingerAccumAngleDeg += deltaAngle;

                if (m_TwoFingerMode == TwoFingerGestureMode.Undecided)
                {
                    float distRatio = Mathf.Abs(currDist - m_TwoFingerStartDist) / Mathf.Max(20f, m_TwoFingerStartDist);
                    m_TwoFingerMode = ClassifyTwoFingerGesture(distRatio, Mathf.Abs(m_TwoFingerAccumAngleDeg));
                }

                if (m_TwoFingerMode == TwoFingerGestureMode.PinchScale)
                {
                    float scaleFactor = currDist / Mathf.Max(20f, m_TwoFingerStartDist);
                    float nextScale = ClampScale(m_TwoFingerStartScale * scaleFactor, MinScale);
                    SetActiveScale(nextScale, allowInvalidWhileInteracting: true);
                }
                else if (m_TwoFingerMode == TwoFingerGestureMode.RotateYaw)
                {
                    float activeYaw;
                    if (m_SelectedPlacedObject != null)
                    {
                        activeYaw = Mathf.Repeat(m_SelectedPlacedObject.transform.eulerAngles.y - deltaAngle, 360f);
                        ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, Quaternion.Euler(0f, activeYaw, 0f), forceSolve: false);
                    }
                    else
                    {
                        m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg - deltaAngle, 360f);
                        activeYaw = m_PreviewYawDeg;
                    }

                    int bucket = Mathf.FloorToInt(activeYaw / 15f);
                    if (m_LastRotateBucket != int.MinValue && bucket != m_LastRotateBucket)
                        HapticFeedbackHelper.TriggerRotateTick();
                    m_LastRotateBucket = bucket;
                }
                return;
            }

            // Vua ket thuc cu chi 2 ngon -> chot kiem tra rang buoc cung cho mon dang chon
            if (m_TwoFingerActive)
            {
                m_TwoFingerActive = false;
                m_TwoFingerMode = TwoFingerGestureMode.Undecided;
                m_LastRotateBucket = int.MinValue;
                if (m_SelectedPlacedObject != null)
                {
                    ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                    if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                    {
                        m_SelectedPlacedObject.transform.localScale = Vector3.one * m_LastValidSelectedScale;
                        m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
                        InvalidateSolverCache();
                        ApplyMoveToSelectedPlaced(m_LastValidSelectedPos, m_LastValidSelectedRot, forceSolve: true);
                    }
                }
            }

            if (Input.touchCount != 1)
            {
#if UNITY_EDITOR
                HandleEditorMouseAndKeyboardInput();
#endif
                return;
            }

            Touch touch = Input.GetTouch(0);
            if (IsTouchInHudArea(touch.position) || IsPointerOverUI(touch.fingerId))
                return;

            if (touch.phase == TouchPhase.Began)
            {
                if (arCamera != null && Physics.Raycast(arCamera.ScreenPointToRay(touch.position), out RaycastHit physHit, 20f))
                {
                    GameObject hitRoot = FindPlacedRoot(physHit.collider.transform);
                    if (hitRoot != null)
                    {
                        SelectPlacedObject(hitRoot, touch.position);
                        return;
                    }
                }

                if (m_SelectedPlacedObject != null)
                    DeselectPlacedItem();
            }
            else if (touch.phase == TouchPhase.Moved && m_SelectedPlacedObject != null && (m_PendingDragSelected || m_IsDraggingSelected))
            {
                if (!m_IsDraggingSelected)
                {
                    if (Vector2.Distance(touch.position, m_DragStartScreenPos) < DragDeadzonePx)
                        return;
                    m_IsDraggingSelected = true;
                }
                if (TryRaycastRealFloor(touch.position, out Vector3 floorHit, out _))
                {
                    Vector3 targetPos = floorHit - m_DragOffsetXZ;
                    ApplyMoveToSelectedPlaced(targetPos, m_SelectedPlacedObject.transform.rotation, forceSolve: false);
                }
            }
            else if ((touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) && m_SelectedPlacedObject != null && (m_PendingDragSelected || m_IsDraggingSelected))
            {
                bool wasDragging = m_IsDraggingSelected;
                m_PendingDragSelected = false;
                m_IsDraggingSelected = false;
                if (wasDragging)
                {
                    ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                    if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                    {
                        m_SelectedPlacedObject.transform.localScale = Vector3.one * m_LastValidSelectedScale;
                        m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
                    }
                }
            }
        }

        private void SelectPlacedObject(GameObject hitRoot, Vector2 screenPos)
        {
            if (m_IsViewRoomMode) SetViewRoomMode(false);
            m_SelectedPlacedObject = hitRoot;
            m_SelectedPlacedMeta = hitRoot.GetComponent<FurnitureMetadata>();
            m_LastValidSelectedPos = hitRoot.transform.position;
            m_LastValidSelectedRot = hitRoot.transform.rotation;
            m_LastValidSelectedScale = ClampScale(hitRoot.transform.localScale.x, MinScale);
            m_DragStartScreenPos = screenPos;
            m_PendingDragSelected = true;
            m_IsDraggingSelected = false;

            if (TryRaycastRealFloor(screenPos, out Vector3 h0, out _))
                m_DragOffsetXZ = new Vector3(h0.x - hitRoot.transform.position.x, 0f, h0.z - hitRoot.transform.position.z);
            else
                m_DragOffsetXZ = Vector3.zero;
        }

        private void ApplyMoveToSelectedPlaced(Vector3 targetPos, Quaternion targetRot, bool forceSolve)
        {
            if (m_SelectedPlacedObject == null || m_SelectedPlacedMeta == null || solver == null) return;

            float hostY = ResolveFloorElevationY(targetPos.y);
            float scale = ClampScale(m_SelectedPlacedObject.transform.localScale.x, MinScale);
            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(null);
            int id = m_SelectedPlacedObject.GetInstanceID();

            bool shouldSolve = forceSolve
                || modeSwitcher.CurrentMode != ExperimentMode.ProposedC
                || (targetPos - m_LastSolvedInputPos).sqrMagnitude >= ReSolveMoveThresholdSq
                || Mathf.Abs(Mathf.DeltaAngle(targetRot.eulerAngles.y, m_LastSolvedYaw)) > 0.5f
                || Mathf.Abs(scale - m_LastSolvedScale) > 0.005f
                || modeSwitcher.CurrentMode != m_LastSolvedMode
                || m_LastSolvedItemKey != id;

            if (shouldSolve)
            {
                Vector3 basePos = new Vector3(targetPos.x, hostY, targetPos.z);
                WorldOBB testObb = OBBTransformHelper.FromPoseScaled(
                    basePos, targetRot, m_SelectedPlacedMeta.localCenter, m_SelectedPlacedMeta.halfExtents, scale);
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _, cameraGeometry);

                m_LastEval = solver.EvaluatePlacement(
                    modeSwitcher.CurrentMode,
                    basePos,
                    targetRot,
                    m_SelectedPlacedMeta,
                    hostY,
                    "HorizontalUp",
                    boundaryPoly,
                    m_AllObstacleOBBs,
                    ignoreInstanceId: id,
                    depthClear: depthClear,
                    uniformScale: scale,
                    realEnvClearCheck: m_FeaturePointClearCheck);

                if (m_LastEval.IsValid && m_LastEval.WasAutoSnapped && roomModel != null)
                {
                    WorldOBB snappedObb = OBBTransformHelper.FromPoseScaled(
                        m_LastEval.SuggestedPosition, m_LastEval.FinalRotation,
                        m_SelectedPlacedMeta.localCenter, m_SelectedPlacedMeta.halfExtents, scale);
                    if (!roomModel.CheckDepthObstacleClearance(snappedObb, arCamera, occlusionManager, out _, cameraGeometry))
                    {
                        m_LastEval.IsValid = false;
                        m_LastEval.HasCollision = true;
                        m_LastEval.HasRealObstacleCollision = true;
                        m_LastEval.SuggestedPosition = basePos;
                        m_LastEval.FinalRotation = targetRot;
                    }
                }

                m_LastSolvedInputPos = targetPos;
                m_LastSolvedYaw = targetRot.eulerAngles.y;
                m_LastSolvedScale = scale;
                m_LastSolvedMode = modeSwitcher.CurrentMode;
                m_LastSolvedItemKey = id;

                if (metricsLogger != null)
                    metricsLogger.RecordSolverStep(m_LastEval.SolveTimeMs);
            }

            m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastEval.SuggestedPosition, m_LastEval.FinalRotation);
            if (m_LastEval.IsValid)
            {
                m_LastValidSelectedPos = m_LastEval.SuggestedPosition;
                m_LastValidSelectedRot = m_LastEval.FinalRotation;
                m_LastValidSelectedScale = scale;
            }
        }

        private void UpdateSelectedPlacedWireframe()
        {
            if (m_SelectedPlacedObject == null || m_SelectedPlacedMeta == null) return;
            WorldOBB obb = OBBTransformHelper.FromTransform(m_SelectedPlacedObject.transform, m_SelectedPlacedMeta);
            bool blocked = !m_LastEval.IsValid && modeSwitcher.CurrentMode != ExperimentMode.BaselineA;
            Color col = blocked ? invalidBoxColor : selectedBoxColor;
            DrawOBBWireframe(obb, col);
            // An FloorTargetReticle khi FloorProtractorRing da hien de khong bi 2 vong tron chong len nhau
            if (m_FloorReticle != null) m_FloorReticle.enabled = false;
            if (worldGuides != null)
            {
                float floorY = ResolveFloorElevationY(m_SelectedPlacedObject.transform.position.y);
                worldGuides.UpdateGuides(m_SelectedPlacedObject, obb, floorY, true, col, m_LastEval, blocked);
            }
            DispatchStateEdgeHaptics(m_LastEval.WasWallSnapped && m_LastEval.IsValid, blocked);
            if (dimensionGizmo != null)
            {
                bool showDim = m_ShowDimensionGizmo || m_TwoFingerMode == TwoFingerGestureMode.PinchScale;
                if (showDim) dimensionGizmo.UpdateForOBB(obb);
                else dimensionGizmo.Hide();
            }
        }

#if UNITY_EDITOR
        private void HandleEditorMouseAndKeyboardInput()
        {
            float rotStep = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 1f : 15f;
            if (Input.GetKeyDown(KeyCode.Q)) RotateActiveItem(-rotStep);
            if (Input.GetKeyDown(KeyCode.E)) RotateActiveItem(rotStep);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) AdjustActiveScale(0.10f);
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) AdjustActiveScale(-0.10f);
            if (Input.GetKeyDown(KeyCode.R)) ResetActiveScaleTo1To1();
            if (Input.GetKeyDown(KeyCode.F)) AutoFitActiveItemToSpace();
            if (Input.GetKeyDown(KeyCode.Space)) ConfirmCurrentPlacement();
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
            {
                if (m_SelectedPlacedObject != null) DeleteSelectedPlacedItem();
                else UndoLastPlaced();
            }

            Vector2 mPos = Input.mousePosition;
            if (IsTouchInHudArea(mPos) || IsPointerOverUI(-1))
                return;

            if (Input.GetMouseButtonDown(0))
            {
                if (arCamera != null && Physics.Raycast(arCamera.ScreenPointToRay(mPos), out RaycastHit physHit, 20f))
                {
                    GameObject hitRoot = FindPlacedRoot(physHit.collider.transform);
                    if (hitRoot != null)
                    {
                        SelectPlacedObject(hitRoot, mPos);
                        return;
                    }
                }

                if (m_SelectedPlacedObject != null)
                    DeselectPlacedItem();
            }
            else if (Input.GetMouseButton(0) && m_SelectedPlacedObject != null && (m_PendingDragSelected || m_IsDraggingSelected))
            {
                if (!m_IsDraggingSelected)
                {
                    if (Vector2.Distance(mPos, m_DragStartScreenPos) < DragDeadzonePx)
                        return;
                    m_IsDraggingSelected = true;
                }
                if (TryRaycastRealFloor(mPos, out Vector3 floorHit, out _))
                {
                    Vector3 targetPos = floorHit - m_DragOffsetXZ;
                    ApplyMoveToSelectedPlaced(targetPos, m_SelectedPlacedObject.transform.rotation, forceSolve: false);
                }
            }
            else if (Input.GetMouseButtonUp(0) && m_SelectedPlacedObject != null && (m_PendingDragSelected || m_IsDraggingSelected))
            {
                bool wasDragging = m_IsDraggingSelected;
                m_PendingDragSelected = false;
                m_IsDraggingSelected = false;
                if (wasDragging)
                {
                    ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                    if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                    {
                        m_SelectedPlacedObject.transform.localScale = Vector3.one * m_LastValidSelectedScale;
                        m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
                    }
                }
            }
        }
#endif

        private void UpdatePreviewFromScreenCenterOrTouch()
        {
            if (raycastManager == null || solver == null || m_PreviewObject == null || m_PreviewMeta == null)
                return;

            Vector2 sampleScreenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (!BlockWorldInput && Input.touchCount == 1)
            {
                Touch t = Input.GetTouch(0);
                if (!IsTouchInHudArea(t.position) && !IsPointerOverUI(t.fingerId))
                    sampleScreenPos = t.position;
            }

            if (!TryRaycastRealFloor(sampleScreenPos, out Vector3 inputPos, out ARPlane floorPlane))
            {
                m_HasValidPreviewTarget = false;
                m_HasSmoothedPreviewPos = false;
                SetPreviewVisible(false);
                if (dimensionGizmo != null) dimensionGizmo.Hide();
                if (worldGuides != null) worldGuides.HideAll();
                return;
            }

            // Giu khoang cach xem truoc thoai mai khi nguoi dung chĩa camera qua sat chan (khong de do lon choan kin man hinh)
            if (arCamera != null && Input.touchCount == 0)
            {
                Vector3 camPos = arCamera.transform.position;
                Vector2 camXZ = new Vector2(camPos.x, camPos.z);
                Vector2 hitXZ = new Vector2(inputPos.x, inputPos.z);
                Vector2 deltaXZ = hitXZ - camXZ;
                float distXZ = deltaXZ.magnitude;
                float minDist = ComputeMinPreviewDistance(m_PreviewMeta.halfExtents, m_PreviewScale);
                if (distXZ < minDist)
                {
                    Vector2 pushDir;
                    if (distXZ > 0.05f)
                    {
                        pushDir = deltaXZ / distXZ;
                    }
                    else
                    {
                        Vector3 fwd = arCamera.transform.forward;
                        pushDir = new Vector2(fwd.x, fwd.z);
                        pushDir = pushDir.sqrMagnitude > 1e-4f ? pushDir.normalized : Vector2.up;
                    }
                    Vector2 clampedXZ = camXZ + pushDir * minDist;
                    inputPos = new Vector3(clampedXZ.x, inputPos.y, clampedXZ.y);
                }
            }

            m_LastHitPlane = floorPlane;
            float hostY = ResolveFloorElevationY(inputPos.y);
            string surfaceType = RoomPlaneTracker.GetSurfaceTypeName(m_LastHitPlane);
            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(m_LastHitPlane);

            Quaternion rot = Quaternion.Euler(0f, m_PreviewYawDeg, 0f);
            Vector3 floorAnchorPos = new Vector3(inputPos.x, hostY, inputPos.z);

            bool needSolve = modeSwitcher.CurrentMode != ExperimentMode.ProposedC
                || (floorAnchorPos - m_LastSolvedInputPos).sqrMagnitude >= ReSolveMoveThresholdSq
                || Mathf.Abs(Mathf.DeltaAngle(m_PreviewYawDeg, m_LastSolvedYaw)) > 0.5f
                || Mathf.Abs(m_PreviewScale - m_LastSolvedScale) > 0.005f
                || modeSwitcher.CurrentMode != m_LastSolvedMode
                || m_LastSolvedItemKey != -1
                || !m_HasValidPreviewTarget;

            if (needSolve)
            {
                WorldOBB testObb = OBBTransformHelper.FromPoseScaled(
                    floorAnchorPos, rot, m_PreviewMeta.localCenter, m_PreviewMeta.halfExtents, m_PreviewScale);
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _, cameraGeometry);

                m_LastEval = solver.EvaluatePlacement(
                    modeSwitcher.CurrentMode,
                    floorAnchorPos,
                    rot,
                    m_PreviewMeta,
                    hostY,
                    surfaceType,
                    boundaryPoly,
                    m_AllObstacleOBBs,
                    ignoreInstanceId: -1,
                    depthClear: depthClear,
                    uniformScale: m_PreviewScale,
                    realEnvClearCheck: m_FeaturePointClearCheck);

                if (m_LastEval.IsValid && m_LastEval.WasAutoSnapped && roomModel != null)
                {
                    WorldOBB snappedObb = OBBTransformHelper.FromPoseScaled(
                        m_LastEval.SuggestedPosition, m_LastEval.FinalRotation,
                        m_PreviewMeta.localCenter, m_PreviewMeta.halfExtents, m_PreviewScale);
                    if (!roomModel.CheckDepthObstacleClearance(snappedObb, arCamera, occlusionManager, out _, cameraGeometry))
                    {
                        m_LastEval.IsValid = false;
                        m_LastEval.HasCollision = true;
                        m_LastEval.HasRealObstacleCollision = true;
                        m_LastEval.SuggestedPosition = floorAnchorPos;
                        m_LastEval.FinalRotation = rot;
                    }
                }

                m_LastSolvedInputPos = floorAnchorPos;
                m_LastSolvedYaw = m_PreviewYawDeg;
                m_LastSolvedScale = m_PreviewScale;
                m_LastSolvedMode = modeSwitcher.CurrentMode;
                m_LastSolvedItemKey = -1;

                if (metricsLogger != null)
                    metricsLogger.RecordSolverStep(m_LastEval.SolveTimeMs);
            }

            m_HasValidPreviewTarget = true;
            SetPreviewVisible(true);
            m_PreviewObject.transform.localScale = Vector3.one * m_PreviewScale;

            // Loc muot vi tri xem truoc (tranh giat rung khi cam tay) nhung nhay ngay neu vua chuyen mau hoac doi xa > 1.2m
            Vector3 targetVisPos = m_LastEval.SuggestedPosition;
            if (!m_HasSmoothedPreviewPos || (targetVisPos - m_SmoothedPreviewPos).sqrMagnitude > 1.44f)
            {
                m_SmoothedPreviewPos = targetVisPos;
                m_HasSmoothedPreviewPos = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
                m_SmoothedPreviewPos = Vector3.Lerp(m_SmoothedPreviewPos, targetVisPos, t);
            }
            m_PreviewObject.transform.SetPositionAndRotation(m_SmoothedPreviewPos, m_LastEval.FinalRotation);

            WorldOBB previewObb = OBBTransformHelper.FromTransform(m_PreviewObject.transform, m_PreviewMeta);
            bool blocked = modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid;
            Color boxCol = modeSwitcher.CurrentMode == ExperimentMode.BaselineA
                ? validBoxColor
                : (blocked ? invalidBoxColor : (m_LastEval.WasAutoSnapped ? snappedBoxColor : validBoxColor));
            DrawOBBWireframe(previewObb, boxCol);
            bool showRing = m_TwoFingerMode == TwoFingerGestureMode.RotateYaw || (m_LastEval.IsValid && m_LastEval.WasWallSnapped);
            if (showRing)
            {
                if (m_FloorReticle != null) m_FloorReticle.enabled = false;
            }
            else
            {
                DrawFloorReticle(previewObb, boxCol);
            }
            if (worldGuides != null)
            {
                worldGuides.UpdateGuides(m_PreviewObject, previewObb, hostY, showRing, boxCol, m_LastEval, blocked);
            }
            DispatchStateEdgeHaptics(m_LastEval.WasWallSnapped && m_LastEval.IsValid, blocked);
            if (dimensionGizmo != null)
            {
                bool showDim = m_ShowDimensionGizmo || m_TwoFingerMode == TwoFingerGestureMode.PinchScale;
                if (showDim) dimensionGizmo.UpdateForOBB(previewObb);
                else dimensionGizmo.Hide();
            }
        }

        private void DispatchStateEdgeHaptics(bool wallSnappedNow, bool blockedNow)
        {
            if (wallSnappedNow && !m_WasWallSnappedPrev)
                HapticFeedbackHelper.TriggerWallSnap();
            if (blockedNow && !m_WasBlockedPrev)
            {
                // Chi rung nhe 1 nhip voi cooldown 0.65s khi mep preview cham bien (tranh rung giat lien tuc)
                float now = Time.realtimeSinceStartup;
                if (now - m_LastEdgeCollisionHapticTime >= 0.65f)
                {
                    m_LastEdgeCollisionHapticTime = now;
                    HapticFeedbackHelper.TriggerRotateTick();
                }
            }
            m_WasWallSnappedPrev = wallSnappedNow;
            m_WasBlockedPrev = blockedNow;
        }

        private IReadOnlyList<Vector2> ResolveActiveBoundary(ARPlane hitPlane)
        {
            if (roomModel != null && roomModel.IsRoomClosed && roomModel.RoomPolygonXZ != null)
                return roomModel.RoomPolygonXZ;

            if (planeTracker != null)
            {
                if (hitPlane != null && planeTracker.IsFloorPlane(hitPlane))
                {
                    planeTracker.GetPlaneBoundaryXZ(hitPlane, m_HostPlaneBoundary);
                    if (m_HostPlaneBoundary.Count >= 3)
                        return m_HostPlaneBoundary;
                }
                return planeTracker.PrimaryFloorBoundaryXZ;
            }
            return null;
        }

        private GameObject FindPlacedRoot(Transform hitTr)
        {
            Transform cur = hitTr;
            while (cur != null)
            {
                for (int i = 0; i < m_PlacedObjects.Count; i++)
                {
                    if (m_PlacedObjects[i] != null && m_PlacedObjects[i].transform == cur)
                        return m_PlacedObjects[i];
                }
                cur = cur.parent;
            }
            return null;
        }

        private void InvalidateSolverCache()
        {
            m_LastSolvedInputPos = new Vector3(9999f, 9999f, 9999f);
            m_LastSolvedYaw = -999f;
            m_LastSolvedScale = -1f;
        }

        private void RebuildPlacedOBBList()
        {
            m_AllObstacleOBBs.Clear();

            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                GameObject go = m_PlacedObjects[i];
                if (go == null) continue;
                FurnitureMetadata meta = go.GetComponent<FurnitureMetadata>();
                if (meta == null) continue;

                m_AllObstacleOBBs.Add(new PlacedItemOBB
                {
                    InstanceId = go.GetInstanceID(),
                    Obb = OBBTransformHelper.FromTransform(go.transform, meta),
                    ClearanceFrontMeters = meta.clearanceFrontMeters,
                    ClearanceBackMeters = meta.clearanceBackMeters,
                    ClearanceLeftMeters = meta.clearanceLeftMeters,
                    ClearanceRightMeters = meta.clearanceRightMeters,
                    IsRealObstacle = false,
                    IsWalkway = false
                });
            }

            if (roomModel != null && roomModel.StaticObstacles != null)
            {
                var statics = roomModel.StaticObstacles;
                for (int i = 0; i < statics.Count; i++)
                    m_AllObstacleOBBs.Add(statics[i]);
            }

            if (planeTracker != null && planeTracker.AutoRealObstacles != null)
            {
                var autoReal = planeTracker.AutoRealObstacles;
                for (int i = 0; i < autoReal.Count; i++)
                    m_AllObstacleOBBs.Add(autoReal[i]);
            }
        }

        private void RebuildPreviewObject()
        {
            if (m_PreviewObject != null)
                Destroy(m_PreviewObject);

            m_PreviewObject = InstantiateCurrentFurniture(Vector3.zero, Quaternion.identity, m_PreviewScale, isPreview: true);
            m_PreviewMeta = m_PreviewObject.GetComponent<FurnitureMetadata>();
            foreach (var col in m_PreviewObject.GetComponentsInChildren<Collider>())
                col.enabled = false;
            SetPreviewVisible(false);
        }

        private GameObject InstantiateCurrentFurniture(Vector3 pos, Quaternion rot, float uniformScale, bool isPreview)
        {
            float s = ClampScale(uniformScale, MinScale);

            if (furniturePrefabs.Count > 0 && m_SelectedCatalogIndex < furniturePrefabs.Count && furniturePrefabs[m_SelectedCatalogIndex] != null)
            {
                GameObject inst = Instantiate(furniturePrefabs[m_SelectedCatalogIndex], pos, rot);
                inst.name = isPreview ? "FurniturePreview" : $"{furniturePrefabs[m_SelectedCatalogIndex].name}_{m_PlacedObjects.Count + 1}";
                inst.transform.localScale = Vector3.one * s;
                EnsureBoxCollider(inst);
                return inst;
            }

            GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallback.name = isPreview ? "FurniturePreview_Fallback" : $"Furniture_{m_PlacedObjects.Count + 1}";
            FurnitureMetadata meta = fallback.AddComponent<FurnitureMetadata>();
            if (m_Catalog != null && m_Catalog.items.Count > 0)
            {
                var itemMeta = m_Catalog.items[m_SelectedCatalogIndex % m_Catalog.items.Count];
                meta.ApplyFromMetadata(itemMeta);
                fallback.transform.localScale = itemMeta.real_dimensions_m.ToVector3() * s;
            }
            else
            {
                fallback.transform.localScale = Vector3.one * s;
            }
            fallback.transform.SetPositionAndRotation(pos, rot);
            return fallback;
        }

        private static void EnsureBoxCollider(GameObject obj)
        {
            FurnitureMetadata meta = obj.GetComponent<FurnitureMetadata>();
            if (meta == null) return;
            BoxCollider bc = obj.GetComponent<BoxCollider>();
            if (bc == null) bc = obj.AddComponent<BoxCollider>();
            bc.center = meta.localCenter;
            bc.size = meta.halfExtents * 2f;
        }

        private void AttachARAnchor(GameObject targetObj, ARPlane hostPlane, Pose pose)
        {
            if (anchorManager == null) return;
            ARAnchor anchor = null;
            if (hostPlane != null)
                anchor = anchorManager.AttachAnchor(hostPlane, pose);
            if (anchor == null)
                anchor = targetObj.AddComponent<ARAnchor>();
            else
                targetObj.transform.SetParent(anchor.transform, true);
        }

        private int GetCatalogCount()
        {
            if (furniturePrefabs.Count > 0) return furniturePrefabs.Count;
            return m_Catalog != null ? m_Catalog.items.Count : 0;
        }

        private void SetPreviewVisible(bool visible)
        {
            if (m_PreviewObject != null && m_PreviewObject.activeSelf != visible)
                m_PreviewObject.SetActive(visible);
            if (m_ObbWireframe != null && !visible && m_SelectedPlacedObject == null)
                m_ObbWireframe.enabled = false;
            if (m_FloorReticle != null && !visible && m_SelectedPlacedObject == null)
                m_FloorReticle.enabled = false;
            if (worldGuides != null && !visible && m_SelectedPlacedObject == null)
                worldGuides.HideAll();
        }

        private void CreateWireframeRenderer()
        {
            GameObject wireObj = new GameObject("OBBWireframe");
            wireObj.transform.SetParent(transform, false);
            m_ObbWireframe = wireObj.AddComponent<LineRenderer>();
            m_ObbWireframe.useWorldSpace = true;
            m_ObbWireframe.loop = false;
            m_ObbWireframe.startWidth = 0.0045f;
            m_ObbWireframe.endWidth = 0.0045f;
            m_ObbWireframe.material = new Material(Shader.Find("Sprites/Default"));
            m_ObbWireframe.positionCount = 17;
            m_ObbWireframe.enabled = false;
        }

        private void CreateFloorReticleRenderer()
        {
            GameObject retObj = new GameObject("FloorTargetReticle");
            retObj.transform.SetParent(transform, false);
            m_FloorReticle = retObj.AddComponent<LineRenderer>();
            m_FloorReticle.useWorldSpace = true;
            m_FloorReticle.loop = true;
            m_FloorReticle.startWidth = 0.006f;
            m_FloorReticle.endWidth = 0.006f;
            m_FloorReticle.material = new Material(Shader.Find("Sprites/Default"));
            m_FloorReticle.positionCount = 36;
            m_FloorReticle.enabled = false;
        }

        private void DrawFloorReticle(in WorldOBB obb, Color color)
        {
            if (m_FloorReticle == null) return;
            float baseY = obb.Center.y - obb.HalfExtents.y + 0.008f;
            float radius = Mathf.Clamp(Mathf.Max(obb.HalfExtents.x, obb.HalfExtents.z) * 1.08f, 0.20f, 1.80f);
            const int segs = 36;
            m_FloorReticle.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float ang = (2f * Mathf.PI * i) / segs;
                Vector3 pt = new Vector3(
                    obb.Center.x + radius * Mathf.Cos(ang),
                    baseY,
                    obb.Center.z + radius * Mathf.Sin(ang));
                m_FloorReticle.SetPosition(i, pt);
            }
            Color ringCol = new Color(color.r, color.g, color.b, 0.78f);
            m_FloorReticle.startColor = ringCol;
            m_FloorReticle.endColor = ringCol;
            m_FloorReticle.enabled = true;
        }

        private void DrawOBBWireframe(in WorldOBB obb, Color color)
        {
            if (m_ObbWireframe == null) return;
            obb.GetAllCorners3D(m_WireCorners);
            int[] path = { 0, 1, 2, 3, 0, 4, 5, 1, 5, 6, 2, 6, 7, 3, 7, 4, 0 };
            m_ObbWireframe.positionCount = path.Length;
            for (int i = 0; i < path.Length; i++)
                m_ObbWireframe.SetPosition(i, m_WireCorners[path[i]]);
            m_ObbWireframe.startColor = color;
            m_ObbWireframe.endColor = color;
            m_ObbWireframe.enabled = true;
        }

        private bool IsTouchInHudArea(Vector2 screenPos)
        {
            if (BlockWorldInput || Time.realtimeSinceStartup < m_HudTouchCooldownUntil)
                return true;
            float h = Screen.height;
            float bottomCut = HudBottomBlockedHeightPx > 1f ? HudBottomBlockedHeightPx : h * 0.25f;
            float topCut = HudTopBlockedHeightPx > 1f ? HudTopBlockedHeightPx : h * 0.16f;
            return screenPos.y < bottomCut || screenPos.y > (h - topCut);
        }

        private static bool IsPointerOverUI(int fingerId)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(fingerId);
        }
    }
}
