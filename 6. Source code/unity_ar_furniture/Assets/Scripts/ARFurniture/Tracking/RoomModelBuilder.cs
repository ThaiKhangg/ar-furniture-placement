using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using ARFurniture.Geometry;
using ARFurniture.Placement;

namespace ARFurniture.Tracking
{
    [Serializable]
    public struct SerializableRoomObstacle
    {
        public float cx, cy, cz;
        public float ex, ey, ez;
        public float yawDeg;
        public bool isWalkway;
    }

    [Serializable]
    public class SerializableRoomModel
    {
        public float floorY;
        public bool isClosed;
        public List<float> cornerX = new List<float>();
        public List<float> cornerZ = new List<float>();
        public List<SerializableRoomObstacle> obstacles = new List<SerializableRoomObstacle>();
    }

    /// <summary>
    /// Cong doan 3 - Mo hinh hoa khong gian phong S:
    /// 1. Ve da giac tuong phong B_room tu cac diem cham goc san (do cao san = trung vi y).
    /// 2. Danh dau vung cam cho do dac that (giuong, tu that) bang 2 goc cheo -> OBB tinh (isReal = true).
    /// 3. Danh dau lan di 0.9m tu cua vao phong bang 2 diem -> OBB hanh lang (isWalkway = true).
    /// 4. Luu/nap mo hinh phong S ra tep JSON de tai su dung giua cac phien do A/B/C.
    /// 5. Ho tro kiem tra va cham vat that bang bo phieu 8 goc OBB tren ARCore Depth API (V >= 5, tau = 4cm).
    /// </summary>
    public class RoomModelBuilder : MonoBehaviour
    {
        [Header("Tham so mo hinh phong S")]
        [SerializeField] private float forbiddenZoneHeight = 1.80f;
        [SerializeField] private float walkwayWidthMeters = 0.90f;
        [SerializeField] private float depthToleranceMeters = 0.04f;
        [SerializeField] private int depthMinClearCorners = 5;
        [SerializeField] private string roomJsonFileName = "room_model_s.json";

        private enum RoomActionKind { Corner = 0, Obstacle = 1 }

        private readonly List<Vector3> m_RoomCorners3D = new List<Vector3>();
        private readonly List<Vector2> m_RoomPolygonXZ = new List<Vector2>();
        private readonly List<GameObject> m_CornerMarkers = new List<GameObject>();
        private readonly List<PlacedItemOBB> m_StaticObstacles = new List<PlacedItemOBB>();
        private readonly List<SerializableRoomObstacle> m_SerializedObstacles = new List<SerializableRoomObstacle>();
        private readonly List<LineRenderer> m_ObstacleLines = new List<LineRenderer>();
        private readonly List<RoomActionKind> m_ActionHistory = new List<RoomActionKind>();

        private readonly Vector3[] m_CornerBuffer = new Vector3[8];
        private readonly byte[] m_FloatBytes = new byte[4];

        private bool m_HasPendingFirstCorner;
        private Vector3 m_PendingFirstCorner;
        private float m_LastRoomTapTime = -10f;
        private LineRenderer m_RoomOutline;
        private GameObject m_PendingMarker;
        private int m_NextStaticId = -1000;
        private const float MinRoomTapIntervalSec = 0.20f;
        public const float RoomDotDiameterMeters = 0.018f;

        public bool IsRoomClosed { get; private set; }
        public float MedianFloorY { get; private set; }
        public int RoomCornerCount => m_RoomCorners3D.Count;
        public int StaticObstacleCount => m_StaticObstacles.Count;
        public bool HasPendingSecondTap => m_HasPendingFirstCorner;
        public bool CanUndo => m_HasPendingFirstCorner || m_StaticObstacles.Count > 0 || m_RoomCorners3D.Count > 0;
        public IReadOnlyList<Vector2> RoomPolygonXZ => IsRoomClosed ? m_RoomPolygonXZ : null;
        public IReadOnlyList<Vector2> RawRoomCornersXZ => m_RoomPolygonXZ;
        public Vector3 PendingFirstCorner => m_PendingFirstCorner;
        public IReadOnlyList<PlacedItemOBB> StaticObstacles => m_StaticObstacles;

