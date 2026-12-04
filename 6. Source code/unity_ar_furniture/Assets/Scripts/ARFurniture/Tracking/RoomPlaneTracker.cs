using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARFurniture.Tracking
{
    /// <summary>
    /// Cong doan 2: Theo doi va phan loai mat phang ngang (san) / mat phang dung (tuong)
    /// tu ARPlaneManager (AR Foundation 6, tuong thich ARFeatheredPlaneMeshVisualizer).
    /// Trich xuat da giac bien san B_floor o toa do the gioi (X, Z) cho FloorBoundaryChecker.
    /// </summary>
    public class RoomPlaneTracker : MonoBehaviour
    {
        [SerializeField] private ARPlaneManager planeManager;

        [Tooltip("Dien tich toi thieu (m^2) de mot mat phang ngang duoc coi la san chinh.")]
        [SerializeField] private float minFloorArea = 0.25f;

        private readonly List<ARPlane> m_HorizontalPlanes = new List<ARPlane>();
        private readonly List<ARPlane> m_VerticalPlanes = new List<ARPlane>();
        private readonly List<Vector2> m_PrimaryFloorBoundaryXZ = new List<Vector2>();

        public ARPlane PrimaryFloorPlane { get; private set; }
        public float FloorY => PrimaryFloorPlane != null ? PrimaryFloorPlane.transform.position.y : 0f;
        public IReadOnlyList<Vector2> PrimaryFloorBoundaryXZ => m_PrimaryFloorBoundaryXZ;
        public IReadOnlyList<ARPlane> VerticalWallPlanes => m_VerticalPlanes;

        private void Awake()
        {
            if (planeManager == null)
                planeManager = FindAnyObjectByType<ARPlaneManager>();
        }

        private void OnEnable()
        {
            if (planeManager != null)
                planeManager.trackablesChanged.AddListener(OnPlanesChanged);
        }

        private void OnDisable()
        {
            if (planeManager != null)
                planeManager.trackablesChanged.RemoveListener(OnPlanesChanged);
        }

        private void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            RefreshPlaneLists();
        }

        /// <summary>
        /// Cap nhat danh sach san/tuong va chon mat phang ngang lon nhat (hoac thap nhat) lam san chinh.
        /// </summary>
        public void RefreshPlaneLists()
        {
            m_HorizontalPlanes.Clear();
            m_VerticalPlanes.Clear();
            if (planeManager == null) return;

            ARPlane bestFloor = null;
            float bestScore = -1f;

            foreach (var plane in planeManager.trackables)
            {
                if (plane == null || plane.trackingState == TrackingState.None)
                    continue;

                if (plane.alignment == PlaneAlignment.HorizontalUp)
                {
                    m_HorizontalPlanes.Add(plane);
                    float area = plane.size.x * plane.size.y;
                    if (area >= minFloorArea && area > bestScore)
                    {
                        bestScore = area;
                        bestFloor = plane;
                    }
                }
                else if (plane.alignment == PlaneAlignment.Vertical)
                {
                    m_VerticalPlanes.Add(plane);
                }
            }

            PrimaryFloorPlane = bestFloor;
            UpdateFloorBoundaryPolygon(PrimaryFloorPlane);
        }

        /// <summary>
        /// Chuyen da giac bien cuc bo ARPlane.boundary sang toa do the gioi (X, Z) cho Thuat toan 3.3.
        /// </summary>
        public void UpdateFloorBoundaryPolygon(ARPlane plane)
        {
            m_PrimaryFloorBoundaryXZ.Clear();
            if (plane == null) return;

            var boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return;

            Transform planeTr = plane.transform;
            for (int i = 0; i < boundary.Length; i++)
            {
                // ARPlane.boundary luu toa do 2D cuc bo (x, z) tren mat phang y = 0 cua plane
                Vector3 localPt = new Vector3(boundary[i].x, 0f, boundary[i].y);
                Vector3 worldPt = planeTr.TransformPoint(localPt);
                m_PrimaryFloorBoundaryXZ.Add(new Vector2(worldPt.x, worldPt.z));
            }
        }

        /// <summary>
        /// Lay da giac bien XZ cua mot mat phang cu the (dung khi tia Raycast trung mat phang khac san chinh).
        /// </summary>
        public void GetPlaneBoundaryXZ(ARPlane plane, List<Vector2> outPoly)
        {
            outPoly.Clear();
            if (plane == null) return;

            var boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return;

            Transform planeTr = plane.transform;
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector3 worldPt = planeTr.TransformPoint(new Vector3(boundary[i].x, 0f, boundary[i].y));
                outPoly.Add(new Vector2(worldPt.x, worldPt.z));
            }
        }

        public static string GetSurfaceTypeName(ARPlane plane)
        {
            if (plane == null) return "Unknown";
            return plane.alignment switch
            {
                PlaneAlignment.HorizontalUp => "HorizontalUp",
                PlaneAlignment.HorizontalDown => "HorizontalDown",
                PlaneAlignment.Vertical => "Vertical",
                _ => "Other"
            };
        }
    }
}

