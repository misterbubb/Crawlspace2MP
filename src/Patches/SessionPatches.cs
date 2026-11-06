using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Steamworks;
using Steamworks.Data;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Crawlspace2MP
{
    [HarmonyPatch(typeof(calenderControl), "Start")]
    public class GauntletCalendarStartPatch
    {
        static void Postfix(calenderControl __instance)
        {
            MPManager.Instance?.PlayerSync?.ApplyGauntletCalendarState(__instance);
        }
    }

    // The stock method writes NightsCompleted to PlayerPrefs. In Gauntlet, keep
    // unlock progression in the host-synchronized session state instead.
    [HarmonyPatch(typeof(sceneLeave), "loadSelectedNight")]
    public class GauntletProgressSavePatch
    {
        static bool Prefix(sceneLeave __instance)
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && __instance.thisNightID > 0)
                playerSync.NotifyGameModeNightCompleted(__instance.thisNightID - 1);
            if (playerSync == null || !playerSync.IsGauntletSession) return true;

            var sceneNameField = typeof(sceneLeave).GetField("scenename",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (sceneNameField == null)
            {
                Plugin.Log.LogError("[Gauntlet] sceneLeave.scenename was not found; blocked the stock save write");
                return false;
            }

            string destination = __instance.thisNightID == 6 ? "EndScene" : "Home";
            sceneNameField.SetValue(__instance, destination);
            Plugin.Log.LogInfo($"[Gauntlet] Kept Night {__instance.thisNightID - 1} progression in session state; campaign save write blocked");
            playerSync.RecordGauntletNightCompletion(__instance.thisNightID);
            return false;
        }
    }
    
    // Harmony patches to block client from controlling game flow
    // A player is a "client" if they're connected AND they're not the lobby owner
    [HarmonyPatch(typeof(calenderControl), "increaseValue")]
    public class CalendarIncreasePatch
    {
        static bool Prefix()
        {
            // Block if we're in a multiplayer session but not the lobby owner
            var steam = MPManager.Instance?.Steam;
            if (steam != null && steam.IsInLobby && steam.IsConnected)
            {
                // Check if we're actually the lobby owner
                bool isLobbyOwner = steam.CurrentLobby.Owner.Id == Steamworks.SteamClient.SteamId;
                if (!isLobbyOwner)
                {
                    Plugin.LogDebug("[Client] Calendar blocked - only host can select night");
                    return false; // Skip original method
                }
            }
            return true; // Allow original method
        }
    }
    
    [HarmonyPatch(typeof(calenderControl), "decreaseValue")]
    public class CalendarDecreasePatch
    {
        static bool Prefix()
        {
            // Block if we're in a multiplayer session but not the lobby owner
            var steam = MPManager.Instance?.Steam;
            if (steam != null && steam.IsInLobby && steam.IsConnected)
            {
                bool isLobbyOwner = steam.CurrentLobby.Owner.Id == Steamworks.SteamClient.SteamId;
                if (!isLobbyOwner)
                {
                    return false;
                }
            }
            return true;
        }
    }
    
    [HarmonyPatch(typeof(doorSceneChange), "OnTriggerEnter")]
    public class DoorPatch
    {
        static bool Prefix(doorSceneChange __instance, Collider other)
        {
            var steam = MPManager.Instance?.Steam;
            if (steam == null || !steam.IsRunning) return true; // Not in multiplayer
            if (!steam.IsInLobby) return false;
            // The game sends its VR hand physics colliders here as LeftCollider and
            // RightCollider. Their transforms can be outside the Gorilla player
            // hierarchy, so retain the vanilla trigger and recognize those names.
            bool isVanillaHandCollider = other != null &&
                (string.Equals(other.name, "LeftCollider", System.StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(other.name, "RightCollider", System.StringComparison.OrdinalIgnoreCase));
            if (!isVanillaHandCollider && !IsLocalPlayerCollider(other) && !IsLocalTrackedHandTouchingDoor(__instance))
            {
                Plugin.LogDebug($"[Ready] Ignored door trigger from non-local collider '{(other != null ? other.name : "<null>")}'; no local hand at door");
                return false;
            }

            var playerSync = MPManager.Instance?.PlayerSync;
            if (steam.IsHost && playerSync?.GauntletEnabled == true && calenderControl.nightSelected <= 0)
                playerSync.ApplyGauntletCalendarState();

            if (calenderControl.nightSelected <= 0)
            {
                if (steam.IsHost)
                {
                    MPManager.Instance.StatusMessage = "Select a night before readying";
                    Plugin.Log.LogWarning("[Ready] Host touched the door before selecting a night");
                    return false;
                }

                // The host can enable Gauntlet before a joining client receives its
                // night selection packet. Let the host apply its authoritative choice.
                Plugin.LogDebug("[Ready] Client touched before night selection sync; requesting the host's current selection");
            }

            bool accepted = playerSync != null && playerSync.SetLocalDoorReady(true);
            Plugin.LogDebug($"[Ready] Door touch from '{(other != null ? other.name : "<null>")}' accepted={accepted}, host={steam.IsHost}, players={playerSync?.ReadyPlayerCount ?? 0}/{playerSync?.ReadyPlayerTotal ?? 0}, night={calenderControl.nightSelected}");
            return false;
        }

        private static bool IsLocalPlayerCollider(Collider other)
        {
            if (other == null) return false;
            var localPlayer = GorillaLocomotion.Player.Instance;
            if (localPlayer == null) return false;
            Transform playerTransform = localPlayer.transform;
            if (other.transform == playerTransform || other.transform.IsChildOf(playerTransform))
                return true;

            if (IsUnderTransform(other, localPlayer.leftHandTransform) ||
                IsUnderTransform(other, localPlayer.rightHandTransform))
                return true;

            var backpack = UnityEngine.Object.FindObjectOfType<BackpackControl>();
            if (backpack != null &&
                (IsUnderTransform(other, backpack.leftHand != null ? backpack.leftHand.transform : null) ||
                 IsUnderTransform(other, backpack.rightHand != null ? backpack.rightHand.transform : null)))
                return true;

            var handControl = UnityEngine.Object.FindObjectOfType<HandControl>();
            if (handControl != null &&
                (IsUnderTransform(other, handControl.LTarget != null ? handControl.LTarget.transform : null) ||
                 IsUnderTransform(other, handControl.RTarget != null ? handControl.RTarget.transform : null)))
                return true;

            var localColliders = localPlayer.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < localColliders.Length; i++)
                if (localColliders[i] == other) return true;
            return false;
        }

        private static bool IsLocalTrackedHandTouchingDoor(doorSceneChange door)
        {
            if (door == null) return false;
            var doorCollider = door.GetComponent<Collider>();
            if (doorCollider == null) doorCollider = door.GetComponentInChildren<Collider>();
            if (doorCollider == null) return false;

            var localPlayer = GorillaLocomotion.Player.Instance;
            if (localPlayer != null &&
                (IsHandTouchingCollider(localPlayer.leftHandTransform, doorCollider) ||
                 IsHandTouchingCollider(localPlayer.rightHandTransform, doorCollider)))
                return true;

            var backpack = UnityEngine.Object.FindObjectOfType<BackpackControl>();
            if (backpack != null &&
                (IsHandTouchingCollider(backpack.leftHand != null ? backpack.leftHand.transform : null, doorCollider) ||
                 IsHandTouchingCollider(backpack.rightHand != null ? backpack.rightHand.transform : null, doorCollider)))
                return true;

            var handControl = UnityEngine.Object.FindObjectOfType<HandControl>();
            return handControl != null &&
                (IsHandTouchingCollider(handControl.LTarget != null ? handControl.LTarget.transform : null, doorCollider) ||
                 IsHandTouchingCollider(handControl.RTarget != null ? handControl.RTarget.transform : null, doorCollider));
        }

        private static bool IsHandTouchingCollider(Transform hand, Collider target)
        {
            if (hand == null || target == null) return false;
            return Vector3.Distance(hand.position, target.ClosestPoint(hand.position)) <= 0.15f;
        }

        private static bool IsUnderTransform(Collider collider, Transform root)
        {
            return collider != null && root != null &&
                (collider.transform == root || collider.transform.IsChildOf(root));
        }
    }
    
    [HarmonyPatch(typeof(sceneLeave), "OnTriggerEnter")]
    public class SceneLeavePatch
    {
        static bool Prefix(sceneLeave __instance, Collider other)
        {
            var steam = MPManager.Instance?.Steam;
            if (steam == null || !steam.IsInLobby) return true; // Not in multiplayer
            
            // Ghosts can't trigger scene exits
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }
            
            // All alive remote players must be in the main room to leave
            if (MPManager.Instance?.PlayerSync != null)
            {
                var alivePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                foreach (var pos in alivePositions)
                {
                    // Main room bounds (same as clown room check)
                    bool inMainRoom = pos.x > -6.8f && pos.x < 0.5f && pos.z > -4.3f && pos.z < 3.1f;
                    if (!inMainRoom)
                    {
                        Plugin.LogDebug("[Exit] Blocked - alive remote player not in main room yet");
                        return false;
                    }
                }
            }
            
            bool isLobbyOwner = steam.CurrentLobby.Owner.Id == Steamworks.SteamClient.SteamId;
            
            // Any player (host or client) can trigger exit — the "all alive players in room"
            // check above already gates it. Send scene change so the other player loads too.
            if (steam.IsRunning)
            {
                __instance.loadSelectedNight();
                
                var scenenameField = typeof(sceneLeave).GetField("scenename", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                string sceneName = scenenameField?.GetValue(__instance) as string;
                
                if (!string.IsNullOrEmpty(sceneName))
                {
                    if (isLobbyOwner)
                    {
                        Plugin.LogDebug($"[Host] Scene exit, starting synchronized door transition: {sceneName}");
                        MPManager.Instance.PlayerSync.StartExitDoorTransition(__instance, sceneName);
                    }
                    else
                    {
                        Plugin.LogDebug($"[Client] Scene exit requested: {sceneName}");
                        // This is a request to the host. Wait for approval before starting
                        // the local game's door coroutine or loading a scene.
                        MPManager.Instance.PlayerSync.SendSceneChange(sceneName);
                    }
                }
                else
                {
                    Plugin.Log.LogWarning("[Exit] sceneLeave.scenename is empty after loadSelectedNight()");
                }

                // Multiplayer starts the vanilla fade/audio coroutine only after
                // the host approves the transition for the whole lobby.
                return false;
            }
            
            return true;
        }
    }
    
    [HarmonyPatch(typeof(StartMenu), "LoadScene")]
    public class StartMenuPatch
    {
        static bool Prefix()
        {
            // Block if connected as client
            if (MPManager.Instance?.Steam != null && 
                MPManager.Instance.Steam.IsConnected && 
                !MPManager.Instance.Steam.IsHost)
            {
                return false;
            }
            return true;
        }
    }
    
    // Sync painting flashes between players
}
