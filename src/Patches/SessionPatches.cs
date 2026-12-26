using HarmonyLib;
using UnityEngine;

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

    // The game saves NightsCompleted here. In Gauntlet the progress stays in
    // the session instead.
    [HarmonyPatch(typeof(sceneLeave), "loadSelectedNight")]
    public class GauntletProgressSavePatch
    {
        static bool Prefix(sceneLeave __instance)
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && __instance.thisNightID > 0)
                playerSync.NotifyGameModeNightCompleted(__instance.thisNightID - 1);
            if (playerSync == null || !playerSync.IsGauntletSession) return true;

            var sceneNameField = typeof(sceneLeave).GameField("scenename");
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

    // Only the lobby owner controls where the game goes
    [HarmonyPatch(typeof(calenderControl), "increaseValue")]
    public class CalendarIncreasePatch
    {
        static bool Prefix()
        {
            // In a session, but not the owner
            var network = MPManager.Instance?.Network;
            if (network != null && network.IsInLobby && network.IsConnected)
            {
                bool isLobbyOwner = network.IsLobbyOwner;
                if (!isLobbyOwner)
                {
                    Plugin.LogDebug("[Client] Calendar blocked - only host can select night");
                    return false;
                }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(calenderControl), "decreaseValue")]
    public class CalendarDecreasePatch
    {
        static bool Prefix()
        {
            var network = MPManager.Instance?.Network;
            if (network != null && network.IsInLobby && network.IsConnected)
            {
                bool isLobbyOwner = network.IsLobbyOwner;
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
            var network = MPManager.Instance?.Network;
            if (network == null || !network.IsRunning) return true;
            if (!network.IsInLobby) return false;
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
            if (network.IsHost && playerSync?.GauntletEnabled == true && calenderControl.nightSelected <= 0)
                playerSync.ApplyGauntletCalendarState();

            if (calenderControl.nightSelected <= 0)
            {
                if (network.IsHost)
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
            Plugin.LogDebug($"[Ready] Door touch from '{(other != null ? other.name : "<null>")}' accepted={accepted}, host={network.IsHost}, players={playerSync?.ReadyPlayerCount ?? 0}/{playerSync?.ReadyPlayerTotal ?? 0}, night={calenderControl.nightSelected}");
            return false;
        }

        private static bool IsLocalPlayerCollider(Collider other)
        {
            if (other == null) return false;
            var localPlayer = GorillaPlayer.Instance;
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

            var localPlayer = GorillaPlayer.Instance;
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
            var network = MPManager.Instance?.Network;
            if (network == null || !network.IsInLobby) return true;

            // Ghosts can't leave the night
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost)
            {
                return false;
            }

            // Everyone alive has to be in the main room
            if (MPManager.Instance?.PlayerSync != null)
            {
                var alivePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositionsNonGhost();
                foreach (var pos in alivePositions)
                {
                    // The main room, with a little room to spare
                    bool inMainRoom = pos.x > -6.8f && pos.x < 0.5f && pos.z > -4.3f && pos.z < 3.1f;
                    if (!inMainRoom)
                    {
                        Plugin.LogDebug("[Exit] Blocked - alive remote player not in main room yet");
                        return false;
                    }
                }
            }

            bool isLobbyOwner = network.IsLobbyOwner;

            // Anyone can open the door once everybody is there. The scene
            // change is sent so that the others follow.
            if (network.IsRunning)
            {
                __instance.loadSelectedNight();

                var scenenameField = typeof(sceneLeave).GameField("scenename");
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
            if (MPManager.Instance?.Network != null &&
                MPManager.Instance.Network.IsConnected &&
                !MPManager.Instance.Network.IsHost)
            {
                return false;
            }
            return true;
        }
    }

    // Tell the others about a painting flash
}
