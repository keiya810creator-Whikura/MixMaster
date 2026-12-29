using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using MixMaster.Monsters;
using MixMaster.Core;

namespace MixMaster.Combat
{
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(EnemyHealth))]
    [DisallowMultipleComponent]
    public sealed class EnemyCombatAI : MonoBehaviour
    {
        [Header("Detection")]
        [SerializeField, Min(0.1f)] private float detectionRange = 4f;
        [SerializeField, Min(0.1f)] private float loseTargetRange = 6f;
        [SerializeField, Min(0.02f)] private float targetRefreshInterval = 0.12f;

        [Header("Combat Stats")]
        [SerializeField, Min(1)] private long attack = 8;
        [SerializeField, Min(1)] private long magic = 8;
        [SerializeField, Min(0.1f)] private float moveSpeed = 2.2f;
        [SerializeField, Min(0.1f)] private float attackRange = 0.9f;
        [SerializeField, Min(0.1f)] private float attackSpeed = 0.8f;
        [SerializeField, Range(0f, 1f)] private float criticalRate = 0.03f;
        [SerializeField, Min(1f)] private float criticalMultiplier = 1.5f;

        [Header("Attack Style")]
        [SerializeField] private MonsterAttackType attackType = MonsterAttackType.Melee;
        [SerializeField] private GameObject projectilePrefab;
        [SerializeField] private Transform projectileSpawnPoint;
        [SerializeField, Min(0.1f)] private float projectileSpeed = 8f;
        [SerializeField] private bool projectileHoming = true;

        [Header("Movement")]
        [SerializeField, Range(0.5f, 1f)] private float stopRangeRatio = 0.85f;

        [Header("Attack Lunge")]
        [SerializeField, Min(0f)] private float lungeDistance = 0.12f;
        [SerializeField, Min(0.04f)] private float lungeDuration = 0.12f;

        [Header("Visual")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private bool flipSpriteHorizontally = true;

        [Header("Attack Feedback")]
        [SerializeField] private Color slashColor = new Color(1f, 0.55f, 0.4f, 1f);
        [SerializeField, Min(0.03f)] private float slashDuration = 0.12f;
        [SerializeField, Min(0.01f)] private float slashWidth = 0.07f;
        [SerializeField, Min(0.1f)] private float slashRadius = 0.55f;

        private Rigidbody2D body;
        private EnemyHealth health;
        private EnemyWanderAI wanderAI;

        private PlayerAutoAttack cachedPlayer;
        private PlayerAutoAttack playerTarget;
        private PartyMemberCombat partyTarget;
        private Transform targetTransform;
        private bool huntRaidAllies;

        internal void HuntRaidAllies() => huntRaidAllies = true;

        private float targetRefreshTimer;
        private float attackGauge;

        private bool isLunging;
        private Vector2 lungeStartPosition;
        private Coroutine lungeRoutine;

        private GameObject slashObject;
        private LineRenderer slashRenderer;
        private static Material sharedSlashMaterial;
        private static readonly WaitForFixedUpdate LungeYield = new WaitForFixedUpdate();
        private Coroutine slashRoutine;

        public float DetectionRange => detectionRange;
        public float AttackRange => skills != null ? skills.Stats.attackRange : attackRange;
        public bool HasTarget => targetTransform != null && health != null && health.CanFightParty &&
            !MapArrivalTargeting.BlocksHostileTargeting(this);
        private SkillActor skills;
        private ElementType baseElement;

        public void ApplyMonsterData(
            MonsterSO monster,
            CharacterStats stats)
        {
            if (monster == null || stats == null)
                return;

            detectionRange = Mathf.Max(0.1f, monster.detectionRange);
            loseTargetRange = Mathf.Max(
                detectionRange,
                detectionRange * 1.5f);

            attack = Math.Max(1L, stats.attack);
            magic = Math.Max(1L, stats.magic);
            moveSpeed = Mathf.Max(0.1f, stats.moveSpeed);
            attackRange = Mathf.Max(0.1f, stats.attackRange);
            attackSpeed = Mathf.Max(0.1f, stats.attackSpeed);
            criticalRate = Mathf.Clamp01(stats.criticalRate);
            criticalMultiplier = Mathf.Max(1f, stats.criticalMultiplier);
            baseElement = stats.element;

            attackType = monster.attackType;
            projectilePrefab = monster.projectilePrefab;
            projectileSpeed = Mathf.Max(0.1f, monster.projectileSpeed);
            projectileHoming = monster.projectileHoming;

            targetRefreshTimer = 0f;
            attackGauge = 0f;
            ClearTarget();
            skills = SkillActor.Ensure(gameObject);
            skills.Configure(monster, null, stats);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            health = GetComponent<EnemyHealth>();
            wanderAI = GetComponent<EnemyWanderAI>();

            body.gravityScale = 0f;
            body.freezeRotation = true;

            if (spriteRenderer == null)
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            // Ranged enemies and melee monsters that never attack need no slash objects.
        }

        private void Start()
        {
            cachedPlayer = FindFirstObjectByType<PlayerAutoAttack>();
        }

        private void OnDisable()
        {
            ClearTarget();

            if (isLunging && body != null)
                body.position = lungeStartPosition;

            isLunging = false;

            if (wanderAI != null)
                wanderAI.SetCombatControlled(false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSlashMaterial()
        {
            // Also discard the previous play session's material when domain reload is disabled.
            if (sharedSlashMaterial != null) Destroy(sharedSlashMaterial);
            sharedSlashMaterial = null;
        }

        private void Update()
        {
            if (health == null || !health.IsAlive || !health.CanFightParty)
                return;

            bool attackBlocked = skills != null && skills.NormalAttackBlocked;
            bool lured = TryApplyLureTarget();
            if (attackBlocked && !lured) return;

            targetRefreshTimer -= Time.deltaTime;

            if (!lured && (targetRefreshTimer <= 0f || !IsCurrentTargetValid()))
            {
                targetRefreshTimer = targetRefreshInterval;
                FindNearestTarget();
            }

            bool hasTarget = IsCurrentTargetValid();

            if (wanderAI != null)
                wanderAI.SetCombatControlled(hasTarget || isLunging);

            if (attackBlocked) return;

            if (!hasTarget)
            {
                attackGauge = 0f;
                return;
            }

            attackGauge = Mathf.Clamp01(
                attackGauge + Mathf.Max(0.1f, skills != null ? skills.Stats.attackSpeed : attackSpeed) * Time.deltaTime);

            Vector2 toTarget = targetTransform.position - transform.position;

            if (flipSpriteHorizontally &&
                spriteRenderer != null &&
                Mathf.Abs(toTarget.x) > 0.01f)
            {
                spriteRenderer.flipX = toTarget.x < 0f;
            }

            float range = Mathf.Max(0.1f, AttackRange);

            if (toTarget.sqrMagnitude > range * range ||
                attackGauge < 1f ||
                isLunging)
            {
                return;
            }

            AttackTarget(toTarget.normalized);
            attackGauge = 0f;
        }

        private void FixedUpdate()
        {
            if (skills != null && skills.MovementBlocked) { body.linearVelocity = Vector2.zero; return; }
            if (health == null || !health.IsAlive || !health.CanFightParty || isLunging) return;

            // A freshly spawned enemy can take its first physics step
            // before Update has had a chance to acquire a target.
            bool lured = TryApplyLureTarget();
            if (lured && wanderAI != null)
                wanderAI.SetCombatControlled(true);
            if (!lured && !IsCurrentTargetValid())
            {
                return;
            }

            Vector2 current = body.position;
            Vector2 target = targetTransform.position;
            Vector2 delta = target - current;

            float stopDistance =
                Mathf.Max(0.05f, AttackRange * stopRangeRatio);

            if (delta.sqrMagnitude <= stopDistance * stopDistance)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 next = Vector2.MoveTowards(
                current,
                target,
                Mathf.Max(0.1f, skills != null ? skills.Stats.moveSpeed : moveSpeed) * Time.fixedDeltaTime);

            body.MovePosition(next);
            // Face actual horizontal travel even while a normal attack is
            // blocked or a summon is being lured. Never rotate the actor.
            if (flipSpriteHorizontally && spriteRenderer != null &&
                Mathf.Abs(next.x - current.x) > .0005f)
                spriteRenderer.flipX = next.x < current.x;
        }

        private void FindNearestTarget()
        {
            ClearTarget();
            if (TryApplyLureTarget() || MapArrivalTargeting.BlocksHostileTargeting(this)) return;

            float detectionSqr = huntRaidAllies ? float.MaxValue : detectionRange * detectionRange;
            var physicsScene = gameObject.scene.GetPhysicsScene2D();
            float bestDistanceSqr = float.MaxValue;

            if (cachedPlayer == null)
                cachedPlayer = FindFirstObjectByType<PlayerAutoAttack>();

            if (!huntRaidAllies && cachedPlayer != null && cachedPlayer.IsAlive &&
                cachedPlayer.gameObject.scene.GetPhysicsScene2D().Equals(physicsScene))
            {
                float distanceSqr =
                    ((Vector2)(cachedPlayer.transform.position - transform.position))
                    .sqrMagnitude;

                if (distanceSqr <= detectionSqr &&
                    distanceSqr < bestDistanceSqr)
                {
                    bestDistanceSqr = distanceSqr;
                    playerTarget = cachedPlayer;
                    targetTransform = cachedPlayer.transform;
                }
            }

            var members = PartyMemberCombat.ActiveMembers;

            for (int i = 0; i < members.Count; i++)
            {
                PartyMemberCombat member = members[i];

                if (member == null || !member.IsAlive || !member.gameObject.scene.GetPhysicsScene2D().Equals(physicsScene))
                    continue;

                float distanceSqr =
                    ((Vector2)(member.transform.position - transform.position))
                    .sqrMagnitude;

                if (distanceSqr > detectionSqr ||
                    distanceSqr >= bestDistanceSqr)
                {
                    continue;
                }

                bestDistanceSqr = distanceSqr;
                playerTarget = null;
                partyTarget = member;
                targetTransform = member.transform;
            }
        }

        internal bool IgnoreMonsterLure { get; set; }

        private bool TryApplyLureTarget()
        {
            if (huntRaidAllies || IgnoreMonsterLure || (health != null && !health.CanFightParty)) return false;
            ConsumableManager items = ConsumableManager.Instance;
            PlayerAutoAttack lure = items != null ? items.LureTarget : null;
            if (lure == null || !lure.gameObject.scene.GetPhysicsScene2D().Equals(gameObject.scene.GetPhysicsScene2D())) return false;
            cachedPlayer = lure;
            playerTarget = lure;
            partyTarget = null;
            targetTransform = lure.transform;
            return true;
        }

        private bool IsCurrentTargetValid()
        {
            if (!HasTarget)
                return false;

            if (playerTarget != null && !playerTarget.IsAlive)
                return false;

            if (partyTarget != null && !partyTarget.IsAlive)
                return false;

            ConsumableManager items = ConsumableManager.Instance;
            if (!IgnoreMonsterLure && playerTarget != null && items != null && items.LureTarget == playerTarget &&
                playerTarget.gameObject.scene.GetPhysicsScene2D().Equals(gameObject.scene.GetPhysicsScene2D())) return true;

            if (huntRaidAllies) return partyTarget != null;

            float loseRange = Mathf.Max(detectionRange, loseTargetRange);
            float distanceSqr =
                ((Vector2)(targetTransform.position - transform.position))
                .sqrMagnitude;

            return distanceSqr <= loseRange * loseRange;
        }

        private void AttackTarget(Vector2 direction)
        {
            if (skills != null && skills.Has(SkillAilment.Blind) && UnityEngine.Random.value >= 0.5f) return;
            bool critical = DamageCalculator.RollCritical(criticalRate);
            ElementType element = skills != null ? skills.Stats.element : baseElement;
            if (attackType == MonsterAttackType.Ranged)
            {
                long magicPower = Math.Max(1L, skills != null ? skills.Stats.magic : magic);

                if (critical)
                    magicPower = DamageCalculator.ApplyCritical(magicPower, criticalMultiplier);

                FireMagicProjectile(magicPower, element, critical);
                return;
            }

            long attackPower = Math.Max(1L, skills != null ? skills.Stats.attack : attack);

            if (critical)
                attackPower = DamageCalculator.ApplyCritical(attackPower, criticalMultiplier);

            if (playerTarget != null)
                playerTarget.TakePhysicalHit(attackPower, element, critical, IsBossAttacker, AttackerRole);
            else if (partyTarget != null)
                partyTarget.TakePhysicalHit(attackPower, element, critical, IsBossAttacker);
            else
                return;

            if (slashRoutine != null)
                StopCoroutine(slashRoutine);

            slashRoutine = StartCoroutine(PlaySlash(direction));
            StartAttackLunge(direction);
        }

        private bool IsBossAttacker => health != null && health.IsBoss;
        private DungeonEnemyRole AttackerRole => health != null ? health.DungeonRole : DungeonEnemyRole.None;

        private void FireMagicProjectile(long magicPower, ElementType element, bool critical)
        {
            if (playerTarget == null && partyTarget == null)
                return;

            Transform origin = projectileSpawnPoint != null ? projectileSpawnPoint : transform;
            var shot = PiercingMagicFlight.CreateShot(projectilePrefab, origin.position,
                origin.rotation, gameObject.scene, element);
            if (shot.TryGetComponent<PartyMagicProjectile>(out var friendlyProjectile))
                friendlyProjectile.enabled = false;
            var projectile = shot.GetComponent<EnemyMagicProjectile>() ?? shot.AddComponent<EnemyMagicProjectile>();
            projectile.enabled = true;
            Component aim = playerTarget != null ? (Component)playerTarget : partyTarget;
            GameAudio.Play(SoundCue.Magic);
            projectile.Initialize(playerTarget != null ? playerTarget : cachedPlayer, aim,
                magicPower, projectileSpeed, projectileHoming, element, critical, IsBossAttacker, AttackerRole);
        }

        private void ClearTarget()
        {
            playerTarget = null;
            partyTarget = null;
            targetTransform = null;
        }

        private void StartAttackLunge(Vector2 direction)
        {
            if (body == null ||
                direction.sqrMagnitude <= 0.000001f ||
                lungeDistance <= 0f)
            {
                return;
            }

            if (lungeRoutine != null)
            {
                StopCoroutine(lungeRoutine);

                if (isLunging)
                    body.position = lungeStartPosition;
            }

            lungeRoutine = StartCoroutine(
                AttackLungeRoutine(direction.normalized));
        }

        private IEnumerator AttackLungeRoutine(Vector2 direction)
        {
            isLunging = true;
            lungeStartPosition = body.position;

            Vector2 forwardPosition =
                lungeStartPosition + direction * lungeDistance;

            float halfDuration =
                Mathf.Max(0.02f, lungeDuration * 0.5f);

            float elapsed = 0f;

            while (elapsed < halfDuration)
            {
                if (skills != null && skills.MovementBlocked) { yield return LungeYield; continue; }
                elapsed += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(elapsed / halfDuration);
                float eased = Mathf.Sin(t * Mathf.PI * 0.5f);

                body.MovePosition(
                    Vector2.Lerp(
                        lungeStartPosition,
                        forwardPosition,
                        eased));

                yield return LungeYield;
            }

            elapsed = 0f;

            while (elapsed < halfDuration)
            {
                if (skills != null && skills.MovementBlocked) { yield return LungeYield; continue; }
                elapsed += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(elapsed / halfDuration);
                float eased = t * t;

                body.MovePosition(
                    Vector2.Lerp(
                        forwardPosition,
                        lungeStartPosition,
                        eased));

                yield return LungeYield;
            }

            body.MovePosition(lungeStartPosition);
            isLunging = false;
            lungeRoutine = null;
        }

        private void CreateSlashRenderer()
        {
            slashObject = new GameObject("_EnemyAttackSlash");
            slashObject.transform.SetParent(transform, false);
            slashObject.SetActive(false);

            slashRenderer = slashObject.AddComponent<LineRenderer>();
            slashRenderer.useWorldSpace = false;
            slashRenderer.loop = false;
            slashRenderer.positionCount = 9;
            slashRenderer.numCapVertices = 2;
            slashRenderer.widthMultiplier = slashWidth;

            if (sharedSlashMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                    sharedSlashMaterial = new Material(shader) { name = "EnemySlashShared" };
            }
            // Tint and width are per LineRenderer; the shader material is never modified.
            if (sharedSlashMaterial != null)
                slashRenderer.sharedMaterial = sharedSlashMaterial;

            if (spriteRenderer != null)
            {
                slashRenderer.sortingLayerID =
                    spriteRenderer.sortingLayerID;

                slashRenderer.sortingOrder =
                    spriteRenderer.sortingOrder + 5;
            }

            BuildSlashArc();
        }

        private void BuildSlashArc()
        {
            if (slashRenderer == null)
                return;

            const int pointCount = 9;
            slashRenderer.positionCount = pointCount;

            for (int i = 0; i < pointCount; i++)
            {
                float t = i / (float)(pointCount - 1);
                float angle =
                    Mathf.Lerp(-55f, 55f, t) * Mathf.Deg2Rad;

                slashRenderer.SetPosition(
                    i,
                    new Vector3(
                        Mathf.Cos(angle) * slashRadius,
                        Mathf.Sin(angle) * slashRadius,
                        0f));
            }
        }

        private IEnumerator PlaySlash(Vector2 direction)
        {
            if (slashObject == null) CreateSlashRenderer();
            if (slashObject == null || slashRenderer == null)
                yield break;

            float angle =
                Mathf.Atan2(direction.y, direction.x) *
                Mathf.Rad2Deg;

            slashObject.transform.localRotation =
                Quaternion.Euler(0f, 0f, angle);

            slashObject.SetActive(true);

            float elapsed = 0f;

            while (elapsed < slashDuration)
            {
                elapsed += Time.deltaTime;
                float t =
                    Mathf.Clamp01(elapsed / slashDuration);

                Color c = slashColor;
                c.a = 1f - t;

                slashRenderer.startColor = c;
                slashRenderer.endColor = c;

                slashRenderer.widthMultiplier =
                    Mathf.Lerp(
                        slashWidth,
                        slashWidth * 0.35f,
                        t);

                yield return null;
            }

            slashObject.SetActive(false);
            slashRoutine = null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.DrawWireSphere(
                transform.position,
                detectionRange);

            Gizmos.DrawWireSphere(
                transform.position,
                Mathf.Max(detectionRange, loseTargetRange));
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            detectionRange = Mathf.Max(0.1f, detectionRange);
            loseTargetRange =
                Mathf.Max(detectionRange, loseTargetRange);

            targetRefreshInterval =
                Mathf.Max(0.02f, targetRefreshInterval);

            attack = Math.Max(1L, attack);
            magic = Math.Max(1L, magic);
            moveSpeed = Mathf.Max(0.1f, moveSpeed);
            attackRange = Mathf.Max(0.1f, attackRange);
            attackSpeed = Mathf.Max(0.1f, attackSpeed);

            criticalMultiplier =
                Mathf.Max(1f, criticalMultiplier);

            projectileSpeed = Mathf.Max(0.1f, projectileSpeed);

            lungeDistance = Mathf.Max(0f, lungeDistance);
            lungeDuration = Mathf.Max(0.04f, lungeDuration);

            slashDuration = Mathf.Max(0.03f, slashDuration);
            slashWidth = Mathf.Max(0.01f, slashWidth);
            slashRadius = Mathf.Max(0.1f, slashRadius);

            if (slashRenderer != null)
            {
                slashRenderer.widthMultiplier = slashWidth;
                BuildSlashArc();
            }
        }
#endif
    }
}