        private string JsonPath => Path.Combine(Application.persistentDataPath, roomJsonFileName);

        private void Awake()
        {
            EnsureRoomOutlineRenderer();
        }

        public void AddRoomCorner(Vector3 worldPos)
        {
            if (Application.isPlaying && Time.realtimeSinceStartup - m_LastRoomTapTime < MinRoomTapIntervalSec)
                return;
            m_LastRoomTapTime = Time.realtimeSinceStartup;

            if (IsRoomClosed)
            {
                ClearRoomPolygonOnly();
            }
            m_RoomCorners3D.Add(worldPos);
            m_RoomPolygonXZ.Add(new Vector2(worldPos.x, worldPos.z));
            m_ActionHistory.Add(RoomActionKind.Corner);
            SpawnCornerDotMarker(worldPos);
            MedianFloorY = ComputeMedianY(m_RoomCorners3D);
            UpdateRoomOutlineVisual();
        }

        public bool CloseRoomPolygon()
        {
            if (m_RoomCorners3D.Count < 3)
                return false;

            IsRoomClosed = true;
            MedianFloorY = ComputeMedianY(m_RoomCorners3D);
            UpdateRoomOutlineVisual();
            SaveToJson();
            return true;
        }

        /// <summary>
        /// Cham 2 goc cheo quanh do that de tao OBB vung cam tinh (isReal = true).
        /// </summary>
        public bool AddForbiddenZoneTap(Vector3 worldPos)
        {
            if (Application.isPlaying && Time.realtimeSinceStartup - m_LastRoomTapTime < MinRoomTapIntervalSec)
                return false;
            m_LastRoomTapTime = Time.realtimeSinceStartup;

            if (!m_HasPendingFirstCorner)
            {
                m_PendingFirstCorner = worldPos;
                m_HasPendingFirstCorner = true;
                ShowPendingMarker(worldPos, new Color(0.95f, 0.35f, 0.15f, 1f));
                return false;
            }

            m_HasPendingFirstCorner = false;
            HidePendingMarker();
            AddForbiddenZoneFromCorners(m_PendingFirstCorner, worldPos);
            SaveToJson();
            return true;
        }

        public void AddForbiddenZoneFromCorners(Vector3 cornerA, Vector3 cornerB)
        {
            float baseY = IsRoomClosed ? MedianFloorY : Mathf.Min(cornerA.y, cornerB.y);
            float minX = Mathf.Min(cornerA.x, cornerB.x);
            float maxX = Mathf.Max(cornerA.x, cornerB.x);
            float minZ = Mathf.Min(cornerA.z, cornerB.z);
            float maxZ = Mathf.Max(cornerA.z, cornerB.z);

            float ex = Mathf.Max(0.10f, 0.5f * (maxX - minX));
            float ez = Mathf.Max(0.10f, 0.5f * (maxZ - minZ));
            float ey = 0.5f * forbiddenZoneHeight;

            Vector3 center = new Vector3(0.5f * (minX + maxX), baseY + ey, 0.5f * (minZ + maxZ));
            RegisterStaticObstacle(center, new Vector3(ex, ey, ez), 0f, isWalkway: false);
        }

        /// <summary>
        /// Cham 2 diem tu cua vao phong de tao lan di rong 0.9m.
        /// </summary>
        public bool AddWalkwayTap(Vector3 worldPos)
        {
            if (Application.isPlaying && Time.realtimeSinceStartup - m_LastRoomTapTime < MinRoomTapIntervalSec)
                return false;
            m_LastRoomTapTime = Time.realtimeSinceStartup;

            if (!m_HasPendingFirstCorner)
            {
                m_PendingFirstCorner = worldPos;
                m_HasPendingFirstCorner = true;
                ShowPendingMarker(worldPos, new Color(0.95f, 0.82f, 0.15f, 1f));
                return false;
            }

            m_HasPendingFirstCorner = false;
            HidePendingMarker();
            AddWalkwayFromEndpoints(m_PendingFirstCorner, worldPos);
            SaveToJson();
            return true;
        }

