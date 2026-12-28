using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public partial class PlayerSync
    {
        private void CheckExitDoorSync()
        {
            if (_leaveDoor == null)
                _leaveDoor = Object.FindObjectOfType<LeaveDoorControl>();
            if (_leaveDoor == null || !_network.IsRunning || _leaveDoor.doorLeaveRequiredTime <= 0)
                return;

            int requiredTime = _leaveDoor.doorLeaveRequiredTime;
            if (!_cooperativeEscapeChargingEnabled && _localExitContribution < _sharedExitContribution)
                _localExitContribution = _sharedExitContribution;
            bool puzzlesComplete = PuzzleMaster.totalCompletedPuzzles == PuzzleMaster.requiredPuzzles;
            bool localCharging = !_localIsGhost && puzzlesComplete &&
                BackpackControl.batteryLocationID == 100 && BackpackControl.batteryCharge >= 0.1f;
#if !QUEST
            // Nobody is there to carry the test PC's battery, so it charges its share once someone else starts.
            if (TestMode.StandIn && !_localIsGhost && puzzlesComplete && _remoteExitContributions.Values.Any(c => c > 0))
                localCharging = true;
#endif
            if (localCharging && _localExitContribution < requiredTime)
                _localExitContribution++;

            if (_network.IsHost)
            {
                UpdateExitDoorNetworkState(_leaveDoor, forceBroadcast: false);
                return;
            }

            if (localCharging && _localExitContribution != _lastSentExitContribution &&
                Time.time - _lastDoorSyncTime >= 0.1f)
            {
                _lastDoorSyncTime = Time.time;
                _lastSentExitContribution = _localExitContribution;
                SendExitDoorContribution(_localExitContribution);
            }
        }

        private int CountAliveExitPlayers()
        {
            int alive = _localIsGhost ? 0 : 1;
            foreach (int peerId in _connectedPeerIds)
            {
                if (!_remotePlayers.TryGetValue(peerId, out var remote) || remote == null || !remote.IsGhost)
                    alive++;
            }
            return alive;
        }

        private int GetExitDoorShareRequired()
        {
            int required = _leaveDoor != null ? _leaveDoor.doorLeaveRequiredTime : _sharedExitRequiredTime;
            if (required <= 0) return 0;
            if (!_cooperativeEscapeChargingEnabled) return required;
            int alive = Mathf.Max(1, ExitDoorAliveCount);
            return Mathf.CeilToInt((float)required / alive);
        }

        private int CountReadyExitPlayers(int shareRequired)
        {
            if (shareRequired <= 0) return 0;
            int ready = !_localIsGhost && _localExitContribution >= shareRequired ? 1 : 0;
            foreach (int peerId in _connectedPeerIds)
            {
                bool remoteAlive = !_remotePlayers.TryGetValue(peerId, out var remote) || remote == null || !remote.IsGhost;
                if (remoteAlive && _remoteExitContributions.TryGetValue(peerId, out int contribution) && contribution >= shareRequired)
                    ready++;
            }
            return ready;
        }

        private void UpdateExitDoorNetworkState(LeaveDoorControl door, bool forceBroadcast)
        {
            if (!_network.IsHost || door == null) return;
            int alive = CountAliveExitPlayers();
            int shareRequired = alive > 0 ? Mathf.CeilToInt((float)door.doorLeaveRequiredTime / alive) : door.doorLeaveRequiredTime;
            int sharedCharge = 0;
            int ready;
            if (_cooperativeEscapeChargingEnabled)
            {
                ready = alive > 0 ? CountReadyExitPlayers(shareRequired) : 0;
                _sharedExitContribution = 0;
                _sharedExitReadyCount = ready;
            }
            else
            {
                sharedCharge = _localExitContribution;
                foreach (int peerId in _connectedPeerIds)
                    if (_remoteExitContributions.TryGetValue(peerId, out int contribution))
                        sharedCharge = Mathf.Max(sharedCharge, contribution);
                sharedCharge = Mathf.Clamp(sharedCharge, 0, door.doorLeaveRequiredTime);
                _sharedExitContribution = sharedCharge;
                if (_localExitContribution < sharedCharge) _localExitContribution = sharedCharge;
                _sharedExitReadyCount = alive > 0 && sharedCharge >= door.doorLeaveRequiredTime ? alive : 0;
                ready = _sharedExitReadyCount;
            }

            _sharedExitAliveCount = alive;
            _sharedExitRequiredTime = door.doorLeaveRequiredTime;

            if (forceBroadcast || alive != _lastBroadcastExitAliveCount || _sharedExitReadyCount != _lastBroadcastExitReadyCount ||
                door.doorLeaveRequiredTime != _lastBroadcastExitRequiredTime || sharedCharge != _lastBroadcastSharedExitContribution)
            {
                _lastBroadcastExitAliveCount = alive;
                _lastBroadcastExitReadyCount = _sharedExitReadyCount;
                _lastBroadcastExitRequiredTime = door.doorLeaveRequiredTime;
                _lastBroadcastSharedExitContribution = sharedCharge;
                SendExitDoorSnapshot(alive, ready, door.doorLeaveRequiredTime);
            }
        }

        private void SendExitDoorContribution(int contribution)
        {
            foreach (int peerId in _connectedPeerIds)
            {
                if (!_network.IsPeerHost(peerId)) continue;
                _writer.Reset();
                _writer.Put(MpPacketType.ExitDoorProgress);
                _writer.Put(false); // Client contribution update
                _writer.Put(SceneManager.GetActiveScene().buildIndex);
                _writer.Put(contribution);
                _network.SendTo(peerId, _writer.GetBytes(), true);
                return;
            }
        }

        private void SendExitDoorSnapshot(int aliveCount, int readyCount, int requiredTime)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.ExitDoorProgress);
            _writer.Put(true); // Host snapshot
            _writer.Put(SceneManager.GetActiveScene().buildIndex);
            _writer.Put(aliveCount);
            _writer.Put(readyCount);
            _writer.Put(requiredTime);
            _writer.Put(_sharedExitContribution);
            SendToAllPeers(true);
        }

        private string _lastExitStatus;

        public void UpdateExitDoorVisual(LeaveDoorControl door)
        {
            if (door == null || door.doorLeaveRequiredTime <= 0) return;
            if (PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return; // Preserve the base game's puzzle counter until escape charging begins.

            int alive = ExitDoorAliveCount;
            int shareRequired = Mathf.CeilToInt((float)door.doorLeaveRequiredTime / Mathf.Max(1, alive));
            if (!_cooperativeEscapeChargingEnabled) shareRequired = door.doorLeaveRequiredTime;
            int ready = ExitDoorReadyCount;
            bool shareComplete = !_localIsGhost && (_cooperativeEscapeChargingEnabled
                ? _localExitContribution >= shareRequired
                : _sharedExitContribution >= shareRequired);
            bool teamComplete = alive > 0 && ready >= alive;
            int fillContribution = !_cooperativeEscapeChargingEnabled ? Mathf.Max(_localExitContribution, _sharedExitContribution) : _localExitContribution;
            float fill = shareRequired > 0 ? Mathf.Clamp01((float)fillContribution / shareRequired) : 0f;

            if (teamComplete) door.setYes();
            else door.setNo();
            if (door.doorLeaveHitbox != null) door.doorLeaveHitbox.SetActive(teamComplete);
            door.canLeave = teamComplete;
            if (door.fillImg != null) door.fillImg.fillAmount = fill;
            if (door.fillIcon != null) door.fillIcon.SetActive(_localExitContribution > 0);
            if (door.greenIcon != null) door.greenIcon.SetActive(teamComplete);
            if (door.redIcon != null) door.redIcon.SetActive(!teamComplete);

            var loadingLock = typeof(LeaveDoorControl).GameField("loadingBarLock");
            loadingLock?.SetValue(door, _localExitContribution > 0);

            string status = _localIsGhost
                ? $"GHOST • {ready}/{alive} READY"
                : !_cooperativeEscapeChargingEnabled
                    ? teamComplete ? "TEAM CHARGE DONE" : $"TEAM CHARGE {Mathf.RoundToInt(fill * 100f)}%"
                    : shareComplete ? $"SHARE DONE • {ready}/{alive} READY"
                    : $"SHARE {Mathf.RoundToInt(fill * 100f)}% • {ready}/{alive} READY";
            var puzzleCountField = typeof(LeaveDoorControl).GameField("puzzleCount");
            object puzzleCount = puzzleCountField?.GetValue(door);
            if (puzzleCount != null)
            {
                var labelComponent = puzzleCount as Component;
                if (labelComponent != null)
                {
                    GameFont.CaptureFrom(labelComponent);
                    if (!_exitLabelOriginalLocalPositions.TryGetValue(door, out var originalPosition))
                    {
                        originalPosition = labelComponent.transform.localPosition;
                        _exitLabelOriginalLocalPositions[door] = originalPosition;
                        var tmpLabel = labelComponent as TMP_Text;
                        if (tmpLabel != null)
                        {
                            tmpLabel.fontSize = 12f;
                            tmpLabel.fontSizeMin = 8f;
                            tmpLabel.fontSizeMax = 12f;
                            tmpLabel.enableAutoSizing = true;
                            tmpLabel.enableWordWrapping = false;
                            tmpLabel.overflowMode = TextOverflowModes.Truncate;
                            tmpLabel.alignment = TextAlignmentOptions.Center;
                        }
                        Plugin.LogDebug($"[Exit] Fitted team-charge label to the door panel (fontSize={tmpLabel?.fontSize}, rect={labelComponent.GetComponent<RectTransform>()?.rect.size})");
                    }
                    // Move the existing label out from the panel toward the local
                    // viewer. A local +Z offset can point into the door on some scenes.
                    Transform labelTransform = labelComponent.transform;
                    Transform labelParent = labelTransform.parent;
                    Vector3 originalWorldPosition = labelParent != null
                        ? labelParent.TransformPoint(originalPosition)
                        : originalPosition;
                    Vector3 toViewer = Camera.main != null
                        ? Camera.main.transform.position - originalWorldPosition
                        : labelTransform.forward;
                    Vector3 outward = labelTransform.forward;
                    if (Vector3.Dot(outward, toViewer) < 0f) outward = -outward;
                    labelTransform.position = originalWorldPosition + outward.normalized * 0.18f;
                }
                if (status != _lastExitStatus)
                {
                    _lastExitStatus = status;
                    Plugin.LogDebug($"[Exit] {status} (needed={shareRequired}, mine={_localExitContribution}, open={teamComplete})");
                }
                var textProperty = puzzleCount.GetType().GetProperty("text");
                textProperty?.SetValue(puzzleCount, status);
            }
        }

        // Track which puzzles have been completed to avoid race conditions
        private HashSet<int> _completedPuzzleIDs = new HashSet<int>();

        public void MarkPuzzleCompleted(int puzzleID)
        {
            _completedPuzzleIDs.Add(puzzleID);
            Plugin.LogDebug($"[Puzzle] Marked puzzle {puzzleID} as completed locally");
        }

        public bool IsPuzzleCompleted(int puzzleID)
        {
            return _completedPuzzleIDs.Contains(puzzleID);
        }

        public void SendPuzzleComplete(int puzzleID)
        {
            if (_network == null || !_network.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.PuzzleComplete);
            _writer.Put(puzzleID);
            _writer.Put(PuzzleMaster.totalCompletedPuzzles);
            SendToAllPeers(true);
            Plugin.LogDebug($"[Puzzle] Sent puzzle complete: puzzleID={puzzleID}, total={PuzzleMaster.totalCompletedPuzzles}");
        }

        private void HandlePuzzleComplete(PacketReader reader)
        {
            int puzzleID = reader.GetInt();
            int remoteTotalCompleted = reader.GetInt();

            Plugin.LogDebug($"[Puzzle] Received puzzle complete: puzzleID={puzzleID}, remoteTotal={remoteTotalCompleted}, localTotal={PuzzleMaster.totalCompletedPuzzles}");

            // Already counted
            if (_completedPuzzleIDs.Contains(puzzleID))
            {
                Plugin.LogDebug($"[Puzzle] Puzzle {puzzleID} already marked complete, skipping");
                return;
            }

            // Count it, but leave the board to a player who has their own battery in it.
            // Their onWin() then finishes the puzzle without counting it again.
            bool localBatteryHere = puzzleID == BackpackControl.batteryLocationID && BackpackControl.batteryCharge > 0f;
            if (localBatteryHere)
            {
                Plugin.LogDebug($"[Puzzle] Local battery is in puzzle {puzzleID} — skipping remote completion (local player is solving it)");
                PuzzleMaster.totalCompletedPuzzles++;
                _completedPuzzleIDs.Add(puzzleID);
                return;
            }

            _completedPuzzleIDs.Add(puzzleID);

            // Count up instead of copying the other player's total, which may be out of date
            PuzzleMaster.totalCompletedPuzzles++;
            Plugin.LogDebug($"[Puzzle] Incremented local total to {PuzzleMaster.totalCompletedPuzzles}");

            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }

            if (_puzzleMaster != null)
            {
                PuzzleController[] controllers = new PuzzleController[] {
                    _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                    _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                    _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
                };

                foreach (var controller in controllers)
                {
                    if (controller != null && controller.thisPuzzleID == puzzleID)
                    {
                        var pcType = typeof(PuzzleController);
                        var completedField = pcType.GameField("puzzleHasCompleted");
                        completedField.SetValue(controller, true);

                        // Without this, a battery placed here later would win at once
                        var totalCompField = pcType.GameField("totalCompletions");
                        if (totalCompField != null)
                            totalCompField.SetValue(controller, 0);

                        for (int i = 0; i < controller.cubeList.Length; i++)
                            controller.cubeList[i].setThisID(0);

                        if (controller.fanspin != null)
                            controller.fanspin.isOn = true;
                        controller.thisMapIndicator?.SetActive(true);

                        controller.winAudio?.Play();

                        Plugin.LogDebug($"Marked puzzle {puzzleID} as complete (board cleared)");
                        break;
                    }
                }
            }
        }

        private bool _isReceivingPuzzleBlock = false;
        public bool IsReceivingPuzzleBlock => _isReceivingPuzzleBlock;

        // Shows the other players how a puzzle is coming along, block by block
        public void SendPuzzleBlock(int puzzleID, int blockNumber, int blockIDValue)
        {
            if (_network == null || !_network.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.PuzzleBlock);
            _writer.Put(puzzleID);
            _writer.Put(blockNumber);
            _writer.Put(blockIDValue);
            SendToAllPeers(true);
        }

        private void HandlePuzzleBlock(PacketReader reader)
        {
            int puzzleID = reader.GetInt();
            int blockNumber = reader.GetInt();
            int blockIDValue = reader.GetInt();

            if (_puzzleMaster == null)
            {
                _puzzleMaster = Object.FindObjectOfType<PuzzleMaster>();
            }
            if (_puzzleMaster == null) return;

            PuzzleController[] controllers = new PuzzleController[] {
                _puzzleMaster.pCon1, _puzzleMaster.pCon2, _puzzleMaster.pCon3,
                _puzzleMaster.pCon4, _puzzleMaster.pCon5, _puzzleMaster.pCon6,
                _puzzleMaster.pCon7, _puzzleMaster.pCon8, _puzzleMaster.pCon9
            };

            foreach (var controller in controllers)
            {
                if (controller != null && controller.thisPuzzleID == puzzleID)
                {
                    if (blockNumber >= 0 && blockNumber < controller.cubeList.Length)
                    {
                        _isReceivingPuzzleBlock = true;
                        controller.cubeList[blockNumber].setThisID(blockIDValue);
                        _isReceivingPuzzleBlock = false;
#if QUEST
                        PuzzleBlockWatcher.RemoteChange(controller, blockNumber, blockIDValue);
#endif
                    }
                    break;
                }
            }
        }

        // Clown nose
        private bool _isReceivingHonk = false;
        public bool IsReceivingHonk => _isReceivingHonk;

        public void SendClownHonk()
        {
            if (_network == null || !_network.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.ClownHonk);
            SendToAllPeers(true);
        }

        private void HandleClownHonk(PacketReader reader)
        {
            var clownNose = Object.FindObjectOfType<clownNose>();
            if (clownNose != null && clownNose.honkSound != null)
            {
                _isReceivingHonk = true;
                clownNose.honkSound.Play();
                _isReceivingHonk = false;
            }
        }

        // Where the clown sits
        private clownRandom _clownRandom;

        public void SendClownState(clownRandom clown)
        {
            if (_network == null || !_network.IsRunning || !ShouldControlMonsters) return;

            _writer.Reset();
            _writer.Put(MpPacketType.ClownState);
            _writer.Put(clown.clown1.activeSelf);
            _writer.Put(clown.clown2.activeSelf);
            _writer.Put(clown.clown3.activeSelf);
            _writer.Put(clown.clown4.activeSelf);
            _writer.Put(clown.clown5.activeSelf);
            _writer.Put(clown.clown6.activeSelf);
            _writer.Put(clown.clown7.activeSelf);
            SendToAllPeers(true);
            Plugin.LogDebug("[Controller] Sent clown state");
        }

        public void SendClownAttack()
        {
            if (_network == null || !_network.IsRunning || !ShouldControlMonsters) return;

            _writer.Reset();
            _writer.Put(MpPacketType.ClownAttack);
            SendToAllPeers(true);
        }

        private void HandleClownState(PacketReader reader)
        {
            bool c1 = reader.GetBool();
            bool c2 = reader.GetBool();
            bool c3 = reader.GetBool();
            bool c4 = reader.GetBool();
            bool c5 = reader.GetBool();
            bool c6 = reader.GetBool();
            bool c7 = reader.GetBool();

            if (_clownRandom == null)
            {
                _clownRandom = Object.FindObjectOfType<clownRandom>();
            }

            if (_clownRandom != null)
            {
                _clownRandom.clown1.SetActive(c1);
                _clownRandom.clown2.SetActive(c2);
                _clownRandom.clown3.SetActive(c3);
                _clownRandom.clown4.SetActive(c4);
                _clownRandom.clown5.SetActive(c5);
                _clownRandom.clown6.SetActive(c6);
                _clownRandom.clown7.SetActive(c7);
                ClownUpdatePatch.EndAttack(_clownRandom);
            }
        }

        private void HandleClownAttack(PacketReader reader)
        {
            if (_clownRandom == null)
            {
                _clownRandom = Object.FindObjectOfType<clownRandom>();
            }

            if (_clownRandom != null)
            {
                _clownRandom.clown1.SetActive(false);
                _clownRandom.clown2.SetActive(false);
                _clownRandom.clown3.SetActive(false);
                _clownRandom.clown4.SetActive(false);
                _clownRandom.clown5.SetActive(false);
                _clownRandom.clown6.SetActive(false);
                _clownRandom.clown7.SetActive(false);

                var attackField = typeof(clownRandom).GameField("clownAttackingSwitch");
                attackField?.SetValue(_clownRandom, true);
            }
        }

        // Vent and crawl sounds
        private bool _isReceivingVentSound = false;
        public bool IsReceivingVentSound => _isReceivingVentSound;

        public void SendVentSound(Vector3 position, int soundIndex)
        {
            if (_network == null || !_network.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.VentSound);
            WriteVector3(_writer, position);
            _writer.Put(soundIndex);
            SendToAllPeers(true);
        }

        public void SendCrawlSound(Vector3 position, bool inMainRoom)
        {
            if (_network == null || !_network.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.VentSound);
            WriteVector3(_writer, position);
            _writer.Put(2); // 2 = crawling, with room info
            _writer.Put(inMainRoom);
            SendToAllPeers(true);
        }

        private void HandleVentSound(PacketReader reader)
        {
            Vector3 position = ReadVector3(reader);
            int soundType = reader.GetInt();

            _isReceivingVentSound = true;

            if (soundType == 0)
            {
                // Ambient vent sound at the received position
                var ventPlayer = Object.FindObjectOfType<ventSoundPlayer>();
                if (ventPlayer != null && ventPlayer.soundPrefab != null)
                {
                    var spawnedSound = Object.Instantiate(ventPlayer.soundPrefab);
                    spawnedSound.transform.position = position;
                }
            }
            else if (soundType == 1)
            {
                // Crawl sound without room info
                PlayRemoteCrawlSound(position, false);
            }
            else if (soundType == 2)
            {
                // Crawl sound with room info
                bool inMainRoom = reader.GetBool();
                PlayRemoteCrawlSound(position, inMainRoom);
            }

            _isReceivingVentSound = false;
        }

        private void PlayRemoteCrawlSound(Vector3 position, bool inMainRoom)
        {
            var crawlSound = Object.FindObjectOfType<crawlSoundContrl>();
            if (crawlSound == null) return;

            AudioSource source;
            if (inMainRoom)
            {
                // In main room, use the walking sound
                source = crawlSound.w1;
            }
            else
            {
                // In vents, pick a random crawl sound
                AudioSource[] sources = { crawlSound.m1, crawlSound.m2, crawlSound.m3, crawlSound.m4 };
                source = sources[UnityEngine.Random.Range(0, sources.Length)];
            }

            if (source == null || source.clip == null) return;

            // Create a temporary 3D audio source at the remote player's position
            float pitch = UnityEngine.Random.Range(0.8f, 1.2f);
            var tempGO = new GameObject("RemoteCrawlSound");
            tempGO.transform.position = position;
            var tempAudio = tempGO.AddComponent<AudioSource>();
            tempAudio.clip = source.clip;
            tempAudio.pitch = pitch;
            tempAudio.spatialBlend = 1f;
            tempAudio.volume = source.volume;
            tempAudio.maxDistance = 10f;
            tempAudio.rolloffMode = AudioRolloffMode.Linear;
            tempAudio.Play();
            Object.Destroy(tempGO, source.clip.length + 0.1f);
        }

        // --- Death and ghosts ---

        // Where the player stands when the level starts
        public void CaptureSpawnPoint()
        {
            if (_spawnPointCaptured) return;

            // onEnterRoom lifts the player after 3.25 s, and debugSwitch
            // turns true then. Before that the height is wrong.
            var mtc = Object.FindObjectOfType<MoveTypeController>();
            if (mtc != null && mtc.debugSwitch && mtc.playerObj != null)
            {
                _levelSpawnPoint = mtc.playerObj.transform.position;
                _spawnPointCaptured = true;
                Plugin.LogDebug($"[Ghost] Captured spawn point from playerObj (standing): {_levelSpawnPoint}");
            }
        }

        // Send death notification to other players (for UI display)
        public void SendDeathGhost(bool isGhost, int deathType)
        {
            Plugin.LogDebug($"[Death] SendDeathGhost called: isGhost={isGhost}, deathType={deathType}, inSession={_network?.IsRunning}, localIsGhost={_localIsGhost}");

            if (TestMode.Immortal && isGhost) return;
            if (_network == null || !_network.IsRunning)
            {
                Plugin.LogDebug("[Death] Not connected, skipping send");
                return;
            }

            // Prevent sending multiple death notifications
            if (isGhost && _localIsGhost)
            {
                Plugin.LogDebug($"[Death] Already a ghost, skipping duplicate death notification");
                return;
            }

            _writer.Reset();
            _writer.Put(MpPacketType.DeathGhost);
            _writer.Put(isGhost);
            _writer.Put(deathType);
            _writer.Put(DyingToPainting);
            SendToAllPeers(true);
            if (isGhost) RecordDeath(_network.LocalPlayerId, deathType, DyingToPainting);
            Plugin.LogDebug($"[Death] Sent death notification: deathType={deathType}");

            if (isGhost) TriggerGauntletWipe("local player", localPlayerDying: true);
            if (isGhost) NotifyGameModePlayerDeath(-1, true, deathType);

            // Mark ourselves as ghost and trigger scene reload
            if (isGhost)
            {
                IsDyingThisFrame = true;
                BecomeGhost();
            }
        }

        /// <summary>
        /// Called when local player dies - becomes a ghost and reloads the scene
        /// </summary>
        public void BecomeGhost()
        {
            string currentScene = SceneManager.GetActiveScene().name;

            Plugin.LogDebug($"[Ghost] BecomeGhost: scene={currentScene}, alreadyGhost={_localIsGhost}, remotePlayers={_remotePlayers.Count}");

            if (!currentScene.Contains("Night"))
            {
                Plugin.LogDebug("[Ghost] Not in Night scene, aborting");
                return;
            }

            // Is anyone else still alive?
            bool partnerAlive = _remotePlayers.Values.Any(remote => !remote.IsGhost);

            Plugin.LogDebug($"[Ghost] partnerAlive={partnerAlive}");

            if (!partnerAlive && !_gauntletEnabled)
            {
                Plugin.LogDebug("[Ghost] No alive partners - all players dead, going to Home");
                ResetGhostState();
                return;
            }

            if (!partnerAlive && _gauntletEnabled)
                Plugin.LogDebug("[Gauntlet] Final player died; remain in ghost state while the host restarts the run");

            Plugin.LogDebug($"[Ghost] Partner alive - becoming ghost in {currentScene}");
            _localIsGhost = true;
            _localExitContribution = 0;

            // A ghost has no battery
            BackpackControl.batteryLocationID = 0;
            BackpackControl.batteryCharge = 0f;
            BackpackControl.batteryIsInBackpack = false;

            // Lets GhostSceneInterceptPatch catch the LoadScene("Home") at the end of the death
            // coroutine and bring the world back without loading a scene
            IsGhostSceneReload = true;
        }

        private GameObject _ghostVisionLight;

        /// <summary>
        /// Create a subtle ambient light attached to the ghost player's head
        /// so they can see even without a flashlight
        /// </summary>
        private void CreateGhostVision()
        {
            if (_ghostVisionLight != null)
            {
                Object.Destroy(_ghostVisionLight);
                _ghostVisionLight = null;
            }

            Camera cam = Camera.main;
            if (cam == null) cam = Object.FindObjectOfType<Camera>();
            if (cam == null)
            {
                Plugin.Log.LogWarning("[Ghost] No camera found for ghost vision");
                return;
            }

            // Create a point light that follows the ghost
            _ghostVisionLight = new GameObject("GhostVision");
            _ghostVisionLight.transform.SetParent(cam.transform);
            _ghostVisionLight.transform.localPosition = Vector3.zero;

            var light = _ghostVisionLight.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.6f, 0.6f, 0.8f); // Slight blue tint for ghostly feel
            light.intensity = 0.8f;
            light.range = 6f;
            light.shadows = LightShadows.None;

            Plugin.LogDebug("[Ghost] Created ghost vision light");
        }

        /// <summary>
        /// Destroy ghost vision light
        /// </summary>
        private void DestroyGhostVision()
        {
            if (_ghostVisionLight != null)
            {
                Object.Destroy(_ghostVisionLight);
                _ghostVisionLight = null;
            }
        }

        private float _ghostTeleportDelay = 0f;

        /// <summary>
        /// Teleport ghost to partner without scene reload. Called from GhostSceneInterceptPatch.
        /// </summary>
        public void TeleportToPartner()
        {
            Plugin.LogDebug($"[Ghost] TeleportToPartner called, setting delay=2.5s, spawnCaptured={_spawnPointCaptured}, spawnPoint={_levelSpawnPoint}");
            _ghostTeleportDelay = 2.5f;

            // Create ghost vision light so the ghost can see
            CreateGhostVision();

            // Re-send ghost state so remote players know we're a ghost
            _writer.Reset();
            _writer.Put(MpPacketType.DeathGhost);
            _writer.Put(true);
            _writer.Put(0); // ghost respawn
            SendToAllPeers(true);
        }

        /// <summary>
        /// Update ghost teleport (called from main Update)
        /// </summary>
        private void UpdateGhostTeleport()
        {
            if (_ghostTeleportDelay <= 0f) return;

            _ghostTeleportDelay -= Time.deltaTime;
            if (_ghostTeleportDelay > 0f) return;

            // Standing means in the main room, where no teleport is needed
            var mtc = Object.FindObjectOfType<MoveTypeController>();
            if (mtc != null && mtc.debugSwitch)
            {
                Plugin.LogDebug("[Ghost] Player was standing when died — no teleport needed");
                return;
            }

            // Crawling means in the vents: stand up at the spawn point in the main room
            if (mtc != null)
            {
                mtc.debugSwitch = true;
                if (mtc.ccol != null) mtc.ccol.height = mtc.standingHeight;
                if (mtc.cmpb != null) mtc.cmpb.moveSpeed = mtc.standingSpeed;
            }

            var gorillaPlayer = _gorillaPlayer ?? GorillaPlayer.Instance
                ?? Object.FindObjectOfType<GorillaPlayer>();
            if (gorillaPlayer != null) gorillaPlayer.maxArmLength = 0f;

            Vector3 targetPos = _levelSpawnPoint;

            if (!_spawnPointCaptured)
            {
                // Fallback: try partner position
                foreach (var kvp in _remotePlayers)
                {
                    if (kvp.Value.Head != null)
                    {
                        targetPos = kvp.Value.Head.transform.position;
                        break;
                    }
                }
            }

            // Use the floor. The spawn point includes the standing height, and head tracking
            // would add it a second time
            targetPos.y = 0f;

            Plugin.LogDebug($"[Ghost] Teleporting to {(_spawnPointCaptured ? "spawn" : "partner")} at floor level: {targetPos}");
            TeleportLocalPlayer(targetPos);
        }

        /// <summary>
        /// Teleport the local player to a position
        /// </summary>
        private void TeleportLocalPlayer(Vector3 position)
        {
            // Looked up again, because _gorillaPlayer may be null here
            var gorillaPlayer = _gorillaPlayer ?? GorillaPlayer.Instance;
            if (gorillaPlayer == null)
                gorillaPlayer = Object.FindObjectOfType<GorillaPlayer>();

            if (gorillaPlayer != null)
            {
                var rbField = typeof(GorillaPlayer).GameField("playerRigidBody");
                var rb = rbField?.GetValue(gorillaPlayer) as Rigidbody;

                if (rb != null)
                {
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.position = position;
                    rb.transform.position = position;
                }

                gorillaPlayer.transform.position = position;

                // Otherwise the locomotion sees one huge step
                var lastLeftField = typeof(GorillaPlayer).GameField("lastLeftHandPosition");
                var lastRightField = typeof(GorillaPlayer).GameField("lastRightHandPosition");
                var lastHeadField = typeof(GorillaPlayer).GameField("lastHeadPosition");

                if (lastLeftField != null && gorillaPlayer.leftHandTransform != null)
                    lastLeftField.SetValue(gorillaPlayer, gorillaPlayer.leftHandTransform.position);
                if (lastRightField != null && gorillaPlayer.rightHandTransform != null)
                    lastRightField.SetValue(gorillaPlayer, gorillaPlayer.rightHandTransform.position);

                var headColliderField = typeof(GorillaPlayer).GameField("headCollider");
                if (lastHeadField != null && headColliderField != null)
                {
                    var hc = headColliderField.GetValue(gorillaPlayer) as SphereCollider;
                    if (hc != null) lastHeadField.SetValue(gorillaPlayer, hc.transform.position);
                }

                _gorillaPlayer = gorillaPlayer;

                Plugin.LogDebug($"[Ghost] Teleported GorillaPlayer to {position}, rb.position={rb?.position}");
                return;
            }

            Plugin.Log.LogWarning("[Ghost] GorillaPlayer not found even via FindObjectOfType!");
        }

        /// <summary>
        /// Reset ghost state (called on disconnect or returning to Home normally)
        /// </summary>
        public void ResetGhostState()
        {
            bool wasGhost = _localIsGhost;
            _localIsGhost = false;
            RestoreGhostEntityRenderers();
            _pendingHomeLoad = false;
            _pendingHomeLoadTimer = 0f;
            _ghostTeleportDelay = 0f;
            IsGhostSceneReload = false;
            DestroyGhostVision();

            // Tell the others that this player is alive again
            if (wasGhost && _network != null && _network.IsRunning)
            {
                _writer.Reset();
                _writer.Put(MpPacketType.DeathGhost);
                _writer.Put(false);
                _writer.Put(0);
                SendToAllPeers(true);
            }

            Plugin.LogDebug("[Ghost] Ghost state reset");
        }

        #region Version Check

        private void SendVersionCheck(int peerId, bool isRetry = false)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.VersionCheck);
            _writer.Put(PluginInfo.PLUGIN_VERSION);
            var modes = GameModeAPI.RegisteredModes;
            _writer.Put(Math.Min(modes.Count, 128));
            for (int i = 0; i < modes.Count && i < 128; i++)
            {
                _writer.Put(modes[i].Id);
                _writer.Put(modes[i].ProtocolVersion);
            }
            _network.SendTo(peerId, _writer.GetBytes(), true);
            if (isRetry)
                Plugin.LogDebug($"Retrying version handshake with peer {peerId}");
            else
                Plugin.LogDebug($"Sent version {PluginInfo.PLUGIN_VERSION} to peer {peerId}");
        }

        private void HandleVersionCheck(int peerId, PacketReader reader)
        {
            string theirVersion = reader.GetString();
            var peerModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (reader.AvailableBytes >= 4)
                {
                    int modeCount = reader.GetInt();
                    if (modeCount < 0 || modeCount > 128) return;
                    for (int i = 0; i < modeCount; i++)
                    {
                        string modeId = reader.GetString();
                        string protocolVersion = reader.GetString();
                        if (modeId.Length <= 64 && protocolVersion.Length <= 32) peerModes[modeId] = protocolVersion;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[GameModeAPI] Invalid mode compatibility list from peer {peerId}: {ex.Message}");
                return;
            }
            _peerGameModes[peerId] = peerModes;
            _peerVersions[peerId] = theirVersion;

            Plugin.LogDebug($"Peer {peerId} version: {theirVersion} (ours: {PluginInfo.PLUGIN_VERSION})");

            if (theirVersion != PluginInfo.PLUGIN_VERSION)
            {
                Plugin.Log.LogWarning($"VERSION MISMATCH! Peer {peerId} has {theirVersion}, we have {PluginInfo.PLUGIN_VERSION}");
            }
            else
            {
                _targetedKillCooldowns.Remove(peerId);
                if (_network.IsHost)
                {
                    if (_activeGameModeId != GameModeRegistry.StandardId &&
                        _activeGameModeId != GameModeRegistry.GauntletId &&
                        (!peerModes.TryGetValue(_activeGameModeId, out string peerProtocol) ||
                         GameModeRegistry.Find(_activeGameModeId) == null ||
                         !string.Equals(peerProtocol, GameModeRegistry.Find(_activeGameModeId).ProtocolVersion, StringComparison.Ordinal)))
                    {
                        Plugin.Log.LogWarning($"[GameModeAPI] Peer {peerId} does not have '{_activeGameModeId}'. Returning the session to Standard mode.");
                        if (CanEditModifiers) SetActiveGameMode(GameModeRegistry.StandardId);
                    }
                    SendModifierSettings(peerId);
                    SendReadyStatus(peerId);
                }
            }
        }

        #endregion

        #region Ping/Pong

        private void SendPingToAll()
        {
            float sendTime = Time.realtimeSinceStartup;

            foreach (var peerId in _connectedPeerIds)
            {
                _pendingPings[peerId] = sendTime;

                _writer.Reset();
                _writer.Put(MpPacketType.Ping);
                _writer.Put(sendTime);
                _network.SendTo(peerId, _writer.GetBytes(), false);  // Unreliable for speed
            }
        }

        private void HandlePing(int peerId, PacketReader reader)
        {
            float theirTime = reader.GetFloat();

            // Send pong back with their timestamp
            _writer.Reset();
            _writer.Put(MpPacketType.Pong);
            _writer.Put(theirTime);
            _network.SendTo(peerId, _writer.GetBytes(), false);
        }

        private void HandlePong(int peerId, PacketReader reader)
        {
            float sentTime = reader.GetFloat();
            float roundTrip = (Time.realtimeSinceStartup - sentTime) * 1000f;  // Convert to ms
            _peerPings[peerId] = roundTrip;
            _pendingPings.Remove(peerId);
        }

        #endregion

        #region Host Migration

        #endregion

        #region Vent Door Sync

        // Track vent doors by their instance ID to avoid duplicates
        private Dictionary<int, float> _ventDoorTimers = new Dictionary<int, float>();
        private Dictionary<int, float> _ventDoorReceiveTimers = new Dictionary<int, float>();
        private Dictionary<int, float> _ventDoorSendLogTimers = new Dictionary<int, float>();
        private Dictionary<int, float> _ventDoorReceiveLogTimers = new Dictionary<int, float>();
        private const float VENT_DOOR_REFRESH_INTERVAL = 0.1f;
        private const float VENT_DOOR_RECEIVE_INTERVAL = 0.08f;
        private const float VENT_DOOR_LOG_INTERVAL = 2f;

        public void SendVentDoorTrigger(int ventId, Vector3 position)
        {
            if (_network == null || !_network.IsRunning) return;

            float now = Time.realtimeSinceStartup;
            if (_ventDoorTimers.TryGetValue(ventId, out float lastSent) &&
                now - lastSent < VENT_DOOR_REFRESH_INTERVAL)
                return;
            _ventDoorTimers[ventId] = now;

            if (!_ventDoorSendLogTimers.TryGetValue(ventId, out float lastLog) || now - lastLog >= VENT_DOOR_LOG_INTERVAL)
            {
                _ventDoorSendLogTimers[ventId] = now;
                Plugin.LogDebug($"[Vent] Sending rate-limited door refresh at {position}");
            }

            _writer.Reset();
            _writer.Put(MpPacketType.VentDoor);
            _writer.Put(ventId);
            WriteVector3(_writer, position);
            // This is a short-lived state refresh, not a one-time action. A lost
            // heartbeat is corrected by the next one, so keep it off the reliable queue.
            SendToAllPeers(false);
        }

        private void HandleVentDoor(int peerId, PacketReader reader)
        {
            int remoteVentId = reader.GetInt();
            Vector3 position = ReadVector3(reader);

            // Find the vent door closest to this position
            var vents = Object.FindObjectsOfType<VentAnimControl>();
            VentAnimControl closest = null;
            float closestDist = float.MaxValue;

            foreach (var vent in vents)
            {
                float dist = Vector3.Distance(vent.transform.position, position);
                if (dist < closestDist)
                {
                    closestDist = dist;
                    closest = vent;
                }
            }

            if (closest != null && closestDist < 2f)
            {
                float now = Time.realtimeSinceStartup;
                int localVentId = closest.GetInstanceID();
                if (_ventDoorReceiveTimers.TryGetValue(localVentId, out float lastReceived) &&
                    now - lastReceived < VENT_DOOR_RECEIVE_INTERVAL)
                    return;
                _ventDoorReceiveTimers[localVentId] = now;

                // Refresh the game's 10-tick open timer from the remote player's
                // rate-limited heartbeat. Ignore excess packets instead of replaying them.
                var timerField = typeof(VentAnimControl).GameField("timer1");
                if (timerField != null)
                {
#if QUEST
                    // The Quest build recognizes a local trigger by the value 10, so a remote one uses 9.
                    timerField.SetValue(closest, 9);
#else
                    timerField.SetValue(closest, 10);
#endif
                    if (!_ventDoorReceiveLogTimers.TryGetValue(localVentId, out float lastLog) || now - lastLog >= VENT_DOOR_LOG_INTERVAL)
                    {
                        _ventDoorReceiveLogTimers[localVentId] = now;
                        Plugin.LogDebug($"[Vent] Refreshed local door from peer {peerId}, remote vent {remoteVentId} (distance={closestDist:F2})");
                    }
                }
            }
        }

        #endregion

        #region Painting Death Sync

        #endregion

        #region End Scene Sync

        private EndControl _endControl;
        private int _lastEndImageID = -1;
        private float _lastEndBarFill = -1f;

        public void CheckEndSceneSync()
        {
            // Only host syncs end scene progress
            if (_network == null || !_network.IsRunning || !_network.IsHost) return;

            if (_endControl == null)
            {
                _endControl = Object.FindObjectOfType<EndControl>();
            }

            if (_endControl == null) return;

            // Sync when imageID changes or barFill changes significantly
            bool imageChanged = _endControl.imageID != _lastEndImageID;
            bool barChanged = Mathf.Abs(_endControl.barFill1 - _lastEndBarFill) > 50f;

            if (imageChanged || barChanged)
            {
                _lastEndImageID = _endControl.imageID;
                _lastEndBarFill = _endControl.barFill1;
                SendEndProgress(_endControl.imageID, _endControl.barFill1);
            }
        }

        private void SendEndProgress(int imageID, float barFill)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.EndProgress);
            _writer.Put(imageID);
            _writer.Put(barFill);
            SendToAllPeers(true);
        }

        private void HandleEndProgress(PacketReader reader)
        {
            int imageID = reader.GetInt();
            float barFill = reader.GetFloat();

            if (_endControl == null)
            {
                _endControl = Object.FindObjectOfType<EndControl>();
            }

            if (_endControl != null)
            {
                _endControl.imageID = imageID;
                _endControl.barFill1 = barFill;
            }
        }

        #endregion
    }
}
