using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Zentrale Konfiguration fuer alle BP-Fixes. Die Datei liegt neben dem Launcher
    /// (Standard: bp-patch.config.json) und wird per Umgebungsvariable BP_PATCH_CONFIG
    /// auch in die Blue-Prism-AppDomain gereicht, damit die Hooks dieselbe Datei lesen.
    ///
    /// Wichtig: DataContractJsonSerializer erzeugt das Objekt ohne Konstruktor, deshalb
    /// sind alle optionalen Werte als Nullable deklariert. "null" bedeutet "nicht
    /// angegeben" - der jeweilige Default greift dann.
    /// </summary>
    [DataContract]
    public class BpPatchConfigData
    {
        [DataMember(Name = "features", EmitDefaultValue = false)]
        public FeatureConfig Features { get; set; }

        [DataMember(Name = "editorToolbars", EmitDefaultValue = false)]
        public EditorToolbarConfig EditorToolbars { get; set; }

        [DataMember(Name = "editorZoom", EmitDefaultValue = false)]
        public EditorZoomConfig EditorZoom { get; set; }

        [DataMember(Name = "editorShortcuts", EmitDefaultValue = false)]
        public EditorShortcutConfig EditorShortcuts { get; set; }

        [DataMember(Name = "startup", EmitDefaultValue = false)]
        public StartupConfig Startup { get; set; }

        /// <summary>Freitext fuer Kommentare in der Config-Datei (wird nicht ausgewertet).</summary>
        [DataMember(Name = "_comment", EmitDefaultValue = false)]
        public string Comment { get; set; }
    }

    /// <summary>
    /// Verhalten beim Start. "abortOnNoPatch" (Standard: true) bricht den Start ab,
    /// wenn keine einzige Patch-Regel auf die installierte Blue-Prism-Version passt -
    /// sonst startet Blue Prism zwar, aber ohne jeden Fix. "expectedBpVersion"
    /// kann die erwartete Version ueberschreiben, wenn der Patch-Plan keine
    /// Versionsangabe enthaelt.
    /// </summary>
    [DataContract]
    public class StartupConfig
    {
        [DataMember(Name = "abortOnNoPatch", EmitDefaultValue = false)]
        public bool? AbortOnNoPatch { get; set; }

        [DataMember(Name = "expectedBpVersion", EmitDefaultValue = false)]
        public string ExpectedBpVersion { get; set; }

        [DataMember(Name = "_comment", EmitDefaultValue = false)]
        public string Comment { get; set; }
    }

    /// <summary>Feature-Flags je Fix. Nicht angegebene Flags sind aktiv.</summary>
    [DataContract]
    public class FeatureConfig
    {
        [DataMember(Name = "fix01StudioFilterPerformance", EmitDefaultValue = false)]
        public bool? Fix01StudioFilterPerformance { get; set; }

        [DataMember(Name = "fix02StudioFilterMemory", EmitDefaultValue = false)]
        public bool? Fix02StudioFilterMemory { get; set; }

        [DataMember(Name = "fix03ControlRoomRenderPerformance", EmitDefaultValue = false)]
        public bool? Fix03ControlRoomRenderPerformance { get; set; }

        [DataMember(Name = "fix04EditorToolbarLayout", EmitDefaultValue = false)]
        public bool? Fix04EditorToolbarLayout { get; set; }

        [DataMember(Name = "fix05NoStudioRefreshOnEditorClose", EmitDefaultValue = false)]
        public bool? Fix05NoStudioRefreshOnEditorClose { get; set; }

        [DataMember(Name = "fix06ResetZoomOnLoad", EmitDefaultValue = false)]
        public bool? Fix06ResetZoomOnLoad { get; set; }

        [DataMember(Name = "fix07GlobalZoom", EmitDefaultValue = false)]
        public bool? Fix07GlobalZoom { get; set; }

        [DataMember(Name = "fix08ShiftWheelTabSwitch", EmitDefaultValue = false)]
        public bool? Fix08ShiftWheelTabSwitch { get; set; }
    }

    /// <summary>
    /// Defaults der neuen Editor-Initialisierung (Fix 04). Die Werte gelten beim Oeffnen
    /// des Editorfensters und ueberschreiben damit auch fehlerhafte gespeicherte Positionen.
    /// </summary>
    [DataContract]
    public class EditorToolbarConfig
    {

        /// <summary>Skills-Leiste rechts (SkillsToolbarPanel) - Standard: ausgeblendet.</summary>
        [DataMember(Name = "skillsToolbarVisible", EmitDefaultValue = false)]
        public bool? SkillsToolbarVisible { get; set; }

        [DataMember(Name = "standardVisible", EmitDefaultValue = false)]
        public bool? StandardVisible { get; set; }

        [DataMember(Name = "fontVisible", EmitDefaultValue = false)]
        public bool? FontVisible { get; set; }

        [DataMember(Name = "debugVisible", EmitDefaultValue = false)]
        public bool? DebugVisible { get; set; }

        [DataMember(Name = "searchVisible", EmitDefaultValue = false)]
        public bool? SearchVisible { get; set; }

        /// <summary>Positionen der Toolbars normalisieren (Standard: true).</summary>
        [DataMember(Name = "applyLayout", EmitDefaultValue = false)]
        public bool? ApplyLayout { get; set; }

        /// <summary>Zeilen der Top-Toolbars: Y-Position und Toolbar-Namen je Zeile.</summary>
        [DataMember(Name = "rows", EmitDefaultValue = false)]
        public List<ToolbarRowConfig> Rows { get; set; }

        /// <summary>Freitext fuer Kommentare in der Config-Datei (wird nicht ausgewertet).</summary>
        [DataMember(Name = "_comment", EmitDefaultValue = false)]
        public string Comment { get; set; }
    }

    /// <summary>
    /// Fix 08: Tastenkuerzel und Mausrad-Belegung.
    ///
    /// Original (Blue Prism 7.5.1):
    ///   Strg + Mausrad  -> Zoom im Editor-Canvas
    ///   Shift + Mausrad -> Kamera horizontal
    ///   Mausrad         -> Kamera vertikal
    ///
    /// Nachher (Fix 08):
    ///   Strg + Mausrad  -> Zoom (unveraendert - der Originalpfad bleibt)
    ///   Shift + Mausrad -> Seitenwechsel (Pages im Editor-Tabcontrol) bzw.
    ///                      Tabs im Hauptfenster
    ///   Alt + Mausrad   -> Kamera horizontal im Editor-Canvas
    /// </summary>
    [DataContract]
    public class EditorShortcutConfig
    {
        /// <summary>Shift + Mausrad wechselt die Tabs des Hauptfensters (Standard: true).</summary>
        [DataMember(Name = "shiftWheelSwitchesTabs", EmitDefaultValue = false)]
        public bool? ShiftWheelSwitchesTabs { get; set; }

        /// <summary>
        /// Shift + Mausrad wechselt im Prozess-/Objekt-Editor die Pages im
        /// Tabcontrol (Standard: true).
        /// </summary>
        [DataMember(Name = "shiftWheelSwitchesEditorPages", EmitDefaultValue = false)]
        public bool? ShiftWheelSwitchesEditorPages { get; set; }

        /// <summary>
        /// Alt + Mausrad bewegt die Kamera horizontal im Editor-Canvas
        /// (Standard: true).
        /// </summary>
        [DataMember(Name = "altWheelCameraHorizontal", EmitDefaultValue = false)]
        public bool? AltWheelCameraHorizontal { get; set; }

        [DataMember(Name = "_comment", EmitDefaultValue = false)]
        public string Comment { get; set; }
    }    /// <summary>
    /// Fix 06: Zoom beim Laden eines Prozesses/Objekts zuruecksetzen.
    /// </summary>
    [DataContract]
    public class EditorZoomConfig
    {
        /// <summary>Zoom in Prozent fuer alle Seiten (Standard: 100).</summary>
        [DataMember(Name = "percent", EmitDefaultValue = false)]
        public int? Percent { get; set; }

        /// <summary>Kameraposition der Seiten zuruecksetzen (Standard: false).</summary>
        [DataMember(Name = "resetCamera", EmitDefaultValue = false)]
        public bool? ResetCamera { get; set; }

        [DataMember(Name = "_comment", EmitDefaultValue = false)]
        public string Comment { get; set; }
    }

    /// <summary>Eine Zeile der oberen Toolbars.</summary>
    [DataContract]
    public class ToolbarRowConfig
    {
        [DataMember(Name = "y")]
        public int Y { get; set; }

        [DataMember(Name = "toolbars")]
        public List<ToolbarEntryConfig> Toolbars { get; set; }
    }

    /// <summary>Eine Toolbar in einer Zeile (Name = "standard"|"font"|"debug"|"search").</summary>
    [DataContract]
    public class ToolbarEntryConfig
    {
        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "x")]
        public int X { get; set; }
    }

    /// <summary>
    /// Lesen der Konfiguration. Wird sowohl vom Launcher (Feature-Flags beim Patchen)
    /// als auch von den Hooks (Laufzeitverhalten) benutzt.
    /// </summary>
    public static class BpPatchConfig
    {
        public const string FileName = "bp-patch.config.json";
        public const string EnvVar = "BP_PATCH_CONFIG";

        // Kennungen der Feature-Flags. Sie stehen in den Patch-Plan-Regeln ("feature")
        // und in der Config-Datei ("features").
        public const string Fix01 = "fix01StudioFilterPerformance";
        public const string Fix02 = "fix02StudioFilterMemory";
        public const string Fix03 = "fix03ControlRoomRenderPerformance";
        public const string Fix04 = "fix04EditorToolbarLayout";
        public const string Fix05 = "fix05NoStudioRefreshOnEditorClose";
        public const string Fix06 = "fix06ResetZoomOnLoad";
        public const string Fix07 = "fix07GlobalZoom";
        public const string Fix08 = "fix08ShiftWheelTabSwitch";

        private static BpPatchConfigData _data;
        private static bool _loaded;
        private static string _path;

        /// <summary>Die aktive Konfiguration (wird beim ersten Zugriff geladen).</summary>
        public static BpPatchConfigData Current
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _path = ResolvePath();
                    _data = Load(_path);
                }
                return _data ?? (_data = new BpPatchConfigData());
            }
        }

        /// <summary>Pfad der geladenen Config-Datei (null = keine gefunden).</summary>
        public static string ConfigPath
        {
            get { var _ = Current; return _path; }
        }

        /// <summary>Verzeichnis, in dem derzeit nach der Konfigurationsdatei gesucht wird.</summary>
        public static string ResolvePath()
        {
            var env = Environment.GetEnvironmentVariable(EnvVar);
            if (!string.IsNullOrEmpty(env))
            {
                if (File.Exists(env)) return env;
            }
            try
            {
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    var candidate = Path.Combine(baseDir, FileName);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        public static BpPatchConfigData Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new BpPatchConfigData();
            try
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                var ser = new DataContractJsonSerializer(typeof(BpPatchConfigData));
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var data = (BpPatchConfigData)ser.ReadObject(ms);
                    Log("Config geladen: " + path);
                    return data ?? new BpPatchConfigData();
                }
            }
            catch (Exception ex)
            {
                // Eine fehlerhafte Config darf die Anwendung nie stoppen - es wird mit
                // den Defaults weitergearbeitet und der Fehler protokolliert.
                Log("Config FEHLERHAFT (" + path + "): " + ex.Message + " - es gelten die Defaults");
                return new BpPatchConfigData();
            }
        }

        /// <summary>
        /// Soll der Start abgebrochen werden, wenn keine Patch-Regel greift?
        /// Standard: true (kein stiller Start ohne Fixes).
        /// </summary>
        public static bool GetStartupAbortOnNoPatch()
        {
            var startup = Current.Startup;
            if (startup == null || !startup.AbortOnNoPatch.HasValue) return true;
            return startup.AbortOnNoPatch.Value;
        }

        /// <summary>Erwartete Blue-Prism-Version aus der Config (null = keine Angabe).</summary>
        public static string GetStartupExpectedBpVersion()
        {
            var startup = Current.Startup;
            if (startup == null || string.IsNullOrEmpty(startup.ExpectedBpVersion)) return null;
            return startup.ExpectedBpVersion.Trim();
        }

        /// <summary>Ist das Feature aktiv? Nicht angegebene Flags sind aktiv.</summary>
        public static bool IsFeatureEnabled(string featureId)
        {
            if (string.IsNullOrEmpty(featureId)) return true;
            var features = Current.Features;
            if (features == null) return true;
            bool? value;
            switch (featureId)
            {
                case Fix01: value = features.Fix01StudioFilterPerformance; break;
                case Fix02: value = features.Fix02StudioFilterMemory; break;
                case Fix03: value = features.Fix03ControlRoomRenderPerformance; break;
                case Fix04: value = features.Fix04EditorToolbarLayout; break;
                case Fix05: value = features.Fix05NoStudioRefreshOnEditorClose; break;
                case Fix06: value = features.Fix06ResetZoomOnLoad; break;
                case Fix07: value = features.Fix07GlobalZoom; break;
            case Fix08: value = features.Fix08ShiftWheelTabSwitch; break;
                default: return true;
            }
            return value ?? true;
        }

        /// <summary>Der Wert eines Editor-Flags oder der angegebene Default.</summary>
        public static bool GetEditorFlag(Func<EditorToolbarConfig, bool?> selector, bool defaultValue)
        {
            var cfg = Current.EditorToolbars;
            if (cfg == null) return defaultValue;
            var value = selector(cfg);
            return value ?? defaultValue;
        }

        /// <summary>Zoom in Prozent beim Laden (Standard: 100).</summary>
        public static int GetEditorZoomPercent()
        {
            var cfg = Current.EditorZoom;
            if (cfg == null || !cfg.Percent.HasValue) return 100;
            int value = cfg.Percent.Value;
            if (value < 10) value = 10;
            if (value > 400) value = 400;
            return value;
        }

        /// <summary>Kameraposition beim Laden zuruecksetzen (Standard: false).</summary>
        public static bool GetEditorZoomResetCamera()
        {
            var cfg = Current.EditorZoom;
            if (cfg == null || !cfg.ResetCamera.HasValue) return false;
            return cfg.ResetCamera.Value;
        }

        /// <summary>Der Wert eines Shortcut-Flags oder der angegebene Default.</summary>
        public static bool GetShortcutFlag(Func<EditorShortcutConfig, bool?> selector, bool defaultValue)
        {
            var cfg = Current.EditorShortcuts;
            if (cfg == null) return defaultValue;
            var value = selector(cfg);
            return value ?? defaultValue;
        }

        /// <summary>Der Wert eines Shortcut-Text-Flags oder der angegebene Default.</summary>
        public static string GetShortcutFlag(Func<EditorShortcutConfig, string> selector, string defaultValue)
        {
            var cfg = Current.EditorShortcuts;
            if (cfg == null) return defaultValue;
            var value = selector(cfg);
            return string.IsNullOrEmpty(value) ? defaultValue : value;
        }

        public static void Log(string message)
        {
            try
            {
                var logPath = Plugin.Hooks.LogPath;
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                    + " | BpPatchConfig | " + message + Environment.NewLine);
            }
            catch { }
        }
    }
}
