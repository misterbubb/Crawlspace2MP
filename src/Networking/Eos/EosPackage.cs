#if QUEST && EOS
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Crawlspace2MP
{
    /// <summary>
    /// Epic's files for the headset, a zip inside this mod. Android only runs code from the app's own folder, so they
    /// are unpacked there the first time, and again after an update that brings different ones.
    /// </summary>
    internal static class EosPackage
    {
        private const string ResourceName = "eos.quest.zip";
        private const string StampName = "eos-version.txt";
        /// <summary>How much is unpacked per frame. All of it is about 38 MB.</summary>
        private const int BytesPerStep = 512 * 1024;

        public static bool Included => typeof(EosPackage).Assembly.GetManifestResourceInfo(ResourceName) != null;

        public static Stream Open() => typeof(EosPackage).Assembly.GetManifestResourceStream(ResourceName);

        /// <summary>Unpacks what is missing or different. Every yield ends a step, and the next one runs a frame later.</summary>
        public static IEnumerable<bool> Unpack(Stream package, string folder)
        {
            using var zip = new ZipArchive(package, ZipArchiveMode.Read);
            string stampFile = Path.Combine(folder, StampName);
            string stamp = string.Join("\n", zip.Entries.Select(entry => $"{entry.Name} {entry.Length} {entry.Crc32:x8}"));
            if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp && zip.Entries.All(entry => IsComplete(entry, folder)))
                yield break;

            Directory.CreateDirectory(folder);
            // Also the stamp, so that an interrupted unpacking starts over.
            foreach (string old in Directory.GetFiles(folder)) File.Delete(old);
            var buffer = new byte[BytesPerStep];
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                Plugin.LogDebug("[EOS] unpacking " + entry.Name);
                string file = Path.Combine(folder, entry.Name);
                using (Stream from = entry.Open())
                using (FileStream to = File.Create(file))
                {
                    int count;
                    while ((count = from.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) > 0)
                    {
                        to.Write(buffer, 0, count);
                        yield return true;
                    }
                }
                // Newer Android versions want files with Java code to be read-only.
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                if (!IsComplete(entry, folder)) throw new IOException($"{entry.Name} was not unpacked completely");
            }
            File.WriteAllText(stampFile, stamp);
        }

        private static bool IsComplete(ZipArchiveEntry entry, string folder)
        {
            var file = new FileInfo(Path.Combine(folder, entry.Name));
            return file.Exists && file.Length == entry.Length;
        }
    }
}
#endif
