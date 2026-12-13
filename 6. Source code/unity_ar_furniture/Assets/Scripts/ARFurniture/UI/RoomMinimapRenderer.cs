using System.Collections.Generic;
using UnityEngine;
using ARFurniture.Geometry;
using ARFurniture.Placement;
using ARFurniture.Tracking;

namespace ARFurniture.UI
{
    /// <summary>
    /// Ban do mat bang 2D thu nho (Top-Down Orthographic Projection) cho che do Dung Phong S:
    /// Ve thoi gian thuc da giac san B_room, cac goc da cham, vung cam do that (do), lan di 0.9m (vang),
    /// do ao da dat va mui ten vi tri/huong nhin cua camera nguoi dung.
    /// </summary>
    public class RoomMinimapRenderer
    {
        private const int TexSize = 220;
        private readonly Texture2D m_Texture;
        private readonly Color32[] m_Pixels;
        private readonly Color32[] m_BgCache;

        private static readonly Color32 ColBg       = new Color32(13, 18, 28, 225);
        private static readonly Color32 ColGrid     = new Color32(255, 255, 255, 16);
        private static readonly Color32 ColRoomFill = new Color32(16, 185, 129, 46);
        private static readonly Color32 ColRoomEdge = new Color32(16, 210, 145, 255);
        private static readonly Color32 ColCorner   = new Color32(255, 255, 255, 255);
        private static readonly Color32 ColForbid   = new Color32(239, 68, 68, 120);
        private static readonly Color32 ColForbidEd = new Color32(255, 92, 92, 240);
        private static readonly Color32 ColWalkway  = new Color32(245, 158, 11, 115);
        private static readonly Color32 ColWalkEd   = new Color32(252, 195, 58, 240);
        private static readonly Color32 ColPlaced   = new Color32(148, 197, 255, 130);
        private static readonly Color32 ColCamCone  = new Color32(56, 189, 248, 110);
        private static readonly Color32 ColCamDot   = new Color32(56, 189, 248, 255);

        public Texture2D Texture => m_Texture;
        public string RoomDimensionsLabel { get; private set; } = "2D Top-Down";

        public RoomMinimapRenderer()
        {
            m_Texture = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            m_Pixels = new Color32[TexSize * TexSize];
            m_BgCache = new Color32[TexSize * TexSize];
            BuildGridBackground();
        }

        public void Dispose()
        {
            if (m_Texture != null)
                Object.Destroy(m_Texture);
        }

        private void BuildGridBackground()
        {
            for (int y = 0; y < TexSize; y++)
            {
                bool gy = (y % 28) == 0;
                for (int x = 0; x < TexSize; x++)
                {
                    bool gx = (x % 28) == 0;
                    m_BgCache[y * TexSize + x] = (gx || gy) ? AlphaBlend(ColBg, ColGrid) : ColBg;
                }
            }
        }

        public void Render(RoomModelBuilder roomModel, Camera arCamera, IReadOnlyList<PlacedItemOBB> placedItems)
        {
            System.Array.Copy(m_BgCache, m_Pixels, m_Pixels.Length);

            IReadOnlyList<Vector2> corners = roomModel != null ? roomModel.RawRoomCornersXZ : null;
            IReadOnlyList<PlacedItemOBB> obstacles = roomModel != null ? roomModel.StaticObstacles : null;
            bool closed = roomModel != null && roomModel.IsRoomClosed;

            // Tinh khung bao tu dong gom goc phong, vat can va vi tri camera
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            bool hasBounds = false;

            void Encapsulate(float x, float z)
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
                hasBounds = true;
            }

            if (corners != null)
            {
                for (int i = 0; i < corners.Count; i++)
                    Encapsulate(corners[i].x, corners[i].y);
            }
            if (obstacles != null)
            {
                for (int i = 0; i < obstacles.Count; i++)
                {
                    Vector3 c = obstacles[i].Obb.Center;
                    float r = Mathf.Max(obstacles[i].Obb.HalfExtents.x, obstacles[i].Obb.HalfExtents.z);
                    Encapsulate(c.x - r, c.z - r);
                    Encapsulate(c.x + r, c.z + r);
                }
            }
            if (arCamera != null)
            {
                Vector3 cp = arCamera.transform.position;
                Encapsulate(cp.x, cp.z);
            }

            if (!hasBounds)
            {
                minX = -2f; maxX = 2f; minZ = -2f; maxZ = 2f;
            }

