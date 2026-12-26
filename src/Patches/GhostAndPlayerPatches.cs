using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    [HarmonyPatch(typeof(jumpscareController), "onDeathClown")]
    public class DeathClownPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            // Already dead
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Clown killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 1);
                }
            }
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathHarold")]
    public class DeathHaroldPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Harold killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 2);
                }
            }
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathSparky")]
    public class DeathSparkyPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Sparky killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 3);
                }
            }
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathHenry")]
    public class DeathHenryPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Henry killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 4);
                }
            }
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathSmiley")]
    public class DeathSmileyPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Smiley killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 5);
                }
            }
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathJeff")]
    public class DeathJeffPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;

            var deathIDField = __instance.GetType().GameField("deathID");
            if (deathIDField != null)
            {
                int deathID = (int)deathIDField.GetValue(__instance);
                if (deathID == 0)
                {
                    Plugin.LogDebug("[Death] Jeff killed player - sending death notification");
                    MPManager.Instance?.PlayerSync?.SendDeathGhost(true, 6);
                }
            }
        }
    }

    // Friends on the minimap, each in their own color
    [HarmonyPatch(typeof(MinimapControl), "setMapIconPos")]
    public class MinimapFriendPatch
    {
        private static List<GameObject> _friendIndicators = new List<GameObject>();
        private static MinimapControl _lastMinimapControl;

        // One for each of up to 10 players
        private static readonly UnityEngine.Color[] PLAYER_COLORS = new UnityEngine.Color[]
        {
            UnityEngine.Color.cyan,
            new UnityEngine.Color(1f, 0.5f, 0f),    // orange
            new UnityEngine.Color(1f, 1f, 0f),       // yellow
            new UnityEngine.Color(1f, 0.3f, 1f),     // pink
            new UnityEngine.Color(0.5f, 1f, 0.5f),   // light green
            new UnityEngine.Color(0.6f, 0.4f, 1f),   // purple
            new UnityEngine.Color(1f, 1f, 1f),        // white
            new UnityEngine.Color(0.3f, 0.7f, 1f),   // light blue
            new UnityEngine.Color(1f, 0.7f, 0.7f),   // salmon
        };

        public static void Cleanup()
        {
            foreach (var ind in _friendIndicators)
            {
                if (ind != null) Object.Destroy(ind);
            }
            _friendIndicators.Clear();
            _lastMinimapControl = null;
        }

        static void Postfix(MinimapControl __instance)
        {
            if (MPManager.Instance?.PlayerSync == null) return;
            if (MPManager.Instance?.Network == null || !MPManager.Instance.Network.IsRunning) return;

            if (__instance.minimap == null || !__instance.minimap.activeSelf)
            {
                foreach (var ind in _friendIndicators)
                    if (ind != null) ind.SetActive(false);
                return;
            }

            if (_lastMinimapControl != __instance)
            {
                Cleanup();
                _lastMinimapControl = __instance;
            }

            var remotePositions = MPManager.Instance.PlayerSync.GetRemotePlayerPositions();

            while (_friendIndicators.Count < remotePositions.Count)
            {
                int idx = _friendIndicators.Count;
                var ind = Object.Instantiate(__instance.playerIndicator, __instance.playerIndicator.transform.parent);
                ind.name = $"FriendIndicator_{idx}";

                var color = idx < PLAYER_COLORS.Length ? PLAYER_COLORS[idx] : UnityEngine.Color.white;

                var sr = ind.GetComponent<SpriteRenderer>();
                if (sr != null) sr.color = color;
                var rend = ind.GetComponent<Renderer>();
                if (rend != null && rend.material != null) rend.material.color = color;
#if QUEST
                // IL2CPP lists components as their base type, so ask for the UI base class directly.
                var graphic = ind.GetComponent<UnityEngine.UI.Graphic>();
                if (graphic != null) graphic.color = color;
#else
                foreach (var comp in ind.GetComponents<Component>())
                {
                    var colorProp = comp.GetType().GetProperty("color");
                    if (colorProp != null && colorProp.PropertyType == typeof(UnityEngine.Color))
                    {
                        colorProp.SetValue(comp, color);
                        break;
                    }
                }
#endif

                _friendIndicators.Add(ind);
            }

            for (int i = 0; i < _friendIndicators.Count; i++)
            {
                if (i < remotePositions.Count)
                {
                    Vector3 wp = remotePositions[i];
                    _friendIndicators[i].transform.localPosition = new Vector3(
                        wp.x * 15.4f + __instance.xOffest,
                        wp.z * 15.52f + __instance.yOffset,
                        0f
                    );
                    _friendIndicators[i].SetActive(true);
                }
                else
                {
                    _friendIndicators[i].SetActive(false);
                }
            }
        }
    }

    // Every living player has to charge an equal share of the exit.
    [HarmonyPatch(typeof(LeaveDoorControl), "leaveCheck")]
    public class LeaveDoorCheckPatch
    {
        static bool Prefix(LeaveDoorControl __instance)
        {
            var network = MPManager.Instance?.Network;
            if (network == null || !network.IsRunning) return true;
            // Keep the original puzzle counter until every required puzzle is done.
            if (PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return true;
            return false; // PlayerSync takes over from there
        }
    }

    [HarmonyPatch(typeof(LeaveDoorControl), "doorVisualControl")]
    public class LeaveDoorVisualPatch
    {
        static bool Prefix(LeaveDoorControl __instance)
        {
            var network = MPManager.Instance?.Network;
            if (network == null || !network.IsRunning ||
                PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return true;

            MPManager.Instance?.PlayerSync?.UpdateExitDoorVisual(__instance);
            return false;
        }
    }

    // --- Ghosts ---
    // A player who dies while others are alive stays in the night as a ghost: the world comes back after the
    // jumpscare, and they can move around and watch but not touch anything.

    /// <summary>
    /// The jumpscareController coroutines call SceneManager.LoadScene("Home") after 0.8 s. While somebody else is
    /// still alive this is cancelled, and the player stays in the night as a ghost.
    /// </summary>
    [HarmonyPatch(typeof(UnityEngine.SceneManagement.SceneManager), "LoadScene", new System.Type[] { typeof(string) })]
    public class GhostSceneInterceptPatch
    {
        static bool Prefix(ref string sceneName)
        {
            Plugin.LogDebug($"[Ghost] LoadScene interceptor: sceneName={sceneName}, IsGhostSceneReload={PlayerSync.IsGhostSceneReload}");

            if (!PlayerSync.IsGhostSceneReload) return true;

            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync == null) return true;

            if (sceneName.Equals("Home", System.StringComparison.OrdinalIgnoreCase))
            {
                Plugin.LogDebug("[Ghost] Intercepting Home load - staying in scene as ghost (no reload)");
                PlayerSync.IsGhostSceneReload = false;

                var jsc = Object.FindObjectOfType<jumpscareController>();
                if (jsc != null)
                {
                    if (jsc.worldMaster != null) jsc.worldMaster.SetActive(true);
                    if (jsc.leftHand != null) jsc.leftHand.SetActive(true);
                    if (jsc.rightHand != null) jsc.rightHand.SetActive(true);

                    if (jsc.bkgGO != null) jsc.bkgGO.SetActive(false);
                    if (jsc.staticScreen != null) jsc.staticScreen.SetActive(false);
                    if (jsc.sparkyGO != null) jsc.sparkyGO.SetActive(false);
                    if (jsc.haroldGO != null) jsc.haroldGO.SetActive(false);
                    if (jsc.smileyGO != null) jsc.smileyGO.SetActive(false);
                    if (jsc.jeffGO != null) jsc.jeffGO.SetActive(false);
                    if (jsc.henryGO != null) jsc.henryGO.SetActive(false);
                    if (jsc.clownJSDoll != null) jsc.clownJSDoll.SetActive(false);

                    if (jsc.JSSparky != null) jsc.JSSparky.Stop();
                    if (jsc.JSHarold != null) jsc.JSHarold.Stop();
                    if (jsc.JSHenry != null) jsc.JSHenry.Stop();
                    if (jsc.JSJeff != null) jsc.JSJeff.Stop();
                    if (jsc.JSSmile != null) jsc.JSSmile.Stop();

                    // Ends the animations in FixedUpdate
                    var deathIDField = typeof(jumpscareController).GameField("deathID");
                    deathIDField?.SetValue(jsc, 0);

                    Plugin.LogDebug("[Ghost] World re-enabled, jumpscare cleaned up");
                }

                // The colliders need a moment after worldMaster is back
                playerSync.TeleportToPartner();

                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Re-enable world/hands after ghost scene reload
    /// The death coroutines disable worldMaster, leftHand, rightHand before loading Home
    /// We need to re-enable them after ghost reload
    /// </summary>
#if !QUEST // Quest: see QuestPatches.cs
    [HarmonyPatch(typeof(jumpscareController), "Start")]
#endif
    public class GhostJumpscareStartPatch
    {
        internal static void Postfix(jumpscareController __instance)
        {
            // A ghost coming back into the scene needs the world to be on
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                Plugin.LogDebug("[Ghost] Re-enabling world after ghost reload");

                if (__instance.worldMaster != null)
                    __instance.worldMaster.SetActive(true);
                if (__instance.leftHand != null)
                    __instance.leftHand.SetActive(true);
                if (__instance.rightHand != null)
                    __instance.rightHand.SetActive(true);

                if (__instance.bkgGO != null)
                    __instance.bkgGO.SetActive(false);
                if (__instance.staticScreen != null)
                    __instance.staticScreen.SetActive(false);
                if (__instance.sparkyGO != null)
                    __instance.sparkyGO.SetActive(false);
                if (__instance.haroldGO != null)
                    __instance.haroldGO.SetActive(false);
                if (__instance.smileyGO != null)
                    __instance.smileyGO.SetActive(false);
                if (__instance.jeffGO != null)
                    __instance.jeffGO.SetActive(false);
                if (__instance.henryGO != null)
                    __instance.henryGO.SetActive(false);
                if (__instance.clownJSDoll != null)
                    __instance.clownJSDoll.SetActive(false);

                // Ends the animations in FixedUpdate
                var deathIDField = typeof(jumpscareController).GameField("deathID");
                if (deathIDField != null)
                {
                    deathIDField.SetValue(__instance, 0);
                }

                Plugin.LogDebug("[Ghost] World re-enabled after ghost reload");
            }
        }
    }

    /// <summary>
    /// Block ghost players from interacting with puzzles
    /// </summary>
    [HarmonyPatch(typeof(PuzzleBlock), "OnTriggerStay")]
    public class GhostPuzzleBlockPatch
    {
        static bool Prefix()
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                return false; // Puzzles
            }
            return true;
        }
    }

    /// <summary>
    /// Block ghost players from picking up batteries
    /// </summary>
    [HarmonyPatch(typeof(BackpackControl), "grabBattery")]
    public class GhostBatteryBlockPatch
    {
        static bool Prefix()
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                return false; // Batteries
            }
            return true;
        }
    }

    /// <summary>
    /// Block ghost players from using the crank (charging battery)
    /// </summary>
    [HarmonyPatch(typeof(crankControl), "getGeneratedPower")]
    public class GhostCrankBlockPatch
    {
        static bool Prefix()
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                return false; // The crank
            }
            return true;
        }
    }

    // --- Monsters leave ghosts alone ---
    // IsDyingThisFrame matters here. The death patches have already made the player a ghost
    // when these run, and without it the jumpscare of that very death would not play.

    [HarmonyPatch(typeof(jumpscareController), "onDeathClown")]
    public class GhostDeathClownBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Clown")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathHarold")]
    public class GhostDeathHaroldBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Harold")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathSparky")]
    public class GhostDeathSparkyBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Sparky")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathHenry")]
    public class GhostDeathHenryBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Henry")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathSmiley")]
    public class GhostDeathSmileyBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Smiley")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(jumpscareController), "onDeathJeff")]
    public class GhostDeathJeffBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Jeff")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost && !playerSync.IsDyingThisFrame)
                return false;
            return true;
        }
    }

    /// <summary>
    /// Block painting death for ghosts
    /// </summary>
    [HarmonyPatch(typeof(paintingControl), "killPlayer")]
    public class GhostPaintingDeathBlockPatch
    {
        static bool Prefix()
        {
            if (TestMode.Survives("Painting")) return false;
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                Plugin.LogDebug("[Ghost] Blocked painting death - ghosts are immune");
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Ghost minimap - always visible without battery when in ghost mode
    /// </summary>
    [HarmonyPatch(typeof(MinimapControl), "FixedUpdate")]
    public class GhostMinimapPatch
    {
        static bool Prefix(MinimapControl __instance)
        {
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync == null || !playerSync.IsLocalGhost)
                return true;

            // A ghost has the minimap open all the time
            var timerField = typeof(MinimapControl).GameField("timer");
            if (timerField == null) return true;

            // 7 = fully open
            timerField.SetValue(__instance, 7);

            if (__instance.minimap != null)
                __instance.minimap.SetActive(true);

            __instance.setMapIconPos();

            if (__instance.minimapRect != null)
                __instance.minimapRect.transform.localScale = new Vector3(1f, 1f, 1f);

            // Harold still shows up
            if (__instance.enemyIndicator != null)
            {
                var haroldTimerField = typeof(MinimapControl).GameField("haroldTimer");
                if (haroldTimerField != null)
                {
                    int haroldTimer = (int)haroldTimerField.GetValue(__instance);
                    haroldTimer--;
                    haroldTimerField.SetValue(__instance, haroldTimer);
                    __instance.enemyIndicator.SetActive(haroldTimer > 0);
                }
            }

            // It sits on the hand, which is see-through for a ghost
            if (__instance.handmesh != null && __instance.handmatTrans != null)
                __instance.handmesh.material = __instance.handmatTrans;

            return false;
        }
    }

    // --- Pausing ---
    // The game pauses when a headset is taken off. In a session it has to go on for the others.

    /// <summary>
    /// Disable pausetest2 Update method when in multiplayer
    /// The game pauses when OVRManager loses input/VR focus, which is bad for multiplayer
    /// </summary>
    [HarmonyPatch(typeof(pausetest2), "Update")]
    public class DisablePauseSystemPatch
    {
        static bool Prefix(pausetest2 __instance)
        {
            var network = MPManager.Instance?.Network;

            if (network != null && network.IsInLobby)
            {
                Time.timeScale = 1f;
                AudioListener.pause = false;

                var bPauseField = typeof(pausetest2).GameField("bPause");
                if (bPauseField != null)
                {
                    bPauseField.SetValue(__instance, false);
                }

                return false;
            }

            return true;
        }
    }
}
