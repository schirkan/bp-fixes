using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Baut eine Shadow-Anwendungsbasis ausserhalb der Blue-Prism-Installation:
    /// - Verzeichnisse: Junction (mklink /J, kein Admin-Recht noetig)
    /// - Dateien: Hardlink (mklink /H), Fallback Kopie
    /// - Gepatchte Assemblies: echte Kopie im Shadow -> das Probing der CLR bevorzugt sie
    ///   gegenueber der Originalinstallation.
    /// </summary>
    public static class ShadowBuilder
    {
        public static string Prepare(string bpDir, string shadowDir, IDictionary<string, string> patchedByFileName, Action<string> log)
        {
            Directory.CreateDirectory(shadowDir);

            foreach (var dir in Directory.GetDirectories(bpDir))
            {
                var name = Path.GetFileName(dir);
                var link = Path.Combine(shadowDir, name);
                if (Directory.Exists(link) || File.Exists(link)) continue;
                if (RunMklink("/J", link, dir)) log?.Invoke("Shadow: Junktion " + name);
                else log?.Invoke("Shadow: Verzeichnis nicht verknuepft: " + name);
            }

            foreach (var file in Directory.GetFiles(bpDir))
            {
                var name = Path.GetFileName(file);
                var link = Path.Combine(shadowDir, name);
                if (File.Exists(link)) continue;
                string patchedSource;
                if (patchedByFileName != null && patchedByFileName.TryGetValue(name, out patchedSource) && File.Exists(patchedSource))
                {
                    File.Copy(patchedSource, link, true);
                    log?.Invoke("Shadow: gepatchte Assembly " + name);
                    continue;
                }
                if (!RunMklink("/H", link, file))
                {
                    try { File.Copy(file, link, true); }
                    catch (Exception ex) { log?.Invoke("Shadow: Datei nicht verknuepfbar: " + name + " (" + ex.Message + ")"); }
                }
            }
            return shadowDir;
        }

        private static bool RunMklink(string type, string link, string target)
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c mklink " + type + " \"" + link + "\" \"" + target + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using (var proc = Process.Start(psi))
                {
                    proc.WaitForExit(15000);
                    return proc.ExitCode == 0;
                }
            }
            catch { return false; }
        }
    }
}