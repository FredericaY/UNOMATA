using Unomata.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    // Small, untextured meshes share the panel's foreground material and never require a fallback font.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HackingPanelGraphic : MaskableGraphic
    {
        public enum Shape { Panel, Tile, Up, Down, Empty, Reverse, Wild, None }

        [SerializeField] private Shape _shape;
        [SerializeField] private Color _edge;
        public Shape Symbol => _shape;

        public void Draw(Shape shape, Color fill, Color edge = default)
        {
            if (_shape == shape && color == fill && _edge == edge) return;
            _shape = shape;
            color = fill;
            _edge = edge;
            SetVerticesDirty();
        }

        internal static Color Ink(CardColor? suit)
        {
            switch (suit)
            {
                case CardColor.Red: return new Color32(255, 102, 108, 255);
                case CardColor.Blue: return new Color32(88, 188, 255, 255);
                case CardColor.Green: return new Color32(72, 239, 164, 255);
                case CardColor.Yellow: return new Color32(255, 220, 76, 255);
                default: return new Color32(204, 223, 232, 255);
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            Vector2 c = rect.center;
            switch (_shape)
            {
                case Shape.Panel:
                case Shape.Tile:
                    bool panel = _shape == Shape.Panel;
                    float cut = panel ? Mathf.Min(34, rect.height * .23f) : 4;
                    float inset = panel ? 3 : 2;
                    Plate(mesh, rect, cut, _edge);
                    Plate(mesh, new Rect(rect.x + inset, rect.y + inset, rect.width - 2 * inset,
                        rect.height - 2 * inset), cut - inset * .6f, color);
                    break;
                case Shape.Up:
                case Shape.Down:
                    Arrow(mesh, c, _shape == Shape.Up ? Vector2.up : Vector2.down, rect.width, rect.height, color);
                    break;
                case Shape.Reverse:
                    Vector2 offset = Vector2.up * (rect.height * .22f);
                    Arrow(mesh, c + offset, Vector2.right, rect.height * .5f, rect.width, color);
                    Arrow(mesh, c - offset, Vector2.left, rect.height * .5f, rect.width, color);
                    break;
                case Shape.Wild:
                    Vector2 x = Vector2.right * rect.width * .5f, y = Vector2.up * rect.height * .5f;
                    Triangle(mesh, c, c - x, c + y, Ink(CardColor.Red));
                    Triangle(mesh, c, c + y, c + x, Ink(CardColor.Blue));
                    Triangle(mesh, c, c + x, c - y, Ink(CardColor.Yellow));
                    Triangle(mesh, c, c - y, c - x, Ink(CardColor.Green));
                    break;
                case Shape.Empty:
                    for (int i = -1; i <= 1; i += 2)
                    for (int j = -1; j <= 1; j += 2)
                    {
                        var corner = c + new Vector2(i * rect.width, j * rect.height) * .5f;
                        Box(mesh, corner, -i * 22, -j * 6);
                        Box(mesh, corner, -i * 6, -j * 22);
                    }
                    Box(mesh, c - new Vector2(18, 4), 36, 8);
                    break;
            }
        }

        private static void Plate(VertexHelper mesh, Rect r, float cut, Color32 tint)
        {
            float l = r.xMin, b = r.yMin, t = r.yMax, h = r.xMax;
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(l + cut, t), tint, Vector2.zero);
            mesh.AddVert(new Vector2(h - cut, t), tint, Vector2.zero);
            mesh.AddVert(new Vector2(h, t - cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(h, b + cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(h - cut, b), tint, Vector2.zero);
            mesh.AddVert(new Vector2(l + cut, b), tint, Vector2.zero);
            mesh.AddVert(new Vector2(l, b + cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(l, t - cut), tint, Vector2.zero);
            for (int i = 1; i < 7; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }

        private static void Arrow(VertexHelper mesh, Vector2 c, Vector2 axis, float width, float height, Color32 tint)
        {
            Vector2 side = new Vector2(axis.y, -axis.x) * (width * .5f);
            Vector2 tip = c + axis * (height * .5f), tail = c - axis * (height * .5f);
            Vector2 shoulder = tip - axis * Mathf.Min(width * .65f, height * .48f);
            Triangle(mesh, shoulder - side, tip, shoulder + side, tint);
            side *= .44f;
            Quad(mesh, tail - side, shoulder - side, shoulder + side, tail + side, tint);
        }

        private void Box(VertexHelper mesh, Vector2 corner, float width, float height)
        {
            Vector2 x = Vector2.right * width, y = Vector2.up * height;
            Quad(mesh, corner, corner + y, corner + x + y, corner + x, color);
        }

        private static void Triangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int start = mesh.currentVertCount;
            Triangle(mesh, a, b, c, tint);
            mesh.AddVert(d, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
