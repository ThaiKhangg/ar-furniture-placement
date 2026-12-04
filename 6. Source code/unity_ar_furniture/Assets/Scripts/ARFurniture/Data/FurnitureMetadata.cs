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
    public class FurnitureItemMetadata
    {
        public string id;
        public string name;
        public string category;
        public string model_glb;
        public string model_obj;
        public RealDimensions real_dimensions_m;
        public OBBLocalData obb_local;
        public string[] allowed_support_types;
        public float clearance_front_m = 0.5f;

        public bool SupportsSurface(string surfaceType)
        {
            if (allowed_support_types == null || allowed_support_types.Length == 0)
                return surfaceType == "HorizontalUp";

            for (int i = 0; i < allowed_support_types.Length; i++)
            {
                if (string.Equals(allowed_support_types[i], surfaceType, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    [Serializable]
    public class FurnitureCatalog
    {
        public string version = "1.0";
        public List<FurnitureItemMetadata> items = new List<FurnitureItemMetadata>();
    }

    /// <summary>
    /// Gan truc tiep len tung Prefab / mo hinh noi that 3D de cung cap kich thuoc thuc,
    /// hop bao OBB cuc bo va loai be mat do cho bo kiem tra rang buoc.
    /// </summary>
    public class FurnitureMetadata : MonoBehaviour
    {
        [Header("Thong tin mo hinh (nap tu Metadata JSON)")]
        public string itemId = "sofa_3seat";
        public string displayName = "Sofa 3 cho";
        public string category = "sofa";

        [Tooltip("Tam OBB trong he toa do cuc bo (Pivot o tam day y = 0).")]
        public Vector3 localCenter = new Vector3(0f, 0.425f, 0f);

        [Tooltip("Nua kich thuoc OBB theo 3 truc (w/2, h/2, l/2), don vi met.")]
        public Vector3 halfExtents = new Vector3(1.10f, 0.425f, 0.45f);

        [Tooltip("Khoang cach loi di toi thieu phia truoc mon do (met).")]
        public float clearanceFrontMeters = 0.60f;

        [Tooltip("Cac loai mat phang do hop le (HorizontalUp, Vertical).")]
        public string[] allowedSupportTypes = { "HorizontalUp" };

        public void ApplyFromMetadata(FurnitureItemMetadata meta)
        {
            if (meta == null) return;
            itemId = meta.id;
            displayName = meta.name;
            category = meta.category;
            localCenter = meta.obb_local.Center;
            halfExtents = meta.obb_local.HalfExtents;
            clearanceFrontMeters = meta.clearance_front_m;
            if (meta.allowed_support_types != null && meta.allowed_support_types.Length > 0)
                allowedSupportTypes = meta.allowed_support_types;
        }

        public bool AllowsSupport(string surfaceType)
        {
            if (allowedSupportTypes == null || allowedSupportTypes.Length == 0)
                return surfaceType == "HorizontalUp";
            for (int i = 0; i < allowedSupportTypes.Length; i++)
            {
                if (string.Equals(allowedSupportTypes[i], surfaceType, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Nap danh muc noi that tu Resources/furniture_catalog (chay on dinh tren Android APK)
        /// hoac du phong tu StreamingAssets/ARFurnitureData/metadata/furniture_catalog.json.
        /// </summary>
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

