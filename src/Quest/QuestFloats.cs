#if QUEST
using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// A float[] that belongs to the game, for reading and writing audio clips. The generated Il2CppStructArray wrapper
    /// hands the game an invalid pointer for these, and the game crashes on the array's length (seen in
    /// AudioClip.GetData). This keeps the real array pinned for as long as the game runs, so make one and reuse it.
    /// </summary>
    internal sealed unsafe class QuestFloats
    {
        // An IL2CPP array: object header (16), bounds (8), length (8), then the elements.
        private const int LengthAt = 24, FirstElement = 32;

        private static readonly IntPtr FloatClass = IL2CPP.GetIl2CppClass("mscorlib.dll", "System", "Single");
        private static readonly IntPtr ClipClass = IL2CPP.GetIl2CppClass("UnityEngine.AudioModule.dll", "UnityEngine", "AudioClip");
        private static readonly IntPtr GetDataMethod = Method("GetData");
        private static readonly IntPtr SetDataMethod = Method("SetData");

        private readonly IntPtr _array;
        private readonly int _length;

        public QuestFloats(int length)
        {
            if (FloatClass == IntPtr.Zero) throw new TypeLoadException("System.Single not found in the game");
            _length = length;
            _array = IL2CPP.il2cpp_array_new(FloatClass, (ulong)length);
            IL2CPP.il2cpp_gchandle_new(_array, true);
            long made = _array == IntPtr.Zero ? -1 : Marshal.ReadInt64(_array, LengthAt);
            if (made != length) throw new InvalidOperationException($"The game made an array of {made} instead of {length}");
        }

        private static IntPtr Method(string name)
        {
            IntPtr method = ClipClass == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_get_method_from_name(ClipClass, name, 2);
            if (method == IntPtr.Zero) throw new MissingMethodException($"AudioClip.{name} not found in the game");
            return method;
        }

        /// <summary>Copies a part of the clip into the given array, which must have this array's length.</summary>
        public void Read(AudioClip clip, int offset, float[] into)
        {
            Call(GetDataMethod, clip, offset);
            Marshal.Copy(_array + FirstElement, into, 0, _length);
        }

        /// <summary>Overwrites a part of the clip.</summary>
        public void Write(AudioClip clip, int offset, float[] from)
        {
            Marshal.Copy(from, 0, _array + FirstElement, _length);
            Call(SetDataMethod, clip, offset);
        }

        private void Call(IntPtr method, AudioClip clip, int offset)
        {
            void** arguments = stackalloc void*[2];
            arguments[0] = (void*)_array;
            arguments[1] = &offset;
            IntPtr error = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, clip.Pointer, arguments, ref error);
            Il2CppException.RaiseExceptionIfNecessary(error);
        }
    }
}
#endif
