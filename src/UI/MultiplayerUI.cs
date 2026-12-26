using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
#if QUEST
using Text = Il2CppTMPro.TextMeshProUGUI;
using UiAction = System.Action;
#else
using Text = TMPro.TextMeshProUGUI;
using UiAction = UnityEngine.Events.UnityAction;
#endif

namespace Crawlspace2MP
{
    /// <summary>
    /// World-space VR UI panel for multiplayer controls in the Home scene.
    /// Works with a laser pointer and needs no keyboard.
    /// </summary>
    public class MultiplayerUI : ModBehaviour
    {
        private Canvas _canvas;
        private GameObject _panelRoot;
        private MPManager _manager;
        private GameObject _statusCard;

        private Text _statusText;
        private Text _tutorialHint;
        private Text _playerNameText;
        private Text _connectedPlayersText;
        private Text _readyDoorStatusText;
        private Button _readyCancelButton;
        private Text _lobbyCodeText;
        private Text _hostPlayerCapText;
        private Button _hostPrivacyButton;
        private Button _networkButton;
        private Button _showCodeButton;
        private Button _copyCodeButton;
        private Button _pasteJoinButton;
        private Button _enterCodeButton;
        private GameObject _codeEntryPanel;
        private Text _codeEntryText;
        private string _typedCode = "";
        private bool _codeEntryOpen;
        private Button _voiceToggleButton;
        private Text _micInfoText;
        private Text _micVolumeText;
        private Text _receiveVolumeText;
        private GameObject _notConnectedPanel;
        private GameObject _connectedPanel;
        private GameObject _joiningPanel;
        private GameObject _lobbyCodePanel;
        private GameObject _modifiersPanel;
        private Button _escapeChargeModifierButton;
        private Text _escapeChargeDescription;
        private Button _individualHenryModifierButton;
        private Button _gauntletModifierButton;
        private Text _gameModeDescription;
        private Button _gauntletWipeRuleButton;
        private Text _gauntletWipeRuleDescription;
        private Button _ghostVoicePolicyButton;
        private Text _ghostVoicePolicyDescription;

        // Friends to join, before connecting
        private GameObject _friendsPanel;
        private GameObject _friendsScrollContent;
        private ScrollRect _friendsScroll;
        private Text _friendsHeaderText;
        private List<GameObject> _friendEntries = new List<GameObject>();

        // Friends to invite, once connected
        private GameObject _inviteFriendsPanel;
        private GameObject _inviteFriendsContent;
        private ScrollRect _inviteFriendsScroll;
        private Text _inviteHeaderText;
        private List<GameObject> _inviteEntries = new List<GameObject>();

        private bool _showLobbyCode = false;
        private int _hostPlayerCap = 4;
        private bool _hostFriendsOnly = true;
        private float _copiedTime = -10f;
        private float _lastFriendsRefresh = 0f;
        private bool _initialized = false;
        private TMP_FontAsset _cachedGameFontAsset;
        private static TMP_FontAsset _exitDoorFontAsset;
        private static TMP_FontAsset _bundledUnicodeFallbackFontAsset;
        private static bool _bundledFallbackLookupAttempted;
        private static bool _bundledFallbackWarningLogged;
        private bool _fontFallbackLogged;
        private Dictionary<ulong, float> _inviteSentTime = new Dictionary<ulong, float>();
        private string _lastStatusMsg = "";
        private float _statusSetTime = 0f;
        private GameObject _readyDoorLabelRoot;
        private Canvas _readyDoorCanvas;
        private TextMeshProUGUI _readyDoorText;
        private doorSceneChange _readyDoorTarget;
        private string _readyDoorSceneName;
        private float _nextReadyDoorSearch;

        private const float CANVAS_W = 900f;
        private const float CANVAS_H = 760f;
        private const float WORLD_SCALE = 0.0009f;

        static readonly Color C_BG       = new Color(0f, 0f, 0f, 0.5f);
        static readonly Color C_HEADER   = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color C_ACCENT   = new Color(0.56f, 0.16f, 0.13f, 1f);
        static readonly Color C_HOVER    = new Color(0.70f, 0.20f, 0.17f, 1f);
        static readonly Color C_BTN      = new Color(0.94f, 0.93f, 0.90f, 1f);
        static readonly Color C_HOST     = C_BTN;
        static readonly Color C_DC       = C_ACCENT;
        static readonly Color C_INVITE   = C_BTN;
        static readonly Color C_JOIN     = C_BTN;
        static readonly Color C_TEXT     = new Color(0.96f, 0.95f, 0.92f, 1f);
        static readonly Color C_DIM      = new Color(0.78f, 0.76f, 0.72f, 1f);
        static readonly Color C_OK       = C_TEXT;
        static readonly Color C_WARN     = C_ACCENT;
        static readonly Color C_ERR      = C_ACCENT;
        static readonly Color C_ROW      = new Color(0f, 0f, 0f, 0.82f);
        static readonly Color C_ROW_ALT  = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color C_LINE     = new Color(0.96f, 0.95f, 0.92f, 0.76f);

        // --- Public ---

        public void Initialize(MPManager manager)
        {
            _manager = manager;
            if (_initialized && _panelRoot != null)
            {
                _panelRoot.SetActive(true);
                RefreshUI();
                RefreshFriendsList();
                return;
            }
            CreateUI();
            SetupLaser();
            RefreshUI();
            RefreshFriendsList();
            _initialized = true;
        }

        public void Hide()
        {
            if (_panelRoot != null) _panelRoot.SetActive(false);
        }

        // --- Update ---

        protected override void Update()
        {
            if (!_initialized) return;
            UpdateReadyDoorDisplay();
            if (_panelRoot == null || !_panelRoot.activeSelf) return;
            ApplyLoadedGameFont();
            if (_rightHand == null) _rightHand = FindHand();
            RefreshUI();
            UpdateLaser();
            if (Time.realtimeSinceStartup - _lastFriendsRefresh > 2f)
                RefreshFriendsList();
            if (_copyCodeButton != null)
                SetLabel(_copyCodeButton, (Time.realtimeSinceStartup - _copiedTime) < 2f ? "COPIED" : "COPY CODE");
        }

        // --- Building the panel ---

