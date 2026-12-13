using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ARFurniture.Data
{
    [Serializable]
    public struct SavedFurnitureItem
    {
        public string itemId;
        public float px, py, pz;
        public float yawDeg;
        public float uniformScale;
    }

    [Serializable]
    public class SavedRoomLayout
    {
        public string slotName = "Phuong an 1";
        public string savedAtIso = "";
        public string thumbnailFileName = "";
        public List<SavedFurnitureItem> items = new List<SavedFurnitureItem>();
    }

    public struct LayoutSlotSummary
    {
        public bool HasData;
        public int ItemCount;
        public string DateDisplay;
        public bool HasThumbnail;
    }

    /// <summary>
    /// Y4 + Lop 3: Luu va tai lai phuong an bo tri phong (Layout JSON) kem anh chup xem truoc
    /// tu camera AR, so luong mon do va ngay gio luu.
    /// </summary>
    public static class RoomLayoutStorage
    {
        public static string GetSlotFilePath(int slotIndex)
        {
            int idx = Mathf.Clamp(slotIndex, 1, 4);
            return Path.Combine(Application.persistentDataPath, $"ar_layout_slot_{idx}.json");
        }

        public static string GetSlotThumbnailPath(int slotIndex)
        {
            int idx = Mathf.Clamp(slotIndex, 1, 4);
            return Path.Combine(Application.persistentDataPath, $"ar_layout_slot_{idx}.jpg");
        }

        public static bool HasSavedSlot(int slotIndex)
        {
            return File.Exists(GetSlotFilePath(slotIndex));
        }

        public static bool DeleteSlot(int slotIndex)
        {
            try
            {
                bool deleted = false;
                string jsonPath = GetSlotFilePath(slotIndex);
                string thumbPath = GetSlotThumbnailPath(slotIndex);
                if (File.Exists(jsonPath)) { File.Delete(jsonPath); deleted = true; }
                if (File.Exists(thumbPath)) { File.Delete(thumbPath); deleted = true; }
                return deleted;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoomLayoutStorage] Khong the xoa slot {slotIndex}: {ex.Message}");
                return false;
            }
        }

        public static string SerializeLayout(SavedRoomLayout layout)
        {
            return JsonUtility.ToJson(layout, true);
        }

        public static SavedRoomLayout DeserializeLayout(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            return JsonUtility.FromJson<SavedRoomLayout>(json);
        }

        public static bool SaveSlot(int slotIndex, SavedRoomLayout layout, byte[] thumbnailJpeg = null)
        {
            if (layout == null) return false;
            try
            {
                layout.savedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string thumbPath = GetSlotThumbnailPath(slotIndex);
                if (thumbnailJpeg != null && thumbnailJpeg.Length > 0)
                {
                    File.WriteAllBytes(thumbPath, thumbnailJpeg);
                    layout.thumbnailFileName = Path.GetFileName(thumbPath);
                }
                else
                {
                    layout.thumbnailFileName = File.Exists(thumbPath) ? Path.GetFileName(thumbPath) : "";
                }
                File.WriteAllText(GetSlotFilePath(slotIndex), SerializeLayout(layout));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoomLayoutStorage] Khong the luu bo cuc slot {slotIndex}: {ex.Message}");
                return false;
            }
        }

        public static SavedRoomLayout LoadSlot(int slotIndex)
        {
            string path = GetSlotFilePath(slotIndex);
            if (!File.Exists(path)) return null;
            try
            {
                return DeserializeLayout(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoomLayoutStorage] Khong the doc bo cuc slot {slotIndex}: {ex.Message}");
                return null;
            }
        }

        public static LayoutSlotSummary GetSlotSummary(int slotIndex)
        {
            SavedRoomLayout lay = LoadSlot(slotIndex);
            if (lay == null)
            {
                return new LayoutSlotSummary
                {
                    HasData = false,
                    ItemCount = 0,
                    DateDisplay = "Chưa có dữ liệu",
                    HasThumbnail = false
                };
            }

            string dateDisp = FormatShortDate(lay.savedAtIso);
            return new LayoutSlotSummary
            {
                HasData = true,
                ItemCount = lay.items != null ? lay.items.Count : 0,
                DateDisplay = dateDisp,
                HasThumbnail = File.Exists(GetSlotThumbnailPath(slotIndex))
            };
        }

        public static Texture2D LoadSlotThumbnail(int slotIndex)
        {
            string path = GetSlotThumbnailPath(slotIndex);
            if (!File.Exists(path)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes == null || bytes.Length == 0) return null;
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (tex.LoadImage(bytes))
                {
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    return tex;
                }
                UnityEngine.Object.Destroy(tex);
            }
            catch (Exception) { }
            return null;
        }

        public static string FormatShortDate(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "Vừa lưu";
            if (DateTime.TryParseExact(iso, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                return dt.ToString("dd/MM · HH:mm");
            if (DateTime.TryParse(iso, out DateTime dt2))
                return dt2.ToString("dd/MM · HH:mm");
            return iso;
        }
    }
}
