#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using System;
using System.Collections;
#endif
using UnityEngine;

namespace MixMaster.Core
{
    internal static class StageEntryReview
    {
        internal static void OnFirstVisit(MapManager map)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (IsReviewStage(map) && PlayerPrefs.GetInt(RequestedKey) == 0)
                map.StartCoroutine(RequestWhenReady(map));
#endif
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private const string StageMapId = "MAP_003";
        private const string RequestedKey = "MixMaster.Stage3ReviewRequested";
        private const float EntryDelaySeconds = 3f;

        private static bool IsReviewStage(MapManager map) =>
            string.Equals(map.CurrentMapId, StageMapId, StringComparison.OrdinalIgnoreCase);

        private static IEnumerator RequestWhenReady(MapManager map)
        {
            // Give the stage intro time to finish before asking the store to show its dialog.
            float requestAt = Time.unscaledTime + EntryDelaySeconds;
            var offlineRewards = map.GetComponent<OfflineRewardManager>();
            while (IsReviewStage(map))
            {
                if (Time.unscaledTime >= requestAt && Application.isFocused && Time.timeScale > 0f &&
                    GameManager.Instance?.CurrentMode == GameMode.Exploration &&
                    offlineRewards?.IsRecording != true)
                {
                    RequestOnce();
                    yield break;
                }

                yield return null;
            }
        }

        private static void RequestOnce()
        {
            if (PlayerPrefs.GetInt(RequestedKey) != 0) return;

            // Store APIs can decline to show a prompt and do not report whether a review was written.
            try
            {
                PlayerPrefs.SetInt(RequestedKey, 1);
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException exception)
            {
                Debug.LogWarning("[StoreReview] " + exception.Message);
            }

#if UNITY_IOS
            if (!UnityEngine.iOS.Device.RequestStoreReview())
                Debug.LogWarning("[StoreReview] この端末ではApp Storeのレビューをリクエストできませんでした。");
#elif UNITY_ANDROID
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;

                using var review = new AndroidJavaClass("com.whikura.mixmaster.MixMasterReview");
                review.CallStatic("request", activity);
            }
            catch (AndroidJavaException exception)
            {
                Debug.LogWarning("[StoreReview] " + exception.Message);
            }
#endif
        }
#endif
    }
}
