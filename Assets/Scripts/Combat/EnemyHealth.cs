using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MixMaster.Monsters;
using MixMaster.Core;
using MixMaster.UI;

namespace MixMaster.Combat
{
    [DisallowMultipleComponent]
    public sealed class EnemyHealth : MonoBehaviour
    {
        private static readonly List<EnemyHealth> activeEnemies = new List<EnemyHealth>();

        [Header("Stats")]
        [SerializeField, Min(1)] private long maxHp = 50;
        [SerializeField, Min(0)] private long maxMp = 50;
        [SerializeField, Min(0)] private long defense = 0;
        [SerializeField, Min(0)] private long magicDefense = 0;

        [Header("Hit Feedback")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.3f, 0.3f, 1f);
        [SerializeField, Min(0.01f)] private float hitFlashDuration = 0.08f;

        [Header("Death")]
        [SerializeField, Min(0.01f)] private float deathDuration = 0.18f;

        private Coroutine flashRoutine;
        private Color originalColor = Color.white;
        private Vector3 originalScale;
        private EnemyWanderAI wanderAI;
        private MaterialDropSourceInfo lastHitSource =
            MaterialDropSourceInfo.Unknown();

        public static IReadOnlyList<EnemyHealth> ActiveEnemies => activeEnemies;

        public long MaxHp => maxHp;
        public long MaxMp => maxMp;
        public long CurrentHp { get; private set; }
        public long CurrentMp { get; private set; }
        public long BaseDefense => defense;
        public long BaseMagicDefense => magicDefense;
        public long Defense => GetComponent<SkillActor>()?.Stats.defense ?? defense;
        public long MagicDefense => GetComponent<SkillActor>()?.Stats.magicDefense ?? magicDefense;
        public void Heal(long amount)
        {
            if (!IsAlive || amount <= 0) return;
            long before = CurrentHp;
            CurrentHp = Math.Min(maxHp, LongMath.SaturatingAdd(CurrentHp, amount));
            if (CurrentHp != before)
                HpChanged?.Invoke(CurrentHp, maxHp);
            DamagePopupText.ShowHealing(transform.position, CurrentHp - before);
        }
        public bool IsAlive { get; private set; }
        internal bool IsBoss { get; set; }
        private GiantCombatState giant;
        internal bool IsFieldGiant => giant.IsGiant;
        internal bool CanBePartyTarget => giant.CanBePartyTarget;
        internal bool CanFightParty => giant.CanFightParty;

        internal void ConfigureFieldGiant()
        {
            giant.Configure();
            transform.localScale *= GiantFieldRules.SizeMultiplier;
            originalScale = transform.localScale;
        }

        internal void AcceptGiantChallenge()
        {
            if (IsAlive) giant.AcceptChallenge();
        }
        internal DungeonEnemyRole DungeonRole { get; set; }
        internal bool RaidDamageFeedback { get; set; }
        internal bool IsTrainingTarget { get; set; }
        public MaterialDropSourceInfo LastHitSource =>
            lastHitSource != null
                ? lastHitSource.Clone()
                : MaterialDropSourceInfo.Unknown();

        public event Action<EnemyHealth, long> Damaged;
        public event Action<long, long> HpChanged;
        public event Action<long, long> MpChanged;
        public event Action<EnemyHealth> Died;

        private void Awake()
        {
            if (spriteRenderer == null)
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();

            if (spriteRenderer != null)
                originalColor = spriteRenderer.color;

            originalScale = transform.localScale;
            wanderAI = GetComponent<EnemyWanderAI>();

            CurrentHp = maxHp;
            CurrentMp = maxMp;
            IsAlive = true;
        }

        private void OnEnable()
        {
            if (!activeEnemies.Contains(this))
                activeEnemies.Add(this);

            if (CurrentHp <= 0)
                CurrentHp = maxHp;

            CurrentMp = Math.Min(Math.Max(0L, CurrentMp), maxMp);
            if (CurrentMp <= 0L)
                CurrentMp = maxMp;

            IsAlive = true;
            lastHitSource =
                MaterialDropSourceInfo.Unknown();

            WorldUIManager.TryRegisterEnemy(this);
        }

        private void OnDisable()
        {
            WorldUIManager.TryUnregisterEnemy(this);
            activeEnemies.Remove(this);
        }

        public long TakePhysicalHit(long attackPower)
        {
            return TakePhysicalHit(
                attackPower,
                null);
        }

        public long TakePhysicalHit(
            long attackPower,
            MaterialDropSourceInfo sourceInfo)
        {
            if (!IsAlive || attackPower <= 0)
                return 0;

            long damage = DamageCalculator.Calculate(attackPower, Defense);
            float resistance = HitResistance(sourceInfo);
            return TakeDamage(
                DamageCalculator.ApplyResistance(damage, resistance),
                sourceInfo, new DamageFeedback(sourceInfo?.isCritical == true, resistance < 0f),
                EquipmentOptionKind.Melee);
        }

