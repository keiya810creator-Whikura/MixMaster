using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    public enum MinimapMarkerShape
    {
        Disc = 0,
        Chest = 1,
        Egg = 2
    }

    // Code-drawn minimap icons: no texture, camera or RenderTexture allocation.
    public sealed class MinimapDotGraphic : MaskableGraphic
    {
        [SerializeField] private MinimapMarkerShape markerShape;

        internal void SetMarkerShape(MinimapMarkerShape value)
        {
            if (markerShape == value) return;
            markerShape = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (markerShape == MinimapMarkerShape.Chest)
            {
                // A broad orange chest silhouette and band, visibly distinct
                // from the round yellow map-exit dot even without color.
                Color edge = new Color(.16f, .09f, .05f, color.a);
                Color seam = new Color(.40f, .22f, .08f, color.a);
                Color lockColor = new Color(1f, .92f, .62f, color.a);
                AddQuad(mesh, center, radius, -1f, -.72f, 1f, .72f, edge);
                AddQuad(mesh, center, radius, -.84f, -.55f, .84f, .53f, color);
                AddQuad(mesh, center, radius, -.84f, -.12f, .84f, .07f, seam);
                AddQuad(mesh, center, radius, -.15f, -.30f, .15f, .19f, lockColor);
                return;
            }

            if (markerShape == MinimapMarkerShape.Egg)
            {
                // Tapered, upright egg with a contrasting rim/spot.
                Color edge = new Color(.29f, .10f, .23f, color.a);
                AddDisc(mesh, center, radius, edge, true);
                AddDisc(mesh, center, radius * .82f, color, true);
                AddQuad(mesh, center, radius, -.36f, .06f, -.02f, .38f,
                    new Color(1f, .9f, .95f, color.a));
                return;
            }

            AddDisc(mesh, center, radius, color, false);
        }

        private static void AddDisc(VertexHelper mesh, Vector2 center, float radius, Color tint, bool egg)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);
            const int segments = 20;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float y = Mathf.Sin(angle);
                float x = Mathf.Cos(angle);
                if (egg) x *= .76f - .22f * Mathf.Clamp01(y);
                mesh.AddVert(center + new Vector2(x, y) * radius, tint, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        private static void AddQuad(VertexHelper mesh, Vector2 center, float radius,
            float left, float bottom, float right, float top, Color tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center + new Vector2(left, bottom) * radius, tint, Vector2.zero);
            mesh.AddVert(center + new Vector2(right, bottom) * radius, tint, Vector2.zero);
            mesh.AddVert(center + new Vector2(right, top) * radius, tint, Vector2.zero);
            mesh.AddVert(center + new Vector2(left, top) * radius, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
