using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// The helmet and headset that players wear. The parts that are painted have a material of their own, so a color changes
    /// the shell and the stripe on the headset and leaves the lamp, straps and lenses alone.
    /// </summary>
    internal static class Helmet
    {
        public const string PaintName = "Paint";

        public static GameObject Create(string name)
        {
            var helmet = Object.Instantiate(Plugin.HelmetPrefab);
            helmet.name = name;
            foreach (var collider in helmet.GetComponentsInChildren<Collider>()) Object.Destroy(collider);
            foreach (var script in helmet.GetComponentsInChildren<MonoBehaviour>()) Object.Destroy(script);
            foreach (var renderer in helmet.GetComponentsInChildren<Renderer>()) renderer.enabled = true;
            return helmet;
        }

        /// <summary>Returns how many parts of the helmet took on the color.</summary>
        public static int Paint(GameObject helmet, Color color)
        {
            int painted = 0;
            foreach (var renderer in helmet.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.materials)
                {
                    if (material == null || !material.name.StartsWith(PaintName)) continue;
                    material.color = color;
                    painted++;
                }
            return painted;
        }

#if !QUEST
        /// <summary>The bundle keeps the painted triangles of each mesh in a second part, which needs a second material.</summary>
        public static void AddPaint(GameObject helmet)
        {
            foreach (var filter in helmet.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || filter.sharedMesh == null || filter.sharedMesh.subMeshCount != 2) continue;
                var paint = new Material(renderer.sharedMaterial) { name = PaintName, color = PlayerColors.Default.Paint };
                renderer.sharedMaterials = new[] { renderer.sharedMaterial, paint };
            }
        }
#endif
    }
}
