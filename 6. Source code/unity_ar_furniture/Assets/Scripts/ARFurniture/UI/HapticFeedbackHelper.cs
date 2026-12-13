using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ARFurniture.UI
{
    /// <summary>
    /// Phan hoi rung nhe da nen tang (iOS Taptic Engine UIImpactFeedbackGenerator / Android HapticFeedback)
    /// cho 4 su kien cot loi: dat do cham san, hut tuong song song, cham nac xoay 15 do, chan va cham.
    /// </summary>
    public static class HapticFeedbackHelper
    {
        private static float s_LastHapticTime = -10f;
        private const float MinIntervalSec = 0.045f;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void ARFurniture_TriggerImpactHaptic(int style);

        [DllImport("__Internal")]
        private static extern void ARFurniture_TriggerNotificationHaptic(int type);
#endif

        public static void TriggerPlaceImpact()
        {
            if (!CanFire()) return;
            TriggerPlatformHaptic(iosImpactStyle: 1, iosNotifType: -1, androidHapticConst: 6); // CONTEXT_CLICK
        }

        public static void TriggerWallSnap()
        {
            if (!CanFire()) return;
            TriggerPlatformHaptic(iosImpactStyle: 1, iosNotifType: -1, androidHapticConst: 1); // VIRTUAL_KEY
        }

        public static void TriggerRotateTick()
        {
            if (!CanFire()) return;
            TriggerPlatformHaptic(iosImpactStyle: 0, iosNotifType: -1, androidHapticConst: 4); // CLOCK_TICK
        }

        public static void TriggerCollisionWarning()
        {
            if (!CanFire()) return;
            TriggerPlatformHaptic(iosImpactStyle: -1, iosNotifType: 2, androidHapticConst: 17); // REJECT
        }

        private static bool CanFire()
        {
            if (!Application.isPlaying) return false;
            float now = Time.realtimeSinceStartup;
            if (now - s_LastHapticTime < MinIntervalSec) return false;
            s_LastHapticTime = now;
            return true;
        }

        private static void TriggerPlatformHaptic(int iosImpactStyle, int iosNotifType, int androidHapticConst)
        {
#if UNITY_IOS && !UNITY_EDITOR
            try
            {
                if (iosNotifType >= 0)
                    ARFurniture_TriggerNotificationHaptic(iosNotifType);
                else
                    ARFurniture_TriggerImpactHaptic(iosImpactStyle);
            }
            catch (Exception) { }
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var window = activity?.Call<AndroidJavaObject>("getWindow"))
                using (var decorView = window?.Call<AndroidJavaObject>("getDecorView"))
                {
                    // FLAG_IGNORE_VIEW_SETTING = 1 (khong can quyen VIBRATE trong Manifest)
                    decorView?.Call<bool>("performHapticFeedback", androidHapticConst, 1);
                }
            }
            catch (Exception) { }
#endif
        }
    }
}

