using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using RimWorld;
using Verse;

namespace RimSuccession.SaveFiles
{
    public class ValidationResult
    {
        public List<string> MissingMods = new List<string>();
        public List<string> ExtraMods = new List<string>();
        public string SaveGameVersion;
        public string RunningGameVersion;

        public bool IsCompatible => MissingMods.Count == 0;

        public string Summary()
        {
            var parts = new List<string>();
            if (SaveGameVersion != RunningGameVersion)
            {
                parts.Add($"Game version mismatch: save={SaveGameVersion}, running={RunningGameVersion}");
            }
            if (MissingMods.Count > 0)
            {
                parts.Add($"Missing mods: {string.Join(", ", MissingMods.ToArray())}");
            }
            if (ExtraMods.Count > 0)
            {
                parts.Add($"Extra mods loaded: {string.Join(", ", ExtraMods.ToArray())}");
            }
            return parts.Count == 0 ? "Compatible" : string.Join("\n", parts.ToArray());
        }
    }

    /// <summary>
    /// Reads the &lt;meta&gt; section of a .rws save file (without loading the whole thing)
    /// and checks mod-list compatibility against currently loaded mods.
    /// </summary>
    public static class SaveFileValidator
    {
        public static ValidationResult Validate(byte[] saveData)
        {
            var result = new ValidationResult
            {
                RunningGameVersion = VersionControl.CurrentVersionString
            };

            var saveMods = new List<string>();
            try
            {
                using (var ms = new MemoryStream(saveData))
                using (var reader = XmlReader.Create(ms, new XmlReaderSettings { IgnoreWhitespace = true }))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element) continue;

                        if (reader.Name == "gameVersion")
                        {
                            result.SaveGameVersion = reader.ReadElementContentAsString();
                        }
                        else if (reader.Name == "modIds")
                        {
                            // Read <li> children until we hit the end of this element.
                            using (var sub = reader.ReadSubtree())
                            {
                                while (sub.Read())
                                {
                                    if (sub.NodeType == XmlNodeType.Element && sub.Name == "li")
                                    {
                                        saveMods.Add(sub.ReadElementContentAsString());
                                    }
                                }
                            }
                            break; // modIds comes right after gameVersion; we're done.
                        }
                    }
                }
            }
            catch
            {
                // Partial reads are fine; return what we have.
            }

            var runningMods = LoadedModManager.RunningMods.Select(m => m.PackageId.ToLowerInvariant()).ToList();
            var saveModsLower = saveMods.Select(m => m.ToLowerInvariant()).ToList();

            foreach (var mod in saveModsLower)
            {
                if (!runningMods.Contains(mod)) result.MissingMods.Add(mod);
            }
            foreach (var mod in runningMods)
            {
                if (!saveModsLower.Contains(mod)) result.ExtraMods.Add(mod);
            }

            return result;
        }
    }
}
