using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MixMaster.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MixMaster.Core
{
    /// <summary>
    /// Single-slot automatic game save. Uses persistentDataPath JSON,
    /// with .bak fallback. Older raw JSON stored in PlayerPrefs can be read.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SaveManager : MonoBehaviour
    {
        private const string SaveKey = "MixMaster.Save";
        private const string SaveFileName = "mixmaster_save_v1.json";
        private const float AutoSaveIntervalSeconds = 30f;
        private const int StartingPlayerLevel = 1;

        private readonly SaveFileWriteGuard writeGuard = new SaveFileWriteGuard();
        private bool initialized;
        internal bool IsInitialized => initialized && !IsWriteProtected;
        internal bool IsWriteProtected => writeGuard.IsWriteProtected;
        internal static bool HasStartupLoadFailure { get; private set; }
        private bool starterEquipmentGranted;
        private bool hasLastLocation;
        private string lastLocationScene = string.Empty;
        private string lastLocationMapId = string.Empty;
        private Vector3 lastLocationPosition;
        private float elapsed;

        private string FilePath =>
            Path.Combine(Application.persistentDataPath, SaveFileName);

        public bool HasSaveData =>
            File.Exists(FilePath) ||
            File.Exists(FilePath + ".bak") ||
            PlayerPrefs.HasKey(SaveKey);

        public event Action Saved;
        public event Action Loaded;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private IEnumerator Start()
        {
            // The title starts creating managers just before loading the world.
            // Wait for the world before reading, granting or writing game data.
            while (GameManagersBootstrap.IsTitleScene(SceneManager.GetActiveScene()))
                yield return null;

            // Other manager components are created by the bootstrap before
            // Start. Restore once; no save is made over existing data first.
            RuntimeMemoryDiagnostics.Mark("world-save-start");
            bool loaded = LoadGame();
            if (IsWriteProtected)
            {
                HasStartupLoadFailure = true;
                ReturnToTitleAfterLoadFailure();
                yield break;
            }

            HasStartupLoadFailure = false;
            if (!loaded)
                InitializeNewGame();

            initialized = true;
            OfflineRewardManager offline = GetComponent<OfflineRewardManager>();
            if (offline != null) offline.InitializeAfterLoad();
            StartCoroutine(SpawnAtVillage());
            RuntimeMemoryDiagnostics.Mark("world-save-ready");
        }

        private void ReturnToTitleAfterLoadFailure()
        {
            string title = GameManagersBootstrap.TitleSceneName;
            if (!Application.CanStreamedLevelBeLoaded(title))
                return;

            try
            {
                if (SceneManager.LoadSceneAsync(title, LoadSceneMode.Single) != null)
                {
                    // Apply may have changed some managers. On a retry the
                    // title must create a new root, not reuse this state.
                    Destroy(gameObject);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void Update()
        {
            if (!initialized)
                return;

            elapsed += Time.unscaledDeltaTime;

            if (elapsed < AutoSaveIntervalSeconds)
                return;

            elapsed = 0f;
            SaveGame();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!initialized) return;
            OfflineRewardManager offline = GetComponent<OfflineRewardManager>();
            if (offline != null) offline.SetApplicationPaused(paused);
            else if (paused) SaveGame();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!initialized) return;
            OfflineRewardManager offline = GetComponent<OfflineRewardManager>();
            if (offline != null) offline.SetApplicationFocused(focused);
        }

        private void OnApplicationQuit()
        {
            if (initialized)
            {
                OfflineRewardManager offline = GetComponent<OfflineRewardManager>();
                if (offline != null) offline.PrepareForQuit();
                SaveGame();
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!initialized || !hasLastLocation)
                return;

            if (scene.name == lastLocationScene)
                StartCoroutine(RestorePlayerPosition());
        }

        public bool SaveGame()
        {
            if (!IsInitialized)
                return false;

            try
            {
                GameSaveData data = Capture();
                string json = JsonUtility.ToJson(data, true);
                if (!WriteSaveFile(json))
                    return false;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[SaveManager] 保存に失敗しました: " + exception);
                return false;
            }

            elapsed = 0f;
            try
            {
                Saved?.Invoke();
            }
            catch (Exception exception)
            {
                // The file has already been written. A UI callback cannot
                // invalidate a persisted purchase or other transaction.
                Debug.LogError("[SaveManager] 保存通知に失敗しました: " + exception);
            }
            return true;
        }

        public bool LoadGame()
        {
            if (IsWriteProtected)
                return false;

            bool hadSaveData = HasSaveData;
            GameSaveData data = ReadValidSaveData(out bool recoveredFromBackup);

            if (data == null)
            {
                if (hadSaveData || HasSaveData)
                {
                    writeGuard.Protect();
                    Debug.LogError("[SaveManager] 既存のセーブを読み込めません。上書きを停止しました。");
                }
                return false;
            }

            try
            {
                Apply(data);
            }
            catch (Exception exception)
            {
                // Applying another snapshot to partly restored managers
                // would mix data from two saves. Stop without writing.
                writeGuard.Protect();
                Debug.LogError("[SaveManager] 復元に失敗しました。上書きを停止しました: " + exception);
                return false;
            }

            writeGuard.OnLoadSucceeded(recoveredFromBackup);
            try
            {
                if (initialized)
                {
                    OfflineRewardManager offline = GetComponent<OfflineRewardManager>();
                    if (offline != null) offline.InitializeAfterLoad();
                }
                Loaded?.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogError("[SaveManager] 復元通知に失敗しました: " + exception);
            }
            Debug.Log("[SaveManager] セーブデータをロードしました。");
            return true;
        }

        private void InitializeNewGame()
        {
            PlayerManager player = GetComponent<PlayerManager>();
            player?.InitializeStartingLevel(StartingPlayerLevel);
            EnsureStarterEquipment(equipToPlayer: true);
            player?.RestoreFullResources();
            GetComponent<SkillProgressionManager>()?.InitializeStartingPlayerSkills();
            GetComponent<MonsterManager>()?.GrantStarterParty();
        }

        private void EnsureStarterEquipment(bool equipToPlayer = false)
        {
            EquipmentManager equipment = GetComponent<EquipmentManager>();
            if (equipment == null)
                return;

            equipment.GrantStarterEquipmentIfMissing(equipToPlayer);
            starterEquipmentGranted = true;
        }

        private GameSaveData Capture()
        {
            GameSaveData data = new GameSaveData();
            data.savedUtc = DateTime.UtcNow.ToString("o");
            GetComponent<RegionDeliveryManager>()?.Capture(data);
            data.journal = GetComponent<GameJournalManager>()?.Capture();
            data.claimedCollectionRewards = GetComponent<EncyclopediaManager>()?.CaptureRewardClaims() ?? new List<string>();
            data.displaySettings = GetComponent<DisplaySettingsManager>()?.Capture();
            ConsumableManager consumables = GetComponent<ConsumableManager>();
            if (consumables != null) data.consumables = consumables.Capture();
            data.purchases = GetComponent<PurchaseManager>()?.Capture();
            data.playerContinuesUsed = GetComponent<PlayerDeathManager>()?.ContinuesUsed ?? 0;
            data.skills = GetComponent<SkillProgressionManager>()?.Capture();
            data.partyPresets = GetComponent<PartyPresetManager>()?.Capture() ?? new List<PartyPresetRecord>();
            data.defeatedMonsterIds = GetComponent<EncyclopediaManager>()?.Capture()
                ?? new List<string>();

            GameManager game = GetComponent<GameManager>();
            MapManager map = GetComponent<MapManager>();
            PlayerManager player = GetComponent<PlayerManager>();
            MonsterManager monster = GetComponent<MonsterManager>();
            MaterialInventoryManager materials =
                GetComponent<MaterialInventoryManager>();
            AltarManager altar = GetComponent<AltarManager>();
            EquipmentManager equipment = GetComponent<EquipmentManager>();
            OfflineRewardManager offline =
                GetComponent<OfflineRewardManager>();

            if (game != null)
            {
                data.gold = game.Gold;
                data.gameMode = game.CurrentMode;
                data.mapId = game.CurrentMapId;
            }

            if (map != null)
            {
                if (!string.IsNullOrWhiteSpace(map.CurrentMapId))
                    data.mapId = map.CurrentMapId;
                data.visitedMapIds = map.CaptureVisitedMaps();
            }

            if (player != null)
            {
                data.playerStats = player.BaseStats;
                data.playerLevel = player.Level;
                data.playerExperience = player.Experience;
                data.playerAutoAttackEnabled = player.AutoAttackEnabled;
                data.playerCurrentHp = player.CurrentHp;
                data.playerCurrentMp = player.CurrentMp;
                data.playerReincarnationBookId = player.ReincarnationBookId;
                data.playerSkillPoints = player.SkillPoints;
                data.playerSpentSkillPoints = player.SpentSkillPoints;
                data.playerReincarnationCount = player.ReincarnationCount;
            }

            ReincarnationManager reincarnation = GetComponent<ReincarnationManager>();
            if (reincarnation != null)
                data.reincarnationBooks = new List<ReincarnationBookRecord>(reincarnation.Books);

            if (monster != null)
            {
                data.activeFarmIndex = monster.ActiveFarmIndex;
                data.farmTargetLevels = monster.CaptureFarmTargets();
                data.farmLevel = monster.FarmLevel;
                data.raidMaterials = monster.RaidMaterials;
                data.clearedRaidTiers = monster.ClearedRaidTiers;
                data.acquiredMonsterIds = monster.CaptureAcquiredMonsters();
                data.monsters = new List<OwnedMonsterRecord>(
                    monster.OwnedMonsters);
                data.partyIds = new List<string>(
                    monster.PartyMonsterUniqueIds);
                data.partyCombatOrder = monster.CurrentPartyCombatOrder;
                data.monsterAutoSellEnabled = monster.AutoSellEnabled;
                data.monsterAutoSellUntitled = monster.AutoSellUntitled;
                data.monsterAutoSellIvThreshold = monster.AutoSellIvThreshold;
                data.monsterAutoSellRequiredStats = monster.AutoSellRequiredStats;
                data.monsterAutoSellTotalIvEnabled = monster.AutoSellTotalIvEnabled;
                data.monsterAutoSellTotalIvThreshold = monster.AutoSellTotalIvThreshold;
                data.monsterAutoSellSkipConfirmation = monster.AutoSellSkipConfirmation;
                data.monsterAutoSellSpeciesIds = monster.CaptureAutoSellMonsters();
                data.monsterAutoSellTitleIds = monster.CaptureAutoSellTitles();
            }

            if (materials != null)
                data.materials = new List<MaterialInventoryRecord>(
                    materials.Records);

            if (altar != null)
            {
                data.monsterAltars = new List<AltarProgressRecord>(
                    altar.MonsterRecords);
                data.mapAltars = new List<MapAltarProgressRecord>(
                    altar.MapRecords);
            }

            if (equipment != null)
            {
                data.starterEquipmentGranted = starterEquipmentGranted;
                data.acquiredEquipmentIds = equipment.CaptureAcquiredEquipment();
                data.equipment = new List<EquipmentRecord>(
                    equipment.Inventory);
                data.playerEquippedIds = new List<string>(
                    equipment.PlayerEquipmentUniqueIds);
                data.equipmentAutoSellEnabled = equipment.AutoSellEnabled;
                data.equipmentAutoSellKeepLevel = equipment.AutoSellKeepLevel;
                data.equipmentAutoSellKeepOptionCount = equipment.AutoSellKeepOptionCount;
                data.equipmentAutoSellSkipConfirmation = equipment.AutoSellSkipConfirmation;
                data.equipmentAutoSellIds = equipment.CaptureAutoSellEquipment();
            }

            if (offline != null)
            {
                data.offlineProfile = OfflineRewardRules.CopyProfile(offline.LastCompletedProfile);
                data.offlinePendingProfile = OfflineRewardRules.CopyProfile(offline.PendingProfile);
                data.hasOfflinePendingProfile = offline.PendingProfile != null;
                data.offlineCheckpointUtc = offline.CheckpointUtcForSave;
                data.offlineUnclaimedReward = OfflineRewardRules.CopyReport(offline.PendingReward);
            }
            var fieldTreasure = GetComponent<MixMaster.World.FieldTreasureManager>();
            if (fieldTreasure != null)
            {
                data.fieldTreasureReadyUtcTicks = fieldTreasure.ReadyUtcTicks;
                data.fieldEggReadyUtcTicks = fieldTreasure.EggReadyUtcTicks;
            }

            PlayerController playerController =
                FindFirstObjectByType<PlayerController>();

            if (playerController != null)
            {
                lastLocationScene = playerController.gameObject.scene.name;
                lastLocationMapId = data.mapId;
                lastLocationPosition = playerController.transform.position;

                // Dungeon rooms are transient and not serialized. When
                // saving inside one, keep the safe entrance-field position
                // instead of a position in a map that won't exist on reload.
                MixMaster.World.DungeonMapGenerator dungeonMap =
                    GetComponent<MixMaster.World.DungeonMapGenerator>();
                if (dungeonMap != null && dungeonMap.IsGenerated)
                {
                    lastLocationPosition = dungeonMap.EntranceWorldPosition;
                    if (!string.IsNullOrWhiteSpace(dungeonMap.EntranceMapId))
                        lastLocationMapId = dungeonMap.EntranceMapId;
                }
                hasLastLocation = true;
            }

            if (hasLastLocation)
            {
                data.sceneName = lastLocationScene;
                data.playerPosition = lastLocationPosition;
                data.hasPlayerPosition = true;
            }

            return data;
        }

        private void Apply(GameSaveData data)
        {
            GetComponent<RegionDeliveryManager>()?.Restore(data);
            var skillProgression = GetComponent<SkillProgressionManager>();
            skillProgression?.UpgradeMonsterSkillDistribution(data);
            skillProgression?.UpgradeSavedGenericSkillIds(data);
            skillProgression?.NormalizeSavedEnhancementCaps(data);
            GetComponent<GameJournalManager>()?.Restore(data.journal);
            // Apply display preferences before restoring combat/party actors.
            GetComponent<DisplaySettingsManager>()?.Restore(data.displaySettings);
            GameManager game = GetComponent<GameManager>();
            MapManager map = GetComponent<MapManager>();
            PlayerManager player = GetComponent<PlayerManager>();
            MonsterManager monster = GetComponent<MonsterManager>();
            MaterialInventoryManager materials =
                GetComponent<MaterialInventoryManager>();
            AltarManager altar = GetComponent<AltarManager>();
            EquipmentManager equipment = GetComponent<EquipmentManager>();
            OfflineRewardManager offline =
                GetComponent<OfflineRewardManager>();

            if (equipment != null)
                equipment.RestoreEquipment(
                    data.equipment, data.playerEquippedIds, data.acquiredEquipmentIds);

            starterEquipmentGranted =
                data.version >= 3 && data.starterEquipmentGranted;
            if (!starterEquipmentGranted)
                EnsureStarterEquipment();

            if (materials != null)
                materials.RestoreMaterials(data.materials);

            if (altar != null)
                altar.RestoreAltars(
                    data.monsterAltars, data.mapAltars);

            if (game != null)
            {
                game.RestoreGold(data.gold);
                game.SetCurrentMap(data.mapId);
                // In-progress dungeon runtime (room graph / enemies) is
                // transient; do not claim to resume it without that state.
                game.SetMode(data.gameMode == GameMode.Dungeon
                    ? GameMode.Exploration
                    : data.gameMode);
            }

            if (map != null)
            {
                var visited = data.visitedMapIds ?? new List<string>();
                // A legacy exploration save identifies at least its last field.
                if ((data.gameMode == GameMode.Exploration || data.gameMode == GameMode.Dungeon) &&
                    !string.IsNullOrWhiteSpace(data.mapId))
                    visited.Add(data.mapId);
                map.RestoreVisitedMaps(visited);
                map.RestoreMapId(data.mapId);
            }

            if (player != null)
                player.RestoreReincarnationProgress(
                    data.version >= 10 ? data.playerReincarnationBookId : ReincarnationRules.HumanBookId,
                    data.version >= 10 ? data.playerSkillPoints : Math.Max(0, data.playerLevel - 1),
                    data.version >= 10 ? data.playerSpentSkillPoints : 0,
                    data.version >= 10 ? data.playerReincarnationCount : 0);

            GetComponent<PlayerDeathManager>()?.RestoreContinuesUsed(data.playerContinuesUsed);
            if (player != null && data.playerStats != null)
            {
                if (data.version < GameSaveData.HumanBaseStatsVersion &&
                    player.ReincarnationBookId == ReincarnationRules.HumanBookId)
                {
                    ReincarnationRules.UpdateSavedHumanStats(
                        data.playerStats, player.HumanBaseStats, data.playerLevel);
                }

                player.RestorePlayerState(
                    data.playerStats,
                    data.playerCurrentHp,
                    data.playerCurrentMp,
                    data.playerLevel,
                    data.playerExperience,
                    data.version < 2 || data.playerAutoAttackEnabled);
            }

            if (offline != null)
                offline.RestoreProgress(data.offlineProfile,
                    data.version >= 11 ? data.offlinePendingProfile : null,
                    data.version >= 11 && !string.IsNullOrWhiteSpace(data.offlineCheckpointUtc)
                        ? data.offlineCheckpointUtc : data.savedUtc,
                    data.version >= 20 ? (bool?)data.hasOfflinePendingProfile : null,
                    data.version >= 25 ? data.offlineUnclaimedReward : null);
            GetComponent<MixMaster.World.FieldTreasureManager>()?.Restore(data.fieldTreasureReadyUtcTicks, data.fieldEggReadyUtcTicks);

            if (monster != null)
            {
                monster.RestorePartyCombatOrder(
                    data.version >= 4
                        ? data.partyCombatOrder
                        : PartyCombatOrder.Individual);
                monster.RestoreFarmProgress(data);
                monster.RestoreMonsters(data.monsters, data.partyIds, data.acquiredMonsterIds);
            }

            ReincarnationManager reincarnation = GetComponent<ReincarnationManager>();
            if (reincarnation != null)
                reincarnation.RestoreBooks(data.reincarnationBooks);

            // Equipment and monsters must both be loaded before ensuring
            // that one item is never assigned to two characters.
            if (equipment != null)
                equipment.NormalizeMonsterEquipment();

            // Restore rules after the inventory and guaranteed starter gear.
            // This prevents loading a save from auto-selling older records.
            if (equipment != null)
            {
                equipment.SetAutoSellSettings(
                    data.version >= 7 && data.equipmentAutoSellEnabled,
                    data.version >= 7 ? data.equipmentAutoSellKeepLevel : 50,
                    data.equipmentAutoSellKeepOptionCount);
                equipment.SetAutoSellSkipConfirmation(data.equipmentAutoSellSkipConfirmation);
                equipment.RestoreAutoSellEquipment(data.equipmentAutoSellIds);
            }
            if (monster != null)
            {
                monster.SetAutoSellSettings(
                    data.version >= 7 && data.monsterAutoSellEnabled,
                    data.version >= 7 && data.monsterAutoSellUntitled,
                    data.version >= 7 ? data.monsterAutoSellIvThreshold : 90,
                    data.version >= 7 ? data.monsterAutoSellRequiredStats : 1);
                monster.SetAutoSellTotalIvSettings(data.monsterAutoSellTotalIvEnabled,
                    data.monsterAutoSellTotalIvThreshold);
                monster.SetAutoSellSkipConfirmation(data.monsterAutoSellSkipConfirmation);
                monster.RestoreAutoSellTargets(data.monsterAutoSellSpeciesIds, data.monsterAutoSellTitleIds);
            }

            ConsumableManager consumables = GetComponent<ConsumableManager>();
            GetComponent<PurchaseManager>()?.Restore(data.purchases);
            if (consumables != null) consumables.Restore(data.consumables);
            skillProgression?.Restore(data.skills);
            GetComponent<PartyPresetManager>()?.Restore(data.partyPresets);
            GetComponent<EncyclopediaManager>()?.Restore(data.defeatedMonsterIds);
            GetComponent<EncyclopediaManager>()?.RestoreRewardClaims(data.claimedCollectionRewards);

            // Saved coordinates are retained in the file for compatibility,
            // but a new application session always starts in the village.
            hasLastLocation = false;
        }

        private IEnumerator SpawnAtVillage()
        {
            // Let scene objects and their map/player setup finish first.
            yield return null;
            yield return null;
            for (int attempt = 0; attempt < 120; attempt++)
            {
                // A saved defeat still needs a return decision.
                if (GetComponent<PlayerManager>()?.CurrentHp == 0L) yield break;
                MixMaster.World.VillageSpawnPoint spawn =
                    FindFirstObjectByType<MixMaster.World.VillageSpawnPoint>(FindObjectsInactive.Include);
                // Mandatory startup placement is not an intentional return
                // to town: preserve the remaining finite bell on relaunch.
                if (spawn != null && spawn.TryRespawnPlayer(false, preserveNormalLure: true))
                {
                    if (GetComponent<MapManager>()?.HasVisitedMap("MAP_001") != true)
                        MixMaster.UI.MenuTutorialPanelUI.ShowAdventureStart();
                    yield break;
                }
                yield return null;
            }
            Debug.LogWarning("[SaveManager] 村のVillageSpawnPointまたはプレイヤーが見つからず、起動位置を設定できませんでした。", this);
        }

        private IEnumerator RestorePlayerPosition()
        {
            // Wait for map/player spawn setup to finish.
            yield return null;
            yield return null;

            if (!hasLastLocation ||
                SceneManager.GetActiveScene().name != lastLocationScene)
                yield break;

            // A generic exploration scene may be reused by multiple maps.
            // Do not apply coordinates belonging to another map.
            MapManager map = GetComponent<MapManager>();

            if (map != null &&
                !string.IsNullOrWhiteSpace(lastLocationMapId) &&
                !string.IsNullOrWhiteSpace(map.CurrentMapId) &&
                map.CurrentMapId != lastLocationMapId)
            {
                yield break;
            }

            PlayerController player =
                FindFirstObjectByType<PlayerController>();

            if (player == null)
                yield break;

            Rigidbody2D body = player.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.position = lastLocationPosition;
                body.linearVelocity = Vector2.zero;
            }

            player.transform.position = lastLocationPosition;
            PlayerTrailRecorder trail =
                player.GetComponent<PlayerTrailRecorder>();

            if (trail != null)
                trail.ResetTrail();

            MixMaster.Monsters.PartyFieldSpawner spawner =
                GetComponent<MixMaster.Monsters.PartyFieldSpawner>();

            if (spawner != null)
                spawner.RefreshParty();
        }

        // Compatibility with the original SaveManager JSON API.
        public void SaveJson(string json)
        {
            WriteSaveFile(json ?? string.Empty);
        }

        public string LoadJson()
        {
            string json = TryReadFile(FilePath);
            if (!string.IsNullOrWhiteSpace(json))
                return json;

            json = TryReadFile(FilePath + ".bak");
            if (!string.IsNullOrWhiteSpace(json))
                return json;

            return PlayerPrefs.GetString(SaveKey, string.Empty);
        }

        public void DeleteSave()
        {
#if UNITY_EDITOR
            if (TestModeManager.IsEditorCheatSession)
            {
                Debug.LogWarning("[TestMode] チートPlay中は通常セーブを削除しません。");
                return;
            }
#endif
            try
            {
                if (File.Exists(FilePath))
                    File.Delete(FilePath);

                if (File.Exists(FilePath + ".bak"))
                    File.Delete(FilePath + ".bak");

                if (File.Exists(FilePath + ".tmp"))
                    File.Delete(FilePath + ".tmp");

                PlayerPrefs.DeleteKey(SaveKey);
                PlayerPrefs.Save();
                Debug.Log("[SaveManager] セーブファイルを削除しました。");
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[SaveManager] セーブ削除に失敗しました: " + exception);
            }
        }

        private GameSaveData ReadValidSaveData(out bool recoveredFromBackup)
        {
            recoveredFromBackup = false;
            string[] candidates =
            {
                TryReadFile(FilePath),
                TryReadFile(FilePath + ".bak"),
                PlayerPrefs.GetString(SaveKey, string.Empty)
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string candidate = candidates[i];
                if (string.IsNullOrWhiteSpace(candidate))
                    continue;

                try
                {
                    GameSaveData parsed =
                        JsonUtility.FromJson<GameSaveData>(candidate);

                    if (parsed != null &&
                        parsed.version >= 1 &&
                        parsed.version <= GameSaveData.CurrentVersion &&
                        candidate.Contains("\"savedUtc\""))
                    {
                        recoveredFromBackup = i != 0;
                        return parsed;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning(
                        "[SaveManager] セーブを読み込めません。バックアップを試します: " +
                        ex.Message);
                }
            }

            return null;
        }

        private bool WriteSaveFile(string json)
        {
#if UNITY_EDITOR
            // A cheated Play session is an in-memory sandbox. Transactions still
            // receive a simulated success, but neither the ordinary save nor its
            // backup/legacy PlayerPrefs is touched, even after disabling the flags.
            if (TestModeManager.IsEditorCheatSession) return !IsWriteProtected;
#endif
            try
            {
                if (!writeGuard.TryWrite(FilePath, json))
                    return false;
            }
            catch (Exception exception)
            {
                Debug.LogError("[SaveManager] JSONの書き込みに失敗しました: " + exception);
                return false;
            }

            // The save is committed now. Cleanup errors must not roll it back in memory.
            try
            {
                File.Delete(FilePath + ".tmp");

                // Obsolete PlayerPrefs data should not shadow the file.
                if (PlayerPrefs.HasKey(SaveKey))
                {
                    PlayerPrefs.DeleteKey(SaveKey);
                    PlayerPrefs.Save();
                }

            }
            catch (Exception exception)
            {
                Debug.LogWarning("[SaveManager] 保存後の一時データを削除できませんでした: " + exception);
            }
            return true;
        }

        private static string TryReadFile(string path)
        {
            try
            {
                return File.Exists(path)
                    ? File.ReadAllText(path)
                    : string.Empty;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[SaveManager] ファイル読み込み失敗: " +
                    exception.Message);
                return string.Empty;
            }
        }
    }
}
