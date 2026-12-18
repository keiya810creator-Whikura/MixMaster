using UnityEngine;

namespace MixMaster.Monsters
{
    [DisallowMultipleComponent]
    internal sealed class GiantFieldAura : MonoBehaviour
    {
        private static Sprite auraSprite;
        private SpriteRenderer aura;
        private float size;

        internal void Initialize(SpriteRenderer monster)
        {
            var child = new GameObject("GiantAura", typeof(SpriteRenderer));
            child.transform.SetParent(transform, false);
            aura = child.GetComponent<SpriteRenderer>();
            aura.sprite = GetSprite();
            if (monster != null)
            {
                aura.sortingLayerID = monster.sortingLayerID;
                aura.sortingOrder = monster.sortingOrder - 1;
                child.transform.position = monster.bounds.center;
                // Use the actual sprite bounds, taking the giant root scale out again.
                float scale = Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x));
                size = Mathf.Max(.8f, monster.bounds.size.x * 1.7f / scale,
                    monster.bounds.size.y * 1.7f / scale);
            }
            else
            {
                size = 1.25f;
            }
            Update();
        }

        private void Update()
        {
            if (aura == null) return;
            float pulse = .5f + .5f * Mathf.Sin(Time.time * 3.1f);
            aura.transform.localScale = Vector3.one * (size * (.94f + .13f * pulse));
            aura.color = new Color(1f, .79f + .15f * pulse, .34f + .30f * pulse, .73f + .24f * pulse);
        }

        private static Sprite GetSprite()
        {
            if (auraSprite != null) return auraSprite;
            const int side = 96;
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, false)
            {
                name = "Giant monster aura",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    float dx = (x + .5f - side * .5f) / (side * .5f);
                    float dy = (y + .5f - side * .5f) / (side * .5f);
                    float angle = Mathf.Atan2(dy, dx);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    float radiance = Mathf.Clamp01(1f - Mathf.Abs(distance - .66f) / .27f);
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(distance - .70f - .035f * Mathf.Cos(angle * 13f)) / .08f);
                    float light = Mathf.Clamp01(radiance * radiance * .42f + edge * .70f);
                    pixels[y * side + x] = new Color32(255, 245, (byte)(118 + 118 * edge), (byte)(255 * light));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            auraSprite = Sprite.Create(texture, new Rect(0, 0, side, side), new Vector2(.5f, .5f), side);
            auraSprite.hideFlags = HideFlags.HideAndDontSave;
            return auraSprite;
        }
    }
}
