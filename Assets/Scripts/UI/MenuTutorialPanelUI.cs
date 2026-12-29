using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MixMaster.UI
{
    [DisallowMultipleComponent]
    public sealed class MenuTutorialPanelUI : MonoBehaviour
    {
        private const string ResourcePath = "UI/ScenePanels/MenuTutorialPanel";
        private const string SeenPrefix = "MixMaster.MenuTutorial.";

        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private ScrollRect bodyScroll;
        [SerializeField] private Button acknowledgeButton;

        private readonly List<(MenuTutorialId id, Transform window, Action onAcknowledged)> visits =
            new List<(MenuTutorialId, Transform, Action)>();
        private GameObject previousSelection;
        private float fieldTimeScaleBeforePause;

        private void Awake() => acknowledgeButton.onClick.AddListener(Acknowledge);
        private void OnDestroy() => acknowledgeButton.onClick.RemoveListener(Acknowledge);

        internal static void ShowAdventureStart() => ShowWorldGuide(MenuTutorialId.AdventureStart);
        internal static void ShowTownReturn() => ShowWorldGuide(MenuTutorialId.TownReturn);

        internal static void ShowFieldArrival(string mapId)
        {
            if (string.Equals(mapId, "MAP_001", StringComparison.OrdinalIgnoreCase))
                ShowWorldGuide(MenuTutorialId.FirstField);
        }

        private static void ShowWorldGuide(MenuTutorialId id)
        {
            if (HasRead(id)) return;
            var joystick = FindFirstObjectByType<FloatingJoystick>();
            if (joystick != null && ShowOnce(id, joystick.transform))
                return;

            foreach (var raycaster in FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None))
            {
                var canvas = raycaster.GetComponent<Canvas>();
                if (canvas != null && canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace &&
                    ShowOnce(id, canvas.transform))
                    return;
            }
        }

        internal static bool ShowOnce(MenuTutorialId id, Transform window, Action onAcknowledged = null)
        {
            if (!Application.isPlaying || !IsOpen(window) || HasRead(id)) return false;
            Canvas canvas = window.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace) return false;

            Transform root = canvas.rootCanvas.transform;
            var tutorial = root.GetComponentInChildren<MenuTutorialPanelUI>(true);
            if (tutorial == null)
            {
                var prefab = Resources.Load<MenuTutorialPanelUI>(ResourcePath);
                if (prefab == null)
                {
                    Debug.LogWarning("[MenuTutorial] チュートリアルのPrefabが見つかりません。", window);
                    return false;
                }

                Transform safeArea = root.Find("SafeArea") ?? root.Find("SafeAreaHUD");
                Transform parent = IsOpen(safeArea) ? safeArea : root;
                tutorial = Instantiate(prefab, parent, false);
            }

            if (!IsOpen(tutorial.transform.parent) || !tutorial.enabled) return false;
            tutorial.PushVisit(id, window, onAcknowledged);
            return true;
        }

        private static bool IsOpen(Transform window) =>
            window != null && window.gameObject.activeInHierarchy;

        private static bool HasRead(MenuTutorialId id) => PlayerPrefs.GetInt(SeenPrefix + id) == 1;

        private void PushVisit(MenuTutorialId id, Transform window, Action onAcknowledged)
        {
            if (visits.Count > 0)
            {
                var latest = visits[visits.Count - 1];
                if (latest.id == id && latest.window == window) return;
            }

            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != acknowledgeButton.gameObject)
                previousSelection = events.currentSelectedGameObject;

            // A shared panel may be opened in a different mode while already visible.
            for (int i = visits.Count - 1; i >= 0; i--)
                if (visits[i].id == id || visits[i].window == window)
                    visits.RemoveAt(i);

            visits.Add((id, window, onAcknowledged));
            ShowLatestVisit();
        }

        private void LateUpdate()
        {
            if (visits.Count > 0 && !IsOpen(visits[visits.Count - 1].window))
                ShowLatestVisit();
        }

        private void ShowLatestVisit()
        {
            while (visits.Count > 0)
            {
                var visit = visits[visits.Count - 1];
                if (!IsOpen(visit.window) || HasRead(visit.id))
                {
                    visits.RemoveAt(visits.Count - 1);
                    continue;
                }

                var copy = MenuTutorialContent.Get(visit.id);
                titleText.text = copy.title;
                // The scroll body expands to its preferred height; do not shrink instructions to fit.
                bodyText.fontSize = 42f;
                bodyText.text = copy.body;
                gameObject.SetActive(true);
                SetFieldPaused(visit.id == MenuTutorialId.FirstField);
                Canvas.ForceUpdateCanvases();
                bodyScroll.StopMovement();
                bodyScroll.verticalNormalizedPosition = 1f;
                acknowledgeButton.Select();
                return;
            }

            gameObject.SetActive(false);
        }

        private void SetFieldPaused(bool pause)
        {
            if (pause && fieldTimeScaleBeforePause == 0f && Time.timeScale > 0f)
            {
                fieldTimeScaleBeforePause = Time.timeScale;
                Time.timeScale = 0f;
            }
            else if (!pause && fieldTimeScaleBeforePause > 0f)
            {
                if (Time.timeScale == 0f) Time.timeScale = fieldTimeScaleBeforePause;
                fieldTimeScaleBeforePause = 0f;
            }
        }

        private void Acknowledge()
        {
            if (visits.Count == 0) return;
            int last = visits.Count - 1;
            var visit = visits[last];
            visits.RemoveAt(last);

            bool acknowledged = IsOpen(visit.window);
            if (acknowledged)
            {
                try
                {
                    PlayerPrefs.SetInt(SeenPrefix + visit.id, 1);
                    PlayerPrefs.Save();
                }
                catch (PlayerPrefsException exception)
                {
                    Debug.LogWarning("[MenuTutorial] 既読状態の保存に失敗しました。 " + exception.Message, this);
                }
            }

            ShowLatestVisit();
            if (acknowledged) visit.onAcknowledged?.Invoke();
        }

        private void OnDisable()
        {
            SetFieldPaused(false);
            visits.Clear();
            var events = EventSystem.current;
            if (events != null && (events.currentSelectedGameObject == null ||
                events.currentSelectedGameObject == acknowledgeButton.gameObject))
            {
                events.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
                    ? previousSelection
                    : null);
            }
            previousSelection = null;
        }
    }
}
