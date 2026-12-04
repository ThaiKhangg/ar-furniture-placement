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
    /// Bo dieu khien chinh cua ung dung AR noi that:
    /// Ke thua luong dat vat the va gan ARAnchor tu ARPlaceObject.cs & ARPlaceAnchor.cs (arfoundation-samples),
    /// tich hop kiem tra rang buoc OBB-SAT / bien san / goi y cuc bo (Proposed B & C),
    /// ve khung canh bao xanh/do va dieu phoi thuoc do AR Ruler.
    /// </summary>
    public class FurniturePlacementController : MonoBehaviour
    {
        [Header("Thanh phan AR Foundation")]
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private RoomPlaneTracker planeTracker;
        [SerializeField] private ConstraintPlacementSolver solver;
        [SerializeField] private ExperimentModeSwitcher modeSwitcher;
        [SerializeField] private ExperimentMetricsLogger metricsLogger;
        [SerializeField] private ARRulerController arRuler;

        [Header("Kho Prefab noi that (co gan FurnitureMetadata)")]
        [SerializeField] private List<GameObject> furniturePrefabs = new List<GameObject>();

        [Header("Mau khung canh bao OBB")]
        [SerializeField] private Color validBoxColor = new Color(0.10f, 0.78f, 0.38f, 1f);
        [SerializeField] private Color invalidBoxColor = new Color(0.88f, 0.20f, 0.18f, 1f);
        [SerializeField] private Color snappedBoxColor = new Color(0.12f, 0.65f, 0.92f, 1f);

        private readonly List<ARRaycastHit> m_Hits = new List<ARRaycastHit>();
        private readonly List<GameObject> m_PlacedObjects = new List<GameObject>();
        private readonly List<PlacedItemOBB> m_PlacedOBBs = new List<PlacedItemOBB>();
        private readonly List<Vector2> m_HostPlaneBoundary = new List<Vector2>();
        private readonly Vector3[] m_WireCorners = new Vector3[8];

        private FurnitureCatalog m_Catalog;
        private int m_SelectedIndex;
        private float m_PreviewYawDeg;

        private GameObject m_PreviewObject;
        private FurnitureMetadata m_PreviewMeta;
        private LineRenderer m_ObbWireframe;
        private PlacementEvaluation m_LastEval;
        private ARPlane m_LastHitPlane;
        private bool m_HasValidPreviewTarget;

        public int SelectedIndex => m_SelectedIndex;
        public int PlacedCount => m_PlacedObjects.Count;
        public PlacementEvaluation LastEvaluation => m_LastEval;
        public bool HasPreviewTarget => m_HasValidPreviewTarget;

        public string CurrentItemName
        {
            get
            {
                if (furniturePrefabs.Count > 0 && m_SelectedIndex < furniturePrefabs.Count && furniturePrefabs[m_SelectedIndex] != null)
                {
                    var meta = furniturePrefabs[m_SelectedIndex].GetComponent<FurnitureMetadata>();
                    return meta != null ? meta.displayName : furniturePrefabs[m_SelectedIndex].name;
                }
                if (m_Catalog != null && m_Catalog.items.Count > 0)
                    return m_Catalog.items[m_SelectedIndex % m_Catalog.items.Count].name;
                return "Sofa 3 cho";
            }
        }

        private void Awake()
        {
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (anchorManager == null) anchorManager = FindAnyObjectByType<ARAnchorManager>();
            if (planeTracker == null) planeTracker = FindAnyObjectByType<RoomPlaneTracker>();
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

            // Chuyen quyen xu ly cham man hinh cho thuoc do AR Ruler khi bat che do do
            if (modeSwitcher.CurrentTool == InteractionTool.ARRuler)
            {
                SetPreviewVisible(false);
                HandleRulerInput();
                return;
            }

            UpdatePreviewFromScreenCenterOrTouch();
            HandlePlacementTouchInput();
        }

        public void SelectNextFurniture()
        {
            int count = GetCatalogCount();
            if (count == 0) return;
            m_SelectedIndex = (m_SelectedIndex + 1) % count;
            RebuildPreviewObject();
        }

        public void RotatePreview(float deltaDegrees)
        {
            m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg + deltaDegrees, 360f);
        }

        /// <summary>
        /// Xac nhan dat mon do dang xem truoc xuong khong gian AR (co gan ARAnchor).
        /// </summary>
        public bool ConfirmCurrentPlacement()
        {
            if (!m_HasValidPreviewTarget || m_PreviewObject == null || m_PreviewMeta == null)
                return false;

            ExperimentMode mode = modeSwitcher.CurrentMode;

            // Proposed B & C: khoa dat neu vi pham rang buoc cung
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

            if (metricsLogger != null)
            {
                metricsLogger.RecordConfirmedPlacement(
                    m_LastEval.HasCollision,
                    m_LastEval.IsOutOfBounds,
                    m_LastEval.WasAutoSnapped);
            }
            return true;
        }

        public void UndoLastPlaced()
        {
            if (m_PlacedObjects.Count == 0) return;
            int last = m_PlacedObjects.Count - 1;
            if (m_PlacedObjects[last] != null)
                Destroy(m_PlacedObjects[last]);
            m_PlacedObjects.RemoveAt(last);
            RebuildPlacedOBBList();
        }

        public void ClearAllPlaced()
        {
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                if (m_PlacedObjects[i] != null)
                    Destroy(m_PlacedObjects[i]);
            }
            m_PlacedObjects.Clear();
            m_PlacedOBBs.Clear();
        }

        private void HandleRulerInput()
        {
            if (arRuler == null) return;
            if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                Touch touch = Input.GetTouch(0);
                if (!IsPointerOverUI(touch.fingerId))
                    arRuler.TryPickScreenPoint(touch.position);
            }
        }

        private void HandlePlacementTouchInput()
        {
            if (Input.touchCount == 2)
            {
                // Xoay 2 ngon tay quanh truc thang dung Y
                Touch t0 = Input.GetTouch(0);
                Touch t1 = Input.GetTouch(1);
                Vector2 prevDir = (t1.position - t1.deltaPosition) - (t0.position - t0.deltaPosition);
                Vector2 currDir = t1.position - t0.position;
                float angleDelta = Vector2.SignedAngle(prevDir, currDir);
                m_PreviewYawDeg = Mathf.Repeat(m_PreviewYawDeg - angleDelta, 360f);
            }
        }

        private void UpdatePreviewFromScreenCenterOrTouch()
        {
            if (raycastManager == null || solver == null || m_PreviewObject == null)
                return;

            Vector2 sampleScreenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (Input.touchCount == 1)
            {
                Touch t = Input.GetTouch(0);
                if (!IsPointerOverUI(t.fingerId))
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
            float hostY = m_LastHitPlane != null ? m_LastHitPlane.transform.position.y : hit.pose.position.y;
            string surfaceType = RoomPlaneTracker.GetSurfaceTypeName(m_LastHitPlane);

            IReadOnlyList<Vector2> boundaryPoly = null;
            if (planeTracker != null)
            {
                if (m_LastHitPlane != null)
                {
                    planeTracker.GetPlaneBoundaryXZ(m_LastHitPlane, m_HostPlaneBoundary);
                    boundaryPoly = m_HostPlaneBoundary;
                }
                else
                {
                    boundaryPoly = planeTracker.PrimaryFloorBoundaryXZ;
                }
            }

            Quaternion rot = Quaternion.Euler(0f, m_PreviewYawDeg, 0f);
            m_LastEval = solver.EvaluatePlacement(
                modeSwitcher.CurrentMode,
                hit.pose.position,
                rot,
                m_PreviewMeta,
                hostY,
                surfaceType,
                boundaryPoly,
                m_PlacedOBBs);

            if (metricsLogger != null)
                metricsLogger.RecordSolverStep(m_LastEval.SolveTimeMs);

            m_HasValidPreviewTarget = true;
            SetPreviewVisible(true);
            m_PreviewObject.transform.SetPositionAndRotation(m_LastEval.SuggestedPosition, m_LastEval.FinalRotation);

            WorldOBB previewObb = OBBTransformHelper.FromTransform(m_PreviewObject.transform, m_PreviewMeta);
            Color boxCol = modeSwitcher.CurrentMode == ExperimentMode.BaselineA
                ? validBoxColor
                : (!m_LastEval.IsValid ? invalidBoxColor : (m_LastEval.WasAutoSnapped ? snappedBoxColor : validBoxColor));
            DrawWireframeOBB(previewObb, boxCol);
        }

        private void RebuildPreviewObject()
        {
            if (m_PreviewObject != null)
                Destroy(m_PreviewObject);

            m_PreviewObject = InstantiateCurrentFurniture(Vector3.zero, Quaternion.identity, isPreview: true);
            m_PreviewMeta = m_PreviewObject.GetComponent<FurnitureMetadata>();
            SetPreviewVisible(false);
        }

        private GameObject InstantiateCurrentFurniture(Vector3 pos, Quaternion rot, bool isPreview)
        {
            GameObject instance;
            if (furniturePrefabs.Count > 0 && m_SelectedIndex < furniturePrefabs.Count && furniturePrefabs[m_SelectedIndex] != null)
            {
                instance = Instantiate(furniturePrefabs[m_SelectedIndex], pos, rot);
                if (instance.GetComponent<FurnitureMetadata>() == null)
                    instance.AddComponent<FurnitureMetadata>();
            }
            else
            {
                // Du phong khoi noi that dung kich thuoc thuc tu Metadata JSON khi chua gan Prefab thu cong
                FurnitureItemMetadata meta = (m_Catalog != null && m_Catalog.items.Count > 0)
                    ? m_Catalog.items[m_SelectedIndex % m_Catalog.items.Count]
                    : null;

                instance = new GameObject(meta != null ? meta.id : "FurnitureItem");
                instance.transform.SetPositionAndRotation(pos, rot);
                FurnitureMetadata comp = instance.AddComponent<FurnitureMetadata>();
                if (meta != null) comp.ApplyFromMetadata(meta);

                GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "FallbackBox";
                visual.transform.SetParent(instance.transform, false);
                visual.transform.localPosition = comp.localCenter;
                visual.transform.localScale = comp.halfExtents * 2f;
                Destroy(visual.GetComponent<Collider>());

                if (meta != null && !string.IsNullOrEmpty(meta.model_glb))
                    LoadGlbVisualAsync(meta.model_glb, instance.transform, visual);
            }

            if (isPreview)
            {
                instance.name += "_Preview";
                foreach (var col in instance.GetComponentsInChildren<Collider>())
                    col.enabled = false;
            }
            return instance;
        }

        private async void LoadGlbVisualAsync(string relativeGlbPath, Transform parent, GameObject fallbackBox)
        {
            bool ok = await GltfRuntimeLoader.TryLoadGlbIntoParent(relativeGlbPath, parent);
            if (ok && fallbackBox != null)
                Destroy(fallbackBox);
        }

        private void AttachARAnchor(GameObject target, ARPlane plane, Pose pose)
        {
            if (anchorManager == null) return;

            // Theo mau ARPlaceAnchor.cs trong arfoundation-samples
            if (plane != null && anchorManager.descriptor != null && anchorManager.descriptor.supportsTrackableAttachments)
            {
                ARAnchor anchor = anchorManager.AttachAnchor(plane, pose);
                if (anchor != null)
                    target.transform.SetParent(anchor.transform, true);
            }
            else
            {
                if (target.GetComponent<ARAnchor>() == null)
                    target.AddComponent<ARAnchor>();
            }
        }

        private void RebuildPlacedOBBList()
        {
            m_PlacedOBBs.Clear();
            for (int i = 0; i < m_PlacedObjects.Count; i++)
            {
                GameObject obj = m_PlacedObjects[i];
                if (obj == null) continue;
                FurnitureMetadata meta = obj.GetComponent<FurnitureMetadata>();
                if (meta == null) continue;

                m_PlacedOBBs.Add(new PlacedItemOBB
                {
                    InstanceId = obj.GetInstanceID(),
                    Obb = OBBTransformHelper.FromTransform(obj.transform, meta),
                    ClearanceFrontMeters = meta.clearanceFrontMeters
                });
            }
        }

        private int GetCatalogCount()
        {
            if (furniturePrefabs.Count > 0) return furniturePrefabs.Count;
            if (m_Catalog != null && m_Catalog.items.Count > 0) return m_Catalog.items.Count;
            return 1;
        }

        private void CreateWireframeRenderer()
        {
            GameObject wfObj = new GameObject("OBBWireframe");
            wfObj.transform.SetParent(transform, false);
            m_ObbWireframe = wfObj.AddComponent<LineRenderer>();
            m_ObbWireframe.startWidth = 0.008f;
            m_ObbWireframe.endWidth = 0.008f;
            m_ObbWireframe.useWorldSpace = true;
            m_ObbWireframe.material = new Material(Shader.Find("Sprites/Default"));
            m_ObbWireframe.positionCount = 0;
        }

        private void DrawWireframeOBB(in WorldOBB obb, Color color)
        {
            if (m_ObbWireframe == null) return;
            obb.GetAllCorners3D(m_WireCorners);

            // Ve chu trinh khep kin gom day, dinh va 4 canh dung
            Vector3[] path =
            {
                m_WireCorners[0], m_WireCorners[1], m_WireCorners[2], m_WireCorners[3], m_WireCorners[0],
                m_WireCorners[4], m_WireCorners[5], m_WireCorners[1], m_WireCorners[5],
                m_WireCorners[6], m_WireCorners[2], m_WireCorners[6],
                m_WireCorners[7], m_WireCorners[3], m_WireCorners[7], m_WireCorners[4]
            };

            m_ObbWireframe.positionCount = path.Length;
            m_ObbWireframe.SetPositions(path);
            m_ObbWireframe.startColor = color;
            m_ObbWireframe.endColor = color;
        }

        private void SetPreviewVisible(bool visible)
        {
            if (m_PreviewObject != null && m_PreviewObject.activeSelf != visible)
                m_PreviewObject.SetActive(visible);
            if (m_ObbWireframe != null)
                m_ObbWireframe.enabled = visible;
        }

        private static bool IsPointerOverUI(int fingerId)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(fingerId);
        }
    }
}
