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
using ARFurniture.Tracking;

namespace ARFurniture.Placement
{
    /// <summary>
    /// Bo dieu khien chinh cua ung dung AR noi that (v3):
    /// - Phan biet san thuc te (do cao thap nhat) va do vat thuc te qua 3 lop:
    ///   (1) Mat phang ngang cao hon san >= 16cm tu dong sinh OBB vat can thuc;
    ///   (2) Dam may diem dac trung 3D (ARPointCloudManager) loc vat can trong khoang cao [14cm, 145cm];
    ///   (3) Luoi 18 diem Depth API (AROcclusionManager) + vung cam thu cong tu Phong S.
    /// - Raycast chi bat mat san thuc te (hoac chieu tia len mat phang san toan hoc) de do ao khong nhay len ban/giuong that.
    /// - Ho tro chon truc tiep tung mon trong danh muc 6 mau va dieu chinh ty le kich thuoc [50%..180%] (mac dinh 1:1).
    /// </summary>
    public class FurniturePlacementController : MonoBehaviour
    {
        public const float MinScale = 0.50f;
        public const float MaxScale = 1.00f;
        public const float DefaultScale = 1.00f;

        public static float ClampScale(float scale)
        {
            return Mathf.Clamp(scale, MinScale, MaxScale);
        }

        [Header("Thanh phan AR Foundation")]
        [SerializeField] private Camera arCamera;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private RoomPlaneTracker planeTracker;
        [SerializeField] private RoomModelBuilder roomModel;
        [SerializeField] private ConstraintPlacementSolver solver;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;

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

        private GameObject m_PreviewObject;
        private FurnitureMetadata m_PreviewMeta;
        private LineRenderer m_ObbWireframe;
        private PlacementEvaluation m_LastEval;
        private ARPlane m_LastHitPlane;
        private bool m_HasValidPreviewTarget;

        // Trang thai chon lai & keo co bu lech delta cho mon da dat
        private GameObject m_SelectedPlacedObject;
        private FurnitureMetadata m_SelectedPlacedMeta;
        private Vector3 m_DragOffsetXZ;
        private bool m_IsDraggingSelected;
        private Vector3 m_LastValidSelectedPos;
        private Quaternion m_LastValidSelectedRot;
        private float m_LastValidSelectedScale = DefaultScale;

        // Bo dem giam tan suat goi Mode C khi vi tri thay doi < 1cm
        private Vector3 m_LastSolvedInputPos = new Vector3(9999f, 9999f, 9999f);
        private float m_LastSolvedYaw = -999f;
        private float m_LastSolvedScale = -1f;
        private ExperimentMode m_LastSolvedMode = ExperimentMode.BaselineA;
        private int m_LastSolvedItemKey = -1;
        private const float ReSolveMoveThresholdSq = 0.01f * 0.01f;

        // Vung HUD do ARFurnitureHUD cap nhat moi khung de chan raycast xuyen qua nut bam
        public bool BlockWorldInput { get; set; }
        public float HudTopBlockedHeightPx { get; set; }
        public float HudBottomBlockedHeightPx { get; set; }

        public int SelectedIndex => m_SelectedCatalogIndex;
        public int CatalogCount => GetCatalogCount();
        public int PlacedCount => m_PlacedObjects.Count;
        public PlacementEvaluation LastEvaluation => m_LastEval;
        public bool HasPreviewTarget => m_HasValidPreviewTarget;
        public bool HasSelectedPlacedItem => m_SelectedPlacedObject != null;
        public bool AngleSnapEnabled => m_AngleSnapEnabled;
        public bool HasFloorDetected => planeTracker != null && planeTracker.HasFloorPlane;
        public int AutoDetectedRealObstacleCount => planeTracker != null ? planeTracker.AutoRealObstacleCount : 0;
        public int TrackedElevatedFeatureCount => planeTracker != null ? planeTracker.TrackedElevatedFeatureCount : 0;
        public bool IsDepthApiLive => roomModel != null && roomModel.IsDepthApiLive;

