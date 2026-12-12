using UnityEngine;
using ARFurniture.Geometry;

namespace ARFurniture.Rendering
{
    /// <summary>
    /// Y3: Ve 3 duong thuoc kich thuoc 3D (Rong W, Sau L, Cao H) truc tiep doc cac canh hop OBB
    /// kem vach dau/cuoi va cung cap toa do diem giua de HUD ve nhan kich thuoc noi theo thoi gian thuc.
    /// </summary>
    public class DimensionGizmoRenderer : MonoBehaviour
    {
        [SerializeField] private float lineWidth = 0.0035f;
        [SerializeField] private float edgeOffsetMeters = 0.09f;
        [SerializeField] private float tickLengthMeters = 0.032f;

        private LineRenderer m_WidthLine;
        private LineRenderer m_DepthLine;
        private LineRenderer m_HeightLine;

        public bool IsVisible { get; private set; }
        public Vector3 WidthLabelWorldPos { get; private set; }
        public Vector3 DepthLabelWorldPos { get; private set; }
        public Vector3 HeightLabelWorldPos { get; private set; }
        public float WidthMeters { get; private set; }
        public float DepthMeters { get; private set; }
        public float HeightMeters { get; private set; }

        private void Awake()
        {
            m_WidthLine = CreateAxisLine("DimLine_Width", new Color(0.18f, 0.86f, 0.98f, 0.95f));
            m_DepthLine = CreateAxisLine("DimLine_Depth", new Color(0.98f, 0.72f, 0.18f, 0.95f));
            m_HeightLine = CreateAxisLine("DimLine_Height", new Color(0.46f, 0.95f, 0.42f, 0.95f));
            Hide();
        }

        public void Hide()
        {
            IsVisible = false;
            if (m_WidthLine != null) m_WidthLine.enabled = false;
            if (m_DepthLine != null) m_DepthLine.enabled = false;
            if (m_HeightLine != null) m_HeightLine.enabled = false;
        }

        public void UpdateForOBB(in WorldOBB obb)
        {
            if (m_WidthLine == null || m_DepthLine == null || m_HeightLine == null)
                return;

            Vector3 bottomCenter = obb.Center - obb.AxisY * obb.HalfExtents.y + Vector3.up * 0.015f;
            Vector3 dx = obb.AxisX * obb.HalfExtents.x;
            Vector3 dz = obb.AxisZ * obb.HalfExtents.z;
            Vector3 dy = obb.AxisY * (obb.HalfExtents.y * 2f);

            // 1. Chieu rong W doc canh truoc (+Z) dich ra ngoai edgeOffsetMeters
            Vector3 wStart = bottomCenter - dx + dz + obb.AxisZ * edgeOffsetMeters;
            Vector3 wEnd = bottomCenter + dx + dz + obb.AxisZ * edgeOffsetMeters;
            SetBracketLine(m_WidthLine, wStart, wEnd, obb.AxisZ * tickLengthMeters);
            WidthLabelWorldPos = 0.5f * (wStart + wEnd) + obb.AxisZ * 0.04f;
            WidthMeters = obb.HalfExtents.x * 2f;

            // 2. Chieu sau L doc canh phai (+X) dich ra ngoai edgeOffsetMeters
            Vector3 dStart = bottomCenter + dx - dz + obb.AxisX * edgeOffsetMeters;
            Vector3 dEnd = bottomCenter + dx + dz + obb.AxisX * edgeOffsetMeters;
            SetBracketLine(m_DepthLine, dStart, dEnd, obb.AxisX * tickLengthMeters);
            DepthLabelWorldPos = 0.5f * (dStart + dEnd) + obb.AxisX * 0.04f;
            DepthMeters = obb.HalfExtents.z * 2f;

            // 3. Chieu cao H doc canh dung goc phai-sau
            Vector3 hStart = bottomCenter + dx - dz + (obb.AxisX - obb.AxisZ).normalized * edgeOffsetMeters;
            Vector3 hEnd = hStart + dy;
            SetBracketLine(m_HeightLine, hStart, hEnd, obb.AxisX * tickLengthMeters);
            HeightLabelWorldPos = 0.5f * (hStart + hEnd) + obb.AxisX * 0.05f;
            HeightMeters = obb.HalfExtents.y * 2f;

            IsVisible = true;
            m_WidthLine.enabled = true;
            m_DepthLine.enabled = true;
            m_HeightLine.enabled = true;
        }

        private static void SetBracketLine(LineRenderer lr, Vector3 a, Vector3 b, Vector3 tickDir)
        {
            Vector3 halfTick = tickDir * 0.5f;
            lr.positionCount = 6;
            lr.SetPosition(0, a - halfTick);
            lr.SetPosition(1, a + halfTick);
            lr.SetPosition(2, a);
            lr.SetPosition(3, b);
            lr.SetPosition(4, b - halfTick);
            lr.SetPosition(5, b + halfTick);
        }

        private LineRenderer CreateAxisLine(string goName, Color col)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.startWidth = lineWidth;
            lr.endWidth = lineWidth;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = col;
            lr.endColor = col;
            lr.enabled = false;
            return lr;
        }
    }
}
