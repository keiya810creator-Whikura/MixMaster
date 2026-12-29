using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Core
{
    [DisallowMultipleComponent]
    public sealed class MapManager : MonoBehaviour
    {
        public string CurrentMapId { get; private set; } = string.Empty;

        public event Action<string> MapChanged;

        private readonly HashSet<string> visitedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool HasVisitedMap(string mapId) => !string.IsNullOrWhiteSpace(mapId) && visitedMaps.Contains(mapId);

        public List<string> CaptureVisitedMaps() => new List<string>(visitedMaps);

        public void RestoreVisitedMaps(IEnumerable<string> savedIds)
        {
            visitedMaps.Clear();
            if (savedIds == null) return;
            foreach (string id in savedIds)
                if (!string.IsNullOrWhiteSpace(id)) visitedMaps.Add(id);
        }

        public void RestoreMapId(string mapId)
        {
            CurrentMapId = mapId ?? string.Empty;
            MapChanged?.Invoke(CurrentMapId);
        }

        public void EnterMap(string mapId)
        {
            if (MapCatalogSO.Load()?.GetMap(mapId)?.isTown == true)
            {
                EnterTown(mapId);
                return;
            }
            CurrentMapId = mapId ?? string.Empty;
            bool firstVisit = !string.IsNullOrWhiteSpace(CurrentMapId) && visitedMaps.Add(CurrentMapId);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetCurrentMap(CurrentMapId);
                GameManager.Instance.SetMode(GameMode.Exploration);
            }

            GameAudio.EnterStage(CurrentMapId);
            MapChanged?.Invoke(CurrentMapId);
            ShowStageName();
            if (firstVisit) StageEntryReview.OnFirstVisit(this);
        }

        public void EnterTown(string townMapId) => EnterTown(townMapId, preserveNormalLure: false);

        internal void EnterTown(string townMapId, bool preserveNormalLure)
        {
            CurrentMapId = townMapId ?? string.Empty;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetCurrentMap(CurrentMapId);
                GameManager.Instance.SetMode(GameMode.Town);
            }

            var death = GetComponent<PlayerDeathManager>() ?? FindFirstObjectByType<PlayerDeathManager>();
            death?.ResetContinues();
            GameAudio.EnterTown();
            RestoreTownResources();
            if (!preserveNormalLure) ConsumableManager.Instance?.CancelNormalLureForTownReturn();
            MapChanged?.Invoke(CurrentMapId);
            ShowStageName();
        }

        private void ShowStageName()
        {
            MapSO map = MapCatalogSO.Load()?.GetMap(CurrentMapId);
            string title = MapSO.FormatNumberedName(CurrentMapId.Replace("TilemapMap_", ""), map?.displayName);
            MixMaster.UI.StageNameBannerUI.Show(title);
        }

        private void RestoreTownResources()
        {
            var player=GetComponent<PlayerManager>()??FindFirstObjectByType<PlayerManager>();
            player?.RestoreFullResources();
            foreach(var member in FindObjectsByType<MixMaster.Monsters.PartyMemberCombat>(FindObjectsSortMode.None))
                if(member!=null)member.RestoreFullResources();
        }
    }
}
