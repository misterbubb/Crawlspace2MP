using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>The safe room of a night, with the limits that the game uses. Everything outside of it is vents.</summary>
    internal static class MainRoom
    {
        public static bool Contains(Vector3 position, float margin = 0f) =>
            position.x > -6.8f - margin && position.x < 0.5f + margin &&
            position.z > -4.3f - margin && position.z < 3.1f + margin;
    }
}
