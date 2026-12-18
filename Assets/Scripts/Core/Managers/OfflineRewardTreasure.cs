using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    public sealed partial class OfflineRewardManager
    {
        internal bool TryClaimChestReward(Action applyCooldown, Action rollbackCooldown, out string error)
        {
            error = null;
            if (!IsReady || IsAway || applyingRewards || !save.IsInitialized ||
                applyCooldown == null || rollbackCooldown == null)
            {
                error = "今は宝箱を開けません。";
                return false;
            }

            const double seconds = OfflineRewardRules.TreasureRewardSeconds;
            List<OfflineGainRecord> gains = CalculateOfflineGains(seconds);
            if (gains.Count == 0)
            {
                error = "先に記録モードで報酬が得られる記録を採用してください。";
                return false;
            }

            var snapshot = CaptureTreasureRollback();
            applyingRewards = true;
            try
            {
                applyCooldown();
                AwardReport(new OfflineRewardReport { elapsedSeconds = seconds, gains = gains }, false);
                // Payout and next chest time go into one save. Never touch regular unclaimed rewards.
                if (save.SaveGame()) return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                applyingRewards = false;
            }

            // Keep the chest available and restore all balances if the save did not commit.
            applyingRewards = true;
            try
            {
                rollbackCooldown();
                snapshot();
            }
            finally { applyingRewards = false; }
            error = "報酬を保存できませんでした。もう一度お試しください。";
            return false;
        }

        private Action CaptureTreasureRollback()
        {
            var savedMaterials = new List<MaterialInventoryRecord>();
            foreach (MaterialInventoryRecord item in materials.Records)
                savedMaterials.Add(new MaterialInventoryRecord { materialId = item.materialId, amount = item.amount });
            long gold = game.Gold;
            CharacterStats stats = ReincarnationRules.CopyStats(player.BaseStats);
            long hp = player.CurrentHp, mp = player.CurrentMp, experience = player.Experience;
            int level = player.Level, available = player.SkillPoints, spent = player.SpentSkillPoints;
            int reincarnations = player.ReincarnationCount;
            string book = player.ReincarnationBookId;
            bool autoAttack = player.AutoAttackEnabled;
            var monstersToRestore = monsters?.CaptureOfflineExperienceRollback();

            return () =>
            {
                game.RestoreGold(gold);
                materials.RestoreMaterials(savedMaterials);
                player.RestoreReincarnationProgress(book, available, spent, reincarnations);
                player.RestorePlayerState(stats, hp, mp, level, experience, autoAttack);
                monstersToRestore?.Invoke();
            };
        }
    }
}
