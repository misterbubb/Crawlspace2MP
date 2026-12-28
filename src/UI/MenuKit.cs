using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if QUEST
using Text = Il2CppTMPro.TextMeshProUGUI;
#else
using Text = TMPro.TextMeshProUGUI;
#endif

namespace Crawlspace2MP
{
    /// <summary>Colors and text sizes shared by everything the mod draws in the world.</summary>
    internal static class MenuStyle
    {
        public static readonly Color Board = new Color(0.03f, 0.03f, 0.035f, 1f);
        public static readonly Color Fill = new Color(0.17f, 0.17f, 0.18f, 1f);
        public static readonly Color White = Color.white;
        public static readonly Color Muted = new Color(0.64f, 0.64f, 0.65f, 1f);
        public static readonly Color Faint = new Color(0.32f, 0.32f, 0.33f, 1f);
        // The red and green markers on the calendar at Home.
        public static readonly Color Red = new Color(0.97f, 0.25f, 0.25f, 1f);
        public static readonly Color Green = new Color(0.16f, 0.97f, 0.16f, 1f);

        public const float Title = 52f;
        public const float Heading = 40f;
        public const float Body = 30f;
        /// <summary>Anything smaller is hard to read in a headset.</summary>
        public const float Small = 24f;

        // The game fades to black with a picture in front of the player's eyes, in order 0. Anything of ours has to come
        // before that, or it stays visible on the black screen.
        public const int SignOrder = -20, LaserOrder = -10;
    }

    /// <summary>
    /// Makes the pieces of a menu. Positions are measured from the parent's top left corner, with y pointing down.
    /// </summary>
    internal static class MenuKit
    {
        private static Sprite _triangle;