        public float ActiveScale
        {
            get
            {
                if (m_SelectedPlacedObject != null)
                    return Mathf.Clamp(m_SelectedPlacedObject.transform.localScale.x, MinScale, MaxScale);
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

        public string CurrentItemName
        {
            get
            {
                if (m_SelectedPlacedMeta != null)
                    return $"[Đang chọn] {m_SelectedPlacedMeta.displayName}";
                return GetCatalogItemDisplayName(m_SelectedCatalogIndex);
            }
        }

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (anchorManager == null) anchorManager = FindAnyObjectByType<ARAnchorManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
            if (planeTracker == null) planeTracker = FindAnyObjectByType<RoomPlaneTracker>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
            if (solver == null) solver = FindAnyObjectByType<ConstraintPlacementSolver>();
            if (modeSwitcher == null) modeSwitcher = FindAnyObjectByType<ExperimentModeSwitcher>();
            if (metricsLogger == null) metricsLogger = FindAnyObjectByType<ExperimentMetricsLogger>();
            if (arRuler == null) arRuler = FindAnyObjectByType<ARRulerController>();

            m_FeaturePointClearCheck = CheckFeaturePointClearance;
            m_Catalog = FurnitureMetadata.LoadCatalog();
            CreateWireframeRenderer();
            RebuildPreviewObject();
        }

        private void Update()
        {
            if (modeSwitcher == null) return;

            // Cap nhat OBB cac mon da dat + vat can thuc tu dong + vung cam moi khung hinh
            RebuildPlacedOBBList();

            if (modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                SetPreviewVisible(false);
                if (!BlockWorldInput)
                    HandleRulerInput();
                return;
            }

            if (modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                SetPreviewVisible(false);
                if (!BlockWorldInput)
                    HandleRoomSetupInput();
                return;
            }

            if (!BlockWorldInput)
                HandlePlacementTouchInput();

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
            DeselectPlacedItem();
            m_SelectedCatalogIndex = Mathf.Clamp(index, 0, count - 1);
            m_PreviewScale = DefaultScale;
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
            float nextScale = Mathf.Round((ActiveScale + delta) * 10f) / 10f;
            SetActiveScale(nextScale);
        }

        public void ResetActiveScaleTo1To1()
        {
            SetActiveScale(DefaultScale);
        }

        public void SetActiveScale(float targetScale)
        {
            float clamped = ClampScale(targetScale);

            if (m_SelectedPlacedObject != null && m_SelectedPlacedMeta != null)
            {
                float prevScale = m_SelectedPlacedObject.transform.localScale.x;
                Vector3 prevPos = m_SelectedPlacedObject.transform.position;
                Quaternion prevRot = m_SelectedPlacedObject.transform.rotation;

                m_SelectedPlacedObject.transform.localScale = Vector3.one * clamped;
                ApplyMoveToSelectedPlaced(prevPos, prevRot, forceSolve: true);

                if (modeSwitcher != null && modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                {
                    // Neu phong to gay va cham ma Mode B/C khong dich chuyen duoc -> hoan tac ty le hop le truoc do
                    m_SelectedPlacedObject.transform.localScale = Vector3.one * prevScale;
                    m_SelectedPlacedObject.transform.SetPositionAndRotation(prevPos, prevRot);
                    InvalidateSolverCache();
                    ApplyMoveToSelectedPlaced(prevPos, prevRot, forceSolve: true);
                }
                else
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
                    nextYaw = Mathf.Round(nextYaw / 15f) * 15f;

                ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, Quaternion.Euler(0f, nextYaw, 0f), forceSolve: true);
                return;
            }

            m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg + deltaDegrees, 360f);
            if (m_AngleSnapEnabled && Mathf.Abs(deltaDegrees) >= 10f)
                m_PreviewYawDeg = Mathf.Round(m_PreviewYawDeg / 15f) * 15f;
            InvalidateSolverCache();
        }

        // Tuong thich nguoc ten ham cu
        public void RotatePreview(float deltaDegrees) => RotateActiveItem(deltaDegrees);

