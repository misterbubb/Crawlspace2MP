#if QUEST && EOS
using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Crawlspace2MP
{
    /// <summary>
    /// The few Java calls that starting Epic's library needs. The loader's own bridge (JNISharp) reads an error
    /// while it is still pending, and Android ends the game for that. Here every call clears the error first and
    /// then throws it as an ordinary exception with Java's message.
    /// </summary>
    internal static unsafe class QuestJava
    {
        // Positions in the JNI function table, which the JNI specification fixes.
        private const int FnFindClass = 6, FnExceptionOccurred = 15, FnExceptionClear = 17, FnGetObjectClass = 31,
            FnGetMethodId = 33, FnCallObject = 36, FnCallVoid = 63, FnGetFieldId = 94, FnGetObjectField = 95,
            FnGetStaticMethodId = 113, FnCallStaticObject = 116, FnCallStaticVoid = 143, FnGetStaticFieldId = 144,
            FnGetStaticObjectField = 145, FnNewString = 167, FnGetStringChars = 169, FnReleaseStringChars = 170,
            FnExceptionCheck = 228;
        private const int VmGetEnv = 6, JniVersion = 0x00010006;

        private static IntPtr _env;

        public static IntPtr Vm { get; private set; }

        /// <summary>Call on the thread that will use the other methods: the game's main thread.</summary>
        public static void Start()
        {
            var field = typeof(JNISharp.NativeInterface.JNI).GetField("lastVmPtr", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Vm = field == null ? IntPtr.Zero : (IntPtr)field.GetValue(null);
            if (Vm == IntPtr.Zero) throw new InvalidOperationException("The loader has no Java VM");
            IntPtr env;
            int result = ((delegate* unmanaged<IntPtr, IntPtr*, int, int>)(*(IntPtr**)Vm)[VmGetEnv])(Vm, &env, JniVersion);
            if (result != 0) throw new InvalidOperationException($"This thread is not attached to Java ({result})");
            _env = env;
        }

        private static IntPtr Fn(int index) => (*(IntPtr**)_env)[index];

        private static IntPtr Utf8(string s) => Marshal.StringToCoTaskMemUTF8(s);

        public static IntPtr Class(string name) => WithStrings(name, null, (a, b) =>
            ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)Fn(FnFindClass))(_env, a));

        public static IntPtr String(string value) => WithStrings(value, null, (a, b) =>
            ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)Fn(FnNewString))(_env, a));

        public static IntPtr Field(IntPtr obj, IntPtr cls, string name, string type)
        {
            IntPtr id = Member(FnGetFieldId, cls, name, type);
            return Checked(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)Fn(FnGetObjectField))(_env, obj, id), name);
        }

        public static IntPtr StaticField(IntPtr cls, string name, string type)
        {
            IntPtr id = Member(FnGetStaticFieldId, cls, name, type);
            return Checked(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)Fn(FnGetStaticObjectField))(_env, cls, id), name);
        }

        public static IntPtr CallObject(IntPtr obj, IntPtr cls, string name, string type, params IntPtr[] args) =>
            Call(FnGetMethodId, FnCallObject, obj, cls, name, type, args);
        public static IntPtr CallStaticObject(IntPtr cls, string name, string type, params IntPtr[] args) =>
            Call(FnGetStaticMethodId, FnCallStaticObject, cls, cls, name, type, args);
        public static void CallVoid(IntPtr obj, IntPtr cls, string name, string type, params IntPtr[] args) =>
            Call(FnGetMethodId, FnCallVoid, obj, cls, name, type, args);
        public static void CallStaticVoid(IntPtr cls, string name, string type, params IntPtr[] args) =>
            Call(FnGetStaticMethodId, FnCallStaticVoid, cls, cls, name, type, args);

        private static IntPtr Call(int find, int call, IntPtr target, IntPtr cls, string name, string type, IntPtr[] args)
        {
            IntPtr id = Member(find, cls, name, type);
            // Every argument used here is an object reference, which fills one 8-byte jvalue.
            IntPtr* values = stackalloc IntPtr[args.Length + 1];
            for (int i = 0; i < args.Length; i++) values[i] = args[i];
            if (call == FnCallVoid || call == FnCallStaticVoid)
            {
                ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, void>)Fn(call))(_env, target, id, values);
                return Checked(IntPtr.Zero, name);
            }
            return Checked(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, IntPtr>)Fn(call))(_env, target, id, values), name);
        }

        private static IntPtr Member(int find, IntPtr cls, string name, string type) => WithStrings(name, type, (a, b) =>
            ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)Fn(find))(_env, cls, a, b));

        private static IntPtr WithStrings(string first, string second, Func<IntPtr, IntPtr, IntPtr> call)
        {
            IntPtr a = Utf8(first), b = second == null ? IntPtr.Zero : Utf8(second);
            try { return Checked(call(a, b), first); }
            finally { Marshal.FreeCoTaskMem(a); Marshal.FreeCoTaskMem(b); }
        }

        public static IntPtr Checked(IntPtr result, string what)
        {
            if (((delegate* unmanaged<IntPtr, byte>)Fn(FnExceptionCheck))(_env) == 0) return result;
            IntPtr error = ((delegate* unmanaged<IntPtr, IntPtr>)Fn(FnExceptionOccurred))(_env);
            ((delegate* unmanaged<IntPtr, void>)Fn(FnExceptionClear))(_env);
            throw new InvalidOperationException($"Java failed at {what}: {Describe(error)}");
        }

        private static string Describe(IntPtr error)
        {
            // Plain calls without Checked: a second failure here must not start over.
            IntPtr name = Utf8("toString"), type = Utf8("()Ljava/lang/String;");
            try
            {
                IntPtr cls = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)Fn(FnGetObjectClass))(_env, error);
                IntPtr id = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)Fn(FnGetMethodId))(_env, cls, name, type);
                IntPtr none = IntPtr.Zero;
                IntPtr text = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, IntPtr>)Fn(FnCallObject))(_env, error, id, &none);
                if (((delegate* unmanaged<IntPtr, byte>)Fn(FnExceptionCheck))(_env) != 0 || text == IntPtr.Zero)
                {
                    ((delegate* unmanaged<IntPtr, void>)Fn(FnExceptionClear))(_env);
                    return "(no message)";
                }
                IntPtr chars = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)Fn(FnGetStringChars))(_env, text, IntPtr.Zero);
                string message = Marshal.PtrToStringUTF8(chars);
                ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)Fn(FnReleaseStringChars))(_env, text, chars);
                return message;
            }
            finally { Marshal.FreeCoTaskMem(name); Marshal.FreeCoTaskMem(type); }
        }
    }
}
#endif
