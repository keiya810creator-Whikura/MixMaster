using UnityEngine;
using UnityEngine.SceneManagement;

namespace MixMaster.Core
{
    /// <summary>
    /// Loads a user-configurable prefab from Resources before gameplay.
    /// Without a prefab, retains the old automatically generated managers.
    /// </summary>
    public static class GameManagersBootstrap
    {
        public const string RootName = "_GameManagers";
        public const string SettingsPrefabResourcePath = "Managers/GameManagers";
        internal const string TitleSceneName = "TitleScene";

        internal static bool IsTitleScene(Scene scene) =>
            string.Equals(scene.name, TitleSceneName, System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(scene.name, "Title", System.StringComparison.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (!IsTitleScene(SceneManager.GetActiveScene()))
                EnsureInitialized();
        }

        // The title queues only one catalog at a time. Its dependencies may include
        // textures/prefabs, so avoid a batch of outstanding loads on low-memory phones.
        internal const int GameplayAssetPreloadCount = 6;
        internal static ResourceRequest BeginGameplayAssetPreload(int index) => index switch
        {
            0 => Resources.LoadAsync<GameObject>(SettingsPrefabResourcePath),
            1 => Resources.LoadAsync<MonsterCatalogSO>(MonsterCatalogSO.ResourcesPath),
            2 => Resources.LoadAsync<SkillCatalogSO>(SkillCatalogSO.ResourcesPath),
            3 => Resources.LoadAsync<BreedingRecipeCatalogSO>(BreedingRecipeCatalogSO.ResourcesPath),
            4 => Resources.LoadAsync<MapCatalogSO>(MapCatalogSO.ResourcesPath),
            5 => Resources.LoadAsync<EquipmentCatalogSO>(EquipmentCatalogSO.ResourcesPath),
            _ => throw new System.ArgumentOutOfRangeException(nameof(index))
        };

        // Called before MainScene's Awake/OnEnable so its actors can bind the managers.
        internal static void EnsureInitialized()
        {
            GameObject root = GameObject.Find(RootName);
            if (root == null)
            {
                GameObject prefab = Resources.Load<GameObject>(
                    SettingsPrefabResourcePath);
                if (prefab != null)
                {
                    root = Object.Instantiate(prefab);
                    root.name = RootName;
                }
                else
                {
                    root = new GameObject(RootName);
                }
            }

            Object.DontDestroyOnLoad(root);
            EnsureComponents(root);
        }

        /// <summary>
        /// Shared by runtime fallback and the Editor prefab builder.
        /// Never replaces existing components/serialized Inspector settings.
        /// </summary>
        public static void EnsureComponents(GameObject root)
        {
            if (root == null) return;

            Ensure<GameManager>(root);
            Ensure<DisplaySettingsManager>(root);
            Ensure<EncyclopediaManager>(root);
            Ensure<GameJournalManager>(root);
            Ensure<SaveManager>(root);
            Ensure<MapManager>(root);
            Ensure<PlayerManager>(root);
            Ensure<SkillProgressionManager>(root);
            Ensure<PartyPresetManager>(root);
            Ensure<PurchaseManager>(root);
            Ensure<ConsumableManager>(root);
            Ensure<MonsterManager>(root);
            Ensure<ReincarnationManager>(root);
            Ensure<MixMaster.Monsters.PartyFieldSpawner>(root);
            Ensure<AltarManager>(root);
            Ensure<SpawnManager>(root);
            Ensure<DropManager>(root);
            Ensure<MaterialInventoryManager>(root);
            Ensure<RegionDeliveryManager>(root);
            Ensure<MixMaster.UI.MaterialDropLogUI>(root);
            Ensure<MixMaster.UI.MonsterObtainLogUI>(root);
            Ensure<BreedingManager>(root);
            Ensure<DungeonManager>(root);
            Ensure<MixMaster.World.DungeonMapGenerator>(root);
            Ensure<MixMaster.World.DungeonEnemySpawner>(root);
            Ensure<EquipmentManager>(root);
            if (root.GetComponentInChildren<TestModeManager>(true) == null)
            {
                var testMode = new GameObject(nameof(TestModeManager));
                testMode.transform.SetParent(root.transform, false);
                testMode.AddComponent<TestModeManager>();
            }
            Ensure<OfflineRewardManager>(root);
            Ensure<MixMaster.World.FieldTreasureManager>(root);
            // The reward manager must see EquipmentManager in OnEnable
            // even when no manager-settings prefab exists.
            Ensure<MixMaster.World.DungeonRewardManager>(root);
            Ensure<RewardedAdManager>(root);
            Ensure<PlayerDeathManager>(root);
        }

        private static void Ensure<T>(GameObject root) where T : Component
        {
            if (root.GetComponent<T>() == null)
                root.AddComponent<T>();
        }
    }
}