        public long TakeMagicHit(long magicPower)
        {
            return TakeMagicHit(
                magicPower,
                null);
        }

        public long TakeMagicHit(
            long magicPower,
            MaterialDropSourceInfo sourceInfo)
        {
            if (!IsAlive || magicPower <= 0)
                return 0;

            long damage = DamageCalculator.Calculate(magicPower, MagicDefense);
            float resistance = HitResistance(sourceInfo);
            return TakeDamage(
                DamageCalculator.ApplyResistance(damage, resistance),
                sourceInfo, new DamageFeedback(sourceInfo?.isCritical == true, resistance < 0f),
                EquipmentOptionKind.MagicShot);
        }

        private float HitResistance(MaterialDropSourceInfo source)
        {
            ElementResistanceSet values = GetComponent<SkillActor>()?.Stats.resistances
                ?? GetComponent<MonsterRuntimeSetup>()?.CurrentStats?.resistances;
            var element = source?.attackElement ?? ElementType.None;
            var resistance = DamageCalculator.Resistance(values, element);
            return SkillActor.FromSource(source, gameObject.scene)?.TraitResistance(resistance, element) ?? resistance;
        }

        public long TakeDamage(long damage)
        {
            return TakeDamage(
                damage,
                null);
        }

        public long TakeDamage(
            long damage,
            MaterialDropSourceInfo sourceInfo)
        {
            return TakeDamage(damage, sourceInfo, default);
        }

        public long TakeDamage(long damage, MaterialDropSourceInfo sourceInfo, DamageFeedback feedback) =>
            TakeDamage(damage, sourceInfo, feedback, null);

        internal long TakeDamage(long damage, MaterialDropSourceInfo sourceInfo, DamageFeedback feedback, bool directSkillHit) =>
            TakeDamage(damage, sourceInfo, feedback, null, directSkillHit);

        private long TakeDamage(long damage, MaterialDropSourceInfo sourceInfo, DamageFeedback feedback,
            EquipmentOptionKind? normalAttack, bool directSkillHit = false, bool followUp = false)
        {
            if (!IsAlive || !CanBePartyTarget || damage <= 0)
                return 0;

            var attacker = SkillActor.FromSource(sourceInfo, gameObject.scene);
            if (!followUp && !SkillActor.AllowNormalHit(sourceInfo, attacker)) return 0;
            bool directHit = normalAttack.HasValue || directSkillHit;
            if (!followUp)
            {

                string owner = EquipmentDropOptions.Owner(sourceInfo);
                double bonus = normalAttack.HasValue ? EquipmentDropOptions.Bonus(owner, normalAttack.Value) : 0d;
                if (feedback.IsWeakness) bonus += EquipmentDropOptions.Bonus(owner, EquipmentOptionKind.Weakness);
                if (IsBoss) bonus += EquipmentDropOptions.Bonus(owner, EquipmentOptionKind.BossDamage);
                if (directHit && attacker != null) bonus += attacker.TraitDamageBonus(CurrentHp / (double)Math.Max(1L, MaxHp), IsBoss) * 100d;
                damage = SkillPassiveRules.Increase(damage, bonus);
                if (sourceInfo?.sourceType == MaterialDropSourceType.Player)
                    damage = RegionDeliveryManager.PlayerDamage(damage, DungeonRole, feedback.IsWeakness, sourceInfo.isSkill);

                if (RaidDamageFeedback && attacker != null && !attacker.IsEnemy)
                    damage = SkillPassiveRules.Increase(damage, attacker.RaidDamageBonus);
                damage = DamageCalculator.Randomize(damage);
            }
            if (!IsTrainingTarget) GameJournalManager.Instance?.RecordDamage(damage, sourceInfo);

            // The killing blow must identify its own attacker.
            // A hit without attribution must never inherit a prior killer.
            lastHitSource = sourceInfo != null
                ? sourceInfo.Clone()
                : MaterialDropSourceInfo.Unknown();

            long actualDamage = IsTrainingTarget ? damage : Math.Min(CurrentHp, damage);
            if (!IsTrainingTarget) CurrentHp -= actualDamage;
            if (IsFieldGiant)
                giant.TakeHit(actualDamage, sourceInfo?.sourceType ?? MaterialDropSourceType.Unknown);
            HpChanged?.Invoke(CurrentHp, maxHp);
            GetComponent<SkillActor>()?.NotifyDamage(SkillActor.ApplyingSkill || sourceInfo?.isSkill == true);
            attacker?.NotifyNormalHit(sourceInfo, CurrentHp <= 0);

            wanderAI?.EnterCombat(1.5f);

            // Show the full hit, including overkill; HP loss stays capped.
            DamagePopupText.Show(
                followUp ? transform.position + new Vector3(.32f, .18f, 0f) : transform.position,
                damage,
                sourceInfo != null
                    ? sourceInfo.sourceType
                    : MaterialDropSourceType.Unknown, false, feedback,
                RaidDamageFeedback, sourceInfo?.attackElement ?? ElementType.None);
            Damaged?.Invoke(this, actualDamage);

            if (spriteRenderer != null)
            {
                if (flashRoutine != null)
                    StopCoroutine(flashRoutine);

                flashRoutine = StartCoroutine(HitFlashRoutine());
            }

            if (CurrentHp <= 0)
                Die();

            if (!IsTrainingTarget && !followUp && directHit && attacker != null)
            {
                attacker.TraitDrain(actualDamage);
                if (IsAlive && normalAttack.HasValue && sourceInfo?.isSkill == false &&
                    actualDamage >= 4L && attacker.TryTraitFollowUp())
                    actualDamage += TakeDamage(actualDamage / 4, sourceInfo, default, null, false, true);
            }

            return actualDamage;
        }