        private void CreateUI()
        {
            _panelRoot = new GameObject("MP_WorldUI");
            _panelRoot.transform.SetParent(transform);
            _panelRoot.transform.position = new Vector3(-0.2434f, 1.782f, -3.8182f);
            _panelRoot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            _canvas = _panelRoot.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 100;

            var crt = _canvas.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(CANVAS_W, CANVAS_H);
            crt.localScale = Vector3.one * WORLD_SCALE;

            _panelRoot.AddComponent<GraphicRaycaster>();
            var scaler = _panelRoot.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 12f;
            scaler.referencePixelsPerUnit = 100f;

            // Black and white shell with restrained red accents.
            var bg = MkObj("BG", crt);
            var bgImage = bg.AddComponent<Image>();
            bgImage.color = C_BG;
            bgImage.raycastTarget = false;
            Fill(bg);
            AddFrameEdge(crt, "FrameTop", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(0.5f, 1), new Vector2(0, 3), Vector2.zero);
            AddFrameEdge(crt, "FrameBottom", Vector2.zero, new Vector2(1, 0),
                new Vector2(0.5f, 0), new Vector2(0, 3), Vector2.zero);
            AddFrameEdge(crt, "FrameLeft", Vector2.zero, new Vector2(0, 1),
                new Vector2(0, 0.5f), new Vector2(3, 0), Vector2.zero);
            AddFrameEdge(crt, "FrameRight", new Vector2(1, 0), Vector2.one,
                new Vector2(1, 0.5f), new Vector2(3, 0), Vector2.zero);

            var header = MkObj("Header", crt);
            var headerImage = header.AddComponent<Image>();
            headerImage.color = C_HEADER;
            headerImage.raycastTarget = false;
            var hr = header.GetComponent<RectTransform>();
            hr.anchorMin = new Vector2(0, 1); hr.anchorMax = new Vector2(1, 1);
            hr.pivot = new Vector2(0.5f, 1); hr.sizeDelta = new Vector2(0, 88);
            hr.anchoredPosition = Vector2.zero;

            var accent = MkObj("Accent", hr);
            var accentRect = accent.GetComponent<RectTransform>();
            accentRect.anchorMin = new Vector2(0, 0); accentRect.anchorMax = new Vector2(0, 1);
            accentRect.pivot = new Vector2(0, 0.5f); accentRect.sizeDelta = new Vector2(7, 0);
            accentRect.anchoredPosition = Vector2.zero;
            accent.AddComponent<Image>().color = C_ACCENT;

            var title = MkText("Title", hr, "CRAWLSPACE 2 MULTIPLAYER", 27, TextAnchor.MiddleLeft);
            title.color = C_TEXT; title.fontStyle = FontStyles.Bold;
            var tr = title.GetComponent<RectTransform>();
            tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(0.7f, 1);
            tr.offsetMin = new Vector2(28, 0); tr.offsetMax = Vector2.zero;

            _playerNameText = MkText("Name", hr, "", 15, TextAnchor.MiddleRight);
            _playerNameText.color = C_DIM;
            var nr = _playerNameText.GetComponent<RectTransform>();
            nr.anchorMin = new Vector2(0.7f, 0); nr.anchorMax = new Vector2(1, 1);
            nr.offsetMin = new Vector2(0, 8); nr.offsetMax = new Vector2(-24, -8);

            var body = MkObj("Body", crt);
            var br = body.GetComponent<RectTransform>();
            br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
            br.offsetMin = new Vector2(18, 28); br.offsetMax = new Vector2(-18, -104);
            var bodyLayout = body.AddComponent<VerticalLayoutGroup>();
            bodyLayout.spacing = 4;
            bodyLayout.childAlignment = TextAnchor.UpperCenter;
            bodyLayout.childControlWidth = true; bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true; bodyLayout.childForceExpandHeight = false;

            _statusCard = MkObj("StatusCard", br);
            _statusCard.AddComponent<LayoutElement>().preferredHeight = 34;
            _statusCard.AddComponent<Image>().color = Color.black;
            var statusOutline = _statusCard.AddComponent<Outline>();
            statusOutline.effectColor = Color.white;
            statusOutline.effectDistance = Vector2.one;
            _statusText = MkText("Status", _statusCard.GetComponent<RectTransform>(), "", 15, TextAnchor.MiddleLeft);
            _statusText.color = C_TEXT;
            var statusRect = _statusText.GetComponent<RectTransform>();
            statusRect.anchorMin = Vector2.zero; statusRect.anchorMax = Vector2.one;
            statusRect.offsetMin = new Vector2(16, 0); statusRect.offsetMax = new Vector2(-16, 0);

            _tutorialHint = AddLabel(br, "", 14, TextAnchor.MiddleCenter, 0);
            _tutorialHint.color = C_WARN;
            _tutorialHint.gameObject.SetActive(false);

            // Not connected: host and join, then friends with a game to join.
            _notConnectedPanel = MkPanel(br, "NotConnected");
            _notConnectedPanel.AddComponent<LayoutElement>().flexibleHeight = 1;
            var ncrt = _notConnectedPanel.GetComponent<RectTransform>();
            AddLabel(ncrt, "HOST OR JOIN", 16, TextAnchor.MiddleLeft, 24).fontStyle = FontStyles.Bold;

            AddLabel(ncrt, "LOBBY SETUP", 13, TextAnchor.MiddleLeft, 20).fontStyle = FontStyles.Bold;
            var setupRow = MkObj("LobbySetup", ncrt);
            var setupLayout = setupRow.AddComponent<HorizontalLayoutGroup>();
            setupLayout.spacing = 5;
            setupLayout.childAlignment = TextAnchor.MiddleLeft;
            setupLayout.childControlWidth = true;
            setupLayout.childControlHeight = true;
            setupLayout.childForceExpandWidth = false;
            setupLayout.childForceExpandHeight = false;
            setupRow.AddComponent<LayoutElement>().preferredHeight = 36;

            var capLabel = AddLabel(setupRow.GetComponent<RectTransform>(), "MAX PLAYERS", 13, TextAnchor.MiddleLeft, 36);
            capLabel.GetComponent<LayoutElement>().preferredWidth = 120;
            var capDown = MkBtn(setupRow.GetComponent<RectTransform>(), "-", C_BTN, 32, () =>
                _hostPlayerCap = Mathf.Max(2, _hostPlayerCap - 1));
            capDown.GetComponent<LayoutElement>().preferredWidth = 38;
            var capValueObject = MkObj("PlayerCapValue", setupRow.GetComponent<RectTransform>());
            capValueObject.AddComponent<LayoutElement>().preferredWidth = 38;
            _hostPlayerCapText = capValueObject.AddComponent<Text>();
            _hostPlayerCapText.font = GetFont();
            _hostPlayerCapText.richText = false;
            _hostPlayerCapText.fontSize = 16;
            _hostPlayerCapText.alignment = TextAlignmentOptions.Midline;
            _hostPlayerCapText.color = C_TEXT;
            var capUp = MkBtn(setupRow.GetComponent<RectTransform>(), "+", C_BTN, 32, () =>
                _hostPlayerCap = Mathf.Min(10, _hostPlayerCap + 1));
            capUp.GetComponent<LayoutElement>().preferredWidth = 38;
            _hostPrivacyButton = MkBtn(setupRow.GetComponent<RectTransform>(), "FRIENDS ONLY", C_BTN, 32,
                () => _hostFriendsOnly = !_hostFriendsOnly);
            _hostPrivacyButton.GetComponent<LayoutElement>().preferredWidth = 170;
            _networkButton = MkBtn(setupRow.GetComponent<RectTransform>(), "NETWORK", C_BTN, 32, () =>
            {
                _manager.SwitchTransport();
                RefreshFriendsList();
            });
            _networkButton.GetComponent<LayoutElement>().preferredWidth = 200;

            var hostRow = MkObj("HostRow", ncrt);
            var hostLayout = hostRow.AddComponent<HorizontalLayoutGroup>();
            hostLayout.spacing = 6; hostLayout.childControlWidth = true; hostLayout.childControlHeight = true;
            hostLayout.childForceExpandWidth = true; hostLayout.childForceExpandHeight = false;
            hostRow.AddComponent<LayoutElement>().preferredHeight = 42;

            MkBtn(hostRow.GetComponent<RectTransform>(), "HOST GAME", C_HOST, 42, () =>
            {
                if (_manager.IsRunning || _manager.IsJoining)
                    _manager.DisconnectFromLobby();
                _manager.HostGame(_hostPlayerCap, _hostFriendsOnly);
            });

            _pasteJoinButton = MkBtn(hostRow.GetComponent<RectTransform>(), "PASTE CODE & JOIN", C_BTN, 42, () =>
            {
                if (_manager.IsRunning || _manager.IsJoining)
                    _manager.DisconnectFromLobby();

                string clip = GUIUtility.systemCopyBuffer;
                if (string.IsNullOrWhiteSpace(clip))
                {
                    _manager.StatusMessage = "Clipboard empty";
                    return;
                }

                clip = clip.Trim();
                if (!ulong.TryParse(clip, out ulong lobbyId) || lobbyId == 0)
                {
                    _manager.StatusMessage = "Invalid lobby code";
                    return;
                }

                string currentLobby = _manager.Network?.GetLobbyId() ?? "";
                string lastLobby = _manager.LastLobbyId ?? "";
                string idStr = lobbyId.ToString();
                if (idStr == currentLobby || idStr == lastLobby)
                {
                    _manager.StatusMessage = "Can't join your own lobby";
                    return;
                }

                _manager.Network?.JoinLobby(lobbyId.ToString());
                _manager.StatusMessage = "Joining from code...";
            });

            // A headset has no keyboard, and on Quest there is no practical way to paste a code either.
            _enterCodeButton = MkBtn(hostRow.GetComponent<RectTransform>(), "ENTER CODE", C_BTN, 42, () =>
            {
                _codeEntryOpen = !_codeEntryOpen;
                _typedCode = "";
            });
            BuildCodeEntry(ncrt);

            AddLine(ncrt);
            _friendsHeaderText = AddLabel(ncrt, "FRIENDS PLAYING", 14, TextAnchor.MiddleLeft, 22);
            _friendsHeaderText.color = C_ACCENT;
            BuildScrollList(ncrt, out _friendsPanel, out _friendsScroll, out _friendsScrollContent, 0);
            _friendsPanel.GetComponent<LayoutElement>().flexibleHeight = 1;

            // Connected: voice, the code to share, and friends to invite.
            _connectedPanel = MkPanel(br, "Connected");
            _connectedPanel.AddComponent<LayoutElement>().flexibleHeight = 1;
            var crt2 = _connectedPanel.GetComponent<RectTransform>();
            AddLabel(crt2, "LOBBY", 16, TextAnchor.MiddleLeft, 24).fontStyle = FontStyles.Bold;
            _connectedPlayersText = AddLabel(crt2, "", 14, TextAnchor.MiddleLeft, 24);
            _connectedPlayersText.color = C_ACCENT;
            _readyDoorStatusText = AddLabel(crt2, "READY: 0 / 1", 13, TextAnchor.MiddleLeft, 20);
            _readyDoorStatusText.color = C_TEXT;
            _readyCancelButton = MkBtn(crt2, "CANCEL READY", C_BTN, 30, () =>
                _manager?.PlayerSync?.SetLocalDoorReady(false));

            var actionRow = MkObj("ActionRow", crt2);
            var actionLayout = actionRow.AddComponent<HorizontalLayoutGroup>();
            actionLayout.spacing = 6; actionLayout.childControlWidth = true; actionLayout.childControlHeight = true;
            actionLayout.childForceExpandWidth = true; actionLayout.childForceExpandHeight = false;
            actionRow.AddComponent<LayoutElement>().preferredHeight = 40;

            _voiceToggleButton = MkBtn(actionRow.GetComponent<RectTransform>(), "MIC: ON", C_BTN, 40, () =>
            {
                if (_manager.VoiceChat != null)
                {
                    _manager.VoiceChat.Enabled = !_manager.VoiceChat.Enabled;
                    Plugin.LogDebug($"[Voice] Local voice chat {(_manager.VoiceChat.Enabled ? "enabled" : "disabled")}");
                }
            });
            MkBtn(actionRow.GetComponent<RectTransform>(), "LEAVE", C_DC, 40,
                () => _manager.DisconnectFromLobby());

            var micInfoRow = MkObj("MicInfoRow", crt2);
            micInfoRow.AddComponent<LayoutElement>().preferredHeight = 32;
            var micInfoLayout = micInfoRow.AddComponent<HorizontalLayoutGroup>();
            micInfoLayout.spacing = 5;
            micInfoLayout.childAlignment = TextAnchor.MiddleLeft;
            micInfoLayout.childControlWidth = true;
            micInfoLayout.childControlHeight = true;
            micInfoLayout.childForceExpandWidth = false;
            micInfoLayout.childForceExpandHeight = false;

            var micTextObject = MkObj("InputDevice", micInfoRow.GetComponent<RectTransform>());
            var micTextLayout = micTextObject.AddComponent<LayoutElement>();
            micTextLayout.flexibleWidth = 1f;
            micTextLayout.minWidth = 180f;
            _micInfoText = micTextObject.AddComponent<Text>();
            _micInfoText.font = GetFont();
            _micInfoText.richText = false;
            _micInfoText.fontSize = 12;
            _micInfoText.alignment = TextAlignmentOptions.MidlineLeft;
            _micInfoText.enableWordWrapping = false;
            _micInfoText.overflowMode = TextOverflowModes.Ellipsis;
            _micInfoText.color = C_DIM;

            _micVolumeText = AddCompactVolumeControl(micInfoRow.GetComponent<RectTransform>(), "MIC",
                () => AdjustVoiceVolume(microphone: true, -0.1f),
                () => AdjustVoiceVolume(microphone: true, 0.1f));
            _receiveVolumeText = AddCompactVolumeControl(micInfoRow.GetComponent<RectTransform>(), "HEAR",
                () => AdjustVoiceVolume(microphone: false, -1f),
                () => AdjustVoiceVolume(microphone: false, 1f));

            BuildCodeRow(crt2);
            AddLine(crt2);
            _inviteHeaderText = AddLabel(crt2, "INVITE FRIENDS", 14, TextAnchor.MiddleLeft, 22);
            _inviteHeaderText.color = C_ACCENT;
            BuildScrollList(crt2, out _inviteFriendsPanel, out _inviteFriendsScroll, out _inviteFriendsContent, 0);
            _inviteFriendsPanel.GetComponent<LayoutElement>().flexibleHeight = 1;

            BuildModifiersPanel(crt);

            // Joining: a large cancel button that is easy to hit.
            _joiningPanel = MkPanel(br, "Joining");
            _joiningPanel.AddComponent<LayoutElement>().flexibleHeight = 1;
            var joiningText = AddLabel(_joiningPanel.GetComponent<RectTransform>(),
                "CONNECTING TO LOBBY...", 22, TextAnchor.MiddleCenter, 68);
            joiningText.color = C_WARN;
            MkBtn(_joiningPanel.GetComponent<RectTransform>(), "CANCEL", C_DC, 48,
                () => _manager.DisconnectFromLobby());

            var footer = MkObj("Footer", crt);
            var fr = footer.GetComponent<RectTransform>();
            fr.anchorMin = new Vector2(1, 0); fr.anchorMax = new Vector2(1, 0);
            fr.pivot = new Vector2(1, 0); fr.sizeDelta = new Vector2(160, 22);
            fr.anchoredPosition = new Vector2(-24, 4);
            var footerText = footer.AddComponent<Text>();
            footerText.font = GetFont(); footerText.fontSize = 12;
            footerText.richText = false;
            footerText.alignment = TextAlignmentOptions.MidlineRight;
            footerText.color = C_TEXT;
            footerText.text = $"v{PluginInfo.PLUGIN_VERSION}";
        }

