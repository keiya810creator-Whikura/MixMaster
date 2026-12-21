#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
#if UNITY_IOS
using Unity.Notifications.iOS;
#else
using Unity.Notifications.Android;
#endif

namespace MixMaster.Core
{
    /// <summary>Per-device, opt-in local reminder. Does not affect reward accrual.</summary>
    internal static class OfflineRewardNotification
    {
        private const string OptInKey = "mixmaster_offline_full_notification";
        private const string NoticeId = "mixmaster.offline.reward.full";
        private const int AndroidNoticeId = 604940;
        private const string Title = "ミックステイマー";
        private const string Body = "オフライン報酬が6時間分たまりました。受け取りましょう！";

        internal static bool Enabled => PlayerPrefs.GetInt(OptInKey, 0) == 1;

        internal static void Disable()
        {
            PlayerPrefs.DeleteKey(OptInKey);
            PlayerPrefs.Save();
            Cancel();
        }

        internal static IEnumerator RequestPermission(Action<bool> completed)
        {
#if UNITY_IOS
            using (var request = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Sound, false))
            {
                while (!request.IsFinished) yield return null;
                FinishPermission(request.Granted, completed);
            }
#else
            if (AndroidNotificationCenter.UserPermissionToPost == PermissionStatus.Allowed)
            {
                FinishPermission(true, completed);
                yield break;
            }
            var request = new PermissionRequest();
            while (request.Status == PermissionStatus.RequestPending) yield return null;
            FinishPermission(request.Status == PermissionStatus.Allowed, completed);
#endif
        }

        private static void FinishPermission(bool allowed, Action<bool> completed)
        {
            if (allowed)
            {
                PlayerPrefs.SetInt(OptInKey, 1);
                PlayerPrefs.Save();
            }
            completed?.Invoke(allowed);
        }

        internal static void Schedule(double seconds)
        {
            if (!Enabled || !(seconds > 0d) || double.IsInfinity(seconds)) return;
            try
            {
                Cancel();
#if UNITY_IOS
                var status = iOSNotificationCenter.GetNotificationSettings().AuthorizationStatus;
                if (status != AuthorizationStatus.Authorized && status != AuthorizationStatus.Provisional)
                    return;
                iOSNotificationCenter.ScheduleNotification(new iOSNotification
                {
                    Identifier = NoticeId, Title = Title, Body = Body,
                    ShowInForeground = false,
                    Trigger = new iOSNotificationTimeIntervalTrigger
                    {
                        TimeInterval = TimeSpan.FromSeconds(Math.Max(1, seconds)), Repeats = false
                    }
                });
#else
                if (AndroidNotificationCenter.UserPermissionToPost != PermissionStatus.Allowed) return;
                AndroidNotificationCenter.RegisterNotificationChannel(
                    new AndroidNotificationChannel(NoticeId, "オフライン報酬", "オフライン報酬が上限に達したお知らせ", Importance.Default));
                var notification = new AndroidNotification(Title, Body, DateTime.Now.AddSeconds(Math.Max(1, seconds)));
                AndroidNotificationCenter.SendNotificationWithExplicitID(notification, NoticeId, AndroidNoticeId);
#endif
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] 通知を予約できません: " + exception.Message);
            }
        }

        internal static void Cancel()
        {
            try
            {
#if UNITY_IOS
                iOSNotificationCenter.RemoveScheduledNotification(NoticeId);
                iOSNotificationCenter.RemoveDeliveredNotification(NoticeId);
#else
                AndroidNotificationCenter.CancelNotification(AndroidNoticeId);
#endif
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[OfflineRewardNotification] 通知を解除できません: " + exception.Message);
            }
        }
    }
}
#endif