        public static RectTransform Area(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var rect = UiObject.Create(name).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        public static Image Block(RectTransform parent, float x, float y, float width, float height, Color color)
        {
            var image = Area(parent, "Block", x, y, width, height).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(RectTransform parent, string text, float x, float y, float width, float height,
            float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            var label = Area(parent, "Label", x, y, width, height).gameObject.AddComponent<Text>();
            label.font = GameFont.Get();
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.richText = false;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            Write(label, text);
            return label;
        }

        /// <summary>
        /// The space in the game's font is so narrow that words run together. The game types several of them on its own signs.
        /// </summary>
        public static void Write(TMP_Text label, string text)
        {
            label.text = (text ?? "").Replace(" ", "   ");
        }

        /// <summary>How wide a text in the game's font is, for placing things next to it.</summary>
        public static float WidthOf(string text, float size)
        {
            float width = 0f;
            foreach (char c in text) width += c == ' ' ? 0.384f : 0.55f;
            return width * size;
        }

        /// <summary>A smiley in a player's color, as on the minimap.</summary>
        public static Image Face(RectTransform parent, float x, float y, float size, Color color)
        {
            var image = Block(parent, x, y, size, size, color);
            image.sprite = Smiley.Sprite;
            return image;
        }

        /// <summary>The calendar's arrow, which is a white triangle that points down.</summary>
        public static Image Triangle(RectTransform parent, float width, float height, bool pointsLeft, float size)
        {
            if (_triangle == null)
                foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
                    if (sprite != null && sprite.name == "whiteTri") { _triangle = sprite; break; }

            var rect = Area(parent, "Arrow", width / 2f, height / 2f, size, size);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(width / 2f, -height / 2f);
            rect.localRotation = Quaternion.Euler(0f, 0f, pointsLeft ? -90f : 90f);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = _triangle;
            image.raycastTarget = false;
            return image;
        }
    }

    /// <summary>Something to point at and press: a filled button, a tab, or an arrow.</summary>
    internal sealed class MenuButton
    {
        public enum Look { Normal, Main, Plain, Face }

        private readonly RectTransform _rect;
        private readonly Look _look;
        private readonly Action _click;
        private readonly Button _button;
        private readonly Image _fill;
        private Text _label;
        private Image _arrow, _face;
        private Color _faceColor;
        private bool _hovered, _enabled = true, _selected = true;

        public MenuButton(MenuBoard board, RectTransform parent, string text, float x, float y, float width, float height,
            Action click, Look look = Look.Normal, float size = MenuStyle.Body)
            : this(board, parent, x, y, width, height, click, look)
        {
            _label = MenuKit.Label(_rect, text, 0f, 0f, width, height, size, MenuStyle.White, TextAlignmentOptions.Midline);
            Paint();
        }

        private MenuButton(MenuBoard board, RectTransform parent, float x, float y, float width, float height, Action click, Look look)
        {
            _rect = MenuKit.Area(parent, "Button", x, y, width, height);
            _look = look;
            _click = click;
            _fill = _rect.gameObject.AddComponent<Image>();
            // The laser works without Unity's own button. This keeps the mouse working in the PC window.
            _button = _rect.gameObject.AddComponent<Button>();
            _button.transition = Selectable.Transition.None;
#if QUEST
            _button.onClick.AddListener((Action)(() => board.Press(this)));
#else
            _button.onClick.AddListener(() => board.Press(this));
#endif
            board.Buttons.Add(this);
        }

        public static MenuButton Arrow(MenuBoard board, RectTransform parent, bool left, float x, float y, float width, float height, Action click)
        {
            var button = new MenuButton(board, parent, x, y, width, height, click, Look.Plain);
            button._arrow = MenuKit.Triangle(button._rect, width, height, left, 26f);
            button.Paint();
            return button;
        }

        /// <summary>A smiley to pick a color with.</summary>
        public static MenuButton Face(MenuBoard board, RectTransform parent, Color color, float x, float y, float size, float margin, Action click)
        {
            float full = size + margin * 2f;
            var button = new MenuButton(board, parent, x, y, full, full, click, Look.Face);
            button._face = MenuKit.Face(button._rect, margin, margin, size, color);
            button._faceColor = color;
            button.Paint();
            return button;
        }

        public string Text { set => MenuKit.Write(_label, value); }

        public bool Shown
        {
            get => _rect.gameObject.activeInHierarchy;
            set { if (_rect.gameObject.activeSelf != value) _rect.gameObject.SetActive(value); }
        }

        public bool Enabled
        {
            get => _enabled;
            set { if (_enabled != value) { _enabled = value; _button.interactable = value; Paint(); } }
        }

        /// <summary>For tabs: the open one is bright and the others are dimmed.</summary>
        public bool Selected { set { if (_selected != value) { _selected = value; Paint(); } } }

        public bool Hovered { set { if (_hovered != value) { _hovered = value; Paint(); } } }

        public void Place(float x, float width)
        {
            _rect.anchoredPosition = new Vector2(x, _rect.anchoredPosition.y);
            _rect.sizeDelta = new Vector2(width, _rect.sizeDelta.y);
            _label.rectTransform.sizeDelta = _rect.sizeDelta;
        }

        public bool Contains(Vector3 worldPoint)
        {
            var point = _rect.InverseTransformPoint(worldPoint);
            return _rect.rect.Contains(new Vector2(point.x, point.y));
        }

        public void Click() => _click();

        private void Paint()
        {
            bool hovered = _hovered && _enabled;
            Color content;
            if (_look == Look.Face)
            {
                _fill.color = hovered ? MenuStyle.Fill : Color.clear;
                if (_face != null) _face.color = _enabled ? _faceColor : Color.Lerp(MenuStyle.Board, _faceColor, 0.25f);
                return;
            }
            if (_look == Look.Plain)
            {
                _fill.color = Color.clear;
                content = hovered ? MenuStyle.Red : !_enabled ? MenuStyle.Faint : _selected ? MenuStyle.White : MenuStyle.Muted;
            }
            else
            {
                bool main = _look == Look.Main && _enabled;
                _fill.color = hovered ? MenuStyle.Red : main ? MenuStyle.White : MenuStyle.Fill;
                content = hovered ? MenuStyle.White : main ? Color.black : _enabled ? MenuStyle.White : MenuStyle.Muted;
            }
            if (_label != null) _label.color = content;
            if (_arrow != null) _arrow.color = content;
        }
    }

    /// <summary>A setting that is changed like the night on the calendar: an arrow on each side of its value.</summary>
    internal sealed class MenuChoice
    {
        private const float ArrowWidth = 52f, ArrowInset = 13f, RowHeight = 44f, ValueWidth = 236f;

        private readonly RectTransform _area;
        private readonly Text _value, _note;
        private readonly MenuButton _left, _right;

        public MenuChoice(MenuBoard board, RectTransform parent, string name, float y, Action<int> step)
        {
            float width = MenuBoard.Inner, right = width - ArrowWidth + ArrowInset, left = right - ValueWidth - ArrowWidth;
            _area = MenuKit.Area(parent, name, 0f, y, width, 92f);
            MenuKit.Label(_area, name, 0f, 0f, left, RowHeight, MenuStyle.Body, MenuStyle.White);
            _value = MenuKit.Label(_area, "", left + ArrowWidth, 0f, ValueWidth, RowHeight, MenuStyle.Body, MenuStyle.White, TextAlignmentOptions.Midline);
            _left = MenuButton.Arrow(board, _area, true, left, 0f, ArrowWidth, RowHeight, () => step(-1));
            _right = MenuButton.Arrow(board, _area, false, right, 0f, ArrowWidth, RowHeight, () => step(1));
            _note = MenuKit.Label(_area, "", 0f, RowHeight - 2f, width, 50f, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.TopLeft);
            _note.enableWordWrapping = true;
        }

        public bool Shown { set { if (_area.gameObject.activeSelf != value) _area.gameObject.SetActive(value); } }

        public float Y { set => _area.anchoredPosition = new Vector2(0f, -value); }

        public void Show(string value, string note, bool canChange = true)
        {
            MenuKit.Write(_value, value);
            MenuKit.Write(_note, note);
            _left.Shown = _right.Shown = canChange;
        }
    }
}
