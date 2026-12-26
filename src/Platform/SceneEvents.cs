using System;
using UnityEngine.SceneManagement;
#if QUEST
using HarmonyLib;
#endif

namespace Crawlspace2MP
{
    /// <summary>
    /// SceneManager.sceneLoaded for both builds. The Quest build of the game had the event accessors
    /// stripped, so there the engine method that raises the event is patched instead. Same timing.
    /// </summary>
    public static class SceneEvents
    {
        public static event Action<Scene, LoadSceneMode> Loaded;

#if !QUEST
        static SceneEvents()
        {
            SceneManager.sceneLoaded += Raise;
        }
#endif

        internal static void Raise(Scene scene, LoadSceneMode mode)
        {
            var handlers = Loaded;
            if (handlers == null) return;
            foreach (Action<Scene, LoadSceneMode> handler in handlers.GetInvocationList())
            {
                try { handler(scene, mode); }
                catch (Exception ex) { Plugin.Log?.LogError($"[Platform] Scene handler {handler.Method.Name} failed: {ex}"); }
            }
        }
    }

#if QUEST
    [HarmonyPatch(typeof(SceneManager), "Internal_SceneLoaded")]
    internal static class SceneLoadedPatch
    {
        private static void Postfix(Scene scene, LoadSceneMode mode) => SceneEvents.Raise(scene, mode);
    }
#endif
}
