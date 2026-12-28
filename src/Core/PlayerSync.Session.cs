using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public class LobbyPlayer
    {
        public ulong Id;
        public string Name;
        public bool IsLocal, IsHost, IsReady;
        public PlayerColor Color;
    }

    public partial class PlayerSync
    {
        public void SetCooperativeEscapeChargingEnabled(bool enabled)
        {
            if (!CanEditModifiers || _cooperativeEscapeChargingEnabled == enabled) return;
            _cooperativeEscapeChargingEnabled = enabled;
            ResetExitDoorProgress();
            SendModifierSettings();
        }

        public bool SetLocalDoorReady(bool ready)
        {
            if (_network == null || !_network.IsRunning || !_network.IsInLobby ||
                !SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase) ||
                _gauntletWipeInProgress)
                return false;

            if (_localReadyForNight == ready)
            {
                if (ready && _network.IsHost) TryStartNightWhenReady();
                return true;
            }
            _localReadyForNight = ready;

            if (_network.IsHost)
            {
                _localReadyConfirmed = ready;
                if (!ready) _nightStartRequested = false;
                SendReadyStatus();
                if (ready) TryStartNightWhenReady();
            }
            else
            {
                _localReadyConfirmed = false;
                SendReadyRequest(ready);
            }

            Plugin.Log.LogInfo($"[Ready] Local player {(ready ? "ready" : "not ready")} for night selection {calenderControl.nightSelected}");
            return true;
        }

        /// <summary>Everyone in the lobby and whether they are ready, starting with the local player.</summary>
        public List<LobbyPlayer> GetLobbyPlayers()
        {
            var players = new List<LobbyPlayer>();
            if (_network == null || !_network.IsRunning) return players;
            players.Add(new LobbyPlayer { Id = _network.LocalPlayerId, Name = _network.GetPlayerName(), IsLocal = true, IsHost = _network.IsHost, IsReady = _localReadyForNight, Color = LocalColor });
            foreach (int peerId in _connectedPeerIds)
                players.Add(new LobbyPlayer
                {
                    Id = _network.GetPeerPlayerId(peerId),
                    Color = ColorOf(_network.GetPeerPlayerId(peerId)),
                    Name = _network.GetPeerName(peerId),
                    IsHost = _network.IsPeerHost(peerId),
                    IsReady = _network.IsHost ? _readyPeers.Contains(peerId) : _remoteReadyPlayers.Contains(_network.GetPeerPlayerId(peerId))
                });
            return players;
        }

        public void ResetDoorReadyState()
        {
            ClearDoorReadyState(broadcast: false);
        }

        private void HandleReadyRequest(int peerId, PacketReader reader)
        {
            if (_network == null || !_network.IsHost ||
                reader.AvailableBytes < 5 ||
                !SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase) ||
                !_connectedPeerIds.Contains(peerId) || !_remotePlayers.ContainsKey(peerId))
                return;

            int requestedNight = reader.GetInt();
            bool ready = reader.GetBool();
            if (calenderControl.nightSelected <= 0 ||
                (requestedNight != 0 && requestedNight != calenderControl.nightSelected))
                return;

            if (ready) _readyPeers.Add(peerId);
            else _readyPeers.Remove(peerId);
            SendReadyStatus();
            Plugin.Log.LogInfo($"[Ready] Peer {peerId} {(ready ? "ready" : "not ready")} ({ReadyPlayerCount}/{ReadyPlayerTotal})");
            if (ready) TryStartNightWhenReady();
        }

        private void SendReadyStatus(int peerId = -1)
        {
            if (_network == null || !_network.IsRunning || !_network.IsHost) return;
            if (peerId >= 0)
            {
                SendReadyStatusToPeer(peerId);
                return;
            }
            foreach (int connectedPeer in _connectedPeerIds)
                SendReadyStatusToPeer(connectedPeer);
        }

        private void SendReadyStatusToPeer(int peerId)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.ReadyStatus);
            _writer.Put(ReadyPlayerCount);
            _writer.Put(ReadyPlayerTotal);
            _writer.Put(calenderControl.nightSelected);
            _writer.Put(_readyPeers.Contains(peerId));
            _writer.Put((byte)ReadyPlayerCount);
            if (_localReadyForNight) _writer.Put((long)_network.LocalPlayerId);
            foreach (int readyPeer in _readyPeers) _writer.Put((long)_network.GetPeerPlayerId(readyPeer));
            byte[] data = _writer.GetBytes();
            _network.SendTo(peerId, data, true);
        }

        private void HandleReadyStatus(PacketReader reader)
        {
            if (_network == null || _network.IsHost || reader.AvailableBytes < 13) return;
            int readyCount = reader.GetInt();
            int totalCount = reader.GetInt();
            int night = reader.GetInt();
            bool localReadyAccepted = reader.GetBool();
            _remoteReadyPlayers.Clear();
            for (int left = reader.AvailableBytes > 0 ? reader.GetByte() : 0; left > 0 && reader.AvailableBytes >= 8; left--)
                _remoteReadyPlayers.Add((ulong)reader.GetLong());
            bool nightChanged = _remoteReadyNight != night;
            if (nightChanged)
            {
                _localReadyForNight = false;
                _localReadyConfirmed = false;
                _remoteReadyNight = night;
            }
            _remoteReadyCount = Mathf.Clamp(readyCount, 0, 10);
            _remoteReadyTotal = Mathf.Clamp(totalCount, 1, 10);
            if (night > 0 && calenderControl.nightSelected != night)
            {
                calenderControl.nightSelected = night;
                var calendar = Object.FindObjectOfType<calenderControl>();
                if (calendar != null) calendar.setNightText();
            }

            if (localReadyAccepted)
            {
                _localReadyForNight = true;
                _localReadyConfirmed = true;
            }
            else if (!nightChanged && _localReadyConfirmed)
            {
                _localReadyForNight = false;
                _localReadyConfirmed = false;
            }
        }

        private void SendReadyRequest(bool ready)
        {
            if (_network == null || _network.IsHost) return;
            _writer.Reset();
            _writer.Put(MpPacketType.ReadyRequest);
            _writer.Put(calenderControl.nightSelected);
            _writer.Put(ready);
            byte[] data = _writer.GetBytes();
            foreach (int peerId in _connectedPeerIds)
            {
                if (_network.IsPeerHost(peerId))
                {
                    _network.SendTo(peerId, data, true);
                    _lastReadyRequestTime = Time.realtimeSinceStartup;
                    break;
                }
            }
        }

        private void RetryReadyRequestIfNeeded()
        {
            if (_network == null || _network.IsHost || !_localReadyForNight || _localReadyConfirmed ||
                !_network.IsRunning || !SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase) ||
                Time.realtimeSinceStartup - _lastReadyRequestTime < 1f)
                return;
            _lastReadyRequestTime = Time.realtimeSinceStartup;
            SendReadyRequest(true);
        }

        private void ClearDoorReadyState(bool broadcast)
        {
            _readyPeers.Clear();
            _remoteReadyPlayers.Clear();
            _localReadyForNight = false;
            _localReadyConfirmed = false;
            _remoteReadyCount = 0;
            _remoteReadyNight = calenderControl.nightSelected;
            _nightStartRequested = false;
            _lastReadyRequestTime = 0f;
            if (broadcast && _network != null && _network.IsHost)
                SendReadyStatus();
        }

        private void TryStartNightWhenReady()
        {
            if (_nightStartRequested || !_network.IsHost || !AllPlayersReadyForNight ||
                calenderControl.nightSelected <= 0 ||
                !SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase))
                return;

            _nightStartRequested = true;
            if (!StartNightFromReadyDoor())
            {
                _nightStartRequested = false;
                Plugin.Log.LogWarning("[Ready] Everyone is ready, but the night door could not start the selected night");
            }
        }

        private bool StartNightFromReadyDoor()
        {
            var door = Object.FindObjectOfType<doorSceneChange>();
            if (door == null) return false;

            door.loadSelectedNight();
            string sceneName = door.scenename;
            if (string.IsNullOrWhiteSpace(sceneName) || !sceneName.StartsWith("Night", StringComparison.OrdinalIgnoreCase))
                return false;

            if (door.MTC == null)
            {
                Plugin.Log.LogWarning("[Ready] The vanilla door transition controller is missing");
                return false;
            }

            _writer.Reset();
            _writer.Put(MpPacketType.ReadyNightStart);
            _writer.Put(sceneName);
            _writer.Put(calenderControl.nightSelected);
            SendToAllPeers(true);

            return BeginReadyNightTransition(sceneName, calenderControl.nightSelected);
        }

        private void HandleReadyNightStart(int peerId, PacketReader reader)
        {
            if (_network.IsHost || !_network.IsPeerHost(peerId)) return;

            string sceneName = reader.GetString();
            int night = reader.GetInt();
            if (!sceneName.StartsWith("Night", StringComparison.OrdinalIgnoreCase) || night <= 0)
            {
                Plugin.Log.LogWarning($"[Ready] Rejected invalid host night transition: scene='{sceneName}', night={night}");
                return;
            }

            BeginReadyNightTransition(sceneName, night);
        }

        private bool BeginReadyNightTransition(string sceneName, int night)
        {
            if (!SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase))
            {
                Plugin.Log.LogWarning($"[Ready] Ignored night transition for {sceneName}; current scene is {SceneManager.GetActiveScene().name}");
                return false;
            }

            var door = Object.FindObjectOfType<doorSceneChange>();
            var movement = door != null ? door.MTC : null;
            if (movement == null)
            {
                Plugin.Log.LogError("[Ready] Cannot start vanilla door transition because MoveTypeController is missing");
                return false;
            }

            calenderControl.nightSelected = night;
            // Like the game does here. Otherwise the hint at Home stays on paintings after one has killed the player.
            homePainting.lastDeathID = 0;
            IsLoadingFromSync = true;
            _lastScene = "Home";
            movement.startLeaveCour(sceneName);
            Plugin.LogDebug($"[Ready] Running vanilla fade and door sound before loading {sceneName}");
            return true;
        }

        public void SetIndividualHenryEnabled(bool enabled)
        {
            if (!CanEditModifiers || _individualHenryEnabled == enabled) return;
            _individualHenryEnabled = enabled;
            SendModifierSettings();
        }

        public void SetGauntletEnabled(bool enabled)
        {
            SetActiveGameMode(enabled ? GameModeRegistry.GauntletId : GameModeRegistry.StandardId);
        }

        public bool SetActiveGameMode(string modeId)
        {
            if (!CanEditModifiers || !_network.IsInLobby || !GameModeRegistry.Exists(modeId)) return false;
            modeId = string.IsNullOrWhiteSpace(modeId) ? GameModeRegistry.StandardId : modeId;
            if (string.Equals(_activeGameModeId, modeId, StringComparison.OrdinalIgnoreCase)) return true;
            if (!IsModeAvailableToAllPeers(modeId))
            {
                if (MPManager.Instance != null)
                    MPManager.Instance.StatusMessage = "All players need the selected mode installed";
                return false;
            }

            bool enableGauntlet = modeId.Equals(GameModeRegistry.GauntletId, StringComparison.OrdinalIgnoreCase);
            if (enableGauntlet && !_gauntletEnabled)
            {
                CaptureGauntletProgressSnapshot();
                _gauntletNightsCompleted = 1;
                _gauntletWipeInProgress = false;
            }
            else if (!enableGauntlet && _gauntletEnabled)
            {
                RestoreGauntletProgressSnapshot();
                _gauntletNightsCompleted = 1;
                _gauntletWipeInProgress = false;
                _gauntletRestartPhase = 0;
                _gauntletRestartTimer = 0f;
            }

            _gauntletEnabled = enableGauntlet;
            _activeGameModeId = modeId;
            GameModeRegistry.SetActive(modeId, CreateGameModeContext());
            if (enableGauntlet)
            {
                ApplyGauntletCalendarState(forceNightOneSelection: true);
                SendNightSelected(2); // Selection 1 is the tutorial; 2 is Night 1.
            }
            else
                ApplyGauntletCalendarState();
            SendModifierSettings();
            Plugin.Log.LogInfo($"[GameModeAPI] Session mode selected: {modeId}");
            return true;
        }

        public bool CycleActiveGameMode(int step = 1)
        {
            if (!CanEditModifiers) return false;
            var modes = new List<string> { GameModeRegistry.StandardId, GameModeRegistry.GauntletId };
            modes.AddRange(GameModeRegistry.GetModes().Where(mode => IsModeAvailableToAllPeers(mode.Id)).Select(mode => mode.Id));
            int index = modes.FindIndex(id => id.Equals(_activeGameModeId, StringComparison.OrdinalIgnoreCase));
            return SetActiveGameMode(modes[(index + step + modes.Count) % modes.Count]);
        }

        private bool IsModeAvailableToAllPeers(string modeId)
        {
            if (modeId == GameModeRegistry.StandardId || modeId == GameModeRegistry.GauntletId) return true;
            var localMode = GameModeRegistry.Find(modeId);
            if (localMode == null) return false;
            foreach (int peerId in _connectedPeerIds)
                if (!_peerGameModes.TryGetValue(peerId, out var modes) ||
                    !modes.TryGetValue(modeId, out string peerProtocol) ||
                    !string.Equals(peerProtocol, localMode.ProtocolVersion, StringComparison.Ordinal)) return false;
            return true;
        }

        private void ApplySynchronizedGameMode(string modeId)
        {
            modeId = string.IsNullOrWhiteSpace(modeId) ? GameModeRegistry.StandardId : modeId;
            if (!GameModeRegistry.Exists(modeId))
                Plugin.Log.LogError($"[GameModeAPI] Host selected '{modeId}', but that mode is not installed. Install the same mode plugin as the host.");

            bool enableGauntlet = modeId.Equals(GameModeRegistry.GauntletId, StringComparison.OrdinalIgnoreCase);
            if (enableGauntlet && !_gauntletEnabled)
            {
                CaptureGauntletProgressSnapshot();
                _gauntletNightsCompleted = 1;
            }
            else if (!enableGauntlet && _gauntletEnabled)
                RestoreGauntletProgressSnapshot();

            _gauntletEnabled = enableGauntlet;
            _activeGameModeId = modeId;
            GameModeRegistry.SetActive(modeId, CreateGameModeContext());
        }

        private GameModeContext CreateGameModeContext()
        {
            int playerCount = (_network?.ConnectedPeerCount ?? 0) + (_network != null && _network.IsRunning ? 1 : 0);
            return new GameModeContext(_network?.IsHost ?? false, _network?.IsRunning ?? false, playerCount,
                SceneManager.GetActiveScene().name,
                message => { if (MPManager.Instance != null) MPManager.Instance.StatusMessage = message; },
                SendGameModeRequestToHost, BroadcastGameModeData);
        }

        private void SendGameModeRequestToHost(byte[] payload)
        {
            if (_network == null || !_network.IsRunning || _network.IsHost || payload == null || payload.Length > 4096) return;
            foreach (int peerId in _connectedPeerIds)
            {
                if (!_network.IsPeerHost(peerId)) continue;
                SendGameModeData(peerId, true, payload);
                return;
            }
        }

        private void BroadcastGameModeData(byte[] payload)
        {
            if (_network == null || !_network.IsRunning || !_network.IsHost || payload == null || payload.Length > 4096) return;
            _writer.Reset();
            _writer.Put(MpPacketType.GameModeData);
            _writer.Put(false);
            _writer.Put(payload.Length);
            foreach (byte value in payload) _writer.Put(value);
            SendToAllPeers(true);
        }

        private void SendGameModeData(int peerId, bool request, byte[] payload)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.GameModeData);
            _writer.Put(request);
            _writer.Put(payload.Length);
            foreach (byte value in payload) _writer.Put(value);
            _network.SendTo(peerId, _writer.GetBytes(), true);
        }

        private void HandleGameModeData(int peerId, PacketReader reader)
        {
            bool request;
            byte[] payload;
            try
            {
                request = reader.GetBool();
                int length = reader.GetInt();
                if (length < 0 || length > 4096 || length > reader.AvailableBytes) return;
                payload = reader.GetBytes(length);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[GameModeAPI] Rejected malformed mode message from peer {peerId}: {ex.Message}");
                return;
            }
            if (request)
            {
                if (!_network.IsHost || _network.IsPeerHost(peerId)) return;
            }
            else if (_network.IsHost || !_network.IsPeerHost(peerId)) return;

            GameModeRegistry.Message(CreateGameModeContext(), peerId, request, payload);
        }

        internal void NotifyGameModePlayerDeath(int peerId, bool localPlayer, int deathType) =>
            GameModeRegistry.PlayerDeath(CreateGameModeContext(), peerId, localPlayer, deathType);

        internal void NotifyGameModeNightCompleted(int night) =>
            GameModeRegistry.NightCompleted(CreateGameModeContext(), night);

        public void SetGauntletWipeOnAnyDeath(bool enabled)
        {
            if (!CanEditModifiers || _gauntletWipeOnAnyDeath == enabled) return;
            _gauntletWipeOnAnyDeath = enabled;
            SendModifierSettings();
            Plugin.LogDebug($"[Gauntlet] Host set wipe rule: {(enabled ? "any death" : "all players dead")}");
        }

        public void SetGhostVoiceToLivingEnabled(bool enabled)
        {
            if (!CanEditModifiers || _ghostVoiceToLivingEnabled == enabled) return;
            _ghostVoiceToLivingEnabled = enabled;
            SendModifierSettings();
            Plugin.LogDebug($"[Voice] Host set ghost voice policy: {(enabled ? "everyone" : "ghosts only")}");
        }

        private void CaptureGauntletProgressSnapshot()
        {
            if (_gauntletProgressSnapshotValid) return;
            _gauntletHadProgressKey = PlayerPrefs.HasKey("NightsCompleted");
            _gauntletSavedNightsCompleted = PlayerPrefs.GetInt("NightsCompleted", 0);
            _gauntletProgressSnapshotValid = true;
            Plugin.LogDebug($"[Gauntlet] Captured campaign progress: keyPresent={_gauntletHadProgressKey}, NightsCompleted={_gauntletSavedNightsCompleted}");
        }

        private void RestoreGauntletProgressSnapshot()
        {
            if (!_gauntletProgressSnapshotValid) return;
            bool currentlyHasKey = PlayerPrefs.HasKey("NightsCompleted");
            int currentValue = PlayerPrefs.GetInt("NightsCompleted", 0);
            if (_gauntletHadProgressKey != currentlyHasKey ||
                (_gauntletHadProgressKey && currentValue != _gauntletSavedNightsCompleted))
            {
                if (_gauntletHadProgressKey)
                    PlayerPrefs.SetInt("NightsCompleted", _gauntletSavedNightsCompleted);
                else
                    PlayerPrefs.DeleteKey("NightsCompleted");
                PlayerPrefs.Save();
                Plugin.Log.LogWarning($"[Gauntlet] Restored campaign progress snapshot: keyPresent={_gauntletHadProgressKey}, NightsCompleted={_gauntletSavedNightsCompleted}");
            }
            else
                Plugin.LogDebug($"[Gauntlet] Campaign progress unchanged at NightsCompleted={currentValue}");
            _gauntletProgressSnapshotValid = false;
            ApplyGauntletCalendarState();
        }

        public void ApplyGauntletCalendarState(calenderControl calendar = null, bool forceNightOneSelection = false)
        {
            if (calendar == null) calendar = Object.FindObjectOfType<calenderControl>();
            if (calendar == null) return;

            var completedField = typeof(calenderControl).GameField("nightsCompleted");
            if (completedField != null)
                completedField.SetValue(calendar, _gauntletEnabled
                    ? _gauntletNightsCompleted
                    : PlayerPrefs.GetInt("NightsCompleted", 0));

            int maxSelection = _gauntletEnabled
                ? Mathf.Clamp(_gauntletNightsCompleted + 1, 1, 8)
                : Mathf.Clamp(PlayerPrefs.GetInt("NightsCompleted", 0) + 1, 1, 8);
            if (forceNightOneSelection && _gauntletEnabled)
                calenderControl.nightSelected = 2;
            else if (_gauntletEnabled && calenderControl.nightSelected <= 0)
                calenderControl.nightSelected = maxSelection;
            else if (calenderControl.nightSelected > maxSelection)
                calenderControl.nightSelected = maxSelection;
            calendar.setNightText();
        }

        public bool IsGauntletSession => _gauntletEnabled && _network != null && _network.IsRunning;

        public void RecordGauntletNightCompletion(int nightId)
        {
            if (!IsGauntletSession || !_network.IsHost || _gauntletWipeInProgress ||
                _gauntletRestartPhase > 0 || nightId < 1 || nightId > 8)
                return;

            string sceneName = SceneManager.GetActiveScene().name;
            if (!sceneName.StartsWith("Night", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(sceneName.Substring(5), out int sceneNight) || nightId != sceneNight + 1)
            {
                Plugin.Log.LogWarning($"[Gauntlet] Ignored completion id {nightId} from scene '{sceneName}'");
                return;
            }

            if (nightId <= _gauntletNightsCompleted) return;
            _gauntletNightsCompleted = nightId;
            ApplyGauntletCalendarState();
            SendModifierSettings();
            Plugin.LogDebug($"[Gauntlet] Session unlocked through Night {nightId - 1}; single-player save unchanged");
        }

        private void TriggerGauntletWipe(string deathSource, bool localPlayerDying = false, int dyingPeerId = -1)
        {
            if (!IsGauntletSession || !_network.IsHost || _gauntletWipeInProgress ||
                !SceneManager.GetActiveScene().name.Contains("Night"))
                return;

            if (!_gauntletWipeOnAnyDeath)
            {
                int livingAfterDeath = CountAliveExitPlayers();
                if (localPlayerDying && !_localIsGhost) livingAfterDeath--;
                if (dyingPeerId >= 0 &&
                    (!_remotePlayers.TryGetValue(dyingPeerId, out var dyingPeer) || dyingPeer == null || !dyingPeer.IsGhost))
                    livingAfterDeath--;
                if (livingAfterDeath > 0)
                {
                    Plugin.LogDebug($"[Gauntlet] {deathSource} died; {livingAfterDeath} living player(s) remain, continuing this run");
                    return;
                }
            }

            RecordFailedNight();
            _gauntletNightsCompleted = 1;
            _gauntletWipeInProgress = true;
            _gauntletRestartPhase = 1;
            _gauntletRestartTimer = 2.5f;
            ApplyGauntletCalendarState();
            ResetExitDoorProgress();
            _pendingHomeLoad = false;
            _pendingHomeLoadTimer = 0f;
            SendModifierSettings();
            _writer.Reset();
            _writer.Put(MpPacketType.GauntletRestart);
            SendToAllPeers(true);
            Plugin.Log.LogWarning($"[Gauntlet] Death reported by {deathSource}; wipeRule={(_gauntletWipeOnAnyDeath ? "any death" : "all players dead")}, reset scheduled (scene={SceneManager.GetActiveScene().name}, sessionProgress=1)");
        }

        private void HandleGauntletRestart(int peerId)
        {
            if (_network.IsHost || !_network.IsPeerHost(peerId) || !IsGauntletSession ||
                (!SceneManager.GetActiveScene().name.Contains("Night") &&
                 !SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase)))
                return;

            RecordFailedNight();
            _gauntletNightsCompleted = 1;
            _gauntletWipeInProgress = true;
            bool alreadyHome = SceneManager.GetActiveScene().name.Equals("Home", StringComparison.OrdinalIgnoreCase);
            _gauntletRestartPhase = alreadyHome ? 2 : 1;
            _gauntletRestartTimer = alreadyHome ? 2f : 2.5f;
            ApplyGauntletCalendarState();
            ResetExitDoorProgress();
            _pendingHomeLoad = false;
            _pendingHomeLoadTimer = 0f;
            Plugin.Log.LogWarning($"[Gauntlet] Host wipe accepted (scene={SceneManager.GetActiveScene().name}); waiting for host restart transition");
        }

        private void UpdateGauntletRestart()
        {
            if (!_gauntletEnabled || !_gauntletWipeInProgress || !_network.IsRunning || !_network.IsHost)
                return;

            _gauntletRestartTimer -= Time.deltaTime;
            if (_gauntletRestartTimer > 0f) return;

            string sceneName = SceneManager.GetActiveScene().name;
            _gauntletWipeInProgress = false;
            _gauntletRestartPhase = 0;
            _gauntletRestartTimer = 0f;
            calenderControl.nightSelected = 2;
            ApplyGauntletCalendarState(forceNightOneSelection: true);
            SendNightSelected(2);

            // A wipe resets the session to Night 1, then leaves the party in Home
            // so everyone can regroup and use the normal ready-door check.
            IsGhostSceneReload = false;
            SendSceneChange("Home");
            if (!sceneName.Equals("Home", StringComparison.OrdinalIgnoreCase))
            {
                IsLoadingFromSync = true;
                SceneManager.LoadScene("Home");
            }
            // Send after the Home transition packet so clients process the wipe
            // suppression before it is cleared, even if they are still in a Night.
            SendModifierSettings();
            Plugin.Log.LogInfo("[Gauntlet] Wipe reset complete; returned to Home with Night 1 selected. Players must ready again.");
        }

        private void SendModifierSettings(int peerId = -1)
        {
            if (_network == null || !_network.IsRunning || !_network.IsHost) return;
            _writer.Reset();
            _writer.Put(MpPacketType.ModifierSettings);
            _writer.Put(_cooperativeEscapeChargingEnabled);
            _writer.Put(_individualHenryEnabled);
            _writer.Put(_gauntletEnabled);
            _writer.Put(_gauntletWipeOnAnyDeath);
            _writer.Put(_ghostVoiceToLivingEnabled);
            _writer.Put(_gauntletNightsCompleted);
            _writer.Put(_gauntletWipeInProgress);
            _writer.Put(_gauntletRestartPhase);
            _writer.Put(_gauntletRestartTimer);
            _writer.Put(_activeGameModeId);
            byte[] data = _writer.GetBytes();
            if (peerId >= 0) _network.SendTo(peerId, data, true);
            else _network.SendToAll(data, true);
        }

        private void HandleModifierSettings(int peerId, PacketReader reader)
        {
            if (_network.IsHost || !_network.IsPeerHost(peerId)) return;
            bool cooperativeEscape = reader.GetBool();
            bool individualHenry = reader.GetBool();
            bool gauntlet = reader.GetBool();
            bool gauntletWipeOnAnyDeath = reader.GetBool();
            bool ghostVoiceToLiving = reader.GetBool();
            int gauntletNightsCompleted = Mathf.Clamp(reader.GetInt(), 1, 8);
            bool gauntletWipeInProgress = reader.GetBool();
            int gauntletRestartPhase = Mathf.Clamp(reader.GetInt(), 0, 2);
            float gauntletRestartTimer = Mathf.Clamp(reader.GetFloat(), 0f, 10f);
            string activeModeId = reader.GetString();
            bool escapeChanged = cooperativeEscape != _cooperativeEscapeChargingEnabled;
            bool gauntletChanged = gauntlet != _gauntletEnabled;
            bool gauntletWipeRuleChanged = gauntletWipeOnAnyDeath != _gauntletWipeOnAnyDeath;
            int previousGauntletProgress = _gauntletNightsCompleted;
            ApplySynchronizedGameMode(activeModeId);
            _cooperativeEscapeChargingEnabled = cooperativeEscape;
            _individualHenryEnabled = individualHenry;
            _gauntletEnabled = gauntlet;
            _gauntletWipeOnAnyDeath = gauntletWipeOnAnyDeath;
            _ghostVoiceToLivingEnabled = ghostVoiceToLiving;
            _gauntletNightsCompleted = gauntlet ? gauntletNightsCompleted : 1;
            _gauntletWipeInProgress = gauntlet && gauntletWipeInProgress;
            _gauntletRestartPhase = _gauntletWipeInProgress ? gauntletRestartPhase : 0;
            _gauntletRestartTimer = _gauntletWipeInProgress ? gauntletRestartTimer : 0f;
            if (_gauntletEnabled && calenderControl.nightSelected <= 0)
            {
                calenderControl.nightSelected = Mathf.Clamp(_gauntletNightsCompleted + 1, 2, 8);
                Plugin.LogDebug($"[Ready] Initialized Gauntlet night selection to {calenderControl.nightSelected}");
            }
            if (!_gauntletEnabled)
            {
                _gauntletWipeInProgress = false;
                _gauntletRestartPhase = 0;
                _gauntletRestartTimer = 0f;
            }
            if (gauntletChanged || gauntlet) ApplyGauntletCalendarState();
            if (escapeChanged) ResetExitDoorProgress();
            if (gauntletChanged || gauntletWipeRuleChanged || (gauntlet && previousGauntletProgress != _gauntletNightsCompleted))
                Plugin.LogDebug($"[Gauntlet] Host state received: enabled={_gauntletEnabled}, wipeRule={(_gauntletWipeOnAnyDeath ? "any death" : "all players dead")}, NightsCompleted={_gauntletNightsCompleted}, wipe={_gauntletWipeInProgress}, phase={_gauntletRestartPhase}");
        }

        private void HandleIndividualHenryState(int peerId, PacketReader reader)
        {
            long ownerId = reader.GetLong();
            int sequence = reader.GetInt();
            int sceneIndex = reader.GetInt();
            Vector3 position = ReadVector3(reader);
            Quaternion rotation = ReadQuaternion(reader);
            bool resetting = reader.GetBool();
            bool chasing = reader.GetBool();
            int image = reader.GetInt();
            if (!_individualHenryEnabled || sceneIndex != SceneManager.GetActiveScene().buildIndex)
                return;

            if (_network.IsHost)
            {
                if (ownerId <= 0 || (ulong)ownerId != _network.GetPeerPlayerId(peerId) ||
                    !_remotePlayers.TryGetValue(peerId, out var remote) || remote.IsGhost)
                    return;
            }
            else
            {
                if (!_network.IsPeerHost(peerId)) return;
                if ((ulong)ownerId == _network.LocalPlayerId) return;
            }

            if (_individualHenrySequences.TryGetValue((ulong)ownerId, out int lastSequence) && sequence <= lastSequence)
                return;
            _individualHenrySequences[(ulong)ownerId] = sequence;

            var state = new HenryNetworkState
            {
                Sequence = sequence,
                Position = position,
                Rotation = rotation,
                Resetting = resetting,
                Chasing = chasing,
                Image = Mathf.Clamp(image, 0, 7),
                UpdatedAt = Time.realtimeSinceStartup
            };
            _individualHenryStates[(ulong)ownerId] = state;
            ApplyIndividualHenryState((ulong)ownerId, state, snap: false);

            // The host is the relay for owned Henry snapshots.
            if (_network.IsHost)
            {
                _writer.Reset();
                _writer.Put(MpPacketType.HenryState);
                _writer.Put(ownerId);
                _writer.Put(sequence);
                _writer.Put(sceneIndex);
                WriteVector3(_writer, position);
                WriteQuaternion(_writer, rotation);
                _writer.Put(resetting);
                _writer.Put(chasing);
                _writer.Put(state.Image);
                SendToAllPeers(false);
            }
        }

        private void ApplyIndividualHenryState(ulong ownerId, HenryNetworkState state, bool snap)
        {
            if (!_individualHenryReplicas.TryGetValue(ownerId, out var replica) || replica == null || state == null)
                return;
            int peerId = FindPeerId(ownerId);
            bool shouldShow = peerId >= 0 && _remotePlayers.TryGetValue(peerId, out var remote) && !remote.IsGhost &&
                Time.realtimeSinceStartup - state.UpdatedAt <= 1.0f;
            bool wasActive = replica.gameObject.activeSelf;
            if (replica.gameObject.activeSelf != shouldShow) replica.gameObject.SetActive(shouldShow);
            if (!shouldShow) return;

            float t = snap || !wasActive ? 1f : Mathf.Clamp01(Time.deltaTime * 14f);
            replica.transform.position = Vector3.Lerp(replica.transform.position, state.Position, t);
            replica.transform.rotation = Quaternion.Slerp(replica.transform.rotation, state.Rotation, t);
            var resetField = typeof(henryBrain).GameField("resetSwitch");
            resetField?.SetValue(replica, state.Resetting);
            var chaseField = typeof(henryBrain).GameField("chaseSwitch");
            chaseField?.SetValue(replica, state.Chasing);
            SetHenryImage(replica, state.Image);
            bool visibleToGhost = !_localIsGhost || _authoritativeVisibleHenryOwners.Contains(ownerId);
            SetIndividualHenryRenderers(ownerId, replica, !state.Resetting && state.Image != 0 && visibleToGhost);
            if (!_individualHenryDisplayedImages.TryGetValue(ownerId, out int previousImage) || previousImage != state.Image)
            {
                _individualHenryDisplayedImages[ownerId] = state.Image;
                Plugin.LogDebug($"[Henry] Replica {ownerId} face state changed to {state.Image}");
            }
        }

        private void SetIndividualHenryRenderers(ulong ownerId, henryBrain replica, bool visible)
        {
            if (replica == null) return;
            if (visible)
            {
                if (_individualHenryHidden.Remove(ownerId))
                    Plugin.LogDebug($"[Henry] Replica {ownerId} became visible again");
            }
            else if (_individualHenryHidden.Add(ownerId))
                Plugin.LogDebug($"[Henry] Replica {ownerId} hidden (reset/relocation or ghost visibility)");

            var renderers = replica.GetComponentsInChildren<Renderer>(true);
            if (!_individualHenryRendererDefaults.TryGetValue(ownerId, out var defaults) || defaults.Length != renderers.Length)
            {
                defaults = new bool[renderers.Length];
                for (int i = 0; i < renderers.Length; i++) defaults[i] = renderers[i] != null && renderers[i].enabled;
                _individualHenryRendererDefaults[ownerId] = defaults;
            }
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                    renderers[i].enabled = visible && i < defaults.Length && defaults[i];
        }

        private int FindPeerId(ulong ownerId)
        {
            if (_network == null) return -1;
            foreach (int peerId in _connectedPeerIds)
                if (_network.GetPeerPlayerId(peerId) == ownerId) return peerId;
            return -1;
        }

        private void ResetExitDoorProgress()
        {
            _localExitContribution = 0;
            _lastSentExitContribution = -1;
            _remoteExitContributions.Clear();
            foreach (int peerId in _connectedPeerIds) _remoteExitContributions[peerId] = 0;
            _sharedExitContribution = 0;
            _sharedExitReadyCount = 0;
            _lastBroadcastExitAliveCount = -1;
            _lastBroadcastExitReadyCount = -1;
            _lastBroadcastExitRequiredTime = -1;
            _lastBroadcastSharedExitContribution = -1;
        }
    }
}
