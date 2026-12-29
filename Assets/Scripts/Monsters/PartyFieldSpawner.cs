using System.Collections.Generic;
using MixMaster.Core;
using MixMaster.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MixMaster.Monsters
{
    /// <summary>
    /// Creates only the three party members selected by MonsterManager.
    /// Lives on the persistent manager root; the spawned actors belong
    /// to the current scene and are replaced when the party changes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PartyFieldSpawner : MonoBehaviour
    {
        private const string DefaultPrefabPath = "Prefabs/PartyMember";

        private readonly List<GameObject> activeActors =
            new List<GameObject>();
        private readonly Dictionary<string, PartyMemberCombat> activeByMonsterId =
            new Dictionary<string, PartyMemberCombat>();

        /// <summary>
        /// Read-only accessor for HUDs. Does not respawn party members.
        /// </summary>
        public PartyMemberCombat GetActiveMember(string ownedUniqueId)
        {
            if (string.IsNullOrWhiteSpace(ownedUniqueId))
                return null;

            return activeByMonsterId.TryGetValue(
                ownedUniqueId, out PartyMemberCombat member)
                ? member : null;
        }

        private MonsterManager monsterManager;
        private EquipmentManager equipmentManager;
        private MonsterCatalogSO catalog;
        private GameObject actorsRoot;
        private bool dirty = true;
        private float nextRetryTime;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            monsterManager = null; // Re-subscribe after component re-enable.
            TrySubscribe();
            dirty = true;
        }

        private void Start()
        {
            EnsureEquipmentSubscription();
            RefreshParty();
        }

        private void EnsureEquipmentSubscription()
        {
            if (equipmentManager == null)
            {
                equipmentManager = GetComponent<EquipmentManager>() ??
                    FindFirstObjectByType<EquipmentManager>();
                if (equipmentManager != null)
                    equipmentManager.EquipmentChanged += HandleEquipmentChanged;
            }
        }

        private CharacterStats BuildStats(OwnedMonsterRecord record, MonsterSO definition)
        {
            TitleSO title = catalog != null
                ? catalog.GetTitle(record.titleId) : null;
            EnsureEquipmentSubscription();
            var mods = equipmentManager != null
                ? equipmentManager.GetEquippedModifiers(record.equippedItemUniqueIds)
                : null;
            return StatCalculator.CalculateOwnedMonsterStats(
                definition, record, title, mods, isFieldParty: true);
        }

        internal void HandleEquipmentChanged()
        {
            if (monsterManager == null || catalog == null)
                return;
            foreach (var pair in activeByMonsterId)
            {
                PartyMemberCombat combat = pair.Value;
                if (combat == null) continue;
                OwnedMonsterRecord record =
                    monsterManager.FindOwnedMonster(pair.Key);
                MonsterSO definition = record != null
                    ? catalog.GetMonster(record.monsterId) : null;
                if (definition != null)
                    combat.ApplyLevelUpStats(BuildStats(record, definition));
            }
        }

        private void Update()
        {
            if (!dirty || Time.unscaledTime < nextRetryTime)
                return;

            if (monsterManager == null)
                TrySubscribe();

            RefreshParty();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;

            if (monsterManager != null)
            {
                monsterManager.PartyChanged -= HandlePartyChanged;
                monsterManager.MonsterLeveledUp -= HandleMonsterLeveledUp;
                monsterManager.MonsterIntimacyLeveledUp -= HandleMonsterLeveledUp;
                monsterManager.MonsterBehaviorChanged -= HandleMonsterBehaviorChanged;
                monsterManager.MonsterAppearanceChanged -= HandleMonsterAppearanceChanged;
                monsterManager.MonsterAttackRangeDisplayChanged -= HandleAttackRangeDisplayChanged;
                monsterManager.PartyCombatOrderChanged -= HandlePartyCombatOrderChanged;
            }

            if (equipmentManager != null)
            {
                equipmentManager.EquipmentChanged -= HandleEquipmentChanged;
                equipmentManager = null;
            }

            ClearActors();
        }

        private void OnDestroy()
        {
            ClearActors();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ClearActors();
            dirty = true;
            nextRetryTime = 0f;
        }

        private void TrySubscribe()
        {
            if (monsterManager != null)
                return;

            monsterManager = GetComponent<MonsterManager>();

            if (monsterManager == null)
                monsterManager = FindFirstObjectByType<MonsterManager>();

            if (monsterManager != null)
            {
                monsterManager.PartyChanged -= HandlePartyChanged;
                monsterManager.PartyChanged += HandlePartyChanged;
                monsterManager.MonsterLeveledUp -= HandleMonsterLeveledUp;
                monsterManager.MonsterIntimacyLeveledUp -= HandleMonsterLeveledUp;
                monsterManager.MonsterLeveledUp += HandleMonsterLeveledUp;
                monsterManager.MonsterIntimacyLeveledUp += HandleMonsterLeveledUp;
                monsterManager.MonsterBehaviorChanged -= HandleMonsterBehaviorChanged;
                monsterManager.MonsterBehaviorChanged += HandleMonsterBehaviorChanged;
                monsterManager.MonsterAppearanceChanged -= HandleMonsterAppearanceChanged;
                monsterManager.MonsterAppearanceChanged += HandleMonsterAppearanceChanged;
                monsterManager.MonsterAttackRangeDisplayChanged -= HandleAttackRangeDisplayChanged;
                monsterManager.MonsterAttackRangeDisplayChanged += HandleAttackRangeDisplayChanged;
                monsterManager.PartyCombatOrderChanged -= HandlePartyCombatOrderChanged;
                monsterManager.PartyCombatOrderChanged += HandlePartyCombatOrderChanged;
            }
        }

        private void HandlePartyChanged()
        {
            dirty = true;
            nextRetryTime = 0f;
            RefreshChangedParty();
        }

        private void RefreshChangedParty()
        {
            EnsureEquipmentSubscription();
            PlayerController player = FindFirstObjectByType<PlayerController>();
            if (monsterManager == null || player == null) { RefreshParty(); return; }
            catalog = MonsterCatalogSO.Load();
            var wanted = new HashSet<string>(monsterManager.PartyMonsterUniqueIds);
            var removed = new List<string>();
            foreach (var pair in activeByMonsterId)
            {
                if (pair.Value != null && wanted.Contains(pair.Key)) continue;
                if (pair.Value != null)
                {
                    GameObject actor = pair.Value.gameObject;
                    activeActors.Remove(actor);
                    actor.SetActive(false);
                    Destroy(actor);
                }
                removed.Add(pair.Key);
            }
            foreach (string id in removed) activeByMonsterId.Remove(id);
            PlayerTrailRecorder trail = player.GetComponent<PlayerTrailRecorder>() ?? player.gameObject.AddComponent<PlayerTrailRecorder>();
            for (int i = 0; i < monsterManager.PartyMonsterUniqueIds.Count; i++)
            {
                string id = monsterManager.PartyMonsterUniqueIds[i];
                OwnedMonsterRecord record = monsterManager.FindOwnedMonster(id);
                MonsterSO definition = record != null && catalog != null ? catalog.GetMonster(record.monsterId) : null;
                if (definition == null) continue;
                if (activeByMonsterId.TryGetValue(id, out PartyMemberCombat combat) && combat != null)
                {
                    // Reordering or loading the same party must not restore
                    // HP/MP, resurrect a corpse or discard active statuses.
                    combat.SetCombatMode((PartyCombatMode)monsterManager.GetEffectiveCombatBehavior(record));
                    var follower = combat.GetComponent<MonsterTrailFollower>();
                    if (follower != null) follower.SetFollowOrder(i);
                }
                else SpawnMember(record, definition, trail, i);
            }
            dirty = false;
        }

        private void HandleMonsterLeveledUp(OwnedMonsterRecord record)
        {
            if (record == null || catalog == null)
                return;

            if (!activeByMonsterId.TryGetValue(record.uniqueId,
                    out PartyMemberCombat combat) || combat == null)
                return;

            MonsterSO definition = catalog.GetMonster(record.monsterId);
            if (definition == null)
                return;

            combat.ApplyLevelUpStats(BuildStats(record, definition));
        }

        private void HandleMonsterAppearanceChanged(OwnedMonsterRecord record)
        {
            if (record == null || !activeByMonsterId.TryGetValue(record.uniqueId, out var combat) ||
                combat == null) return;
            combat.SetMonsterAppearance(MonsterAppearance.WorldSprite(record, catalog));
        }

        private void HandleMonsterBehaviorChanged(OwnedMonsterRecord record)
        {
            if (record == null)
                return;

            if (activeByMonsterId.TryGetValue(record.uniqueId,
                out PartyMemberCombat combat) && combat != null)
            {
                combat.SetCombatMode((PartyCombatMode)
                    monsterManager.GetEffectiveCombatBehavior(record));
            }
        }

        private void HandleAttackRangeDisplayChanged(OwnedMonsterRecord record)
        {
            if (record == null || !activeByMonsterId.TryGetValue(record.uniqueId,
                    out PartyMemberCombat combat) || combat == null) return;
            var indicator = combat.GetComponentInChildren<MixMaster.Combat.PlayerAttackRangeIndicator>(true);
            if (indicator != null) indicator.SetVisible(!record.hideAttackRange);
        }

        private void HandlePartyCombatOrderChanged(PartyCombatOrder order)
        {
            // Switching orders must not rebuild the party, heal defeated
            // members or reset combat stats. Only update each live AI.
            if (monsterManager == null) return;

            foreach (var pair in activeByMonsterId)
            {
                if (pair.Value == null) continue;
                OwnedMonsterRecord record =
                    monsterManager.FindOwnedMonster(pair.Key);
                if (record != null)
                    pair.Value.SetCombatMode((PartyCombatMode)
                        monsterManager.GetEffectiveCombatBehavior(record));
            }
        }

        // Move only existing field-party actors; unlike RefreshParty this
        // preserves HP, skill cooldowns, equipment, and the actor instances.
        internal void SnapPartyToTrail(PlayerTrailRecorder trail)
        {
            foreach (var actor in activeActors)
            {
                if (actor == null || !actor.activeInHierarchy) continue;
                if (actor.GetComponent<PartyMemberCombat>()?.IsAlive != true) continue;
                actor.GetComponent<MonsterTrailFollower>()?.SnapToTrail(trail);
            }
        }

        public void RefreshParty()
        {
            EnsureEquipmentSubscription();
            if (monsterManager == null)
            {
                TrySubscribe();

                if (monsterManager == null)
                {
                    dirty = true;
                    nextRetryTime = Time.unscaledTime + 0.5f;
                    return;
                }
            }

            PlayerController player = FindFirstObjectByType<PlayerController>();

            if (player == null)
            {
                ClearActors();
                dirty = true;
                nextRetryTime = Time.unscaledTime + 0.75f;
                return;
            }

            dirty = false;
            ClearActors();

            IReadOnlyList<string> partyIds =
                monsterManager.PartyMonsterUniqueIds;

            if (partyIds == null || partyIds.Count == 0)
                return;

            PlayerTrailRecorder trail = player.GetComponent<PlayerTrailRecorder>();

            if (trail == null)
                trail = player.gameObject.AddComponent<PlayerTrailRecorder>();

            catalog = MonsterCatalogSO.Load();

            for (int i = 0; i < partyIds.Count && i < 3; i++)
            {
                OwnedMonsterRecord record =
                    monsterManager.FindOwnedMonster(partyIds[i]);

                if (record == null)
                    continue;

                MonsterSO definition = catalog != null
                    ? catalog.GetMonster(record.monsterId)
                    : null;

                if (definition == null)
                {
                    Debug.LogWarning(
                        "[PartyFieldSpawner] MonsterSOが見つかりません: " +
                        record.monsterId);
                    continue;
                }

                SpawnMember(record, definition, trail, i);
            }
        }

        private void SpawnMember(
            OwnedMonsterRecord record,
            MonsterSO monster,
            PlayerTrailRecorder trail,
            int order)
        {
            if (actorsRoot == null)
            {
                actorsRoot = new GameObject("_RuntimePartyMembers");
                SceneManager.MoveGameObjectToScene(actorsRoot, SceneManager.GetActiveScene());
            }

            Vector3 position = trail.transform.position +
                new Vector3(-0.6f + order * 0.6f, -0.65f, 0f);
            PartyMemberCombat combat = CreateMember(record, monster, BuildStats(record, monster),
                actorsRoot.transform, position, order, trail, record.storedFieldHp);
            record.storedFieldHp = 0L;
            GameObject actor = combat.gameObject;
            combat.SetCombatMode((PartyCombatMode)monsterManager.GetEffectiveCombatBehavior(record));

            // Copy the player's authored circle style for custom/fallback
            // ally prefabs as well as the shared PartyMember prefab.
            var range = actor.GetComponentInChildren<MixMaster.Combat.PlayerAttackRangeIndicator>(true);
            if (range == null)
            {
                var template = trail.GetComponentInChildren<MixMaster.Combat.PlayerAttackRangeIndicator>(true);
                if (template != null) range = Instantiate(template, actor.transform);
            }
            if (range != null)
            {
                range.SetPartyMember(combat);
                range.SetVisible(!record.hideAttackRange);
            }

            // Every field ally can be revived at its death location.
            // Adding this at runtime keeps existing monster prefabs intact.
            if (actor.GetComponent<PartyReviveZone>() == null)
                actor.AddComponent<PartyReviveZone>();

            activeActors.Add(actor);
            activeByMonsterId[record.uniqueId] = combat;
        }

        internal static PartyMemberCombat CreateMember(OwnedMonsterRecord record, MonsterSO monster,
            CharacterStats stats, Transform parent, Vector3 position, int order, PlayerTrailRecorder trail,
            long startingHp = 0L)
        {
            GameObject prefab = monster.partyPrefab;
            if (prefab == null || prefab.GetComponent<MixMaster.Combat.EnemyHealth>() != null)
                prefab = Resources.Load<GameObject>(DefaultPrefabPath);

            GameObject actor = prefab != null
                ? Instantiate(prefab, position, Quaternion.identity, parent)
                : CreateFallbackActor(position, parent);
            string displayName = string.IsNullOrWhiteSpace(monster.displayName) ? monster.monsterId : monster.displayName;
            actor.name = $"Party_{order + 1}_{displayName}";
            actor.transform.localScale = Vector3.one * .25f;
            var renderer = actor.GetComponent<SpriteRenderer>() ?? actor.AddComponent<SpriteRenderer>();
            if (monster.sprite != null) renderer.sprite = monster.sprite;
            renderer.sortingOrder = 10;

            var body = actor.GetComponent<Rigidbody2D>() ?? actor.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.freezeRotation = true;
            var follower = actor.GetComponent<MonsterTrailFollower>() ?? actor.AddComponent<MonsterTrailFollower>();
            follower.SetFollowOrder(order);
            if (trail != null) follower.SetPlayerTrail(trail);
            else follower.DisablePlayerFollowing();

            var combat = actor.GetComponent<PartyMemberCombat>() ?? actor.AddComponent<PartyMemberCombat>();
            combat.ConfigureOwnedMonster(monster, stats, record.uniqueId, startingHp);
            combat.SetMonsterAppearance(MonsterAppearance.WorldSprite(record, MonsterCatalogSO.Load()) ?? monster.sprite);
            return combat;
        }

        private static GameObject CreateFallbackActor(
            Vector3 position,
            Transform parent)
        {
            GameObject actor = new GameObject(
                "PartyMember",
                typeof(SpriteRenderer),
                typeof(Rigidbody2D),
                typeof(MonsterTrailFollower),
                typeof(PartyMemberCombat));

            actor.transform.SetParent(parent, false);
            actor.transform.position = position;
            return actor;
        }

        private void ClearActors()
        {
            activeByMonsterId.Clear();
            for (int i = 0; i < activeActors.Count; i++)
            {
                GameObject actor = activeActors[i];

                if (actor == null)
                    continue;

                // Immediately unregister old members from enemy targeting.
                actor.SetActive(false);
                Destroy(actor);
            }

            activeActors.Clear();

            if (actorsRoot != null)
            {
                Destroy(actorsRoot);
                actorsRoot = null;
            }
        }
    }
}
