using System;
using System.Collections.Generic;
using System.Reflection;

namespace Crawlspace2MP
{
    /// <summary>
    /// Access to a game field by name on both builds. On PC (Mono) game fields are ordinary .NET fields.
    /// On Quest (IL2CPP) the interop assemblies expose the same fields as properties, so a plain
    /// Type.GetField call returns null there and the feature silently stops working.
    /// </summary>
    public sealed class GameFieldRef
    {
#if QUEST
        private readonly PropertyInfo _member;
        internal GameFieldRef(PropertyInfo member) { _member = member; }
        public object GetValue(object instance) => _member.GetValue(instance);
        public void SetValue(object instance, object value) => _member.SetValue(instance, value);
#else
        private readonly FieldInfo _member;
        internal GameFieldRef(FieldInfo member) { _member = member; }
        public object GetValue(object instance) => _member.GetValue(instance);
        public void SetValue(object instance, object value) => _member.SetValue(instance, value);
#endif
    }

    public static class GameFieldExtensions
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static readonly Dictionary<Type, Dictionary<string, GameFieldRef>> Cache = new Dictionary<Type, Dictionary<string, GameFieldRef>>();

        /// <summary>Finds a game field, or returns null when the game no longer has it. Results are cached.</summary>
        public static GameFieldRef GameField(this Type type, string name)
        {
            if (!Cache.TryGetValue(type, out var fields))
                Cache[type] = fields = new Dictionary<string, GameFieldRef>();
            if (fields.TryGetValue(name, out var found)) return found;

#if QUEST
            // Interop members are always public, whatever the original field was.
            var member = type.GetProperty(name, Any);
#else
            var member = type.GetField(name, Any);
#endif
            found = member != null ? new GameFieldRef(member) : null;
            fields[name] = found;
            if (found == null) Plugin.Log?.LogWarning($"[Platform] Game field {type.Name}.{name} was not found");
            return found;
        }
    }
}
