using UnityEngine;

namespace MixMaster.World
{
    /// <summary>One shared handmade pixel-art egg sprite; no texture per egg or animation allocation.</summary>
    internal static class FieldEggVisual
    {
        private static Sprite sprite;

        internal static Sprite GetSprite()
        {
            if (sprite != null) return sprite;
            const int w = 32, h = 38;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.name = "FieldMonsterEggTexture";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[w * h];
            var outline = new Color32(61, 77, 85, 255);
            var shade = new Color32(177, 210, 200, 255);
            var ivory = new Color32(246, 236, 182, 255);
            var shine = new Color32(255, 251, 222, 255);
            var jade = new Color32(94, 172, 151, 255);
            var jadeLight = new Color32(147, 209, 174, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Broader lower shell, narrow rounded top.
                    float ny = (y - 18f) / 16.5f;
                    float rx = 13f - 3f * Mathf.Clamp01(ny);
                    float nx = (x - 15.5f) / rx;
                    float d = nx * nx + ny * ny;
                    if (d > 1f) continue;
                    var color = d > .80f ? outline : nx > .37f || ny < -.52f ? shade : ivory;
                    if (d <= .8f)
                    {
                        bool spot = (x-11)*(x-11) + (y-13)*(y-13) <= 20 ||
                                    (x-21)*(x-21) + (y-21)*(y-21) <= 12 ||
                                    (x-15)*(x-15) + (y-26)*(y-26) <= 6;
                        if (spot) color = nx < 0f ? jadeLight : jade;
                        if ((x-10)*(x-10) + (y-24)*(y-24) <= 5) color = shine;
                    }
                    pixels[y*w+x] = color;
                }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 38f);
            sprite.name = "FieldMonsterEggSprite";
            return sprite;
        }
    }
}
