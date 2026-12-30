using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace BpTools
{
    /// <summary>
    /// BpTools - Kommandozeilenwerkzeug fuer das Blue-Prism-Patchprojekt.
    ///
    /// Ersetzt die PowerShell-Skripte fuer alle Aufgaben, die auch auf einem
    /// Zielsystem ohne PowerShell auskommen muessen:
    ///
    ///   deploy     - Deployment-Ordner auf ein Zielsystem kopieren (inkl. Config!)
    ///   run        - Blue Prism ueber den Patch-Launcher starten
    ///   uia-test   - GUI-Test (Anmeldung, Studio-Tab, Filter, Tabwechsel, Fix 08)
    ///   measure    - Vergleichsmessung Fix 01 (optimiert vs. Originalpfad)
    ///
    /// Bewusst in C#/.NET Framework 4.8: das ist die Runtime, die Blue Prism ohnehin
    /// braucht - es gibt damit keine zusaetzliche Abhaengigkeit auf dem Zielsystem.
    ///
    /// Aufruf:
    ///   BpTools.exe deploy   --target C:\BP-Patches [--bp-dir "..."] [--patch-dir "..."]
    ///   BpTools.exe run      [--plan combined|fix-02|demo] [--bp-dir "..."] [--prepare-only]
    ///   BpTools.exe uia-test [--filter system] [--editor-only] [--baseline] [--log "..."]
    ///   BpTools.exe measure  [--filter system]
    /// </summary>
    internal static class Program
    {
        private const string DefaultBpDir = @"C:\Program Files\Blue Prism Limited\Blue Prism Automate";

        /// <summary>Projektwurzel (enthaelt patches/, config/, artifacts/).</summary>
        private static string ProjectRoot
        {
            get
            {
                // BpTools.exe liegt in artifacts\patchdir - drei Ebenen hoch ist die Wurzel.
                var dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                var probe = new DirectoryInfo(dir);
                for (int i = 0; i < 4 && probe != null; i++)
                {
                    if (Directory.Exists(Path.Combine(probe.FullName, "patches"))) return probe.FullName;
                    probe = probe.Parent;
                }
                return dir;
            }
        }

        private static string PatchDir
        {
            get { return Path.Combine(ProjectRoot, "artifacts", "patchdir"); }
        }

        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0 || IsHelp(args[0]))
                {
                    PrintUsage();
                    return args.Length == 0 ? 1 : 0;
                }

                string command = args[0].ToLowerInvariant();
                var options = ParseOptions(args, 1);

                switch (command)
                {
                    case "deploy": return Deploy(options);
                    case "run": return Run(options);
                    case "demo": return Demo(options);
                    case "uia-test": return UiaTest(options);
                    case "measure": return Measure(options);
                    default:
                        Console.Error.WriteLine("Unbekannter Befehl: " + command);
                        PrintUsage();
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FEHLER: " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 9;
            }
        }

        private static bool IsHelp(string arg)
        {
            return arg == "-h" || arg == "--help" || arg == "help" || arg == "/?";
        }

        private static void PrintUsage()
        {
            Console.WriteLine("BpTools - Werkzeuge fuer die Blue-Prism-Patches (Projekt " + ProjectRoot + ")");
            Console.WriteLine();
            Console.WriteLine("  deploy    [--target <dir>] [--bp-dir <dir>] [--patch-dir <dir>]");
            Console.WriteLine("            Kopiert Launcher, Runtime, dnlib, Patch-Plan und die zentrale");
            Console.WriteLine("            Config in einen Deployment-Ordner und legt ein Startskript an.");
            Console.WriteLine();
            Console.WriteLine("  run       [--bp-dir <dir>] [--patch-dir <dir>] [--prepare-only]");
            Console.WriteLine("            Startet Blue Prism ueber den Patch-Launcher mit dem combined-Plan.");
            Console.WriteLine("            Welche Fixes greifen, entscheidet die zentrale Config (Feature-Flags).");
            Console.WriteLine();
            Console.WriteLine("  demo      [--bp-dir <dir>] [--patch-dir <dir>]");
            Console.WriteLine("            Nachweis-Harness: startet BpPatch.Demo.exe statt Blue Prism.");
            Console.WriteLine();
            Console.WriteLine("  uia-test  [--filter <text>] [--log <datei>] [--timeout <sekunden>]");
            Console.WriteLine("            [--baseline] [--editor-only] [--patch-dir <dir>]");
            Console.WriteLine("            Startet Blue Prism und fuehrt den UI-Automation-Test aus.");
            Console.WriteLine("            Laeuft in der interaktiven Sitzung (der Desktop wird gebraucht).");
            Console.WriteLine();
            Console.WriteLine("  measure   [--filter <text>] [--patch-dir <dir>]");
            Console.WriteLine("            Vergleichsmessung Fix 01: optimierter Filterlauf vs. Originalpfad.");
        }

        /// <summary>
        /// Parst die Optionen. Bekannte Schalter (--prepare-only, --baseline, --editor-only)
        /// liefern true, alles andere wird als --name wert gelesen.
        /// </summary>
        private static Dictionary<string, string> ParseOptions(string[] args, int start)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = start; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--", StringComparison.Ordinal))
                {
                    // Positionaler Wert (z. B. der Planname)
                    if (!result.ContainsKey("plan")) result["plan"] = a;
                    continue;
                }

                string name = a.Substring(2);
                string value = null;
                int eq = name.IndexOf('=');
                if (eq >= 0)
                {
                    value = name.Substring(eq + 1);
                    name = name.Substring(0, eq);
                }
                else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    value = args[++i];
                }

                result[name] = value ?? "true";
            }
            return result;
        }

        private static string Get(Dictionary<string, string> options, string name, string fallback)
        {
            string value;
            if (options.TryGetValue(name, out value) && !string.IsNullOrEmpty(value)) return value;
            return fallback;
        }

        private static bool Flag(Dictionary<string, string> options, string name)
        {
            string value;
            if (!options.TryGetValue(name, out value)) return false;
            return value == "true" || value == "1" || value.ToLowerInvariant() == "yes";
        }

        // ------------------------------------------------------------------
        // deploy
        // ------------------------------------------------------------------

        /// <summary>
        /// Kopiert den Deployment-Ordner auf ein Zielsystem. Wichtig: die zentrale
        /// Config (bp-patch.config.json) muss mit - sonst koennen die Feature-Flags
        /// dort nicht abgeschaltet werden.
        /// </summary>
        private static int Deploy(Dictionary<string, string> options)
        {
            string source = Get(options, "patch-dir", PatchDir);
            string target = Get(options, "target", @"C:\BP-Patches");
            string bpDir = Get(options, "bp-dir", DefaultBpDir);

            if (!Directory.Exists(source))
            {
                Console.Error.WriteLine("Patch-Verzeichnis nicht gefunden: " + source);
                return 2;
            }

            Console.WriteLine("=== Deployment nach " + target + " ===");
            Directory.CreateDirectory(target);

            // Die Dateien, die ein Zielsystem braucht. bp-patch.config.json ist
            // Pflicht - ohne sie gelten nur die Defaults und die Flags sind nicht
            // abschaltbar.
            string[] files =
            {
                "BpLauncher.exe",
                "BpPatch.Runtime.dll",
                "BpPatch.Demo.exe",
                "BpPatch.Test.exe",
                "BpPatch.UiaTest.exe",
                "BpTools.exe",
                "dnlib.dll",
                "patch.json",
                "bp-patch.config.json"
            };

            int copied = 0;
            int missing = 0;
            foreach (string file in files)
            {
                string from = Path.Combine(source, file);
                if (!File.Exists(from))
                {
                    Console.WriteLine("  fehlt (uebersprungen): " + file);
                    missing++;
                    continue;
                }
                File.Copy(from, Path.Combine(target, file), true);
                Console.WriteLine("  kopiert: " + file);
                copied++;
            }

            if (!File.Exists(Path.Combine(target, "bp-patch.config.json")))
            {
                Console.Error.WriteLine("FEHLER: bp-patch.config.json wurde nicht kopiert -");
                Console.Error.WriteLine("       die Feature-Flags waeren auf dem Zielsystem nicht abschaltbar.");
                return 3;
            }

            // Startskript: Blue Prism ueber den Launcher starten.
            string bat = Path.Combine(target, "Start-BluePrism-gepatcht.cmd");
            // Wichtig: %~dp0 endet auf einem Backslash. In Anfuehrungszeichen
            // maskiert dieser das schliessende Anfuehrungszeichen - der Pfad
            // enthielte dann ein '"' und der Start scheitert mit "Illegales
            // Zeichen im Pfad". Deshalb %~dp0. (mit Punkt) verwenden: der Pfad
            // bleibt dadurch in Anfuehrungszeichen unbeschaedigt.
            string batText =
                "@echo off" + Environment.NewLine +
                "rem Startet Blue Prism ueber den Patch-Launcher (kein Eingriff in die Installation)" + Environment.NewLine +
                "\"%~dp0BpLauncher.exe\" --bp-dir \"" + bpDir + "\" --patch-dir \"%~dp0.\" --plan \"%~dp0patch.json\"" + Environment.NewLine;
            File.WriteAllText(bat, batText, Encoding.ASCII);

            Console.WriteLine();
            Console.WriteLine("Startskript: " + bat);
            Console.WriteLine("Dateien kopiert: " + copied + (missing > 0 ? " (fehlend: " + missing + ")" : ""));
            Console.WriteLine("Hinweis: Beim ersten Start wird der Shadow-Ordner (Junctions/Hardlinks) angelegt.");
            return 0;
        }

        // ------------------------------------------------------------------
        // run
        // ------------------------------------------------------------------

        /// <summary>
        /// Startet Blue Prism ueber den Patch-Launcher. Der Patch-Plan wird vorher in
        /// den Deployment-Ordner kopiert (der Launcher liest genau dort die Config).
        /// </summary>
        private static int Run(Dictionary<string, string> options)
        {
            // Es gibt nur einen Plan: "combined" (alle Fixes). Welche Fixes tatsaechlich
            // greifen, entscheidet die zentrale Config (Feature-Flags) - die wirkt schon
            // beim Patchen: eine Regel mit ausgeschaltetem Flag wird nicht angewendet.
            if (options.ContainsKey("plan"))
                Console.WriteLine("Hinweis: es gibt nur den combined-Plan - die Auswahl ueber die Feature-Flags in der zentralen Config steuert, welche Fixes greifen.");

            string patchDir = Get(options, "patch-dir", PatchDir);
            string bpDir = Get(options, "bp-dir", DefaultBpDir);
            bool prepareOnly = Flag(options, "prepare-only");

            string plan = CombinedPlan(patchDir);
            if (plan == null)
            {
                Console.Error.WriteLine("Patch-Plan nicht gefunden (combined).");
                return 2;
            }

            return StartWithPlan(options, plan, patchDir, bpDir, prepareOnly, false);
        }

        /// <summary>
        /// Der Demo-Modus: Nachweis-Harness statt Blue Prism. Er patcht
        /// Internationalisation.dll und zeigt, dass der Hook aus dem externen Plugin
        /// laeuft. Er ist kein Fix und hat deshalb einen eigenen Befehl.
        /// </summary>
        private static int Demo(Dictionary<string, string> options)
        {
            string patchDir = Get(options, "patch-dir", PatchDir);
            string bpDir = Get(options, "bp-dir", DefaultBpDir);
            bool prepareOnly = Flag(options, "prepare-only");

            string plan = Path.Combine(ProjectRoot, "patches", "demo-trace", "patch.json");
            if (!File.Exists(plan))
            {
                Console.Error.WriteLine("Demo-Plan nicht gefunden: " + plan);
                return 2;
            }

            return StartWithPlan(options, plan, patchDir, bpDir, prepareOnly, true);
        }

        /// <summary>
        /// Startet den Launcher mit dem given Plan.
        /// </summary>
        private static int StartWithPlan(Dictionary<string, string> options, string plan,
                                         string patchDir, string bpDir, bool prepareOnly, bool demo)
        {
            // Die zentrale Config bereitstellen - eine vorhandene Datei bleibt unveraendert.
            string cfgTemplate = Path.Combine(ProjectRoot, "config", "bp-patch.config.json");
            string cfgTarget = Path.Combine(patchDir, "bp-patch.config.json");
            if (File.Exists(cfgTemplate) && !File.Exists(cfgTarget))
                File.Copy(cfgTemplate, cfgTarget, true);

            string planTarget = Path.Combine(patchDir, "patch.json");
            // Auf dem Zielsystem ist der Plan schon da - dann nicht kopieren
            // (die Datei waere gesperrt, weil der Launcher sie gerade laesst).
            if (!string.Equals(Path.GetFullPath(plan), Path.GetFullPath(planTarget),
                               StringComparison.OrdinalIgnoreCase))
                File.Copy(plan, planTarget, true);

            Console.WriteLine("=== Blue Prism ueber den Patch-Launcher starten ===");
            Console.WriteLine("Plan     : " + plan);
            Console.WriteLine("PatchDir : " + patchDir);
            Console.WriteLine("BP-Dir   : " + bpDir);
            Console.WriteLine();

            var args = new List<string> { "--bp-dir", bpDir, "--patch-dir", patchDir, "--plan", planTarget };
            if (prepareOnly) args.Add("--prepare-only");

            // Der Demo-Plan startet nicht Blue Prism, sondern den Nachweis-Harness
            // BpPatch.Demo.exe - der Launcher bekommt dafuer "--entry" und die
            // Passthrough-Argumente.
            if (demo)
            {
                args.Add("--entry");
                args.Add("BpPatch.Demo.exe");
                args.Add("--");
                args.Add(bpDir);
                args.Add(patchDir);
                args.Add(planTarget);
            }

            int exitCode = RunLauncher(patchDir, args.ToArray(), null, null);
            Console.WriteLine("Launcher ExitCode: " + exitCode);

            if (prepareOnly)
            {
                Console.WriteLine("Prepare-only: keine Anwendung gestartet.");
                return exitCode;
            }

            if (demo)
            {
                Console.WriteLine();
                Console.WriteLine("=== Ergebnis (letzte DEMO-Zeile aus bp-patch.log) ===");
                PrintLogExcerpt(patchDir, "DEMO \\|", 1);
                Console.WriteLine();
                Console.WriteLine("Erwartet: IsUnicode=False (gepatcht) und Location ...\\shadow\\Internationalisation.dll");
            }
            else
            {
                PrintLogExcerpt(patchDir, "StudioFilter", 15);
            }
            return exitCode;
        }

        /// <summary>
        /// Der combined-Plan. Im Projekt liegt er unter patches/combined/patch.json,
        /// auf dem Zielsystem als patch.json neben dem Launcher.
        /// </summary>
        private static string CombinedPlan(string patchDir)
        {
            string combined = Path.Combine(ProjectRoot, "patches", "combined", "patch.json");
            if (File.Exists(combined)) return combined;

            string local = Path.Combine(patchDir, "patch.json");
            if (File.Exists(local)) return local;

            return null;
        }
        // ------------------------------------------------------------------
        // uia-test
        // ------------------------------------------------------------------

        /// <summary>
        /// Startet Blue Prism ueber den Launcher und fuehrt danach den
        /// UI-Automation-Test aus. Der Test braucht den Desktop - er muss in der
        /// interaktiven Sitzung laufen.
        /// </summary>
        private static int UiaTest(Dictionary<string, string> options)
        {
            string patchDir = Get(options, "patch-dir", PatchDir);
            string bpDir = Get(options, "bp-dir", DefaultBpDir);
            string filter = Get(options, "filter", "system").Trim().Trim('\'').Trim('"');
            bool baseline = Flag(options, "baseline");
            bool editorOnly = Flag(options, "editor-only");
            int timeout = 600;
            int.TryParse(Get(options, "timeout", "600"), out timeout);
            string logPath = Get(options, "log", Path.Combine(patchDir, "uia-test.log"));

            // Der Vergleichslauf schaltet den Filter auf den Originalpfad.
            if (baseline) Environment.SetEnvironmentVariable("BP_PATCH_BASELINE", "1");
            else Environment.SetEnvironmentVariable("BP_PATCH_BASELINE", null);

            try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }

            var log = new TestLog(logPath);
            log.Write("UIA-Test startet");

            // 1) Patchplan in den Deployment-Ordner legen
            string plan = Path.Combine(ProjectRoot, "patches", "combined", "patch.json");
            if (!File.Exists(plan))
            {
                log.Write("FEHLER: Patch-Plan nicht gefunden: " + plan);
                return 2;
            }
            File.Copy(plan, Path.Combine(patchDir, "patch.json"), true);
            log.Write("Patchplan: " + plan);

            // 2) Blue Prism ueber den Launcher starten
            string launcher = Path.Combine(patchDir, "BpLauncher.exe");
            if (!File.Exists(launcher))
            {
                log.Write("FEHLER: Launcher nicht gefunden: " + launcher);
                return 3;
            }
            string launcherOut = Path.Combine(patchDir, "uia-launcher-out.txt");
            string launcherErr = Path.Combine(patchDir, "uia-launcher-err.txt");

            var launcherArgs = new[]
            {
                "--bp-dir", bpDir,
                "--patch-dir", patchDir,
                "--plan", Path.Combine(patchDir, "patch.json")
            };

            var proc = new Process
            {
                StartInfo = new ProcessStartInfo(launcher, QuoteArgs(launcherArgs))
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                EnableRaisingEvents = true
            };

            var outLines = new List<string>();
            proc.OutputDataReceived += (s, e) => { if (e.Data != null) { lock (outLines) outLines.Add(e.Data); } };
            proc.ErrorDataReceived += (s, e) => { if (e.Data != null) { lock (outLines) outLines.Add("ERR " + e.Data); } };

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            log.Write("Launcher gestartet, PID " + proc.Id);

            // 3) Auf das Blue-Prism-Fenster warten
            IntPtr window = IntPtr.Zero;
            string windowName = null;
            var deadline = DateTime.UtcNow.AddSeconds(timeout);
            while (DateTime.UtcNow < deadline)
            {
                if (proc.HasExited) { log.Write("Launcher beendet, ExitCode " + proc.ExitCode); break; }
                window = WindowFinder.FindByProcessId(proc.Id);
                if (window != IntPtr.Zero)
                {
                    windowName = WindowFinder.GetName(window);
                    break;
                }
                Thread.Sleep(800);
            }
            if (window == IntPtr.Zero)
            {
                log.Write("FEHLER: kein Blue-Prism-Fenster gefunden");
                string[] captured;
                lock (outLines) captured = outLines.ToArray();
                log.Write("Launcher-Ausgabe: " + string.Join(" | ", captured));
                TryKill(proc);
                return 3;
            }
            log.Write("Fenster gefunden: " + windowName);

            // 4) UI-Automation-Test
            string uia = Path.Combine(patchDir, "BpPatch.UiaTest.exe");
            string cred = Path.Combine(ProjectRoot, "context", "credentials.md");
            string uiaLog = Path.Combine(patchDir, "uia-test-detail.log");

            var testArgs = new List<string>();
            if (editorOnly) testArgs.Add("--editor-only");
            else
            {
                testArgs.Add("--scenario");
                testArgs.Add("--filter");
                testArgs.Add(filter);
            }
            testArgs.Add("--log");
            testArgs.Add(uiaLog);
            if (File.Exists(cred))
            {
                testArgs.Add("--credentials");
                testArgs.Add(cred);
            }
            log.Write("UIA-Test: " + string.Join(" ", testArgs));

            int exitCode = 4;
            try
            {
                var testProc = Process.Start(new ProcessStartInfo(uia, QuoteArgs(testArgs.ToArray()))
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                });
                string stdout = testProc.StandardOutput.ReadToEnd();
                string stderr = testProc.StandardError.ReadToEnd();
                testProc.WaitForExit();
                exitCode = testProc.ExitCode;

                foreach (string line in stdout.Split('\n'))
                    if (!string.IsNullOrEmpty(line)) log.Write(line.TrimEnd('\r'));
                if (!string.IsNullOrEmpty(stderr))
                    log.Write("UIA-Test stderr: " + stderr.Trim());
            }
            catch (Exception ex)
            {
                log.Write("UIA-Test nicht startbar: " + ex.Message);
            }
            log.Write("UIA-Test ExitCode: " + exitCode);
            if (baseline) log.Write("Vergleichslauf aktiv (BP_PATCH_BASELINE=1) - der Filter lief ueber den Originalpfad.");

            // 5) Blue Prism beenden (sonst bleibt BpPatch.Runtime.dll gesperrt)
            TryKill(proc);
            log.Write("Blue Prism beendet");

            // 6) Patch-Log auswerten (Beweis, dass die Hooks gelaufen sind)
            PrintLogExcerpt(patchDir, "StudioFilter|StudioFilterPerf|ControlRoomPerf|MainWindowTitle|Resolver|PRUEFUNG", 40, log);

            return exitCode;
        }

        // ------------------------------------------------------------------
        // measure
        // ------------------------------------------------------------------

        /// <summary>
        /// Vergleichsmessung Fix 01: derselbe Filterlauf auf demselben Baum, einmal
        /// optimiert, einmal ueber den Originalpfad (BP_PATCH_BASELINE=1).
        /// </summary>
        private static int Measure(Dictionary<string, string> options)
        {
            string patchDir = Get(options, "patch-dir", PatchDir);
            string filter = Get(options, "filter", "system").Trim().Trim('\'').Trim('"');
            string patchLog = Path.Combine(patchDir, "bp-patch.log");

            var results = new List<string>();
            foreach (var run in new[] { new { Name = "optimiert", Baseline = false }, new { Name = "baseline", Baseline = true } })
            {
                Console.WriteLine();
                Console.WriteLine("=== Lauf: " + run.Name + " ===");

                try { if (File.Exists(patchLog)) File.Delete(patchLog); } catch { }

                var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "filter", filter },
                    { "patch-dir", patchDir },
                    { "timeout", Get(options, "timeout", "600") }
                };
                if (run.Baseline) opts["baseline"] = "true";

                UiaTest(opts);

                string dest = Path.Combine(patchDir, "measure-" + run.Name + ".log");
                if (File.Exists(patchLog))
                {
                    File.Copy(patchLog, dest, true);
                    foreach (string line in File.ReadAllLines(patchLog))
                        if (line.Contains("StudioFilterPerf.")) Console.WriteLine(line);
                }
                results.Add(run.Name);
            }

            Console.WriteLine();
            Console.WriteLine("=== Auswertung (Filterlauf-Dauern) ===");
            foreach (string name in results)
            {
                string file = Path.Combine(patchDir, "measure-" + name + ".log");
                if (!File.Exists(file)) { Console.WriteLine(name + ": keine Messdaten"); continue; }
                var times = new List<int>();
                foreach (string line in File.ReadAllLines(file))
                {
                    // Nur die Filterlauf-Zeilen zaehlen - der Patch-Log enthaelt auch
                    // ControlRoomPerf-Zeilen, die sonst das Ergebnis verfaelschen.
                    if (!line.Contains("StudioFilterPerf.")) continue;
                    int idx = line.IndexOf("Dauer=", StringComparison.Ordinal);
                    if (idx < 0) continue;
                    int start = idx + 6;
                    int end = line.IndexOf(" ms", start, StringComparison.Ordinal);
                    if (end < 0) continue;
                    int value;
                    if (int.TryParse(line.Substring(start, end - start), out value)) times.Add(value);
                }
                if (times.Count == 0) { Console.WriteLine(name + ": keine Zeiten"); continue; }
                times.Sort();
                Console.WriteLine(name + ": Laeufe=" + times.Count
                    + " min=" + times[0]
                    + " median=" + times[times.Count / 2]
                    + " max=" + times[times.Count - 1] + " ms");
            }
            return 0;
        }

        // ------------------------------------------------------------------
        // Hilfsfunktionen
        // ------------------------------------------------------------------

        /// <summary>
        /// Startet den Launcher und wartet auf sein Ende. Die Ausgabe des Launchers
        /// wird immer eingefangen und hier ausgegeben - sonst geht sie verloren,
        /// weil der Launcher sich selbst an die Elternkonsole anhaengt.
        /// </summary>
        private static int RunLauncher(string patchDir, string[] args, string outPath, string errPath)
        {
            string launcher = Path.Combine(patchDir, "BpLauncher.exe");
            if (!File.Exists(launcher))
            {
                Console.Error.WriteLine("Launcher nicht gefunden: " + launcher);
                return 3;
            }

            var startInfo = new ProcessStartInfo(launcher, QuoteArgs(args))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var proc = Process.Start(startInfo))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrEmpty(stdout))
                {
                    Console.Write(stdout);
                    if (outPath != null) File.WriteAllText(outPath, stdout);
                }
                if (!string.IsNullOrEmpty(stderr))
                {
                    Console.Error.Write(stderr);
                    if (errPath != null) File.WriteAllText(errPath, stderr);
                }

                return proc.ExitCode;
            }
        }

        /// <summary>Baut die Argumentliste mit Quotes (Pfade enthalten Leerzeichen).</summary>
        private static string QuoteArgs(string[] args)
        {
            var sb = new StringBuilder();
            foreach (string a in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                if (a.Contains(" ")) sb.Append('"').Append(a).Append('"');
                else sb.Append(a);
            }
            return sb.ToString();
        }

        private static void TryKill(Process proc)
        {
            try
            {
                if (proc != null && !proc.HasExited) proc.Kill();
            }
            catch { }
        }

        /// <summary>Gibt die letzten Logzeilen aus, die eines der Muster treffen.</summary>
        private static void PrintLogExcerpt(string patchDir, string pattern, int takeLast)
        {
            PrintLogExcerpt(patchDir, pattern, takeLast, null);
        }

        private static void PrintLogExcerpt(string patchDir, string pattern, int takeLast, TestLog log)
        {
            string logPath = Path.Combine(patchDir, "bp-patch.log");
            if (!File.Exists(logPath))
            {
                string message = "Kein Log gefunden: " + logPath;
                Console.WriteLine(message);
                if (log != null) log.Write(message);
                return;
            }

            var lines = File.ReadAllLines(logPath);
            var hits = lines.Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, pattern)).ToList();
            foreach (string line in hits.Skip(Math.Max(0, hits.Count - takeLast)))
            {
                Console.WriteLine(line);
                if (log != null) log.Write(line);
            }
        }
    }

    /// <summary>Schreibt gleichzeitig in die Konsole und in eine Logdatei.</summary>
    internal sealed class TestLog
    {
        private readonly string _path;

        public TestLog(string path)
        {
            _path = path;
        }

        public void Write(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " | " + message;
            Console.WriteLine(line);
            try
            {
                if (!string.IsNullOrEmpty(_path))
                    File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    /// <summary>Findet das Blue-Prism-Hauptfenster ueber die UI Automation.</summary>
    internal static class WindowFinder
    {
        public static IntPtr FindByProcessId(int processId)
        {
            try
            {
                var roots = System.Windows.Automation.AutomationElement.RootElement.FindAll(
                    System.Windows.Automation.TreeScope.Children,
                    System.Windows.Automation.Condition.TrueCondition);
                foreach (System.Windows.Automation.AutomationElement root in roots)
                {
                    try
                    {
                        if (root.Current.ProcessId == processId && !string.IsNullOrEmpty(root.Current.Name))
                            return new IntPtr(root.Current.NativeWindowHandle);
                    }
                    catch { }
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        public static string GetName(IntPtr handle)
        {
            try
            {
                var roots = System.Windows.Automation.AutomationElement.RootElement.FindAll(
                    System.Windows.Automation.TreeScope.Children,
                    System.Windows.Automation.Condition.TrueCondition);
                foreach (System.Windows.Automation.AutomationElement root in roots)
                {
                    try
                    {
                        if (new IntPtr(root.Current.NativeWindowHandle) == handle) return root.Current.Name;
                    }
                    catch { }
                }
            }
            catch { }
            return "?";
        }
    }
}
