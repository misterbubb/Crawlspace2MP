using System;
using System.Collections.Generic;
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
    /// <summary>One line in a <see cref="MenuList"/>.</summary>
    internal struct MenuEntry
    {
        public string Name, Tag, Note, ButtonText;
        public Color NoteColor;
        /// <summary>For players: their smiley goes in front of the name.</summary>
        public PlayerColor Face;
        /// <summary>Without this the line has no button, or a disabled one if it has a text.</summary>
        public Action Click;
    }

    /// <summary>A list of players or games, shown a page at a time.</summary>
    internal sealed class MenuList
    {
        private const float RowHeight = 60f, ButtonWidth = 128f, NoteWidth = 176f, Gap = 12f, PagerHeight = 48f;
        private const float FaceSize = 36f, FaceWidth = 48f, NameWidth = 308f;

        private sealed class Row
        {
            public GameObject Object;
            public Text Name, Tag, Note;
            public Image Face;
            public MenuButton Button;
        }

        private readonly Row[] _rows;
        private readonly Text _empty, _pageText;
        private readonly GameObject _pager;
        private List<MenuEntry> _entries = new List<MenuEntry>();
        private int _page;

        public MenuList(MenuBoard board, RectTransform parent, float y, int rows)
        {
            float width = MenuBoard.Inner;
            _rows = new Row[rows];
            for (int i = 0; i < rows; i++)
            {
                int index = i;
                var area = MenuKit.Area(parent, "Row", 0f, y + i * RowHeight, width, RowHeight);
                _rows[i] = new Row
                {
                    Object = area.gameObject,
                    Name = MenuKit.Label(area, "", 0f, 0f, NameWidth, RowHeight, MenuStyle.Body, MenuStyle.White),
                    Face = MenuKit.Face(area, 0f, (RowHeight - FaceSize) / 2f, FaceSize, MenuStyle.White),
                    Tag = MenuKit.Label(area, "", NameWidth + 8f, 0f, 104f, RowHeight, MenuStyle.Small, MenuStyle.Muted),
                    Note = MenuKit.Label(area, "", 0f, 0f, NoteWidth, RowHeight, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.MidlineRight),
                    Button = new MenuButton(board, area, "", width - ButtonWidth, 4f, ButtonWidth, RowHeight - 8f,
                        () => _entries[_page * _rows.Length + index].Click?.Invoke())
                };
            }
            _empty = MenuKit.Label(parent, "", 0f, y, width, RowHeight * 2f, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.TopLeft);
            _empty.enableWordWrapping = true;

            var pager = MenuKit.Area(parent, "Pager", 0f, y + rows * RowHeight, width, PagerHeight);
            _pager = pager.gameObject;
            MenuButton.Arrow(board, pager, true, width - 223f, 0f, 52f, PagerHeight, () => Turn(-1));
            _pageText = MenuKit.Label(pager, "", width - 171f, 0f, 132f, PagerHeight, MenuStyle.Small, MenuStyle.White, TextAlignmentOptions.Midline);
            MenuButton.Arrow(board, pager, false, width - 39f, 0f, 52f, PagerHeight, () => Turn(1));
        }

        private int PageCount => Mathf.Max(1, (_entries.Count + _rows.Length - 1) / _rows.Length);

        public void Turn(int step)
        {
            _page = Mathf.Clamp(_page + step, 0, PageCount - 1);
            Refresh();
        }

        public void Show(List<MenuEntry> entries, string emptyText)
        {
            _entries = entries;
            _page = Mathf.Clamp(_page, 0, PageCount - 1);
            MenuKit.Write(_empty, entries.Count == 0 ? emptyText : "");
            Refresh();
        }

        private void Refresh()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                var row = _rows[i];
                int index = _page * _rows.Length + i;
                bool used = index < _entries.Count;
                if (row.Object.activeSelf != used) row.Object.SetActive(used);
                if (!used) continue;

                var entry = _entries[index];
                bool hasButton = !string.IsNullOrEmpty(entry.ButtonText);
                bool hasFace = entry.Face != null;
                row.Face.gameObject.SetActive(hasFace);
                if (hasFace) row.Face.color = entry.Face.Bright;
                row.Name.rectTransform.anchoredPosition = new Vector2(hasFace ? FaceWidth : 0f, 0f);
                row.Name.rectTransform.sizeDelta = new Vector2(NameWidth - (hasFace ? FaceWidth : 0f), RowHeight);
                MenuKit.Write(row.Name, entry.Name);
                MenuKit.Write(row.Tag, entry.Tag);
                MenuKit.Write(row.Note, entry.Note);
                row.Note.color = entry.NoteColor;
                row.Note.rectTransform.anchoredPosition =
                    new Vector2(MenuBoard.Inner - NoteWidth - (hasButton ? ButtonWidth + Gap : 0f), 0f);
                row.Button.Shown = hasButton;
                if (!hasButton) continue;
                row.Button.Text = entry.ButtonText;
                row.Button.Enabled = entry.Click != null;
            }
            bool paged = PageCount > 1;
            if (_pager.activeSelf != paged) _pager.SetActive(paged);
            if (paged) MenuKit.Write(_pageText, $"{_page + 1} of {PageCount}");
        }
    }
}
