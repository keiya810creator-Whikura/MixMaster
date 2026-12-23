using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed partial class OfflineRewardManager : MonoBehaviour
    {
        public const float DefaultRecordDurationSeconds = OfflineRewardRules.RecordSeconds;
        private OfflineRecordProfile recordingProfile;
        private double recordingStartedAt;
        private DateTime checkpointUtc;
        private bool paused, focused = true, subscribed, applyingRewards, awayForAd;
        private bool reminderScheduled;
        private GameManager game;
        private PlayerManager player;
        private MonsterManager monsters;
        private MaterialInventoryManager materials;
        private SaveManager save;
        private TestModeManager testMode;
        private OfflineRewardReport pendingTestReward;
        private long observedGold;

        public bool IsReady { get; private set; }
        public bool IsRecording { get; private set; }
        public bool IsAway => paused || !focused;
        public OfflineRecordProfile LastCompletedProfile { get; private set; }
        public OfflineRecordProfile PendingProfile { get; private set; }
        public OfflineRewardReport PendingReward { get; private set; }
        internal OfflineRewardReport ClaimableReward => IsInTestMode ? pendingTestReward : PendingReward;
        internal bool IsInTestMode => testMode != null && testMode.IsTestMode;
        public event Action Changed;
        public event Action RecordingCompleted;
        public double RemainingSeconds => IsRecording
            ? Math.Max(0d, DefaultRecordDurationSeconds - (Time.realtimeSinceStartupAsDouble - recordingStartedAt)) : 0d;
        public string CheckpointUtcForSave =>
            (IsAway ? checkpointUtc : DateTime.UtcNow).ToString("o");

        private void CacheManagers()
        {
            if (game == null) game = GetComponent<GameManager>();
            if (player == null) player = GetComponent<PlayerManager>();
            if (monsters == null) monsters = GetComponent<MonsterManager>();
            if (materials == null) materials = GetComponent<MaterialInventoryManager>();
            if (save == null) save = GetComponent<SaveManager>();
            if (testMode == null) testMode = GetComponentInChildren<TestModeManager>(true);
        }

        private void Subscribe()
        {
            CacheManagers();
            if (game != null) observedGold = game.Gold;
            if (subscribed || game == null || player == null || materials == null) return;
            game.GoldChanged += HandleGoldChanged;
            materials.MaterialChanged += HandleMaterialChanged;
            player.ExperienceGained += HandleExperienceGained;
            subscribed = true;
        }

        private void OnEnable()
        {
            if (IsReady) Subscribe();
        }

        private void OnDisable()
        {
            if (subscribed)
            {
                if (game != null) game.GoldChanged -= HandleGoldChanged;
                if (materials != null) materials.MaterialChanged -= HandleMaterialChanged;
                if (player != null) player.ExperienceGained -= HandleExperienceGained;
            }
            subscribed = false;
            IsRecording = false;
            recordingProfile = null;
        }

        private void Update()
        {
            if (!IsReady) return;
            // If Unity continues running while unfocused, those frames already
            // produce normal rewards. Count only the actual suspended gap.
            if (IsAway) { checkpointUtc = DateTime.UtcNow; return; }
            if (IsRecording) TryFinishRecording();
        }

        public void RestoreLastCompletedProfile(OfflineRecordProfile profile)
        {
            RestoreProgress(profile, null, string.Empty);
        }

        public void RestoreProgress(OfflineRecordProfile profile, OfflineRecordProfile pending, string utc,
            bool? hasPending = null, OfflineRewardReport unclaimed = null)
        {
            LastCompletedProfile = OfflineRewardRules.CopyProfile(profile);
            PendingProfile = hasPending == false ? null : OfflineRewardRules.CopyProfile(pending);
            // Unity inline serialization can materialize an absent null profile
            // as an empty object. Pre-v20 saves have no explicit presence flag.
            if (!hasPending.HasValue && PendingProfile != null &&
                string.IsNullOrWhiteSpace(PendingProfile.mapId) && PendingProfile.gains.Count == 0)
                PendingProfile = null;
            recordingProfile = null;
            IsRecording = false;
            PendingReward = OfflineRewardRules.CopyReport(unclaimed);
            pendingTestReward = null;
            IsReady = false;
            if (!OfflineRewardRules.TryParseUtc(utc, out checkpointUtc))
                checkpointUtc = DateTime.UtcNow;
        }

        // Called only after every inventory, player and party has loaded.
        public void InitializeAfterLoad()
        {
            Subscribe();
            IsReady = game != null && player != null && materials != null && save != null;
            if (!IsReady) return;
            AccumulateOfflineRewards(DateTime.UtcNow);
            OfflineRewardNotification.Cancel();
            reminderScheduled = false;
            Changed?.Invoke();
        }

        public bool TryBeginRecording(string mapId, out string error)
        {
            error = null;
            if (!IsReady || IsAway || applyingRewards) { error = "記録を開始できません。"; return false; }
            if (IsRecording || PendingProfile != null) { error = "現在の記録結果を先に確認してください。"; return false; }
            recordingProfile = new OfflineRecordProfile
            {
                mapId = mapId ?? string.Empty,
                recordDurationSeconds = DefaultRecordDurationSeconds
            };
            recordingStartedAt = Time.realtimeSinceStartupAsDouble;
            IsRecording = true;
            Changed?.Invoke();
            return true;
        }

        public void BeginRecording(string mapId) => TryBeginRecording(mapId, out _);

        public void CancelRecording()
        {
            if (!IsRecording) return;
            IsRecording = false;
            recordingProfile = null;
            Changed?.Invoke();
        }

        public void RecordGain(string itemId, long amount) =>
            RecordGain(OfflineGainKind.Material, itemId, amount);

        private void RecordGain(OfflineGainKind kind, string id, long amount)
        {
            if (!IsRecording || IsAway || applyingRewards || amount <= 0L) return;
            // Events later in the deadline frame must not extend the sample.
            if (CanFinishRecording()) { TryFinishRecording(); return; }
            OfflineRewardRules.AddGain(recordingProfile.gains, kind, id, amount);
        }

        private void HandleGoldChanged(long balance)
        {
            long added = balance > observedGold ? balance - observedGold : 0L;
            observedGold = balance;
            RecordGain(OfflineGainKind.Gold, null, added);
        }
        private void HandleMaterialChanged(string id, long delta, long total) => RecordGain(id, delta);
        private void HandleExperienceGained(long amount) => RecordGain(OfflineGainKind.Experience, null, amount);

        public bool CanFinishRecording() => IsRecording &&
            Time.realtimeSinceStartupAsDouble - recordingStartedAt >= DefaultRecordDurationSeconds;

        public bool TryFinishRecording()
        {
            if (!CanFinishRecording()) return false;
            IsRecording = false;
            PendingProfile = OfflineRewardRules.CopyProfile(recordingProfile);
            recordingProfile = null;
            SaveProgress();
            Changed?.Invoke();
            if (!IsAway) RecordingCompleted?.Invoke();
            return true;
        }

        public bool TryAcceptPendingProfile(out string error)
        {
            error = null;
            if (!IsReady || IsAway || PendingProfile == null) { error = "確認する記録がありません。"; return false; }
            OfflineRecordProfile old = LastCompletedProfile, pending = PendingProfile;
            DateTime previousCheckpoint = checkpointUtc;
            LastCompletedProfile = OfflineRewardRules.CopyProfile(pending);
            PendingProfile = null;
            checkpointUtc = DateTime.UtcNow;
            if (!save.SaveGame())
            {
                LastCompletedProfile = old;
                PendingProfile = pending;
                checkpointUtc = previousCheckpoint;
                error = "保存に失敗しました。もう一度お試しください。";
                return false;
            }
            PrepareTestReward();
            Changed?.Invoke();
            return true;
        }

        public bool TryDiscardPendingProfile(out string error)
        {
            error = null;
            OfflineRecordProfile pending = PendingProfile;
            PendingProfile = null;
            if (save != null && !save.SaveGame())
            {
                PendingProfile = pending;
                error = "保存に失敗しました。もう一度お試しください。";
                return false;
            }
            Changed?.Invoke();
            return true;
        }

        public List<OfflineGainRecord> CalculateOfflineGains(double seconds) =>
            OfflineRewardRules.Calculate(LastCompletedProfile, seconds);

        public void SetApplicationPaused(bool value)
        {
            bool wasAway = IsAway;
            bool enteredBackground = value && !paused;
            paused = value;
            HandleActivityTransition(wasAway);
            // Refresh the same notification ID at actual suspension, since
            // focus loss can precede it on mobile devices.
            if (enteredBackground) ScheduleReminder();
        }
        public void SetApplicationFocused(bool value)
        {
            bool wasAway = IsAway;
            focused = value;
            HandleActivityTransition(wasAway);
            // Some mobile lifecycle paths report loss of focus first (or only).
            // Do not rely on a single OnApplicationPause callback.
            if (!wasAway && IsAway) ScheduleReminder();
        }
        private void HandleActivityTransition(bool wasAway)
        {
            if (!IsReady || wasAway == IsAway) return;
            if (IsAway)
            {
                checkpointUtc = DateTime.UtcNow;
                awayForAd = RewardedAdManager.Instance?.IsShowing == true;
                if (!TryFinishRecording())
                {
                    CancelRecording();
                    SaveProgress();
                }
            }
            else if (awayForAd)
            {
                awayForAd = false;
                checkpointUtc = DateTime.UtcNow;
            }
            else AccumulateOfflineRewards(DateTime.UtcNow);
            if (!IsAway)
            {
                OfflineRewardNotification.Cancel();
                reminderScheduled = false;
            }
            // Panels must also close while away when there are no gains or
            // active recording to publish a resource/recording change.
            Changed?.Invoke();
        }

        public void PrepareForQuit()
        {
            if (!TryFinishRecording()) CancelRecording();
            if (!IsAway) checkpointUtc = DateTime.UtcNow;
            // If neither lifecycle callback successfully reserved a notice,
            // a quit callback gets one last opportunity. Do not postpone an
            // existing notice when the suspended app is terminated.
            if (!reminderScheduled) ScheduleReminder();
        }

        private void AccumulateOfflineRewards(DateTime now)
        {
            if (!IsReady || applyingRewards) return;
            double seconds = OfflineRewardRules.EligibleAwaySeconds(
                (now - checkpointUtc).TotalSeconds, PendingReward?.elapsedSeconds ?? 0d);
            checkpointUtc = now;
            List<OfflineGainRecord> calculated = CalculateOfflineGains(seconds);
            if (calculated.Count > 0)
            {
                if (PendingReward == null) PendingReward = new OfflineRewardReport();
                PendingReward.elapsedSeconds += seconds;
                foreach (OfflineGainRecord gain in calculated)
                    OfflineRewardRules.AddGain(PendingReward.gains, gain.kind, gain.itemId, gain.amount);
            }
            PrepareTestReward();
            // Save the unclaimed reward alongside the consumed offline interval.
            SaveProgress();
        }

        private void ScheduleReminder()
        {
            if (!IsReady || IsInTestMode || awayForAd || RewardedAdManager.Instance?.IsShowing == true ||
                (LastCompletedProfile?.gains?.Count ?? 0) == 0) return;

            double seconds = OfflineRewardRules.ReminderDelay(PendingReward?.elapsedSeconds ?? 0d);
            if (seconds > 0d)
                reminderScheduled |= OfflineRewardNotification.Schedule(seconds);
        }

        private void PrepareTestReward()
        {
            pendingTestReward = null;
            if (!IsInTestMode) return;

            double seconds = Math.Min(testMode.OfflineRewardSeconds, OfflineRewardRules.MaxUnclaimedSeconds);
            List<OfflineGainRecord> gains = CalculateOfflineGains(seconds);
            if (gains.Count > 0)
                pendingTestReward = new OfflineRewardReport { elapsedSeconds = seconds, gains = gains };
        }

        internal OfflineRewardReport GetClaimPreview()
        {
            OfflineRewardReport earned = ClaimableReward;
            if (earned == null) return null;
            var preview = new OfflineRewardReport { elapsedSeconds = earned.elapsedSeconds };
            foreach (OfflineGainRecord gain in earned.gains)
                OfflineRewardRules.AddGain(preview.gains, gain.kind, gain.itemId, ClaimAmount(gain));
            return preview;
        }

        private static long ClaimAmount(OfflineGainRecord gain)
        {
            switch (gain.kind)
            {
                case OfflineGainKind.Gold:
                    return RegionDeliveryManager.Scale(gain.amount, DeliveryBonus.OfflineGold);
                case OfflineGainKind.Experience:
                    return RegionDeliveryManager.Scale(gain.amount, DeliveryBonus.OfflineExperience);
                case OfflineGainKind.Material:
                    return RegionDeliveryManager.Add(gain.amount, DeliveryBonus.OfflineMaterial);
                default:
                    return gain.amount;
            }
        }

        internal bool TryClaimReward(OfflineRewardReport expected, bool doubleReward,
            out OfflineRewardReport receipt)
        {
            receipt = null;
            if (!IsReady || applyingRewards || expected == null || ClaimableReward != expected)
                return false;

            applyingRewards = true;
            if (expected == pendingTestReward)
                pendingTestReward = null;
            else
                PendingReward = null;
            try
            {
                receipt = AwardReport(expected, doubleReward);
                // Ownership and the cleared claim are saved together.
                SaveProgress();
            }
            finally { applyingRewards = false; }
            Changed?.Invoke();
            return true;
        }

        private OfflineRewardReport AwardReport(OfflineRewardReport report, bool doubleReward)
        {
            var receipt = new OfflineRewardReport { elapsedSeconds = report.elapsedSeconds };
            foreach (OfflineGainRecord gain in report.gains)
            {
                long amount = ClaimAmount(gain);
                if (doubleReward) amount = LongMath.SaturatingAdd(amount, amount);
                long actual = 0L;
                switch (gain.kind)
                {
                    case OfflineGainKind.Gold:
                        long before = game.Gold;
                        game.AddGold(amount);
                        actual = Math.Max(0L, game.Gold - before);
                        break;
                    case OfflineGainKind.Experience:
                        actual = AwardExperience(amount);
                        break;
                    case OfflineGainKind.Material:
                        actual = materials.AddMaterial(gain.itemId, amount);
                        break;
                }
                OfflineRewardRules.AddGain(receipt.gains, gain.kind, gain.itemId, actual);
            }
            return receipt;
        }

        private long AwardExperience(long amount)
        {
            long awarded = 0L;
            var party = monsters != null
                ? new List<string>(monsters.PartyMonsterUniqueIds) : new List<string>();
            if (player.Level < ExperienceProgression.MaxLevel)
            {
                player.AddExperience(amount);
                awarded = amount;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in party)
            {
                if (!seen.Add(id)) continue;
                OwnedMonsterRecord record = monsters.FindOwnedMonster(id);
                if (record == null || record.level >= ExperienceProgression.MaxLevel) continue;
                monsters.AddExperience(id, amount);
                awarded = amount; // One shared EXP rate, never multiplied by party size.
            }
            if (monsters != null)
                awarded = Math.Max(awarded, monsters.AwardFarmExperience(amount));
            return awarded;
        }

        private void SaveProgress()
        {
            if (save != null && !save.SaveGame())
                Debug.LogWarning("[OfflineReward] 保存を確認できませんでした。次の自動保存で再試行します。", this);
        }
    }
}
