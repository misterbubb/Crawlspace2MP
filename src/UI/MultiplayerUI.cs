using System;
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
    /// The multiplayer menu on the wall at Home. It shows one page at a time, with what you can do there along the bottom.
    /// MultiplayerUI.Pages.cs builds the pages and fills them in.
    /// </summary>
    public partial class MultiplayerUI : ModBehaviour
    {
        private enum Page { Host, Join, Name, Keypad, Joining, Players, Results, Rules, Voice, Color }

        private sealed class Tab
        {
            public Page Page;
            public string Title;
            public MenuButton Button;
        }

        private const float Height = 800f, CenterY = 1.76f;
        private const float RefreshInterval = 0.1f, ListInterval = 2f, StatusTime = 5f;

        private MPManager _manager;
        private MenuBoard _board;
        private MenuPointer _pointer;
        private ReadyDoorSign _doorSign;
        private readonly Dictionary<Page, GameObject> _pages = new Dictionary<Page, GameObject>();
        private readonly List<Tab> _tabs = new List<Tab>();
        private RectTransform _tabMarker;
        private Text _nameText, _statusText;
        private Page _page = Page.Host;
        private bool _inGameFont;
        private float _nextRefresh, _nextListRefresh, _statusSince;
        private string _lastStatus = "";

        public void Initialize(MPManager manager)
        {
            _manager = manager;
            _doorSign ??= new ReadyDoorSign();
            // The frame, arrows and click sound belong to the scene, so the board is made again on every visit.
            Remove();
            _board = new MenuBoard("MP_Menu", Height, CenterY);
            _board.Root.transform.SetParent(transform, true);
            Build();
            _inGameFont = GameFont.Found;
            _pointer = new MenuPointer(_board, TurnPage);
            MenuBoard.EnsureEventSystem();
            RefreshNow();
        }

        public void Hide() => Remove();

        protected override void Update()
        {
            if (_manager == null) return;
            _doorSign?.Update(_manager);
            if (_board == null || !_board.Shown) return;

            UseGameFont();
            _pointer.Update();
            if (Time.realtimeSinceStartup >= _nextRefresh) Refresh();
            _helmet.Update(_manager.PlayerSync?.LocalColor ?? PlayerColors.Default);
        }

        protected override void OnDestroy()
        {
            _doorSign?.Remove();
            Remove();
        }

        private void Remove()
        {
            _pointer?.Destroy();
            _pointer = null;
            if (_board != null && _board.Root != null) Destroy(_board.Root);
            _board = null;
            _pages.Clear();
            _tabs.Clear();
        }

        /// <summary>The font can load after the menu was made.</summary>
        private void UseGameFont()
        {
            if (_inGameFont || !GameFont.Found) return;
            _inGameFont = true;
            foreach (var text in _board.Root.GetComponentsInChildren<Text>(true)) text.font = GameFont.Get();
        }

        // --- Pages ---

        private void Open(Page page)
        {
            _typedName = "";
            _page = page;
            RefreshNow();
        }

        private void TurnPage(int step)
        {
            if (_page == Page.Join) _games.Turn(step);
            else if (_page == Page.Players) _players.Turn(step);
            else if (_page == Page.Results) _results.Turn(step);
        }

        /// <summary>Moves off pages that no longer apply, such as the lobby's after leaving it.</summary>
        private Page CurrentPage()
        {
            if (_manager.IsJoining) return Page.Joining;
            bool lobbyPage = _page >= Page.Players;
            if (!_manager.IsRunning) return (lobbyPage && _page != Page.Color) || _page == Page.Joining || (_page == Page.Keypad && !IsOnline) ? Page.Host : _page;
            if (NewResults()) return Page.Results;
            return !lobbyPage || (_page == Page.Results && _seenNights == 0) ? Page.Players : _page;
        }

        /// <summary>True once after every night, so that everyone sees the results when they come Home.</summary>
        private bool NewResults()
        {
            int nights = _manager.PlayerSync?.Nights.Count ?? 0;
            bool isNew = nights > _seenNights;
            _seenNights = nights;
            if (isNew) _allNights = false;
            return isNew;
        }

        private bool IsOnline => _manager.Network?.Kind == TransportKind.Online;

        private bool TabShown(Page page)
        {
            if (_page == Page.Joining) return false;
            if (page == Page.Color) return true;
            if (page == Page.Results) return _manager.IsRunning && _seenNights > 0;
            // The name cannot change during a game, so the Name page is only there before one.
            return page >= Page.Players == _manager.IsRunning;
        }

        private void RefreshTabs()
        {
            float x = 0f;
            bool marked = false;
            foreach (var tab in _tabs)
            {
                bool shown = TabShown(tab.Page);
                tab.Button.Shown = shown;
                if (!shown) continue;

                float width = MenuKit.WidthOf(tab.Title, MenuStyle.Body);
                bool open = tab.Page == _page || (tab.Page == Page.Join && _page == Page.Keypad);
                tab.Button.Place(x, width);
                tab.Button.Selected = open;
                if (open)
                {
                    marked = true;
                    _tabMarker.anchoredPosition = new Vector2(x, 0f);
                    _tabMarker.sizeDelta = new Vector2(width, _tabMarker.sizeDelta.y);
                }
                x += width + 36f;
            }
            _tabMarker.gameObject.SetActive(marked);
        }

        // --- Refreshing ---

        /// <summary>After a click, so that it shows right away.</summary>
        private void RefreshNow()
        {
            _nextListRefresh = 0f;
            Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.realtimeSinceStartup + RefreshInterval;
            _page = CurrentPage();
            foreach (var page in _pages)
                if (page.Value.activeSelf != (page.Key == _page)) page.Value.SetActive(page.Key == _page);
            bool inLobby = _manager.IsRunning && _page >= Page.Players;
            _lobbyBar.SetActive(inLobby);
            _helmet.Shown = _page == Page.Color;

            bool refreshLists = Time.realtimeSinceStartup >= _nextListRefresh;
            if (refreshLists) _nextListRefresh = Time.realtimeSinceStartup + ListInterval;

            RefreshTabs();
            RefreshStatus();
            MenuKit.Write(_nameText, _manager.Network?.GetPlayerName());
            if (inLobby) RefreshLobbyBar();

            switch (_page)
            {
                case Page.Host: RefreshHost(); break;
                case Page.Join: RefreshJoin(refreshLists); break;
                case Page.Name: RefreshName(); break;
                case Page.Keypad: RefreshKeypad(); break;
                case Page.Players: RefreshPlayers(); break;
                case Page.Results: RefreshResults(); break;
                case Page.Rules: RefreshRules(); break;
                case Page.Voice: RefreshVoice(); break;
                case Page.Color: RefreshColor(); break;
            }
        }

        /// <summary>Shows the latest message for a few seconds, and otherwise what to do next.</summary>
        private void RefreshStatus()
        {
            string status = _manager.StatusMessage ?? "";
            if (status != _lastStatus)
            {
                _lastStatus = status;
                _statusSince = Time.realtimeSinceStartup;
            }
            if (status.Length > 0 && Time.realtimeSinceStartup - _statusSince > StatusTime)
                _manager.StatusMessage = _lastStatus = status = "";

            MenuKit.Write(_statusText, _page == Page.Joining ? "" : status.Length > 0 ? status : NextStep());
            _statusText.color = status.Length == 0 ? MenuStyle.Muted : IsProblem(status) ? MenuStyle.Red : MenuStyle.White;
        }

        private string NextStep()
        {
            var sync = _manager.PlayerSync;
            if (_page == Page.Name) return "Other players see this name";
            if (!_manager.IsRunning || sync == null)
                return PlayerName.IsMadeUp ? "Pick your name on the Name page" : "Version " + PluginInfo.PLUGIN_VERSION;
            if (calenderControl.nightSelected <= 0)
                return _manager.IsHost ? "Pick a night on the calendar" : "The host is picking a night";
            if (!sync.IsLocalReadyForNight) return "Touch the front door when you are ready";
            return $"{sync.ReadyPlayerCount} of {sync.ReadyPlayerTotal} ready";
        }

        private static readonly string[] ProblemWords =
            { "failed", "could not", "can't", "cannot", "not ", "invalid", "disconnected", "empty", "mismatch", "first", "already", "need" };

        private static bool IsProblem(string status)
        {
            foreach (string word in ProblemWords)
                if (status.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
