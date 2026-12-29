using UnityEngine;

namespace MixMaster.UI
{
    /// <summary>
    /// Original 48px pixel-art emerald field notebook, drawn once and shared
    /// by inventory, quick slots and other UI. Transparent, no per-frame work.
    /// </summary>
    public static class SelectionNotebookIcon
    {
        private const int Size = 48;
        private static Sprite cached;

        // Indexed artwork, top-to-bottom. Readable silhouette, gilded brass
        // corners, parchment page edges and an IV diamond + chart emblem.
        private static readonly string[] Artwork =
        {
            "................................................",
            "................................................",
            "...........................ooooooo..............",
            "...............oooooooooooooooooooo.....y.......",
            ".........oooooooooooooooooooooooodoo....y.......",
            "........oooooooooooooooooDDDDDDoooooo.yyYyy.....",
            ".......oooooooooDDDDDDDDDDggbbgDooooooo.y.......",
            "......oooodDDDbbbgggggggggggbYYYYDooodooy.......",
            ".....oooodddbyyyyggggGGGGhhhhhbbbyDooddoo.......",
            ".....oooddddbYbGGhhhhhhhhGGGGGGgbbyoodddoo......",
            ".....oodddddbYhhhGGGGGGGGGGGGGGGbbyooppddoo.....",
            ".....oodgdddbYGGGGGGGGGGGGGGGGGGbbbooPppdoo.....",
            ".....oodbbbbbYGGGGGGGGGGGGGGGGGGbbbooPPppoo.....",
            ".....obbbbbbbGGGGGGGGGGGGooooGGGdgDooPaaaoo.....",
            ".....obbbyydhGGGGGooooooobbbooGGdgDooaPppoo.....",
            ".....ooyydDdhGGoooobbbbbbYYYbooGdgDooPPppoo.....",
            ".....oodgdDdhGobbbbYYYYYYPPPPboGdgDooPPppoo.....",
            ".....oodgdDdhGobYYYPPbbPPPPPPboGdgDooPaaaoo.....",
            ".....oodgdDdhGobPPPPbYwbPPPPPboGdgDooaPppoo.....",
            ".....oodgdDdhGobPPPbYYYbbPPPPboGdgDooooopoo.....",
            ".....oodgdDdhGobPPPbbYbbPPPPPboGooooobboooo.....",
            ".....oodgdDdhGobPPPPbbbPPPPPPbooobbYYYYbooo.....",
            ".....oodgdDdhGobPPPPPbPPddPPPbobYYYGobbbooo.....",
            ".....oodgdDdhGobPPPPPPPPddPPPbobbbboobbbooo.....",
            ".....oodgdDdhGobPPPPPGGPddPPPbobbbbyyyyopoo.....",
            ".....oodgdDdhGobPPPPPGGPddPPPbobyyyooooaaoo.....",
            ".....oodgdDdhGobPPggPGGPddPPPbooooDooaPppoo.....",
            ".....oodgdDdhGobPPggPGGaaaaabboGdgDooPPppoo.....",
            ".....oodgdDdhGobPPaaaaaPPPPbbooGdgDooPPppoo.....",
            ".....oodgdDdhGobPPPPPPbbbbbbooGGdgDooPaaaoo.....",
            ".....oodgdDdhGobbbbbbboooooooGGGdgDooaPppoo.....",
            ".....oodgdDdhGoooooooooooGGGGGGGdgDooPPppoo.....",
            ".....oodbbbbhGGoooGGGGGGGGGGGGGbbbbooPPppoo.....",
            ".....obbbbbbhGGGGGGGGGGGGGGGGGbbbbyooPaaaoo.....",
            ".....obbbyydhbGGGGGGGGGGGGdddbbbbybooaPppoo.....",
            ".....ooyydDdbbGGGGddddddddgggbbbybbooPpppoo.....",
            ".....oodgdDdbybdddgggggggggggbbbbbooopppdoo.....",
            ".....oodgdDdbybbbbggggggggggbbYYYooopppddoo.....",
            ".....oodgdddbybYYYggggggggDDbbbbooopppddooo.....",
            ".....oodddddbYYbgDDDDDDDDDDDooooooaaaddooo......",
            ".....ooodddDbDDDDDDDDoooorrrooooodddddooo.......",
            "......ooodDDDDooooooooorrrrroddddddddooo........",
            ".......ooooooooooooooddrRrrrddooooooooosss......",
            "........oooooodddoooooorRrrroooooooooossss......",
            ".........oooooooooooooorRorrooossssssss.........",
            "..........oooooooo.....r...r..sssssss...........",
            "................................................",
            "................................................",
        };

        public static Sprite GetSprite()
        {
            if (cached != null) return cached;
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    pixels[(Size - 1 - y) * Size + x] = Palette(Artwork[y][x]);

            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "SelectionNotebookIcon_Texture",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true); // No CPU-readable copy or mipmaps.

            cached = Sprite.Create(texture, new Rect(0f, 0f, Size, Size),
                new Vector2(.5f, .5f), Size, 0, SpriteMeshType.FullRect);
            cached.name = "SelectionNotebookIcon";
            cached.hideFlags = HideFlags.DontSave;
            return cached;
        }

        private static Color32 Palette(char c)
        {
            switch (c)
            {
                case 's': return new Color32(23, 28, 27, 85);
                case 'o': return new Color32(30, 32, 30, 255);
                case 'd': return new Color32(35, 66, 49, 255);
                case 'D': return new Color32(39, 91, 62, 255);
                case 'g': return new Color32(52, 118, 75, 255);
                case 'G': return new Color32(76, 147, 89, 255);
                case 'h': return new Color32(110, 181, 117, 255);
                case 'p': return new Color32(196, 174, 129, 255);
                case 'P': return new Color32(241, 225, 181, 255);
                case 'a': return new Color32(153, 132, 96, 255);
                case 'b': return new Color32(153, 102, 44, 255);
                case 'y': return new Color32(229, 177, 85, 255);
                case 'Y': return new Color32(252, 222, 145, 255);
                case 'w': return new Color32(255, 248, 211, 255);
                case 'r': return new Color32(120, 48, 43, 255);
                case 'R': return new Color32(197, 73, 54, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }
    }
}