        private void BuildModifiersPanel(RectTransform canvasRoot)
        {
            _modifiersPanel = MkObj("ModifiersPanel", canvasRoot);
            var rect = _modifiersPanel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(460, CANVAS_H - 24);
            rect.anchoredPosition = new Vector2(-CANVAS_W * 0.5f - 244, 0);

            var image = _modifiersPanel.AddComponent<Image>();
            // Keep the main panel's black tint, with stronger opacity to offset
            // the much brighter scenery visible through this panel's backdrop.
            image.color = new Color(C_BG.r, C_BG.g, C_BG.b, 0.68f);
            image.raycastTarget = false;
            var outline = _modifiersPanel.AddComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = Vector2.one * 2f;

            var layout = _modifiersPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 0, 16);
            layout.spacing = 8;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Match the main panel's full-width shaded title bar and red edge marker.
            var header = MkObj("Header", rect);
            var headerRect = header.GetComponent<RectTransform>();
            header.AddComponent<Image>().color = C_HEADER;
            header.GetComponent<Image>().raycastTarget = false;
            header.AddComponent<LayoutElement>().preferredHeight = 88;

            var accent = MkObj("Accent", headerRect);
            var accentRect = accent.GetComponent<RectTransform>();
            accentRect.anchorMin = new Vector2(0, 0);
            accentRect.anchorMax = new Vector2(0, 1);
            accentRect.pivot = new Vector2(0, 0.5f);
            accentRect.sizeDelta = new Vector2(7, 0);
            accentRect.anchoredPosition = Vector2.zero;
            var accentImage = accent.AddComponent<Image>();
            accentImage.color = C_ACCENT;
            accentImage.raycastTarget = false;

            var title = MkText("Title", headerRect, "SESSION RULES", 24, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyles.Bold;
            var titleRect = title.GetComponent<RectTransform>();
            titleRect.anchorMin = Vector2.zero;
            titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = new Vector2(28, 0);
            titleRect.offsetMax = new Vector2(-16, 0);

            AddLabel(rect, "GAMEPLAY", 13, TextAnchor.MiddleLeft, 18).fontStyle = FontStyles.Bold;

            _escapeChargeModifierButton = MkBtn(rect, "TEAM EXIT CHARGE: ON", C_BTN, 50, () =>
            {
                var sync = _manager?.PlayerSync;
                if (sync != null) sync.SetCooperativeEscapeChargingEnabled(!sync.CooperativeEscapeChargingEnabled);
            });
            _escapeChargeDescription = AddLabel(rect,
                "Each living player must fill an equal share. Shares are recalculated if someone dies.",
                15, TextAnchor.UpperLeft, 48);
            _escapeChargeDescription.color = C_DIM;

            AddLine(rect);
            _individualHenryModifierButton = MkBtn(rect, "INDIVIDUAL HENRY", C_BTN, 50, () =>
            {
                var sync = _manager?.PlayerSync;
                if (sync != null) sync.SetIndividualHenryEnabled(!sync.IndividualHenryEnabled);
            });
            var henryDescription = AddLabel(rect,
                "Each player gets a Henry. Everyone can see each one, and any Henry can attack any living player.",
                15, TextAnchor.UpperLeft, 42);
            henryDescription.color = C_DIM;

            AddLine(rect);
            AddLabel(rect, "GAME MODE", 13, TextAnchor.MiddleLeft, 18).fontStyle = FontStyles.Bold;
            _gauntletModifierButton = MkBtn(rect, "MODE: STANDARD", C_BTN, 50, () =>
            {
                var sync = _manager?.PlayerSync;
                if (sync != null) sync.CycleActiveGameMode();
            });
            _gameModeDescription = AddLabel(rect,
                "Standard rules. Select a mode to change the session rules for everyone.",
                15, TextAnchor.UpperLeft, 42);
            _gameModeDescription.color = C_DIM;

            _gauntletWipeRuleButton = MkBtn(rect, "WIPE RULE: ALL PLAYERS DEAD", C_BTN, 50, () =>
            {
                var sync = _manager?.PlayerSync;
                if (sync != null) sync.SetGauntletWipeOnAnyDeath(!sync.GauntletWipeOnAnyDeath);
            });
            _gauntletWipeRuleDescription = AddLabel(rect,
                "Deaths turn players into ghosts; living teammates continue. Restart at Night 1 when no living players remain.",
                15, TextAnchor.UpperLeft, 48);
            _gauntletWipeRuleDescription.color = C_DIM;

            AddLine(rect);
            AddLabel(rect, "VOICE", 13, TextAnchor.MiddleLeft, 18).fontStyle = FontStyles.Bold;
            _ghostVoicePolicyButton = MkBtn(rect, "GHOST VOICE: EVERYONE", C_BTN, 50, () =>
            {
                var sync = _manager?.PlayerSync;
                if (sync != null) sync.SetGhostVoiceToLivingEnabled(!sync.GhostVoiceToLivingEnabled);
            });
            _ghostVoicePolicyDescription = AddLabel(rect,
                "Everyone: all players can hear ghosts. Ghosts Only: living players cannot hear ghosts.",
                15, TextAnchor.UpperLeft, 48);
            _ghostVoicePolicyDescription.color = C_DIM;

            _modifiersPanel.SetActive(false);
        }
        private void BuildCodeRow(RectTransform parent)
        {
            _lobbyCodePanel = MkObj("CodePanel", parent);
            var hl = _lobbyCodePanel.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 4; hl.childControlWidth = true; hl.childControlHeight = true;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false;
            _lobbyCodePanel.AddComponent<LayoutElement>().preferredHeight = 40;

            _showCodeButton = MkBtn(_lobbyCodePanel.GetComponent<RectTransform>(),
                "SHOW CODE", C_BTN, 40, () => _showLobbyCode = !_showLobbyCode);
            _showCodeButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 116;

            _copyCodeButton = MkBtn(_lobbyCodePanel.GetComponent<RectTransform>(),
                "COPY CODE", C_BTN, 40, () =>
                {
                    string code = _manager.Network?.GetLobbyId() ?? "";
                    if (!string.IsNullOrEmpty(code))
                    {
                        GUIUtility.systemCopyBuffer = code;
                        _copiedTime = Time.realtimeSinceStartup;
                    }
                });
            _copyCodeButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 116;

            var cObj = MkObj("CodeText", _lobbyCodePanel.GetComponent<RectTransform>());
            var cLE = cObj.AddComponent<LayoutElement>();
            cLE.flexibleWidth = 1; cLE.preferredHeight = 40;
            _lobbyCodeText = cObj.AddComponent<Text>();
            _lobbyCodeText.font = GetFont(); _lobbyCodeText.fontSize = 16;
            _lobbyCodeText.richText = false;
            _lobbyCodeText.alignment = TextAlignmentOptions.MidlineLeft;
            _lobbyCodeText.color = C_WARN;
        }

