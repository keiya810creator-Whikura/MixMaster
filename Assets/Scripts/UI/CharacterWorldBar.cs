using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using MixMaster.Combat;
using MixMaster.Core;
using MixMaster.Monsters;

namespace MixMaster.UI
{
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public sealed class CharacterWorldBar : MonoBehaviour
    {
        [Header("UI")]
        [SerializeField] private Slider hpSlider;
        [SerializeField] private Slider attackSlider;
        [SerializeField] private TMP_Text levelLabel;

        [Header("Follow")]
        [SerializeField] private Vector3 defaultWorldOffset = new Vector3(0f, 1.1f, 0f);

        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;
        private Camera worldCamera;
        private Transform targetTransform;
        private Vector3 worldOffset;

        private PartyMemberCombat partyTarget;
        private EnemyHealth enemyTarget;
        private MonsterRuntimeSetup enemySetup;
        private Button giantChallengeButton;
        private PlayerAutoAttack challengePlayer;
        private int displayedEnemyLevel = -1;
        private Action<CharacterWorldBar> releaseCallback;
        [Header("Skill name (edit the prefab child for layout)")]
        [SerializeField] private TMP_Text skillNameLabel;
        private Color skillNameColor = Color.white;
        private float skillNameRemaining;
        private const float SkillNameDuration = 1.4f;

        public Component Owner => partyTarget != null ? (Component)partyTarget : enemyTarget;
        public bool IsBound => targetTransform != null;

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            canvasGroup = GetComponent<CanvasGroup>();

            if (canvasGroup == null)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            if (levelLabel == null)
            {
                Transform child = transform.Find("HPSlider/LevelLabel");
                if (child != null) levelLabel = child.GetComponent<TMP_Text>();
            }
            if (levelLabel != null) levelLabel.gameObject.SetActive(false);

            if (skillNameLabel == null)
            {
                Transform child = transform.Find("SkillName");
                if (child != null) skillNameLabel = child.GetComponent<TMP_Text>();
            }
            if (skillNameLabel != null) skillNameColor = skillNameLabel.color;
            ClearSkillName();

            ConfigureSlider(hpSlider);
            ConfigureSlider(attackSlider);
        }

        private void LateUpdate()
        {
            UpdateSkillName();
            if (targetTransform == null)
            {
                RequestRelease();
                return;
            }

            if (worldCamera == null)
                worldCamera = Camera.main;

            if (worldCamera == null)
                return;

            Vector3 offset = enemyTarget != null && enemyTarget.IsFieldGiant
                ? worldOffset * GiantFieldRules.SizeMultiplier : worldOffset;
            Vector3 worldPosition = targetTransform.position + offset;
            Vector3 screenPosition = worldCamera.WorldToScreenPoint(worldPosition);

            bool targetWantsBar =
                partyTarget != null ||
                (enemyTarget != null && enemyTarget.IsAlive);

            bool visible = screenPosition.z > 0f && targetWantsBar;

            if (canvasGroup != null)
                canvasGroup.alpha = visible ? 1f : 0f;

            ShowGiantChallenge(visible && CanOfferGiantChallenge());
            if (!visible)
                return;

            rectTransform.position = screenPosition;

            if (partyTarget != null && attackSlider != null)
                attackSlider.SetValueWithoutNotify(partyTarget.AttackGauge);
        }

        public void BindParty(
            PartyMemberCombat target,
            Camera camera,
            Vector3 offset,
            Action<CharacterWorldBar> onRelease)
        {
            Unbind();

            partyTarget = target;
            targetTransform = target != null ? target.transform : null;
            worldCamera = camera;
            worldOffset = offset == Vector3.zero ? defaultWorldOffset : offset;
            releaseCallback = onRelease;

            if (hpSlider != null)
                hpSlider.gameObject.SetActive(true);

            if (attackSlider != null)
                attackSlider.gameObject.SetActive(true);

            if (partyTarget != null)
            {
                partyTarget.HpChanged += HandlePartyHpChanged;
                partyTarget.Died += HandlePartyDied;
                RefreshPartyHp();
            }

            gameObject.SetActive(true);
        }

        public void BindEnemy(
            EnemyHealth target,
            Camera camera,
            Vector3 offset,
            Action<CharacterWorldBar> onRelease)
        {
            Unbind();

            enemyTarget = target;
            enemySetup = target != null ? target.GetComponent<MonsterRuntimeSetup>() : null;
            targetTransform = target != null ? target.transform : null;
            worldCamera = camera;
            worldOffset = offset == Vector3.zero ? defaultWorldOffset : offset;
            releaseCallback = onRelease;

            if (hpSlider != null)
                hpSlider.gameObject.SetActive(true);

            if (attackSlider != null)
                attackSlider.gameObject.SetActive(false);

            if (enemyTarget != null)
            {
                enemyTarget.HpChanged += HandleEnemyHpChanged;
                enemyTarget.Died += HandleEnemyDied;
                RefreshEnemyHp();
            }

            gameObject.SetActive(true);
        }

        public void Unbind()
        {
            ClearSkillName();
            ShowGiantChallenge(false);
            challengePlayer = null;
            if (partyTarget != null)
            {
                partyTarget.HpChanged -= HandlePartyHpChanged;
                partyTarget.Died -= HandlePartyDied;
            }

            if (enemyTarget != null)
            {
                enemyTarget.HpChanged -= HandleEnemyHpChanged;
                enemyTarget.Died -= HandleEnemyDied;
            }

            partyTarget = null;
            enemyTarget = null;
            enemySetup = null;
            displayedEnemyLevel = -1;
            if (levelLabel != null) levelLabel.gameObject.SetActive(false);
            targetTransform = null;
            worldCamera = null;
            releaseCallback = null;

            if (canvasGroup != null)
                canvasGroup.alpha = 1f;
        }