            float rawW = Mathf.Max(0.1f, maxX - minX);
            float rawH = Mathf.Max(0.1f, maxZ - minZ);
            RoomDimensionsLabel = (corners != null && corners.Count >= 3)
                ? $"2D · {rawW:F1}×{rawH:F1}m"
                : "2D Top-Down";

            float span = Mathf.Max(2.2f, Mathf.Max(rawW, rawH) * 1.28f);
            float cx = 0.5f * (minX + maxX);
            float cz = 0.5f * (minZ + maxZ);
            float scale = (TexSize - 28f) / span;

            Vector2Int ToPx(float wx, float wz)
            {
                int px = Mathf.RoundToInt(TexSize * 0.5f + (wx - cx) * scale);
                int py = Mathf.RoundToInt(TexSize * 0.5f + (wz - cz) * scale);
                return new Vector2Int(px, py);
            }

            // 1. To nen da giac san phong B_room
            if (corners != null && corners.Count >= 3)
            {
                FillPolygonXZ(corners, ToPx, ColRoomFill);
            }

            // 2. Ve cac vung cam (do) va lan di 0.9m (vang)
            if (obstacles != null)
            {
                for (int i = 0; i < obstacles.Count; i++)
                {
                    Color32 fill = obstacles[i].IsWalkway ? ColWalkway : ColForbid;
                    Color32 edge = obstacles[i].IsWalkway ? ColWalkEd : ColForbidEd;
                    DrawObbFootprint(obstacles[i].Obb, ToPx, fill, edge);
                }
            }

            // 3. Ve cac mon noi that ao da dat
            if (placedItems != null)
            {
                for (int i = 0; i < placedItems.Count; i++)
                {
                    if (placedItems[i].IsRealObstacle) continue;
                    DrawObbFootprint(placedItems[i].Obb, ToPx, ColPlaced, ColCorner);
                }
            }

            // 4. Ve canh tuong B_room va cac nut goc
            if (corners != null && corners.Count >= 1)
            {
                int segCount = closed ? corners.Count : corners.Count - 1;
                for (int i = 0; i < segCount; i++)
                {
                    Vector2Int a = ToPx(corners[i].x, corners[i].y);
                    Vector2Int b = ToPx(corners[(i + 1) % corners.Count].x, corners[(i + 1) % corners.Count].y);
                    DrawThickLine(a.x, a.y, b.x, b.y, 2, ColRoomEdge);
                }
                for (int i = 0; i < corners.Count; i++)
                {
                    Vector2Int p = ToPx(corners[i].x, corners[i].y);
                    DrawDisc(p.x, p.y, 4, ColRoomEdge);
                    DrawDisc(p.x, p.y, 2, ColCorner);
                }
            }

            // 5. Ve diem pending (neu dang cham diem 1 cua vung cam / lan di)
            if (roomModel != null && roomModel.HasPendingSecondTap)
            {
                Vector3 pend = roomModel.PendingFirstCorner;
                Vector2Int pp = ToPx(pend.x, pend.z);
                DrawDisc(pp.x, pp.y, 5, ColWalkEd);
            }

            // 6. Ve hinh quat huong nhin & vi tri camera nguoi dung
            if (arCamera != null)
            {
                Vector3 cp = arCamera.transform.position;
                Vector3 fwd = arCamera.transform.forward;
                Vector2 fXZ = new Vector2(fwd.x, fwd.z);
                if (fXZ.sqrMagnitude < 1e-4f) fXZ = Vector2.up;
                fXZ.Normalize();
                Vector2Int cPx = ToPx(cp.x, cp.z);

                float coneLen = 22f;
                Vector2 leftDir = Rotate2D(fXZ, 26f);
                Vector2 rightDir = Rotate2D(fXZ, -26f);
                DrawThickLine(cPx.x, cPx.y, cPx.x + Mathf.RoundToInt(leftDir.x * coneLen), cPx.y + Mathf.RoundToInt(leftDir.y * coneLen), 1, ColCamCone);
                DrawThickLine(cPx.x, cPx.y, cPx.x + Mathf.RoundToInt(rightDir.x * coneLen), cPx.y + Mathf.RoundToInt(rightDir.y * coneLen), 1, ColCamCone);
                DrawThickLine(cPx.x, cPx.y, cPx.x + Mathf.RoundToInt(fXZ.x * (coneLen * 0.85f)), cPx.y + Mathf.RoundToInt(fXZ.y * (coneLen * 0.85f)), 2, ColCamDot);
                DrawDisc(cPx.x, cPx.y, 5, ColCorner);
                DrawDisc(cPx.x, cPx.y, 3, ColCamDot);
            }

