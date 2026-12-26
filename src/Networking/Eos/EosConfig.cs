using System;
using System.Collections.Generic;
using System.IO;

namespace Crawlspace2MP
{
    /// <summary>
    /// The five values from the Epic developer portal that identify this mod. Releases have them built in, as every
    /// game with Epic's services does. A build without them reads Crawlspace2MP.eos.txt next to the other settings.
    /// They are never logged and never committed.
    /// </summary>
    internal sealed class EosConfig
    {
        public const string FileName = "Crawlspace2MP.eos.txt";
        public const string Template =
            "# Crawlspace2MP online play. Copy these from dev.epicgames.com:\n" +
            "# your product > Product Settings > SDK Download & Credentials.\n" +
            "# Do not post this file or commit it to GitHub.\n" +
            "ProductId=\nSandboxId=\nDeploymentId=\nClientId=\nClientSecret=\n";

        private static readonly string[] Keys = { "ProductId", "SandboxId", "DeploymentId", "ClientId", "ClientSecret" };
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string ProductId => _values["ProductId"];
        public string SandboxId => _values["SandboxId"];
        public string DeploymentId => _values["DeploymentId"];
        public string ClientId => _values["ClientId"];
        public string ClientSecret => _values["ClientSecret"];

        public bool BuiltIn { get; private set; }

        /// <summary>Null when online play is not set up; problem then says why, without any of the values.</summary>
        public static EosConfig Load(string folder, out string problem)
        {
            using (var stream = typeof(EosConfig).Assembly.GetManifestResourceStream(FileName))
            {
                if (stream != null)
                {
                    using (var reader = new StreamReader(stream))
                    {
                        var builtIn = Parse(reader.ReadToEnd(), out problem);
                        if (builtIn != null) { builtIn.BuiltIn = true; return builtIn; }
                    }
                }
            }
            problem = $"{FileName} not found";
            string path = Path.Combine(folder, FileName);
            return File.Exists(path) ? Parse(File.ReadAllText(path), out problem) : null;
        }

        internal static EosConfig Parse(string text, out string problem)
        {
            var config = new EosConfig();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                int equals = line.IndexOf('=');
                if (line.StartsWith("#", StringComparison.Ordinal) || equals < 1) continue;
                string value = line.Substring(equals + 1).Trim().Trim('"');
                if (value.Length > 0) config._values[line.Substring(0, equals).Trim()] = value;
            }
            var missing = new List<string>();
            foreach (string key in Keys) if (!config._values.ContainsKey(key)) missing.Add(key);
            problem = missing.Count == 0 ? null : $"{FileName} has no value for {string.Join(", ", missing)}";
            return missing.Count == 0 ? config : null;
        }
    }
}
