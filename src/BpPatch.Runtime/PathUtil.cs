using System;
using System.IO;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Hilfsfunktionen fuer Pfade, die auf einem Netzlaufwerk liegen.
    ///
    /// Hintergrund: .NET Framework blockiert das Laden von Assemblies aus
    /// Remote-Quellen ("Es wurde versucht, eine Assembly von einer Netzwerkadresse
    /// zu laden ... loadFromRemoteSources"). Betroffen ist vor allem
    /// Assembly.LoadFrom - genau das nutzt der Launcher, um den Bootstrapper in die
    /// Blue-Prism-AppDomain zu ziehen. Liegt das Patch-Verzeichnis auf einem
    /// Netzlaufwerk, muss die Runtime deshalb lokal vorliegen.
    /// </summary>
    public static class PathUtil
    {
        /// <summary>
        /// true, wenn der Pfad auf einem Netzlaufwerk (UNC oder gemapptem Laufwerk) liegt.
        /// </summary>
        public static bool IsRemotePath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                if (path.StartsWith(@"\\", StringComparison.Ordinal)) return true;
                string root = Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root)) return false;
                var info = new DriveInfo(root);
                return info.DriveType == DriveType.Network;
            }
            catch
            {
                // Laufwerk nicht erreichbar - dann ist der Pfad ohnehin unbrauchbar,
                // die Entscheidung trifft der Aufrufer anhand der weiteren Pruefungen.
                return false;
            }
        }

        /// <summary>Kopiert eine Datei (ueberschreibt) und legt den Zielordner bei Bedarf an.</summary>
        public static bool CopyFile(string source, string target, Action<string> log)
        {
            try
            {
                var dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(source, target, true);
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke("Kopieren fehlgeschlagen " + source + " -> " + target + ": " + ex.Message);
                return false;
            }
        }
    }
}
