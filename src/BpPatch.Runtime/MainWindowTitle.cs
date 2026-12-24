using System;
using System.Reflection;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Lade-Nachweis: setzt einen sichtbaren Marker in den Titel des Blue-Prism-Hauptfensters.
    /// Der Marker erscheint nur, wenn sowohl die gepatchte AutomateUI.dll als auch diese
    /// Runtime-Assembly geladen sind - der Titel ist damit der schnellste Beweis fuer
    /// Martin, dass die Fixes in der laufenden Anwendung aktiv sind.
    /// </summary>
    public static class MainWindowTitle
    {
        /// <summary>Marker, der im Fenstertitel steht (kurz, damit er nicht stoert).</summary>
        public const string Marker = "[BP-Patch: Fix01/02/03]";

        private static bool _logged;

        /// <summary>
        /// Wird auf das Hauptfenster angewendet: haengt den Marker an den Titel an
        /// (idempotent) und protokolliert das einmalig.
        /// </summary>
        public static void MarkLoaded(object form)
        {
            try
            {
                if (form == null) return;
                var textProp = form.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
                if (textProp == null || !textProp.CanRead || !textProp.CanWrite) return;

                string current = textProp.GetValue(form, null) as string ?? string.Empty;
                if (current.IndexOf(Marker, StringComparison.Ordinal) < 0)
                    textProp.SetValue(form, current.TrimEnd() + " " + Marker, null);

                if (!_logged)
                {
                    _logged = true;
                    Hooks.TraceMethodCall("MainWindowTitle", "Hauptfenster erkannt - " + Marker + " aktiv");
                }
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("MainWindowTitle", "Titel setzen fehlgeschlagen: " + ex.Message);
            }
        }
    }
}
