using System;
using System.Linq;
using System.Reflection;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 02: Studio-Treeview-Filter merken - ausschliesslich im Arbeitsspeicher.
    /// Der Wert liegt in dieser externen Assembly (statisches Feld, prozessweit), damit die
    /// Blue-Prism-Installation unberuehrt bleibt. Kein Neustart-Survivor, keine Datenbank,
    /// keine Registry, keine UserConfig.
    /// </summary>
    public static class StudioFilterHooks
    {
        private static string _lastFilterText = string.Empty;

        /// <summary>Der zuletzt vom Benutzer eingegebene Filtertext (leer = kein Filter).</summary>
        public static string LastFilterText
        {
            get { lock (typeof(StudioFilterHooks)) { return _lastFilterText; } }
        }

        /// <summary>
        /// Wird aufgerufen, wenn der Benutzer den Filter bestaetigt (FilterTextChanged).
        /// Der Wert kommt als object daher (der Hook kennt die BP-Typen nicht) und ist
        /// entweder der Filtertext selbst oder ein FilterEventArgs mit der Property
        /// "FilterText". Leere Texte werden ignoriert.
        /// </summary>
        public static void CaptureFilterText(object value)
        {
            string text = ExtractText(value);
            if (string.IsNullOrWhiteSpace(text)) return;
            lock (typeof(StudioFilterHooks))
            {
                if (string.Equals(_lastFilterText, text, StringComparison.Ordinal)) return;
                _lastFilterText = text;
            }
            Hooks.TraceMethodCall("StudioFilter", "Filtertext gemerkt: " + text);
        }

        /// <summary>Wird aufgerufen, wenn das Filterfeld geleert wird (FilterCleared).</summary>
        public static void ClearFilterText()
        {
            lock (typeof(StudioFilterHooks))
            {
                if (_lastFilterText.Length == 0) return;
                _lastFilterText = string.Empty;
            }
            Hooks.TraceMethodCall("StudioFilter", "Filtertext geleert");
        }

        /// <summary>
        /// Stellt den gemerkten Filtertext wieder her, nachdem der Studio-Baum neu aufgebaut
        /// wurde (z. B. beim Zurueckkehren in den Studio-Tab). Der Wert bleibt nur im Speicher.
        /// </summary>
        public static void RestoreFilterText(object developView)
        {
            try
            {
                string text = LastFilterText;
                if (string.IsNullOrEmpty(text)) return;
                if (developView == null) return;

                object treeControl = FindFieldValue(developView, "GroupTreeControl");
                if (treeControl == null)
                {
                    Hooks.TraceMethodCall("StudioFilter", "Restore abgebrochen: GroupTreeControl nicht gefunden");
                    return;
                }

                object textBox = FindFieldValue(treeControl, "FilterTextBox");
                if (textBox == null)
                {
                    Hooks.TraceMethodCall("StudioFilter", "Restore abgebrochen: FilterTextBox nicht gefunden");
                    return;
                }

                SetFilterText(textBox, text);
                ApplyFilter(treeControl);
                Hooks.TraceMethodCall("StudioFilter", "Filter wiederhergestellt: " + text);
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("StudioFilter", "Restore-Fehler: " + ex.Message);
            }
        }

        /// <summary>Liest den Text aus einem string oder einem Objekt mit Property "FilterText".</summary>
        private static string ExtractText(object value)
        {
            string text = value as string;
            if (text != null) return text;
            if (value == null) return null;
            try
            {
                var prop = value.GetType().GetProperty("FilterText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null) return prop.GetValue(value, null) as string;
            }
            catch { }
            return null;
        }

        /// <summary>Setzt den Text im Filterfeld, ohne das Filter-Ereignis erneut auszuloesen.</summary>
        private static void SetFilterText(object textBox, string text)
        {
            Type type = textBox.GetType();
            var textProp = type.GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
            if (textProp != null && textProp.CanWrite)
            {
                var current = textProp.GetValue(textBox, null) as string;
                if (!string.Equals(current, text, StringComparison.Ordinal))
                    textProp.SetValue(textBox, text, null);
            }

            // Das Filterfeld merkt sich den zuletzt ausgeloesten Filtertext in einem privaten
            // string-Feld und feuert das Ereignis nur, wenn sich der Text gegenueber diesem
            // Wert geaendert hat. Deshalb wird der Wert hier mitgesetzt - sonst wuerde der
            // Filter ein zweites Mal angewandt. Die echte FilterTextBox hat genau ein solches
            // Feld; compiler-erzeugte Backing-Felder der Basisklasse werden uebergangen.
            foreach (var field in GetPrivateStringFields(type))
                field.SetValue(textBox, text);
        }

        /// <summary>Wendet den aktuellen Text des Filterfelds an (oeffentliche Methode).</summary>
        private static void ApplyFilter(object treeControl)
        {
            var refresh = treeControl.GetType().GetMethod("RefreshTreeFilter", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (refresh != null)
            {
                refresh.Invoke(treeControl, null);
                return;
            }
            var aps = treeControl.GetType().GetMethod("aps", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
            if (aps != null) aps.Invoke(treeControl, new object[] { LastFilterText });
        }

        /// <summary>
        /// Private string-Felder eines Typs ohne compiler-erzeugte Backing-Felder.
        /// In der echten FilterTextBox ist das genau ein Feld: der zuletzt ausgeloeste
        /// Filtertext (dort entscheidet der Vergleich, ob das Ereignis feuert).
        /// </summary>
        private static FieldInfo[] GetPrivateStringFields(Type type)
        {
            return type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(string))
                .Where(f => f.Name.IndexOf("k__BackingField", StringComparison.OrdinalIgnoreCase) < 0)
                .ToArray();
        }

        /// <summary>Sucht ein Feld, dessen Typname den gesuchten Teilstring enthaelt.</summary>
        private static object FindFieldValue(object instance, string typeNameContains)
        {
            var fields = instance.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            foreach (var f in fields)
            {
                if (f.FieldType.Name.IndexOf(typeNameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var value = f.GetValue(instance);
                    if (value != null) return value;
                }
            }
            return null;
        }
    }
}
