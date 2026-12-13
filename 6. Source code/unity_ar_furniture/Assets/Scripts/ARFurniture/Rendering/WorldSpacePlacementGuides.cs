using System.Collections.Generic;
using UnityEngine;
using ARFurniture.Geometry;
using ARFurniture.Placement;

namespace ARFurniture.Rendering
{
    /// <summary>
    /// Lop 2 (v5.2) - World-Space UI 3D do tuong phan cao tren moi nen san sang/toi:
    /// 1. Vong xoay chia vach moi 15 do bang dai bang 3D day (~2.5-3px tren Metal/GLES) kem bong toi ben duoi.
    /// 2. Tia laser xanh lam dam chay doc chan tuong kem bong nen toi khi mon do hut song song tuong (0 do).
    /// 3. Fresnel Rim HDR do tuoi (#FF3B30) tren mo hinh 3D + khung footprint do ruc tren mat san quanh chan mon do khi va cham.
    /// </summary>
    public class WorldSpacePlacementGuides : MonoBehaviour
    {
        private const int RingSegments = 72;
        private const int TickCount = 24; // 360 / 15 = 24 vach chia 15 do

        private GameObject m_ProtractorObj;
        private Mesh m_ProtractorMesh;
        private Mesh m_ProtractorShadowMesh;
        private Material m_ProtractorMat;
        private Material m_DarkBackingMat;

        private LineRenderer m_WallLaserBack;
        private LineRenderer m_WallLaserCore;
        private LineRenderer m_CollisionFootprintBack;
        private LineRenderer m_CollisionFootprintCore;
        private Material m_LineMat;

        private Material m_FresnelRimMat;
        private GameObject m_CurrentRimTarget;
        private readonly Dictionary<MeshRenderer, Material[]> m_OriginalMaterials = new Dictionary<MeshRenderer, Material[]>();

        public bool IsWallLaserVisible { get; private set; }
        public Vector3 WallBadgeWorldPos { get; private set; }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (m_ProtractorObj == null) BuildProtractorRibbonObject();
            if (m_WallLaserCore == null) BuildFloorLineRenderers();
            EnsureFresnelMaterial();
        }

        private void OnDestroy()
        {
            ClearCollisionRim();
            if (m_ProtractorMesh != null) Destroy(m_ProtractorMesh);
            if (m_ProtractorShadowMesh != null) Destroy(m_ProtractorShadowMesh);
            if (m_ProtractorMat != null) Destroy(m_ProtractorMat);
            if (m_DarkBackingMat != null) Destroy(m_DarkBackingMat);
            if (m_LineMat != null) Destroy(m_LineMat);
            if (m_FresnelRimMat != null) Destroy(m_FresnelRimMat);
            if (m_ProtractorObj != null) Destroy(m_ProtractorObj);
            if (m_WallLaserBack != null) Destroy(m_WallLaserBack.gameObject);
            if (m_WallLaserCore != null) Destroy(m_WallLaserCore.gameObject);
            if (m_CollisionFootprintBack != null) Destroy(m_CollisionFootprintBack.gameObject);
            if (m_CollisionFootprintCore != null) Destroy(m_CollisionFootprintCore.gameObject);
        }

        public void HideAll()
        {
            if (m_ProtractorObj != null) m_ProtractorObj.SetActive(false);
            SetWallLaserActive(false);
            SetCollisionFootprintActive(false);
            ClearCollisionRim();
        }

