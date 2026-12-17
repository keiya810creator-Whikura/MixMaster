using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MixMaster.UI
{
    /// <summary>
    /// The icon has its own tap action; the remainder of the row keeps its normal click.
    /// The overlaid selection sprite is decorative, not a separate raycast target.
    /// </summary>
    public sealed class BulkSelectionIcon : Button
    {
        private const string TapName = "BulkSelectionIconTap";
        private const string MarkName = "BulkSelectionCheck";
        private static Sprite checkSprite;
        private GameObject row;

        public static void Bind(GameObject rowRoot, Image icon, bool selected, Action onClick)
        {
            if (icon == null || rowRoot == null)
                return;

            var existing = icon.transform.Find(TapName);
            var tap = existing != null ? existing.GetComponent<BulkSelectionIcon>() : null;
            if (tap == null)
            {
                var child = new GameObject(TapName, typeof(RectTransform),
                    typeof(Image), typeof(BulkSelectionIcon));
                child.transform.SetParent(icon.transform, false);
                child.layer = icon.gameObject.layer;
                InventoryUiFactory.Stretch((RectTransform)child.transform);
                var graphic = child.GetComponent<Image>();
                graphic.color = Color.clear;
                graphic.canvasRenderer.cullTransparentMesh = false;
                graphic.raycastTarget = true;
                tap = child.GetComponent<BulkSelectionIcon>();
                tap.targetGraphic = graphic;
                tap.transition = Transition.None;
                tap.navigation = new Navigation { mode = Navigation.Mode.None };
            }

            tap.row = rowRoot;
            tap.onClick.RemoveAllListeners();
            if (onClick != null)
                tap.onClick.AddListener(() => onClick());
            tap.gameObject.SetActive(onClick != null);
            SetSelected(icon, selected);
        }

        public static void SetSelected(Image icon, bool selected)
        {
            if (icon == null)
                return;

            var existing = icon.transform.Find(MarkName);
            if (existing == null && !selected)
                return;

            if (existing == null)
            {
                var child = new GameObject(MarkName, typeof(RectTransform), typeof(Image));
                child.transform.SetParent(icon.transform, false);
                child.layer = icon.gameObject.layer;
                var mark = child.GetComponent<Image>();
                var rect = mark.rectTransform;
                rect.anchorMin = new Vector2(.40f, .02f);
                rect.anchorMax = new Vector2(.98f, .60f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                mark.sprite = GetCheckSprite();
                mark.preserveAspect = true;
                mark.raycastTarget = false;
                existing = child.transform;
            }

            existing.gameObject.SetActive(selected);
        }

        // Keep the existing row's long press (farm registration), including
        // cancellation when a ScrollRect takes over the drag. Never forward click.
        public override void OnPointerDown(PointerEventData data)
        {
            base.OnPointerDown(data);
            if (row != null)
                ExecuteEvents.Execute(row, data, ExecuteEvents.pointerDownHandler);
        }

        public override void OnPointerUp(PointerEventData data)
        {
            base.OnPointerUp(data);
            if (row != null)
                ExecuteEvents.Execute(row, data, ExecuteEvents.pointerUpHandler);
        }

        private static Sprite GetCheckSprite()
        {
            if (checkSprite != null)
                return checkSprite;

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BulkSelectionCheck",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            var a = new Vector2(16, 31);
            var b = new Vector2(27, 21);
            var c = new Vector2(48, 45);
            Color border = new Color32(92, 243, 158, 255);
            Color fill = new Color32(17, 82, 56, 242);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(x + .5f, y + .5f);
                float distance = (point - new Vector2(32, 32)).magnitude;
                Color pixel = Color.Lerp(fill, border, Mathf.Clamp01(distance - 26f));
                pixel.a *= Mathf.Clamp01(30f - distance);
                float stroke = Mathf.Min(DistanceToSegment(point, a, b),
                    DistanceToSegment(point, b, c));
                pixels[y * size + x] = Color.Lerp(pixel, Color.white,
                    Mathf.Clamp01(4.8f - stroke));
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            checkSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
            checkSprite.name = texture.name;
            checkSprite.hideFlags = HideFlags.HideAndDontSave;
            return checkSprite;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / segment.sqrMagnitude);
            return (point - (start + t * segment)).magnitude;
        }
    }
}
