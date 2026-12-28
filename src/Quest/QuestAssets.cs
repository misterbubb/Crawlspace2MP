#if QUEST
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// Loads the helmet and visor on Quest. The mpassets bundle holds Windows graphics data, so
    /// quest/make_quest_assets.py repacks its meshes and textures into a plain file embedded in this DLL.
    /// </summary>
    internal static class QuestAssets
    {
        private const string ResourceName = "mpassets.quest";

        /// <summary>
        /// Makes the template that each remote player gets a copy of. Without it they use the simple look.
        /// Every yield ends a step, and the next one runs a frame later.
        /// </summary>
        public static IEnumerator<bool> LoadHelmet()
        {
            using (var stream = typeof(QuestAssets).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                {
                    Plugin.Log.LogWarning("[Quest] This build has no cosmetics; remote players use the simple look");
                    yield break;
                }
                using (var reader = new BinaryReader(stream))
                    foreach (bool step in Read(reader)) yield return step;
            }
        }

        private static IEnumerable<bool> Read(BinaryReader r)
        {
            if (new string(r.ReadChars(4)) != "C2MA") throw new InvalidDataException("not a cosmetics file");
            var materials = new Material[r.ReadInt32()];
            var paints = new Material[materials.Length];
            var meshes = new UnityEngine.Object[r.ReadInt32()];
            var nodes = new Transform[r.ReadInt32()];
            var shader = Shader.Find("Standard");

            for (int i = 0; i < materials.Length; i++)
            {
                var tint = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                byte[] image = r.ReadBytes(r.ReadInt32());
                Plugin.LogDebug($"[Quest] cosmetics: texture {i}, {image.Length} bytes");
                var texture = Keep(new Texture2D(2, 2, TextureFormat.RGB24, true));
                if (!ImageConversion.LoadImage(texture, image, false)) throw new InvalidDataException($"texture {i} did not decode");
                Plugin.LogDebug($"[Quest] cosmetics: decoded {texture.width}x{texture.height}, material {i}");
                var material = Keep(new Material(shader));
                material.mainTexture = texture;
                material.color = tint;
                material.SetFloat("_Glossiness", 0f);
                material.SetFloat("_Metallic", 0f);
                materials[i] = material;
                paints[i] = Keep(new Material(material));
                paints[i].name = Helmet.PaintName;
                paints[i].color = PlayerColors.Default.Paint;
                yield return true;
            }

            for (int i = 0; i < meshes.Length; i++)
            {
                int vertexCount = r.ReadInt32(), indexCount = r.ReadInt32();
                Plugin.LogDebug($"[Quest] cosmetics: mesh {i}, {vertexCount} vertices");
                byte[] positions = r.ReadBytes(vertexCount * 12), normals = r.ReadBytes(vertexCount * 12), uvs = r.ReadBytes(vertexCount * 8);
                var triangles = new byte[indexCount * 4];
                for (int t = 0; t < indexCount; t++) BitConverter.GetBytes((int)r.ReadUInt16()).CopyTo(triangles, t * 4);
                meshes[i] = Keep(QuestMesh.Build(positions, normals, uvs, triangles));
                yield return true;
            }

            Plugin.LogDebug("[Quest] cosmetics: building the template");
            // The template stays active under an inactive holder: it never shows itself, but copies start visible.
            var holder = new GameObject("Crawlspace2MP_Cosmetics");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            holder.SetActive(false);

            for (int i = 0; i < nodes.Length; i++)
            {
                string name = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                int parent = r.ReadInt32();
                var position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var scale = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int mesh = r.ReadInt32(), material = r.ReadInt32();
                bool painted = r.ReadBoolean();

                var node = new GameObject(name);
                node.transform.SetParent(parent < 0 ? holder.transform : nodes[parent], false);
                node.transform.localPosition = position;
                node.transform.localRotation = rotation;
                node.transform.localScale = scale;
                if (mesh >= 0)
                {
                    QuestMesh.Assign(node.AddComponent<MeshFilter>(), meshes[mesh]);
                    node.AddComponent<MeshRenderer>().sharedMaterial = (painted ? paints : materials)[material];
                }
                nodes[i] = node.transform;
            }
            Plugin.Log.LogInfo($"[Quest] Loaded cosmetics: {meshes.Length} meshes, {materials.Length} textures");
            Plugin.UseHelmet(nodes[0].gameObject);
        }

        // Scene changes unload assets that nothing in the scene uses.
        private static T Keep<T>(T asset) where T : UnityEngine.Object
        {
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return asset;
        }
    }
}
#endif
