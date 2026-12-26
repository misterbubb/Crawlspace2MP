using UnityEngine;

namespace Crawlspace2MP
{
    internal static class UiObject
    {
        /// <summary>A new object with a RectTransform, written so that it compiles the same way on both builds.</summary>
        public static GameObject Create(string name)
        {
            var created = new GameObject(name);
            created.AddComponent<RectTransform>();
            return created;
        }
    }
}
