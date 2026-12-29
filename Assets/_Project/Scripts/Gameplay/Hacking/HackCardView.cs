using TMPro;
using Unomata.Core;
using UnityEngine;
using UnityEngine.UI;
using Shape = Unomata.Gameplay.HackingPanelGraphic.Shape;

namespace Unomata.Gameplay
{
    public sealed class HackCardView : MonoBehaviour
    {
        [SerializeField] private HackingPanelGraphic _surface, _symbol, _direction;
        [SerializeField] private TMP_Text _glyph, _key;
        [SerializeField] private Image _keycap;

        public HackCard DisplayedCard { get; private set; }
        public string DisplayedGlyph => _glyph != null ? _glyph.text : "";
        public string DisplayedKey => _key != null ? _key.text : "";
        public Shape DisplayedSymbol => _symbol.Symbol;
        public Shape DisplayedDirection => _direction != null ? _direction.Symbol : Shape.None;
        public bool IsConfigured => ValidGraphic(_surface) && ValidGraphic(_symbol) && ValidText(_glyph) &&
            (_direction != null ? ValidGraphic(_direction) && _key == null && _keycap == null :
                ValidText(_key) && ValidGraphic(_keycap));

        internal bool HasDirection => _direction != null;
        internal static bool ValidText(TMP_Text text) => text != null && text.enabled && text.gameObject.activeSelf &&
            text.font != null && text.fontSharedMaterial != null && text.fontSharedMaterial.shader != null &&
            text.fontSharedMaterial.shader.isSupported;
        internal static bool ValidGraphic(Graphic graphic) => graphic != null && graphic.enabled && graphic.gameObject.activeSelf &&
            graphic.canvasRenderer != null && graphic.material != null && graphic.material != graphic.defaultMaterial && graphic.material.shader != null &&
            graphic.material.shader.isSupported;

        public void Render(HackCard card, int key, ChainDirection direction = ChainDirection.Ascending)
        {
            DisplayedCard = card;
            Color ink = HackingPanelGraphic.Ink(card.Color);
            Color surface = new Color32(24, 43, 51, 255);
            Color edge = new Color32(55, 73, 80, 255);
            if (_direction != null)
            {
                surface = Color.Lerp(new Color32(14, 31, 38, 255), ink, .1f);
                edge = Color.Lerp(surface, ink, .45f);
                _direction.Draw(direction == ChainDirection.Ascending ? Shape.Up : Shape.Down, Color.white);
            }
            else _key.SetText("{0}", key);
            _surface.Draw(Shape.Tile, surface, edge);
            _glyph.color = ink;
            if (card.Type == CardType.Number) _glyph.SetText("{0}", card.Number.GetValueOrDefault());
            else _glyph.text = "";
            _symbol.Draw(card.Type == CardType.Number ? Shape.None : card.Type == CardType.Reverse ? Shape.Reverse :
                card.Type == CardType.Wild ? Shape.Wild : Shape.Empty, ink);
        }
    }
}
