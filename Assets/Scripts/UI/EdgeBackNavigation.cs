using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>Opt-in back navigation for dismissible game UI. Reuses the
    /// currently visible Back/Close/Cancel button, never a generic SetActive,
    /// so existing save, movement-lock and modal callbacks still run.</summary>
    internal sealed class EdgeBackNavigation : MonoBehaviour
    {
        private sealed class Binding
        {
            internal Button Button;
            internal Transform Scope;
            internal int Priority;
            internal Func<bool> Allowed;
        }

        private static readonly List<Binding> bindings = new List<Binding>();
        private readonly List<RaycastResult> hits = new List<RaycastResult>(32);
        private Binding captured;
        private PointerEventData pointer;
        private EventSystem pointerSystem;
        private TouchControl touch;
        private int touchId;
        private bool mouse, tracking, directionLocked;
        private Vector2 origin;
        private int width, height;
        private float started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBindings() => bindings.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (!Application.isMobilePlatform && !Application.isEditor) return;
            var go = new GameObject("EdgeBackNavigation");
            DontDestroyOnLoad(go);
            go.AddComponent<EdgeBackNavigation>();
        }

        // Bind actual safe buttons only. Priority resolves multiple available
        // actions within one screen (Cancel > Back > Close). It cannot put a
        // button from a background screen ahead of a separate front panel.
        internal static Button Bind(Button button, Transform scope, int priority = 0, Func<bool> allowed = null)
        {
            if (button == null || scope == null || (!Application.isMobilePlatform && !Application.isEditor)) return button;
            Prune();
            foreach (var entry in bindings)
                if (entry.Button == button)
                {
                    entry.Scope = scope; entry.Priority = priority; entry.Allowed = allowed;
                    return button;
                }
            bindings.Add(new Binding { Button = button, Scope = scope, Priority = priority, Allowed = allowed });
            return button;
        }

        private void OnEnable() => SceneManager.sceneUnloaded += OnSceneUnloaded;
        private void OnDisable() { SceneManager.sceneUnloaded -= OnSceneUnloaded; ResetGesture(); }
        private void OnSceneUnloaded(Scene scene) { ResetGesture(); Prune(); }
        private static void Prune()
        {
            for (int i = bindings.Count - 1; i >= 0; i--)
                if (bindings[i].Button == null || bindings[i].Scope == null) bindings.RemoveAt(i);
        }

        private void LateUpdate()
        {
            if (tracking)
            {
                if (Screen.width != width || Screen.height != height || Time.unscaledTime - started > 1.25f ||
                    TextInputFocused()) { ResetGesture(); return; }
                if (mouse)
                {
                    var device = Mouse.current;
                    if (device == null || LiveTouches() != 0) { ResetGesture(); return; }
                    if (device.leftButton.wasReleasedThisFrame)
                        Finish(device.position.ReadValue());
                    else if (device.leftButton.isPressed) Move(device.position.ReadValue());
                    else ResetGesture();
                }
                else
                {
                    if (touch == null || Touchscreen.current == null || LiveTouches() > 1 ||
                        touch.touchId.ReadValue() != touchId)
                    { ResetGesture(); return; }
                    // Another finger invalidates the gesture even when the
                    // original finger ends in the same input update.
                    foreach (var other in Touchscreen.current.touches)
                        if (other != touch && other.press.wasPressedThisFrame)
                        { ResetGesture(); return; }
                    if (touch.press.wasReleasedThisFrame)
                    {
                        if (touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled)
                            ResetGesture();
                        else Finish(touch.position.ReadValue());
                    }
                    else if (touch.press.isPressed) Move(touch.position.ReadValue());
                    else ResetGesture();
                }
                return;
            }

            // No panel or scene lookup while idle. Raycasts occur only on a
            // fresh left-edge gesture or its release.
            var screen = Touchscreen.current;
            if (screen != null && LiveTouches() == 1)
            {
                foreach (var candidate in screen.touches)
                    if (candidate.press.wasPressedThisFrame &&
                        TryStart(candidate.position.ReadValue()))
                    {
                        touch = candidate; touchId = candidate.touchId.ReadValue();
                        return;
                    }
            }
#if UNITY_EDITOR
            if (LiveTouches() == 0 && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame &&
                TryStart(Mouse.current.position.ReadValue())) mouse = true;
#endif
        }

        private static int LiveTouches()
        {
            var device = Touchscreen.current;
            if (device == null) return 0;
            int count = 0;
            foreach (var item in device.touches) if (item.press.isPressed) count++;
            return count;
        }

        private static bool TextInputFocused()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            var tmp = selected.GetComponentInParent<TMP_InputField>();
            var legacy = selected.GetComponentInParent<InputField>();
            return (tmp != null && tmp.isFocused) || (legacy != null && legacy.isFocused);
        }

        private bool TryStart(Vector2 point)
        {
            width = Screen.width; height = Screen.height;
            if (width <= 0 || height <= 0 || point.x < 0f || point.x > width * .045f ||
                point.y < height * .055f || point.y > height * .955f ||
                EventSystem.current == null || TextInputFocused()) return false;
            Binding target = FindFront(out RaycastResult rank);
            if (target == null || !Allowed(target) || !SafeOrigin(point, target, rank)) return false;
            captured = target; origin = point; started = Time.unscaledTime;
            directionLocked = false; tracking = true; mouse = false;
            return true;
        }

        private void Move(Vector2 point)
        {
            Vector2 delta = point - origin;
            // A vertical scroll or a leftward drag is not a back swipe.
            if (!directionLocked)
            {
                if (delta.x < -width * .025f ||
                    (Mathf.Abs(delta.y) > width * .045f && Mathf.Abs(delta.y) > delta.x))
                { ResetGesture(); return; }
                if (delta.x > width * .045f && delta.x > Mathf.Abs(delta.y) * 1.35f)
                    directionLocked = true;
            }
            if (Mathf.Abs(delta.y) > width * .18f || delta.x < -width * .025f) ResetGesture();
        }

        private void Finish(Vector2 point)
        {
            Vector2 delta = point - origin;
            Binding original = captured;
            float elapsed = Time.unscaledTime - started;
            ResetGesture(); // always consume at most one back action
            if (elapsed < .04f || elapsed > 1.25f || delta.x < width * .16f ||
                delta.x < Mathf.Abs(delta.y) * 1.6f || Mathf.Abs(delta.y) > width * .18f) return;
            // The original screen must still be the front screen. Never close
            // a different screen opened while the finger was down.
            if (original == null || !Allowed(original) || FindFront(out _) != original) return;
            original.Button.onClick.Invoke();
        }

        private void ResetGesture()
        {
            captured = null; touch = null; mouse = tracking = directionLocked = false;
        }
        private void OnApplicationFocus(bool focused) { if (!focused) ResetGesture(); }
        private void OnApplicationPause(bool paused) { if (paused) ResetGesture(); }

        private static bool Allowed(Binding entry) =>
            entry != null && entry.Button != null && entry.Button.isActiveAndEnabled &&
            entry.Button.IsInteractable() && (entry.Allowed == null || entry.Allowed());

        private bool Raycast(Vector2 position, out RaycastResult top)
        {
            top = default;
            var system = EventSystem.current;
            if (system == null) return false;
            if (pointer == null || pointerSystem != system)
            { pointer = new PointerEventData(system); pointerSystem = system; }
            pointer.Reset(); pointer.position = position;
            hits.Clear(); system.RaycastAll(pointer, hits);
            foreach (var hit in hits)
            {
                if (!(hit.module is GraphicRaycaster) || hit.gameObject == null) continue;
                top = hit; return true;
            }
            return false;
        }

        private Binding FindFront(out RaycastResult bestHit)
        {
            bestHit = default;
            Binding best = null;
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                Binding entry = bindings[i];
                Button button = entry.Button;
                if (button == null || entry.Scope == null)
                { bindings.RemoveAt(i); continue; }
                if (!button.isActiveAndEnabled || !entry.Scope.gameObject.activeInHierarchy ||
                    button.targetGraphic == null) continue;
                var canvas = button.GetComponentInParent<Canvas>();
                if (canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace) continue;
                var root = canvas.rootCanvas;
                Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                RectTransform rect = button.targetGraphic.rectTransform;
                Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
                if (center.x < 0 || center.x > Screen.width || center.y < 0 || center.y > Screen.height ||
                    !Raycast(center, out RaycastResult hit) ||
                    !hit.gameObject.transform.IsChildOf(button.transform)) continue;
                // A disabled front action remains a blocker; do not fall
                // through to some older screen or a destructive close.
                if (best == null || Prefer(entry, hit, best, bestHit))
                { best = entry; bestHit = hit; }
            }
            // A visible unrelated overlay in front of the candidate blocks it,
            // even if the overlay has no registered navigation action.
            if (best != null && Raycast(new Vector2(Screen.width * .5f, Screen.height * .5f), out var mid) &&
                !mid.gameObject.transform.IsChildOf(best.Scope) && Ahead(mid, bestHit))
                return null;
            return best;
        }

        private static bool Prefer(Binding a, RaycastResult ah, Binding b, RaycastResult bh)
        {
            if (a.Scope == b.Scope && a.Priority != b.Priority) return a.Priority > b.Priority;
            return Ahead(ah, bh);
        }

        private static bool Ahead(RaycastResult a, RaycastResult b)
        {
            if (a.module != b.module)
            {
                int c = a.module.sortOrderPriority.CompareTo(b.module.sortOrderPriority);
                if (c != 0) return c > 0;
                c = a.module.renderOrderPriority.CompareTo(b.module.renderOrderPriority);
                if (c != 0) return c > 0;
            }
            int layer = SortingLayer.GetLayerValueFromID(a.sortingLayer).CompareTo(SortingLayer.GetLayerValueFromID(b.sortingLayer));
            if (layer != 0) return layer > 0;
            if (a.sortingOrder != b.sortingOrder) return a.sortingOrder > b.sortingOrder;
            if (a.module == b.module && a.depth != b.depth) return a.depth > b.depth;
            // Within a shared canvas hierarchy the later sibling renders in front.
            Transform x = a.gameObject.transform, y = b.gameObject.transform;
            for (Transform px = x; px != null; px = px.parent)
                for (Transform py = y; py != null; py = py.parent)
                    if (px.parent == py.parent && px != py)
                        return px.GetSiblingIndex() > py.GetSiblingIndex();
            return false;
        }

        private bool SafeOrigin(Vector2 point, Binding target, RaycastResult rank)
        {
            if (!Raycast(point, out var hit)) return true;
            Transform node = hit.gameObject.transform;
            // Never steal a gesture from buttons, sliders, text input, a
            // joystick, or horizontal scrolling. A sheet's dim backdrop is a
            // safe exception; its existing close action is idempotent.
            var selectable = node.GetComponentInParent<Selectable>();
            if (selectable != null &&
                !(selectable is Button && selectable.name == "DimmedBackground" &&
                  selectable.transform.IsChildOf(target.Scope))) return false;
            var scroll = node.GetComponentInParent<ScrollRect>();
            if (scroll != null && scroll.horizontal) return false;
            if (node.GetComponentInParent<FloatingJoystick>() != null) return false;
            if (!node.IsChildOf(target.Scope) && Ahead(hit, rank)) return false;
            return true;
        }
    }
}
