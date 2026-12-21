using UnityEngine;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.UI;

namespace MixMaster.Monsters
{
    [DisallowMultipleComponent]
    public sealed class MonsterRuntimeSetup : MonoBehaviour
    {
        [Header("Definition")]
        [SerializeField] private MonsterSO monsterDefinition;
        [SerializeField, Min(1)] private int level = 1;

        [Header("Runtime Individual")]
        [SerializeField] private MonsterIndividualValues individualValues =
            new MonsterIndividualValues();

        [SerializeField] private TitleSO title;

        [Header("Visual")]
        [SerializeField] private SpriteRenderer spriteRenderer;

        private EnemyHealth enemyHealth;
        private EnemyCombatAI enemyCombatAI;
        private EnemyWanderAI wanderAI;
        private EnemyMaterialDropController materialDropController;
        private EnemyMonsterDropController monsterDropController;
        private bool initialized;
        private static PlayerManager rewardPlayer;
        private static MonsterManager rewardMonsters;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRewardReferences() { rewardPlayer = null; rewardMonsters = null; }
        private static MonsterManager RewardMonsters()
        {
            if (rewardMonsters == null)
                rewardMonsters = GameManager.Instance != null ? GameManager.Instance.GetComponent<MonsterManager>() : null;
            if (rewardMonsters == null) rewardMonsters = FindFirstObjectByType<MonsterManager>();
            return rewardMonsters;
        }
        private static PlayerManager RewardPlayer()
        {
            if (rewardPlayer == null)
                rewardPlayer = GameManager.Instance != null ? GameManager.Instance.GetComponent<PlayerManager>() : null;
            if (rewardPlayer == null) rewardPlayer = FindFirstObjectByType<PlayerManager>();
            return rewardPlayer;
        }

        public MonsterSO Definition => monsterDefinition;
        public int Level => level;
        public MonsterIndividualValues IndividualValues => individualValues;
        public TitleSO Title => title;
        public CharacterStats CurrentStats { get; private set; }

        private void Awake()
        {
            CacheComponents();
        }

        private void OnEnable()
        {
            CacheComponents();
            if (enemyHealth != null)
            {
                enemyHealth.Died -= HandleDefeated;
                enemyHealth.Died += HandleDefeated;
            }
        }

        private void OnDisable()
        {
            if (enemyHealth != null)
                enemyHealth.Died -= HandleDefeated;
        }

        private void Start()
        {
            if (!initialized && monsterDefinition != null)
            {
                level = RollNonDungeonLevel(level);
                ApplyDefinition();
            }
        }

        internal static int RollNonDungeonLevel(int baseLevel)
        {
            double scaled = (double)Mathf.Max(1, baseLevel) * Random.Range(0.8f, 1.2f);
            return (int)System.Math.Min(int.MaxValue,
                System.Math.Max(1d, System.Math.Round(scaled, System.MidpointRounding.AwayFromZero)));
        }

        internal bool RaidRewardsOnly { get; set; }

        private void HandleDefeated(EnemyHealth defeatedEnemy)
        {
            if (monsterDefinition == null) return;
            var killer = defeatedEnemy?.LastHitSource;
            bool firstDefeat = EncyclopediaManager.Instance?.RecordDefeat(monsterDefinition.monsterId) == true;
            if (RaidRewardsOnly) return;
            if (monsterDropController != null && monsterDropController.isActiveAndEnabled)
                monsterDropController.AwardMonster(firstDefeat,
                    defeatedEnemy != null && defeatedEnemy.IsFieldGiant ? individualValues : null);

            DungeonEnemyRole role = defeatedEnemy != null ? defeatedEnemy.DungeonRole : DungeonEnemyRole.None;
            bool strongFieldEnemy = RegionDeliveryManager.IsField && defeatedEnemy != null && defeatedEnemy.IsBoss;

            // Share the base reward for gold and EXP: numeric ID x appearance
            // stage, independent of the enemy's rolled combat level.
            string monsterId = monsterDefinition.monsterId ?? string.Empty;
            int suffix = monsterId.LastIndexOf('_');
            string numberText = suffix >= 0
                ? monsterId.Substring(suffix + 1) : monsterId;
            bool hasMonsterNumber = long.TryParse(numberText,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out long monsterNumber) && monsterNumber > 0L;
            long baseReward = hasMonsterNumber
                ? LongMath.SaturatingMultiply(monsterNumber, Mathf.Max(1, monsterDefinition.appearanceStage))
                : 0L;
            if (baseReward > 0L)
            {
                long goldReward = baseReward;
                if (title != null)
                    goldReward = LongMath.SaturatingMultiply(goldReward, 2L);

                goldReward = SkillPassiveRules.Increase(goldReward,
                    SkillProgressionManager.PartyBonus(SkillPassiveType.DefeatGold));
                goldReward = SkillPassiveRules.Increase(goldReward,
                    System.Math.Min(50d, SkillPassiveRules.KillerValue(killer, SkillPassiveType.KillGoldPercent)));

                goldReward = RegionDeliveryManager.Add(goldReward, DeliveryBonus.DefeatGold);
                if (strongFieldEnemy)
                    goldReward = RegionDeliveryManager.Add(goldReward, DeliveryBonus.StrongEnemyGold);
                if (role == DungeonEnemyRole.MidBoss)
                    goldReward = RegionDeliveryManager.Add(goldReward, DeliveryBonus.MidBossGold);

                GameManager game = GameManager.Instance != null
                    ? GameManager.Instance
                    : FindFirstObjectByType<GameManager>();
                if (game != null)
                    game.AddGold(goldReward);
            }

            // Intimacy is credited to the individual that dealt the
            // lethal hit, not every party member. This also runs for
            // enemies that do not grant normal EXP.
            MonsterManager killerMonsters = RewardMonsters();
            if (killerMonsters != null &&
                killer != null &&
                killer.sourceType >= MaterialDropSourceType.Party1 &&
                killer.sourceType <= MaterialDropSourceType.Party3 &&
                !string.IsNullOrWhiteSpace(killer.ownedMonsterUniqueId))
            {
                killerMonsters.AddPersonalKill(killer.ownedMonsterUniqueId);
            }

            // Keep zero-EXP species excluded. Positive legacy CSV values no longer set the base amount.
            if (monsterDefinition.experienceReward <= 0L || baseReward <= 0L)
                return;

            long reward = SkillPassiveRules.Increase(baseReward,
                SkillProgressionManager.PartyBonus(SkillPassiveType.DefeatExperience) +
                EquipmentDropOptions.PartyBonus(EquipmentOptionKind.Experience));
            reward = SkillPassiveRules.Increase(reward,
                System.Math.Min(40d, SkillPassiveRules.KillerValue(killer, SkillPassiveType.KillExperiencePercent)));

            if (strongFieldEnemy)
                reward = RegionDeliveryManager.Scale(reward, DeliveryBonus.StrongEnemyExperience);
            if (role == DungeonEnemyRole.FinalBoss)
                reward = RegionDeliveryManager.Scale(reward, DeliveryBonus.FinalBossExperience);

            RewardPlayer()?.AddExperience(
                RegionDeliveryManager.Scale(reward, DeliveryBonus.PlayerExperience));

            MonsterManager monsters = RewardMonsters();
            if (monsters == null)
                return;

            var party = monsters.PartyMonsterUniqueIds;
            long partyReward = RegionDeliveryManager.Scale(reward, DeliveryBonus.PartyExperience);
            for (int i = 0; i < party.Count; i++)
                monsters.AddExperience(party[i], partyReward);
            monsters.AwardFarmExperience(reward);
        }

