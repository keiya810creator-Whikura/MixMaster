using System;
using System.Collections;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using Unity.Notifications.iOS;
#elif UNITY_ANDROID && !UNITY_EDITOR
using Unity.Notifications.Android;
#endif

namespace MixMaster.Core
{
    /// <summary>Per-device, opt-in local reminder. Does not affect reward accrual.</summary>
    internal static class OfflineRewardNotification
    {
        private const string OptInKey = "mixmaster_offline_full_notification";
        private const string NoticeId = "mixmaster.offline.reward.full";
        private const string TestNoticeId = "mixmaster.offline.reward.test";
        private const int AndroidNoticeId = 604940;
        private const int AndroidTestNoticeId = 604941;
        private const string Title = "ミックステイマー";
        private const string Body = "オフライン報酬が6時間分たまりました。受け取りましょう！";

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        internal const bool NativeAvailable = true;
#else
        internal const bool NativeAvailable = false;
#endif

        internal static bool Enabled => PlayerPrefs.GetInt(OptInKey, 0) == 1;

        internal static bool PermissionGranted
        {
            get
            {
                try
                {
#if UNITY_IOS && !UNITY_EDITOR
                    var status = iOSNotificationCenter.GetNotificationSettings().AuthorizationStatus;
                    return status == AuthorizationStatus.Authorized || status == AuthorizationStatus.Provisional;
#elif UNITY_ANDROID && !UNITY_EDITOR
                    return AndroidNotificationCenter.UserPermissionToPost == PermissionStatus.Allowed;
#else
                    // Editor can exercise opt-in UI and scheduling logic only.
                    return true;
#endif
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[OfflineRewardNotification] 通知権限の確認に失敗: " + exception.Message);
                    return false;
                }
            }
        }

        internal static void Disable()
        {
            PlayerPrefs.DeleteKey(OptInKey);
            PlayerPrefs.Save();
            Cancel();
            CancelNotice(true);
        }

        internal static IEnumerator RequestPermission(Action<bool> completed)
        {
            if (PermissionGranted)
            {
                FinishPermission(true, completed);
                yield break;
            }

#if UNITY_IOS && !UNITY_EDITOR
            AuthorizationRequest request;
            try { request = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Sound, false); }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] " + exception.Message);
                FinishPermission(false, completed);
                yield break;
            }
            using (request)
            {
                while (!request.IsFinished) yield return null;
                // iOS package 2.4.2 reports request completion before its
                // asynchronously refreshed settings cache is necessarily ready.
                double deadline = Time.realtimeSinceStartupAsDouble + 2d;
                while (request.Granted && !PermissionGranted &&
                    Time.realtimeSinceStartupAsDouble < deadline)
                    yield return new WaitForSecondsRealtime(.1f);
                FinishPermission(request.Granted || PermissionGranted, completed);
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            PermissionRequest request;
            try { request = new PermissionRequest(); }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] " + exception.Message);
                FinishPermission(false, completed);
                yield break;
            }
            while (request.Status == PermissionStatus.RequestPending) yield return null;
            FinishPermission(request.Status == PermissionStatus.Allowed || PermissionGranted, completed);
#else
            FinishPermission(true, completed);
#endif
        }

        private static void FinishPermission(bool allowed, Action<bool> completed)
        {
            if (allowed) PlayerPrefs.SetInt(OptInKey, 1);
            else PlayerPrefs.DeleteKey(OptInKey);
            PlayerPrefs.Save();
            completed?.Invoke(allowed);
        }

        internal static bool Schedule(double seconds) => TrySchedule(seconds, false);

        // Separate identifier: test delivery never replaces the six-hour reminder.
        internal static bool ScheduleTest() => TrySchedule(10d, true);

        private static bool TrySchedule(double seconds, bool test)
        {
            if (!Enabled || !PermissionGranted || !(seconds > 0d) || double.IsInfinity(seconds))
                return false;
            if (test && !NativeAvailable) return false;
            try
            {
                string body = test ? "通知テストです。オフライン報酬通知が利用できます。" : Body;
#if UNITY_IOS && !UNITY_EDITOR
                iOSNotificationCenter.ScheduleNotification(new iOSNotification
                {
                    Identifier = test ? TestNoticeId : NoticeId, Title = Title, Body = body,
                    ShowInForeground = test,
                    ForegroundPresentationOption = PresentationOption.Alert | PresentationOption.Sound,
                    Trigger = new iOSNotificationTimeIntervalTrigger
                    {
                        TimeInterval = TimeSpan.FromSeconds(Math.Max(1, seconds)), Repeats = false
                    }
                });
#elif UNITY_ANDROID && !UNITY_EDITOR
                AndroidNotificationCenter.RegisterNotificationChannel(
                    new AndroidNotificationChannel(NoticeId, "オフライン報酬", "オフライン報酬が上限に達したお知らせ", Importance.Default));
                var notification = new AndroidNotification(Title, body, DateTime.Now.AddSeconds(Math.Max(1, seconds)));
                AndroidNotificationCenter.SendNotificationWithExplicitID(notification, NoticeId,
                    test ? AndroidTestNoticeId : AndroidNoticeId);
#endif
                Debug.Log("[OfflineRewardNotification] " + (test ? "テスト" : "報酬") +
                    "通知を予約: " + Math.Ceiling(seconds) + "秒後" +
                    (NativeAvailable ? "" : "（Editor確認用）"));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] 通知を予約できません: " + exception.Message);
                return false;
            }
        }

        internal static void Cancel() => CancelNotice(false);

        private static void CancelNotice(bool test)
        {
            try
            {
#if UNITY_IOS && !UNITY_EDITOR
                string id = test ? TestNoticeId : NoticeId;
                iOSNotificationCenter.RemoveScheduledNotification(id);
                iOSNotificationCenter.RemoveDeliveredNotification(id);
#elif UNITY_ANDROID && !UNITY_EDITOR
                AndroidNotificationCenter.CancelNotification(test ? AndroidTestNoticeId : AndroidNoticeId);
#endif
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] 通知を解除できません: " + exception.Message);
            }
        }
    }
}
