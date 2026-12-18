using System;
using System.Collections;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class TitleScreenUI : MonoBehaviour
    {
        [SerializeField] private string adventureScene = "MainScene";
        [SerializeField] private CanvasGroup menu;
        [SerializeField] private TMP_Text menuVersion, loadError;
        [SerializeField] private GameObject loadingPanel;

        [Header("設定")]
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private Slider musicVolume, effectVolume;
        [SerializeField] private TMP_Text musicPercent, effectPercent;

        [Header("バージョン・更新情報")]
        [SerializeField] private GameObject updatesPanel;
        [SerializeField] private TMP_Text updatesVersion;
        [SerializeField] private ScrollRect updatesScroll;
        [SerializeField] private Button closeUpdates;

        private const string SaveLoadError = "セーブ読込失敗。上書きは停止中です。\nアプリを削除せず再起動してください。";
        private string defaultLoadError;
        private GameObject previousSelection;
        private bool loading;
        private ResourceRequest[] gameplayAssets;
        private ThreadPriority? previousLoadingPriority;

        private void Awake()
        {
            string version = $"Ver. {Application.version}";
            menuVersion.text = version;
            updatesVersion.text = version;
            defaultLoadError = loadError.text;
            if (SaveManager.HasStartupLoadFailure)
                ShowLoadError(SaveLoadError);
        }

        private IEnumerator Start()
        {
            // Draw the title before beginning background asset integration.
            yield return null;
            if (loading || !Application.CanStreamedLevelBeLoaded(adventureScene))
                yield break;

            SetLoadingPriority(ThreadPriority.BelowNormal);
            yield return PreloadGameplayAssets();
            if (!loading) RestoreLoadingPriority();
        }

        private void OnDisable()
        {
            RestoreLoadingPriority();
            GameAudio.SaveVolume();
        }

        public void StartAdventure()
        {
            if (loading || !menu.interactable) return;

            if (!Application.CanStreamedLevelBeLoaded(adventureScene))
            {
                ShowLoadError();
                return;
            }

            loading = true;
            loadError.gameObject.SetActive(false);
            SetMenuEnabled(false);
            loadingPanel.SetActive(true);
            GameAudio.Play(SoundCue.Confirm);
            GameAudio.SaveVolume();
            StartCoroutine(LoadAdventure());
        }

        private IEnumerator LoadAdventure()
        {
            // Show the loading panel before creating the gameplay managers.
            yield return null;
            SetLoadingPriority(ThreadPriority.High);
            yield return PreloadGameplayAssets();

            AsyncOperation operation = null;
            try
            {
                GameManagersBootstrap.EnsureInitialized();
                operation = SceneManager.LoadSceneAsync(adventureScene, LoadSceneMode.Single);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }

            if (operation == null) ShowLoadError();
        }

        private IEnumerator PreloadGameplayAssets()
        {
            try
            {
                gameplayAssets ??= GameManagersBootstrap.PreloadGameplayAssets();
            }
            catch (Exception exception)
            {
                // The normal startup also supports loading the assets on demand.
                Debug.LogException(exception, this);
                yield break;
            }

            foreach (ResourceRequest asset in gameplayAssets)
                if (!asset.isDone)
                    yield return asset;
        }

        private void SetLoadingPriority(ThreadPriority priority)
        {
            previousLoadingPriority ??= Application.backgroundLoadingPriority;
            Application.backgroundLoadingPriority = priority;
        }

        private void RestoreLoadingPriority()
        {
            if (!previousLoadingPriority.HasValue) return;
            Application.backgroundLoadingPriority = previousLoadingPriority.Value;
            previousLoadingPriority = null;
        }

        private void ShowLoadError(string message = null)
        {
            RestoreLoadingPriority();
            loading = false;
            loadingPanel.SetActive(false);
            SetMenuEnabled(true);
            loadError.text = message ?? defaultLoadError;
            loadError.gameObject.SetActive(true);
        }

        public void OpenSettings()
        {
            if (!menu.interactable) return;

            int bgm = GameAudio.MusicVolume;
            int se = GameAudio.EffectVolume;
            musicVolume.SetValueWithoutNotify(bgm);
            effectVolume.SetValueWithoutNotify(se);
            musicPercent.text = $"{bgm}%";
            effectPercent.text = $"{se}%";
            OpenPanel(settingsPanel, musicVolume.gameObject);
        }

        public void OpenUpdates()
        {
            if (!menu.interactable) return;

            OpenPanel(updatesPanel, closeUpdates.gameObject);
            Canvas.ForceUpdateCanvases();
            updatesScroll.StopMovement();
            updatesScroll.verticalNormalizedPosition = 1f;
        }

        public void ClosePanel()
        {
            if (loading) return;

            GameAudio.SaveVolume();
            GameAudio.Play(SoundCue.Back);
            settingsPanel.SetActive(false);
            updatesPanel.SetActive(false);
            SetMenuEnabled(true);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(previousSelection);
            previousSelection = null;
        }

        private void OpenPanel(GameObject panel, GameObject selection)
        {
            GameAudio.Play(SoundCue.Confirm);
            if (EventSystem.current != null)
                previousSelection = EventSystem.current.currentSelectedGameObject;
            SetMenuEnabled(false);
            panel.SetActive(true);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(selection);
        }

        public void SetMusicVolume(float value)
        {
            GameAudio.SetMusicVolume(Mathf.RoundToInt(value));
            musicPercent.text = $"{GameAudio.MusicVolume}%";
        }

        public void SetEffectVolume(float value)
        {
            GameAudio.SetEffectVolume(Mathf.RoundToInt(value));
            effectPercent.text = $"{GameAudio.EffectVolume}%";
        }

        private void SetMenuEnabled(bool enabled)
        {
            menu.interactable = enabled;
            menu.blocksRaycasts = enabled;
        }
    }
}
