using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Erzeugt gepatchte Kopien der BP-Assemblies in einem externen Verzeichnis und baut die
    /// AppDomain-Konfiguration. Die Originaldateien im Blue-Prism-Installationsverzeichnis
    /// werden nie veraendert.
    /// </summary>
    public static class PatchPreparer
    {
        public static List<PatchArtifact> Prepare(string bpDir, string patchDir, List<PatchRule> rules, Action<string> log)
        {
            return Prepare(bpDir, patchDir, rules, log, null, null);
        }

        /// <summary>
        /// Erzeugt die gepatchten Kopien. stats (optional) zaehlt, wie viele Regeln
        /// wirklich angewendet wurden - damit der Launcher einen Versions-Fehlschlag
        /// erkennt, statt Blue Prism wirkungslos zu starten.
        /// outputDir (optional) legt fest, wohin die gepatchten Dateien geschrieben
        /// werden (Vorgabe: patchDir). Liegt das Patch-Verzeichnis auf einem
        /// Netzlaufwerk, wird lokal geschrieben - dann muss die Freigabe nicht
        /// beschreibbar sein.
        /// </summary>
        public static List<PatchArtifact> Prepare(string bpDir, string patchDir, List<PatchRule> rules, Action<string> log, PatchStats stats, string outputDir)
        {
            var prepared = new List<PatchArtifact>();
            if (rules == null || rules.Count == 0) return prepared;
            var targetDir = Path.Combine(string.IsNullOrEmpty(outputDir) ? patchDir : outputDir, "patched");
            Directory.CreateDirectory(targetDir);
            foreach (var group in rules.Where(r => r.TargetAssembly != null).GroupBy(r => r.TargetAssembly))
            {
                var original = Path.Combine(bpDir, group.Key + ".dll");
                if (!File.Exists(original)) { log?.Invoke("Prepare: Original fehlt " + original); continue; }
                var originalName = System.Reflection.AssemblyName.GetAssemblyName(original);
                var bytes = File.ReadAllBytes(original);
                var groupStats = new PatchStats();
                var patched = PatchEngine.Apply(bytes, group.ToList(), m => log?.Invoke(m), groupStats);
                stats?.Merge(groupStats);
                var outPath = Path.Combine(targetDir, group.Key + ".dll");
                File.WriteAllBytes(outPath, patched);
                log?.Invoke("Prepare: " + group.Key + " -> " + outPath + " (" + bytes.Length + " -> " + patched.Length + " Bytes, "
                    + groupStats.Applied + " Regel(n) angewendet, " + groupStats.Skipped + " uebersprungen)");
                prepared.Add(new PatchArtifact
                {
                    OriginalName = group.Key,
                    OriginalVersion = originalName.Version.ToString(),
                    NewName = group.Key,
                    FilePath = outPath,
                });
            }
            return prepared;
        }

        public static string BuildConfig(string bpConfigPath, IEnumerable<PatchArtifact> artifacts, string outConfigPath)
        {
            XDocument doc;
            if (!string.IsNullOrEmpty(bpConfigPath) && File.Exists(bpConfigPath))
                doc = XDocument.Load(bpConfigPath);
            else
                doc = new XDocument(new XElement("configuration"));

            var root = doc.Root;
            var runtime = root.Element("runtime");
            if (runtime == null)
            {
                runtime = new XElement("runtime");
                root.Add(runtime);
            }

            var asmNs = XNamespace.Get("urn:schemas-microsoft-com:asm.v1");
            var binding = new XElement(asmNs + "assemblyBinding");
            foreach (var a in artifacts)
            {
                binding.Add(new XElement(asmNs + "dependentAssembly",
                    new XElement(asmNs + "assemblyIdentity",
                        new XAttribute("name", a.OriginalName),
                        new XAttribute("publicKeyToken", "null"),
                        new XAttribute("culture", "neutral")),
                    new XElement(asmNs + "bindingRedirect",
                        new XAttribute("oldVersion", "0.0.0.0-" + a.OriginalVersion),
                        new XAttribute("newVersion", a.OriginalVersion),
                        new XAttribute("newName", a.NewName))));
            }
            runtime.Add(binding);

            var dir = Path.GetDirectoryName(outConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            doc.Save(outConfigPath);
            return outConfigPath;
        }
    }
}