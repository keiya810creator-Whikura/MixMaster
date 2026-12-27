using System;
using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.Player;
using MixMaster.Monsters;
using MixMaster.UI;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;

namespace MixMaster.Combat
{
    [DisallowMultipleComponent]
    public sealed class SkillActor : MonoBehaviour
    {
        private sealed class Status
        {
            public string key;
            public SkillAffix effect;
            public float until, next;
            public int stacks = 1;
            public long tickDamage;
            public MaterialDropSourceInfo source;
        }
        public static readonly List<SkillActor> Active = new List<SkillActor>();
        public static SkillActor PlayerActor { get; private set; }
        public static bool ApplyingSkill { get; private set; }
        internal event Action<long> HealingPerformed;
        private readonly List<Status> statuses = new List<Status>();
        private readonly List<Status> statusSnapshot = new List<Status>();
        private readonly List<int> castOrder = new List<int>();
        private readonly List<int> randomizedCastOrder = new List<int>();
        private Comparison<SkillActor> candidateDistanceComparison;
        private static readonly Comparison<SkillActor> CandidateHealthComparison = (a,b) =>
            ((double)a.Hp/Math.Max(1,a.Stats.maxHp)).CompareTo((double)b.Hp/Math.Max(1,b.Stats.maxHp));
        private bool randomizeAutoSkills;

