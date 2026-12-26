using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
#if QUEST
    /// <summary>
    /// Stand-in for MonoBehaviour on Quest. Custom components have to be injected into the IL2CPP runtime,
    /// which restricts what their methods may look like. These are ordinary classes tied to a GameObject and
    /// driven from the loader's update instead.
    /// </summary>
    public abstract class ModBehaviour
    {
        private static readonly List<ModBehaviour> All = new List<ModBehaviour>();

        public GameObject gameObject { get; private set; }
        public Transform transform => gameObject.transform;

        public static T Attach<T>(GameObject host) where T : ModBehaviour, new()
        {
            var behaviour = new T { gameObject = host };
            All.Add(behaviour);
            behaviour.Awake();
            return behaviour;
        }

        internal static void UpdateAll()
        {
            for (int i = 0; i < All.Count; i++)
            {
                var behaviour = All[i];
                bool destroyed = behaviour.gameObject == null;
                try
                {
                    if (destroyed) behaviour.OnDestroy();
                    else if (behaviour.gameObject.activeInHierarchy) behaviour.Update();
                }
                catch (System.Exception ex) { behaviour.ReportFailure(ex); }
                if (destroyed) All.RemoveAt(i--);
            }
        }

        private int _failures;
        private void ReportFailure(System.Exception ex)
        {
            // An exception here repeats every frame, so log the first few and then once in a while.
            if (++_failures <= 5 || _failures % 3600 == 0)
                Plugin.Log?.LogError($"[Quest] {GetType().Name} failed (x{_failures}): {ex}");
        }

        protected virtual void Awake() { }
        protected virtual void Update() { }
        protected virtual void OnDestroy() { }

        protected static void Destroy(Object target) => Object.Destroy(target);
    }
#else
    /// <summary>A normal Unity component on PC. The Quest build replaces this base class.</summary>
    public abstract class ModBehaviour : MonoBehaviour
    {
        public static T Attach<T>(GameObject host) where T : ModBehaviour => host.AddComponent<T>();

        protected virtual void Awake() { }
        protected virtual void Update() { }
        protected virtual void OnDestroy() { }
    }
#endif
}
