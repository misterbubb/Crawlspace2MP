#if QUEST
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Crawlspace2MP
{
    /// <summary>
    /// The .NET runtime and the game's own runtime print their last words to standard output, which Android throws
    /// away. This sends it to a file next to our log, so a runtime failure leaves its reason behind.
    /// </summary>
    internal static class QuestNativeOutput
    {
        [DllImport("libc.so", EntryPoint = "open")]
        private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, int mode);
        [DllImport("libc.so", EntryPoint = "dup2")]
        private static extern int Dup2(int from, int to);

        private const int WriteOnly = 1, Create = 64, Append = 1024;

        public static void Capture(string folder)
        {
            try
            {
                int file = Open(Path.Combine(folder, $"mp_{DateTime.Now:yyyyMMdd_HHmmss}_native.log"), WriteOnly | Create | Append, 0x1B6);
                if (file < 0 || Dup2(file, 1) < 0 || Dup2(file, 2) < 0)
                    Plugin.Log.LogWarning($"[Quest] Runtime messages are not being saved (error {Marshal.GetLastWin32Error()})");
            }
            catch (Exception ex) { Plugin.Log.LogWarning($"[Quest] Runtime messages are not being saved: {ex.Message}"); }
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Plugin.Log.LogError($"[Quest] Unhandled: {e.ExceptionObject}");
        }
    }
}
#endif
