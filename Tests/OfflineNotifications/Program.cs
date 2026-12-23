using System;
using System.Collections;
using System.Collections.Generic;
using MixMaster.Core;
using UnityEngine;
using Unity.Notifications.iOS;
using Unity.Notifications.Android;

namespace UnityEngine
{
    public static class PlayerPrefs
    {
        private static readonly Dictionary<string, int> values = new Dictionary<string, int>();
        public static int GetInt(string key, int fallback) =>
            values.TryGetValue(key, out int value) ? value : fallback;
        public static void SetInt(string key, int value) => values[key] = value;
        public static void DeleteKey(string key) => values.Remove(key);
        public static void Save() {}
    }
    public static class Debug
    {
        public static void Log(string message) {}
        public static void LogWarning(string message) {}
    }
    public static class Time { public static double realtimeSinceStartupAsDouble; }
    public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float seconds) {} }
}
namespace Unity.Notifications.iOS
{
    [Flags] public enum AuthorizationOption { Alert = 1, Sound = 2 }
    [Flags] public enum PresentationOption { Alert = 1, Sound = 2 }
    public enum AuthorizationStatus { NotDetermined, Denied, Authorized, Provisional }
    public class AuthorizationRequest : IDisposable
    {
        public static bool Allow = true;
        public bool IsFinished => true;
        public bool Granted => Allow;
        public AuthorizationRequest(AuthorizationOption options, bool remote)
        {
            iOSNotificationCenter.PendingPermissionPolls = Allow ? 3 : 0;
            if (!Allow) iOSNotificationCenter.Status = AuthorizationStatus.Denied;
        }
        public void Dispose() {}
    }
    public struct Settings { public AuthorizationStatus AuthorizationStatus; }
    public struct iOSNotificationTimeIntervalTrigger { public TimeSpan TimeInterval; public bool Repeats; }
    public class iOSNotification
    {
        public string Identifier, Title, Body;
        public bool ShowInForeground;
        public PresentationOption ForegroundPresentationOption;
        public iOSNotificationTimeIntervalTrigger Trigger;
    }
    public static class iOSNotificationCenter
    {
        public static AuthorizationStatus Status = AuthorizationStatus.NotDetermined;
        public static int PendingPermissionPolls;
        public static Dictionary<string, iOSNotification> Scheduled = new Dictionary<string, iOSNotification>();
        public static Settings GetNotificationSettings()
        {
            if (PendingPermissionPolls > 0 && --PendingPermissionPolls == 0)
                Status = AuthorizationStatus.Authorized;
            return new Settings { AuthorizationStatus = Status };
        }
        public static void ScheduleNotification(iOSNotification notification) =>
            Scheduled[notification.Identifier] = notification;
        public static void RemoveScheduledNotification(string id) => Scheduled.Remove(id);
        public static void RemoveDeliveredNotification(string id) {}
    }
}
namespace Unity.Notifications.Android
{
    public enum PermissionStatus { NotRequested, Denied, Allowed, RequestPending }
    public class PermissionRequest
    {
        public static bool Allow = true;
        public PermissionStatus Status;
        public PermissionRequest()
        {
            Status = AndroidNotificationCenter.UserPermissionToPost =
                Allow ? PermissionStatus.Allowed : PermissionStatus.Denied;
        }
    }
    public enum Importance { Default }
    public struct AndroidNotificationChannel
    {
        public AndroidNotificationChannel(string id, string name, string description, Importance importance) {}
    }
    public struct AndroidNotification
    {
        public string Title, Text;
        public DateTime FireTime;
        public AndroidNotification(string title, string text, DateTime fireTime)
        {
            Title = title; Text = text; FireTime = fireTime;
        }
    }
    public static class AndroidNotificationCenter
    {
        public static PermissionStatus UserPermissionToPost;
        public static Dictionary<int, AndroidNotification> Scheduled = new Dictionary<int, AndroidNotification>();
        public static void RegisterNotificationChannel(AndroidNotificationChannel channel) {}
        public static void SendNotificationWithExplicitID(AndroidNotification notification, string channelId, int id) =>
            Scheduled[id] = notification;
        public static void CancelNotification(int id) => Scheduled.Remove(id);
    }
}