            m_Texture.SetPixels32(m_Pixels);
            m_Texture.Apply(false, false);
        }

        private void DrawObbFootprint(in WorldOBB obb, System.Func<float, float, Vector2Int> toPx, Color32 fill, Color32 edge)
        {
            Vector3 ax = obb.AxisX * obb.HalfExtents.x;
            Vector3 az = obb.AxisZ * obb.HalfExtents.z;
            Vector3 c = obb.Center;
            Vector2[] pts =
            {
                new Vector2(c.x - ax.x - az.x, c.z - ax.z - az.z),
                new Vector2(c.x + ax.x - az.x, c.z + ax.z - az.z),
                new Vector2(c.x + ax.x + az.x, c.z + ax.z + az.z),
                new Vector2(c.x - ax.x + az.x, c.z - ax.z + az.z)
            };
            FillPolygonXZ(pts, toPx, fill);
            for (int i = 0; i < 4; i++)
            {
                Vector2Int a = toPx(pts[i].x, pts[i].y);
                Vector2Int b = toPx(pts[(i + 1) % 4].x, pts[(i + 1) % 4].y);
                DrawThickLine(a.x, a.y, b.x, b.y, 1, edge);
            }
        }

        private void FillPolygonXZ(IReadOnlyList<Vector2> poly, System.Func<float, float, Vector2Int> toPx, Color32 col)
        {
            int n = poly.Count;
            if (n < 3) return;
            var px = new Vector2Int[n];
            int minY = TexSize - 1, maxY = 0;
            for (int i = 0; i < n; i++)
            {
                px[i] = toPx(poly[i].x, poly[i].y);
                if (px[i].y < minY) minY = px[i].y;
                if (px[i].y > maxY) maxY = px[i].y;
            }
            minY = Mathf.Clamp(minY, 0, TexSize - 1);
            maxY = Mathf.Clamp(maxY, 0, TexSize - 1);

            var xs = new List<int>(8);
            for (int y = minY; y <= maxY; y++)
            {
                xs.Clear();
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    int yi = px[i].y, yj = px[j].y;
                    if ((yi <= y && yj > y) || (yj <= y && yi > y))
                    {
                        float t = (y - yi) / (float)(yj - yi);
                        xs.Add(Mathf.RoundToInt(px[i].x + t * (px[j].x - px[i].x)));
                    }
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int x0 = Mathf.Clamp(xs[k], 0, TexSize - 1);
                    int x1 = Mathf.Clamp(xs[k + 1], 0, TexSize - 1);
                    int rowOff = y * TexSize;
                    for (int x = x0; x <= x1; x++)
                        m_Pixels[rowOff + x] = AlphaBlend(m_Pixels[rowOff + x], col);
                }
            }
        }

        private void DrawThickLine(int x0, int y0, int x1, int y1, int halfWidth, Color32 col)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            for (int guard = 0; guard < TexSize * 3; guard++)
            {
                for (int oy = -halfWidth; oy <= halfWidth; oy++)
                {
                    int py = y0 + oy;
                    if (py < 0 || py >= TexSize) continue;
                    int row = py * TexSize;
                    for (int ox = -halfWidth; ox <= halfWidth; ox++)
                    {
                        int px = x0 + ox;
                        if (px < 0 || px >= TexSize) continue;
                        m_Pixels[row + px] = AlphaBlend(m_Pixels[row + px], col);
                    }
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        private void DrawDisc(int cx, int cy, int r, Color32 col)
        {
            int r2 = r * r;
            for (int oy = -r; oy <= r; oy++)
            {
                int py = cy + oy;
                if (py < 0 || py >= TexSize) continue;
                int row = py * TexSize;
                for (int ox = -r; ox <= r; ox++)
                {
                    if (ox * ox + oy * oy > r2) continue;
                    int px = cx + ox;
                    if (px < 0 || px >= TexSize) continue;
                    m_Pixels[row + px] = AlphaBlend(m_Pixels[row + px], col);
                }
            }
        }

        private static Vector2 Rotate2D(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static Color32 AlphaBlend(Color32 dst, Color32 src)
        {
            int sa = src.a;
            int inv = 255 - sa;
            byte r = (byte)((src.r * sa + dst.r * inv) / 255);
            byte g = (byte)((src.g * sa + dst.g * inv) / 255);
            byte b = (byte)((src.b * sa + dst.b * inv) / 255);
            byte a = (byte)Mathf.Min(255, sa + (dst.a * inv) / 255);
            return new Color32(r, g, b, a);
        }
    }
}