        private Text AddCompactVolumeControl(RectTransform parent, string label,
            UiAction decrease, UiAction increase)
        {
            var group = MkObj(label + "Volume", parent);
            var groupLayout = group.AddComponent<HorizontalLayoutGroup>();
            groupLayout.spacing = 2;
            groupLayout.childAlignment = TextAnchor.MiddleCenter;
            groupLayout.childControlWidth = true;
            groupLayout.childControlHeight = true;
            groupLayout.childForceExpandWidth = false;
            groupLayout.childForceExpandHeight = false;
            var groupElement = group.AddComponent<LayoutElement>();
            groupElement.preferredWidth = 176f;
            groupElement.minWidth = 176f;

            var labelObject = MkObj(label + "Label", group.GetComponent<RectTransform>());
            var labelElement = labelObject.AddComponent<LayoutElement>();
            labelElement.preferredWidth = 42f;
            labelElement.minWidth = 42f;
            var labelText = labelObject.AddComponent<Text>();
            labelText.font = GetFont();
            labelText.richText = false;
            labelText.fontSize = 11;
            labelText.alignment = TextAlignmentOptions.MidlineLeft;
            labelText.color = C_TEXT;
            labelText.text = label;

            var minus = MkBtn(group.GetComponent<RectTransform>(), "-", C_BTN, 26f, decrease);
            var minusElement = minus.GetComponent<LayoutElement>();
            minusElement.preferredWidth = 26f;
            minusElement.minWidth = 26f;

            var valueObject = MkObj(label + "Percent", group.GetComponent<RectTransform>());
            var valueElement = valueObject.AddComponent<LayoutElement>();
            valueElement.preferredWidth = 48f;
            valueElement.minWidth = 48f;
            var valueText = valueObject.AddComponent<Text>();
            valueText.font = GetFont();
            valueText.richText = false;
            valueText.fontSize = 11;
            valueText.alignment = TextAlignmentOptions.Midline;
            valueText.color = C_TEXT;

            var plus = MkBtn(group.GetComponent<RectTransform>(), "+", C_BTN, 26f, increase);
            var plusElement = plus.GetComponent<LayoutElement>();
            plusElement.preferredWidth = 26f;
            plusElement.minWidth = 26f;
            return valueText;
        }

        private void AdjustVoiceVolume(bool microphone, float delta)
        {
            var voice = _manager?.VoiceChat;
            if (voice == null) return;

            if (microphone)
            {
                voice.MicrophoneVolume = Mathf.Clamp(voice.MicrophoneVolume + delta, 0f, 2f);
                Plugin.LogDebug($"[Voice] Microphone send gain set to {Mathf.RoundToInt(voice.MicrophoneVolume * 100f)}%");
            }
            else
            {
                voice.StepReceiveGain(delta < 0f ? -1 : 1);
                Plugin.LogDebug($"[Voice] Local receive gain set to {voice.ReceiveGainLabel}");
            }
            RefreshVolumeLabels();
        }

        private void RefreshVolumeLabels()
        {
            var voice = _manager?.VoiceChat;
            if (voice == null) return;
            if (_micVolumeText != null)
                _micVolumeText.text = $"{Mathf.RoundToInt(voice.MicrophoneVolume * 100f)}%";
            if (_receiveVolumeText != null)
                _receiveVolumeText.text = voice.ReceiveGainLabel;
        }

        private const int TypedCodeLength = 8;

        private void BuildCodeEntry(RectTransform parent)
        {
            _codeEntryPanel = MkObj("CodeEntry", parent);
            var column = _codeEntryPanel.AddComponent<VerticalLayoutGroup>();
            column.spacing = 5; column.childControlWidth = true; column.childControlHeight = true;
            column.childForceExpandWidth = true; column.childForceExpandHeight = false;
            var panel = _codeEntryPanel.GetComponent<RectTransform>();
            _codeEntryText = AddLabel(panel, "", 24, TextAnchor.MiddleCenter, 34);
            _codeEntryText.color = C_ACCENT;
            foreach (string digits in new[] { "12345", "67890" })
            {
                var row = MkCodeRow(panel);
                foreach (char digit in digits)
                {
                    char d = digit;
                    MkBtn(row, d.ToString(), C_BTN, 42, () => { if (_typedCode.Length < TypedCodeLength) _typedCode += d; });
                }
            }
            var last = MkCodeRow(panel);
            MkBtn(last, "DELETE", C_BTN, 42, () =>
            {
                if (_typedCode.Length > 0) _typedCode = _typedCode.Substring(0, _typedCode.Length - 1);
            });
            MkBtn(last, "JOIN", C_JOIN, 42, () =>
            {
                if (_typedCode.Length != TypedCodeLength) { _manager.StatusMessage = $"A code has {TypedCodeLength} digits"; return; }
                if (_manager.IsRunning || _manager.IsJoining) return;
                string code = _typedCode;
                _typedCode = "";
                _codeEntryOpen = false;
                _manager.StatusMessage = "Joining from code...";
                _manager.Network?.JoinLobby(code);
            });
            _codeEntryPanel.SetActive(false);
        }

        private RectTransform MkCodeRow(RectTransform parent)
        {
            var row = MkObj("Row", parent);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 5; layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            row.AddComponent<LayoutElement>().preferredHeight = 42;
            return row.GetComponent<RectTransform>();
        }

        private void BuildScrollList(RectTransform parent, out GameObject panel,
            out ScrollRect scroll, out GameObject content, float height)
        {
            panel = MkObj("ScrollPanel", parent);
            var le = panel.AddComponent<LayoutElement>();
            if (height > 0) le.preferredHeight = height;
            le.flexibleHeight = 0;

            // RectMask2D clips without a visible image
            panel.AddComponent<RectMask2D>();

            scroll = panel.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            content = MkObj("Content", panel.GetComponent<RectTransform>());
            var cr = content.GetComponent<RectTransform>();
            cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1);
            cr.pivot = new Vector2(0.5f, 1); cr.sizeDelta = new Vector2(0, 0);

            var cl = content.AddComponent<VerticalLayoutGroup>();
            cl.spacing = 2; cl.padding = new RectOffset(0, 0, 1, 1);
            cl.childControlWidth = true; cl.childControlHeight = true;
            cl.childForceExpandWidth = true; cl.childForceExpandHeight = false;

            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = cr;
        }

        // --- Laser pointer ---

        private Transform _rightHand;
        private LineRenderer _laserLine;
        private GameObject _laserDot;
        private GameObject _laserObj;
        private bool _trigDown, _trigWas;
        private GameObject _hovered;