        internal void RandomizeAutoSkills() => randomizeAutoSkills = true;
        private readonly double[] statusPercent = new double[8], statusFlat = new double[8];
        private Func<SkillPassiveType, double> passiveAmount;
        private SkillProgressionManager cachedPassiveManager;
        private int cachedPassiveRevision;
        private float cachedStatsTime;
        private StatsInput cachedInput;
        private readonly Dictionary<string, float> readyAt = new Dictionary<string, float>();
        private bool useLocalCooldowns;
        private Dictionary<string, float> Cooldowns =>
            !useLocalCooldowns && !IsEnemy && !string.IsNullOrEmpty(ownerId) && SkillProgressionManager.Instance != null
                ? SkillProgressionManager.Instance.Cooldowns(ownerId) : readyAt;
        private readonly Dictionary<int, float> intervals = new Dictionary<int, float>();
        private readonly Dictionary<int, int> hitsAt = new Dictionary<int, int>(), damageAt = new Dictionary<int, int>(), killsAt = new Dictionary<int, int>();
        private int normalHits, damageEvents, kills, lastAttackSequence;
        private int ruleRevision = -1;
        private int pendingSlot = -1;
        private PlayerManager player;
        private PlayerAutoAttack playerCombat;
        private PartyMemberCombat party;
        private EnemyHealth enemy;
        private CharacterStats enemyBase = new CharacterStats();
        private MonsterSO species;
        private string ownerId;
        private float nextCheck, globalUntil, finishAt, confusedAttackAt;
        private SkillSO casting;
        private SkillActor castTarget;
        private SpriteRenderer bodySprite;
        private PlayerController playerAppearance;
        private int cachedFrame = -1;
        private CharacterStats cachedStats, cachedBase;
        private readonly struct StatsInput : IEquatable<StatsInput>
        {
            private readonly long maxHp;
            private readonly long maxMp;
            private readonly long attack;
            private readonly long magic;
            private readonly long defense;
            private readonly long magicDefense;
            private readonly float moveSpeed;
            private readonly float attackSpeed;
            private readonly float attackRange;
            private readonly float criticalRate;
            private readonly float criticalMultiplier;
            private readonly float dropRateBonus;
            private readonly ElementType element;
            private readonly float fire;
            private readonly float water;
            private readonly float wind;
            private readonly float lightning;
            private readonly float light;
            private readonly float dark;
            private readonly bool hasResistances;
            public StatsInput(CharacterStats stats)
            {
                maxHp = stats.maxHp;
                maxMp = stats.maxMp;
                attack = stats.attack;
                magic = stats.magic;
                defense = stats.defense;
                magicDefense = stats.magicDefense;
                moveSpeed = stats.moveSpeed;
                attackSpeed = stats.attackSpeed;
                attackRange = stats.attackRange;
                criticalRate = stats.criticalRate;
                criticalMultiplier = stats.criticalMultiplier;
                dropRateBonus = stats.dropRateBonus;
                element = stats.element;
                fire = stats.resistances?.fire ?? 0f;
                water = stats.resistances?.water ?? 0f;
                wind = stats.resistances?.wind ?? 0f;
                lightning = stats.resistances?.lightning ?? 0f;
                light = stats.resistances?.light ?? 0f;
                dark = stats.resistances?.dark ?? 0f;
                hasResistances = stats.resistances != null;
            }
            public bool Equals(StatsInput other) =>
                maxHp == other.maxHp &&
                maxMp == other.maxMp &&
                attack == other.attack &&
                magic == other.magic &&
                defense == other.defense &&
                magicDefense == other.magicDefense &&
                moveSpeed == other.moveSpeed &&
                attackSpeed == other.attackSpeed &&
                attackRange == other.attackRange &&
                criticalRate == other.criticalRate &&
                criticalMultiplier == other.criticalMultiplier &&
                dropRateBonus == other.dropRateBonus &&
                element == other.element &&
                fire == other.fire &&
                water == other.water &&
                wind == other.wind &&
                lightning == other.lightning &&
                light == other.light &&
                dark == other.dark &&
                hasResistances == other.hasResistances;
        }
        public string OwnerId => ownerId;
        public bool IsEnemy => enemy != null;
        public bool IsPlayer => playerCombat != null;
        // Aim at the upper body for single-ally support. Area centers stay on the ground.
        public Vector3 SkillEffectPosition(SkillSO skill)
        {
            if (skill == null ||
                (skill.targetType != SkillTargetType.SingleAlly && skill.targetType != SkillTargetType.Self) ||
                (skill.application != SkillApplication.SelectedTarget && skill.application != SkillApplication.Self))
                return transform.position;
            if (IsPlayer && playerAppearance == null)
                playerAppearance = GetComponent<PlayerController>();
            if (playerAppearance == null && bodySprite == null)
                bodySprite = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
            SpriteRenderer visible = playerAppearance != null ? playerAppearance.AppearanceRenderer : bodySprite;
            if (visible == null || visible.sprite == null || !visible.enabled)
                return transform.position + Vector3.up * .5f;
            Bounds bounds = visible.bounds;
            return new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * .8f, transform.position.z);
        }
        public bool Alive => isActiveAndEnabled && (enemy != null ? enemy.IsAlive : party != null ? party.IsAlive : player != null && player.CurrentHp > 0);
        public long Hp => enemy != null ? enemy.CurrentHp : party != null ? party.CurrentHp : player != null ? player.CurrentHp : 0;
        public long Mp => enemy != null ? enemy.CurrentMp : party != null ? party.CurrentMp : player != null ? player.CurrentMp : 0;
        public CharacterStats Stats
        {
            get
            {
                if (enemy != null) { enemyBase.maxHp=enemy.MaxHp;enemyBase.maxMp=enemy.MaxMp;enemyBase.defense=enemy.BaseDefense;enemyBase.magicDefense=enemy.BaseMagicDefense; }
                return Effective(enemy != null ? enemyBase : party != null ? party.BaseStats : player != null ? player.UnmodifiedStats : new CharacterStats());
            }
        }
        public bool MovementBlocked => Has(SkillAilment.Freeze) || Has(SkillAilment.Paralysis) || Has(SkillAilment.Sleep);
        public bool NormalAttackBlocked => isActiveAndEnabled && (MovementBlocked || Has(SkillAilment.Confusion) || (casting != null && Time.time < finishAt));
        public bool SkillBlocked => MovementBlocked || Has(SkillAilment.Silence);
        public float MovementRatio => Stats.moveSpeed / Mathf.Max(0.1f, enemy != null ? enemyBase.moveSpeed : party != null ? party.BaseStats.moveSpeed : player.UnmodifiedStats.moveSpeed);
        public static SkillActor Ensure(GameObject go)
        {
            var actor=go.GetComponent<SkillActor>()??go.AddComponent<SkillActor>();
            actor.enabled=true;actor.ResolveReferences();return actor;
        }
        private void ResolveReferences()
        {
            party=GetComponent<PartyMemberCombat>();enemy=party==null?GetComponent<EnemyHealth>():null;playerCombat=GetComponent<PlayerAutoAttack>();
            if(playerCombat!=null){player=FindFirstObjectByType<PlayerManager>();ownerId="player";PlayerActor=this;}
        }
        private void Awake()
        {
            ResolveReferences();
        }
        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); if(IsPlayer)PlayerActor=this; }
        public void ResetTransient() { nextTraitFollowUp = 0f; statuses.Clear(); casting=null; pendingSlot=-1; cachedFrame=-1; ruleRevision=-1; }
        // A loadout replacement cancels its old pending cast/trigger counters,
        // while existing buffs, debuffs and cooldowns remain in force.
        internal void CancelPresetCast()
        {
            casting = null; castTarget = null; pendingSlot = -1;
            intervals.Clear(); hitsAt.Clear(); damageAt.Clear(); killsAt.Clear();
            normalHits = 0; damageEvents = 0; kills = 0;
            cachedFrame = -1; ruleRevision = -1;
        }
        private void OnDisable() { Active.Remove(this); ResetTransient(); if (PlayerActor == this) PlayerActor = null; }
        public void Configure(MonsterSO monster, string individualId, CharacterStats enemyStats = null)
        {
            ResolveReferences();ResetTransient();
            species = monster; ownerId = individualId;
            useLocalCooldowns = !gameObject.scene.GetPhysicsScene2D().Equals(Physics2D.defaultPhysicsScene);
            if (enemyStats != null) enemyBase = ReincarnationRules.CopyStats(enemyStats);
            statuses.Clear(); readyAt.Clear(); intervals.Clear(); hitsAt.Clear(); damageAt.Clear(); killsAt.Clear(); casting = null; cachedFrame = -1;
            if (IsEnemy && species != null)
                foreach (var s in species.enemySkills) if (s != null) readyAt[s.skillId] = Time.time + s.cooldown;
        }
        public bool Has(SkillAilment ailment)
        {
            foreach (var status in statuses)
                if (status.effect.ailment == ailment && status.until > Time.time) return true;
            return false;
        }
        internal double RaidDamageBonus => PassiveAmount(SkillPassiveType.RaidDamage);
        private float nextTraitFollowUp;
        private double CombatTrait(SkillPassiveType type) => IsEnemy ? 0d : PassiveAmount(type) / 100d;
        private double CombatHpRatio => Hp / (double)Math.Max(1L, Stats.maxHp);

        internal float TraitResistance(float resistance, ElementType element) =>
            element == ElementType.None || resistance <= 0 ? resistance :
            resistance * (1f - (float)Math.Min(.35, Math.Max(0d, CombatTrait(SkillPassiveType.ElementPierce))));

        internal double TraitDamageBonus(double defenderHpRatio, bool boss)
        {
            if (IsEnemy) return 0;
            double bonus = boss ? CombatTrait(SkillPassiveType.BossSlayer) : 0d;
            if (defenderHpRatio <= .30) bonus += CombatTrait(SkillPassiveType.ExecuteDamage);
            if (defenderHpRatio >= .90) bonus += CombatTrait(SkillPassiveType.OpeningDamage);
            double hp = CombatHpRatio;
            if (hp <= .35) bonus += CombatTrait(SkillPassiveType.WoundedDamage);
            if (hp >= .80) bonus += CombatTrait(SkillPassiveType.HealthyDamage);
            return Math.Min(.40, Math.Max(0d, bonus));
        }

        internal long TraitGuard(long damage)
        {
            if (IsEnemy || damage <= 0) return damage;
            double hp = CombatHpRatio;
            double reduction = hp >= .90 ? CombatTrait(SkillPassiveType.GuardAtFull) :
                hp <= .35 ? CombatTrait(SkillPassiveType.LastStandGuard) : 0d;
            var rate = Math.Min(.30, Math.Max(0d, reduction));
            return rate <= 0 ? damage : Math.Max(1L, (long)decimal.Floor(damage * (1m - (decimal)rate)));
        }

        internal void TraitDrain(long damage)
        {
            double rate = Math.Min(.12, Math.Max(0d, CombatTrait(SkillPassiveType.LifeDrain)));
            if (damage <= 0 || rate <= 0 || !Alive) return;
            long recovered = Math.Min((long)decimal.Floor(damage * (decimal)rate), Stats.maxHp / 50);
            if (recovered <= 0) return;
            long before = Hp;
            Heal(recovered);
            if (Hp > before) DamagePopupText.ShowHealing(transform.position, Hp - before);
        }

        internal bool TryTraitFollowUp()
        {
            if (Time.time < nextTraitFollowUp || !Alive) return false;
            double chance = Math.Min(.35, Math.Max(0d, CombatTrait(SkillPassiveType.FollowUp)));
            if (chance <= 0d || UnityEngine.Random.value >= chance) return false;
            nextTraitFollowUp = Time.time + .5f;
            return true;
        }

        private double PassiveAmount(SkillPassiveType type) => SkillProgressionManager.Instance?.PassiveValue(ownerId, type) ?? 0;

        public CharacterStats Effective(CharacterStats original)
        {
            var manager = !IsEnemy ? SkillProgressionManager.Instance : null;
            bool hasPassives = manager != null && manager.HasStatPassives(ownerId);
            if (!hasPassives && statuses.Count == 0) return original;
            var input = new StatsInput(original);
            int revision = manager != null ? manager.Revision : 0;
            if (cachedFrame == Time.frameCount && cachedStatsTime == Time.time && cachedBase == original && cachedInput.Equals(input) &&
                cachedPassiveManager == manager && cachedPassiveRevision == revision) return cachedStats;
            cachedFrame = Time.frameCount; cachedBase = original; cachedInput = input;
            cachedStatsTime = Time.time;
            cachedPassiveManager = manager; cachedPassiveRevision = revision;
            if (hasPassives)
            {
                passiveAmount ??= PassiveAmount;
                original = SkillPassiveRules.Apply(original, passiveAmount);
            }
            if (statuses.Count == 0) return cachedStats = original;
            cachedStats = ReincarnationRules.CopyStats(original);
            var percent = statusPercent; var flat = statusFlat;
            Array.Clear(percent, 0, percent.Length); Array.Clear(flat, 0, flat.Length);
            foreach (var s in statuses)
            {
                var e = s.effect;
                if (s.until <= Time.time || (e.type != SkillAffixType.Buff && e.type != SkillAffixType.Debuff)) continue;
                double change = e.amount * s.stacks * (e.type == SkillAffixType.Debuff ? -1 : 1);
                if (e.change == SkillChange.Percent) percent[(int)e.stat] += change; else flat[(int)e.stat] += change;
            }
            double Value(SkillStat stat, double value, double min) => SkillMath.Change(value, percent[(int)stat], flat[(int)stat], min);
            cachedStats.attack = SkillMath.Amount(Value(SkillStat.Attack, original.attack, 0));
            cachedStats.magic = SkillMath.Amount(Value(SkillStat.Magic, original.magic, 0));
            cachedStats.defense = SkillMath.Amount(Value(SkillStat.Defense, original.defense, 0));
            cachedStats.magicDefense = SkillMath.Amount(Value(SkillStat.MagicDefense, original.magicDefense, 0));
            cachedStats.moveSpeed = (float)Math.Min(float.MaxValue, Value(SkillStat.MoveSpeed, original.moveSpeed, 0.1));
            cachedStats.attackSpeed = (float)Math.Min(float.MaxValue, Value(SkillStat.AttackSpeed, original.attackSpeed, 0.1));
            cachedStats.attackRange = (float)Math.Min(float.MaxValue, Value(SkillStat.AttackRange, original.attackRange, 0.1));
            return cachedStats;
        }
        public void NotifyDamage(bool fromSkill)
        {
            statuses.RemoveAll(s => s.effect.ailment == SkillAilment.Sleep); cachedFrame = -1;
            if (!fromSkill) damageEvents++;
        }
        internal static SkillActor FromSource(MaterialDropSourceInfo source, Scene targetScene)
        {
            if (source == null || source.sourceType == MaterialDropSourceType.Unknown) return null;
            if (source.sourceType == MaterialDropSourceType.Player) return PlayerActor;
            var physicsScene = targetScene.GetPhysicsScene2D();
            return Active.Find(actor => !actor.IsEnemy && actor.ownerId == source.ownedMonsterUniqueId &&
                actor.gameObject.scene.GetPhysicsScene2D().Equals(physicsScene));
        }

        internal static bool AllowNormalHit(MaterialDropSourceInfo source, SkillActor actor)
        {
            if (source == null || source.isSkill || actor == null) return true;
            return !actor.MovementBlocked && (!actor.Has(SkillAilment.Blind) || UnityEngine.Random.value < .5f);
        }
        public void NotifyNormalHit(MaterialDropSourceInfo source, bool killed)
        {
            if (source == null || source.isSkill || ApplyingSkill) return;
            if (lastAttackSequence != source.attackSequence) { normalHits++; lastAttackSequence = source.attackSequence; }
            if (killed) kills++;
        }
        public MaterialDropSourceInfo Source()
        {
            var result = IsPlayer ? MaterialDropSourceInfo.Player(Stats.dropRateBonus) : party != null ? MaterialDropSourceInfo.Party(party.PartySlot, Stats.dropRateBonus, ownerId) : MaterialDropSourceInfo.Unknown();
            result.isSkill = true;
            result.isBoss = enemy != null && enemy.IsBoss;
            result.dungeonRole = enemy != null ? enemy.DungeonRole : DungeonEnemyRole.None;
            return result;
        }
        private void Update()
        {
            player?.ClampSkillResources();party?.ClampSkillResources();
            if (Time.timeScale <= 0) return;
            if (!Alive) { statuses.Clear(); casting = null; return; }
            statusSnapshot.Clear(); statusSnapshot.AddRange(statuses);
            foreach (var s in statusSnapshot)
            {
                if (!statuses.Contains(s)) continue;
                if (s.effect.interval > 0 && s.next <= Time.time && s.next <= s.until)
                {
                    // Missed frames are processed on the next frame, never in an unbounded loop.
                    s.next += s.effect.interval;
                    DealRaw(LongMath.SaturatingMultiply(s.tickDamage, s.stacks), s.source);
                    if (!Alive) { statuses.Clear(); break; }
                }
                if (Time.time >= s.until && (s.effect.interval <= 0 || s.next > s.until)) { statuses.Remove(s); cachedFrame = -1; }
            }
            statusSnapshot.Clear();
            if (!Alive || (enemy != null && !enemy.CanFightParty)) return;
            if (casting != null)
            {
                if (SkillBlocked || !ValidTarget(casting, castTarget)) { casting = null; pendingSlot=-1; return; }
                if (Time.time >= finishAt) { var s = casting; var t = castTarget; casting = null; if(Commit(s, t)&&pendingSlot>=0)ConsumeCounter(pendingSlot);pendingSlot=-1; }
                return;
            }
            if (Has(SkillAilment.Confusion) && !MovementBlocked && Time.time >= confusedAttackAt)
            {
                confusedAttackAt = Time.time + 1f / Mathf.Max(0.1f, Stats.attackSpeed);
                var target = SelectRandomCandidate(false, Stats.attackRange);
                if (target != null)
                {
                    float resistance = DamageCalculator.Resistance(target.Stats.resistances, Stats.element);
                    target.DealRaw(DamageCalculator.ApplyResistance(DamageCalculator.Calculate(Stats.attack, target.Stats.defense), resistance),
                        Source().WithAttack(Stats.element, false), new DamageFeedback(false, resistance < 0f));
                }
            }
            if (Time.time < nextCheck || SkillBlocked) return;
            nextCheck = Time.time + 0.2f;
            if (IsEnemy)
            {
                if (species == null) return;
                bool engaged = GetComponent<EnemyCombatAI>()?.HasTarget == true;
                foreach (var skill in species.enemySkills)
                {
                    if (skill == null || (skill.distribution == SkillDistribution.MonsterSignature && !engaged))
                        continue;
                    if (TryCast(skill, out _)) break;
                }
                return;
            }
            var manager = SkillProgressionManager.Instance;
            if (manager == null || string.IsNullOrEmpty(ownerId) || (party != null && party.CombatMode == PartyCombatMode.NoAttack)) return;
            // Most freshly caught or unconfigured farm members have no skill slots.
            // Combat polling must not create persistent empty configurations.
            if (!manager.TryGetExistingLoadout(ownerId, out var loadout)) return;
            if(ruleRevision!=loadout.revision)
            {
                ruleRevision=loadout.revision;normalHits=damageEvents=kills=0;hitsAt.Clear();damageAt.Clear();killsAt.Clear();intervals.Clear();
                castOrder.Clear();
                for (int i = 0; i < loadout.slots.Count; i++) castOrder.Add(i);
                castOrder.Sort((a,b) => loadout.slots[a].priority != loadout.slots[b].priority
                    ? loadout.slots[b].priority.CompareTo(loadout.slots[a].priority) : a.CompareTo(b));
            }
            var slots = loadout.slots;
            var order = castOrder;
            if (randomizeAutoSkills)
            {
                // A shuffled order makes the first castable slot an unbiased pick.
                randomizedCastOrder.Clear();
                randomizedCastOrder.AddRange(castOrder);
                for (int i = randomizedCastOrder.Count - 1; i > 0; i--)
                {
                    int other = UnityEngine.Random.Range(0, i + 1);
                    (randomizedCastOrder[i], randomizedCastOrder[other]) =
                        (randomizedCastOrder[other], randomizedCastOrder[i]);
                }
                order = randomizedCastOrder;
            }
            foreach (int i in order)
            {
                var slot = slots[i];
                if (slot.trigger == SkillTrigger.Manual) continue;
                var s = manager.Catalog != null ? manager.Catalog.Get(slot.skillId) : null;
                var target = s != null ? SelectTarget(s) : null;
                if (!Condition(slot.trigger, slot.threshold, i, target) || !Condition(slot.andCondition, slot.andThreshold, i, target)) continue;
                if (s != null && TryCast(s, out _)) { if(casting!=null)pendingSlot=i;else ConsumeCounter(i);break; }
            }
        }
        private void ConsumeCounter(int i){hitsAt[i]=normalHits;damageAt[i]=damageEvents;killsAt[i]=kills;intervals[i]=Time.time;}
        private bool Condition(SkillTrigger trigger, float threshold, int index, SkillActor target)
        {
            int Previous(Dictionary<int,int> d) => d.TryGetValue(index, out int n) ? n : 0;
            switch (trigger)
            {
                case SkillTrigger.Manual: case SkillTrigger.Ready: return true;
                case SkillTrigger.SelfHpBelow: return (double)Hp / Math.Max(1, Stats.maxHp) * 100 <= threshold;
                case SkillTrigger.SelfMpAbove: return Stats.maxMp > 0 && (double)Mp / Stats.maxMp * 100 >= threshold;
                case SkillTrigger.TargetHpBelow: return target != null && (double)target.Hp / Math.Max(1, target.Stats.maxHp) * 100 <= threshold;
                case SkillTrigger.EnemyCount: return CountOpponents(Stats.attackRange) >= Math.Max(1, threshold);
                case SkillTrigger.NormalHits: return normalHits - Previous(hitsAt) >= Math.Max(1, threshold);
                case SkillTrigger.DamageTaken: return damageEvents - Previous(damageAt) >= Math.Max(1, threshold);
                case SkillTrigger.Kill: return kills - Previous(killsAt) >= Math.Max(1, threshold);
                case SkillTrigger.Interval:
                    if (!intervals.ContainsKey(index)) intervals[index] = Time.time;
                    return Time.time - intervals[index] >= Mathf.Max(0.2f, threshold);
                default: return false;
            }
        }
        public float Remaining(SkillSO s) => s != null && Cooldowns.TryGetValue(s.skillId, out float end) ? Mathf.Max(0, end - Time.time) : 0;
        internal long EffectiveMpCost(SkillSO skill)
        {
            double multiplier = SkillPassiveRules.SkillCostMultiplier(PassiveAmount(SkillPassiveType.MpCostReduction) +
                (IsEnemy ? 0d : EquipmentDropOptions.Bonus(ownerId, EquipmentOptionKind.SkillMp)));
            long cost = skill.mpCost <= 0 ? 0 : multiplier == 1d ? skill.mpCost :
                Math.Max(1L, SkillMath.Amount(skill.mpCost * multiplier));
            return IsPlayer ? RegionDeliveryManager.Cost(cost, DeliveryBonus.PlayerSkillMp) : cost;
        }

        public bool TryCast(SkillSO s, out string message)
        {
            message = "使用できません。";
            if (s == null || s.category == SkillCategory.Passive || !s.executable || !Alive || SkillBlocked || casting != null || Time.timeScale <= 0) return false;
            if (!IsEnemy)
            {
                var m = SkillProgressionManager.Instance;
                if (m == null || !m.Learned(ownerId, s.skillId)) { message = "未習得です。"; return false; }
                bool equipped = m.TryGetExistingLoadout(ownerId, out var loadout) &&
                    loadout.slots.Exists(x => x.skillId == s.skillId);
                if (!equipped) { message = "使用枠に登録してください。"; return false; }
            }
            else if (species == null || !species.enemySkills.Contains(s)) return false;
            if (Remaining(s) > 0 || Time.time < globalUntil) { message = "再使用待ちです。"; return false; }
            if (Mp < EffectiveMpCost(s)) { message = "MPが足りません。"; return false; }
            var target = SelectTarget(s);
            if (!ValidTarget(s, target)) { message = "射程内に対象がいません。"; return false; }
            if (s.castTime > 0) { casting = s; castTarget = target; finishAt = Time.time + s.castTime; }
            else if (!Commit(s, target)) return false;
            message = s.displayName + "を発動しました。"; return true;
        }
        private bool ValidTarget(SkillSO s, SkillActor target) => target != null && target.Alive &&
            (target == this || target.enemy == null || target.enemy.CanBePartyTarget) && target.gameObject.scene == gameObject.scene &&
            (!IsEnemy || target.IsEnemy || !MapArrivalTargeting.BlocksHostileTargeting(this)) &&
            (target == this || Vector2.Distance(transform.position, target.transform.position) <= s.range) &&
            (target == this || Has(SkillAilment.Confusion) || (target.IsEnemy == IsEnemy) == (s.targetType == SkillTargetType.SingleAlly));
        private bool Commit(SkillSO s, SkillActor target)
        {
            if (!Alive || SkillBlocked || !ValidTarget(s, target) || Remaining(s) > 0) return false;
            long cost = EffectiveMpCost(s);
            if (Mp < cost) return false;
            // Set the gate before resource events fire, preventing reentrant double casts.
            float cooldown = s.cooldown * (float)SkillPassiveRules.SkillCostMultiplier(
                PassiveAmount(SkillPassiveType.CooldownReduction));
            if (IsPlayer)
                cooldown *= 1f + RegionDeliveryManager.PercentFraction(DeliveryBonus.PlayerSkillCooldown);
            Cooldowns[s.skillId] = Time.time + cooldown; globalUntil = Time.time + Mathf.Max(0.02f, s.globalCooldown);
            bool paid = enemy != null ? enemy.TrySpendMp(cost) : party != null ? party.TrySpendMp(cost) : player.TrySpendMp(cost);
            if (!paid) { Cooldowns.Remove(s.skillId); globalUntil = Time.time; return false; }
            if (s.effect == SkillBaseEffect.Damage) GameAudio.Play(SoundCue.AttackSkill);
            if (s.projectile) SkillProjectile.Launch(this, target, s, Stats, Source());
            else Execute(s, target, target.transform.position, ReincarnationRules.CopyStats(Stats), Source());
            WorldUIManager.ShowSkillName(party != null ? (Component)party : enemy, s.displayName);
            return true;
        }
        // One common filter preserves the original 2D range, scene, arrival protection,
        // faction, giant-target and confusion rules for every target-selection path.
        private bool TryCandidate(SkillActor a, bool allies, bool everyone, float range,
            Vector3 origin, Scene scene, bool hideFieldParty, out float distance)
        {
            distance = 0f;
            if (a == null || !a.Alive || (a.enemy != null && !a.enemy.CanBePartyTarget) ||
                a.gameObject.scene != scene ||
                (hideFieldParty && !a.IsEnemy) ||
                (everyone ? a == this : (a.IsEnemy == IsEnemy) != allies))
                return false;
            Vector3 position = a.transform.position;
            if (!(Vector2.Distance(origin, position) <= range)) return false;
            // The existing stable nearest ordering uses the full 3D squared distance.
            distance = (position - origin).sqrMagnitude;
            return true;
        }
        private int CompareCandidateDistance(SkillActor a, SkillActor b)
        {
            Vector3 origin = transform.position;
            int d = ((a.transform.position-origin).sqrMagnitude).CompareTo((b.transform.position-origin).sqrMagnitude);
            return d != 0 ? d : a.GetInstanceID().CompareTo(b.GetInstanceID());
        }
        private void CollectSortedCandidates(List<SkillActor> result, bool allies, float range, bool everyone)
        {
            bool hideFieldParty = IsEnemy && MapArrivalTargeting.BlocksHostileTargeting(this);
            Vector3 origin = transform.position;
            Scene scene = gameObject.scene;
            foreach (var a in Active)
                if (TryCandidate(a, allies, everyone, range, origin, scene, hideFieldParty, out _))
                    result.Add(a);
            if (result.Count > 1)
                result.Sort(candidateDistanceComparison ??= CompareCandidateDistance);
        }
        private int CountOpponents(float range)
        {
            bool hideFieldParty = IsEnemy && MapArrivalTargeting.BlocksHostileTargeting(this);
            Vector3 origin = transform.position;
            Scene scene = gameObject.scene;
            int count = 0;
            foreach (var a in Active)
                if (TryCandidate(a, false, false, range, origin, scene, hideFieldParty, out _)) count++;
            return count;
        }
        private SkillActor SelectNearestOpponent(float range)
        {
            bool hideFieldParty = IsEnemy && MapArrivalTargeting.BlocksHostileTargeting(this);
            Vector3 origin = transform.position;
            Scene scene = gameObject.scene;
            SkillActor nearest = null;
            float bestDistance = 0f;
            foreach (var a in Active)
            {
                if (!TryCandidate(a, false, false, range, origin, scene, hideFieldParty, out float distance)) continue;
                int order = distance.CompareTo(bestDistance);
                if (nearest == null || order < 0 || (order == 0 && a.GetInstanceID() < nearest.GetInstanceID()))
                {
                    nearest = a;
                    bestDistance = distance;
                }
            }
            return nearest;
        }
        private SkillActor SelectRandomCandidate(bool allies, float range)
        {
            var options = ListPool<SkillActor>.Get();
            try
            {
                // Preserve sorting and one RNG draw, including tie behavior for confusion.
                CollectSortedCandidates(options, allies, range, true);
                return options.Count > 0 ? options[UnityEngine.Random.Range(0, options.Count)] : null;
            }
            finally { ListPool<SkillActor>.Release(options); }
        }
        private SkillActor SelectTarget(SkillSO s)
        {
            if (s.targetType == SkillTargetType.Self || s.targetType == SkillTargetType.AreaAroundSelf) return this;
            bool ally = s.targetType == SkillTargetType.SingleAlly;
            if (Has(SkillAilment.Confusion)) return SelectRandomCandidate(ally, s.range);
            if (!ally) return SelectNearestOpponent(s.range);
            var options = ListPool<SkillActor>.Get();
            try
            {
                // Keep the original distance sort followed by HP-ratio sort, including ties.
                CollectSortedCandidates(options, true, s.range, false);
                if (options.Count == 0) return null;
                options.Sort(CandidateHealthComparison);
                return options[0];
            }
            finally { ListPool<SkillActor>.Release(options); }
        }
        public bool ProjectileTargetAllowed(SkillSO skill,SkillActor candidate)
        {
            if(candidate==null||!candidate.Alive||candidate.gameObject.scene!=gameObject.scene||
                (candidate!=this&&candidate.enemy!=null&&!candidate.enemy.CanBePartyTarget))return false;
            if(skill.targetType==SkillTargetType.Self||skill.targetType==SkillTargetType.AreaAroundSelf)return candidate==this;
            if(Has(SkillAilment.Confusion))return candidate!=this;
            return (candidate.IsEnemy==IsEnemy)==(skill.targetType==SkillTargetType.SingleAlly);
        }
        public void Execute(SkillSO s, SkillActor selected, Vector3 center, CharacterStats powerStats, MaterialDropSourceInfo source, HashSet<SkillActor> affected = null, float powerScale = 1, float areaRadiusOverride = -1, int usedHitSlots = 0)
        {
            // A separate pooled list belongs to each invocation, so callbacks that
            // re-enter execution cannot overwrite the outer target snapshot.
            var targets = ListPool<SkillActor>.Get();
            try { ExecuteWithTargets(targets, s, selected, center, powerStats, source, affected, powerScale, areaRadiusOverride, usedHitSlots); }
            finally { ListPool<SkillActor>.Release(targets); }
        }

        private void ExecuteWithTargets(List<SkillActor> targets, SkillSO s, SkillActor selected, Vector3 center,
            CharacterStats powerStats, MaterialDropSourceInfo source, HashSet<SkillActor> affected,
            float powerScale, float areaRadiusOverride, int usedHitSlots)
        {
            if (s.application == SkillApplication.Self && areaRadiusOverride<0) targets.Add(this);
            else if (s.application == SkillApplication.SelectedTarget && areaRadiusOverride<0)
            {
                if (selected != null && selected.Alive &&
                    (selected == this || selected.enemy == null || selected.enemy.CanBePartyTarget)) targets.Add(selected);
            }
            else
            {
                bool allies=s.application==SkillApplication.AlliesInArea||(areaRadiusOverride>=0&&(s.targetType==SkillTargetType.SingleAlly||s.application==SkillApplication.Self));
                foreach (var a in Active)
                    if (a != null && a.Alive && (a == this || a.enemy == null || a.enemy.CanBePartyTarget) &&
                        (affected == null || !affected.Contains(a)) &&
                        a.gameObject.scene == gameObject.scene && (Has(SkillAilment.Confusion) || ((a.IsEnemy == IsEnemy) == allies)) && Vector2.Distance(center,a.transform.position) <= (areaRadiusOverride>=0?areaRadiusOverride:s.radius)) targets.Add(a);
                targets.Sort((a,b) => { int d=(a.transform.position-center).sqrMagnitude.CompareTo((b.transform.position-center).sqrMagnitude); return d!=0?d:a.GetInstanceID().CompareTo(b.GetInstanceID()); });
                if (s.hitLimit > 0)
                {
                    int remaining = SkillMath.RemainingAreaTargets(s.hitLimit, usedHitSlots);
                    if (targets.Count > remaining) targets.RemoveRange(remaining, targets.Count - remaining);
                }
            }
            if (targets.Count == 0) return;

            int enhancementRank = !IsEnemy
                ? SkillProgressionManager.Instance?.EnhancementRank(ownerId, s.skillId) ?? 0
                : 0;
            long stat = s.powerSource == SkillPowerSource.Attack ? powerStats.attack :
                s.powerSource == SkillPowerSource.Magic ? powerStats.magic :
                s.powerSource == SkillPowerSource.MaxHp ? powerStats.maxHp : 0;
            long baseAmount = SkillEnhancementRules.Power(s, stat, powerScale, enhancementRank);
            SkillAffix[] affixes = s.affixes;
            if (enhancementRank > 0 && affixes?.Length > 0)
            {
                double multiplier = SkillEnhancementRules.Multiplier(enhancementRank);
                affixes = Array.ConvertAll(affixes, affix => SkillEnhancementRules.Affix(affix, multiplier));
            }
            var element = s.useOwnerElement ? powerStats.element : s.overrideElement;
            var skillSource = source?.Clone().WithAttack(element, false);
            foreach (var target in targets)
            {
                if (target == null || !target.Alive) continue;
                if (affected!=null&&!affected.Add(target))continue;
                if (s.effect == SkillBaseEffect.Damage && Has(SkillAilment.Blind) && UnityEngine.Random.value >= 0.5f) continue;
                long amount = baseAmount;
                if (s.effect == SkillBaseEffect.Damage)
                {
                    amount = DamageCalculator.Calculate(amount, s.powerSource == SkillPowerSource.Attack ? target.Stats.defense : target.Stats.magicDefense);
                    float resistance = TraitResistance(DamageCalculator.Resistance(target.Stats.resistances, element), element);
                    amount = DamageCalculator.ApplyResistance(amount, resistance);
                    bool critical = s.canCritical && DamageCalculator.RollCritical(powerStats.criticalRate);
                    if (critical) amount = DamageCalculator.ApplyCritical(amount, powerStats.criticalMultiplier);
                    target.DealRaw(amount, skillSource, new DamageFeedback(critical, resistance < 0f), true);
                }
                else if (s.effect == SkillBaseEffect.Heal)
                {
                    long before = target.Hp;
                    amount = SkillPassiveRules.Increase(amount, PassiveAmount(SkillPassiveType.HealingPower) +
                        (IsEnemy ? 0d : EquipmentDropOptions.Bonus(ownerId, EquipmentOptionKind.SkillHealing)));
                    if (IsPlayer)
                        amount = RegionDeliveryManager.Scale(amount, DeliveryBonus.PlayerSkillHealing);
                    if (target.party != null && !target.party.RaidDamageFeedback)
                        amount = RegionDeliveryManager.Scale(amount, DeliveryBonus.PartySkillHealingReceived);
                    target.Heal(amount);
                    long recovered = Math.Max(0L, target.Hp - before);
                    if (recovered > 0) HealingPerformed?.Invoke(recovered);
                }
                if (target.Alive && affixes != null)
                    for (int i = 0; i < affixes.Length; i++)
                        target.AddStatus(s.skillId + ":" + i, affixes[i], skillSource, enhancementRank);
                if (s.effectPrefab != null)
                {
                    var effect = Instantiate(s.effectPrefab, target.SkillEffectPosition(s), Quaternion.identity);
                    if (effect.scene != gameObject.scene)
                        SceneManager.MoveGameObjectToScene(effect, gameObject.scene);
                    SkillEffectVisibility.Track(effect);
                    Destroy(effect, 5f);
                }
            }
        }
        public void AddStatus(string key, SkillAffix e, MaterialDropSourceInfo source, int enhancementRank = 0)
        {
            if (e == null || e.type == SkillAffixType.None || !Alive || !(e.chance > 0f)) return;
            if (e.chance < 100f && !SkillMath.RollPercent(e.chance, UnityEngine.Random.value)) return;
            long TickDamage() => SkillEnhancementRules.WholeAmount(
                e.change == SkillChange.MaxHpPercent ? Stats.maxHp * e.amount / 100d : e.amount,
                enhancementRank);
            var active = statuses.Find(x => x.key == key && x.until > Time.time);
            if (active != null)
            {
                if (e.stacking == SkillStacking.Ignore) return;
                if (e.stacking == SkillStacking.Stack) active.stacks = Math.Min(e.stackLimit,active.stacks+1);
                // A successful refresh belongs to the new caster even at the same enhancement rank.
                active.effect = e;
                active.tickDamage = TickDamage();
                active.source = source?.Clone();
                active.until = Time.time + e.duration; cachedFrame=-1;
                DamagePopupText.ShowStatus(transform.position,e,active.stacks); return;
            }
            statuses.RemoveAll(x=>x.key==key);
            statuses.Add(new Status { key=key,effect=e,until=Time.time+e.duration,next=Time.time+e.interval,
                tickDamage=TickDamage(),source=source?.Clone() }); cachedFrame=-1;
            DamagePopupText.ShowStatus(transform.position,e);
        }
        private void Heal(long amount) { if (enemy != null) enemy.Heal(amount); else if (party != null) party.Heal(amount); else player?.Heal(amount); }
        public void DealRaw(long amount, MaterialDropSourceInfo source)
        {
            DealRaw(amount, source, default);
        }

        public void DealRaw(long amount, MaterialDropSourceInfo source, DamageFeedback feedback, bool directSkillHit = false)
        {
            if (!Alive || amount <= 0) return;
            bool previous = ApplyingSkill; ApplyingSkill = true;
            try
            {
                if (!IsEnemy) amount = EquipmentDropOptions.Guard(amount, ownerId, source?.isBoss == true);
                if (enemy != null) enemy.TakeDamage(amount, source, feedback, directSkillHit);
                else if (party != null) party.TakeDamage(amount, feedback);
                else
                {
                    amount = RegionDeliveryManager.Guard(amount, source?.dungeonRole ?? DungeonEnemyRole.None);
                    player.TakeDamage(TraitGuard(amount), out long finalDamage);
                    DamagePopupText.Show(transform.position, finalDamage, true, feedback);
                }
            }
            finally { ApplyingSkill = previous; }
        }
    }
}