        public void Initialize(
            MonsterSO definition,
            int monsterLevel = 1)
        {
            Initialize(
                definition,
                monsterLevel,
                null,
                null);
        }

        public void Initialize(
            MonsterSO definition,
            int monsterLevel,
            MonsterIndividualValues ivs,
            TitleSO monsterTitle)
        {
            monsterDefinition = definition;
            level = Mathf.Max(1, monsterLevel);

            if (ivs != null)
                individualValues = ivs;

            individualValues ??=
                new MonsterIndividualValues();

            title = monsterTitle;
            initialized = true;

            ApplyDefinition();
        }

        internal void InitializeFieldGiant(MonsterSO definition, int ordinaryLevel)
        {
            CacheComponents();
            enemyHealth.ConfigureFieldGiant();
            Initialize(definition, GiantFieldRules.Level(ordinaryLevel),
                GiantFieldRules.RollIndividualValues(Random.Range), null);
            gameObject.AddComponent<GiantFieldAura>().Initialize(spriteRenderer);
            MapBuildingUIRouter.RegisterGiantChallenge(enemyHealth);
        }

        public void Reapply()
        {
            if (monsterDefinition == null)
                return;

            ApplyDefinition();
        }

        private void ApplyDefinition()
        {
            if (monsterDefinition == null)
                return;

            CacheComponents();

            individualValues ??=
                new MonsterIndividualValues();

            CurrentStats =
                StatCalculator.CalculateMonsterStats(
                    monsterDefinition,
                    level,
                    individualValues,
                    title);

            if (spriteRenderer != null &&
                monsterDefinition.sprite != null)
            {
                spriteRenderer.sprite =
                    monsterDefinition.sprite;
            }

            if (enemyHealth != null)
            {
                enemyHealth.SetStats(
                    CurrentStats.maxHp,
                    CurrentStats.maxMp,
                    CurrentStats.defense,
                    CurrentStats.magicDefense,
                    true);
            }

            if (enemyCombatAI != null)
            {
                enemyCombatAI.ApplyMonsterData(
                    monsterDefinition,
                    CurrentStats);
            }

            if (wanderAI != null)
            {
                wanderAI.SetMoveSpeed(
                    CurrentStats.moveSpeed);
            }

            if (materialDropController != null)
            {
                materialDropController.Configure(
                    monsterDefinition);
            }

            if (monsterDropController != null)
            {
                monsterDropController.Configure(
                    monsterDefinition);
            }
        }

        private void CacheComponents()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer =
                    GetComponentInChildren<SpriteRenderer>();
            }

            enemyHealth =
                GetComponent<EnemyHealth>();

            if (enemyHealth == null)
                enemyHealth = gameObject.AddComponent<EnemyHealth>();

            enemyCombatAI =
                GetComponent<EnemyCombatAI>();

            if (enemyCombatAI == null)
                enemyCombatAI = gameObject.AddComponent<EnemyCombatAI>();

            wanderAI =
                GetComponent<EnemyWanderAI>();

            materialDropController =
                GetComponent<EnemyMaterialDropController>();

            if (materialDropController == null)
            {
                materialDropController =
                    gameObject.AddComponent<EnemyMaterialDropController>();
            }

            monsterDropController =
                GetComponent<EnemyMonsterDropController>();

            if (monsterDropController == null)
            {
                monsterDropController =
                    gameObject.AddComponent<EnemyMonsterDropController>();
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            level = Mathf.Max(1, level);

            individualValues ??=
                new MonsterIndividualValues();

            individualValues.ClampAll();
        }
#endif
    }
}
