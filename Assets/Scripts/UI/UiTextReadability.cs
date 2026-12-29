using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// Give small screen-space labels room to become larger without scaling their
    /// entire panel. Fixed-size containers keep their original size as a fallback.
    /// Newly instantiated and pooled UI is handled lazily; no per-frame scene scan,
    /// no forced canvas or mesh rebuild, and no permanent references to dead rows.
    /// </summary>
    internal static class UiTextReadability
    {
        internal const float PreferredSize = 30f;
        internal const float SmallestEligibleSize = 16f;
        private const int MaxLabelsPerFrame = 24;

        private static readonly Queue<TextMeshProUGUI> pending = new Queue<TextMeshProUGUI>();
        private static readonly HashSet<TextMeshProUGUI> queued = new HashSet<TextMeshProUGUI>();
        private static ConditionalWeakTable<TextMeshProUGUI, object> excluded =
            new ConditionalWeakTable<TextMeshProUGUI, object>();
        private static readonly object Excluded = new object();
        private static int lastFrame = -1;
        private static int processedThisFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            Canvas.preWillRenderCanvases -= ApplyPending;
            pending.Clear();
            queued.Clear();
            excluded = new ConditionalWeakTable<TextMeshProUGUI, object>();
            lastFrame = -1;
            processedThisFrame = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            Canvas.preWillRenderCanvases += ApplyPending;
        }

        // Absolute rather than multiplicative: cloning a widened row or receiving
        // many text-change notifications cannot make the font grow indefinitely.
        internal static bool TryGetTarget(float authoredSize, out float target)
        {
            target = authoredSize;
            if (!(authoredSize >= SmallestEligibleSize && authoredSize < PreferredSize))
                return false;

            target = PreferredSize;
            return true;
        }

        private static float AuthoredSize(TextMeshProUGUI text) =>
            text.enableAutoSizing ? text.fontSizeMax : text.fontSize;

        private static void OnTextChanged(Object changed)
        {
            if (!Application.isPlaying || !(changed is TextMeshProUGUI text) || text == null ||
                InventoryTextStyle.IsFixed(text) ||
                !TryGetTarget(AuthoredSize(text), out _) ||
                excluded.TryGetValue(text, out _) || !queued.Add(text))
                return;

            // TMP raises this event during mesh generation. Never alter layout
            // from the event itself, only during a later pre-render pass.
            pending.Enqueue(text);
        }

        private static void ApplyPending()
        {
            if (!Application.isPlaying || pending.Count == 0 ||
                CanvasUpdateRegistry.IsRebuildingGraphics() || CanvasUpdateRegistry.IsRebuildingLayout())
                return;

            if (lastFrame != Time.frameCount)
            {
                lastFrame = Time.frameCount;
                processedThisFrame = 0;
            }

            while (pending.Count > 0 && processedThisFrame < MaxLabelsPerFrame)
            {
                var text = pending.Dequeue();
                queued.Remove(text);
                processedThisFrame++;
                if (text == null || !text.isActiveAndEnabled || InventoryTextStyle.IsFixed(text) ||
                    !TryGetTarget(AuthoredSize(text), out float target))
                    continue;

                Canvas canvas = text.canvas;
                if (canvas == null) continue;
                if (canvas.rootCanvas.renderMode == RenderMode.WorldSpace ||
                    text.GetComponentInParent<CharacterWorldBar>(true) != null ||
                    text.GetComponentInParent<MaterialDropLogUI>(true) != null ||
                    text.GetComponentInParent<MonsterObtainLogUI>(true) != null ||
                    text.GetComponentInParent<TMP_InputField>(true) != null)
                {
                    excluded.GetValue(text, _ => Excluded);
                    continue;
                }

                if (text.enableAutoSizing)
                {
                    // Preserve the original minimum and overflow/wrap rules.
                    // TMP is free to fit the original size in a dense control.
                    text.fontSizeMax = target;
                    continue;
                }

                // For non-autosized labels, only convert genuinely bounded
                // controls. Scroll bodies and content-driven layouts have their
                // typography adjusted explicitly by their screen instead.
                RectTransform rect = text.rectTransform;
                var scroll = text.GetComponentInParent<ScrollRect>(true);
                if (rect.rect.width <= 0f || rect.rect.height <= 0f)
                    continue;
                if (text.GetComponent<ContentSizeFitter>() != null ||
                    (rect.parent != null && rect.parent.GetComponent<LayoutGroup>() != null) ||
                    (scroll != null && scroll.content == rect))
                {
                    excluded.GetValue(text, _ => Excluded);
                    continue;
                }

                text.fontSizeMin = text.fontSize;
                text.fontSizeMax = target;
                text.enableAutoSizing = true;
            }
        }
    }
}
