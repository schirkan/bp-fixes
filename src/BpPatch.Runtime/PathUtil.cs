using System;
using System.IO;
using System.Runtime.InteropServices;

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
    ///
    /// Zweiter Ausloeser fuer dieselbe Meldung: die "Mark of the Web"
    /// (Zone.Identifier als alterner Datenstrom). .NET behandelt jede Datei mit
    /// diesem Merkmal als Remote-Quelle - auch dann, wenn sie lokal liegt. Das
    /// passiert hier, weil die Dateien aus einem ZIP ueber die Freigabe stammen
    /// und File.Copy den Datenstrom mit kopiert.
    /// </summary>
    public static class PathUtil
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFile(string fileName);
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
                // Die "Mark of the Web" waere sonst mitkopiert worden - .NET
                // verweigert danach das Laden der Datei (LoadFrom).
                Unblock(target);
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke("Kopieren fehlgeschlagen " + source + " -> " + target + ": " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Entfernt die "Mark of the Web" (Zone.Identifier) einer Datei. Ohne diesen
        /// Schritt behandelt .NET Framework die Datei als Remote-Quelle und lehnt
        /// Assembly.LoadFrom mit "Es wurde versucht, eine Assembly von einer
        /// Netzwerkadresse zu laden" ab - auch bei einem lokalen Pfad.
        /// </summary>
        public static bool Unblock(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                return DeleteFile(path + ":Zone.Identifier");
            }
            catch
            {
                return false;
            }
        }
    }
}