        /// <summary>
        /// Called after a dungeon boss is resized to preserve the enlarged
        /// scale through its death animation instead of popping smaller.
        /// </summary>
        public void RefreshOriginalScale()
        {
            originalScale = transform.localScale;
        }

        public void SetStats(
            long newMaxHp,
            long newMaxMp,
            long newDefense,
            long newMagicDefense,
            bool restoreToFull = true)
        {
            maxHp = Math.Max(1L, newMaxHp);
            maxMp = Math.Max(0L, newMaxMp);
            defense = Math.Max(0L, newDefense);
            magicDefense = Math.Max(0L, newMagicDefense);

            if (restoreToFull)
            {
                CurrentHp = maxHp;
                CurrentMp = maxMp;
            }
            else
            {
                CurrentHp = Math.Min(CurrentHp, maxHp);
                CurrentMp = Math.Min(CurrentMp, maxMp);
            }

            HpChanged?.Invoke(CurrentHp, maxHp);
            MpChanged?.Invoke(CurrentMp, maxMp);
        }

        // Compatibility overload for existing callers.
        public void SetStats(
            long newMaxHp,
            long newDefense,
            bool healToFull = true)
        {
            SetStats(
                newMaxHp,
                maxMp,
                newDefense,
                magicDefense,
                healToFull);
        }

        public bool TrySpendMp(long amount)
        {
            if (!IsAlive || amount <= 0L)
                return amount <= 0L;

            if (CurrentMp < amount)
                return false;

            CurrentMp -= amount;
            MpChanged?.Invoke(CurrentMp, maxMp);
            return true;
        }

        public void RecoverMp(long amount)
        {
            if (!IsAlive || amount <= 0L || CurrentMp >= maxMp)
                return;

            CurrentMp = Math.Min(
                maxMp,
                LongMath.SaturatingAdd(CurrentMp, amount));

            MpChanged?.Invoke(CurrentMp, maxMp);
        }

        public void RestoreFullMp()
        {
            CurrentMp = maxMp;
            MpChanged?.Invoke(CurrentMp, maxMp);
        }

        private IEnumerator HitFlashRoutine()
        {
            spriteRenderer.color = hitFlashColor;
            yield return new WaitForSeconds(hitFlashDuration);

            if (spriteRenderer != null)
                spriteRenderer.color = originalColor;

            flashRoutine = null;
        }

        private void Die()
        {
            if (!IsAlive)
                return;

            IsAlive = false;
            activeEnemies.Remove(this);
            GameJournalManager.Instance?.RecordDefeat();

            Collider2D[] colliders = GetComponentsInChildren<Collider2D>();
            foreach (Collider2D col in colliders)
                col.enabled = false;

            Rigidbody2D rb = GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            Died?.Invoke(this);
            StartCoroutine(DeathRoutine());
        }

        private IEnumerator DeathRoutine()
        {
            if (flashRoutine != null)
            {
                StopCoroutine(flashRoutine);
                flashRoutine = null;
            }

            float elapsed = 0f;
            Color startColor = spriteRenderer != null ? originalColor : Color.white;

            while (elapsed < deathDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / deathDuration);
                float scale = Mathf.Lerp(1f, 0f, t);

                transform.localScale = originalScale * scale;

                if (spriteRenderer != null)
                {
                    Color c = startColor;
                    c.a = 1f - t;
                    spriteRenderer.color = c;
                }

                yield return null;
            }

            Destroy(gameObject);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            maxHp = Math.Max(1L, maxHp);
            maxMp = Math.Max(0L, maxMp);
            defense = Math.Max(0L, defense);
            magicDefense = Math.Max(0L, magicDefense);
            hitFlashDuration = Mathf.Max(0.01f, hitFlashDuration);
            deathDuration = Mathf.Max(0.01f, deathDuration);
        }
#endif
    }
}