internal static class Program
{
    private static int checks;
    private static void Check(bool condition)
    {
        if (!condition) throw new Exception($"Failed assertion {checks + 1}");
        checks++;
    }

    private static int Run(IEnumerator routine)
    {
        int yields = 0;
        while (routine.MoveNext())
        {
            Time.realtimeSinceStartupAsDouble += .1d;
            if (++yields > 50) throw new Exception("Permission callback stuck.");
        }
        return yields;
    }

    public static int Main()
    {
        Check(!OfflineRewardNotification.Enabled);
        Check(!OfflineRewardNotification.Schedule(21600));
        bool allowed = false;
        int yields = Run(OfflineRewardNotification.RequestPermission(value => allowed = value));
        Check(allowed && OfflineRewardNotification.Enabled && OfflineRewardNotification.PermissionGranted);
        Check(OfflineRewardNotification.Schedule(21600));
        Check(OfflineRewardNotification.Schedule(3600));
        Check(!OfflineRewardNotification.Schedule(0));
        Check(!OfflineRewardNotification.Schedule(double.NaN));
        Check(!OfflineRewardNotification.Schedule(double.PositiveInfinity));
#if UNITY_IOS && !UNITY_EDITOR
        Check(yields > 0);
        Check(iOSNotificationCenter.Scheduled.Count == 1);
        var full = iOSNotificationCenter.Scheduled["mixmaster.offline.reward.full"];
        Check(full.Trigger.TimeInterval == TimeSpan.FromHours(1) && !full.ShowInForeground && !full.Trigger.Repeats);
        Check(OfflineRewardNotification.ScheduleTest());
        var test = iOSNotificationCenter.Scheduled["mixmaster.offline.reward.test"];
        Check(test.Trigger.TimeInterval == TimeSpan.FromSeconds(10) && test.ShowInForeground);
        OfflineRewardNotification.Cancel();
        Check(iOSNotificationCenter.Scheduled.Count == 1 && iOSNotificationCenter.Scheduled.ContainsKey(test.Identifier));
        OfflineRewardNotification.Disable();
        Check(iOSNotificationCenter.Scheduled.Count == 0);
        iOSNotificationCenter.Status = AuthorizationStatus.Denied;
        AuthorizationRequest.Allow = false;
#elif UNITY_ANDROID && !UNITY_EDITOR
        Check(AndroidNotificationCenter.Scheduled.Count == 1);
        Check((AndroidNotificationCenter.Scheduled[604940].FireTime - DateTime.Now).TotalSeconds > 3590);
        Check(OfflineRewardNotification.ScheduleTest());
        Check(AndroidNotificationCenter.Scheduled.Count == 2 &&
            (AndroidNotificationCenter.Scheduled[604941].FireTime - DateTime.Now).TotalSeconds <= 10);
        OfflineRewardNotification.Cancel();
        Check(AndroidNotificationCenter.Scheduled.Count == 1 && AndroidNotificationCenter.Scheduled.ContainsKey(604941));
        OfflineRewardNotification.Disable();
        Check(AndroidNotificationCenter.Scheduled.Count == 0);
        AndroidNotificationCenter.UserPermissionToPost = PermissionStatus.Denied;
        PermissionRequest.Allow = false;
#else
        Check(!OfflineRewardNotification.NativeAvailable && !OfflineRewardNotification.ScheduleTest());
        Check(iOSNotificationCenter.Scheduled.Count == 0 && AndroidNotificationCenter.Scheduled.Count == 0);
        OfflineRewardNotification.Disable();
#endif
        Check(!OfflineRewardNotification.Enabled);
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        Run(OfflineRewardNotification.RequestPermission(value => allowed = value));
        Check(!allowed && !OfflineRewardNotification.Enabled && !OfflineRewardNotification.PermissionGranted);
        Check(!OfflineRewardNotification.Schedule(1) && !OfflineRewardNotification.ScheduleTest());
#endif
        Console.WriteLine($"PASS: {checks} notification backend assertions.");
        return 0;
    }
}