        private bool CanOfferGiantChallenge()
        {
            if (enemyTarget == null || !enemyTarget.IsFieldGiant ||
                enemyTarget.CanBePartyTarget || !enemyTarget.IsAlive ||
                Time.timeScale <= 0f || (MapBuildingUIRouter.Instance?.IsOpen ?? false))
                return false;

            if (challengePlayer == null)
                challengePlayer = FindFirstObjectByType<PlayerAutoAttack>();
            return challengePlayer != null && challengePlayer.IsAlive &&
                challengePlayer.gameObject.scene == enemyTarget.gameObject.scene &&
                ((Vector2)(challengePlayer.transform.position - enemyTarget.transform.position)).sqrMagnitude
                    <= GiantFieldRules.ChallengeDistance * GiantFieldRules.ChallengeDistance;
        }

        private void ShowGiantChallenge(bool visible)
        {
            if (visible && giantChallengeButton == null)
            {
                // Some world-bar canvases were authored for display only.
                var canvas = GetComponentInParent<Canvas>();
                if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
                    canvas.gameObject.AddComponent<GraphicRaycaster>();
                // This bar is normally read-only; only the new button should catch taps.
                foreach (var graphic in GetComponentsInChildren<Graphic>(true))
                    graphic.raycastTarget = false;
                giantChallengeButton = InventoryUiFactory.Button(transform, "GiantChallenge", "挑む",
                    new Vector2(0f, 52f), new Vector2(132f, 54f));
                var buttonRect = (RectTransform)giantChallengeButton.transform;
                buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(.5f, 1f);
                buttonRect.pivot = new Vector2(.5f, 0f);
                buttonRect.anchoredPosition = new Vector2(0f, 10f);
                giantChallengeButton.image.color = new Color(.48f, .29f, .10f, .96f);
                TMP_Text label = giantChallengeButton.GetComponentInChildren<TMP_Text>(true);
                if (label != null && levelLabel?.font != null) label.font = levelLabel.font;
                giantChallengeButton.onClick.AddListener(() =>
                {
                    if (!CanOfferGiantChallenge()) return;
                    enemyTarget.AcceptGiantChallenge();
                    ShowGiantChallenge(false);
                });
            }
            if (giantChallengeButton != null)
                giantChallengeButton.gameObject.SetActive(visible);
            if (canvasGroup != null)
            {
                canvasGroup.interactable = visible;
                canvasGroup.blocksRaycasts = visible;
            }
        }

        private void HandlePartyHpChanged(long current, long max)
        {
            SetHp(current, max);
        }

        private void HandlePartyDied()
        {
            ClearSkillName();
            SetHp(0L, 1L);
        }

        private void HandleEnemyHpChanged(long current, long max)
        {
            SetHp(current, max);
            RefreshEnemyLevel();
        }

        private void HandleEnemyDied(EnemyHealth enemy)
        {
            SetHp(0L, Math.Max(1L, enemy != null ? enemy.MaxHp : 1L));
            RequestRelease();
        }

        private void RefreshPartyHp()
        {
            if (partyTarget == null)
                return;

            SetHp(partyTarget.CurrentHp, Math.Max(1L, partyTarget.Stats.maxHp));

            if (attackSlider != null)
                attackSlider.SetValueWithoutNotify(partyTarget.AttackGauge);
        }

        private void RefreshEnemyHp()
        {
            if (enemyTarget == null)
                return;

            SetHp(enemyTarget.CurrentHp, Math.Max(1L, enemyTarget.MaxHp));
            RefreshEnemyLevel();
        }

        private void RefreshEnemyLevel()
        {
            if (enemyTarget == null || levelLabel == null) return;
            // EnemyHealth registers before a spawner may add/initialize the
            // runtime setup. SetStats raises HpChanged after that initialization.
            if (enemySetup == null)
                enemySetup = enemyTarget.GetComponent<MonsterRuntimeSetup>();
            int level = enemySetup != null ? Mathf.Max(1, enemySetup.Level) : 1;
            if (displayedEnemyLevel != level)
            {
                displayedEnemyLevel = level;
                levelLabel.text = "Lv." + level;
            }
            levelLabel.gameObject.SetActive(true);
        }

        private void SetHp(long current, long max)
        {
            if (hpSlider == null)
                return;

            double normalized = max <= 0L ? 0d : (double)current / max;
            hpSlider.SetValueWithoutNotify(Mathf.Clamp01((float)normalized));
        }

        private void RequestRelease()
        {
            Action<CharacterWorldBar> callback = releaseCallback;

            if (callback != null)
                callback(this);
        }

        public void ShowSkillName(string skillName)
        {
            if (!IsBound || string.IsNullOrWhiteSpace(skillName)) return;
            if (skillNameLabel == null) return;
            skillNameLabel.text = skillName;
            skillNameLabel.color = skillNameColor;
            skillNameLabel.gameObject.SetActive(true);
            skillNameRemaining = SkillNameDuration;
        }

        private void UpdateSkillName()
        {
            if (skillNameRemaining <= 0f) return;
            skillNameRemaining = Mathf.Max(0f, skillNameRemaining - Time.deltaTime);
            if (skillNameLabel == null) return;
            if (skillNameRemaining <= 0f) { ClearSkillName(); return; }
            var color = skillNameColor;
            color.a *= Mathf.Clamp01(skillNameRemaining / .3f);
            skillNameLabel.color = color;
        }

        private void ClearSkillName()
        {
            skillNameRemaining = 0f;
            if (skillNameLabel != null) skillNameLabel.gameObject.SetActive(false);
        }

        private static void ConfigureSlider(Slider slider)
        {
            if (slider == null)
                return;

            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.interactable = false;
        }
    }
}



