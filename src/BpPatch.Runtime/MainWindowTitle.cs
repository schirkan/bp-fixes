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

        /// <summary>Zusaetzlicher Suffix am Titel (von Martin gewuenscht).</summary>
        public const string Suffix = " (patched)";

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
                // Der Titel wird zweimal gesetzt (bxr und ShowPage) - deshalb muss
                // die Ersetzung idempotent sein: vorhandenen Marker/Suffix
                // entfernen und neu anhaengen.
                string baseTitle = current;
                int markerPos = baseTitle.IndexOf(Marker, StringComparison.Ordinal);
                if (markerPos >= 0) baseTitle = baseTitle.Substring(0, markerPos);
                if (baseTitle.EndsWith(Suffix, StringComparison.Ordinal))
                    baseTitle = baseTitle.Substring(0, baseTitle.Length - Suffix.Length);

                textProp.SetValue(form, baseTitle.TrimEnd() + " " + Marker + Suffix, null);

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