        public void AddWalkwayFromEndpoints(Vector3 startPt, Vector3 endPt)
        {
            float baseY = IsRoomClosed ? MedianFloorY : 0.5f * (startPt.y + endPt.y);
            Vector2 d = new Vector2(endPt.x - startPt.x, endPt.z - startPt.z);
            float length = Mathf.Max(0.30f, d.magnitude);
            float yawDeg = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

            float ey = 1.0f;
            Vector3 center = new Vector3(0.5f * (startPt.x + endPt.x), baseY + ey, 0.5f * (startPt.z + endPt.z));
            Vector3 halfExtents = new Vector3(0.5f * walkwayWidthMeters, ey, 0.5f * length);
            RegisterStaticObstacle(center, halfExtents, yawDeg, isWalkway: true);
        }

        public void CancelPendingTap()
        {
            m_HasPendingFirstCorner = false;
            HidePendingMarker();
        }

        /// <summary>
        /// Hoan tac dung 1 buoc gan nhat trong Phong S (diem dang cho -> vung cam/lan di cuoi -> goc san cuoi).
        /// </summary>
        public bool UndoLastAction(out string feedbackMessage)
        {
            if (m_HasPendingFirstCorner)
            {
                CancelPendingTap();
                feedbackMessage = "Đã hủy điểm đầu đang chờ";
                return true;
            }

            RoomActionKind kind = RoomActionKind.Corner;
            if (m_ActionHistory.Count > 0)
            {
                kind = m_ActionHistory[m_ActionHistory.Count - 1];
                m_ActionHistory.RemoveAt(m_ActionHistory.Count - 1);
            }
            else if (m_StaticObstacles.Count > 0)
            {
                kind = RoomActionKind.Obstacle;
            }
            else if (m_RoomCorners3D.Count == 0)
            {
                feedbackMessage = "Chưa có thao tác nào để hoàn tác";
                return false;
            }

            if (kind == RoomActionKind.Obstacle && m_StaticObstacles.Count > 0)
            {
                int lastObs = m_StaticObstacles.Count - 1;
                bool wasWalkway = m_StaticObstacles[lastObs].IsWalkway;
                m_StaticObstacles.RemoveAt(lastObs);
                if (lastObs < m_SerializedObstacles.Count)
                    m_SerializedObstacles.RemoveAt(lastObs);
                if (lastObs < m_ObstacleLines.Count)
                {
                    if (m_ObstacleLines[lastObs] != null)
                        DestroyObjectSafe(m_ObstacleLines[lastObs].gameObject);
                    m_ObstacleLines.RemoveAt(lastObs);
                }
                if (Application.isPlaying) SaveToJson();
                feedbackMessage = wasWalkway ? "Đã hoàn tác làn đi vừa vẽ" : "Đã hoàn tác vùng cấm vừa vẽ";
                return true;
            }

            if (m_RoomCorners3D.Count > 0)
            {
                int lastCorner = m_RoomCorners3D.Count - 1;
                m_RoomCorners3D.RemoveAt(lastCorner);
                m_RoomPolygonXZ.RemoveAt(lastCorner);
                if (lastCorner < m_CornerMarkers.Count)
                {
                    if (m_CornerMarkers[lastCorner] != null)
                        DestroyObjectSafe(m_CornerMarkers[lastCorner]);
                    m_CornerMarkers.RemoveAt(lastCorner);
                }
                IsRoomClosed = false;
                MedianFloorY = ComputeMedianY(m_RoomCorners3D);
                UpdateRoomOutlineVisual();
                if (Application.isPlaying) SaveToJson();
                feedbackMessage = $"Đã hoàn tác góc sàn (còn {m_RoomCorners3D.Count} góc)";
                return true;
            }

            feedbackMessage = "Chưa có thao tác nào để hoàn tác";
            return false;
        }

