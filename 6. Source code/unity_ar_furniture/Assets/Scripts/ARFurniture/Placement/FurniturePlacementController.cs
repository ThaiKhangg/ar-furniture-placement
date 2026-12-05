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
    /// Bo dieu khien chinh cua ung dung AR noi that (v2):
    /// - Dat mon do moi tu tam man hinh hoac cham san (co gan ARAnchor & BoxCollider).
    /// - Cham chon lai mon da dat (Physics.Raycast) de keo co bu lech delta, xoay 2 ngon (atan2),
    ///   chinh tinh +-1 / +-15 do va xoa dung mon dang chon.
    /// - Cap nhat danh sach OBB cua cac mon da dat moi khung hinh (chong lech khi anchor tu dich).
    /// - Ket hop mo hinh phong S (B_room, vung cam, lan di, bo phieu 8 goc Depth API).
    /// - Toi uu Mode C: chi quet lai solver khi dich chuyen > 1cm hoac tha tay.
    /// </summary>
    public class FurniturePlacementController : MonoBehaviour
    {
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

        private FurnitureCatalog m_Catalog;
        private int m_SelectedCatalogIndex;
        private float m_PreviewYawDeg;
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

        // Bo dem giam tan suat goi Mode C khi vi tri thay doi < 1cm
        private Vector3 m_LastSolvedInputPos = new Vector3(9999f, 9999f, 9999f);
        private float m_LastSolvedYaw = -999f;
        private ExperimentMode m_LastSolvedMode = ExperimentMode.BaselineA;
        private int m_LastSolvedItemKey = -1;
        private const float ReSolveMoveThresholdSq = 0.01f * 0.01f;

        public int SelectedIndex => m_SelectedCatalogIndex;
        public int PlacedCount => m_PlacedObjects.Count;
        public PlacementEvaluation LastEvaluation => m_LastEval;
        public bool HasPreviewTarget => m_HasValidPreviewTarget;
        public bool HasSelectedPlacedItem => m_SelectedPlacedObject != null;
        public bool AngleSnapEnabled => m_AngleSnapEnabled;

        public string CurrentItemName
        {
            get
            {
                if (m_SelectedPlacedMeta != null)
                    return $"[Chon] {m_SelectedPlacedMeta.displayName}";
                if (furniturePrefabs.Count > 0 && m_SelectedCatalogIndex < furniturePrefabs.Count && furniturePrefabs[m_SelectedCatalogIndex] != null)
                {
                    var meta = furniturePrefabs[m_SelectedCatalogIndex].GetComponent<FurnitureMetadata>();
                    return meta != null ? meta.displayName : furniturePrefabs[m_SelectedCatalogIndex].name;
                }
                if (m_Catalog != null && m_Catalog.items.Count > 0)
                    return m_Catalog.items[m_SelectedCatalogIndex % m_Catalog.items.Count].name;
                return "Sofa 3 cho";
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

            m_Catalog = FurnitureMetadata.LoadCatalog();
            CreateWireframeRenderer();
            RebuildPreviewObject();
        }

        private void Update()
        {
            if (modeSwitcher == null) return;

            // Cap nhat OBB cac mon da dat + vung cam moi khung de chong lech khi ARAnchor tu dich
            RebuildPlacedOBBList();

            if (modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                SetPreviewVisible(false);
                HandleRulerInput();
                return;
            }

            if (modeSwitcher.CurrentTool == InteractionTool.RoomSetup)
            {
                SetPreviewVisible(false);
                HandleRoomSetupInput();
                return;
            }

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
            DeselectPlacedItem();
            int count = GetCatalogCount();
            if (count == 0) return;
            m_SelectedCatalogIndex = (m_SelectedCatalogIndex + 1) % count;
            InvalidateSolverCache();
            RebuildPreviewObject();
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

            GameObject placed = InstantiateCurrentFurniture(finalPos, finalRot, isPreview: false);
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
        /// Tra ve thong bao huong dan quet theo ARSession.state va notTrackingReason.
        /// </summary>
        public static string GetTrackingGuidanceText()
        {
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    return "Thiet bi khong ho tro ARCore";
                case ARSessionState.NeedsInstall:
                case ARSessionState.Installing:
                    return "Can cai Google Play Services for AR";
                case ARSessionState.CheckingAvailability:
                case ARSessionState.Ready:
                case ARSessionState.SessionInitializing:
                    return "Dang khoi tao AR... Di chuyen cham, huong camera xuong san";
                case ARSessionState.SessionTracking:
                    break;
                default:
                    return "Cho AR Session khoi dong...";
            }

            switch (ARSession.notTrackingReason)
            {
                case NotTrackingReason.InsufficientLight:
                    return "Anh sang yeu - hay bat them den";
                case NotTrackingReason.InsufficientFeatures:
                    return "San it hoa van - dua camera qua vung co chi tiet";
                case NotTrackingReason.ExcessiveMotion:
                    return "Di chuyen qua nhanh - hay giu tay cham lai";
                case NotTrackingReason.Initializing:
                case NotTrackingReason.Relocalizing:
                    return "Dang dinh vi lai phong...";
                default:
                    return "";
            }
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
        }

        private void HandleRoomSetupInput()
        {
            if (roomModel == null || raycastManager == null) return;
            if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                Touch touch = Input.GetTouch(0);
                if (IsTouchInHudArea(touch.position) || IsPointerOverUI(touch.fingerId))
                    return;

                if (raycastManager.Raycast(touch.position, m_Hits, TrackableType.PlaneWithinPolygon | TrackableType.FeaturePoint))
                {
                    Vector3 pt = m_Hits[0].pose.position;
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

            if (Input.touchCount != 1) return;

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
                        m_SelectedPlacedObject = hitRoot;
                        m_SelectedPlacedMeta = hitRoot.GetComponent<FurnitureMetadata>();
                        m_LastValidSelectedPos = hitRoot.transform.position;
                        m_LastValidSelectedRot = hitRoot.transform.rotation;
                        m_IsDraggingSelected = true;

                        // Tinh do lech delta = hit(t0) - t(t0) de khi keo vat khong nhay ve duoi ngon tay
                        if (raycastManager != null && raycastManager.Raycast(touch.position, m_Hits, TrackableType.PlaneWithinPolygon))
                        {
                            Vector3 h0 = m_Hits[0].pose.position;
                            m_DragOffsetXZ = new Vector3(h0.x - hitRoot.transform.position.x, 0f, h0.z - hitRoot.transform.position.z);
                        }
                        else
                        {
                            m_DragOffsetXZ = Vector3.zero;
                        }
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
                if (raycastManager != null && raycastManager.Raycast(touch.position, m_Hits, TrackableType.PlaneWithinPolygon))
                {
                    Vector3 targetPos = m_Hits[0].pose.position - m_DragOffsetXZ;
                    ApplyMoveToSelectedPlaced(targetPos, m_SelectedPlacedObject.transform.rotation, forceSolve: false);
                }
            }
            else if ((touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) && m_SelectedPlacedObject != null && m_IsDraggingSelected)
            {
                m_IsDraggingSelected = false;
                // Tha tay: ep chay solver lan cuoi; neu o Mode B/C van vi pham Omega thi tra ve vi tri hop le gan nhat
                ApplyMoveToSelectedPlaced(m_SelectedPlacedObject.transform.position, m_SelectedPlacedObject.transform.rotation, forceSolve: true);
                if (modeSwitcher.CurrentMode != ExperimentMode.BaselineA && !m_LastEval.IsValid)
                {
                    m_SelectedPlacedObject.transform.SetPositionAndRotation(m_LastValidSelectedPos, m_LastValidSelectedRot);
                }
            }
        }

        private void ApplyMoveToSelectedPlaced(Vector3 targetPos, Quaternion targetRot, bool forceSolve)
        {
            if (m_SelectedPlacedObject == null || m_SelectedPlacedMeta == null || solver == null) return;

            float hostY = (roomModel != null && roomModel.IsRoomClosed)
                ? roomModel.MedianFloorY
                : (planeTracker != null ? planeTracker.FloorY : targetPos.y);

            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(null);
            int id = m_SelectedPlacedObject.GetInstanceID();

            bool shouldSolve = forceSolve
                || modeSwitcher.CurrentMode != ExperimentMode.ProposedC
                || (targetPos - m_LastSolvedInputPos).sqrMagnitude >= ReSolveMoveThresholdSq
                || Mathf.Abs(Mathf.DeltaAngle(targetRot.eulerAngles.y, m_LastSolvedYaw)) > 0.5f
                || modeSwitcher.CurrentMode != m_LastSolvedMode
                || m_LastSolvedItemKey != id;

            if (shouldSolve)
            {
                WorldOBB testObb = OBBTransformHelper.FromPose(new Vector3(targetPos.x, hostY, targetPos.z), targetRot, m_SelectedPlacedMeta.localCenter, m_SelectedPlacedMeta.halfExtents);
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _);

                m_LastEval = solver.EvaluatePlacement(
                    modeSwitcher.CurrentMode,
                    targetPos,
                    targetRot,
                    m_SelectedPlacedMeta,
                    hostY,
                    "HorizontalUp",
                    boundaryPoly,
                    m_AllObstacleOBBs,
                    ignoreInstanceId: id,
                    depthClear: depthClear);

                m_LastSolvedInputPos = targetPos;
                m_LastSolvedYaw = targetRot.eulerAngles.y;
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

        private void UpdatePreviewFromScreenCenterOrTouch()
        {
            if (raycastManager == null || solver == null || m_PreviewObject == null)
                return;

            Vector2 sampleScreenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (Input.touchCount == 1)
            {
                Touch t = Input.GetTouch(0);
                if (!IsTouchInHudArea(t.position) && !IsPointerOverUI(t.fingerId))
                    sampleScreenPos = t.position;
            }

            if (!raycastManager.Raycast(sampleScreenPos, m_Hits, TrackableType.PlaneWithinPolygon))
            {
                m_HasValidPreviewTarget = false;
                SetPreviewVisible(false);
                return;
            }

            ARRaycastHit hit = m_Hits[0];
            m_LastHitPlane = hit.trackable as ARPlane;
            float hostY = (roomModel != null && roomModel.IsRoomClosed)
                ? roomModel.MedianFloorY
                : (m_LastHitPlane != null ? m_LastHitPlane.transform.position.y : hit.pose.position.y);
            string surfaceType = RoomPlaneTracker.GetSurfaceTypeName(m_LastHitPlane);
            IReadOnlyList<Vector2> boundaryPoly = ResolveActiveBoundary(m_LastHitPlane);

            Quaternion rot = Quaternion.Euler(0f, m_PreviewYawDeg, 0f);
            Vector3 inputPos = hit.pose.position;

            // Mode C: chi quet lai solver khi vi tri thay doi > 1cm hoac xoay > 0.5 do (giam tai CPU)
            bool needSolve = modeSwitcher.CurrentMode != ExperimentMode.ProposedC
                || (inputPos - m_LastSolvedInputPos).sqrMagnitude >= ReSolveMoveThresholdSq
                || Mathf.Abs(Mathf.DeltaAngle(m_PreviewYawDeg, m_LastSolvedYaw)) > 0.5f
                || modeSwitcher.CurrentMode != m_LastSolvedMode
                || m_LastSolvedItemKey != -1
                || !m_HasValidPreviewTarget;

            if (needSolve)
            {
                WorldOBB testObb = OBBTransformHelper.FromPose(new Vector3(inputPos.x, hostY, inputPos.z), rot, m_PreviewMeta.localCenter, m_PreviewMeta.halfExtents);
                bool depthClear = roomModel == null || roomModel.CheckDepthObstacleClearance(testObb, arCamera, occlusionManager, out _);

                m_LastEval = solver.EvaluatePlacement(
                    modeSwitcher.CurrentMode,
                    inputPos,
                    rot,
                    m_PreviewMeta,
                    hostY,
                    surfaceType,
                    boundaryPoly,
                    m_AllObstacleOBBs,
                    ignoreInstanceId: -1,
                    depthClear: depthClear);

                m_LastSolvedInputPos = inputPos;
                m_LastSolvedYaw = m_PreviewYawDeg;
                m_LastSolvedMode = modeSwitcher.CurrentMode;
                m_LastSolvedItemKey = -1;

                if (metricsLogger != null)
                    metricsLogger.RecordSolverStep(m_LastEval.SolveTimeMs);
            }

            m_HasValidPreviewTarget = true;
            SetPreviewVisible(true);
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
                if (hitPlane != null)
                {
                    planeTracker.GetPlaneBoundaryXZ(hitPlane, m_HostPlaneBoundary);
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
        }

        private void RebuildPreviewObject()
        {
            if (m_PreviewObject != null)
                Destroy(m_PreviewObject);

            m_PreviewObject = InstantiateCurrentFurniture(Vector3.zero, Quaternion.identity, isPreview: true);
            m_PreviewMeta = m_PreviewObject.GetComponent<FurnitureMetadata>();
            // Tat collider o preview de khong chan tia Physics.Raycast chon vat da dat
            foreach (var col in m_PreviewObject.GetComponentsInChildren<Collider>())
                col.enabled = false;
            SetPreviewVisible(false);
        }

        private GameObject InstantiateCurrentFurniture(Vector3 pos, Quaternion rot, bool isPreview)
        {
            if (furniturePrefabs.Count > 0 && m_SelectedCatalogIndex < furniturePrefabs.Count && furniturePrefabs[m_SelectedCatalogIndex] != null)
            {
                GameObject inst = Instantiate(furniturePrefabs[m_SelectedCatalogIndex], pos, rot);
                inst.name = isPreview ? "FurniturePreview" : $"{furniturePrefabs[m_SelectedCatalogIndex].name}_{m_PlacedObjects.Count + 1}";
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
                fallback.transform.localScale = itemMeta.real_dimensions_m.ToVector3();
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

        private static bool IsTouchInHudArea(Vector2 screenPos)
        {
            // Khong bat raycast tai vung thanh trang thai tren va cum nut bam duoi
            float h = Screen.height;
            return screenPos.y < h * 0.22f || screenPos.y > h * 0.86f;
        }

        private static bool IsPointerOverUI(int fingerId)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(fingerId);
        }
    }
}
