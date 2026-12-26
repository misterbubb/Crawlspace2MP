#if EOS
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
#if QUEST
using NativeLibrary = System.Runtime.InteropServices.NativeLibrary;
#endif

namespace Crawlspace2MP
{
    /// <summary>
    /// Loads Epic's native library. On PC it sits next to the mod. On Quest the game was not built with it, so its
    /// Java half is added to the running game first. That sequence follows BONELAB Fusion's EpicSupport module
    /// (github.com/Lakatrazz/BONELAB-Fusion, MIT License, Copyright (c) 2023 Lakatrazz).
    /// </summary>
    internal static class EosLibrary
    {
        private static bool _loaded;

#if QUEST
        private static IntPtr _handle;
        private static bool _resolving;

        public static string Folder => Path.Combine(QuestMod.DataFolder, "eos");
        private static string LibraryPath => Path.Combine(Folder, "libEOSSDK.so");

        /// <summary>Null when everything is in place.</summary>
        public static string Problem()
        {
            if (!File.Exists(LibraryPath)) return "eos/libEOSSDK.so is missing";
            return Directory.GetFiles(Folder, "*.dex").Length == 0 ? "eos/classes.dex is missing" : null;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int OnLoad(IntPtr javaVm, IntPtr reserved);

        /// <summary>
        /// Every yield ends a step, and the next one runs a frame later. Java references do not survive that, so each
        /// step looks up its own.
        /// </summary>
        public static IEnumerable<bool> Load()
        {
            if (_loaded) yield break;
            // Each step is logged first: a failure in native code ends the game before anything can be caught.
            Step("loading the native library");
            // The loader copies it to the app's own folder. The runtime only accepts handles that it opened itself,
            // so it then opens that copy too, which gives the same library again.
            MelonLoader.NativeLibrary.LoadLib(LibraryPath);
            _handle = NativeLibrary.Load(PrivateFolder + "/libEOSSDK.so");
            NativeLibrary.GetExport(_handle, "EOS_Initialize");
            if (!_resolving)
            {
                _resolving = true;
                NativeLibrary.SetDllImportResolver(typeof(EosLibrary).Assembly, (name, assembly, path) =>
                    name.StartsWith("EOSSDK", StringComparison.OrdinalIgnoreCase) ? _handle : IntPtr.Zero);
            }

            yield return true;

            QuestJava.Start();
            foreach (string dex in CopyDex())
            {
                Step("adding " + Path.GetFileName(dex));
                AddDex(dex);
                yield return true;
            }

            Step("connecting the native library to Java");
            Marshal.GetDelegateForFunctionPointer<OnLoad>(NativeLibrary.GetExport(_handle, "JNI_OnLoad"))(QuestJava.Vm, IntPtr.Zero);
            QuestJava.Checked(IntPtr.Zero, "JNI_OnLoad");
            yield return true;

            Step("registering it with Java");
            QuestJava.CallStaticVoid(QuestJava.Class("java/lang/System"), "load", "(Ljava/lang/String;)V", QuestJava.String(PrivateFolder + "/libEOSSDK.so"));
            yield return true;

            Step("starting its Java part");
            IntPtr sdk = QuestJava.Class("com/epicgames/mobile/eossdk/EOSSDK");
            IntPtr activity = QuestJava.StaticField(QuestJava.Class("com/unity3d/player/UnityPlayer"), "currentActivity", "Landroid/app/Activity;");
            QuestJava.CallStaticVoid(sdk, "init", "(Landroid/app/Activity;)V", activity);
            _loaded = true;
            Step("library ready");
            yield return true;
        }

        private static string PrivateFolder => "/data/data/" + MelonLoader.Utils.MelonEnvironment.PackageName;

        private static void Step(string what) => Plugin.LogDebug("[EOS] " + what);

        /// <summary>
        /// Android only runs Java code from files that belong to the app, which shared storage does not provide,
        /// and newer versions also want them read-only.
        /// </summary>
        private static string[] CopyDex()
        {
            string target = PrivateFolder + "/c2mp_eos";
            Directory.CreateDirectory(target);
            string[] parts = Directory.GetFiles(Folder, "*.dex");
            Array.Sort(parts, StringComparer.Ordinal);
            for (int i = 0; i < parts.Length; i++)
            {
                string copy = Path.Combine(target, Path.GetFileName(parts[i]));
                if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(parts[i]).Length)
                {
                    Step("copying " + Path.GetFileName(copy));
                    File.Delete(copy);
                    using (var from = File.OpenRead(parts[i]))
                    using (var to = File.Create(copy)) from.CopyTo(to);
                    File.SetUnixFileMode(copy, UnixFileMode.UserRead);
                }
                parts[i] = copy;
            }
            return parts;
        }

        private static void AddDex(string path)
        {
            IntPtr thread = QuestJava.Class("java/lang/Thread");
            IntPtr current = QuestJava.CallStaticObject(thread, "currentThread", "()Ljava/lang/Thread;");
            IntPtr loader = QuestJava.CallObject(current, thread, "getContextClassLoader", "()Ljava/lang/ClassLoader;");
            IntPtr pathList = QuestJava.Field(loader, QuestJava.Class("dalvik/system/BaseDexClassLoader"), "pathList", "Ldalvik/system/DexPathList;");
            // No folder for optimized code: Android then picks its own.
            QuestJava.CallVoid(pathList, QuestJava.Class("dalvik/system/DexPathList"), "addDexPath", "(Ljava/lang/String;Ljava/io/File;)V",
                QuestJava.String(path), IntPtr.Zero);
        }
#else
        private const string FileName = "EOSSDK-Win64-Shipping.dll";

        private static string LibraryPath => Path.Combine(Path.GetDirectoryName(typeof(EosLibrary).Assembly.Location), FileName);

        /// <summary>Null when everything is in place.</summary>
        public static string Problem() => File.Exists(LibraryPath) ? null : FileName + " is missing";

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);

        public static IEnumerable<bool> Load()
        {
            if (_loaded) yield break;
            // Once it is loaded from here, the SDK's own imports find it by name.
            if (LoadLibrary(LibraryPath) == IntPtr.Zero)
                throw new DllNotFoundException($"Windows error {Marshal.GetLastWin32Error()} loading {FileName}");
            _loaded = true;
            yield return true;
        }
#endif
    }
}
#endif
