#if QUEST
using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// Builds a mesh by calling the game's runtime directly. Going through the generated Mesh and Vector3-array
    /// wrappers made the .NET runtime end the game without an error.
    /// </summary>
    internal static unsafe class QuestMesh
    {
        // An IL2CPP array: object header (16), bounds (8), length (8), then the elements.
        private const int ArrayHeader = 32;

        private static readonly IntPtr MeshClass = Find("UnityEngine.CoreModule.dll", "UnityEngine", "Mesh");
        private static readonly IntPtr FilterClass = Find("UnityEngine.CoreModule.dll", "UnityEngine", "MeshFilter");
        private static readonly IntPtr Vector3Class = Find("UnityEngine.CoreModule.dll", "UnityEngine", "Vector3");
        private static readonly IntPtr Vector2Class = Find("UnityEngine.CoreModule.dll", "UnityEngine", "Vector2");
        private static readonly IntPtr IntClass = Find("mscorlib.dll", "System", "Int32");

        private static IntPtr Find(string assembly, string space, string name)
        {
            IntPtr found = IL2CPP.GetIl2CppClass(assembly, space, name);
            if (found == IntPtr.Zero) throw new TypeLoadException($"{space}.{name} not found in the game");
            return found;
        }

        /// <summary>Raw little-endian data: three floats per position and normal, two per uv, 32-bit indices.</summary>
        public static UnityEngine.Object Build(byte[] positions, byte[] normals, byte[] uvs, byte[] triangles)
        {
            IntPtr mesh = IL2CPP.il2cpp_object_new(MeshClass);
            var keep = new UnityEngine.Object(mesh);
            Plugin.LogDebug("[Quest] mesh: create");
            Invoke(MeshClass, ".ctor", mesh);
            Plugin.LogDebug("[Quest] mesh: vertices");
            SetArray(mesh, "set_vertices", Vector3Class, positions, 12);
            Plugin.LogDebug("[Quest] mesh: normals");
            SetArray(mesh, "set_normals", Vector3Class, normals, 12);
            Plugin.LogDebug("[Quest] mesh: uv");
            SetArray(mesh, "set_uv", Vector2Class, uvs, 8);
            Plugin.LogDebug("[Quest] mesh: triangles");
            SetArray(mesh, "set_triangles", IntClass, triangles, 4);
            Plugin.LogDebug("[Quest] mesh: bounds");
            Invoke(MeshClass, "RecalculateBounds", mesh);
            return keep;
        }

        public static void Assign(MeshFilter filter, UnityEngine.Object mesh)
        {
            IntPtr argument = mesh.Pointer;
            Invoke(FilterClass, "set_sharedMesh", filter.Pointer, argument);
        }

        private static void SetArray(IntPtr mesh, string setter, IntPtr elementClass, byte[] data, int elementSize)
        {
            IntPtr array = IL2CPP.il2cpp_array_new(elementClass, (ulong)(data.Length / elementSize));
            var handle = IL2CPP.il2cpp_gchandle_new(array, true);
            try
            {
                Marshal.Copy(data, 0, array + ArrayHeader, data.Length);
                Invoke(MeshClass, setter, mesh, array);
            }
            finally { IL2CPP.il2cpp_gchandle_free(handle); }
        }

        private static void Invoke(IntPtr type, string name, IntPtr target, IntPtr? argument = null)
        {
            IntPtr method = IL2CPP.il2cpp_class_get_method_from_name(type, name, argument.HasValue ? 1 : 0);
            if (method == IntPtr.Zero) throw new MissingMethodException($"{name} not found in the game");
            void* value = (void*)argument.GetValueOrDefault();
            IntPtr error = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, target, argument.HasValue ? &value : null, ref error);
            Il2CppException.RaiseExceptionIfNecessary(error);
        }
    }
}
#endif
