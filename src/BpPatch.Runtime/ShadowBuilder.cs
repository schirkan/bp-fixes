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
                string patchedSource = null;
                bool isPatched = patchedByFileName != null
                    && patchedByFileName.TryGetValue(name, out patchedSource)
                    && File.Exists(patchedSource);

                if (isPatched)
                {
                    // Wichtig: die gepatchte Fassung muss immer im Shadow liegen, sonst
                    // laedt die CLR beim Probing die Originaldatei und kein Hook wird
                    // ausgefuehrt. Ein vorhandener Eintrag wird zuerst geloescht -
                    // bei einem Hardlink entfernt das nur den Link, die Originaldatei
                    // in der Blue-Prism-Installation bleibt unangetastet.
                    if (File.Exists(link))
                    {
                        try
                        {
                            File.Delete(link);
                            log?.Invoke("Shadow: vorhandenen Eintrag fuer " + name + " entfernt (Hardlink geloescht, Original unveraendert)");
                        }
                        catch (Exception ex)
                        {
                            log?.Invoke("Shadow: Eintrag fuer " + name + " nicht loeschbar: " + ex.Message);
                        }
                    }
                    try
                    {
                        File.Copy(patchedSource, link, true);
                        // Die "Mark of the Web" nicht mitkopieren - sonst verweigert
                        // .NET spaeter das Laden dieser Datei.
                        PathUtil.Unblock(link);
                        log?.Invoke("Shadow: gepatchte Assembly " + name + " (Quelle " + Path.GetFileName(patchedSource) + ")");
                    }
                    catch (Exception ex)
                    {
                        log?.Invoke("Shadow: gepatchte Assembly " + name + " nicht kopierbar: " + ex.Message);
                    }
                    continue;
                }

                if (File.Exists(link)) continue;
                if (!RunMklink("/H", link, file))
                {
                    try { File.Copy(file, link, true); }
                    catch (Exception ex) { log?.Invoke("Shadow: Datei nicht verknuepfbar: " + name + " (" + ex.Message + ")"); }
                }
            }
            VerifyPatchedCopies(shadowDir, patchedByFileName, log);
            return shadowDir;
        }

        /// <summary>
        /// Prueft, ob die gepatchten Assemblies wirklich im Shadow liegen (Hashvergleich).
        /// Andernfalls laedt die CLR die Originaldatei und es wird kein einziger Hook
        /// ausgefuehrt - genau das war die Ursache fuer "der Fix wird gar nicht geladen".
        /// </summary>
        private static void VerifyPatchedCopies(string shadowDir, IDictionary<string, string> patchedByFileName, Action<string> log)
        {
            if (patchedByFileName == null) return;
            foreach (var kv in patchedByFileName)
            {
                string shadowFile = Path.Combine(shadowDir, kv.Key);
                if (!File.Exists(shadowFile))
                {
                    log?.Invoke("PRUEFUNG FEHLGESCHLAGEN: " + kv.Key + " fehlt im Shadow - die Originaldatei wuerde geladen!");
                    continue;
                }
                string a = HashOf(kv.Value);
                string b = HashOf(shadowFile);
                if (a == b && a != null)
                    log?.Invoke("PRUEFUNG OK: " + kv.Key + " im Shadow entspricht der gepatchten Fassung");
                else
                    log?.Invoke("PRUEFUNG FEHLGESCHLAGEN: " + kv.Key + " im Shadow weicht von der gepatchten Fassung ab - die Originaldatei wuerde geladen!");
            }
        }

        private static string HashOf(string path)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var fs = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
            }
            catch { return null; }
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