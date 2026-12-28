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
    public partial class MultiplayerUI
    {
        private const float BodyTop = 172f, BarTop = 684f, BarHeight = 80f, ButtonGap = 12f;
        private const float ChoiceHeight = 92f, SectionGap = 24f;
        private const int CodeLength = 8, MaxPlayers = 10;

        private int _playerLimit = 4;
        private bool _private = true, _codeShown;
        private string _typedCode = "", _typedName = "";

        private MenuChoice _limitChoice, _accessChoice, _networkChoice;
        private MenuList _games, _players, _results;
        private Text _gamesTitle, _typedText, _codeText, _typedNameText;
        private MenuButton _enterCode, _pasteCode, _joinTyped, _showCode, _saveName;
        private GameObject _codeArea, _lobbyBar;
        private RectTransform _playersArea;
        private MenuButton _mic, _notReady, _leave;
        private MenuChoice _resultsChoice;
        private bool _allNights;
        private int _seenNights;
        private HelmetPreview _helmet;
        private readonly List<MenuButton> _colorButtons = new List<MenuButton>();
        private readonly List<GameObject> _takenLabels = new List<GameObject>();
        private RectTransform _colorMarker;
        private Text _colorName, _colorNote;
        private MenuChoice _mode, _wipe, _exit, _henry, _ghosts;
        private MenuChoice _micSwitch, _micVolume, _hearVolume;
#if !QUEST
        // The headset has no use for the clipboard, and only one microphone.
        private MenuButton _copyCode;
        private float _copiedAt = -10f, _nextMicCheck;
        private string _micName = "";
#endif

        // --- Building ---

        private void Build()
        {
            var canvas = _board.Canvas;
            float left = MenuBoard.Margin, width = MenuBoard.Inner;

            MenuKit.Label(canvas, "Multiplayer", left, 24f, 380f, 64f, MenuStyle.Title, MenuStyle.White);
            _nameText = MenuKit.Label(canvas, "", left + 392f, 24f, width - 392f, 64f, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.MidlineRight);

            var tabs = MenuKit.Area(canvas, "Tabs", left, 96f, width, 48f);
            AddTab(tabs, Page.Host, "Host");
            AddTab(tabs, Page.Join, "Join");
            AddTab(tabs, Page.Players, "Players");
            AddTab(tabs, Page.Results, "Results");
            AddTab(tabs, Page.Rules, "Rules");
            AddTab(tabs, Page.Voice, "Voice");
            AddTab(tabs, Page.Color, "Color");
            AddTab(tabs, Page.Name, "Name");
            MenuKit.Block(canvas, left, 146f, width, 2f, MenuStyle.Faint);
            var markerArea = MenuKit.Area(canvas, "TabMarker", left, 143f, width, 5f);
            _tabMarker = MenuKit.Block(markerArea, 0f, 0f, 0f, 5f, MenuStyle.White).rectTransform;

            BuildHost(AddPage(Page.Host));
            BuildJoin(AddPage(Page.Join));
            BuildName(AddPage(Page.Name));
            BuildKeypad(AddPage(Page.Keypad));
            BuildJoining(AddPage(Page.Joining));
            BuildPlayers(AddPage(Page.Players));
            BuildResults(AddPage(Page.Results));
            BuildRules(AddPage(Page.Rules));
            BuildVoice(AddPage(Page.Voice));
            BuildColor(AddPage(Page.Color));
            BuildLobbyBar(canvas);

            _statusText = MenuKit.Label(canvas, "", left, 636f, width, 36f, MenuStyle.Small, MenuStyle.Muted);
        }

        private void AddTab(RectTransform parent, Page page, string title)
        {
            _tabs.Add(new Tab
            {
                Page = page,
                Title = title,
                Button = new MenuButton(_board, parent, title, 0f, 0f, 100f, 48f, () => Open(page), MenuButton.Look.Plain)
            });
        }

        private RectTransform AddPage(Page page)
        {
            var area = MenuKit.Area(_board.Canvas, page.ToString(), MenuBoard.Margin, 0f, MenuBoard.Inner, Height);
            _pages[page] = area.gameObject;
            return area;
        }

        /// <summary>One of the buttons that share the bottom of a page.</summary>
        private MenuButton BarButton(RectTransform parent, string text, int index, int count, Action click, bool main = false)
        {
            float width = BarWidth(count);
            return new MenuButton(_board, parent, text, index * (width + ButtonGap), BarTop, width, BarHeight,
                () => { click(); RefreshNow(); }, main ? MenuButton.Look.Main : MenuButton.Look.Normal, main ? MenuStyle.Heading : MenuStyle.Body);
        }

        private static float BarWidth(int count) => (MenuBoard.Inner - ButtonGap * (count - 1)) / count;

        private MenuChoice Choice(RectTransform page, string name, int row, Action<int> step) =>
            new MenuChoice(_board, page, name, BodyTop + row * ChoiceHeight, direction => { step(direction); RefreshNow(); });

        // --- Host ---

        private void BuildHost(RectTransform page)
        {
            _limitChoice = Choice(page, "Players", 0, step => _playerLimit = Mathf.Clamp(_playerLimit + step, 2, MaxPlayers));
            _accessChoice = Choice(page, "Who can join", 1, _ => _private = !_private);
            _networkChoice = Choice(page, "Network", 2, step => _manager.SwitchTransport(step));
            BarButton(page, "Host game", 0, 1, () =>
            {
                _codeShown = false;
                _manager.HostGame(_playerLimit, _private);
            }, main: true);
        }

        private void RefreshHost()
        {
            var kind = _manager.Network?.Kind ?? TransportKind.Wifi;
            _limitChoice.Show(_playerLimit.ToString(), "The most that can play together");

            _accessChoice.Shown = IsOnline;
            _accessChoice.Show(_private ? "Code only" : "Anyone",
                _private ? "Friends type in your game code" : "Your game is in the list for everyone");

            _networkChoice.Y = BodyTop + (kind == TransportKind.Wifi ? 1 : 2) * ChoiceHeight;
            _networkChoice.Show(NetworkName(kind),
                IsOnline ? "PC and Quest over the internet" : "PC and Quest on the same network",
                _manager.CanSwitchTransport);
        }

        private static string NetworkName(TransportKind kind) => kind == TransportKind.Wifi ? "WiFi" : kind.ToString();

        // --- Join ---

        private void BuildJoin(RectTransform page)
        {
            _gamesTitle = MenuKit.Label(page, "", 0f, BodyTop, MenuBoard.Inner, 36f, MenuStyle.Small, MenuStyle.Muted);
            _games = new MenuList(_board, page, BodyTop + 44f, 6);
            _enterCode = BarButton(page, "Enter code", 0, 2, () =>
            {
                _typedCode = "";
                Open(Page.Keypad);
            });
            _pasteCode = BarButton(page, "Paste code", 1, 2, PasteCode);
        }

        private void RefreshJoin(bool refreshList)
        {
            _enterCode.Shown = IsOnline;
#if QUEST
            _pasteCode.Shown = false;
#endif
            if (!refreshList || _manager.Network == null) return;

            MenuKit.Write(_gamesTitle, IsOnline ? "Open games" : "Games on your network");

            var entries = new List<MenuEntry>();
            foreach (var game in _manager.Network.GetJoinableGames())
            {
                string code = game.LobbyId.ToString(), host = game.Name;
                entries.Add(new MenuEntry
                {
                    Name = host,
                    Note = game.Status?.Replace(" / ", " of "),
                    NoteColor = MenuStyle.Muted,
                    ButtonText = game.IsJoinable ? "Join" : null,
                    Click = () =>
                    {
                        _manager.Network?.JoinLobby(code);
                        _manager.StatusMessage = $"Joining {host}";
                        RefreshNow();
                    }
                });
            }
            _games.Show(entries, IsOnline ? "Nobody has an open game right now\nHost one or enter the code of a friend" : "Looking for games");
        }

        private void PasteCode()
        {
            string code = (GUIUtility.systemCopyBuffer ?? "").Replace(" ", "").Trim();
            if (code.Length == 0) _manager.StatusMessage = "Copy a game code first";
            else if (!ulong.TryParse(code, out ulong id) || id == 0) _manager.StatusMessage = "What you copied is not a game code";
            else if (id.ToString() == _manager.LastLobbyId) _manager.StatusMessage = "That is the game you just left";
            else
            {
                _manager.Network?.JoinLobby(id.ToString());
                _manager.StatusMessage = "Joining";
            }
        }

        // --- Name ---

        private void BuildName(RectTransform page)
        {
            _typedNameText = MenuKit.Label(page, "", 0f, BodyTop, MenuBoard.Inner, 76f, MenuStyle.Title, MenuStyle.White, TextAlignmentOptions.Midline);

            string[] rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
            const float height = 64f, gap = 8f;
            float width = (MenuBoard.Inner - gap * 9f) / 10f, top = BodyTop + 92f;
            for (int row = 0; row < rows.Length; row++)
            {
                // Like on a real keyboard, the row that starts with A is a little to the right.
                float left = row == 2 ? (width + gap) / 2f : 0f;
                for (int i = 0; i < rows[row].Length; i++)
                {
                    char key = rows[row][i];
                    AddKey(key.ToString(), left + i * (width + gap), row, width, () => _typedName = PlayerName.Type(_typedName, key));
                }
            }
            AddKey("Delete", 7f * (width + gap), 3, width * 3f + gap * 2f, () =>
            {
                if (_typedName.Length > 0) _typedName = _typedName.Substring(0, _typedName.Length - 1);
            });
            AddKey("Space", 0f, 4, MenuBoard.Inner, () => _typedName = PlayerName.Type(_typedName, ' '));

            _saveName = BarButton(page, "Save", 0, 1, () =>
            {
                Plugin.SavedName = _typedName.Trim();
                _manager.Network?.SetPlayerName(PlayerName.Current);
                _manager.StatusMessage = "Name saved";
                _typedName = "";
            }, main: true);

            void AddKey(string text, float x, int row, float keyWidth, Action press)
            {
                new MenuButton(_board, page, text, x, top + row * (height + gap), keyWidth, height, () =>
                {
                    press();
                    RefreshNow();
                });
            }
        }

        private void RefreshName()
        {
            bool typing = _typedName.Length > 0;
            MenuKit.Write(_typedNameText, typing ? _typedName : _manager.Network?.GetPlayerName());
            _typedNameText.color = typing ? MenuStyle.White : MenuStyle.Muted;
            _saveName.Enabled = typing;
        }

        // --- Typing a code ---

        private void BuildKeypad(RectTransform page)
        {
            _typedText = MenuKit.Label(page, "", 0f, BodyTop, MenuBoard.Inner, 80f, 64f, MenuStyle.White, TextAlignmentOptions.Midline);

            const float keyHeight = 76f, keyGap = 12f;
            float keyWidth = (MenuBoard.Inner - keyGap * 2f) / 3f, top = BodyTop + 100f;
            for (int i = 0; i < 9; i++) AddKey(i % 3, i / 3, (i + 1).ToString());
            AddKey(1, 3, "0");
            new MenuButton(_board, page, "Delete", 2 * (keyWidth + keyGap), top + 3 * (keyHeight + keyGap), keyWidth, keyHeight, () =>
            {
                if (_typedCode.Length > 0) _typedCode = _typedCode.Substring(0, _typedCode.Length - 1);
                RefreshNow();
            });

            BarButton(page, "Back", 0, 2, () => _page = Page.Join);
            _joinTyped = BarButton(page, "Join", 1, 2, () =>
            {
                _manager.Network?.JoinLobby(_typedCode);
                _manager.StatusMessage = "Joining";
                _typedCode = "";
                _page = Page.Join;
            }, main: true);

            void AddKey(int column, int row, string digit)
            {
                new MenuButton(_board, page, digit, column * (keyWidth + keyGap), top + row * (keyHeight + keyGap), keyWidth, keyHeight, () =>
                {
                    if (_typedCode.Length < CodeLength) _typedCode += digit;
                    RefreshNow();
                }, size: MenuStyle.Heading);
            }
        }

        private void RefreshKeypad()
        {
            bool empty = _typedCode.Length == 0;
            MenuKit.Write(_typedText, empty ? "Type the 8 digits" : SplitCode(_typedCode));
            _typedText.fontSize = empty ? MenuStyle.Body : 64f;
            _typedText.color = empty ? MenuStyle.Muted : MenuStyle.White;
            _joinTyped.Enabled = _typedCode.Length == CodeLength;
        }

        /// <summary>1234 5678 is easier to read out than 12345678. The long ones for Wi-Fi stay as they are.</summary>
        private static string SplitCode(string code) =>
            code.Length > 4 && code.Length <= CodeLength ? code.Substring(0, 4) + " " + code.Substring(4) : code;

        // --- Joining ---

        private void BuildJoining(RectTransform page)
        {
            MenuKit.Label(page, "Joining", 0f, 300f, MenuBoard.Inner, 70f, MenuStyle.Title, MenuStyle.White, TextAlignmentOptions.Midline);
            MenuKit.Label(page, "This can take a few seconds", 0f, 376f, MenuBoard.Inner, 40f, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.Midline);
            BarButton(page, "Cancel", 0, 1, () => _manager.DisconnectFromLobby());
        }

        // --- Players ---

        private void BuildPlayers(RectTransform page)
        {
            var code = MenuKit.Area(page, "Code", 0f, BodyTop, MenuBoard.Inner, 84f);
            _codeArea = code.gameObject;
            MenuKit.Label(code, "Game code", 0f, 0f, 360f, 28f, MenuStyle.Small, MenuStyle.Muted);
            _codeText = MenuKit.Label(code, "", 0f, 30f, 360f, 48f, MenuStyle.Heading, MenuStyle.White);
            _codeText.enableAutoSizing = true;
            _codeText.fontSizeMin = MenuStyle.Small;
            _codeText.fontSizeMax = MenuStyle.Heading;
#if QUEST
            const float showX = 516f;
#else
            const float showX = 372f;
            _copyCode = new MenuButton(_board, code, "Copy", 516f, 12f, 132f, 60f, () =>
            {
                GUIUtility.systemCopyBuffer = _manager.Network?.GetLobbyId() ?? "";
                _copiedAt = Time.realtimeSinceStartup;
                RefreshNow();
            });
#endif
            _showCode = new MenuButton(_board, code, "Show", showX, 12f, 132f, 60f, () =>
            {
                _codeShown = !_codeShown;
                RefreshNow();
            });

            _playersArea = MenuKit.Area(page, "List", 0f, 0f, MenuBoard.Inner, Height);
            _players = new MenuList(_board, _playersArea, 0f, 5);
        }

        private void RefreshPlayers()
        {
            string code = _manager.IsHost ? _manager.Network?.GetLobbyId() ?? "" : "";
            _codeArea.SetActive(code.Length > 0);
            _playersArea.anchoredPosition = new Vector2(0f, -(BodyTop + (code.Length > 0 ? 100f : 0f)));
            MenuKit.Write(_codeText, _codeShown ? SplitCode(code) : "Hidden");
            _showCode.Text = _codeShown ? "Hide" : "Show";
#if !QUEST
            _copyCode.Text = Time.realtimeSinceStartup - _copiedAt < 2f ? "Copied" : "Copy";
#endif

            var entries = new List<MenuEntry>();
            foreach (var player in _manager.PlayerSync?.GetLobbyPlayers() ?? new List<LobbyPlayer>())
            {
                ulong id = player.Id;
                bool canMute = !player.IsLocal && id != 0 && _manager.VoiceChat != null;
                bool muted = canMute && _manager.VoiceChat.IsMuted(id);
                entries.Add(new MenuEntry
                {
                    Name = player.Name,
                    Face = player.Color,
                    ButtonText = !canMute ? null : muted ? "Unmute" : "Mute",
                    Click = () =>
                    {
                        _manager.VoiceChat?.SetMuted(id, !muted);
                        RefreshNow();
                    },
                    Tag = player.IsLocal ? "You" : player.IsHost ? "Host" : "",
                    Note = player.IsReady ? "Ready" : "Not ready",
                    NoteColor = player.IsReady ? MenuStyle.Green : MenuStyle.Muted
                });
            }
            _players.Show(entries, "");
        }

        private void BuildLobbyBar(RectTransform canvas)
        {
            var bar = MenuKit.Area(canvas, "LobbyBar", MenuBoard.Margin, 0f, MenuBoard.Inner, Height);
            _lobbyBar = bar.gameObject;
            _mic = BarButton(bar, "", 0, 3, ToggleMic);
            _notReady = BarButton(bar, "Unready", 1, 3, () => _manager.PlayerSync?.SetLocalDoorReady(false));
            _leave = BarButton(bar, "Leave", 2, 3, () => _manager.DisconnectFromLobby());
        }

        private void RefreshLobbyBar()
        {
            _mic.Text = _manager.VoiceChat != null && _manager.VoiceChat.Enabled ? "Mic on" : "Mic off";
            bool ready = _manager.PlayerSync != null && _manager.PlayerSync.IsLocalReadyForNight;
            _notReady.Shown = ready;
            int count = ready ? 3 : 2;
            _mic.Place(0f, BarWidth(count));
            _leave.Place(MenuBoard.Inner - BarWidth(count), BarWidth(count));
        }

        private void ToggleMic()
        {
            var voice = _manager.VoiceChat;
            if (voice != null) voice.Enabled = !voice.Enabled;
        }

        // --- Results ---

        private void BuildResults(RectTransform page)
        {
            _resultsChoice = Choice(page, "Show", 0, _ => _allNights = !_allNights);
            _results = new MenuList(_board, page, BodyTop + ChoiceHeight + 8f, 5);
        }

        private void RefreshResults()
        {
            var nights = _manager.PlayerSync.Nights;
            var last = nights[nights.Count - 1];
            _resultsChoice.Show(_allNights ? "All nights" : "Last night",
                _allNights ? "Nights each player escaped in this lobby" : $"{last.Name} took {Duration(last.Length)}");
            _results.Show(_allNights ? AllNights(nights) : LastNight(last), "");
        }

        private List<MenuEntry> LastNight(NightReport night)
        {
            var entries = new List<MenuEntry>();
            foreach (var player in night.Players)
            {
                bool escaped = night.Escaped(player);
                entries.Add(new MenuEntry
                {
                    Name = player.Name,
                    Face = Sync.ColorOf(player.Id),
                    Tag = player.Died || player.Left ? Duration(player.Time) : "",
                    Note = escaped ? "Escaped" : player.Died ? CauseName(player.Cause) : player.Left ? "Left" : "Sent back",
                    NoteColor = escaped ? MenuStyle.Green : player.Died ? MenuStyle.Red : MenuStyle.Muted
                });
            }
            return entries;
        }

        private List<MenuEntry> AllNights(IReadOnlyList<NightReport> nights)
        {
            var names = new Dictionary<ulong, string>();
            var played = new Dictionary<ulong, int>();
            var escaped = new Dictionary<ulong, int>();
            foreach (var night in nights)
                foreach (var player in night.Players)
                {
                    names[player.Id] = player.Name;
                    played[player.Id] = (played.TryGetValue(player.Id, out int before) ? before : 0) + 1;
                    escaped[player.Id] = (escaped.TryGetValue(player.Id, out int wins) ? wins : 0) + (night.Escaped(player) ? 1 : 0);
                }

            var order = new List<ulong>(names.Keys);
            order.Sort((a, b) => escaped[a] != escaped[b] ? escaped[b].CompareTo(escaped[a]) : played[a].CompareTo(played[b]));
            var entries = new List<MenuEntry>();
            foreach (ulong id in order)
                entries.Add(new MenuEntry { Name = names[id], Face = Sync.ColorOf(id), Note = $"{escaped[id]} of {played[id]}", NoteColor = MenuStyle.White });
            return entries;
        }

        private static string CauseName(DeathCause cause) => cause == DeathCause.Unknown ? "Died" : cause.ToString();

        /// <summary>The game's font has no colon, so 4m 12s instead of 4:12.</summary>
        private static string Duration(float seconds)
        {
            int total = Mathf.RoundToInt(seconds);
            return total < 60 ? $"{total}s" : $"{total / 60}m {total % 60}s";
        }

        // --- Rules ---

        private void BuildRules(RectTransform page)
        {
            _mode = Choice(page, "Game mode", 0, step => Sync?.CycleActiveGameMode(step));
            _wipe = Choice(page, "Start over", 1, _ => Sync?.SetGauntletWipeOnAnyDeath(!Sync.GauntletWipeOnAnyDeath));
            _exit = Choice(page, "Exit charge", 1, _ => Sync?.SetCooperativeEscapeChargingEnabled(!Sync.CooperativeEscapeChargingEnabled));
            _henry = Choice(page, "Henry", 2, _ => Sync?.SetIndividualHenryEnabled(!Sync.IndividualHenryEnabled));
            _ghosts = Choice(page, "Ghost voices", 3, _ => Sync?.SetGhostVoiceToLivingEnabled(!Sync.GhostVoiceToLivingEnabled));
        }

        private PlayerSync Sync => _manager.PlayerSync;

        private void RefreshRules()
        {
            var sync = Sync;
            if (sync == null) return;
            bool canChange = sync.CanEditModifiers;

            _mode.Show(ModeName(sync.ActiveGameModeId), ModeNote(sync.ActiveGameModeId), canChange);

            _wipe.Shown = sync.GauntletEnabled;
            _wipe.Show(sync.GauntletWipeOnAnyDeath ? "Any death" : "All dead",
                sync.GauntletWipeOnAnyDeath ? "One death sends everyone back to Night 1" : "Back to Night 1 once nobody is left alive", canChange);

            float y = BodyTop + (sync.GauntletEnabled ? ChoiceHeight * 2f : ChoiceHeight + SectionGap);
            _exit.Y = y;
            _exit.Show(sync.CooperativeEscapeChargingEnabled ? "Shared" : "Anyone",
                sync.CooperativeEscapeChargingEnabled ? "Everyone alive has to fill an equal part" : "One player can fill it for the whole team", canChange);

            _henry.Y = y + ChoiceHeight;
            _henry.Show(sync.IndividualHenryEnabled ? "One each" : "Just one",
                sync.IndividualHenryEnabled ? "A Henry per player and any of them can get you" : "One Henry hunts the whole team", canChange);

            _ghosts.Y = y + ChoiceHeight * 2f;
            _ghosts.Show(sync.GhostVoiceToLivingEnabled ? "Everyone" : "Ghosts only",
                sync.GhostVoiceToLivingEnabled ? "The living can hear the dead" : "The living cannot hear the dead", canChange);
        }

        private static string ModeName(string id)
        {
            if (string.IsNullOrEmpty(id) || id == GameModeRegistry.StandardId) return "Standard";
            if (id == GameModeRegistry.GauntletId) return "Gauntlet";
            foreach (var mode in GameModeAPI.RegisteredModes)
                if (string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase)) return mode.DisplayName;
            return "Missing";
        }

        private static string ModeNote(string id)
        {
            if (string.IsNullOrEmpty(id) || id == GameModeRegistry.StandardId) return "Play the nights like in the normal game";
            if (id == GameModeRegistry.GauntletId) return "Start at Night 1 and escape to unlock the next";
            foreach (var mode in GameModeAPI.RegisteredModes)
                if (string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase)) return mode.Description ?? "";
            return "Install the same mode as the host";
        }

        // --- Voice ---

        private void BuildVoice(RectTransform page)
        {
            _micSwitch = Choice(page, "Microphone", 0, _ => ToggleMic());
            _micVolume = Choice(page, "Your volume", 1, step =>
            {
                var voice = _manager.VoiceChat;
                if (voice != null) voice.MicrophoneVolume = Mathf.Clamp(voice.MicrophoneVolume + step * 0.1f, 0f, 2f);
            });
            _hearVolume = Choice(page, "Their volume", 2, step => _manager.VoiceChat?.StepReceiveGain(step));
        }

        private void RefreshVoice()
        {
            var voice = _manager.VoiceChat;
            if (voice == null) return;
            _micSwitch.Show(voice.Enabled ? "On" : "Off", MicrophoneName());
            _micVolume.Show(Mathf.RoundToInt(voice.MicrophoneVolume * 100f).ToString(), "How loud the others hear you");
            _hearVolume.Show(voice.ReceiveMuted ? "Muted" : Mathf.RoundToInt(voice.ReceiveVolume * 100f).ToString(), "How loud you hear the others");
        }

        private string MicrophoneName()
        {
#if QUEST
            return "Headset microphone";
#else
            if (Time.realtimeSinceStartup < _nextMicCheck) return _micName;
            _nextMicCheck = Time.realtimeSinceStartup + 3f;
            var devices = Microphone.devices;
            return _micName = devices != null && devices.Length > 0 ? devices[0] : "No microphone found";
#endif
        }

        // --- Color ---

        private const int ColorsPerRow = 5;
        private const float FaceSize = 64f, FaceMargin = 8f, FaceRow = 104f, FacesTop = BodyTop + 246f;
        private const float HelmetX = 158f, HelmetY = BodyTop + 126f, ColorTextX = 316f;

        private void BuildColor(RectTransform page)
        {
            _colorName = MenuKit.Label(page, "", ColorTextX, BodyTop + 44f, MenuBoard.Inner - ColorTextX, 64f, MenuStyle.Title, MenuStyle.White);
            _colorNote = MenuKit.Label(page, "", ColorTextX, BodyTop + 114f, MenuBoard.Inner - ColorTextX, 84f, MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.TopLeft);
            _colorNote.enableWordWrapping = true;
            _colorMarker = MenuKit.Block(page, 0f, 0f, FaceSize, 5f, MenuStyle.White).rectTransform;

            _colorButtons.Clear();
            _takenLabels.Clear();
            for (int i = 0; i < PlayerColors.All.Length; i++)
            {
                var color = PlayerColors.All[i];
                var place = FacePlace(i);
                _colorButtons.Add(MenuButton.Face(_board, page, color.Bright, place.x - FaceMargin, place.y - FaceMargin, FaceSize, FaceMargin, () =>
                {
                    Sync?.ChooseColor(color);
                    RefreshNow();
                }));
                _takenLabels.Add(MenuKit.Label(page, "Taken", place.x - 20f, place.y + FaceSize + 4f, FaceSize + 40f, 26f,
                    MenuStyle.Small, MenuStyle.Muted, TextAlignmentOptions.Midline).gameObject);
            }

            _helmet = new HelmetPreview(_board, MenuBoard.Margin + HelmetX, HelmetY);
        }

        /// <summary>Spread out so that the first and last of each row line up with the rest of the menu.</summary>
        private static Vector2 FacePlace(int index) => new Vector2(
            FaceMargin + index % ColorsPerRow * (MenuBoard.Inner - FaceSize - FaceMargin * 2f) / (ColorsPerRow - 1),
            FacesTop + FaceMargin + index / ColorsPerRow * FaceRow);

        private void RefreshColor()
        {
            var mine = Sync?.LocalColor ?? PlayerColors.Default;
            MenuKit.Write(_colorName, mine.Name);
            _colorName.color = mine.Bright;

            var wish = PlayerColors.Find(Plugin.SavedColor);
            string owner = wish == null || wish == mine ? null : Sync?.ColorTakenBy(wish);
            MenuKit.Write(_colorNote, owner != null ? $"{owner} already has {wish.Name}" : "Your headset and your face on the map");

            for (int i = 0; i < _colorButtons.Count; i++)
            {
                bool taken = Sync?.ColorTakenBy(PlayerColors.All[i]) != null;
                _colorButtons[i].Enabled = !taken;
                _takenLabels[i].SetActive(taken);
                if (PlayerColors.All[i] != mine) continue;
                var place = FacePlace(i);
                _colorMarker.anchoredPosition = new Vector2(place.x, -(place.y + FaceSize + 12f));
            }
        }
    }
}
