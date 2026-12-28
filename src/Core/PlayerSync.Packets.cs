using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public partial class PlayerSync
    {
        private void OnDataReceived(int peerId, PacketReader reader)
        {
            if (reader.AvailableBytes < 1) return;

            byte packetType = reader.GetByte();

            // Refuse gameplay packets until the peer proves it is running this protocol.
            if (packetType != MpPacketType.VersionCheck &&
                (!_peerVersions.TryGetValue(peerId, out string peerVersion) || peerVersion != PluginInfo.PLUGIN_VERSION))
            {
                Plugin.Log.LogWarning($"Ignoring packet {packetType} from unverified peer {peerId}");
                return;
            }

            if (MpPacketType.RequiresHostAuthority(packetType) && !_network.IsPeerHost(peerId))
            {
                Plugin.Log.LogWarning($"Ignoring host-authoritative packet {packetType} from non-host peer {peerId}");
                return;
            }

            switch (packetType)
            {
                case MpPacketType.PlayerPosition:
                    HandlePositionPacket(peerId, reader);
                    break;
                case MpPacketType.Flashlight:
                    HandleFlashlightPacket(peerId, reader);
                    break;
                case MpPacketType.SceneChange:
                    HandleSceneChangePacket(peerId, reader);
                    break;
                case MpPacketType.NightSelected:
                    HandleNightSelectedPacket(reader);
                    break;
                case MpPacketType.TvSync:
                    HandleTvSyncPacket(reader);
                    break;
                case MpPacketType.PaintingSync:
                    HandlePaintingSyncPacket(reader);
                    break;
                case MpPacketType.PaintingFlash:
                    HandlePaintingFlashPacket(reader);
                    break;
                case MpPacketType.MonsterSync:
                    HandleMonsterSyncPacket(peerId, reader);
                    break;
                case MpPacketType.JeffFlash:
                    HandleJeffFlashPacket();
                    break;
                case MpPacketType.BatterySync:
                    HandleBatterySync(peerId, reader);
                    break;
                case MpPacketType.PaintingEntity:
                    HandlePaintingEntity(reader);
                    break;
                case MpPacketType.PuzzleInit:
                    HandlePuzzleInit(reader);
                    break;
                case MpPacketType.PuzzleComplete:
                    HandlePuzzleComplete(reader);
                    break;
                case MpPacketType.PuzzleBlock:
                    HandlePuzzleBlock(reader);
                    break;
                case MpPacketType.ClownHonk:
                    HandleClownHonk(reader);
                    break;
                case MpPacketType.VentSound:
                    HandleVentSoundPacket(reader);
                    break;
                case MpPacketType.InteractionLock:
                    HandleInteractionLockPacket(peerId, reader);
                    break;
                case MpPacketType.ExitDoorProgress:
                    HandleExitDoorProgressPacket(peerId, reader);
                    break;
                case MpPacketType.CrankSync:
                    HandleCrankSyncPacket(peerId, reader);
                    break;
                case MpPacketType.DeathGhost:
                    HandleDeathGhostPacket(peerId, reader);
                    break;
                case MpPacketType.VersionCheck:
                    HandleVersionCheck(peerId, reader);
                    break;
                case MpPacketType.Ping:
                    HandlePing(peerId, reader);
                    break;
                case MpPacketType.Pong:
                    HandlePong(peerId, reader);
                    break;
                case MpPacketType.ClownState:
                    HandleClownState(reader);
                    break;
                case MpPacketType.ClownAttack:
                    HandleClownAttack(reader);
                    break;
                case MpPacketType.VentDoor:
                    HandleVentDoor(peerId, reader);
                    break;
                case MpPacketType.EndProgress:
                    HandleEndProgress(reader);
                    break;
                case MpPacketType.TargetedKill:
                    HandleTargetedKill(reader);
                    break;
                case MpPacketType.EntityVisibilityReport:
                    HandleEntityVisibilityReport(peerId, reader);
                    break;
                case MpPacketType.EntityVisibilitySnapshot:
                    HandleEntityVisibilitySnapshot(reader);
                    break;
                case MpPacketType.ModifierSettings:
                    HandleModifierSettings(peerId, reader);
                    break;
                case MpPacketType.HenryState:
                    HandleIndividualHenryState(peerId, reader);
                    break;
                case MpPacketType.GauntletRestart:
                    HandleGauntletRestart(peerId);
                    break;
                case MpPacketType.ReadyRequest:
                    HandleReadyRequest(peerId, reader);
                    break;
                case MpPacketType.ReadyStatus:
                    HandleReadyStatus(reader);
                    break;
                case MpPacketType.ColorRequest:
                    HandleColorRequest(peerId, reader);
                    break;
                case MpPacketType.PlayerColors:
                    HandleColors(reader);
                    break;
                case MpPacketType.ReadyNightStart:
                    HandleReadyNightStart(peerId, reader);
                    break;
                case MpPacketType.ExitDoorTransition:
                    HandleExitDoorTransition(peerId, reader);
                    break;
                case MpPacketType.GameModeData:
                    HandleGameModeData(peerId, reader);
                    break;
                case MpPacketType.AutoTest:
                    HandleTestMessage(peerId, reader);
                    break;
                case VoiceChat.PACKET_VOICE:
                    MPManager.Instance?.VoiceChat?.OnVoiceDataReceived(peerId, reader);
                    break;
                default:
                    Plugin.Log.LogWarning($"Unknown packet type: {packetType}");
                    break;
            }
        }

        private void HandlePositionPacket(int peerId, PacketReader reader)
        {
            if (!_remotePlayers.TryGetValue(peerId, out var remote))
            {
                return;
            }

            bool isStanding = reader.GetBool();
            var bodyPos = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var bodyRot = new Quaternion(reader.GetFloat(), reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var headPos = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var headRot = new Quaternion(reader.GetFloat(), reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var leftHandPos = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var leftHandRot = new Quaternion(reader.GetFloat(), reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var rightHandPos = new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
            var rightHandRot = new Quaternion(reader.GetFloat(), reader.GetFloat(), reader.GetFloat(), reader.GetFloat());

            float leftGrip = reader.GetFloat();
            float leftTrigger = reader.GetFloat();
            float rightGrip = reader.GetFloat();
            float rightTrigger = reader.GetFloat();

            remote.SetTargets(isStanding, bodyPos, bodyRot, headPos, headRot,
                              leftHandPos, leftHandRot, rightHandPos, rightHandRot,
                              leftGrip, leftTrigger, rightGrip, rightTrigger);
        }

        private void HandleFlashlightPacket(int peerId, PacketReader reader)
        {
            bool isOn = reader.GetBool();
            if (_remotePlayers.TryGetValue(peerId, out var remote))
            {
                remote.SetFlashlightState(isOn);
            }
        }

        private void HandleSceneChangePacket(int peerId, PacketReader reader)
        {
            string sceneName = reader.GetString();
            int nightSelected = reader.GetInt();

            // Clients request night exits; only the host can approve and broadcast
            // a scene transition. Other clients ignore peer-to-peer requests.
            if (_network.IsHost && !_network.IsPeerHost(peerId))
            {
                HandleClientSceneChangeRequest(peerId, sceneName, nightSelected);
                return;
            }
            if (!_network.IsHost && !_network.IsPeerHost(peerId))
                return;

            // If transitioning out of a Night, route completion through the Gauntlet
            // session rule, which suppresses the game's persistent campaign save.
            string currentScene = SceneManager.GetActiveScene().name;
            if ((sceneName.Equals("Home", System.StringComparison.OrdinalIgnoreCase) ||
                 sceneName.Equals("EndScene", System.StringComparison.OrdinalIgnoreCase)) &&
                currentScene.Contains("Night"))
            {
                var sceneLeaveObj = Object.FindObjectOfType<sceneLeave>();
                if (sceneLeaveObj != null)
                {
                    sceneLeaveObj.loadSelectedNight();
                }
            }

            calenderControl.nightSelected = nightSelected;

            if (_gauntletWipeInProgress && sceneName.Equals("Night1", StringComparison.OrdinalIgnoreCase))
            {
                _gauntletWipeInProgress = false;
                _gauntletRestartPhase = 0;
                _gauntletRestartTimer = 0f;
            }
            if (_gauntletEnabled && sceneName.Equals("Home", StringComparison.OrdinalIgnoreCase))
                IsGhostSceneReload = false;

            if (_network.IsHost && _localIsGhost)
            {
                // Ghost host: client triggered exit, follow them
                IsLoadingFromSync = true;
                ResetGhostState();
                SceneManager.LoadScene(sceneName);
            }
            else if (_network.IsHost)
            {
                // Alive host: client triggered exit
                IsLoadingFromSync = true;
                SceneManager.LoadScene(sceneName);
            }
            else if (sceneName.Equals("Home", StringComparison.OrdinalIgnoreCase) && currentScene.Equals(sceneName, StringComparison.OrdinalIgnoreCase))
            {
                // Already there, for example after being the last one to die. Do not load it a second time.
                Plugin.LogDebug("[Client] Already in Home");
            }
            else
            {
                // Client: defer the scene load to Update so OnSceneLoaded fires properly
                // Loading directly from a network callback can skip Unity's sceneLoaded event
                IsLoadingFromSync = true;
                _lastScene = sceneName;
                _pendingSceneLoad = sceneName;
                _sceneLoadDelayTimer = 0.1f; // Minimal delay, just enough to defer to Update
            }
        }

        private void HandleClientSceneChangeRequest(int peerId, string requestedScene, int requestedNight)
        {
            string currentScene = SceneManager.GetActiveScene().name;
            if (!_network.IsRunning || !currentScene.StartsWith("Night", StringComparison.OrdinalIgnoreCase) ||
                requestedNight != calenderControl.nightSelected ||
                !_remotePlayers.TryGetValue(peerId, out var requestingPlayer) || requestingPlayer.IsGhost)
            {
                Plugin.Log.LogWarning($"[Exit] Rejected scene request from peer {peerId} for {requestedScene}");
                return;
            }

            foreach (Vector3 position in GetRemotePlayerPositionsNonGhost())
            {
                bool inMainRoom = position.x > -6.8f && position.x < 0.5f &&
                    position.z > -4.3f && position.z < 3.1f;
                if (!inMainRoom)
                {
                    Plugin.LogDebug($"[Exit] Rejected peer {peerId}'s request; a living player is not in the main room");
                    return;
                }
            }

            var sceneLeaveObj = Object.FindObjectOfType<sceneLeave>();
            if (sceneLeaveObj == null)
            {
                Plugin.Log.LogWarning("[Exit] Rejected client scene request; sceneLeave was not found");
                return;
            }

            string expectedScene = sceneLeaveObj.thisNightID == 6 ? "EndScene" : "Home";
            if (!requestedScene.Equals(expectedScene, StringComparison.OrdinalIgnoreCase))
            {
                Plugin.Log.LogWarning($"[Exit] Rejected unexpected scene '{requestedScene}'; expected '{expectedScene}'");
                return;
            }

            sceneLeaveObj.loadSelectedNight();
            calenderControl.nightSelected = requestedNight;
            Plugin.LogDebug($"[Host] Approved night exit requested by peer {peerId}: {expectedScene}");
            IsLoadingFromSync = true;
            if (_localIsGhost)
            {
                IsGhostSceneReload = false;
                ResetGhostState();
            }
            StartExitDoorTransition(sceneLeaveObj, expectedScene);
        }

        /// <summary>
        /// Broadcast and run the game's own fade, door sound, and delayed scene load
        /// after the host approves an exit-door interaction.
        /// </summary>
        public bool StartExitDoorTransition(sceneLeave door, string sceneName)
        {
            if (_network == null || !_network.IsHost || !_network.IsRunning || door == null ||
                door.MTC == null ||
                (!sceneName.Equals("Home", StringComparison.OrdinalIgnoreCase) &&
                 !sceneName.Equals("EndScene", StringComparison.OrdinalIgnoreCase)))
            {
                Plugin.Log.LogWarning("[Exit] Cannot start vanilla exit-door transition; controller or destination is invalid");
                return false;
            }

            if (_exitDoorTransitionStarted) return true;
            _exitDoorTransitionStarted = true;
            IsLoadingFromSync = true;

            _writer.Reset();
            _writer.Put(MpPacketType.ExitDoorTransition);
            _writer.Put(sceneName);
            _writer.Put(calenderControl.nightSelected);
            SendToAllPeers(true);

            door.MTC.startLeaveCour(sceneName);
            Plugin.LogDebug($"[Exit] Running vanilla fade and door sound before loading {sceneName}");
            return true;
        }

        private void HandleExitDoorTransition(int peerId, PacketReader reader)
        {
            if (_network == null || _network.IsHost || !_network.IsPeerHost(peerId) || reader.AvailableBytes < 8)
                return;

            string sceneName = reader.GetString();
            int night = reader.GetInt();
            string currentScene = SceneManager.GetActiveScene().name;
            var door = Object.FindObjectOfType<sceneLeave>();
            if (!currentScene.StartsWith("Night", StringComparison.OrdinalIgnoreCase) || door == null)
            {
                Plugin.Log.LogWarning($"[Exit] Ignored host door transition from scene {currentScene}");
                return;
            }

            string expectedScene = door.thisNightID == 6 ? "EndScene" : "Home";
            if (!sceneName.Equals(expectedScene, StringComparison.OrdinalIgnoreCase))
            {
                Plugin.Log.LogWarning($"[Exit] Rejected host door destination {sceneName}; expected {expectedScene}");
                return;
            }

            if (_exitDoorTransitionStarted) return;
            door.loadSelectedNight();
            calenderControl.nightSelected = night;
            if (door.MTC == null)
            {
                Plugin.Log.LogError("[Exit] Cannot run vanilla exit-door transition because MoveTypeController is missing");
                return;
            }

            _exitDoorTransitionStarted = true;
            IsLoadingFromSync = true;
            door.MTC.startLeaveCour(sceneName);
            Plugin.LogDebug($"[Exit] Running host-approved vanilla fade and door sound before loading {sceneName}");
        }

        private void HandleNightSelectedPacket(PacketReader reader)
        {
            int night = reader.GetInt();
            if (calenderControl.nightSelected != night)
                ClearDoorReadyState(broadcast: false);
            calenderControl.nightSelected = night;

            var calendar = UnityEngine.Object.FindObjectOfType<calenderControl>();
            if (calendar != null)
            {
                calendar.setNightText();
            }
        }

        private void HandleTvSyncPacket(PacketReader reader)
        {
            long frame = reader.GetLong();

            if (_tvVideoPlayer == null)
            {
                var tvControl = Object.FindObjectOfType<tvControl>();
                if (tvControl != null && tvControl.TVVP != null)
                {
                    _tvVideoPlayer = tvControl.TVVP;
                }
            }

            if (_tvVideoPlayer != null && _tvVideoPlayer.isPrepared)
            {
                // Only sync if we're more than 30 frames off (about 1 second at 30fps)
                long diff = System.Math.Abs(_tvVideoPlayer.frame - frame);
                if (diff > 30)
                {
                    _tvVideoPlayer.frame = frame;
                }
            }
        }

        private void HandlePaintingSyncPacket(PacketReader reader)
        {
            if (_paintingControl == null)
                _paintingControl = Object.FindObjectOfType<paintingControl>();
            if (_paintingControl == null) return;

            // Read all 6 painting IDs (3 tall + 3 square)
            int tall1 = reader.GetInt();
            int tall2 = reader.GetInt();
            int tall3 = reader.GetInt();
            int square1 = reader.GetInt();
            int square2 = reader.GetInt();
            int square3 = reader.GetInt();

            _paintingControl.intpaintingTall1 = tall1;
            _paintingControl.intpaintingTall2 = tall2;
            _paintingControl.intpaintingTall3 = tall3;
            _paintingControl.intpaintingSquare1 = square1;
            _paintingControl.intpaintingSquare2 = square2;
            _paintingControl.intpaintingSquare3 = square3;

            // Leave a painting alone while an entity is in it, or this
            // would turn it back to normal
            var pcType = typeof(paintingControl);
            bool eTall1 = (bool)pcType.GameField("boolpaintingTall1").GetValue(_paintingControl);
            bool eTall2 = (bool)pcType.GameField("boolpaintingTall2").GetValue(_paintingControl);
            bool eTall3 = (bool)pcType.GameField("boolpaintingTall3").GetValue(_paintingControl);
            bool eSquare1 = (bool)pcType.GameField("boolpaintingSquare1").GetValue(_paintingControl);
            bool eSquare2 = (bool)pcType.GameField("boolpaintingSquare2").GetValue(_paintingControl);
            bool eSquare3 = (bool)pcType.GameField("boolpaintingSquare3").GetValue(_paintingControl);

            _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall1, tall1, eTall1, true);
            _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall2, tall2, eTall2, true);
            _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall3, tall3, eTall3, true);
            _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare1, square1, eSquare1, false);
            _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare2, square2, eSquare2, false);
            _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare3, square3, eSquare3, false);
        }

        private void HandlePaintingFlashPacket(PacketReader reader)
        {
            int paintingId = reader.GetInt();
            try
            {
                _isReceivingPaintingFlash = true;
                _paintingControl?.onPaintingFlash(paintingId);
            }
            finally
            {
                _isReceivingPaintingFlash = false;
            }

            // Flash thresholds are randomized by the game. The host's resulting
            // painting state and counters must overwrite each client's local RNG.
            if (ShouldControlMonsters && _paintingControl != null)
                SendPaintingEntityState(_paintingControl);
        }

        private void HandleMonsterSyncPacket(int peerId, PacketReader reader)
        {
            if (_network.IsHost) return;

            int sequence = reader.GetInt();
            int sceneIndex = reader.GetInt();
            if (sceneIndex != SceneManager.GetActiveScene().buildIndex) return;
            if (_monsterSyncSenderPeerId != peerId)
            {
                _monsterSyncSenderPeerId = peerId;
                _hasMonsterSyncSequence = false;
            }
            if (_hasMonsterSyncSequence && sequence <= _lastMonsterSyncSequence) return;
            _lastMonsterSyncSequence = sequence;
            _hasMonsterSyncSequence = true;

            FindMonsters();

            // Sparky starts for everyone at once, then each player has their own
            bool hasSparky = reader.GetBool();
            if (hasSparky)
            {
                int sparkyState = reader.GetInt();

                if (_sparky != null)
                {
                    // Only the start of a hunt is taken over. The local Sparky decides the rest
                    var stateField = typeof(sparkyBrain).GameField("currentState");
                    int localState = stateField != null ? (int)stateField.GetValue(_sparky) : 1;

                    if (sparkyState == 2 && localState == 1)
                    {
                        stateField?.SetValue(_sparky, sparkyState);
                    }

                    // The NavMeshAgent stays on, because this Sparky chases the local player
                }
            }

            // Jeff starts for everyone at once, then each player has their own
            bool hasJeff = reader.GetBool();
            if (hasJeff)
            {
                bool bodyVisible = reader.GetBool();
                int jeffState = reader.GetInt();
                int totalFlashes = reader.GetInt();

                if (_jeff != null)
                {
                    var stateField = typeof(jeffBrain).GameField("currentState");
                    int localState = stateField != null ? (int)stateField.GetValue(_jeff) : 1;

                    // Only the start of an attack is taken over (state 2)
                    if (jeffState == 2 && localState == 1)
                    {
                        stateField?.SetValue(_jeff, 2);
                    }

                    // The NavMeshAgent stays on, because this Jeff hunts the local player
                }
            }

            // Smile is not shared, but the packet has a place for him
            bool hasSmile = reader.GetBool();
            if (hasSmile)
            {
                reader.GetBool(); // isChasing
                reader.GetInt(); // chaseTime
            }

            // Henry follows the host
            bool hasHenry = reader.GetBool();
            if (hasHenry)
            {
                Vector3 pos = ReadVector3(reader);
                Quaternion rot = ReadQuaternion(reader);
                bool resetSwitch = reader.GetBool();
                bool chaseSwitch = reader.GetBool();

                if (_henry != null)
                {
                    // The host sends his position
                    if (_henry.agent != null && _henry.agent.enabled)
                    {
                        _henry.agent.enabled = false;
                    }

                    _targetHenryPosition = pos;
                    _targetHenryRotation = rot;
                    _hasHenryTarget = true;

                    var resetField = typeof(henryBrain).GameField("resetSwitch");
                    resetField?.SetValue(_henry, resetSwitch);

                    var chaseField = typeof(henryBrain).GameField("chaseSwitch");
                    chaseField?.SetValue(_henry, chaseSwitch);
                }
            }

            // Harold follows the host
            bool hasHarold = reader.GetBool();
            if (hasHarold)
            {
                Vector3 pos = ReadVector3(reader);
                Quaternion rot = ReadQuaternion(reader);

                if (_harold != null)
                {
                    // The host sends his position
                    if (_harold.agent != null && _harold.agent.enabled)
                    {
                        _harold.agent.enabled = false;
                    }

                    _targetHaroldPosition = pos;
                    _targetHaroldRotation = rot;
                    _hasHaroldTarget = true;
                }
            }

            // The clown sits where the host says
            bool hasClown = reader.GetBool();
            if (hasClown)
            {
                int activeClown = reader.GetInt();
                if (_clown != null)
                {
                    if (_clown.clown1 != null) _clown.clown1.SetActive(activeClown == 0);
                    if (_clown.clown2 != null) _clown.clown2.SetActive(activeClown == 1);
                    if (_clown.clown3 != null) _clown.clown3.SetActive(activeClown == 2);
                    if (_clown.clown4 != null) _clown.clown4.SetActive(activeClown == 3);
                    if (_clown.clown5 != null) _clown.clown5.SetActive(activeClown == 4);
                    if (_clown.clown6 != null) _clown.clown6.SetActive(activeClown == 5);
                    if (_clown.clown7 != null) _clown.clown7.SetActive(activeClown == 6);
                }
            }
        }

        private void HandleJeffFlashPacket()
        {
            _isReceivingJeffFlash = true;
            _jeff?.onFlash();
            _isReceivingJeffFlash = false;
        }

        private void HandleVentSoundPacket(PacketReader reader)
        {
            HandleVentSound(reader);
        }

        private void HandleInteractionLockPacket(int peerId, PacketReader reader)
        {
            string interactionId = reader.GetString();
            bool locked = reader.GetBool();

            if (locked)
            {
                _interactionLocks[interactionId] = peerId;
                _lockTimestamps[interactionId] = Time.time;
            }
            else
            {
                _interactionLocks.Remove(interactionId);
                _lockTimestamps.Remove(interactionId);
            }
        }

        private void HandleExitDoorProgressPacket(int peerId, PacketReader reader)
        {
            bool isHostSnapshot = reader.GetBool();
            if (isHostSnapshot)
            {
                if (_network.IsHost || !_network.IsPeerHost(peerId)) return;
                int sceneIndex = reader.GetInt();
                if (sceneIndex != SceneManager.GetActiveScene().buildIndex) return;
                _sharedExitAliveCount = Mathf.Clamp(reader.GetInt(), 0, 10);
                _sharedExitReadyCount = Mathf.Clamp(reader.GetInt(), 0, _sharedExitAliveCount);
                _sharedExitRequiredTime = Mathf.Max(0, reader.GetInt());
                _sharedExitContribution = Mathf.Clamp(reader.GetInt(), 0, _sharedExitRequiredTime);
                if (!_cooperativeEscapeChargingEnabled)
                    _localExitContribution = Mathf.Max(_localExitContribution, _sharedExitContribution);
                return;
            }

            // Only the host accepts client contribution updates.
            if (!_network.IsHost) return;
            int contributionSceneIndex = reader.GetInt();
            if (contributionSceneIndex != SceneManager.GetActiveScene().buildIndex) return;
            int contribution = reader.GetInt();
            if (!_remotePlayers.TryGetValue(peerId, out var remote) || remote.IsGhost)
                return;
            var battery = GetRemoteBatteryState(peerId);
            if (battery == null || battery.LocationID != 100 || battery.Charge < 0.1f ||
                PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return;

            if (_leaveDoor == null)
                _leaveDoor = Object.FindObjectOfType<LeaveDoorControl>();
            if (_leaveDoor == null) return;

            contribution = Mathf.Clamp(contribution, 0, _leaveDoor.doorLeaveRequiredTime);
            int previous = _remoteExitContributions.TryGetValue(peerId, out int oldValue) ? oldValue : 0;
            if (contribution <= previous) return;

            _remoteExitContributions[peerId] = contribution;
            UpdateExitDoorNetworkState(_leaveDoor, forceBroadcast: false);
        }

        private void HandleCrankSyncPacket(int peerId, PacketReader reader)
        {
            bool hasBattery = reader.GetBool();
            float charge = reader.GetFloat();
            Quaternion rotation = ReadQuaternion(reader);

            if (!_remoteCrankStates.TryGetValue(peerId, out var state))
                _remoteCrankStates[peerId] = state = new RemoteCrankState();
            state.HasBattery = hasBattery;
            state.Charge = charge;
            state.Rotation = rotation;
            RefreshRemoteCrankDisplay();
        }

        private void RefreshRemoteCrankDisplay()
        {
            // The crank is one shared visual but batteries are per-player. Preserve
            // one remote display owner until they release it; another player's empty
            // update must not hide an active player's battery or rotation.
            if (_remoteCrankDisplayPeerId < 0 ||
                !_remoteCrankStates.TryGetValue(_remoteCrankDisplayPeerId, out var selected) ||
                !selected.HasBattery)
            {
                _remoteCrankDisplayPeerId = -1;
                foreach (var entry in _remoteCrankStates)
                {
                    if (!entry.Value.HasBattery) continue;
                    _remoteCrankDisplayPeerId = entry.Key;
                    break;
                }
            }

            if (_remoteCrankDisplayPeerId >= 0 &&
                _remoteCrankStates.TryGetValue(_remoteCrankDisplayPeerId, out var displayState) &&
                displayState.HasBattery)
            {
                _remoteCrankChargeTarget = displayState.Charge;
                _remoteCrankRotTarget = displayState.Rotation;
                if (_remoteCrankChargeDisplay < 0.01f)
                    _remoteCrankChargeDisplay = displayState.Charge;
            }
            else
            {
                _remoteCrankDisplayPeerId = -1;
                _remoteCrankChargeTarget = 0f;
                _remoteCrankChargeDisplay = 0f;
                _remoteCrankRotTarget = Quaternion.identity;
                _remoteCrankRotDisplay = Quaternion.identity;
            }
        }

        private void ClearRemoteCrankStates()
        {
            _remoteCrankStates.Clear();
            _remoteCrankDisplayPeerId = -1;
            _remoteCrankChargeTarget = 0f;
            _remoteCrankChargeDisplay = 0f;
            _remoteCrankRotTarget = Quaternion.identity;
            _remoteCrankRotDisplay = Quaternion.identity;
        }

        private void HandleDeathGhostPacket(int peerId, PacketReader reader)
        {
            bool isGhost = reader.GetBool();
            int deathType = reader.GetInt();
            bool byPainting = reader.AvailableBytes > 0 && reader.GetBool();
            if (isGhost) RecordPeerDeath(peerId, deathType, byPainting);

            Plugin.LogDebug($"[Death] Received death packet from peer {peerId}: isGhost={isGhost}, deathType={deathType}");

            bool newlyGhosted = isGhost &&
                (!_remotePlayers.TryGetValue(peerId, out var existingRemote) || existingRemote == null || !existingRemote.IsGhost);
            if (newlyGhosted && _gauntletEnabled && _gauntletWipeOnAnyDeath && !_localIsGhost && deathType > 0)
                ApplyRemoteGauntletDeathCue(deathType, peerId);

            if (_remotePlayers.TryGetValue(peerId, out var remote))
            {
                remote.SetGhostState(isGhost);
                Plugin.LogDebug($"[Death] Set peer {peerId} ghost state to {isGhost}");
            }
            if (isGhost && _network.IsHost)
                TriggerGauntletWipe($"peer {peerId}", dyingPeerId: peerId);
            if (newlyGhosted)
                NotifyGameModePlayerDeath(peerId, false, deathType);
            if (isGhost) _peerEntityVisibility.Remove(peerId);
            if (isGhost) _targetedKillCooldowns.Remove(peerId);

            // A dead player's battery must not block a slot for the others
            if (isGhost && _remoteBatteryStates.ContainsKey(peerId))
            {
                _remoteBatteryStates[peerId].LocationID = 0;
                _remoteBatteryStates[peerId].Charge = 0f;
                _remoteBatteryStates[peerId].LeftHolding = false;
                _remoteBatteryStates[peerId].RightHolding = false;
                _remoteBatteryStates[peerId].InBackpack = false;
                Plugin.LogDebug($"[Death] Cleared battery state for dead peer {peerId}");
            }
            if (isGhost)
                _remoteExitContributions.Remove(peerId);
            else
                _remoteExitContributions[peerId] = 0;

            // Clear interaction locks held by the dead player specifically
            if (isGhost)
            {
                var peerLocks = new List<string>();
                foreach (var kvp in _interactionLocks)
                {
                    if (kvp.Value == peerId)
                        peerLocks.Add(kvp.Key);
                }
                foreach (var lockId in peerLocks)
                {
                    _interactionLocks.Remove(lockId);
                    _lockTimestamps.Remove(lockId);
                }
                if (peerLocks.Count > 0)
                    Plugin.LogDebug($"[Death] Cleared {peerLocks.Count} interaction locks from dead peer {peerId}");
            }

            // A death clears only that player's crank state; another player may
            // still be charging their own battery at the same station.
            if (isGhost)
            {
                _remoteCrankStates.Remove(peerId);
                RefreshRemoteCrankDisplay();
            }

            // The host owns the all-dead transition. If every client independently
            // returns to Home, each sends a "not ghost" update while leaving; that
            // can make the host mistake the transition for a revived player and
            // cancel its own pending Home load.
            if (_localIsGhost && isGhost && !_gauntletWipeInProgress)
            {
                bool anyoneAlive = false;
                foreach (var kvp in _remotePlayers)
                {
                    if (!kvp.Value.IsGhost) { anyoneAlive = true; break; }
                }

                if (!anyoneAlive && _network.IsHost)
                {
                    string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                    if (currentScene.Contains("Night"))
                    {
                        Plugin.Log.LogInfo("[Ghost] Host confirmed all players dead; scheduling synchronized Home transition");
                        _pendingHomeLoad = true;
                        _pendingHomeLoadTimer = 3.0f;
                        return;
                    }
                }
            }

            Plugin.LogDebug($"[Death] Partner death handled - LocalGhost={_localIsGhost}, RemoteGhost={isGhost}");
        }

        private void ApplyRemoteGauntletDeathCue(int deathType, int peerId)
        {
            var jsc = Object.FindObjectOfType<jumpscareController>();
            if (jsc == null)
            {
                Plugin.Log.LogWarning($"[Gauntlet] Could not play peer {peerId}'s death cue ({deathType}); jumpscareController was missing");
                return;
            }

            Plugin.LogDebug($"[Gauntlet] Replaying peer {peerId}'s death cue ({deathType}) locally");
            _applyingRemoteGauntletDeathCue = true;
            IsDyingThisFrame = true;
            try
            {
                switch (deathType)
                {
                    case 1: jsc.onDeathClown(); break;
                    case 2: jsc.onDeathHarold(); break;
                    case 3: jsc.onDeathSparky(); break;
                    case 4: jsc.onDeathHenry(); break;
                    case 5: jsc.onDeathSmiley(); break;
                    case 6: jsc.onDeathJeff(); break;
                    default:
                        Plugin.Log.LogWarning($"[Gauntlet] Unknown death cue type {deathType} from peer {peerId}");
                        return;
                }
            }
            finally
            {
                _applyingRemoteGauntletDeathCue = false;
            }

            // The normal death patches call this after notifying peers. The cue is
            // already a networked event, so enter the same ghost flow without rebroadcasting it.
            if (!_localIsGhost) BecomeGhost();
        }

        /// <summary>
        /// Send data to all peers
        /// </summary>
        private void SendToAllPeers(bool reliable = true)
        {
            if (_network == null || !_network.IsRunning) return;
            byte[] data = _writer.GetBytes();
            _network.SendToAll(data, reliable);
        }
    }
}
