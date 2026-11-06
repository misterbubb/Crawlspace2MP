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
    [HarmonyPatch(typeof(jumpscareController), "onDeathClown")]
    public class DeathClownPatch
    {
        static void Prefix(jumpscareController __instance)
        {
            if (MPManager.Instance?.PlayerSync?.IsApplyingRemoteGauntletDeathCue == true) return;
            // Don't send death notification if already a ghost
            if (MPManager.Instance?.PlayerSync != null && MPManager.Instance.PlayerSync.IsLocalGhost) return;
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
            
            var deathIDField = __instance.GetType().GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
    
    // Add friend indicators to minimap — one per remote player with distinct colors
    [HarmonyPatch(typeof(MinimapControl), "setMapIconPos")]
    public class MinimapFriendPatch
    {
        private static List<GameObject> _friendIndicators = new List<GameObject>();
        private static MinimapControl _lastMinimapControl;
        
        // Distinct colors for up to 10 players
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
            if (MPManager.Instance?.Steam == null || !MPManager.Instance.Steam.IsRunning) return;
            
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
            
            // Create/destroy indicators to match player count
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
                foreach (var comp in ind.GetComponents<Component>())
                {
                    var colorProp = comp.GetType().GetProperty("color");
                    if (colorProp != null && colorProp.PropertyType == typeof(UnityEngine.Color))
                    {
                        colorProp.SetValue(comp, color);
                        break;
                    }
                }
                
                _friendIndicators.Add(ind);
            }
            
            // Update positions and visibility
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
    
    // ==================== GHOST DEATH HANDLING ====================
    // In multiplayer, when a player dies:
    // 1. The scene reloads (same Night level, not Home)
    // 2. Dead player teleports to alive player's position
    // 3. Dead player appears transparent to others (ghost)
    // 4. Ghost can move around but can't interact with puzzles/enemies
    
    // ==================== EXIT DOOR SYNC ====================
    // In multiplayer, each living player must charge an equal, personal share.
    [HarmonyPatch(typeof(LeaveDoorControl), "leaveCheck")]
    public class LeaveDoorCheckPatch
    {
        static bool Prefix(LeaveDoorControl __instance)
        {
            var steam = MPManager.Instance?.Steam;
            if (steam == null || !steam.IsRunning) return true;
            // Keep the original puzzle counter until every required puzzle is done.
            if (PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return true;
            return false; // PlayerSync owns per-player escape charge and door state.
        }
    }

    [HarmonyPatch(typeof(LeaveDoorControl), "doorVisualControl")]
    public class LeaveDoorVisualPatch
    {
        static bool Prefix(LeaveDoorControl __instance)
        {
            var steam = MPManager.Instance?.Steam;
            if (steam == null || !steam.IsRunning ||
                PuzzleMaster.totalCompletedPuzzles != PuzzleMaster.requiredPuzzles)
                return true;

            MPManager.Instance?.PlayerSync?.UpdateExitDoorVisual(__instance);
            return false;
        }
    }
    
    // ==================== GHOST SPECTATE SYSTEM ====================
    // When a player dies in multiplayer, instead of going to Home:
    // 1. Reload the current Night scene
    // 2. Teleport to partner's position
    // 3. Become a transparent ghost that can move around but not interact
    
    /// <summary>
    /// Intercept scene loading after death to reload Night scene instead of Home
    /// The jumpscareController coroutines call SceneManager.LoadScene("Home") after 0.8s
    /// We intercept this and reload the current Night scene instead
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
                    // Re-enable world and hands
                    if (jsc.worldMaster != null) jsc.worldMaster.SetActive(true);
                    if (jsc.leftHand != null) jsc.leftHand.SetActive(true);
                    if (jsc.rightHand != null) jsc.rightHand.SetActive(true);
                    
                    // Hide all jumpscare visuals
                    if (jsc.bkgGO != null) jsc.bkgGO.SetActive(false);
                    if (jsc.staticScreen != null) jsc.staticScreen.SetActive(false);
                    if (jsc.sparkyGO != null) jsc.sparkyGO.SetActive(false);
                    if (jsc.haroldGO != null) jsc.haroldGO.SetActive(false);
                    if (jsc.smileyGO != null) jsc.smileyGO.SetActive(false);
                    if (jsc.jeffGO != null) jsc.jeffGO.SetActive(false);
                    if (jsc.henryGO != null) jsc.henryGO.SetActive(false);
                    if (jsc.clownJSDoll != null) jsc.clownJSDoll.SetActive(false);
                    
                    // Stop all jumpscare audio (normally stopped by scene unload)
                    if (jsc.JSSparky != null) jsc.JSSparky.Stop();
                    if (jsc.JSHarold != null) jsc.JSHarold.Stop();
                    if (jsc.JSHenry != null) jsc.JSHenry.Stop();
                    if (jsc.JSJeff != null) jsc.JSJeff.Stop();
                    if (jsc.JSSmile != null) jsc.JSSmile.Stop();
                    
                    // Reset deathID to stop FixedUpdate animations
                    var deathIDField = typeof(jumpscareController).GetField("deathID", 
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    deathIDField?.SetValue(jsc, 0);
                    
                    Plugin.LogDebug("[Ghost] World re-enabled, jumpscare cleaned up");
                }
                
                // Teleport with a delay — give physics/colliders time to re-activate
                // after worldMaster is re-enabled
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
    [HarmonyPatch(typeof(jumpscareController), "Start")]
    public class GhostJumpscareStartPatch
    {
        static void Postfix(jumpscareController __instance)
        {
            // If we're a ghost reloading into the scene, make sure world is enabled
            var playerSync = MPManager.Instance?.PlayerSync;
            if (playerSync != null && playerSync.IsLocalGhost)
            {
                Plugin.LogDebug("[Ghost] Re-enabling world after ghost reload");
                
                // Re-enable world objects that death coroutines disabled
                if (__instance.worldMaster != null)
                    __instance.worldMaster.SetActive(true);
                if (__instance.leftHand != null)
                    __instance.leftHand.SetActive(true);
                if (__instance.rightHand != null)
                    __instance.rightHand.SetActive(true);
                    
                // Hide jumpscare elements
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
                    
                // Reset deathID to stop FixedUpdate animations
                var deathIDField = typeof(jumpscareController).GetField("deathID", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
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
                return false; // Block puzzle interaction for ghosts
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
                return false; // Block battery pickup for ghosts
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
                return false; // Block crank interaction for ghosts
            }
            return true;
        }
    }
    
    // ==================== GHOST MONSTER IMMUNITY ====================
    // Ghosts can't be killed by monsters - they're already dead!
    // CRITICAL: Check IsDyingThisFrame to avoid blocking the jumpscare on the INITIAL death.
    // Without this, the death notification Prefix sets _localIsGhost=true, then the ghost block
    // Prefix sees IsLocalGhost=true and cancels the original method - no jumpscare plays.
    
    [HarmonyPatch(typeof(jumpscareController), "onDeathClown")]
    public class GhostDeathClownBlockPatch
    {
        static bool Prefix()
        {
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
                return true; // Not a ghost, run original
            
            // Ghost mode: force minimap always open
            // Access private fields via reflection
            var timerField = typeof(MinimapControl).GetField("timer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (timerField == null) return true;
            
            // Force timer to max (7 = fully open)
            timerField.SetValue(__instance, 7);
            
            // Keep minimap active and update position
            if (__instance.minimap != null)
                __instance.minimap.SetActive(true);
            
            // Update player icon position
            __instance.setMapIconPos();
            
            // Update minimap scale to fully open
            if (__instance.minimapRect != null)
                __instance.minimapRect.transform.localScale = new Vector3(1f, 1f, 1f);
            
            // Still update enemy indicator (Harold tracking)
            if (__instance.enemyIndicator != null)
            {
                var haroldTimerField = typeof(MinimapControl).GetField("haroldTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (haroldTimerField != null)
                {
                    int haroldTimer = (int)haroldTimerField.GetValue(__instance);
                    haroldTimer--;
                    haroldTimerField.SetValue(__instance, haroldTimer);
                    __instance.enemyIndicator.SetActive(haroldTimer > 0);
                }
            }
            
            // Set hand to transparent material (minimap is on the hand)
            if (__instance.handmesh != null && __instance.handmatTrans != null)
                __instance.handmesh.material = __instance.handmatTrans;
            
            return false; // Skip original
        }
    }
    
    // ==================== PAUSE FIX ====================
    // Disable the automatic pause when VR headset loses focus or is taken off
    // This is essential for multiplayer so the game doesn't pause when one player
    // takes off their headset - the other player should still be able to play
    
    /// <summary>
    /// Disable pausetest2 Update method when in multiplayer
    /// The game pauses when OVRManager loses input/VR focus, which is bad for multiplayer
    /// </summary>
    [HarmonyPatch(typeof(pausetest2), "Update")]
    public class DisablePauseSystemPatch
    {
        static bool Prefix(pausetest2 __instance)
        {
            var steam = MPManager.Instance?.Steam;
            
            // Disable pause when in a multiplayer session (in a lobby, whether alone or with others)
            // IsInLobby checks if CurrentLobby.Id.Value != 0
            if (steam != null && steam.IsInLobby)
            {
                // Ensure game is always unpaused during multiplayer
                Time.timeScale = 1f;
                AudioListener.pause = false;
                
                // Update internal state to prevent issues when exiting multiplayer
                var bPauseField = typeof(pausetest2).GetField("bPause", 
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (bPauseField != null)
                {
                    bPauseField.SetValue(__instance, false);
                }
                
                return false; // Skip pause detection - game stays active
            }
            
            // Solo play - allow normal pause behavior
            return true;
        }
    }
}
