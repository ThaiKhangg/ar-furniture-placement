using UnityEngine;
using UnityEngine.Rendering;
using ARFurniture.Tracking;

namespace ARFurniture.Rendering
{
    /// <summary>
    /// Y1: Mat phang nhan bong do thoi gian thuc trong suot (URP Shadow Catcher) ap sat cao do mat san thuc te.
    /// Phan khong co bong hoan toan trong suot (de lo nen camera AR); phan co bong nhan dung hinh dang
    /// chan ban/ghe/sofa va xoay theo huong den phong Environmental HDR cua ARCore/ARKit.
    /// </summary>
    public class FloorShadowReceiver : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private RoomPlaneTracker planeTracker;
        [SerializeField] private RoomModelBuilder roomModel;
        [SerializeField] private Material shadowReceiverMaterial;
        [SerializeField] private float receiverSizeMeters = 10.0f;
        [SerializeField] private float floorVerticalOffset = 0.001f;

        private GameObject m_ReceiverQuad;

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
            if (planeTracker == null) planeTracker = FindAnyObjectByType<RoomPlaneTracker>();
            if (roomModel == null) roomModel = FindAnyObjectByType<RoomModelBuilder>();
            EnsureReceiverQuad();
        }

        private void LateUpdate()
        {
            if (m_ReceiverQuad == null) return;

            bool hasFloor = (roomModel != null && roomModel.IsRoomClosed)
                || (planeTracker != null && planeTracker.HasFloorPlane);

            if (!hasFloor)
            {
                if (m_ReceiverQuad.activeSelf)
                    m_ReceiverQuad.SetActive(false);
                return;
            }

            if (!m_ReceiverQuad.activeSelf)
                m_ReceiverQuad.SetActive(true);

            float floorY = (roomModel != null && roomModel.IsRoomClosed)
                ? roomModel.MedianFloorY
                : planeTracker.FloorY;

            Vector3 anchorXZ = arCamera != null ? arCamera.transform.position : Vector3.zero;
            m_ReceiverQuad.transform.position = new Vector3(anchorXZ.x, floorY + floorVerticalOffset, anchorXZ.z);
        }

        private void EnsureReceiverQuad()
        {
            if (m_ReceiverQuad != null) return;

            Material mat = shadowReceiverMaterial;
            if (mat == null)
            {
                Shader sh = Shader.Find("ARFurniture/TransparentShadowReceiver");
                if (sh != null)
                    mat = new Material(sh);
            }
            if (mat == null) return;

            m_ReceiverQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            m_ReceiverQuad.name = "ARFloorShadowReceiver";
            m_ReceiverQuad.transform.SetParent(transform, false);
            m_ReceiverQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            m_ReceiverQuad.transform.localScale = new Vector3(receiverSizeMeters, receiverSizeMeters, 1f);

            Collider col = m_ReceiverQuad.GetComponent<Collider>();
            if (col != null) Destroy(col);

            MeshRenderer mr = m_ReceiverQuad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            m_ReceiverQuad.SetActive(false);
        }
    }
}
