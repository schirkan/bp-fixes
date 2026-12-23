using System;
using System.IO;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>Ziel der umgeleiteten Methoden. Der Hook-Code liegt ausserhalb der BP-Installation.</summary>
    public static class Hooks
    {
        /// <summary>
        /// Ziel der Logdatei. Reihenfolge: Umgebungsvariable (setzt der Launcher, damit
        /// Launcher und Hooks in dieselbe Datei schreiben), dann das Basisverzeichnis der
        /// aktuellen AppDomain, zuletzt das Temp-Verzeichnis als Rettung.
        /// </summary>
        public static string LogPath
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("BP_PATCH_LOG");
                if (!string.IsNullOrEmpty(env)) return env;
                try
                {
                    var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    if (!string.IsNullOrEmpty(baseDir))
                        return Path.Combine(baseDir, "bp-patch.log");
                }
                catch { }
                return Path.Combine(Path.GetTempPath(), "bp-patch.log");
            }
        }

        public static void TraceMethodCall(string typeName, string methodName)
        {
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " | " + typeName + "." + methodName;
            try { File.AppendAllText(LogPath, line + Environment.NewLine); } catch { }
            try { Console.WriteLine("[BP-PATCH] " + line); } catch { }
        }
    }

    public static class DemoHooks
    {
        /// <summary>Demonstrations-Hook: signalisiert, dass der Pfad durch unser externes Plugin laeuft.</summary>
        public static bool IsUnicodeHook(string nativeName)
        {
            Hooks.TraceMethodCall("Internationalisation.Locales", "IsUnicode(redirected)");
            return false;
        }
    }
}