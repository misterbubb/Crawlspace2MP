using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using GorillaLocomotion;
using TMPro;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    public partial class PlayerSync
    {
        private void UpdateSyncedMonsterInterpolation()
        {
            if (ShouldControlMonsters) return;
            float positionT = Mathf.Clamp01(Time.deltaTime * 12f);
            float rotationT = Mathf.Clamp01(Time.deltaTime * 12f);
            if (_hasHenryTarget && _henry != null)
            {
                _henry.transform.position = Vector3.Lerp(_henry.transform.position, _targetHenryPosition, positionT);
                _henry.transform.rotation = Quaternion.Slerp(_henry.transform.rotation, _targetHenryRotation, rotationT);
            }
            if (_hasHaroldTarget && _harold != null)
            {
                _harold.transform.position = Vector3.Lerp(_harold.transform.position, _targetHaroldPosition, positionT);
                _harold.transform.rotation = Quaternion.Slerp(_harold.transform.rotation, _targetHaroldRotation, rotationT);
            }
        }

        private void CheckCalendarChange()
        {
            // Only host syncs calendar selection
            if (!_steam.IsHost) return;

            int currentNight = calenderControl.nightSelected;
            if (currentNight != _lastNightSelected)
            {
                _lastNightSelected = currentNight;
                ClearDoorReadyState(broadcast: true);
                SendNightSelected(currentNight);
            }
        }

        private void CheckTvSync()
        {
            // Only host syncs TV
            if (!_steam.IsHost) return;

            // Ghost host shouldn't sync TV — fresh scene state would desync client
            if (_localIsGhost) return;

            // Only sync periodically
            if (Time.time - _lastTvSyncTime < _tvSyncInterval) return;
            _lastTvSyncTime = Time.time;

            // Find TV if not cached
            if (_tvVideoPlayer == null)
            {
                var tvControl = Object.FindObjectOfType<tvControl>();
                if (tvControl != null && tvControl.TVVP != null)
                {
                    _tvVideoPlayer = tvControl.TVVP;
                }
                else
                {
                    // Also try MoviePlayerSample
                    var moviePlayer = Object.FindObjectOfType<MoviePlayerSample>();
                    if (moviePlayer != null)
                    {
                        _tvVideoPlayer = moviePlayer.GetComponent<UnityEngine.Video.VideoPlayer>();
                        if (_tvVideoPlayer != null)
                        {
                            Plugin.LogDebug($"Found TV VideoPlayer");
                        }
                    }
                }
            }

            if (_tvVideoPlayer != null && _tvVideoPlayer.isPlaying)
            {
                SendTvSync(_tvVideoPlayer.frame);
            }
        }

        private void SendTvSync(long frame)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.TvSync);
            _writer.Put(frame);
            SendToAllPeers(true);
        }

        private void CheckPaintingSync()
        {
            // Only host syncs paintings
            if (!_steam.IsHost) return;

            // Ghost host shouldn't sync paintings — client handles their own after host dies
            if (_localIsGhost) return;

            // Only sync periodically
            if (Time.time - _lastPaintingSyncTime < _paintingSyncInterval) return;
            _lastPaintingSyncTime = Time.time;

            // Find painting controller if not cached
            if (_paintingControl == null)
            {
                _paintingControl = Object.FindObjectOfType<paintingControl>();
            }

            if (_paintingControl != null)
            {
                SendPaintingSync();
            }
        }

        private void SendPaintingSync()
        {
            _writer.Reset();
            _writer.Put(MpPacketType.PaintingSync);

            // Send painting IDs (which image is shown)
            _writer.Put(_paintingControl.intpaintingTall1);
            _writer.Put(_paintingControl.intpaintingTall2);
            _writer.Put(_paintingControl.intpaintingTall3);
            _writer.Put(_paintingControl.intpaintingSquare1);
            _writer.Put(_paintingControl.intpaintingSquare2);
            _writer.Put(_paintingControl.intpaintingSquare3);

            SendToAllPeers(true);
        }

        private void SendNightSelected(int night)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.NightSelected);
            _writer.Put(night);
            SendToAllPeers(true);
            Plugin.LogDebug($"[Host] Sent night selection: {night}");
        }

        private void CheckSceneChange()
        {
            string currentScene = SceneManager.GetActiveScene().name;
            if (currentScene != _lastScene)
            {
                Plugin.LogDebug($"Scene changed: {_lastScene} -> {currentScene}");
                string previousScene = _lastScene;
                _lastScene = currentScene;

                // Only host broadcasts scene changes, and only if not loading from sync
                if (_steam.IsHost && !IsLoadingFromSync)
                {
                    SendSceneChange(currentScene);
                }

                // Reset cached references since they're invalid in new scene
                _gorillaPlayer = null;
                _handControl = null;
                _mainCamera = null;
                _moveController = null;
                _ovrHead = null;
                _ovrLeftHand = null;
                _ovrRightHand = null;
                _nextTrackingReferenceSearchTime = 0f;
                _localFlashlight = null;
                _localFlashlightControl = null;
                _tvVideoPlayer = null;
                _paintingControl = null;
                _sparky = null;
                _jeff = null;
                _smile = null;
                _henry = null;
                _harold = null;
                _clown = null;
                _puzzleMaster = null;
                _puzzleInitSent = false;
                _puzzleInitStartWaited = false;
                _puzzleInitApplied = false;
                _puzzleInitReapplyTimer = 0f;
                _puzzleInitCompletedStates = null;
                _puzzleInitActiveStates = null;
                _completedPuzzleIDs.Clear(); // Clear puzzle completion tracking on scene change
                _leaveDoor = null;
                _localExitContribution = 0;
                _lastSentExitContribution = -1;
                _remoteExitContributions.Clear();
                foreach (var peerId in _connectedPeerIds)
                    _remoteExitContributions[peerId] = 0;
                _sharedExitAliveCount = 1;
                _sharedExitReadyCount = 0;
                _sharedExitRequiredTime = 0;
                _sharedExitContribution = 0;
                _lastBroadcastExitAliveCount = -1;
                _lastBroadcastExitReadyCount = -1;
                _lastBroadcastExitRequiredTime = -1;
                _lastBroadcastSharedExitContribution = -1;
                _lastDoorSyncTime = 0f;
                _crankControl = null;
                _lastCrankCharge = -1f;
                _lastCrankHasBattery = false;

                // FALLBACK: If OnSceneLoaded didn't fire (which can happen when loading from
                // network callbacks), recreate remote players and clear stale state
                if (_steam != null && _steam.IsRunning && _connectedPeerIds.Count > 0)
                {
                    // Always clear and recreate — Unity destroys GameObjects on scene load
                    foreach (var remote in _remotePlayers.Values)
                        remote.Destroy();
                    _remotePlayers.Clear();
                    _remoteBatteryStates.Clear();
                    ClearRemoteCrankStates();
                    _lastBatteryLocationID = -999;
                    _lastBatteryInBackpack = false;
                    _lastBatteryCharge = -1f;
                    _lastLeftHolding = false;
                    _lastRightHolding = false;
                    ClearAllLocks();

                    // Schedule recreation for next frame
                    _recreateRemotePlayersNextFrame = true;
                }
            }
        }

        private bool AnyRemotePlayerValid()
        {
            foreach (var remote in _remotePlayers.Values)
            {
                if (remote.Head != null) return true;
            }
            return false;
        }

        private void ClearRemotePlayers()
        {
            foreach (var remote in _remotePlayers.Values)
            {
                remote.Destroy();
            }
            _remotePlayers.Clear();
        }

        private void RecreateRemotePlayers()
        {
            if (_steam == null || _steam == null) return;

            // Use our tracked peer IDs (more reliable than ConnectedPeerList during scene transitions)
            foreach (var peerId in _connectedPeerIds)
            {
                if (!_remotePlayers.ContainsKey(peerId))
                {
                    var remotePlayer = new RemotePlayer(peerId);
                    _remotePlayers[peerId] = remotePlayer;
                }
                else
                {
                    // Try to upgrade visuals if we now have access to real models
                    _remotePlayers[peerId].TryUpgradeVisuals();
                }
            }

            Plugin.LogDebug($"Remote players recreated: {_remotePlayers.Count}");
        }

        public void SendSceneChange(string sceneName)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.SceneChange);
            _writer.Put(sceneName);
            // Include night selection so client has it BEFORE scene loads
            _writer.Put(calenderControl.nightSelected);
            SendToAllPeers(true);
            Plugin.LogDebug($"Sent scene change: {sceneName}, night={calenderControl.nightSelected}");
        }

        private void CheckFlashlightState()
        {
            bool currentState = false;
            bool foundFlashlight = false;

            // Try FlashlightControl first (the main one in Crawlspace 2)
            if (_localFlashlightControl == null)
            {
                _localFlashlightControl = Object.FindObjectOfType<FlashlightControl>();
            }

            if (_localFlashlightControl != null && _localFlashlightControl.flashlight != null)
            {
                currentState = _localFlashlightControl.flashlight.activeSelf;
                foundFlashlight = true;
            }

            // Fallback: Try Flashlight class (used by FlashlightController for hand tracking)
            if (!foundFlashlight)
            {
                if (_localFlashlight == null)
                {
                    _localFlashlight = Object.FindObjectOfType<Flashlight>();
                }

                if (_localFlashlight != null && _localFlashlight.spotlight != null)
                {
                    currentState = _localFlashlight.spotlight.enabled;
                    foundFlashlight = true;
                }
            }

            if (!foundFlashlight)
            {
                return; // No flashlight found
            }

            // Check if state changed
            if (currentState != _lastFlashlightState)
            {
                _lastFlashlightState = currentState;
                SendFlashlightState(currentState);
            }
        }

        private void SendFlashlightState(bool isOn)
        {
            _writer.Reset();
            _writer.Put(MpPacketType.Flashlight);
            _writer.Put(isOn);
            SendToAllPeers(true);
        }

        private int _sendCount = 0;

        private void CaptureHandPoses(ref float leftGrip, ref float leftTrigger, ref float rightGrip, ref float rightTrigger)
        {
            // Try to find HandAnim components on the local player's hands
            var backpack = Object.FindObjectOfType<BackpackControl>();
            if (backpack != null)
            {
                // Get grip and trigger values directly from ActionBasedController
                if (backpack.controllerLeft != null)
                {
                    try
                    {
                        leftGrip = backpack.controllerLeft.selectActionValue.action.ReadValue<float>();
                        leftTrigger = backpack.controllerLeft.uiPressActionValue.action.ReadValue<float>();
                    }
                    catch (Exception)
                    {
                        // Silently ignore - hand pose read can fail during scene transitions
                    }
                }

                if (backpack.controllerRight != null)
                {
                    try
                    {
                        rightGrip = backpack.controllerRight.selectActionValue.action.ReadValue<float>();
                        rightTrigger = backpack.controllerRight.uiPressActionValue.action.ReadValue<float>();
                    }
                    catch (Exception)
                    {
                        // Silently ignore
                    }
                }
            }
        }

        private void SendPositionUpdate()
        {
            _writer.Reset();
            _writer.Put(MpPacketType.PlayerPosition);

            Vector3 headPos, leftHandPos, rightHandPos;
            Quaternion headRot, leftHandRot, rightHandRot;
            bool isStanding = _moveController != null && _moveController.debugSwitch;

            _sendCount++;

            // Track which source we're using
            string source = "none";

            // Get positions from available source (priority order)
            // Priority: OVR hands (from BackpackControl or OVRCameraRig) > GorillaPlayer > HandControl > Camera fallback
            if (_ovrHead != null && _ovrLeftHand != null && _ovrRightHand != null)
            {
                // Use OVR/BackpackControl hands for proper VR tracking
                source = "OVR/BackpackControl";
                headPos = _ovrHead.position;
                headRot = _ovrHead.rotation;
                leftHandPos = _ovrLeftHand.position;
                leftHandRot = _ovrLeftHand.rotation;
                rightHandPos = _ovrRightHand.position;
                rightHandRot = _ovrRightHand.rotation;
            }
            else if (_gorillaPlayer != null && _gorillaPlayer.leftHandTransform != null && _gorillaPlayer.rightHandTransform != null)
            {
                source = "GorillaPlayer";
                headPos = _gorillaPlayer.headCollider.transform.position;
                headRot = _gorillaPlayer.headCollider.transform.rotation;
                leftHandPos = _gorillaPlayer.leftHandTransform.position;
                leftHandRot = _gorillaPlayer.leftHandTransform.rotation;
                rightHandPos = _gorillaPlayer.rightHandTransform.position;
                rightHandRot = _gorillaPlayer.rightHandTransform.rotation;
            }
            else if (_handControl != null && _handControl.LTarget != null && _handControl.RTarget != null)
            {
                source = "HandControl";
                headPos = _handControl.Head.transform.position;
                headRot = _handControl.Head.transform.rotation;
                leftHandPos = _handControl.LTarget.transform.position;
                leftHandRot = _handControl.LTarget.transform.rotation;
                rightHandPos = _handControl.RTarget.transform.position;
                rightHandRot = _handControl.RTarget.transform.rotation;
            }
            else if (_mainCamera != null)
            {
                // Fallback to main camera only (no hand tracking)
                source = "MainCamera-NoHands";
                headPos = _mainCamera.transform.position;
                headRot = _mainCamera.transform.rotation;
                // No hand data available, use head position offset
                leftHandPos = headPos + _mainCamera.transform.right * -0.3f + _mainCamera.transform.forward * 0.2f;
                leftHandRot = headRot;
                rightHandPos = headPos + _mainCamera.transform.right * 0.3f + _mainCamera.transform.forward * 0.2f;
                rightHandRot = headRot;
            }
            else
            {
                return; // No source available
            }

            // Body position (not used anymore but still sent for compatibility)
            Vector3 bodyPos = headPos - Vector3.up * 0.5f;
            Quaternion bodyRot = Quaternion.Euler(0, headRot.eulerAngles.y, 0);

            // Capture hand poses (grip and trigger values for animation)
            float leftGrip = 0f, leftTrigger = 0f, rightGrip = 0f, rightTrigger = 0f;
            CaptureHandPoses(ref leftGrip, ref leftTrigger, ref rightGrip, ref rightTrigger);

            _writer.Put(isStanding);
            WriteVector3(_writer, bodyPos);
            WriteQuaternion(_writer, bodyRot);
            WriteVector3(_writer, headPos);
            WriteQuaternion(_writer, headRot);
            WriteVector3(_writer, leftHandPos);
            WriteQuaternion(_writer, leftHandRot);
            WriteVector3(_writer, rightHandPos);
            WriteQuaternion(_writer, rightHandRot);

            // Send hand poses
            _writer.Put(leftGrip);
            _writer.Put(leftTrigger);
            _writer.Put(rightGrip);
            _writer.Put(rightTrigger);

            // Log every 100 sends (~3 seconds) - debug only
            if (_sendCount % 100 == 1)
            {
                Plugin.LogDebug($"[Send] src={source}");
            }

            SendToAllPeers(false);
        }

        private void WriteVector3(PacketWriter writer, Vector3 v)
        {
            writer.Put(v.x);
            writer.Put(v.y);
            writer.Put(v.z);
        }

        private void WriteQuaternion(PacketWriter writer, Quaternion q)
        {
            writer.Put(q.x);
            writer.Put(q.y);
            writer.Put(q.z);
            writer.Put(q.w);
        }

        private Vector3 ReadVector3(PacketReader reader)
        {
            return new Vector3(reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
        }

        private Quaternion ReadQuaternion(PacketReader reader)
        {
            return new Quaternion(reader.GetFloat(), reader.GetFloat(), reader.GetFloat(), reader.GetFloat());
        }

        private void SendInteractionLock(string interactionId, bool locked)
        {
            if (_steam == null || !_steam.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.InteractionLock);
            _writer.Put(interactionId);
            _writer.Put(locked);
            SendToAllPeers(true);
        }

        // Try to trigger the game's fade effect for smoother transitions
        private void TriggerClientFade()
        {
            try
            {
                // Try to find and trigger the game's fade system
                // Use reflection to avoid type name conflicts
                var fadeControlType = System.Type.GetType("fadeControl, Assembly-CSharp");
                if (fadeControlType == null)
                {
                    // Try finding it in loaded assemblies
                    foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                    {
                        fadeControlType = asm.GetType("fadeControl");
                        if (fadeControlType != null) break;
                    }
                }

                if (fadeControlType != null)
                {
                    var fadeObj = Object.FindObjectOfType(fadeControlType);
                    if (fadeObj != null)
                    {
                        // Try to call fade method via reflection
                        var fadeMethod = fadeControlType.GetMethod("fadeOut", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (fadeMethod != null)
                        {
                            fadeMethod.Invoke(fadeObj, null);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[Client] Could not trigger fade: {ex.Message}");
            }
        }

        // Pending scene load - set by HandleSceneChange, processed in Update
        private string _pendingSceneLoad = null;

        private void HandleTvSync(PacketReader reader)
        {
            long frame = reader.GetLong();

            // Only clients sync to host's TV
            if (_steam.IsHost) return;

            // Find TV if not cached
            if (_tvVideoPlayer == null)
            {
                var tvControl = Object.FindObjectOfType<tvControl>();
                if (tvControl != null && tvControl.TVVP != null)
                {
                    _tvVideoPlayer = tvControl.TVVP;
                }
                else
                {
                    var moviePlayer = Object.FindObjectOfType<MoviePlayerSample>();
                    if (moviePlayer != null)
                    {
                        _tvVideoPlayer = moviePlayer.GetComponent<UnityEngine.Video.VideoPlayer>();
                    }
                }
            }

            if (_tvVideoPlayer != null)
            {
                // Only sync if we're more than 30 frames off (about 1 second at 30fps)
                long diff = System.Math.Abs(_tvVideoPlayer.frame - frame);
                if (diff > 30)
                {
                    _tvVideoPlayer.frame = frame;
                }
            }
        }

        private void HandlePaintingSync(PacketReader reader)
        {
            // Only clients sync from host
            if (_steam.IsHost) return;

            int tall1 = reader.GetInt();
            int tall2 = reader.GetInt();
            int tall3 = reader.GetInt();
            int square1 = reader.GetInt();
            int square2 = reader.GetInt();
            int square3 = reader.GetInt();

            // Find painting controller if not cached
            if (_paintingControl == null)
            {
                _paintingControl = Object.FindObjectOfType<paintingControl>();
            }

            if (_paintingControl != null)
            {
                // Update painting IDs and refresh visuals
                bool changed = false;

                if (_paintingControl.intpaintingTall1 != tall1)
                {
                    _paintingControl.intpaintingTall1 = tall1;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall1, tall1, false, true);
                    changed = true;
                }
                if (_paintingControl.intpaintingTall2 != tall2)
                {
                    _paintingControl.intpaintingTall2 = tall2;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall2, tall2, false, true);
                    changed = true;
                }
                if (_paintingControl.intpaintingTall3 != tall3)
                {
                    _paintingControl.intpaintingTall3 = tall3;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall3, tall3, false, true);
                    changed = true;
                }
                if (_paintingControl.intpaintingSquare1 != square1)
                {
                    _paintingControl.intpaintingSquare1 = square1;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare1, square1, false, false);
                    changed = true;
                }
                if (_paintingControl.intpaintingSquare2 != square2)
                {
                    _paintingControl.intpaintingSquare2 = square2;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare2, square2, false, false);
                    changed = true;
                }
                if (_paintingControl.intpaintingSquare3 != square3)
                {
                    _paintingControl.intpaintingSquare3 = square3;
                    _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare3, square3, false, false);
                    changed = true;
                }

                if (changed)
                {
                    Plugin.LogDebug($"[Client] Paintings synced from host");
                }
            }
        }

        // Called via Harmony patch when a painting is flashed
        public void SendPaintingFlash(int paintingId)
        {
            if (_steam == null || !_steam.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.PaintingFlash);
            _writer.Put(paintingId);
            SendToAllPeers(true);

            // On host-originated flashes, follow the event with authoritative
            // counters and painting state so clients cannot diverge on RNG.
            if (ShouldControlMonsters && _paintingControl != null)
                SendPaintingEntityState(_paintingControl);
        }

        // Called when controller spawns a painting entity - sync to other player
        public void SendPaintingEntityState(paintingControl pc)
        {
            if (_steam == null || !_steam.IsRunning || !ShouldControlMonsters) return;

            // Get the bool states via reflection (they're private)
            var pcType = typeof(paintingControl);
            bool tall1 = (bool)pcType.GetField("boolpaintingTall1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            bool tall2 = (bool)pcType.GetField("boolpaintingTall2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            bool tall3 = (bool)pcType.GetField("boolpaintingTall3", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            bool square1 = (bool)pcType.GetField("boolpaintingSquare1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            bool square2 = (bool)pcType.GetField("boolpaintingSquare2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            bool square3 = (bool)pcType.GetField("boolpaintingSquare3", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            int flashesRequired = (int)pcType.GetField("flashesRequired", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);
            int flashesRequiredRandom = (int)pcType.GetField("flashesRequiredRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pc);

            _writer.Reset();
            _writer.Put(MpPacketType.PaintingEntity);
            _writer.Put(tall1);
            _writer.Put(tall2);
            _writer.Put(tall3);
            _writer.Put(square1);
            _writer.Put(square2);
            _writer.Put(square3);
            // Also send the int IDs so client can show correct image
            _writer.Put(pc.intpaintingTall1);
            _writer.Put(pc.intpaintingTall2);
            _writer.Put(pc.intpaintingTall3);
            _writer.Put(pc.intpaintingSquare1);
            _writer.Put(pc.intpaintingSquare2);
            _writer.Put(pc.intpaintingSquare3);
            _writer.Put(flashesRequired);
            _writer.Put(flashesRequiredRandom);

            SendToAllPeers(true);
        }

        private void HandlePaintingEntity(PacketReader reader)
        {
            bool tall1 = reader.GetBool();
            bool tall2 = reader.GetBool();
            bool tall3 = reader.GetBool();
            bool square1 = reader.GetBool();
            bool square2 = reader.GetBool();
            bool square3 = reader.GetBool();
            int intTall1 = reader.GetInt();
            int intTall2 = reader.GetInt();
            int intTall3 = reader.GetInt();
            int intSquare1 = reader.GetInt();
            int intSquare2 = reader.GetInt();
            int intSquare3 = reader.GetInt();
            int flashesRequired = reader.GetInt();
            int flashesRequiredRandom = reader.GetInt();

            if (_paintingControl == null)
            {
                _paintingControl = Object.FindObjectOfType<paintingControl>();
            }

            if (_paintingControl != null)
            {
                var pcType = typeof(paintingControl);

                // Set the bool states
                pcType.GetField("boolpaintingTall1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, tall1);
                pcType.GetField("boolpaintingTall2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, tall2);
                pcType.GetField("boolpaintingTall3", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, tall3);
                pcType.GetField("boolpaintingSquare1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, square1);
                pcType.GetField("boolpaintingSquare2", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, square2);
                pcType.GetField("boolpaintingSquare3", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, square3);
                pcType.GetField("flashesRequired", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, flashesRequired);
                pcType.GetField("flashesRequiredRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(_paintingControl, flashesRequiredRandom);

                // Update visuals - show entity version if bool is true
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall1, intTall1, tall1, true);
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall2, intTall2, tall2, true);
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingTall3, intTall3, tall3, true);
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare1, intSquare1, square1, false);
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare2, intSquare2, square2, false);
                _paintingControl.setPaintingMatSquare(_paintingControl.paintingSquare3, intSquare3, square3, false);
            }
        }

        private void HandleEntityVisibilityReport(int peerId, PacketReader reader)
        {
            int mask = reader.GetInt();
            int count = Mathf.Clamp(reader.GetInt(), 0, 10);
            var owners = new HashSet<ulong>();
            for (int i = 0; i < count; i++) owners.Add(unchecked((ulong)reader.GetLong()));
            if (!_steam.IsHost || !_remotePlayers.TryGetValue(peerId, out var remote) || remote.IsGhost)
                return;

            if (!_peerEntityVisibility.TryGetValue(peerId, out var report))
            {
                report = new PeerEntityVisibility();
                _peerEntityVisibility[peerId] = report;
            }
            report.Mask = mask;
            report.UpdatedAt = Time.realtimeSinceStartup;
            report.VisibleHenryOwners.Clear();
            foreach (ulong ownerId in owners)
                if (IsKnownHenryOwner(ownerId)) report.VisibleHenryOwners.Add(ownerId);
        }

        private void HandleEntityVisibilitySnapshot(PacketReader reader)
        {
            _authoritativeGhostVisibilityMask = reader.GetInt();
            int count = Mathf.Clamp(reader.GetInt(), 0, 10);
            _authoritativeVisibleHenryOwners.Clear();
            for (int i = 0; i < count; i++) _authoritativeVisibleHenryOwners.Add(unchecked((ulong)reader.GetLong()));
            if (_localIsGhost)
                ApplyGhostEntityVisibility(_authoritativeGhostVisibilityMask, _authoritativeVisibleHenryOwners);
        }

        private void UpdateEntityVisibility()
        {
            bool inNight = SceneManager.GetActiveScene().name.Contains("Night");
            if (!inNight)
            {
                if (_localIsGhost) RestoreGhostEntityRenderers();
                _peerEntityVisibility.Clear();
                _authoritativeVisibleHenryOwners.Clear();
                _lastLocalVisibilityMask = -1;
                _lastGhostAppliedMask = -1;
                _lastGhostPaintingState = int.MinValue;
                return;
            }

            if (Time.realtimeSinceStartup - _lastVisibilityUpdateTime < ENTITY_VISIBILITY_INTERVAL)
                return;
            _lastVisibilityUpdateTime = Time.realtimeSinceStartup;

            int localMask = _localIsGhost ? 0 : GetLocalVisibleEntityMask();
            HashSet<ulong> localHenryOwners = _localIsGhost ? new HashSet<ulong>() : GetLocalVisibleHenryOwners();
            if (!_steam.IsHost)
            {
                _writer.Reset();
                _writer.Put(MpPacketType.EntityVisibilityReport);
                _writer.Put(localMask);
                _writer.Put(localHenryOwners.Count);
                foreach (ulong ownerId in localHenryOwners) _writer.Put(unchecked((long)ownerId));
                SendToAllPeers(false);
                _lastLocalVisibilityMask = localMask;
            }

            if (_steam.IsHost)
            {
                int combinedMask = localMask;
                var combinedHenryOwners = new HashSet<ulong>(localHenryOwners);
                float now = Time.realtimeSinceStartup;
                var expiredPeers = new List<int>();
                foreach (var kvp in _peerEntityVisibility)
                {
                    if (now - kvp.Value.UpdatedAt > ENTITY_VISIBILITY_TIMEOUT ||
                        !_remotePlayers.TryGetValue(kvp.Key, out var remote) || remote.IsGhost)
                    {
                        expiredPeers.Add(kvp.Key);
                        continue;
                    }
                    combinedMask |= kvp.Value.Mask;
                    combinedHenryOwners.UnionWith(kvp.Value.VisibleHenryOwners);
                }
                foreach (int peerId in expiredPeers) _peerEntityVisibility.Remove(peerId);

                _authoritativeGhostVisibilityMask = combinedMask;
                _authoritativeVisibleHenryOwners.Clear();
                _authoritativeVisibleHenryOwners.UnionWith(combinedHenryOwners);
                _writer.Reset();
                _writer.Put(MpPacketType.EntityVisibilitySnapshot);
                _writer.Put(combinedMask);
                _writer.Put(combinedHenryOwners.Count);
                foreach (ulong ownerId in combinedHenryOwners) _writer.Put(unchecked((long)ownerId));
                SendToAllPeers(false);
                ApplyGhostEntityVisibility(combinedMask, combinedHenryOwners);
            }
            else if (_localIsGhost)
            {
                ApplyGhostEntityVisibility(_authoritativeGhostVisibilityMask, _authoritativeVisibleHenryOwners);
            }
        }

        private int GetLocalVisibleEntityMask()
        {
            FindMonsters();
            if (_paintingControl == null) _paintingControl = Object.FindObjectOfType<paintingControl>();

            int mask = 0;
            if (!_individualHenryEnabled && IsEntityVisible(_henry != null ? _henry.gameObject : null)) mask |= VIS_HENRY;
            if (IsEntityVisible(_harold != null ? _harold.gameObject : null)) mask |= VIS_HAROLD;
            if (IsEntityVisible(_sparky != null ? _sparky.gameObject : null)) mask |= VIS_SPARKY;
            if (IsEntityVisible(_jeff != null ? _jeff.gameObject : null)) mask |= VIS_JEFF;
            if (IsEntityVisible(_smile != null ? _smile.gameObject : null)) mask |= VIS_SMILE;
            if (IsEntityVisible(_clown != null ? _clown.gameObject : null)) mask |= VIS_CLOWN;

            if (_paintingControl == null) return mask;
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var type = typeof(paintingControl);
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingTall1") && IsRendererVisible(_paintingControl.paintingTall1)) mask |= VIS_PAINTING_TALL_1;
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingTall2") && IsRendererVisible(_paintingControl.paintingTall2)) mask |= VIS_PAINTING_TALL_2;
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingTall3") && IsRendererVisible(_paintingControl.paintingTall3)) mask |= VIS_PAINTING_TALL_3;
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingSquare1") && IsRendererVisible(_paintingControl.paintingSquare1)) mask |= VIS_PAINTING_SQUARE_1;
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingSquare2") && IsRendererVisible(_paintingControl.paintingSquare2)) mask |= VIS_PAINTING_SQUARE_2;
            if (PaintingEntityActive(_paintingControl, type, flags, "boolpaintingSquare3") && IsRendererVisible(_paintingControl.paintingSquare3)) mask |= VIS_PAINTING_SQUARE_3;
            return mask;
        }

        private HashSet<ulong> GetLocalVisibleHenryOwners()
        {
            var owners = new HashSet<ulong>();
            if (!_individualHenryEnabled) return owners;
            var transport = _steam as SteamTransport;
            if (transport == null) return owners;
            if (IsEntityVisible(_henry != null ? _henry.gameObject : null) && transport.LocalSteamId != 0)
                owners.Add(transport.LocalSteamId);
            foreach (var kvp in _individualHenryReplicas)
                if (IsEntityVisible(kvp.Value != null ? kvp.Value.gameObject : null)) owners.Add(kvp.Key);
            return owners;
        }

        private bool IsKnownHenryOwner(ulong ownerId)
        {
            if (ownerId == 0) return false;
            var transport = _steam as SteamTransport;
            if (transport == null) return false;
            if (transport.LocalSteamId == ownerId) return true;
            foreach (int peerId in _connectedPeerIds)
                if (transport.GetPeerSteamId(peerId) == ownerId) return true;
            return false;
        }

        private static bool PaintingEntityActive(paintingControl control, Type type, System.Reflection.BindingFlags flags, string fieldName)
        {
            var field = type.GetField(fieldName, flags);
            return control != null && field != null && (bool)field.GetValue(control);
        }

        private bool IsEntityVisible(GameObject root)
        {
            if (root == null || !root.activeInHierarchy) return false;
            foreach (var renderer in GetEntityRenderers(root))
                if (renderer != null && renderer.enabled && renderer.isVisible) return true;
            return false;
        }

        private static bool IsRendererVisible(Renderer renderer)
        {
            return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.isVisible;
        }

        private Renderer[] GetEntityRenderers(GameObject root)
        {
            if (root == null) return Array.Empty<Renderer>();
            if (!_entityRendererCache.TryGetValue(root, out var renderers) || renderers == null)
            {
                renderers = root.GetComponentsInChildren<Renderer>(true);
                _entityRendererCache[root] = renderers;
            }
            return renderers;
        }

        private void ApplyGhostEntityVisibility(int mask, HashSet<ulong> visibleHenryOwners)
        {
            if (!_localIsGhost)
            {
                RestoreGhostEntityRenderers();
                return;
            }

            FindMonsters();
            if (_individualHenryEnabled)
            {
                var transport = _steam as SteamTransport;
                bool localHenryVisible = transport != null && visibleHenryOwners.Contains(transport.LocalSteamId);
                ApplyEntityRendererVisibility(_henry != null ? _henry.gameObject : null, localHenryVisible);
                foreach (var kvp in _individualHenryReplicas)
                    ApplyEntityRendererVisibility(kvp.Value != null ? kvp.Value.gameObject : null, visibleHenryOwners.Contains(kvp.Key));
            }
            else
            {
                ApplyEntityRendererVisibility(_henry != null ? _henry.gameObject : null, (mask & VIS_HENRY) != 0);
            }
            ApplyEntityRendererVisibility(_harold != null ? _harold.gameObject : null, (mask & VIS_HAROLD) != 0);
            ApplyEntityRendererVisibility(_sparky != null ? _sparky.gameObject : null, (mask & VIS_SPARKY) != 0);
            ApplyEntityRendererVisibility(_jeff != null ? _jeff.gameObject : null, (mask & VIS_JEFF) != 0);
            ApplyEntityRendererVisibility(_smile != null ? _smile.gameObject : null, (mask & VIS_SMILE) != 0);
            ApplyEntityRendererVisibility(_clown != null ? _clown.gameObject : null, (mask & VIS_CLOWN) != 0);

            int paintingState = GetPaintingStateSignature(mask);
            if (mask != _lastGhostAppliedMask || paintingState != _lastGhostPaintingState)
            {
                ApplyGhostPaintingVisibility(mask);
                _lastGhostAppliedMask = mask;
                _lastGhostPaintingState = paintingState;
            }
        }

        private void ApplyEntityRendererVisibility(GameObject root, bool visible)
        {
            foreach (var renderer in GetEntityRenderers(root))
            {
                if (renderer == null) continue;
                if (!visible && renderer.enabled)
                {
                    _ghostHiddenRenderers.Add(renderer);
                    renderer.enabled = false;
                }
                else if (visible && _ghostHiddenRenderers.Remove(renderer))
                {
                    renderer.enabled = true;
                }
            }
        }

        private int GetPaintingStateSignature(int mask)
        {
            if (_paintingControl == null) _paintingControl = Object.FindObjectOfType<paintingControl>();
            if (_paintingControl == null) return 0;
            unchecked
            {
                int state = mask;
                state = state * 31 + _paintingControl.intpaintingTall1;
                state = state * 31 + _paintingControl.intpaintingTall2;
                state = state * 31 + _paintingControl.intpaintingTall3;
                state = state * 31 + _paintingControl.intpaintingSquare1;
                state = state * 31 + _paintingControl.intpaintingSquare2;
                state = state * 31 + _paintingControl.intpaintingSquare3;
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                foreach (string name in new[] { "boolpaintingTall1", "boolpaintingTall2", "boolpaintingTall3", "boolpaintingSquare1", "boolpaintingSquare2", "boolpaintingSquare3" })
                {
                    var field = typeof(paintingControl).GetField(name, flags);
                    state = state * 31 + ((field != null && (bool)field.GetValue(_paintingControl)) ? 1 : 0);
                }
                return state;
            }
        }

        private void ApplyGhostPaintingVisibility(int mask)
        {
            if (_paintingControl == null) _paintingControl = Object.FindObjectOfType<paintingControl>();
            if (_paintingControl == null) return;
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var type = typeof(paintingControl);
            ApplyGhostPainting(type, flags, "boolpaintingTall1", _paintingControl.paintingTall1, _paintingControl.intpaintingTall1, true, VIS_PAINTING_TALL_1, mask);
            ApplyGhostPainting(type, flags, "boolpaintingTall2", _paintingControl.paintingTall2, _paintingControl.intpaintingTall2, true, VIS_PAINTING_TALL_2, mask);
            ApplyGhostPainting(type, flags, "boolpaintingTall3", _paintingControl.paintingTall3, _paintingControl.intpaintingTall3, true, VIS_PAINTING_TALL_3, mask);
            ApplyGhostPainting(type, flags, "boolpaintingSquare1", _paintingControl.paintingSquare1, _paintingControl.intpaintingSquare1, false, VIS_PAINTING_SQUARE_1, mask);
            ApplyGhostPainting(type, flags, "boolpaintingSquare2", _paintingControl.paintingSquare2, _paintingControl.intpaintingSquare2, false, VIS_PAINTING_SQUARE_2, mask);
            ApplyGhostPainting(type, flags, "boolpaintingSquare3", _paintingControl.paintingSquare3, _paintingControl.intpaintingSquare3, false, VIS_PAINTING_SQUARE_3, mask);
        }

        private void ApplyGhostPainting(Type type, System.Reflection.BindingFlags flags, string stateField, MeshRenderer renderer, int paintingId, bool tall, int visibilityBit, int mask)
        {
            if (renderer == null) return;
            var field = type.GetField(stateField, flags);
            bool entityActive = field != null && (bool)field.GetValue(_paintingControl);
            bool visibleToAlivePlayer = (mask & visibilityBit) != 0;
            _paintingControl.setPaintingMatSquare(renderer, paintingId, entityActive && visibleToAlivePlayer, tall);
        }

        private void RestoreGhostEntityRenderers()
        {
            foreach (var renderer in _ghostHiddenRenderers)
                if (renderer != null) renderer.enabled = true;
            _ghostHiddenRenderers.Clear();
            _lastGhostAppliedMask = -1;
            _lastGhostPaintingState = int.MinValue;
        }

        private bool _isReceivingPaintingFlash = false;
        public bool IsReceivingPaintingFlash => _isReceivingPaintingFlash;

        private bool _isReceivingJeffFlash = false;
        public bool IsReceivingJeffFlash => _isReceivingJeffFlash;

        public List<Vector3> GetRemotePlayerPositions()
        {
            var positions = new List<Vector3>();
            foreach (var remote in _remotePlayers.Values)
            {
                if (remote.Head != null)
                {
                    positions.Add(remote.Head.transform.position);
                }
            }
            return positions;
        }

        // Get a specific remote player's position by peer ID (for voice chat)
        public Vector3? GetRemotePlayerPosition(int peerId)
        {
            if (_remotePlayers.TryGetValue(peerId, out var remote) && remote.Head != null)
            {
                return remote.Head.transform.position;
            }
            return null;
        }

        // Get remote player positions excluding ghosts (for monster targeting)
        public List<Vector3> GetRemotePlayerPositionsNonGhost()
        {
            var positions = new List<Vector3>();
            foreach (var remote in _remotePlayers.Values)
            {
                if (remote.Head != null && !remote.IsGhost)
                {
                    positions.Add(remote.Head.transform.position);
                }
            }
            return positions;
        }

        private void CheckMonsterSync()
        {
            // Only the controller syncs monsters (host, or client if host died)
            if (!ShouldControlMonsters) return;

            // Only sync periodically
            if (Time.time - _lastMonsterSyncTime < _monsterSyncInterval) return;
            _lastMonsterSyncTime = Time.time;

            // Find monsters if not cached
            FindMonsters();

            // Check if synced monsters (Henry/Harold) are near remote players
            CheckSyncedMonsterKills();

            // Send monster sync data
            SendMonsterSync();
        }

        private void FindMonsters()
        {
            if (_sparky == null) _sparky = Object.FindObjectOfType<sparkyBrain>();
            if (_jeff == null) _jeff = Object.FindObjectOfType<jeffBrain>();
            if (_smile == null) _smile = Object.FindObjectOfType<SmileBrain>();
            if (_henry == null)
            {
                foreach (var candidate in Object.FindObjectsOfType<henryBrain>(true))
                {
                    if (candidate != null && !candidate.gameObject.name.StartsWith("MPReplicaHenry_", StringComparison.Ordinal))
                    {
                        _henry = candidate;
                        break;
                    }
                }
            }
            if (_harold == null) _harold = Object.FindObjectOfType<mapEnBrain>();
            if (_clown == null) _clown = Object.FindObjectOfType<clownRandom>();
        }

        private void UpdateIndividualHenryMode()
        {
            if (!_steam.IsRunning) return;
            bool inNight = SceneManager.GetActiveScene().name.Contains("Night");
            if (!_individualHenryEnabled || !inNight)
            {
                if (_individualHenryReplicas.Count > 0)
                {
                    foreach (var replica in _individualHenryReplicas.Values)
                        if (replica != null) Object.Destroy(replica.gameObject);
                    _individualHenryReplicas.Clear();
                    _individualHenryStates.Clear();
                    _individualHenryRendererDefaults.Clear();
                    _individualHenryHidden.Clear();
                    _individualHenryDisplayedImages.Clear();
                    _individualHenrySequences.Clear();
                }
                if (_henry != null)
                {
                    if (!_henry.gameObject.activeSelf) _henry.gameObject.SetActive(true);
                    bool ownsAi = ShouldControlMonsters && !_localIsGhost;
                    _henry.enabled = ownsAi;
                    var agent = _henry.GetComponent<NavMeshAgent>();
                    if (agent != null && agent.enabled != ownsAi)
                    {
                        Vector3 position = agent.transform.position;
                        agent.enabled = ownsAi;
                        if (ownsAi && agent.isOnNavMesh) agent.Warp(position);
                    }
                }
                return;
            }

            FindMonsters();
            if (_henry == null) return;
            if (Time.realtimeSinceStartup - _lastIndividualHenryManageTime >= 0.25f)
            {
                _lastIndividualHenryManageTime = Time.realtimeSinceStartup;
                EnsureIndividualHenryReplicas();
            }

            if (!_localIsGhost)
            {
                if (!_henry.gameObject.activeSelf) _henry.gameObject.SetActive(true);
                _henry.enabled = true;
                var localAgent = _henry.agent != null ? _henry.agent : _henry.GetComponent<NavMeshAgent>();
                if (localAgent != null && !localAgent.enabled)
                {
                    Vector3 position = localAgent.transform.position;
                    localAgent.enabled = true;
                    if (localAgent.isOnNavMesh) localAgent.Warp(position);
                }
            }
            else if (_henry.gameObject.activeSelf)
            {
                _henry.enabled = false;
                if (_henry.agent != null) _henry.agent.enabled = false;
                _henry.gameObject.SetActive(false);
            }

            foreach (var kvp in _individualHenryReplicas)
            {
                if (_individualHenryStates.TryGetValue(kvp.Key, out var state))
                    ApplyIndividualHenryState(kvp.Key, state, snap: false);
                else if (kvp.Value != null && kvp.Value.gameObject.activeSelf)
                    kvp.Value.gameObject.SetActive(false);
            }

            if (_localIsGhost || Time.realtimeSinceStartup - _lastIndividualHenrySyncTime < INDIVIDUAL_HENRY_SYNC_INTERVAL)
                return;
            var transport = _steam as SteamTransport;
            if (transport == null || transport.LocalSteamId == 0) return;
            _lastIndividualHenrySyncTime = Time.realtimeSinceStartup;
            int sequence = ++_individualHenrySequence;
            bool resetting = ReadHenryBool(_henry, "resetSwitch");
            bool chasing = ReadHenryBool(_henry, "chaseSwitch");
            int image = GetHenryImage(_henry);
            _writer.Reset();
            _writer.Put(MpPacketType.HenryState);
            _writer.Put(unchecked((long)transport.LocalSteamId));
            _writer.Put(sequence);
            _writer.Put(SceneManager.GetActiveScene().buildIndex);
            WriteVector3(_writer, _henry.transform.position);
            WriteQuaternion(_writer, _henry.transform.rotation);
            _writer.Put(resetting);
            _writer.Put(chasing);
            _writer.Put(image);
            SendToAllPeers(false);
        }

        private void EnsureIndividualHenryReplicas()
        {
            var transport = _steam as SteamTransport;
            if (transport == null || _henry == null) return;
            var expectedOwners = new HashSet<ulong>();
            foreach (var kvp in _remotePlayers)
            {
                ulong ownerId = transport.GetPeerSteamId(kvp.Key);
                if (ownerId == 0) continue;
                expectedOwners.Add(ownerId);
                if (!_individualHenryReplicas.TryGetValue(ownerId, out var replica) || replica == null)
                {
                    GameObject replicaObject = Object.Instantiate(_henry.gameObject, _henry.transform.parent);
                    replicaObject.name = "MPReplicaHenry_" + ownerId;
                    replica = replicaObject.GetComponent<henryBrain>();
                    if (replica != null)
                    {
                        replica.enabled = false;
                        if (replica.agent != null) replica.agent.enabled = false;
                        var replicaAgent = replica.GetComponent<NavMeshAgent>();
                        if (replicaAgent != null) replicaAgent.enabled = false;
                        replicaObject.SetActive(false);
                        _individualHenryReplicas[ownerId] = replica;
                        Plugin.LogDebug($"[Henry] Created replica for owner {ownerId}");
                        var renderers = replica.GetComponentsInChildren<Renderer>(true);
                        var defaults = new bool[renderers.Length];
                        for (int i = 0; i < renderers.Length; i++)
                        {
                            defaults[i] = renderers[i] != null && renderers[i].enabled;
                            if (renderers[i] != null) renderers[i].enabled = false;
                        }
                        _individualHenryRendererDefaults[ownerId] = defaults;
                    }
                }
            }

            var removed = new List<ulong>();
            foreach (var ownerId in _individualHenryReplicas.Keys)
                if (!expectedOwners.Contains(ownerId)) removed.Add(ownerId);
            foreach (ulong ownerId in removed)
            {
                if (_individualHenryReplicas.TryGetValue(ownerId, out var replica) && replica != null)
                    Object.Destroy(replica.gameObject);
                _individualHenryReplicas.Remove(ownerId);
                _individualHenryStates.Remove(ownerId);
                _individualHenryRendererDefaults.Remove(ownerId);
                _individualHenryHidden.Remove(ownerId);
                _individualHenryDisplayedImages.Remove(ownerId);
                _individualHenrySequences.Remove(ownerId);
            }
        }

        private static bool ReadHenryBool(henryBrain brain, string fieldName)
        {
            var field = typeof(henryBrain).GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return field != null && (bool)field.GetValue(brain);
        }

        private static int GetHenryImage(henryBrain brain)
        {
            if (brain == null || brain.sparkyJS == null) return 1;
            var material = brain.sparkyJS.sharedMaterial;
            if (material == brain.spNull) return 0;
            if (material == brain.sp1) return 1;
            if (material == brain.sp2) return 2;
            if (material == brain.sp3) return 3;
            if (material == brain.sp4) return 4;
            if (material == brain.sp5) return 5;
            if (material == brain.sp6) return 6;
            if (material == brain.sp7) return 7;
            return 1;
        }

        private static void SetHenryImage(henryBrain brain, int image)
        {
            if (brain == null || brain.sparkyJS == null) return;
            switch (Mathf.Clamp(image, 0, 7))
            {
                case 0: brain.sparkyJS.sharedMaterial = brain.spNull; break;
                case 1: brain.sparkyJS.sharedMaterial = brain.sp1; break;
                case 2: brain.sparkyJS.sharedMaterial = brain.sp2; break;
                case 3: brain.sparkyJS.sharedMaterial = brain.sp3; break;
                case 4: brain.sparkyJS.sharedMaterial = brain.sp4; break;
                case 5: brain.sparkyJS.sharedMaterial = brain.sp5; break;
                case 6: brain.sparkyJS.sharedMaterial = brain.sp6; break;
                case 7: brain.sparkyJS.sharedMaterial = brain.sp7; break;
            }
        }

        private void SendMonsterSync()
        {
            // Monster sync strategy:
            // - Smile, Jeff, Sparky: TRIGGER synced (spawn at same time), but run LOCALLY (each player has their own)
            // - Henry, Harold, Clown: FULLY synced (same position for all players)

            _writer.Reset();
            _writer.Put(MpPacketType.MonsterSync);
            _writer.Put(++_monsterSyncSequence);
            _writer.Put(SceneManager.GetActiveScene().buildIndex);

            // Sparky: only sync STATE (when to hunt/wander), position runs locally
            bool hasSparky = _sparky != null;
            _writer.Put(hasSparky);
            if (hasSparky)
            {
                // Sync Sparky's state (1=wander, 2=hunt, 3=retreat) - triggers at same time
                var stateField = typeof(sparkyBrain).GetField("currentState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                int state = stateField != null ? (int)stateField.GetValue(_sparky) : 1;
                _writer.Put(state);
            }

            // Jeff: only sync STATE (when he appears), position runs locally
            bool hasJeff = _jeff != null;
            _writer.Put(hasJeff);
            if (hasJeff)
            {
                // Sync Jeff's state and body visibility - triggers at same time
                _writer.Put(_jeff.jeffBody != null && _jeff.jeffBody.activeSelf);
                var stateField = typeof(jeffBrain).GetField("currentState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                int state = stateField != null ? (int)stateField.GetValue(_jeff) : 1;
                _writer.Put(state);

                // Sync flash count so both players need to flash
                var flashField = typeof(jeffBrain).GetField("totalFlashes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                int flashes = flashField != null ? (int)flashField.GetValue(_jeff) : 0;
                _writer.Put(flashes);
            }

            // Smile: FULLY INDEPENDENT - no sync needed (like Sparky)
            // Each player's EnemyDifMaster triggers Smile locally
            _writer.Put(false); // hasSmile = false (keep packet format compatible)

            // Henry: FULLY synced position + rotation + state
            bool hasHenry = _henry != null && !_individualHenryEnabled;
            _writer.Put(hasHenry);
            if (hasHenry)
            {
                WriteVector3(_writer, _henry.transform.position);
                WriteQuaternion(_writer, _henry.transform.rotation);

                var resetField = typeof(henryBrain).GetField("resetSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool resetSwitch = resetField != null ? (bool)resetField.GetValue(_henry) : false;
                _writer.Put(resetSwitch);

                var chaseField = typeof(henryBrain).GetField("chaseSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool chaseSwitch = chaseField != null ? (bool)chaseField.GetValue(_henry) : false;
                _writer.Put(chaseSwitch);
            }

            // Harold: FULLY synced position + rotation
            bool hasHarold = _harold != null;
            _writer.Put(hasHarold);
            if (hasHarold)
            {
                WriteVector3(_writer, _harold.transform.position);
                WriteQuaternion(_writer, _harold.transform.rotation);
            }

            // Clown: FULLY synced which clown is active
            bool hasClown = _clown != null;
            _writer.Put(hasClown);
            if (hasClown)
            {
                int activeClown = -1;
                if (_clown.clown1 != null && _clown.clown1.activeSelf) activeClown = 0;
                else if (_clown.clown2 != null && _clown.clown2.activeSelf) activeClown = 1;
                else if (_clown.clown3 != null && _clown.clown3.activeSelf) activeClown = 2;
                else if (_clown.clown4 != null && _clown.clown4.activeSelf) activeClown = 3;
                else if (_clown.clown5 != null && _clown.clown5.activeSelf) activeClown = 4;
                else if (_clown.clown6 != null && _clown.clown6.activeSelf) activeClown = 5;
                else if (_clown.clown7 != null && _clown.clown7.activeSelf) activeClown = 6;
                _writer.Put(activeClown);
            }

            SendToAllPeers(false);
        }

        /// <summary>
        /// Host checks if synced monsters (Henry/Harold) are near any remote player
        /// and sends targeted kill packets. This prevents double-kills from client-side
        /// distance checks on synced monster positions.
        /// </summary>
        private void CheckSyncedMonsterKills()
        {
            if (_remotePlayers.Count == 0) return;

            // Henry kill check
            if (!_individualHenryEnabled && _henry != null)
            {
                var resetField = typeof(henryBrain).GetField("resetSwitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool resetSwitch = resetField != null ? (bool)resetField.GetValue(_henry) : false;

                if (!resetSwitch)
                {
                    foreach (var kvp in _remotePlayers)
                    {
                        if (kvp.Value.IsGhost || kvp.Value.Head == null) continue;
                        float dist = Vector3.Distance(kvp.Value.Head.transform.position, _henry.transform.position);
                        if (dist < 0.6f)
                        {
                            if (IsTargetedKillCoolingDown(kvp.Key)) continue;
                            Plugin.LogDebug($"[Host] Henry near peer {kvp.Key} (dist={dist:F2}) - sending targeted kill");
                            SendTargetedKillTo(kvp.Key, 4);
                        }
                    }
                }
            }

            if (_individualHenryEnabled)
                CheckIndividualHenryKills();

            // Harold kill check
            if (_harold != null)
            {
                foreach (var kvp in _remotePlayers)
                {
                    if (kvp.Value.IsGhost || kvp.Value.Head == null) continue;
                    float dist = Vector3.Distance(kvp.Value.Head.transform.position, _harold.transform.position);
                    if (dist < 0.6f)
                    {
                        if (IsTargetedKillCoolingDown(kvp.Key)) continue;
                        Plugin.LogDebug($"[Host] Harold near peer {kvp.Key} (dist={dist:F2}) - sending targeted kill");
                        SendTargetedKillTo(kvp.Key, 2);
                    }
                }
            }
        }

        private void CheckIndividualHenryKills()
        {
            var transport = _steam as SteamTransport;
            if (transport == null) return;
            Camera camera = Camera.main;
            Vector3 localHead = camera != null ? camera.transform.position : Vector3.zero;
            bool hasLocalHead = camera != null && !_localIsGhost;
            if (!hasLocalHead)
            {
                var movement = Object.FindObjectOfType<MoveTypeController>();
                if (!_localIsGhost && movement != null && movement.playerObj != null)
                {
                    localHead = movement.playerObj.transform.position;
                    hasLocalHead = true;
                }
            }

            foreach (var entry in _individualHenryReplicas)
            {
                ulong ownerId = entry.Key;
                var henry = entry.Value;
                if (henry == null || !henry.gameObject.activeInHierarchy) continue;
                if (!_individualHenryStates.TryGetValue(ownerId, out var state) || state.Resetting ||
                    Time.realtimeSinceStartup - state.UpdatedAt > 0.75f)
                    continue;

                // The owner already runs Henry's native local death check. This
                // host-side pass handles that Henry attacking the other players.
                foreach (var player in _remotePlayers)
                {
                    if (player.Value == null || player.Value.IsGhost || player.Value.Head == null) continue;
                    if (transport.GetPeerSteamId(player.Key) == ownerId) continue;
                    float distance = Vector3.Distance(player.Value.Head.transform.position, henry.transform.position);
                    if (distance < 0.6f && !IsTargetedKillCoolingDown(player.Key))
                    {
                        Plugin.LogDebug($"[Host] Individual Henry owner {ownerId} near peer {player.Key} (dist={distance:F2}) - sending targeted kill");
                        SendTargetedKillTo(player.Key, 4);
                    }
                }

                // Remote Henry replicas have no local collision authority, so the
                // host must also apply their attacks against its own player.
                if (hasLocalHead && ownerId != transport.LocalSteamId &&
                    !IsTargetedKillCoolingDown(-1) &&
                    Vector3.Distance(localHead, henry.transform.position) < 0.6f)
                {
                    Plugin.LogDebug($"[Host] Individual Henry owner {ownerId} reached the host player - applying targeted kill");
                    _targetedKillCooldowns[-1] = Time.time;
                    var jsc = Object.FindObjectOfType<jumpscareController>();
                    if (jsc != null) jsc.onDeathHenry();
                }
            }
        }

        private void SendTargetedKillTo(int peerId, int deathType)
        {
            if (_steam == null || !_steam.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.TargetedKill);
            _writer.Put(deathType);
            byte[] data = _writer.GetBytes();
            _steam.SendTo(peerId, data, true);
            _targetedKillCooldowns[peerId] = Time.time;
        }

        private bool IsTargetedKillCoolingDown(int peerId)
        {
            return _targetedKillCooldowns.TryGetValue(peerId, out float lastSent) && Time.time - lastSent < 1f;
        }

        private void HandleTargetedKill(PacketReader reader)
        {
            int deathType = reader.GetInt();

            // Only process if we're alive (not already a ghost)
            if (_localIsGhost) return;

            Plugin.LogDebug($"[Client] Received targeted kill from host: deathType={deathType}");

            var jsc = Object.FindObjectOfType<jumpscareController>();
            if (jsc == null) return;

            switch (deathType)
            {
                case 2: jsc.onDeathHarold(); break;
                case 4: jsc.onDeathHenry(); break;
            }
        }

        public void SendJeffFlash()
        {
            if (_steam == null || !_steam.IsRunning) return;

            _writer.Reset();
            _writer.Put(MpPacketType.JeffFlash);
            SendToAllPeers(true);
        }


    }
}