        public void ClearAllRoomData()
        {
            ClearRoomPolygonOnly();
            m_StaticObstacles.Clear();
            m_SerializedObstacles.Clear();
            m_ActionHistory.Clear();
            for (int i = 0; i < m_ObstacleLines.Count; i++)
            {
                if (m_ObstacleLines[i] != null)
                    DestroyObjectSafe(m_ObstacleLines[i].gameObject);
            }
            m_ObstacleLines.Clear();
            m_HasPendingFirstCorner = false;
            HidePendingMarker();
            if (Application.isPlaying && File.Exists(JsonPath))
            {
                try { File.Delete(JsonPath); } catch { }
            }
        }

        private void ClearRoomPolygonOnly()
        {
            IsRoomClosed = false;
            m_RoomCorners3D.Clear();
            m_RoomPolygonXZ.Clear();
            for (int i = 0; i < m_CornerMarkers.Count; i++)
            {
                if (m_CornerMarkers[i] != null)
                    DestroyObjectSafe(m_CornerMarkers[i]);
            }
            m_CornerMarkers.Clear();
            m_ActionHistory.RemoveAll(k => k == RoomActionKind.Corner);
            if (m_RoomOutline != null)
                m_RoomOutline.positionCount = 0;
        }

        private static void DestroyObjectSafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void RegisterStaticObstacle(Vector3 center, Vector3 halfExtents, float yawDeg, bool isWalkway)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            WorldOBB obb = new WorldOBB
            {
                Center = center,
                AxisX = rot * Vector3.right,
                AxisY = rot * Vector3.up,
                AxisZ = rot * Vector3.forward,
                HalfExtents = halfExtents
            };

            m_StaticObstacles.Add(new PlacedItemOBB
            {
                InstanceId = m_NextStaticId--,
                Obb = obb,
                ClearanceFrontMeters = 0f,
                ClearanceBackMeters = 0f,
                ClearanceLeftMeters = 0f,
                ClearanceRightMeters = 0f,
                IsRealObstacle = true,
                IsWalkway = isWalkway
            });

            m_SerializedObstacles.Add(new SerializableRoomObstacle
            {
                cx = center.x,
                cy = center.y,
                cz = center.z,
                ex = halfExtents.x,
                ey = halfExtents.y,
                ez = halfExtents.z,
                yawDeg = yawDeg,
                isWalkway = isWalkway
            });
            m_ActionHistory.Add(RoomActionKind.Obstacle);

            CreateObstacleVisual(obb, isWalkway);
        }

        public string ToJson()
        {
            var data = new SerializableRoomModel
            {
                floorY = MedianFloorY,
                isClosed = IsRoomClosed
            };
            for (int i = 0; i < m_RoomPolygonXZ.Count; i++)
            {
                data.cornerX.Add(m_RoomPolygonXZ[i].x);
                data.cornerZ.Add(m_RoomPolygonXZ[i].y);
            }
            data.obstacles.AddRange(m_SerializedObstacles);
            return JsonUtility.ToJson(data, true);
        }

        public bool FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            var data = JsonUtility.FromJson<SerializableRoomModel>(json);
            if (data == null) return false;

            ClearAllRoomData();
            MedianFloorY = data.floorY;
            int n = Mathf.Min(data.cornerX.Count, data.cornerZ.Count);
            for (int i = 0; i < n; i++)
            {
                m_RoomCorners3D.Add(new Vector3(data.cornerX[i], data.floorY, data.cornerZ[i]));
                m_RoomPolygonXZ.Add(new Vector2(data.cornerX[i], data.cornerZ[i]));
            }
            IsRoomClosed = data.isClosed && n >= 3;
            UpdateRoomOutlineVisual();