        public void UpdateGuides(
            GameObject activeTarget,
            in WorldOBB obb,
            float floorY,
            bool showProtractor,
            Color protractorColor,
            in PlacementEvaluation eval,
            bool showCollisionRim)
        {
            EnsureInitialized();

            // 1. Vong xoay 15 do bang dai bang day (~2.5-3px) kem bong toi ben duoi
            if (showProtractor && m_ProtractorObj != null)
            {
                m_ProtractorObj.SetActive(true);
                float radius = Mathf.Max(0.34f, Mathf.Sqrt(obb.HalfExtents.x * obb.HalfExtents.x + obb.HalfExtents.z * obb.HalfExtents.z) + 0.16f);
                m_ProtractorObj.transform.position = new Vector3(obb.Center.x, floorY + 0.008f, obb.Center.z);
                float yaw = Mathf.Atan2(obb.AxisZ.x, obb.AxisZ.z) * Mathf.Rad2Deg;
                m_ProtractorObj.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                m_ProtractorObj.transform.localScale = new Vector3(radius, 1f, radius);
                if (m_ProtractorMat != null)
                {
                    if (m_ProtractorMat.HasProperty("_BaseColor")) m_ProtractorMat.SetColor("_BaseColor", protractorColor);
                    else m_ProtractorMat.color = protractorColor;
                }
            }
            else if (m_ProtractorObj != null)
            {
                m_ProtractorObj.SetActive(false);
            }

            // 2. Tia laser xanh lam dam doc chan tuong kem bong nen toi
            if (eval.IsValid && eval.WasWallSnapped && m_WallLaserCore != null)
            {
                Vector3 wallPt = eval.HasSnappedWallSegment
                    ? eval.SnappedWallPoint
                    : (obb.Center - obb.AxisZ * (obb.HalfExtents.z + 0.04f));
                Vector3 tangent = eval.HasSnappedWallSegment && eval.SnappedWallTangent.sqrMagnitude > 0.1f
                    ? eval.SnappedWallTangent.normalized
                    : obb.AxisX.normalized;

                float halfSpan = Mathf.Max(0.90f, obb.HalfExtents.x + 0.55f);
                Vector3 p0 = new Vector3(wallPt.x - tangent.x * halfSpan, floorY + 0.012f, wallPt.z - tangent.z * halfSpan);
                Vector3 p1 = new Vector3(wallPt.x + tangent.x * halfSpan, floorY + 0.012f, wallPt.z + tangent.z * halfSpan);

                SetWallLaserActive(true);
                m_WallLaserBack.SetPosition(0, p0 - Vector3.up * 0.001f);
                m_WallLaserBack.SetPosition(1, p1 - Vector3.up * 0.001f);
                m_WallLaserCore.SetPosition(0, p0);
                m_WallLaserCore.SetPosition(1, p1);

                IsWallLaserVisible = true;
                WallBadgeWorldPos = new Vector3(wallPt.x, floorY + obb.HalfExtents.y * 2f + 0.22f, wallPt.z);
            }
            else
            {
                SetWallLaserActive(false);
            }

            // 3. Fresnel Rim HDR do tuoi + Khung footprint do tren mat san quanh chan vat the dang va cham
            if (showCollisionRim && activeTarget != null)
            {
                ApplyCollisionRim(activeTarget);
                UpdateCollisionFootprint(obb, floorY + 0.011f);
            }
            else
            {
                ClearCollisionRim();
                SetCollisionFootprintActive(false);
            }
        }

        private void UpdateCollisionFootprint(in WorldOBB obb, float y)
        {
            if (m_CollisionFootprintCore == null) return;
            Vector3 ax = obb.AxisX * (obb.HalfExtents.x + 0.025f);
            Vector3 az = obb.AxisZ * (obb.HalfExtents.z + 0.025f);
            Vector3 c = new Vector3(obb.Center.x, y, obb.Center.z);

            Vector3[] pts =
            {
                c - ax - az,
                c + ax - az,
                c + ax + az,
                c - ax + az
            };

            SetCollisionFootprintActive(true);
            for (int i = 0; i < 4; i++)
            {
                m_CollisionFootprintCore.SetPosition(i, pts[i]);
                m_CollisionFootprintBack.SetPosition(i, pts[i] - Vector3.up * 0.001f);
            }
        }

        private void SetWallLaserActive(bool active)
        {
            IsWallLaserVisible = active;
            if (m_WallLaserCore != null) m_WallLaserCore.enabled = active;
            if (m_WallLaserBack != null) m_WallLaserBack.enabled = active;
        }

        private void SetCollisionFootprintActive(bool active)
        {
            if (m_CollisionFootprintCore != null) m_CollisionFootprintCore.enabled = active;
            if (m_CollisionFootprintBack != null) m_CollisionFootprintBack.enabled = active;
        }

        private void BuildProtractorRibbonObject()
        {
            m_ProtractorObj = new GameObject("FloorProtractorRing");
            m_ProtractorObj.transform.SetParent(transform, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            m_ProtractorMat = CreateTransparentUnlitMat(sh, new Color(0.04f, 0.56f, 1.0f, 0.98f), 3012);
            m_DarkBackingMat = CreateTransparentUnlitMat(sh, new Color(0.04f, 0.07f, 0.14f, 0.58f), 3010);

            // Lop bong nen toi day hon ben duoi de vong khong bi chim tren san trang sang
            GameObject shadowChild = new GameObject("ShadowBacking");
            shadowChild.transform.SetParent(m_ProtractorObj.transform, false);
            shadowChild.transform.localPosition = new Vector3(0f, -0.0015f, 0f);
            m_ProtractorShadowMesh = BuildRibbonProtractorMesh(lineHalfW: 0.019f, tickHalfW: 0.0145f);
            shadowChild.AddComponent<MeshFilter>().sharedMesh = m_ProtractorShadowMesh;
            MeshRenderer smr = shadowChild.AddComponent<MeshRenderer>();
            smr.sharedMaterial = m_DarkBackingMat;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;

            // Lop vong chia do chinh sac net (~2.5-3px tren man hinh di dong)
            m_ProtractorMesh = BuildRibbonProtractorMesh(lineHalfW: 0.0095f, tickHalfW: 0.0075f);
            m_ProtractorObj.AddComponent<MeshFilter>().sharedMesh = m_ProtractorMesh;
            MeshRenderer mr = m_ProtractorObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m_ProtractorMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            m_ProtractorObj.SetActive(false);
        }

        private static Material CreateTransparentUnlitMat(Shader sh, Color col, int renderQueue)
        {
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            else m.color = col;
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
            }
            if (m.HasProperty("_Cull"))
                m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            m.renderQueue = renderQueue;
            return m;
        }