        public void DeselectPlacedItem()
        {
            m_SelectedPlacedObject = null;
            m_SelectedPlacedMeta = null;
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

            if (!m_HasValidPreviewTarget || m_PreviewObject == null || m_PreviewMeta == null)
                return false;

            ExperimentMode mode = modeSwitcher.CurrentMode;
            if (mode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
            {
                if (metricsLogger != null) metricsLogger.RecordBlockedAttempt();
                return false;
            }

            Vector3 finalPos = m_LastEval.SuggestedPosition;
            Quaternion finalRot = m_LastEval.FinalRotation;

            GameObject placed = InstantiateCurrentFurniture(finalPos, finalRot, m_PreviewScale, isPreview: false);
            AttachARAnchor(placed, m_LastHitPlane, new Pose(finalPos, finalRot));

            m_PlacedObjects.Add(placed);
            RebuildPlacedOBBList();
            InvalidateSolverCache();

            if (metricsLogger != null)
            {
                metricsLogger.RecordConfirmedPlacement(
                    m_LastEval.HasVirtualCollision,
                    m_LastEval.HasRealObstacleCollision,
                    m_LastEval.IsOutOfBounds,
                    m_LastEval.WasAutoSnapped);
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

        /// <summary>
        /// Tra ve thong bao huong dan quet co dau tieng Viet theo ARSession.state va notTrackingReason.
        /// </summary>
        public static string GetTrackingGuidanceText()
        {
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    return "Thiết bị không hỗ trợ ARCore";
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

        /// <summary>
        /// Raycast chi uu tien mat phang SAN THUC TE (do cao thap nhat).
        /// Neu tia cham vao mat ban/giuong that cao hon san, tu dong chieu tia len mat phang san toan hoc
        /// tai cao do FloorY de do ao luon nam duoi san va bao do va cham vao do that.
        /// </summary>
        private bool TryRaycastRealFloor(Vector2 screenPos, out Vector3 floorPos, out ARPlane floorPlane)
        {
            floorPos = Vector3.zero;
            floorPlane = null;

            float refFloorY = ResolveFloorElevationY(0f);

            if (raycastManager != null && raycastManager.Raycast(screenPos, m_Hits, TrackableType.PlaneWithinPolygon))
            {
                for (int i = 0; i < m_Hits.Count; i++)
                {
                    ARPlane hitPlane = m_Hits[i].trackable as ARPlane;
                    if (hitPlane == null) continue;
                    if (planeTracker == null || planeTracker.IsFloorPlane(hitPlane))
                    {
                        floorPlane = hitPlane;
                        Vector3 p = m_Hits[i].pose.position;
                        float y = (roomModel != null && roomModel.IsRoomClosed)
                            ? roomModel.MedianFloorY
                            : (planeTracker != null && planeTracker.HasFloorPlane ? planeTracker.FloorY : p.y);
                        floorPos = new Vector3(p.x, y, p.z);
                        return true;
                    }
                }
            }

            // Du phong hinh hoc: khi nguoi dung lia tam camera qua mat ban/giuong that,
            // giao tia voi mat phang san ngang tai cao do FloorY (khong cho do ao nhay len mat ban/giuong!)
            bool hasKnownFloor = (planeTracker != null && planeTracker.HasFloorPlane)
                || (roomModel != null && roomModel.IsRoomClosed);
            if (hasKnownFloor && arCamera != null)
            {
                Ray ray = arCamera.ScreenPointToRay(screenPos);
                Plane mathFloor = new Plane(Vector3.up, new Vector3(0f, refFloorY, 0f));
                if (mathFloor.Raycast(ray, out float enter) && enter > 0.25f && enter < 10.0f)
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
            if (planeTracker != null && planeTracker.HasFloorPlane)
                return planeTracker.FloorY;
            return fallbackY;
        }

        private bool CheckFeaturePointClearance(WorldOBB obb)
        {
            return planeTracker == null || !planeTracker.HasRealFeaturePointObstacle(obb, out _);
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
            // Xoay 2 ngon tay quanh truc Y bang atan2
            if (Input.touchCount == 2)
            {
                Touch t0 = Input.GetTouch(0);
                Touch t1 = Input.GetTouch(1);
                Vector2 prev0 = t0.position - t0.deltaPosition;
                Vector2 prev1 = t1.position - t1.deltaPosition;
                float prevAngle = Mathf.Atan2(prev1.y - prev0.y, prev1.x - prev0.x) * Mathf.Rad2Deg;
                float currAngle = Mathf.Atan2(t1.position.y - t0.position.y, t1.position.x - t0.position.x) * Mathf.Rad2Deg;
                float delta = Mathf.DeltaAngle(prevAngle, currAngle);

                if (m_SelectedPlacedObject != null)
                {
                    float nextYaw = Mathf.Repeat(m_SelectedPlacedObject.transform.eulerAngles.y - delta, 360f);
                    ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, Quaternion.Euler(0f, nextYaw, 0f), forceSolve: false);
                }
                else
                {
                    m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg - delta, 360f);
                }
                return;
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
                // Thu chon mon noi that da dat bang Physics.Raycast
                if (arCamera != null && Physics.Raycast(arCamera.ScreenPointToRay(touch.position), out RaycastHit physHit, 20f))
                {
                    GameObject hitRoot = FindPlacedRoot(physHit.collider.transform);
                    if (hitRoot != null)
                    {
                        SelectPlacedObject(hitRoot, touch.position);
                        return;
                    }
                }

                // Cham ra ngoai vat dang chon -> bo chon de quay lai preview dat mon moi
                if (m_SelectedPlacedObject != null)
                {
                    DeselectPlacedItem();
                }
            }
            else if (touch.phase == TouchPhase.Moved && m_SelectedPlacedObject != null && m_IsDraggingSelected)
            {
                if (TryRaycastRealFloor(touch.position, out Vector3 floorHit, out _))
                {
                    Vector3 targetPos = floorHit - m_DragOffsetXZ;
                    ApplyMoveToSelectedPlaced(targetPos, m_SelectedPlacedObject.transform.rotation, forceSolve: false);
                }
            }
            else if ((touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) && m_SelectedPlacedObject != null && m_IsDraggingSelected)
            {
                m_IsDraggingSelected = false;
                ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                {
                    m_SelectedPlacedObject.transform.localScale = Vector3.one * m_LastValidSelectedScale;
                    m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
                }
            }
        }

        private void SelectPlacedObject(GameObject hitRoot, Vector2 screenPos)
        {
            m_SelectedPlacedObject = hitRoot;
            m_SelectedPlacedMeta = hitRoot.GetComponent<FurnitureMetadata>();
            m_LastValidSelectedPos = hitRoot.transform.position;
            m_LastValidSelectedRot = hitRoot.transform.rotation;
            m_LastValidSelectedScale = Mathf.Clamp(hitRoot.transform.localScale.x, MinScale, MaxScale);
            m_IsDraggingSelected = true;

            if (TryRaycastRealFloor(screenPos, out Vector3 h0, out _))
                m_DragOffsetXZ = new Vector3(h0.x - hitRoot.transform.position.x, 0f, h0.z - hitRoot.transform.position.z);
            else
                m_DragOffsetXZ = Vector3.zero;
        }

        private void ApplyMoveToSelectedPlaced(Vector3 targetPos, Quaternion targetRot, bool forceSolve)
        {
            if (m_SelectedPlacedObject == null || m_SelectedPlacedMeta == null || solver == null) return;

            float hostY = ResolveFloorElevationY(targetPos.y);
            float scale = Mathf.Clamp(m_SelectedPlacedObject.transform.localScale.x, MinScale, MaxScale);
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
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _);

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

                // Kiem chung lai Depth API neu Mode C da tu dich sang vi tri moi
                if (m_LastEval.IsValid && m_LastEval.WasAutoSnapped && roomModel != null)
                {
                    WorldOBB snappedObb = OBBTransformHelper.FromPoseScaled(
                        m_LastEval.SuggestedPosition, m_LastEval.FinalRotation,
                        m_SelectedPlacedMeta.localCenter, m_SelectedPlacedMeta.halfExtents, scale);
                    if (!roomModel.CheckDepthObstacleClearance(snappedObb, arCamera, occlusionManager, out _))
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
            Color col = (!m_LastEval.IsValid && modeSwitcher.CurrentMode != ExperimentMode.BaselineA)
                ? invalidBoxColor
                : selectedBoxColor;
            DrawOBBWireframe(obb, col);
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
            else if (Input.GetMouseButton(0) && m_SelectedPlacedObject != null && m_IsDraggingSelected)
            {
                if (TryRaycastRealFloor(mPos, out Vector3 floorHit, out _))
                {
                    Vector3 targetPos = floorHit - m_DragOffsetXZ;
                    ApplyMoveToSelectedPlaced(targetPos, m_SelectedPlacedObject.transform.rotation, forceSolve: false);
                }
            }
            else if (Input.GetMouseButtonUp(0) && m_SelectedPlacedObject != null && m_IsDraggingSelected)
            {
                m_IsDraggingSelected = false;
                ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                {
                    m_SelectedPlacedObject.transform.localScale = Vector3.one * m_LastValidSelectedScale;
                    m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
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
                SetPreviewVisible(false);
                return;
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
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _);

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

                // Xac thuc lai Depth API tai vi tri de xuat moi neu Mode C da tu dich vi tri
                if (m_LastEval.IsValid && m_LastEval.WasAutoSnapped && roomModel != null)
                {
                    WorldOBB snappedObb = OBBTransformHelper.FromPoseScaled(
                        m_LastEval.SuggestedPosition, m_LastEval.FinalRotation,
                        m_PreviewMeta.localCenter, m_PreviewMeta.halfExtents, m_PreviewScale);
                    if (!roomModel.CheckDepthObstacleClearance(snappedObb, arCamera, occlusionManager, out _))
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
            m_PreviewObject.transform.SetPositionAndRotation(m_LastEval.SuggestedPosition, m_LastEval.FinalRotation);

            WorldOBB previewObb = OBBTransformHelper.FromTransform(m_PreviewObject.transform, m_PreviewMeta);
            Color boxCol = modeSwitcher.CurrentMode == ExperimentMode.BaselineA
                ? validBoxColor
                : (!m_LastEval.IsValid ? invalidBoxColor : (m_LastEval.WasAutoSnapped ? snappedBoxColor : validBoxColor));
            DrawOBBWireframe(previewObb, boxCol);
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

            // 1. Cac mon noi that ao da dat trong phong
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

            // 2. Cac vung cam / lan di 0.9m ve thu cong trong Phong S
            if (roomModel != null && roomModel.StaticObstacles != null)
            {
                var statics = roomModel.StaticObstacles;
                for (int i = 0; i < statics.Count; i++)
                    m_AllObstacleOBBs.Add(statics[i]);
            }

            // 3. Cac do vat thuc te (ban/giuong/ghe) duoc tu dong phat hien tu mat phang cao hon san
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
            float s = Mathf.Clamp(uniformScale, MinScale, MaxScale);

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
        }

        private void CreateWireframeRenderer()
        {
            GameObject wireObj = new GameObject("OBBWireframe");
            wireObj.transform.SetParent(transform, false);
            m_ObbWireframe = wireObj.AddComponent<LineRenderer>();
            m_ObbWireframe.useWorldSpace = true;
            m_ObbWireframe.loop = false;
            m_ObbWireframe.startWidth = 0.01f;
            m_ObbWireframe.endWidth = 0.01f;
            m_ObbWireframe.material = new Material(Shader.Find("Sprites/Default"));
            m_ObbWireframe.positionCount = 17;
            m_ObbWireframe.enabled = false;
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
            if (BlockWorldInput) return true;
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
