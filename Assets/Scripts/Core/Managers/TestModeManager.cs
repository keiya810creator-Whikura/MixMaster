using System;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class TestModeManager : MonoBehaviour
    {
        [SerializeField] private bool testMode;
        [SerializeField, Min(1)] private int offlineRewardMinutes = 60;

#if UNITY_EDITOR
        [Header("開発者チート（Play中のみ・通常セーブ保護）")]
        [SerializeField, InspectorName("全祭壇レベル MAX")] private bool maxAltars;
        [SerializeField, InspectorName("敵1体撃破で Lv9999")] private bool maxLevelOnKill;
        [SerializeField, InspectorName("全ダンジョン強化 MAX")] private bool maxDungeons;
        [SerializeField, InspectorName("敵のドロップ確定")] private bool guaranteedDrops;
        [SerializeField, InspectorName("図鑑 全解放")] private bool unlockEncyclopedia;
        [SerializeField, InspectorName("全素材 MAX")] private bool maxMaterials;

        private static TestModeManager instance;
        private static EditorCheatSession session = new EditorCheatSession();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEditorSession()
        {
            instance = null;
            session = new EditorCheatSession();
        }

        private void Awake() => instance = this;
        private void OnDestroy() { if (instance == this) instance = null; }

        private EditorCheatCommand ActiveCommands => !isActiveAndEnabled || !Application.isPlaying
            ? EditorCheatCommand.None
            : (maxAltars ? EditorCheatCommand.MaxAltars : EditorCheatCommand.None)
                | (maxLevelOnKill ? EditorCheatCommand.MaxLevelOnKill : EditorCheatCommand.None)
                | (maxDungeons ? EditorCheatCommand.MaxDungeons : EditorCheatCommand.None)
                | (guaranteedDrops ? EditorCheatCommand.GuaranteedDrops : EditorCheatCommand.None)
                | (unlockEncyclopedia ? EditorCheatCommand.UnlockEncyclopedia : EditorCheatCommand.None)
                | (maxMaterials ? EditorCheatCommand.MaxMaterials : EditorCheatCommand.None);

        private static EditorCheatCommand ObserveActive()
        {
            var commands = instance != null ? instance.ActiveCommands : EditorCheatCommand.None;
            if (session.Observe(commands))
                Debug.LogWarning("[TestMode] 開発者チートを有効化しました。このPlay中は通常セーブへ書き込みません。");
            return commands;
        }

        internal static bool IsEditorCheatSession
        {
            get { ObserveActive(); return session.IsTainted; }
        }

        internal static bool MaxLevelOnKillActive =>
            (ObserveActive() & EditorCheatCommand.MaxLevelOnKill) != 0;
        internal static bool GuaranteedDropsActive =>
            (ObserveActive() & EditorCheatCommand.GuaranteedDrops) != 0;

        private void Update()
        {
            if (instance != this) return;
            var commands = ObserveActive();
            if (commands == EditorCheatCommand.None)
            {
                session.Poll(commands, false);
                return;
            }
            var save = GetComponentInParent<SaveManager>();
            var apply = session.Poll(commands, save != null && save.IsInitialized);
            if (apply == EditorCheatCommand.None) return;

            // Each bulk command is a one-shot on the rising edge. Toggle OFF then ON to refill.
            Run(EditorCheatCommand.MaxAltars, () =>
                GetComponentInParent<AltarManager>()?.EditorMaxAllAltars(MapCatalogSO.Load()));
            Run(EditorCheatCommand.MaxDungeons, () =>
                GetComponentInParent<AltarManager>()?.EditorMaxAllDungeons(MapCatalogSO.Load()));
            Run(EditorCheatCommand.UnlockEncyclopedia, UnlockAll);
            Run(EditorCheatCommand.MaxMaterials, FillMaterials);

            void Run(EditorCheatCommand command, Action applyCommand)
            {
                if ((apply & command) == 0) return;
                try
                {
                    applyCommand();
                    Debug.Log("[TestMode] Applied: " + command, this);
                }
                catch (Exception exception) { Debug.LogException(exception, this); }
            }
        }

        private void UnlockAll()
        {
            var catalog = MonsterCatalogSO.Load();
            var monsters = GetComponentInParent<MonsterManager>();
            var equipment = GetComponentInParent<EquipmentManager>();
            if (catalog != null && catalog.Monsters != null)
            {
                var ids = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var monster in catalog.Monsters)
                    if (monster != null && !string.IsNullOrWhiteSpace(monster.monsterId)) ids.Add(monster.monsterId);
                // Acquired history is sufficient to open the encyclopedia. Keep actual
                // defeat history intact so the first-defeat recruitment guarantee still works.
                monsters?.EditorUnlockAcquisitionHistory(ids);
            }
            var itemCatalog = EquipmentCatalogSO.Load();
            if (itemCatalog != null && itemCatalog.Equipment != null)
            {
                var ids = new System.Collections.Generic.List<string>();
                foreach (var item in itemCatalog.Equipment)
                    if (item != null && !string.IsNullOrWhiteSpace(item.equipmentId)) ids.Add(item.equipmentId);
                equipment?.EditorUnlockAcquisitionHistory(ids);
            }
        }

        private void FillMaterials()
        {
            // Editor asset lookup includes every imported material, even a new definition
            // that has not been assigned to a map or species yet.
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:MaterialSO", new[] { "Assets/Data/Materials" }))
            {
                var material = UnityEditor.AssetDatabase.LoadAssetAtPath<MaterialSO>(
                    UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (material != null && !string.IsNullOrWhiteSpace(material.materialId)) ids.Add(material.materialId);
            }
            GetComponentInParent<MaterialInventoryManager>()?.EditorFillMaterials(ids);
        }

        internal bool IsTestMode => isActiveAndEnabled && testMode;
#else
        internal bool IsTestMode => false;
#endif
        internal double OfflineRewardSeconds => Math.Max(1, offlineRewardMinutes) * 60d;
    }
}