        private void SetupLaser()
        {
            try
            {
                _rightHand = FindHand();
                if (_rightHand == null) { Plugin.LogDebug("[MPUI] No right hand found yet"); return; }

                _laserObj = new GameObject("MP_Laser");
                _laserObj.transform.SetParent(transform);

                _laserLine = _laserObj.AddComponent<LineRenderer>();
                _laserLine.startWidth = 0.003f; _laserLine.endWidth = 0.001f;
                _laserLine.positionCount = 2; _laserLine.useWorldSpace = true;

                // The overlay shader draws the laser on top of the panel
                var mat = new Material(Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default"));
                mat.color = Color.white;
                mat.renderQueue = 4000;
                _laserLine.material = mat;
                _laserLine.startColor = Color.white;
                _laserLine.endColor = Color.white;
                _laserLine.sortingOrder = 200;

                _laserDot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _laserDot.name = "MP_Dot";
                _laserDot.transform.localScale = Vector3.one * 0.005f;
                _laserDot.transform.SetParent(transform);
                var col = _laserDot.GetComponent<Collider>();
                if (col) UnityEngine.Object.Destroy(col);
                var dotMat = new Material(Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default"));
                dotMat.color = Color.white;
                dotMat.renderQueue = 4000;
                _laserDot.GetComponent<Renderer>().material = dotMat;

                _laserDot.SetActive(false);
                _laserLine.enabled = false;

                if (EventSystem.current == null)
                {
                    var es = new GameObject("MP_EventSystem");
                    es.AddComponent<EventSystem>();
                    es.AddComponent<StandaloneInputModule>();
                }
                Plugin.LogDebug($"[MPUI] Laser on {_rightHand.name}");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[MPUI] Laser err: {ex.Message}"); }
        }

        private Transform FindHand()
        {
            try
            {
                if (CameraRig.TryFind(out _, out _, out var rh) && rh != null) return rh;
            } catch { }
            try
            {
                var bp = UnityEngine.Object.FindObjectOfType<BackpackControl>();
                if (bp?.rightHand != null) return bp.rightHand.transform;
            } catch { }
            try
            {
                foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>())
                {
                    string n = t.name.ToLower();
                    if (n.Contains("righthand") || n == "righthandanchor" || n.Contains("rightcontroller"))
                        return t;
                }
            } catch { }
            return null;
        }

        private void UpdateLaser()
        {
            if (_rightHand == null || _laserLine == null) return;

            _trigWas = _trigDown;
            _trigDown = ReadTrigger();
            bool pressed = _trigDown && !_trigWas;

            Vector3 origin = _rightHand.position;
            Vector3 dir = _rightHand.forward;
            bool hitUI = false;
            Vector3 hitPt = origin + dir * 5f;
            GameObject hitObj = null;

            var mainCanvasRect = _canvas != null ? _canvas.GetComponent<RectTransform>() : null;
            var modifiersRect = _modifiersPanel != null ? _modifiersPanel.GetComponent<RectTransform>() : null;
            if (TryRayToRectTransform(mainCanvasRect, origin, dir, out hitPt) ||
                TryRayToRectTransform(modifiersRect, origin, dir, out hitPt))
            {
                hitUI = true;
                hitObj = FindHitGraphic(hitPt);
            }

            if (hitUI)
            {
                _laserLine.enabled = true;
                _laserLine.SetPosition(0, origin);
                _laserLine.SetPosition(1, hitPt);
                _laserDot.SetActive(true);
                // Slightly in front of the panel
                _laserDot.transform.position = hitPt + (_canvas.GetComponent<RectTransform>().forward * 0.001f);
                DoHover(hitObj);

                if (pressed && hitObj != null)
                {
                    var btn = hitObj.GetComponentInParent<Button>();
                    if (btn != null && btn.interactable)
                    {
                        btn.onClick.Invoke();
                        _laserLine.startColor = _laserLine.endColor = Color.white;
                    }
                }
                else if (!_trigDown)
                {
                    _laserLine.startColor = Color.white;
                    _laserLine.endColor = Color.white;
                }
                DoThumbScroll();
            }
            else
            {
                _laserLine.enabled = false;
                _laserDot.SetActive(false);
                DoHover(null);
            }
        }

        private static bool TryRayToRectTransform(RectTransform rect, Vector3 origin, Vector3 direction, out Vector3 hitPoint)
        {
            hitPoint = origin + direction * 5f;
            if (rect == null) return false;

            var plane = new Plane(rect.forward, rect.position);
            if (!plane.Raycast(new Ray(origin, direction), out float distance) || distance <= 0f || distance >= 5f)
                return false;

            hitPoint = origin + direction * distance;
            Vector3 localPoint = rect.InverseTransformPoint(hitPoint);
            return rect.rect.Contains(new Vector2(localPoint.x, localPoint.y));
        }

        private bool ReadTrigger()
        {
            return XrInput.TryGetRightTrigger(out float value) && value > 0.5f;
        }

        private void DoThumbScroll()
        {
            ScrollRect active = null;
            if (_friendsScroll != null && _friendsPanel != null && _friendsPanel.activeInHierarchy)
                active = _friendsScroll;
            else if (_inviteFriendsScroll != null && _inviteFriendsPanel != null && _inviteFriendsPanel.activeInHierarchy)
                active = _inviteFriendsScroll;
            if (active == null) return;

            if (XrInput.TryGetRightStick(out Vector2 stick) && Mathf.Abs(stick.y) > 0.2f)
                active.verticalNormalizedPosition = Mathf.Clamp01(
                    active.verticalNormalizedPosition + stick.y * Time.deltaTime * 2f);
        }

        private GameObject FindHitGraphic(Vector3 wp)
        {
            var gs = _panelRoot.GetComponentsInChildren<Graphic>(false);
            GameObject best = null; float bestD = float.MaxValue;
            foreach (var g in gs)
            {
                if (!g.raycastTarget) continue;
                var lp = g.rectTransform.InverseTransformPoint(wp);
                if (!g.rectTransform.rect.Contains(new Vector2(lp.x, lp.y))) continue;
                float d = Vector3.Distance(wp, g.rectTransform.position);
                bool interactive = g.GetComponent<Button>() != null || g.GetComponentInParent<Button>() != null;
                if (interactive) d -= 100f;
                if (d < bestD) { bestD = d; best = g.gameObject; }
            }
            return best;
        }

        private void DoHover(GameObject obj)
        {
            if (_hovered != null && _hovered != obj && _hovered)
            {
                var p = _hovered.GetComponentInParent<Button>();
                if (p != null) SetButtonHover(p, false);
            }
            if (obj != null)
            {
                var b = obj.GetComponentInParent<Button>();
                if (b != null && b.interactable) SetButtonHover(b, true);
            }
            _hovered = obj;
        }

        private void SetButtonHover(Button button, bool hovered)
        {
            if (button == null) return;
            bool darkButton = button.colors.normalColor.grayscale < 0.5f;
            Color background = hovered ? C_HOVER : button.colors.normalColor;
            var image = button.GetComponent<Image>();
            if (image != null) image.color = background;

            var outline = button.GetComponent<Outline>();
            if (outline != null)
                outline.effectColor = hovered ? Color.white : (darkButton ? C_TEXT : Color.black);

            var label = button.GetComponentInChildren<Text>();
            if (label != null)
                label.color = hovered ? Color.white : (darkButton ? C_TEXT : Color.black);
        }

        // --- Refreshing ---

        private void RefreshUI()
        {
            if (_manager == null) return;
            bool running = _manager.IsRunning;
            bool host = _manager.IsHost;
            bool joining = _manager.IsJoining;

            if (_playerNameText != null)
                _playerNameText.text = _manager.Network?.GetPlayerName() ?? "";

            bool online = _manager.Network != null && _manager.Network.Kind == TransportKind.Online;

            if (!running && !joining)
            {
                if (_hostPlayerCapText != null) _hostPlayerCapText.text = _hostPlayerCap.ToString();
                if (_hostPrivacyButton != null)
                {
                    SetLabel(_hostPrivacyButton, online ? (_hostFriendsOnly ? "CODE ONLY" : "PUBLIC")
                        : _hostFriendsOnly ? "FRIENDS ONLY" : "INVITE ONLY");
                    _hostPrivacyButton.gameObject.SetActive(_manager.Network != null && _manager.Network.Kind != TransportKind.Wifi);
                }
                if (_enterCodeButton != null)
                {
                    bool typing = online && _codeEntryOpen;
                    SetLabel(_enterCodeButton, typing ? "CLOSE KEYPAD" : "ENTER CODE");
                    _enterCodeButton.gameObject.SetActive(online);
#if QUEST
                    _pasteJoinButton.gameObject.SetActive(false);
#endif
                    _codeEntryPanel.SetActive(typing);
                    _friendsPanel.SetActive(!typing);
                    _friendsHeaderText.gameObject.SetActive(!typing);
                    if (typing) _codeEntryText.text = _typedCode.PadRight(TypedCodeLength, '-');
                }
                if (_networkButton != null)
                {
                    SetLabel(_networkButton, $"NETWORK: {_manager.Network?.DisplayName.ToUpperInvariant()}");
                    _networkButton.interactable = _manager.CanSwitchTransport;
                }
            }

            if (_statusText != null)
            {
                string s = _manager.StatusMessage ?? string.Empty;

                if (s != _lastStatusMsg)
                {
                    _lastStatusMsg = s;
                    _statusSetTime = Time.realtimeSinceStartup;
                }

                // Goes away after 5 seconds
                if (!string.IsNullOrEmpty(s) && Time.realtimeSinceStartup - _statusSetTime > 5f)
                {
                    _manager.StatusMessage = "";
                    s = "";
                }

                if (_statusCard != null)
                    _statusCard.SetActive(!string.IsNullOrEmpty(s) || joining);

                if (running && !string.IsNullOrEmpty(s))
                {
                    _statusText.text = s;
                }
                else
                {
                    _statusText.text = !string.IsNullOrEmpty(s) ? s
                        : joining ? "CONNECTING TO LOBBY..."
                        : string.Empty;
                }

                if (s.IndexOf("joined", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("created", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _statusText.color = C_OK;
                else if (s.IndexOf("failed", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("left", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("disconnected", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("invalid", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("can't", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _statusText.color = C_ERR;
                else if (s.IndexOf("joining", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("creating", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("connecting", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _statusText.color = C_WARN;
                else
                    _statusText.color = C_TEXT;
            }

            if (_tutorialHint != null)
            {
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                bool inIntro = scene.IndexOf("Intro", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (inIntro)
                {
                    _tutorialHint.text = "COMPLETE NIGHT 0 BEFORE PLAYING MULTIPLAYER";
                    _tutorialHint.GetComponent<LayoutElement>().preferredHeight = 32;
                    _tutorialHint.gameObject.SetActive(true);
                }
                else
                {
                    _tutorialHint.GetComponent<LayoutElement>().preferredHeight = 0;
                    _tutorialHint.gameObject.SetActive(false);
                }
            }

            bool showNC = !running && !joining;
            bool showC = running && !joining;
            bool showJ = joining;

            if (_notConnectedPanel != null) _notConnectedPanel.SetActive(showNC);
            if (_connectedPanel != null) _connectedPanel.SetActive(showC);
            if (_joiningPanel != null) _joiningPanel.SetActive(showJ);
            if (_modifiersPanel != null) _modifiersPanel.SetActive(showC);

            if (showC)
            {
                var sync = _manager.PlayerSync;
                bool canEditModifiers = sync != null && sync.CanEditModifiers;
                bool isHome = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase);
                if (_readyDoorStatusText != null)
                {
                    _readyDoorStatusText.gameObject.SetActive(isHome);
                    _readyDoorStatusText.text = sync != null
                        ? $"READY: {sync.ReadyPlayerCount} / {sync.ReadyPlayerTotal}"
                        : "READY: 0 / 1";
                }
                if (_readyCancelButton != null)
                    _readyCancelButton.gameObject.SetActive(isHome && sync != null && sync.IsLocalReadyForNight);
                if (_escapeChargeModifierButton != null)
                {
                    SetLabel(_escapeChargeModifierButton, sync != null && sync.CooperativeEscapeChargingEnabled
                        ? "TEAM EXIT CHARGE: ON" : "TEAM EXIT CHARGE: OFF");
                    _escapeChargeModifierButton.interactable = canEditModifiers;
                }
                if (_escapeChargeDescription != null)
                    _escapeChargeDescription.text = sync == null || sync.CooperativeEscapeChargingEnabled
                        ? "Each living player must fill an equal share. Shares are recalculated if someone dies."
                        : "Any living player can fill the entire exit requirement for the team.";
                if (_individualHenryModifierButton != null)
                {
                    SetLabel(_individualHenryModifierButton, sync != null && sync.IndividualHenryEnabled
                        ? "INDIVIDUAL HENRY: ON" : "INDIVIDUAL HENRY: OFF");
                    _individualHenryModifierButton.interactable = canEditModifiers;
                }
                if (_gauntletModifierButton != null)
                {
                    SetLabel(_gauntletModifierButton, "MODE: " + GetGameModeDisplayName(sync?.ActiveGameModeId));
                    _gauntletModifierButton.interactable = canEditModifiers;
                }
                if (_gameModeDescription != null)
                    _gameModeDescription.text = GetGameModeDescription(sync?.ActiveGameModeId);
                if (_gauntletWipeRuleButton != null)
                {
                    SetLabel(_gauntletWipeRuleButton, sync != null && sync.GauntletWipeOnAnyDeath
                        ? "WIPE RULE: ANY DEATH" : "WIPE RULE: ALL PLAYERS DEAD");
                    _gauntletWipeRuleButton.interactable = canEditModifiers;
                    _gauntletWipeRuleButton.gameObject.SetActive(sync != null && sync.GauntletEnabled);
                }
                if (_gauntletWipeRuleDescription != null)
                {
                    _gauntletWipeRuleDescription.text = sync != null && sync.GauntletWipeOnAnyDeath
                        ? "Any death ends the run. Living teammates see that death jumpscare, then restart at Night 1."
                        : "Deaths turn players into ghosts; living teammates continue. Restart at Night 1 when no living players remain.";
                    _gauntletWipeRuleDescription.gameObject.SetActive(sync != null && sync.GauntletEnabled);
                }
                if (_ghostVoicePolicyButton != null)
                {
                    SetLabel(_ghostVoicePolicyButton, sync != null && sync.GhostVoiceToLivingEnabled
                        ? "GHOST VOICE: EVERYONE" : "GHOST VOICE: GHOSTS ONLY");
                    _ghostVoicePolicyButton.interactable = canEditModifiers;
                }
                if (_ghostVoicePolicyDescription != null)
                    _ghostVoicePolicyDescription.text = sync == null || sync.GhostVoiceToLivingEnabled
                        ? "All players can hear ghost players."
                        : "Living players cannot hear ghosts. Ghosts can still hear living players.";
                if (_connectedPlayersText != null)
                {
                    int total = (_manager.Network?.ConnectedPeerCount ?? 0) + 1;
                    _connectedPlayersText.text = host
                        ? $"HOST  •  {total} CONNECTED"
                        : $"GUEST  •  {total} CONNECTED";
                }

                if (_lobbyCodePanel != null) _lobbyCodePanel.SetActive(host);
                if (_inviteFriendsPanel != null) _inviteFriendsPanel.SetActive(host);
                if (_inviteHeaderText != null) _inviteHeaderText.gameObject.SetActive(host);

                if (_showLobbyCode && _lobbyCodeText != null)
                {
                    _lobbyCodeText.text = _manager.Network?.GetLobbyId() ?? "";
                    _lobbyCodeText.gameObject.SetActive(true);
                }
                else if (_lobbyCodeText != null)
                    _lobbyCodeText.gameObject.SetActive(false);

                if (_showCodeButton != null)
                    SetLabel(_showCodeButton, _showLobbyCode ? "HIDE CODE" : "SHOW CODE");

                if (_voiceToggleButton != null)
                {
                    bool voiceOn = _manager.VoiceChat?.Enabled ?? false;
                    SetLabel(_voiceToggleButton, voiceOn ? "MIC: ON" : "MIC: OFF");
                }

                RefreshVolumeLabels();

                if (_micInfoText != null)
                {
#if QUEST
                    string micName = "Headset microphone";
#else
                    string micName = "Default";
                    var devices = Microphone.devices;
                    if (devices != null && devices.Length > 0)
                        micName = devices[0];
#endif
                    _micInfoText.text = $"INPUT: {micName}";
                }
            }
        }

        private void UpdateReadyDoorDisplay()
        {
            var manager = _manager;
            var sync = manager?.PlayerSync;
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (!string.Equals(_readyDoorSceneName, sceneName, StringComparison.Ordinal))
            {
                // Treat every scene entry as a new placement. In particular,
                // recalculate from the current camera when returning to Home.
                if (_readyDoorLabelRoot != null) Destroy(_readyDoorLabelRoot);
                _readyDoorLabelRoot = null;
                _readyDoorCanvas = null;
                _readyDoorText = null;
                _readyDoorTarget = null;
                _readyDoorSceneName = sceneName;
                _nextReadyDoorSearch = 0f;
                Plugin.LogDebug($"[Ready] Scene changed to {sceneName}; ready-door label placement will be refreshed");
            }
            bool inHome = sceneName.Equals("Home", StringComparison.OrdinalIgnoreCase);
            bool shouldShow = inHome && manager?.Network != null && manager.Network.IsRunning &&
                manager.Network.IsInLobby && sync != null && !sync.GauntletWipeInProgress;
            if (!shouldShow)
            {
                if (_readyDoorLabelRoot != null) Destroy(_readyDoorLabelRoot);
                _readyDoorLabelRoot = null;
                _readyDoorCanvas = null;
                _readyDoorText = null;
                _readyDoorTarget = null;
                return;
            }

            if (_readyDoorTarget == null && Time.realtimeSinceStartup >= _nextReadyDoorSearch)
            {
                _nextReadyDoorSearch = Time.realtimeSinceStartup + 1f;
                _readyDoorTarget = UnityEngine.Object.FindObjectOfType<doorSceneChange>();
            }
            if (_readyDoorTarget == null) return;

            if (_readyDoorLabelRoot == null)
            {
                _readyDoorLabelRoot = UiObject.Create("Crawlspace2MP_ReadyDoorLabel");
                _readyDoorCanvas = _readyDoorLabelRoot.AddComponent<Canvas>();
                _readyDoorCanvas.renderMode = RenderMode.WorldSpace;
                _readyDoorCanvas.overrideSorting = true;
                _readyDoorCanvas.sortingOrder = 100;
                var canvasRect = _readyDoorLabelRoot.GetComponent<RectTransform>();
                canvasRect.sizeDelta = new Vector2(360f, 84f);
                canvasRect.localScale = Vector3.one * 0.0008f;

                var textObject = UiObject.Create("ReadyText");
                textObject.AddComponent<CanvasRenderer>();
                textObject.transform.SetParent(_readyDoorLabelRoot.transform, false);
                var textRect = textObject.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(8f, 4f);
                textRect.offsetMax = new Vector2(-8f, -4f);
                _readyDoorText = textObject.AddComponent<TextMeshProUGUI>();
                _readyDoorText.font = GetGameFontAsset();
                _readyDoorText.fontSize = 20f;
                _readyDoorText.richText = false;
                _readyDoorText.fontSizeMin = 12f;
                _readyDoorText.fontSizeMax = 20f;
                _readyDoorText.enableAutoSizing = true;
                _readyDoorText.fontStyle = FontStyles.Normal;
                _readyDoorText.alignment = TextAlignmentOptions.Center;
                _readyDoorText.color = Color.white;
                _readyDoorText.enableWordWrapping = false;
                _readyDoorText.overflowMode = TextOverflowModes.Truncate;

                var doorCollider = _readyDoorTarget.GetComponent<Collider>();
                if (doorCollider == null) doorCollider = _readyDoorTarget.GetComponentInChildren<Collider>();
                Bounds bounds = doorCollider != null
                    ? doorCollider.bounds
                    : new Bounds(_readyDoorTarget.transform.position, Vector3.one);
                var camera = Camera.main;
                var headCollider = GorillaPlayer.Instance != null
                    ? GorillaPlayer.Instance.headCollider
                    : null;
                Vector3 viewPosition = headCollider != null
                    ? headCollider.transform.position
                    : camera != null ? camera.transform.position : bounds.center - _readyDoorTarget.transform.forward;
                Vector3 playerFromDoor = viewPosition - bounds.center;
                playerFromDoor.y = 0f;
                // The serialized trigger is rotated sideways relative to the
                // physical Home doorway. Use the player's approach axis instead.
                Vector3 towardsPlayer;
                if (playerFromDoor.sqrMagnitude < 0.01f)
                {
                    towardsPlayer = -_readyDoorTarget.transform.forward;
                    towardsPlayer.y = 0f;
                    if (towardsPlayer.sqrMagnitude < 0.01f) towardsPlayer = Vector3.forward;
                    towardsPlayer.Normalize();
                }
                else if (Mathf.Abs(playerFromDoor.x) > Mathf.Abs(playerFromDoor.z))
                    towardsPlayer = playerFromDoor.x >= 0f ? Vector3.right : Vector3.left;
                else
                    towardsPlayer = playerFromDoor.z >= 0f ? Vector3.forward : Vector3.back;

                // Keep the sign centered laterally. Using ClosestPoint with the
                // camera's full direction moved it sideways as the camera shifted.
                float normalExtent = Mathf.Abs(towardsPlayer.x) * bounds.extents.x +
                    Mathf.Abs(towardsPlayer.y) * bounds.extents.y +
                    Mathf.Abs(towardsPlayer.z) * bounds.extents.z;
                Vector3 position = bounds.center + towardsPlayer * (normalExtent + 0.15f);
                _readyDoorLabelRoot.transform.position = position;
                // The text is a fixed world-space sign for this Home visit. Aim
                // The canvas is not parented, so its front normal must point
                // toward the actual tracked head to keep the text readable.
                _readyDoorLabelRoot.transform.rotation = Quaternion.LookRotation(-towardsPlayer, Vector3.up);
                Plugin.LogDebug($"[Ready] Created door text using '{(_readyDoorText.font != null ? _readyDoorText.font.name : "TMP default")}', door='{_readyDoorTarget.name}', boundsCenter={bounds.center}, boundsExtents={bounds.extents}, headPosition={viewPosition}, cameraPosition={(camera != null ? camera.transform.position.ToString() : "missing")}, position={position}, side={towardsPlayer}, canvasNormal={_readyDoorLabelRoot.transform.forward}");
            }

            if (_readyDoorText != null && sync != null)
            {
                _readyDoorText.text = sync.AllPlayersReadyForNight
                    ? "ALL PLAYERS READY"
                    : sync.IsLocalReadyForNight && !sync.IsLocalReadyConfirmed
                        ? "SENDING READY..."
                    : sync.IsLocalReadyForNight
                        ? $"{sync.ReadyPlayerCount} / {sync.ReadyPlayerTotal} READY"
                        : $"{sync.ReadyPlayerCount} / {sync.ReadyPlayerTotal} READY\nTOUCH DOOR TO READY";
            }
        }

        // --- Friends list ---

        private void RefreshFriendsList()
        {
            _lastFriendsRefresh = Time.realtimeSinceStartup;
            if (_manager?.Network == null) return;
            var kind = _manager.Network.Kind;
            bool steamFriends = kind == TransportKind.Steam, viaInternet = kind == TransportKind.Online;

            if (_friendsScrollContent != null)
            {
                foreach (var e in _friendEntries) if (e != null) Destroy(e);
                _friendEntries.Clear();

                var playing = _manager.Network.GetJoinableGames();
                if (_friendsHeaderText != null)
                {
                    string heading = steamFriends ? "FRIENDS PLAYING" : viaInternet ? "PUBLIC GAMES" : "GAMES ON YOUR WI-FI";
                    _friendsHeaderText.text = playing.Count > 0 ? $"{heading}  /  {playing.Count}" : heading;
                }

                if (playing.Count == 0)
                {
                    var empty = MkObj("Empty", _friendsScrollContent.GetComponent<RectTransform>());
                    empty.AddComponent<LayoutElement>().preferredHeight = 44;
                    var t = empty.AddComponent<Text>();
                    t.font = GetFont(); t.fontSize = 14;
                    t.richText = false;
                    t.alignment = TextAlignmentOptions.Midline; t.color = C_DIM;
                    t.text = steamFriends ? "No friends playing Crawlspace 2"
                        : viaInternet ? "No public games right now. Host one, or enter a friend's code" : "Searching for games on this network...";
                    _friendEntries.Add(empty);
                }
                else
                {
                    for (int i = 0; i < playing.Count; i++)
                        _friendEntries.Add(MkFriendRow(playing[i], i % 2 == 1, false,
                            _friendsScrollContent.GetComponent<RectTransform>()));
                }
            }

            if (_inviteFriendsContent != null && _manager.IsRunning && _manager.IsHost)
            {
                foreach (var e in _inviteEntries) if (e != null) Destroy(e);
                _inviteEntries.Clear();

                var online = _manager.Network.GetInvitablePlayers();
                if (_inviteHeaderText != null)
                    _inviteHeaderText.text = steamFriends ? $"INVITE FRIENDS  /  {online.Count} ONLINE" : "PLAYERS JOIN FROM THEIR OWN MENU";

                if (online.Count == 0)
                {
                    var empty = MkObj("Empty", _inviteFriendsContent.GetComponent<RectTransform>());
                    empty.AddComponent<LayoutElement>().preferredHeight = 44;
                    var t = empty.AddComponent<Text>();
                    t.font = GetFont(); t.fontSize = 14;
                    t.richText = false;
                    t.alignment = TextAlignmentOptions.Midline; t.color = C_DIM;
                    t.text = steamFriends ? "No friends online"
                        : viaInternet ? "Send your friends the code (SHOW CODE)" : "This game shows up on every device on this Wi-Fi";
                    _inviteEntries.Add(empty);
                }
                else
                {
                    for (int i = 0; i < online.Count; i++)
                        _inviteEntries.Add(MkFriendRow(online[i], i % 2 == 1, true,
                            _inviteFriendsContent.GetComponent<RectTransform>()));
                }
            }
        }

        private GameObject MkFriendRow(JoinableGame friend, bool alt,
            bool inviteMode, RectTransform parent)
        {
            var entry = MkObj($"F_{friend.Name}", parent);
            entry.AddComponent<LayoutElement>().preferredHeight = 40;
            entry.AddComponent<Image>().color = alt ? C_ROW_ALT : C_ROW;

            var row = entry.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8; row.padding = new RectOffset(12, 10, 3, 3);
            row.childControlWidth = true; row.childControlHeight = true;
            row.childForceExpandWidth = false; row.childForceExpandHeight = true;

            var nameObj = MkObj("Name", entry.GetComponent<RectTransform>());
            nameObj.AddComponent<LayoutElement>().flexibleWidth = 1;
            var nameText = nameObj.AddComponent<Text>();
            nameText.font = GetFont(); nameText.fontSize = 16;
            nameText.richText = false;
            nameText.enableWordWrapping = false;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            nameText.text = friend.Name;

            var stObj = MkObj("St", entry.GetComponent<RectTransform>());
            stObj.AddComponent<LayoutElement>().preferredWidth = 92;
            var stText = stObj.AddComponent<Text>();
            stText.font = GetFont(); stText.fontSize = 13; stText.color = C_DIM;
            stText.richText = false;
            stText.enableWordWrapping = false;
            stText.overflowMode = TextOverflowModes.Ellipsis;
            stText.alignment = TextAlignmentOptions.MidlineLeft;

            if (inviteMode)
            {
                nameText.color = friend.IsInGame ? C_OK : C_TEXT;
                stText.text = friend.IsInGame ? "In Game" : "Online";

                ulong fid = friend.PlayerId;
                string fname = friend.Name;
                bool recent = _inviteSentTime.ContainsKey(fid) &&
                    (Time.realtimeSinceStartup - _inviteSentTime[fid]) < 10f;

                var btn = MkBtn(entry.GetComponent<RectTransform>(),
                    recent ? "SENT" : "INVITE", C_INVITE, 34, () =>
                    {
                        bool ok = _manager.Network.InvitePlayer(fid);
                        if (ok) { _inviteSentTime[fid] = Time.realtimeSinceStartup; _manager.StatusMessage = $"Invited {fname}"; }
                        else _manager.StatusMessage = $"Failed to invite {fname}";
                    });
                btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 96;
                if (recent) btn.interactable = false;
            }
            else
            {
                nameText.color = friend.IsJoinable ? C_OK : C_TEXT;
                stText.text = friend.Status;

                if (friend.IsJoinable)
                {
                    ulong lid = friend.LobbyId;
                    string fname = friend.Name;
                    var btn = MkBtn(entry.GetComponent<RectTransform>(),
                        "JOIN", C_JOIN, 34, () =>
                        {
                            _manager.Network?.JoinLobby(lid.ToString());
                            _manager.StatusMessage = $"Joining {fname}...";
                        });
                    btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 96;
                }
            }
            return entry;
        }

        // --- Helpers ---

        private GameObject MkObj(string name, RectTransform parent)
        {
            var o = UiObject.Create(name);
            o.transform.SetParent(parent, false);
            return o;
        }

        private GameObject MkPanel(RectTransform parent, string name)
        {
            var p = MkObj(name, parent);
            var vl = p.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 2; vl.childControlWidth = true; vl.childControlHeight = true;
            vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
            return p;
        }

        private Text MkText(string name, RectTransform parent, string text, int size, TextAnchor align)
        {
            var o = MkObj(name, parent);
            var t = o.AddComponent<Text>();
            t.font = GetFont(); t.fontSize = size; t.alignment = ToTMPAlignment(align);
            t.richText = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.text = text; t.color = C_TEXT;
            return t;
        }

        private Text AddLabel(RectTransform parent, string text, int size, TextAnchor align, float h)
        {
            var o = MkObj("Lbl", parent);
            o.AddComponent<LayoutElement>().preferredHeight = h;
            var t = o.AddComponent<Text>();
            t.font = GetFont(); t.fontSize = size; t.alignment = ToTMPAlignment(align);
            t.richText = false;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Truncate;
            t.text = text; t.color = C_TEXT;
            return t;
        }

        private void AddLine(RectTransform parent)
        {
            var o = MkObj("Line", parent);
            o.AddComponent<LayoutElement>().preferredHeight = 1;
            o.AddComponent<Image>().color = C_LINE;
        }

        private void AddFrameEdge(RectTransform parent, string name, Vector2 anchorMin,
            Vector2 anchorMax, Vector2 pivot, Vector2 size, Vector2 position)
        {
            var edge = MkObj(name, parent);
            var rect = edge.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin; rect.anchorMax = anchorMax;
            rect.pivot = pivot; rect.sizeDelta = size; rect.anchoredPosition = position;
            var image = edge.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
        }

        private Button MkBtn(RectTransform parent, string label, Color bg, float h,
            UiAction click)
        {
            var o = MkObj("Btn", parent);
            o.AddComponent<LayoutElement>().preferredHeight = h;
            var img = o.AddComponent<Image>(); img.color = bg;
            var outline = o.AddComponent<Outline>();
            outline.effectColor = bg.grayscale > 0.5f ? Color.black : Color.white;
            outline.effectDistance = Vector2.one;

            var btn = o.AddComponent<Button>(); btn.targetGraphic = img;
            var c = btn.colors;
            c.normalColor = bg;
            c.highlightedColor = bg;
            c.pressedColor = bg;
            c.selectedColor = bg;
            c.disabledColor = bg;
            btn.colors = c;

            var tObj = MkObj("L", o.GetComponent<RectTransform>());
            Fill(tObj);
            var t = tObj.AddComponent<Text>();
            t.font = GetFont(); t.fontSize = h >= 48 ? 18 : h >= 34 ? 15 : 14;
            t.richText = false;
            t.alignment = TextAlignmentOptions.Midline;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.color = bg.grayscale > 0.5f ? Color.black : Color.white;
            t.text = label;

            btn.onClick.AddListener(click);
            return btn;
        }

        private void SetLabel(Button b, string s)
        {
            var t = b?.GetComponentInChildren<Text>();
            if (t != null) t.text = s;
        }

        private static string GetGameModeDisplayName(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "builtin.standard") return "STANDARD";
            if (id == "builtin.gauntlet") return "GAUNTLET";
            foreach (var mode in GameModeAPI.RegisteredModes)
                if (string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase)) return mode.DisplayName.ToUpperInvariant();
            return "UNAVAILABLE";
        }

        private static string GetGameModeDescription(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "builtin.standard")
                return "Standard rules. Select a mode to change the session rules for everyone.";
            if (id == "builtin.gauntlet")
                return "Start at Night 1 and unlock each next night by escaping. Session progress does not overwrite campaign progress.";
            foreach (var mode in GameModeAPI.RegisteredModes)
                if (string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase)) return mode.Description ?? string.Empty;
            return "This mode is not installed. Install the same mode plugin as the host.";
        }

        private void Fill(GameObject o)
        {
            var r = o.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private TMP_FontAsset GetFont()
        {
            var font = GetGameFontAsset();
            if (font == null && !_fontFallbackLogged)
            {
                Plugin.Log.LogWarning("[UI] ARCADECLASSIC was not found; TMP default font will be used for multiplayer UI");
                _fontFallbackLogged = true;
            }
            return font != null ? font : TMP_Settings.defaultFontAsset;
        }

        private void ApplyLoadedGameFont()
        {
            if (_cachedGameFontAsset != null || _panelRoot == null) return;
            var font = GetGameFontAsset();
            if (font == null) return;
            foreach (var text in _panelRoot.GetComponentsInChildren<Text>(true))
                text.font = font;
            Plugin.LogDebug($"[UI] Applied game font '{font.name}' to multiplayer menu");
        }

        private static TextAlignmentOptions ToTMPAlignment(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Midline;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.MidlineRight;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Midline;
            }
        }

        private TMP_FontAsset GetGameFontAsset()
        {
            // Prefer the game's arcade font and use its bundled dynamic fallback for
            // characters such as underline and international Steam names.
            if (_cachedGameFontAsset != null) return _cachedGameFontAsset;

            var loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            foreach (var loadedFont in loadedFonts)
            {
                if (loadedFont != null && loadedFont.name.IndexOf("ARCADECLASSIC", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _cachedGameFontAsset = loadedFont;
                    EnsureUnicodeFallback(loadedFont);
                    return loadedFont;
                }
            }

            if (_exitDoorFontAsset != null &&
                _exitDoorFontAsset.name.IndexOf("ARCADECLASSIC", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _cachedGameFontAsset = _exitDoorFontAsset;
                EnsureUnicodeFallback(_cachedGameFontAsset);
                return _cachedGameFontAsset;
            }

            return null;
        }

        private static void EnsureUnicodeFallback(TMP_FontAsset primaryFont)
        {
            if (primaryFont == null) return;

            try
            {
                var fallbacks = primaryFont.fallbackFontAssetTable;
                if (fallbacks != null)
                {
                    foreach (var fallback in fallbacks)
                    {
                        if (fallback != null && fallback.name.IndexOf("LiberationSans SDF - Fallback", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _bundledUnicodeFallbackFontAsset = fallback;
                            return;
                        }
                    }
                }

                if (_bundledUnicodeFallbackFontAsset == null && !_bundledFallbackLookupAttempted)
                {
                    _bundledFallbackLookupAttempted = true;
                    var loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                    foreach (var loadedFont in loadedFonts)
                    {
                        if (loadedFont != null && loadedFont.name.IndexOf("LiberationSans SDF - Fallback", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _bundledUnicodeFallbackFontAsset = loadedFont;
                            break;
                        }
                    }

                    if (_bundledUnicodeFallbackFontAsset == null)
                        _bundledUnicodeFallbackFontAsset = Resources.Load<TMP_FontAsset>("fonts & materials/LiberationSans SDF - Fallback");
                }

                if (_bundledUnicodeFallbackFontAsset == null)
                {
                    if (!_bundledFallbackWarningLogged)
                    {
                        _bundledFallbackWarningLogged = true;
                        Plugin.Log.LogWarning("[UI] Game-bundled TMP Unicode fallback font was not found; unsupported ARCADECLASSIC glyphs may be missing");
                    }
                    return;
                }

                if (fallbacks == null)
                {
#if QUEST
                    fallbacks = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
#else
                    fallbacks = new List<TMP_FontAsset>();
#endif
                    primaryFont.fallbackFontAssetTable = fallbacks;
                }
                if (!fallbacks.Contains(_bundledUnicodeFallbackFontAsset))
                    fallbacks.Insert(0, _bundledUnicodeFallbackFontAsset);

                // This game asset is dynamic but ships with a single small atlas. Allow
                // TMP to add further atlases if player names use many different glyphs.
                _bundledUnicodeFallbackFontAsset.isMultiAtlasTexturesEnabled = true;
                Plugin.LogDebug("[UI] Added the game's dynamic LiberationSans fallback for glyphs it supports");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[UI] Could not configure the bundled arcade-font fallback: {e.GetType().Name}: {e.Message}");
            }
        }

        public static void CaptureExitDoorFont(Component exitLabel)
        {
            if (exitLabel == null) return;
            var exitText = exitLabel.GetComponent<TMP_Text>();
            if (exitText == null || exitText.font == null || _exitDoorFontAsset == exitText.font) return;

            _exitDoorFontAsset = exitText.font;
            Plugin.LogDebug($"[Ready] Captured exit-door TMP font '{_exitDoorFontAsset.name}' for the ready indicator");
        }

        protected override void OnDestroy()
        {
            if (_panelRoot) Destroy(_panelRoot);
            if (_laserObj) Destroy(_laserObj);
            if (_laserDot) Destroy(_laserDot);
        }
    }
}
