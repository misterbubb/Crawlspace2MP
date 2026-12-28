using System.Collections.Generic;
using TMPro;
using UnityEngine;
#if QUEST
using Text = Il2CppTMPro.TextMeshProUGUI;
#else
using Text = TMPro.TextMeshProUGUI;
#endif

namespace Crawlspace2MP
{
    /// <summary>
    /// The names next to the minimap on the left hand, in the color of each player's face on the map. It opens and closes
    /// with the map, because it is a part of it.
    /// </summary>
    internal sealed class WristList
    {
        // In the minimap's units. The map is 646 x 554 of them, or about 19 x 17 cm.
        private const float Left = 660f, Top = 24f, RowHeight = 46f, TextSize = 35f, NameWidth = 270f, StateWidth = 90f;
        private const float RefreshInterval = 0.25f;

        private readonly RectTransform _area;
        private readonly Text _count;
        private readonly List<Text> _names = new List<Text>(), _states = new List<Text>();
        private float _nextRefresh;

        public WristList(RectTransform minimap)
        {
            _area = MenuKit.Area(minimap, "MP_Players", Left, Top, NameWidth + StateWidth, RowHeight * 10f);
            _count = MenuKit.Label(_area, "", 0f, 0f, NameWidth + StateWidth, RowHeight, TextSize, MenuStyle.White);
        }

        public bool Alive => _area != null;

        public void Refresh(List<PlayerSync.Teammate> teammates, INetworkTransport network, bool localIsGhost, PlayerColor localColor)
        {
            if (Time.realtimeSinceStartup < _nextRefresh) return;
            _nextRefresh = Time.realtimeSinceStartup + RefreshInterval;

            bool shown = teammates.Count > 0;
            if (_area.gameObject.activeSelf != shown) _area.gameObject.SetActive(shown);
            if (!shown) return;

            while (_names.Count < teammates.Count + 1)
            {
                float y = RowHeight * (_names.Count + 1);
                _names.Add(MenuKit.Label(_area, "", 0f, y, NameWidth, RowHeight, TextSize, MenuStyle.White));
                _states.Add(MenuKit.Label(_area, "Dead", NameWidth + 8f, y, StateWidth, RowHeight, TextSize, MenuStyle.Red));
            }

            int alive = 0;
            Show(0, "You", localIsGhost, localColor);
            for (int i = 0; i < teammates.Count; i++)
                Show(i + 1, network.GetPeerName(teammates[i].PeerId), teammates[i].IsGhost, teammates[i].Color);
            for (int i = teammates.Count + 1; i < _names.Count; i++)
            {
                _names[i].gameObject.SetActive(false);
                _states[i].gameObject.SetActive(false);
            }
            MenuKit.Write(_count, $"{alive} of {teammates.Count + 1} alive");

            void Show(int row, string name, bool dead, PlayerColor color)
            {
                if (!dead) alive++;
                _names[row].gameObject.SetActive(true);
                _states[row].gameObject.SetActive(dead);
                MenuKit.Write(_names[row], name);
                _names[row].color = dead ? MenuStyle.Muted : color.Bright;
            }
        }
    }
}