            if (data.obstacles != null)
            {
                for (int i = 0; i < data.obstacles.Count; i++)
                {
                    var o = data.obstacles[i];
                    RegisterStaticObstacle(
                        new Vector3(o.cx, o.cy, o.cz),
                        new Vector3(o.ex, o.ey, o.ez),
                        o.yawDeg,
                        o.isWalkway);
                }
            }
            return true;
        }

        public void SaveToJson()
        {
            try
            {
                File.WriteAllText(JsonPath, ToJson());
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoomModelBuilder] Khong the luu JSON phong S: {ex.Message}");
            }
        }

        public bool LoadFromJson()
        {
            if (!File.Exists(JsonPath)) return false;
            return FromJson(File.ReadAllText(JsonPath));
        }

        public bool IsDepthApiLive { get; private set; }

        /// <summary>
        /// Kiem tra va cham voi vat the that thong qua ARCore Depth API bang luoi 18 diem 3D ben trong OBB
        /// (luoi 3x3 mat bang x 2 tang do cao 0.25h va 0.65h, cao hon mat san >= 15cm de khong bao nham mat san).
        /// Hop le neu ty le diem bi che khuat ben trong vat the that < 25%.
        /// Tra ve true neu thiet bi khong ho tro Depth API.
        /// </summary>
        public bool CheckDepthObstacleClearance(
            in WorldOBB obb,
            Camera arCamera,
            AROcclusionManager occlusionManager,
            out int clearVotes,
            ARCameraGeometryInfo cameraGeo = null)
        {
            clearVotes = 18;
            if (arCamera == null || occlusionManager == null)
            {
                IsDepthApiLive = false;
                return true;
            }

            if (!occlusionManager.TryAcquireEnvironmentDepthCpuImage(out XRCpuImage depthImage))
            {
                IsDepthApiLive = false;
                return true;
            }

            IsDepthApiLive = true;
            using (depthImage)
            {
                float floorBaseY = obb.Center.y - obb.HalfExtents.y;
                float minSampleY = floorBaseY + 0.15f;
                float[] uSamples = { -0.85f, 0f, 0.85f };
                float[] vSamples = { -0.85f, 0f, 0.85f };
                float[] hFactors = { -0.45f, 0.35f }; // ~27% va ~68% chieu cao OBB

                int visibleSamples = 0;
                int blockedSamples = 0;
                int clearCount = 0;

                for (int hi = 0; hi < hFactors.Length; hi++)
                {
                    Vector3 yOff = obb.AxisY * (obb.HalfExtents.y * hFactors[hi]);
                    for (int ui = 0; ui < uSamples.Length; ui++)
                    {
                        Vector3 xOff = obb.AxisX * (obb.HalfExtents.x * uSamples[ui]);
                        for (int vi = 0; vi < vSamples.Length; vi++)
                        {
                            Vector3 sampleWorld = obb.Center + xOff + yOff + obb.AxisZ * (obb.HalfExtents.z * vSamples[vi]);
                            if (sampleWorld.y < minSampleY)
                                sampleWorld.y = minSampleY;

                            Vector3 vp = arCamera.WorldToViewportPoint(sampleWorld);
                            if (vp.z <= 0.15f || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f)
                            {
                                clearCount++;
                                continue;
                            }

                            visibleSamples++;
                            Matrix4x4 dispMat = cameraGeo != null ? cameraGeo.DisplayMatrix : Matrix4x4.identity;
                            bool hasDisp = cameraGeo != null && cameraGeo.HasDisplayMatrix;
                            if (!ARCameraGeometryInfo.ViewportToDepthPixel(
                                new Vector2(vp.x, vp.y), dispMat, hasDisp, depthImage.width, depthImage.height, out int dx, out int dy))
                            {
                                clearCount++;
                                continue;
                            }
                            float realDepth = SampleDepthPixelMeters(depthImage, dx, dy);

                            // Neu vat the that nam phia truoc diem noi tai cua OBB > 8cm -> nghi ngo va cham vat that
                            if (realDepth > 0.15f && vp.z > realDepth + Mathf.Max(depthToleranceMeters, 0.08f))
                                blockedSamples++;
                            else
                                clearCount++;
                        }
                    }
                }

                clearVotes = clearCount;
                if (visibleSamples == 0)
                    return true;

                int maxAllowedBlocked = Mathf.Max(2, Mathf.FloorToInt(visibleSamples * 0.25f));
                return blockedSamples <= maxAllowedBlocked;
            }
        }

        private float SampleDepthPixelMeters(XRCpuImage depthImage, int x, int y)
        {
            XRCpuImage.Plane plane = depthImage.GetPlane(0);
            int pixelStride = plane.pixelStride;
            int rowStride = plane.rowStride;
            NativeArray<byte> data = plane.data;
            int idx = y * rowStride + x * pixelStride;
            if (idx < 0 || idx + pixelStride > data.Length)
                return 0f;

            if (depthImage.format == XRCpuImage.Format.DepthUint16 && pixelStride >= 2)
            {
                ushort mm = (ushort)(data[idx] | (data[idx + 1] << 8));
                return mm * 0.001f;
            }
            if (depthImage.format == XRCpuImage.Format.DepthFloat32 && pixelStride >= 4)
            {
                m_FloatBytes[0] = data[idx];
                m_FloatBytes[1] = data[idx + 1];
                m_FloatBytes[2] = data[idx + 2];
                m_FloatBytes[3] = data[idx + 3];
                return BitConverter.ToSingle(m_FloatBytes, 0);
            }
            return 0f;
        }

        public static float ComputeMedianY(IReadOnlyList<Vector3> pts)
        {
            if (pts == null || pts.Count == 0) return 0f;
            float[] ys = new float[pts.Count];
            for (int i = 0; i < pts.Count; i++) ys[i] = pts[i].y;
            Array.Sort(ys);
            int mid = ys.Length / 2;
            return (ys.Length % 2 == 1) ? ys[mid] : 0.5f * (ys[mid - 1] + ys[mid]);
        }

        private static Mesh s_PendingDiscMesh;

        private static Mesh GetOrCreatePendingDiscMesh()
        {
            if (s_PendingDiscMesh != null) return s_PendingDiscMesh;
            const int segs = 24;
            Vector3[] verts = new Vector3[segs + 1];
            int[] tris = new int[segs * 3];
            verts[0] = Vector3.zero;
            for (int i = 0; i < segs; i++)
            {
                float a = (2f * Mathf.PI * i) / segs;
                verts[i + 1] = new Vector3(Mathf.Sin(a) * 0.5f, 0f, Mathf.Cos(a) * 0.5f);
                int next = (i + 1) % segs + 1;
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = next;
            }
            s_PendingDiscMesh = new Mesh { name = "RoomPendingDiscMesh" };
            s_PendingDiscMesh.vertices = verts;
            s_PendingDiscMesh.triangles = tris;
            s_PendingDiscMesh.RecalculateNormals();
            s_PendingDiscMesh.RecalculateBounds();
            return s_PendingDiscMesh;
        }

        private GameObject CreatePinDotObject(string objName, Vector3 worldPos, Color dotColor)
        {
            GameObject root = new GameObject(objName);
            root.transform.SetParent(transform, false);
            root.transform.position = worldPos;

            CreatePinLayer(root.transform, "Rim", RoomDotDiameterMeters + 0.004f, 0.007f, new Color(0.05f, 0.08f, 0.16f, 0.85f));
            CreatePinLayer(root.transform, "Dot", RoomDotDiameterMeters,          0.009f, dotColor);
            return root;
        }

        private static void CreatePinLayer(Transform parent, string layerName, float diameter, float yOffset, Color col)
        {
            GameObject disc = new GameObject(layerName);
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, yOffset, 0f);
            disc.transform.localScale = new Vector3(diameter, 1f, diameter);
            MeshFilter mf = disc.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreatePendingDiscMesh();
            MeshRenderer mr = disc.AddComponent<MeshRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            else m.color = col;
            if (m.HasProperty("_Cull")) m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void SpawnCornerDotMarker(Vector3 worldPos)
        {
            if (!Application.isPlaying) return;
            GameObject dot = CreatePinDotObject($"RoomCornerDot_{m_CornerMarkers.Count + 1}", worldPos, new Color(0.14f, 0.90f, 0.96f, 1f));
            m_CornerMarkers.Add(dot);
        }

        private void ShowPendingMarker(Vector3 worldPos, Color col)
        {
            if (!Application.isPlaying) return;
            if (m_PendingMarker == null)
                m_PendingMarker = CreatePinDotObject("RoomPendingCornerMarker", worldPos, col);

            Transform dotTr = m_PendingMarker.transform.Find("Dot");
            MeshRenderer r = dotTr != null ? dotTr.GetComponent<MeshRenderer>() : m_PendingMarker.GetComponent<MeshRenderer>();
            if (r != null && r.sharedMaterial != null)
            {
                if (r.sharedMaterial.HasProperty("_BaseColor")) r.sharedMaterial.SetColor("_BaseColor", col);
                else r.sharedMaterial.color = col;
            }
            m_PendingMarker.transform.position = worldPos;
            m_PendingMarker.SetActive(true);
        }

        private void HidePendingMarker()
        {
            if (m_PendingMarker != null)
                m_PendingMarker.SetActive(false);
        }

        private void EnsureRoomOutlineRenderer()
        {
            if (m_RoomOutline != null || !Application.isPlaying) return;
            GameObject go = new GameObject("RoomBoundaryOutline");
            go.transform.SetParent(transform, false);
            m_RoomOutline = go.AddComponent<LineRenderer>();
            m_RoomOutline.useWorldSpace = true;
            m_RoomOutline.loop = false;
            m_RoomOutline.startWidth = 0.015f;
            m_RoomOutline.endWidth = 0.015f;
            m_RoomOutline.material = new Material(Shader.Find("Sprites/Default"));
            m_RoomOutline.startColor = new Color(0.10f, 0.85f, 0.95f, 1f);
            m_RoomOutline.endColor = new Color(0.10f, 0.85f, 0.95f, 1f);
            m_RoomOutline.positionCount = 0;
        }

        private void UpdateRoomOutlineVisual()
        {
            if (!Application.isPlaying) return;
            EnsureRoomOutlineRenderer();
            if (m_RoomOutline == null) return;

            int n = m_RoomPolygonXZ.Count;
            if (n == 0)
            {
                m_RoomOutline.positionCount = 0;
                return;
            }

            m_RoomOutline.loop = IsRoomClosed && n >= 3;
            m_RoomOutline.positionCount = n;
            float y = MedianFloorY + 0.01f;
            for (int i = 0; i < n; i++)
                m_RoomOutline.SetPosition(i, new Vector3(m_RoomPolygonXZ[i].x, y, m_RoomPolygonXZ[i].y));
        }

        private void CreateObstacleVisual(in WorldOBB obb, bool isWalkway)
        {
            if (!Application.isPlaying) return;
            GameObject go = new GameObject(isWalkway ? "WalkwayLaneVisual" : "ForbiddenZoneVisual");
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.startWidth = 0.012f;
            lr.endWidth = 0.012f;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            Color col = isWalkway ? new Color(0.95f, 0.82f, 0.15f, 1f) : new Color(0.95f, 0.35f, 0.15f, 1f);
            lr.startColor = col;
            lr.endColor = col;

            Vector2[] c = new Vector2[4];
            obb.GetBottomCornersXZ(c);
            float y = obb.Center.y - obb.HalfExtents.y + 0.015f;
            lr.positionCount = 4;
            for (int i = 0; i < 4; i++)
                lr.SetPosition(i, new Vector3(c[i].x, y, c[i].y));
            m_ObstacleLines.Add(lr);
        }
    }
}
