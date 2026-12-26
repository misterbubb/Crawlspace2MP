#if QUEST
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// The part of loading the mod that can wait. The game is busiest before its first scene, so this starts once the
    /// player is standing at Home, and does one small step per frame. Online play follows when it is done.
    /// </summary>
    internal static class QuestStartup
    {
        private const string Guard = "cosmetics";
        /// <summary>How long Home gets to settle, and when to go on without ever having seen it.</summary>
        private const float SettleTime = 2f, GiveUpWaiting = 45f;

        private static float _startAt = GiveUpWaiting;
        private static bool _homeSeen;
        private static IEnumerator<bool> _helmet;

        public static bool Done { get; private set; }

        public static void Begin() => SceneEvents.Loaded += (scene, mode) =>
        {
            // PreHome takes its place until Night 0 is finished.
            if (_homeSeen || (scene.name != "Home" && scene.name != "PreHome")) return;
            _homeSeen = true;
            _startAt = Time.realtimeSinceStartup + SettleTime;
        };

        public static void Update()
        {
            if (Done || Time.realtimeSinceStartup < _startAt) return;
            try
            {
                if (_helmet == null)
                {
                    Plugin.LogDebug("[Quest] startup: cosmetics");
                    if (!CrashGuard.Enter(Guard)) { Done = true; return; }
                    _helmet = QuestAssets.LoadHelmet();
                }
                if (_helmet.MoveNext()) return;
            }
            catch (Exception ex) { Plugin.Log.LogError($"Could not load cosmetics, using the simple look: {ex}"); }
            CrashGuard.Leave(Guard);
            Done = true;
        }
    }
}
#endif
