using System;
using System.Collections.Generic;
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
        public List<SavedFurnitureItem> items = new List<SavedFurnitureItem>();
    }

    /// <summary>
    /// Y4: Luu va tai lai nhieu phuong an bo tri phong (Layout JSON) gom vi tri, goc xoay va ty le tung mon.
    /// </summary>
    public static class RoomLayoutStorage
    {
        public static string GetSlotFilePath(int slotIndex)
        {
            int idx = Mathf.Clamp(slotIndex, 1, 4);
            return Path.Combine(Application.persistentDataPath, $"ar_layout_slot_{idx}.json");
        }

        public static bool HasSavedSlot(int slotIndex)
        {
            return File.Exists(GetSlotFilePath(slotIndex));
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

        public static bool SaveSlot(int slotIndex, SavedRoomLayout layout)
        {
            if (layout == null) return false;
            try
            {
                layout.savedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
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
    }
}
