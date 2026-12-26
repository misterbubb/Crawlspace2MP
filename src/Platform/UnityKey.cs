using System.Collections.Generic;

namespace Crawlspace2MP
{
    /// <summary>
    /// Compares game objects in dictionaries and sets. On Quest the same game object can arrive in a new managed
    /// wrapper every time, and wrappers do not compare equal, so the native object behind them is compared.
    /// Every collection keyed by a Unity object needs this.
    /// </summary>
    internal sealed class UnityKey<T> : IEqualityComparer<T> where T : UnityEngine.Object
    {
        public static readonly UnityKey<T> Comparer = new UnityKey<T>();

#if QUEST
        // Not Unity's ==, which treats a destroyed object as null and would lose its entry.
        public bool Equals(T a, T b) => (a is null || b is null) ? a is null && b is null : a.Pointer == b.Pointer;
        public int GetHashCode(T item) => item.Pointer.GetHashCode();
#else
        public bool Equals(T a, T b) => ReferenceEquals(a, b);
        public int GetHashCode(T item) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item);
#endif
    }
}
