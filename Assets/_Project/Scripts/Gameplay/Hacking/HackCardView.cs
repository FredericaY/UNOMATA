using TMPro;
using Unomata.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    public sealed class HackCardView : MonoBehaviour
    {
        [SerializeField] private Image _background, _accent;
        [SerializeField] private TMP_Text _type, _glyph, _key;
        public HackCard DisplayedCard { get; private set; }
        public string DisplayedGlyph => _glyph != null ? _glyph.text : "";
        public string DisplayedKey => _key != null ? _key.text : "";
        public bool IsConfigured => _background != null && _accent != null && _type != null && _glyph != null && _key != null &&
            ValidText(_type) && ValidText(_glyph) && ValidText(_key) && ValidGraphic(_background) && ValidGraphic(_accent);
        internal static bool ValidText(TMP_Text text) => text != null && text.font != null &&
            text.fontSharedMaterial != null && text.fontSharedMaterial.shader != null && text.fontSharedMaterial.shader.isSupported;
        private static bool ValidGraphic(UnityEngine.UI.Graphic graphic) => graphic != null && graphic.material != null &&
            graphic.material.shader != null && graphic.material.shader.isSupported;
        public void Render(HackCard card, int key)
        {
            DisplayedCard = card;
            Color color = card.Color == CardColor.Red ? new Color(1, .42f, .49f) :
                card.Color == CardColor.Blue ? new Color(.35f, .72f, 1) :
                card.Color == CardColor.Green ? new Color(.38f, .94f, .68f) :
                card.Color == CardColor.Yellow ? new Color(1, .84f, .36f) : new Color(.83f, .8f, 1);
            _accent.color = color; _glyph.color = color;
            _background.color = Color.Lerp(new Color(.025f, .065f, .09f, .96f), new Color(color.r, color.g, color.b, .96f), .11f);
            _type.text = card.Type == CardType.Number ? "SIGNAL" : card.Type == CardType.Reverse ? "REVERSE" :
                card.Type == CardType.Wild ? "WILD" : "EMPTY";
            _glyph.text = card.Type == CardType.Number ? card.Number.GetValueOrDefault().ToString() :
                card.Type == CardType.Reverse ? "<>" : card.Type == CardType.Wild ? "*" : "-";
            _key.text = key > 0 ? key.ToString() : "CURRENT";
        }
    }
}
