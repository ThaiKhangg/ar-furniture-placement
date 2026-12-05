using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ARFurniture.Data
{
    [Serializable]
    public struct RealDimensions
    {
        public float w;
        public float h;
        public float l;

        public Vector3 ToVector3() => new Vector3(w, h, l);
    }

    [Serializable]
    public struct OBBLocalData
    {
        public float[] center;
        public float[] half_extents;

        public Vector3 Center => center != null && center.Length == 3
            ? new Vector3(center[0], center[1], center[2])
            : Vector3.zero;

        public Vector3 HalfExtents => half_extents != null && half_extents.Length == 3
            ? new Vector3(half_extents[0], half_extents[1], half_extents[2])
            : new Vector3(0.5f, 0.5f, 0.5f);
    }

    [Serializable]
    public struct Clearance4Sides
    {
        public float front;
        public float back;
        public float left;
        public float right;
    }

    [Serializable]
    public struct TexturePaths
    {
        public string diffuse;
        public string normal;
    }

    [Serializable]
    public class FurnitureItemMetadata
    {
        public string id;
        public string name;
        public string category;
        public string polyhaven_id;
        public string source_url;
        public string license;
        public string model_glb;
        public string model_obj;
        public RealDimensions real_dimensions_m;
        public OBBLocalData obb_local;
        public string[] allowed_support_types;
        public bool is_support_surface;
        public bool against_wall;
        public float mass_kg = 25f;
        public Clearance4Sides clearance_m;
        public float clearance_front_m = 0.5f;
        public TexturePaths textures;

        public bool SupportsSurface(string surfaceType)
        {
            if (allowed_support_types == null || allowed_support_types.Length == 0)
                return IsHorizontalFloor(surfaceType);

            for (int i = 0; i < allowed_support_types.Length; i++)
            {
                if (MatchesSurface(allowed_support_types[i], surfaceType))
                    return true;
            }
            return false;
        }

        public static bool IsHorizontalFloor(string s)
        {
            return string.Equals(s, "HorizontalUp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "HorizontalFloor", StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchesSurface(string allowed, string actual)
        {
            if (string.Equals(allowed, actual, StringComparison.OrdinalIgnoreCase))
                return true;
            if (IsHorizontalFloor(allowed) && IsHorizontalFloor(actual))
                return true;
            return false;
        }
    }

    [Serializable]
    public class FurnitureCatalog
    {
        public string schema_version = "2.0";
        public string asset_license = "CC0 1.0 Universal (Poly Haven)";
        public List<FurnitureItemMetadata> items = new List<FurnitureItemMetadata>();
    }

    /// <summary>
    /// Gan truc tiep len tung Prefab noi that 3D de cung cap kich thuoc thuc,
    /// hop bao OBB cuc bo, khoang ho 4 phia, tinh sat tuong, khoi luong PBD va loai be mat do.
    /// </summary>
    public class FurnitureMetadata : MonoBehaviour
    {
        [Header("Thong tin mo hinh (nap tu Metadata JSON)")]
        public string itemId = "sofa_3seat";
        public string displayName = "Sofa 3 cho";
        public string category = "sofa";
        public string sourceUrl = "";
        public string license = "CC0 1.0";

        [Tooltip("Tam OBB trong he toa do cuc bo (Pivot o tam day y = 0).")]
        public Vector3 localCenter = new Vector3(0f, 0.44f, 0f);

        [Tooltip("Nua kich thuoc OBB theo 3 truc (w/2, h/2, l/2), don vi met.")]
        public Vector3 halfExtents = new Vector3(1.075f, 0.44f, 0.365f);

        [Header("Rang buoc mem va PBD (clearance 4 phia, sat tuong, khoi luong)")]
        public float clearanceFrontMeters = 0.80f;
        public float clearanceBackMeters = 0.05f;
        public float clearanceLeftMeters = 0.25f;
        public float clearanceRightMeters = 0.25f;
        public bool againstWall = false;
        public bool isSupportSurface = false;
        public float massKg = 30f;

        [Tooltip("Cac loai mat phang do hop le (HorizontalUp, Vertical).")]
        public string[] allowedSupportTypes = { "HorizontalUp" };

        public float InverseMass => massKg > 0.1f ? (1f / massKg) : 0.04f;

        public void ApplyFromMetadata(FurnitureItemMetadata meta)
        {
            if (meta == null) return;
            itemId = meta.id;
            displayName = meta.name;
            category = meta.category;
            sourceUrl = meta.source_url ?? "";
            license = meta.license ?? "CC0 1.0";
            localCenter = meta.obb_local.Center;
            halfExtents = meta.obb_local.HalfExtents;

            clearanceFrontMeters = meta.clearance_m.front > 0f ? meta.clearance_m.front : meta.clearance_front_m;
            clearanceBackMeters = meta.clearance_m.back;
            clearanceLeftMeters = meta.clearance_m.left;
            clearanceRightMeters = meta.clearance_m.right;
            againstWall = meta.against_wall;
            isSupportSurface = meta.is_support_surface;
            massKg = meta.mass_kg > 0.5f ? meta.mass_kg : 25f;

            if (meta.allowed_support_types != null && meta.allowed_support_types.Length > 0)
                allowedSupportTypes = meta.allowed_support_types;
        }

        public bool AllowsSupport(string surfaceType)
        {
            if (allowedSupportTypes == null || allowedSupportTypes.Length == 0)
                return FurnitureItemMetadata.IsHorizontalFloor(surfaceType);
            for (int i = 0; i < allowedSupportTypes.Length; i++)
            {
                if (FurnitureItemMetadata.MatchesSurface(allowedSupportTypes[i], surfaceType))
                    return true;
            }
            return false;
        }

        public static FurnitureCatalog LoadCatalog(string relativeStreamingPath = "ARFurnitureData/metadata/furniture_catalog.json")
        {
            TextAsset res = Resources.Load<TextAsset>("furniture_catalog");
            if (res != null)
                return JsonUtility.FromJson<FurnitureCatalog>(res.text);

            string fullPath = Path.Combine(Application.streamingAssetsPath, relativeStreamingPath);
            if (File.Exists(fullPath))
            {
                string json = File.ReadAllText(fullPath);
                return JsonUtility.FromJson<FurnitureCatalog>(json);
            }

            Debug.LogWarning($"[FurnitureMetadata] Khong tim thay catalog tai Resources/furniture_catalog hoac {fullPath}.");
            return new FurnitureCatalog();
        }
    }
}
