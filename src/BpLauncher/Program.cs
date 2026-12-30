using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BpPatch.Runtime;

internal static class NativeConsole
{
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool AttachConsole(int dwProcessId);
}

namespace BpLauncher
{
    internal static class Program
    {
        private static string patchDirHint = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');

        private static void Log(string message)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "bplauncher-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " | " + message + Environment.NewLine); } catch { }
            try { File.AppendAllText(Path.Combine(patchDirHint, "bp-patch.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " | " + message + Environment.NewLine); } catch { }
        }

        /// <summary>
        /// Wichtig: der Einstiegspunkt muss im STA-Modus laufen. Die erzeugte AppDomain
        /// erbt den Apartment-Modus des erzeugenden Threads - laeuft der Launcher in MTA,
        /// laeuft auch Blue Prism in MTA und die Zwischenablage (OLE) schlaegt fehl
        /// (ThreadStateException beim Einfuegen des Passworts).
        /// </summary>
        [STAThread]
        private static int Main(string[] args)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "bplauncher-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " | Main betreten" + Environment.NewLine); } catch { }
            try { NativeConsole.AttachConsole(-1); } catch { }
            // Liegt der Launcher selbst auf einem Netzlaufwerk, kann die CLR seine
            // eigene Abhaengigkeit (BpPatch.Runtime, dnlib) nicht ueber das
            // App-Basis-Verzeichnis laden - .NET blockiert Assemblies aus
            // Remote-Quellen. Der Handler laedt sie deshalb lokal nach.
            // Wichtig: der Handler darf selbst keine BpPatch.Runtime-Typen
            // verwenden, sonst entsteht ein Zirkelbezug.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveLocalAssembly;
            try
            {
                return RunCore(args);
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "bplauncher-crash.log"), ex.ToString() + Environment.NewLine); } catch { }
                try { File.AppendAllText(Path.Combine(patchDirHint, "bp-patch.log"), "LAUNCHER-FEHLER | " + ex + Environment.NewLine); } catch { }
                return 99;
            }
        }

        private static int RunCore(string[] args)
        {
            string bpDir = null, patchDir = null, plan = null, entry = "Automate.exe";
            var rest = new List<string>();
            var passthrough = false;
            bool prepareOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (passthrough) { rest.Add(args[i]); continue; }
                switch (args[i])
                {
                    case "--": passthrough = true; break;
                    case "--bp-dir": bpDir = args[++i]; break;
                    case "--patch-dir": patchDir = args[++i]; break;
                    case "--plan": plan = args[++i]; break;
                    case "--entry": entry = args[++i]; break;
                    case "--prepare-only": prepareOnly = true; break;
                    default: rest.Add(args[i]); break;
                }
            }

            patchDir = patchDir ?? AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            plan = plan ?? Path.Combine(patchDir, "patch.json");
            if (bpDir == null) bpDir = DetectBpDir();
            if (bpDir == null || !Directory.Exists(bpDir))
            {
                Console.Error.WriteLine("Blue-Prism-Installationsverzeichnis nicht gefunden. Bitte --bp-dir angeben.");
                return 2;
            }

            var runtimeAssembly = Path.Combine(patchDir, "BpPatch.Runtime.dll");
            if (!File.Exists(runtimeAssembly))
            {
                Console.Error.WriteLine("BpPatch.Runtime.dll fehlt im Patch-Verzeichnis: " + patchDir);
                return 3;
            }

            // .NET verweigert das Laden einer Assembly, die als "Remote-Quelle" gilt.
            // Das ist der Fall bei Dateien auf einem Netzlaufwerk UND bei Dateien mit
            // "Mark of the Web" (Zone.Identifier) - letzteres entsteht, wenn das
            // Deployment aus einem ZIP stammt, und wandert beim Kopieren mit.
            // Deshalb liegt die Runtime immer lokal und ohne Markierung vor.
            bool remotePatchDir = PathUtil.IsRemotePath(patchDir);
            var workDir = BuildLocalWorkDir(patchDir, bpDir, remotePatchDir, Log);
            if (string.IsNullOrEmpty(workDir)) workDir = patchDir;
            var runtimeAssemblyLocal = Path.Combine(workDir, "BpPatch.Runtime.dll");
            if (!File.Exists(runtimeAssemblyLocal)) runtimeAssemblyLocal = runtimeAssembly;
            // Die Shadow-Anwendungsbasis ist die Basis der AppDomain - sie muss
            // lokal sein, sonst schlaegt das Probing der Blue-Prism-Assemblies fehl.
            var shadowDir = remotePatchDir ? Path.Combine(workDir, "shadow") : Path.Combine(patchDir, "shadow");

            // Die zentrale Config liegt neben dem Launcher (bzw. im Patch-Verzeichnis) und
            // steuert die Feature-Flags aller Fixes. Die Umgebungsvariable sorgt dafuer,
            // dass auch die Hooks in der AppDomain dieselbe Datei lesen.
            var configPath = FindConfig(patchDir);
            if (configPath != null)
            {
                Environment.SetEnvironmentVariable(BpPatchConfig.EnvVar, configPath);
                Log("Zentrale Config: " + configPath);
                Console.WriteLine("Zentrale Config: " + configPath);
            }
            else
            {
                Log("Keine zentrale Config gefunden - es gelten die Standardwerte (alle Fixes aktiv)");
                Console.WriteLine("Keine zentrale Config gefunden - Standardwerte (alle Fixes aktiv)");
            }

            var logPath = Path.Combine(patchDir, "bp-patch.log");
            // Die Hooks laufen in der AppDomain (Basis = Shadow-Verzeichnis). Ohne diese
            // Umgebungsvariable schreiben sie in eine andere Datei als der Launcher.
            Environment.SetEnvironmentVariable("BP_PATCH_LOG", logPath);
            var rules = PatchPlanLoader.Load(plan);
            Console.WriteLine("Regeln aus " + plan + ": " + rules.Count);

            // Versionsabgleich: der Patch-Plan nennt die Blue-Prism-Version, gegen die
            // er gebaut wurde. Passt sie nicht zur Zielinstallation, sind die Regeln
            // sehr wahrscheinlich wirkungslos (die obfuskierten Methodennamen
            // unterscheiden sich je Version).
            var planVersion = PatchPlanLoader.LoadPlan(plan).BpVersion;
            var expectedVersion = BpPatchConfig.GetStartupExpectedBpVersion() ?? planVersion;
            var detectedVersion = DetectBpVersion(bpDir);
            Log("Launcher: Blue-Prism-Version der Zielinstallation: " + (detectedVersion ?? "unbekannt")
                + (string.IsNullOrEmpty(expectedVersion) ? "" : " (Patch-Plan: " + expectedVersion + ")"));
            if (!string.IsNullOrEmpty(expectedVersion) && !string.IsNullOrEmpty(detectedVersion)
                && !VersionsMatch(expectedVersion, detectedVersion))
            {
                var msg = "ACHTUNG: Die Zielinstallation hat Blue Prism " + detectedVersion
                    + ", der Patch-Plan wurde gegen " + expectedVersion + " gebaut."
                    + " Die Fixes greifen moeglicherweise nicht.";
                Log("Launcher: " + msg);
                Console.Error.WriteLine(msg);
            }

            Log("Launcher: Patch-Vorbereitung startet");
            var stats = new PatchStats();
            // Liegt das Patch-Verzeichnis auf einem Netzlaufwerk, werden die gepatchten
            // Assemblies lokal geschrieben - die Freigabe muss dann nicht beschreibbar sein.
            var patchOutputDir = remotePatchDir ? workDir : patchDir;
            var artifacts = PatchPreparer.Prepare(bpDir, patchDir, rules, m => Console.WriteLine("[BP-PATCH] " + m), stats, patchOutputDir);
            Log("Launcher: Patch-Vorbereitung fertig (" + artifacts.Count + ")");
            Log("Launcher: Regeln angewendet=" + stats.Applied + " uebersprungen=" + stats.Skipped);
            Console.WriteLine("[BP-PATCH] Regeln angewendet: " + stats.Applied + ", uebersprungen: " + stats.Skipped);
            foreach (var detail in stats.SkippedDetails)
            {
                Console.WriteLine("[BP-PATCH]   uebersprungen: " + detail);
                Log("Launcher: Regel uebersprungen: " + detail);
            }
            // Teilweise passende Regeln: die nicht passenden Fixes bleiben
            // wirkungslos. Das muss sichtbar sein - nicht nur in der Konsole,
            // sondern auch im Log (dort landet es auch ohne Konsolenfenster).
            if (stats.Applied > 0 && stats.Skipped > 0)
            {
                var partial = "HINWEIS: " + stats.Applied + " von " + (stats.Applied + stats.Skipped)
                    + " Patch-Regeln passen zu Blue Prism " + (detectedVersion ?? "unbekannt")
                    + ". Die uebrigen " + stats.Skipped + " Fix(es) bleiben wirkungslos"
                    + (string.IsNullOrEmpty(expectedVersion) ? "." : " (Plan-Version: " + expectedVersion + ").");
                Log("Launcher: " + partial);
                Console.Error.WriteLine(partial);
            }

            // Keine einzige passende Regel heisst: Blue Prism wuerde ohne jeden Fix
            // starten. Das ist schlimmer als ein klarer Abbruch mit Erklaerung.
            if (stats.Applied == 0 && stats.Skipped > 0 && BpPatchConfig.GetStartupAbortOnNoPatch())
            {
                var msg = "Keine einzige Patch-Regel passt zu dieser Blue-Prism-Installation (gefunden: "
                    + (detectedVersion ?? "unbekannt") + "). Der Start wird abgebrochen - sonst laeuft Blue Prism ohne jeden Fix."
                    + (string.IsNullOrEmpty(expectedVersion) ? "" : " Der Patch-Plan ist fuer Version " + expectedVersion + " gebaut.")
                    + " In bp-patch.config.json kann \"startup.abortOnNoPatch\" auf false gesetzt werden.";
                Log("Launcher: " + msg);
                Console.Error.WriteLine(msg);
                return 4;
            }

            var patchedMap = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in artifacts) patchedMap[a.OriginalName + ".dll"] = a.FilePath;
            ShadowBuilder.Prepare(bpDir, shadowDir, patchedMap, m => Console.WriteLine("[BP-PATCH] " + m));
            Console.WriteLine("Shadow-Anwendungsbasis: " + shadowDir);
            Log("Launcher: Shadow fertig");
            // dnlib (Werkzeug) und unsere Runtime-Assembly (Ziel der eingebauten Hooks)
            // muessen im Shadow liegen: die gepatchte AutomateUI.dll bindet den Hook-Typ
            // im Load-Kontext. Liegt die Runtime nur ausserhalb, schlaegt das Binding fehl
            // ("Der Typ ... konnte nicht geladen werden").
            // Die Config wird zusaetzlich in den Shadow gelegt - dann findet sie die
            // AppDomain auch ohne Umgebungsvariable.
            if (configPath != null)
            {
                try { File.Copy(configPath, Path.Combine(shadowDir, BpPatchConfig.FileName), true); Log("Launcher: Config in Shadow kopiert"); }
                catch (Exception ex) { Log("Launcher: Config nicht kopierbar: " + ex.Message); }
            }
            foreach (var helper in new[] { "dnlib.dll", "BpPatch.Runtime.dll" })
            {
                var src = Path.Combine(patchDir, helper);
                if (File.Exists(src))
                {
                    try
                    {
                        var target = Path.Combine(shadowDir, helper);
                        File.Copy(src, target, true);
                        // Ohne das Entfernen der "Mark of the Web" verweigert .NET
                        // spaeter das Laden dieser Datei aus dem Shadow.
                        PathUtil.Unblock(target);
                        Log("Launcher: Hilfsdatei in Shadow: " + helper);
                    }
                    catch (Exception ex) { Log("Launcher: Hilfsdatei nicht kopierbar: " + helper + " (" + ex.Message + ")"); }
                }
            }

            if (prepareOnly)
            {
                Console.WriteLine("Prepare-only: gepatchte Assemblies liegen unter " + Path.Combine(patchOutputDir, "patched"));
                Log("Launcher: prepare-only, kein Start der Blue-Prism-Anwendung");
                return 0;
            }

            var domainConfig = Path.Combine(shadowDir, entry + ".config");
            if (!File.Exists(domainConfig))
                domainConfig = PatchPreparer.BuildConfig(Path.Combine(bpDir, entry + ".config"), artifacts, Path.Combine(patchOutputDir, "BpLauncher.config"));

            var setup = new AppDomainSetup
            {
                ApplicationBase = shadowDir,
                ConfigurationFile = domainConfig,
            };

            Log("Launcher: AppDomain wird erstellt (Base=" + shadowDir + ")");
            Console.WriteLine("Apartment des Launcher-Threads: " + System.Threading.Thread.CurrentThread.GetApartmentState());
            var domain = AppDomain.CreateDomain("BpPatched", null, setup);
            Log("Launcher: AppDomain erstellt");
            var bootstrapper = (Bootstrapper)domain.CreateInstanceFromAndUnwrap(runtimeAssemblyLocal, typeof(Bootstrapper).FullName);
            Log("Launcher: Bootstrapper geladen");
            bootstrapper.Run(bpDir, patchDir, plan, logPath, entry, rest.ToArray(), shadowDir);
            return 0;
        }

        /// <summary>
        /// Sucht die zentrale Config: bevorzugt im Patch-Verzeichnis, sonst neben dem
        /// Launcher (AppDomain-Basis). Ohne Datei gelten die Standardwerte.
        /// </summary>
        private static string FindConfig(string patchDir)
        {
            try
            {
                // Umgebungsvariable hat Vorrang - damit kann eine alternative
                // Config (z.B. mit anderen Feature-Flags) vorgegeben werden, ohne
                // die Datei neben dem Launcher zu ersetzen.
                string env = Environment.GetEnvironmentVariable(BpPatchConfig.EnvVar);
                if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;

                if (!string.IsNullOrEmpty(patchDir))
                {
                    var candidate = Path.Combine(patchDir, BpPatchConfig.FileName);
                    if (File.Exists(candidate)) return candidate;
                }
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    var candidate = Path.Combine(baseDir, BpPatchConfig.FileName);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Laedt die eigene Runtime und dnlib lokal nach, wenn der Launcher auf einem
        /// Netzlaufwerk liegt. .NET Framework blockiert das Laden von Assemblies aus
        /// Remote-Quellen ("Es wurde versucht, eine Assembly von einer Netzwerkadresse
        /// zu laden") - beim Probing ueber das App-Basis-Verzeichnis genauso wie bei
        /// Assembly.LoadFrom.
        /// </summary>
        private static Assembly ResolveLocalAssembly(object sender, ResolveEventArgs args)
        {
            string simple;
            try { simple = new AssemblyName(args.Name).Name; } catch { return null; }
            if (simple != "BpPatch.Runtime" && simple != "dnlib") return null;
            try
            {
                var src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, simple + ".dll");
                if (!File.Exists(src)) return null;
                var localDir = Path.Combine(Path.GetTempPath(), "BpPatchLocal");
                Directory.CreateDirectory(localDir);
                var local = Path.Combine(localDir, simple + ".dll");
                File.Copy(src, local, true);
                var assembly = Assembly.Load(File.ReadAllBytes(local));
                Log("Launcher: " + simple + " vom Netzwerkpfad lokal nachgeladen (" + local + ")");
                return assembly;
            }
            catch (Exception ex)
            {
                Log("Launcher: " + simple + " lokal nicht ladbar: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Legt ein lokales Arbeitsverzeichnis an und kopiert die Runtime dorthin.
        /// Das ist immer noetig: .NET Framework verweigert das Laden von Assemblies,
        /// die als "Remote-Quelle" gelten - das sind Dateien auf einem Netzlaufwerk
        /// und Dateien mit "Mark of the Web" (Zone.Identifier).
        /// </summary>
        private static string BuildLocalWorkDir(string patchDir, string bpDir, bool remotePatchDir, Action<string> log)
        {
            try
            {
                var version = DetectBpVersion(bpDir);
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BpPatch");
                var work = Path.Combine(root, "work" + (string.IsNullOrEmpty(version) ? "" : "-" + version.Replace('.', '_')));
                Directory.CreateDirectory(work);
                foreach (var helper in new[] { "BpPatch.Runtime.dll", "dnlib.dll" })
                {
                    var src = Path.Combine(patchDir, helper);
                    if (!File.Exists(src)) continue;
                    var dst = Path.Combine(work, helper);
                    // CopyFile entfernt zugleich die "Mark of the Web" - ohne sie
                    // verweigert .NET spaeter das Laden der Datei.
                    if (PathUtil.CopyFile(src, dst, log)) log("Launcher: " + helper + " lokal kopiert nach " + dst);
                }
                if (remotePatchDir)
                    log("Launcher: Patch-Verzeichnis liegt auf einem Netzlaufwerk - Runtime und Shadow werden lokal unter " + work + " abgelegt");
                else
                    log("Launcher: Runtime wird lokal ohne Markierung bereitgestellt: " + work);
                return work;
            }
            catch (Exception ex)
            {
                log("Launcher: lokales Arbeitsverzeichnis nicht anlegbar: " + ex.Message);
                return null;
            }
        }

        /// <summary>Die Dateiversion der Blue-Prism-Installation (z. B. "7.5.1.18099").</summary>
        private static string DetectBpVersion(string bpDir)
        {
            if (string.IsNullOrEmpty(bpDir)) return null;
            foreach (var name in new[] { "Automate.exe", "AutomateUI.dll" })
            {
                try
                {
                    var file = Path.Combine(bpDir, name);
                    if (!File.Exists(file)) continue;
                    var v = FileVersionInfo.GetVersionInfo(file).FileVersion;
                    if (!string.IsNullOrEmpty(v)) return v;
                }
                catch { }
            }
            return null;
        }

        /// <summary>Vergleicht "7.5.1" mit "7.5.1.18099" - Build-Nummer zaehlt nicht.</summary>
        private static bool VersionsMatch(string expected, string detected)
        {
            var e = NormalizeVersion(expected);
            var d = NormalizeVersion(detected);
            if (e == null || d == null) return true;
            return e == d;
        }

        private static string NormalizeVersion(string version)
        {
            if (string.IsNullOrEmpty(version)) return null;
            var parts = version.Split('.');
            var keep = new List<string>();
            for (int i = 0; i < parts.Length && keep.Count < 3; i++)
            {
                int number;
                if (!int.TryParse(parts[i], out number)) break;
                keep.Add(number.ToString());
            }
            return keep.Count > 0 ? string.Join(".", keep) : null;
        }

        /// <summary>
        /// Normalisiert ein Pfadargument aus der Kommandozeile.
        /// Entfernt ein maskiertes Anführungszeichen (das beim Aufruf über eine
        /// .cmd-Datei entstehen kann, wenn der Pfad mit einem Backslash endet)
        /// und einen abschließenden Backslash.
        /// </summary>
        private static string NormalizePathArg(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            string v = value.Trim();
            // Ein eingeschlossenes Anführungszeichen: der Backslash davor maskiert es.
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"') v = v.Substring(1, v.Length - 2);
            v = v.Replace("\"", "");
            // Abschließender Backslash: Path.Combine würde sonst doppelt ansetzen.
            while (v.Length > 3 && v.EndsWith("\\")) v = v.Substring(0, v.Length - 1);
            return v;
        }

        private static string DetectBpDir()
        {
            var candidates = new[]
            {
                @"C:\Program Files\Blue Prism Limited\Blue Prism Automate",
                @"C:\Program Files (x86)\Blue Prism Limited\Blue Prism Automate",
            };
            foreach (var c in candidates) if (Directory.Exists(c)) return c;
            return null;
        }
    }
}