        private static Mesh BuildRibbonProtractorMesh(float lineHalfW, float tickHalfW)
        {
            var verts = new List<Vector3>(RingSegments * 4 + TickCount * 4 + 12);
            var tris = new List<int>(RingSegments * 6 + TickCount * 6 + 18);

            void AddQuadSegment(Vector3 a, Vector3 b, float halfW)
            {
                Vector3 dir = b - a;
                dir.y = 0f;
                float len = dir.magnitude;
                if (len < 1e-5f) return;
                Vector3 perp = new Vector3(-dir.z / len, 0f, dir.x / len) * halfW;

                int i0 = verts.Count;
                verts.Add(a - perp);
                verts.Add(a + perp);
                verts.Add(b + perp);
                verts.Add(b - perp);

                // Thu tu dinh theo chieu kim dong ho khi nhin tu +Y (huong len mat san)
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
            }

            // Vong tron don vi R = 1
            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = (2f * Mathf.PI * i) / RingSegments;
                float a1 = (2f * Mathf.PI * (i + 1)) / RingSegments;
                Vector3 p0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                Vector3 p1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                AddQuadSegment(p0, p1, lineHalfW);
            }

            // 24 vach chia moi 15 do (vach 90 do dai va day hon)
            for (int t = 0; t < TickCount; t++)
            {
                float ang = (t * 15f) * Mathf.Deg2Rad;
                bool cardinal = (t % 6) == 0;
                float rIn = cardinal ? 0.87f : 0.93f;
                float rOut = cardinal ? 1.07f : 1.03f;
                Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                AddQuadSegment(dir * rIn, dir * rOut, cardinal ? tickHalfW * 1.25f : tickHalfW);
            }

            // Mui ten chi huong mat truoc (+Z)
            AddQuadSegment(new Vector3(-0.085f, 0f, 1.075f), new Vector3(0f, 0f, 1.19f), lineHalfW * 1.15f);
            AddQuadSegment(new Vector3( 0.085f, 0f, 1.075f), new Vector3(0f, 0f, 1.19f), lineHalfW * 1.15f);

            Mesh mesh = new Mesh { name = "ProtractorRibbonMesh" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void BuildFloorLineRenderers()
        {
            Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            m_LineMat = new Material(sh);

            m_WallLaserBack = CreateFloorLine("WallSnapLaserBack", 2, false, 0.040f, new Color(0.04f, 0.08f, 0.16f, 0.56f));
            m_WallLaserCore = CreateFloorLine("WallSnapLaserCore", 2, false, 0.019f, new Color(0.04f, 0.56f, 1.0f, 1.0f));

            m_CollisionFootprintBack = CreateFloorLine("CollisionFootprintBack", 4, true, 0.030f, new Color(0.18f, 0.02f, 0.02f, 0.52f));
            m_CollisionFootprintCore = CreateFloorLine("CollisionFootprintCore", 4, true, 0.014f, new Color(1.0f, 0.23f, 0.19f, 1.0f));
        }

        private LineRenderer CreateFloorLine(string objName, int count, bool loop, float width, Color col)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.positionCount = count;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = m_LineMat;
            lr.startColor = col;
            lr.endColor = col;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 4;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
        }

        private void EnsureFresnelMaterial()
        {
            if (m_FresnelRimMat != null) return;
            Material assetMat = Resources.Load<Material>("UI/CollisionFresnelRimMat");
            if (assetMat != null)
            {
                m_FresnelRimMat = new Material(assetMat);
                return;
            }
            Shader rimSh = Shader.Find("ARFurniture/CollisionFresnelRim");
            if (rimSh != null)
            {
                m_FresnelRimMat = new Material(rimSh);
                m_FresnelRimMat.SetColor("_RimColor", new Color(1.55f, 0.24f, 0.19f, 1.0f));
                m_FresnelRimMat.SetFloat("_RimPower", 1.85f);
                m_FresnelRimMat.SetFloat("_PulseSpeed", 6.5f);
                m_FresnelRimMat.SetFloat("_BaseTintAlpha", 0.20f);
            }
        }

        private void ApplyCollisionRim(GameObject target)
        {
            if (target == m_CurrentRimTarget) return;
            ClearCollisionRim();
            EnsureFresnelMaterial();
            if (m_FresnelRimMat == null || target == null) return;

            m_CurrentRimTarget = target;
            MeshRenderer[] mrs = target.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr == null || mr.gameObject.name.Contains("ContactShadow")) continue;

                Material[] orig = mr.sharedMaterials;
                if (orig == null || orig.Length == 0) continue;

                m_OriginalMaterials[mr] = orig;
                Material[] withRim = new Material[orig.Length + 1];
                for (int j = 0; j < orig.Length; j++) withRim[j] = orig[j];
                withRim[orig.Length] = m_FresnelRimMat;
                mr.sharedMaterials = withRim;
            }
        }

        public void ClearCollisionRim()
        {
            if (m_CurrentRimTarget == null && m_OriginalMaterials.Count == 0) return;
            foreach (var kv in m_OriginalMaterials)
            {
                if (kv.Key != null)
                    kv.Key.sharedMaterials = kv.Value;
            }
            m_OriginalMaterials.Clear();
            m_CurrentRimTarget = null;
        }
    }
}
