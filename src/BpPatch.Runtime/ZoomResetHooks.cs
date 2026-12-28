using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 06/07: Zoom-Verhalten im Prozess-/Objekt-Editor.
    ///
    /// Blue Prism speichert pro Seite (Subsheet) den Zoom und die Kameraposition im
    /// Prozess-XML (Element "subsheet/view/zoom") und stellt ihn beim naechsten
    /// Oeffnen wieder her. Daraus folgen zwei Aenderungen:
    ///
    /// Fix 06 - der **initiale Zoom** ist immer 100 % (alle Seiten). Der im XML
    ///          gespeicherte Zoom bleibt dabei **unangetastet**: vor der Erzeugung
    ///          des XML werden die Originalwerte der Seiten kurzzeitig gesetzt und
    ///          danach der Sitzungs-Zoom wiederhergestellt.
    /// Fix 07 - ein Zoom, den der Benutzer einstellt, gilt fuer **alle Seiten**
    ///          (nicht nur fuer die aktive).
    ///
    /// Die Hooks:
    ///  - ctlProcessViewer.Startup          -> ResetZoomOnLoad   (Fix 06)
    ///  - ctlProcessViewer.DoZoom           -> ApplyZoomToAllPages (Fix 07)
    ///  - BluePrismProcess.GetSubSheetXML   -> PrepareXmlZoom / RestoreSessionZoom (Fix 06)
    /// </summary>
    public static class ZoomResetHooks
    {
        /// <summary>Originaler Zoom je Seite (aus dem XML beim Laden gesichert).</summary>
        private static readonly ConditionalWeakTable<object, ZoomValue> OriginalZoom
            = new ConditionalWeakTable<object, ZoomValue>();

        /// <summary>Zoom der aktuellen Sitzung je Prozess.</summary>
        private static readonly ConditionalWeakTable<object, ZoomValue> SessionZoom
            = new ConditionalWeakTable<object, ZoomValue>();

        /// <summary>Wert-Container fuer die Weak-Tabellen.</summary>
        private sealed class ZoomValue
        {
            public float Zoom;
            public int Percent;
        }

        // ------------------------------------------------------------------
        // Fix 06: initialer Zoom 100 % (alle Seiten), Originalwerte sichern
        // ------------------------------------------------------------------

        /// <summary>
        /// Wird nach dem Aufbau der Seiten-Tabs in ctlProcessViewer.Startup aufgerufen:
        /// sichert die im XML gelieferten Zoomwerte und setzt alle Seiten auf den
        /// Startzoom (Standard 100 %).
        /// Parameter: der ctlProcessViewer (this).
        /// </summary>
        public static void ResetZoomOnLoad(object viewer)
        {
            try
            {
                if (viewer == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix06))
                {
                    Hooks.TraceMethodCall("ZoomReset", "Fix 06 deaktiviert - Zoom unveraendert");
                    return;
                }

                var process = GetMember(viewer, "Process");
                if (process == null) return;
                var sheets = GetMember(process, "SubSheets") as IEnumerable;
                if (sheets == null) return;

                int percent = BpPatchConfig.GetEditorZoomPercent();
                int count = 0;
                foreach (var sheet in sheets)
                {
                    if (sheet == null) continue;
                    CaptureOriginal(sheet);
                    count++;
                }

                SetAllSheets(process, percent);
                SetSessionZoom(process, percent);

                Hooks.TraceMethodCall("ZoomReset", "Startzoom " + percent + " % gesetzt: Seiten="
                    + count + " (XML-Werte gesichert)");
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "FEHLER: " + ex.Message);
            }
        }

        /// <summary>Sichert den aktuellen Zoomwert einer Seite (nur beim ersten Mal).</summary>
        private static void CaptureOriginal(object sheet)
        {
            try
            {
                ZoomValue existing;
                if (OriginalZoom.TryGetValue(sheet, out existing)) return;
                float zoom = GetFloat(sheet, "Zoom");
                OriginalZoom.Add(sheet, new ZoomValue { Zoom = zoom, Percent = (int)Math.Round(100f * (zoom / 1.25f)) });
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "Originalzoom nicht lesbar: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Fix 07: Zoom gilt fuer alle Seiten
        // ------------------------------------------------------------------

        /// <summary>
        /// Wird nach einem Zoomwechsel in ctlProcessViewer.DoZoom aufgerufen und setzt
        /// den neuen Zoom auf allen Seiten des Prozesses.
        /// Parameter: der ctlProcessViewer (this).
        /// </summary>
        public static void ApplyZoomToAllPages(object viewer)
        {
            try
            {
                if (viewer == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix07))
                {
                    Hooks.TraceMethodCall("ZoomReset", "Fix 07 deaktiviert - Zoom nur auf der aktiven Seite");
                    return;
                }

                var process = GetMember(viewer, "Process");
                if (process == null) return;

                int percent = GetInt(process, "ZoomPercent");
                if (percent <= 0) return;

                SetAllSheets(process, percent);
                SetSessionZoom(process, percent);
                Invalidate(viewer);

                Hooks.TraceMethodCall("ZoomReset", "Zoom " + percent + " % auf alle Seiten gesetzt");
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "FEHLER: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Fix 06: XML unveraendert lassen
        // ------------------------------------------------------------------

        /// <summary>
        /// Wird vor dem Schreiben des Seiten-XML aufgerufen
        /// (BluePrismProcess.GetSubSheetXML): stellt fuer alle Seiten den
        /// urspruenglich geladenen Zoom wieder her, damit das XML unveraendert bleibt.
        /// Parameter: der BluePrismProcess (this).
        /// </summary>
        public static void PrepareXmlZoom(object process)
        {
            try
            {
                if (process == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix06)) return;

                var sheets = GetMember(process, "SubSheets") as IEnumerable;
                if (sheets == null) return;

                int restored = 0;
                foreach (var sheet in sheets)
                {
                    if (sheet == null) continue;
                    ZoomValue original;
                    if (!OriginalZoom.TryGetValue(sheet, out original)) continue;
                    if (SetFloat(sheet, "Zoom", original.Zoom)) restored++;
                }
                if (restored > 0)
                    Hooks.TraceMethodCall("ZoomReset", "XML-Schutz: Originalzoom wiederhergestellt: Seiten=" + restored);
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "FEHLER (XML-Schutz): " + ex.Message);
            }
        }

        /// <summary>
        /// Wird nach dem Schreiben des Seiten-XML aufgerufen: stellt den Sitzungs-Zoom
        /// (der fuer alle Seiten gilt) wieder her - die Ansicht zeigt also weiterhin
        /// den vom Benutzer gewaehlten Zoom.
        /// Parameter: der BluePrismProcess (this).
        /// </summary>
        public static void RestoreSessionZoom(object process)
        {
            try
            {
                if (process == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix06)) return;

                var sheets = GetMember(process, "SubSheets") as IEnumerable;
                if (sheets == null) return;

                int percent = GetSessionPercent(process);
                if (percent <= 0) percent = GetInt(process, "ZoomPercent");
                if (percent <= 0) return;

                SetAllSheets(process, percent);
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "FEHLER (Sitzungszoom): " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Hilfsfunktionen
        // ------------------------------------------------------------------

        /// <summary>Setzt den Zoom aller Seiten eines Prozesses.</summary>
        private static void SetAllSheets(object process, int percent)
        {
            var sheets = GetMember(process, "SubSheets") as IEnumerable;
            if (sheets == null) return;
            foreach (var sheet in sheets)
            {
                if (sheet == null) continue;
                SetInt(sheet, "ZoomPercent", percent);
            }
        }

        private static void SetSessionZoom(object process, int percent)
        {
            try
            {
                ZoomValue value;
                if (!SessionZoom.TryGetValue(process, out value))
                {
                    value = new ZoomValue();
                    SessionZoom.Add(process, value);
                }
                value.Percent = percent;
            }
            catch { }
        }

        private static int GetSessionPercent(object process)
        {
            try
            {
                ZoomValue value;
                if (SessionZoom.TryGetValue(process, out value)) return value.Percent;
            }
            catch { }
            return 0;
        }

        private static void Invalidate(object viewer)
        {
            try
            {
                var method = viewer.GetType().GetMethod("InvalidateView",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (method != null) method.Invoke(viewer, null);
            }
            catch { }
        }

        private static int GetInt(object target, string propertyName)
        {
            try
            {
                var prop = target.GetType().GetProperty(propertyName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null && prop.CanRead) return Convert.ToInt32(prop.GetValue(target, null));
            }
            catch { }
            return 0;
        }

        private static float GetFloat(object target, string propertyName)
        {
            try
            {
                var prop = target.GetType().GetProperty(propertyName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null && prop.CanRead) return Convert.ToSingle(prop.GetValue(target, null));
            }
            catch { }
            return 0f;
        }

        private static bool SetInt(object target, string propertyName, int value)
        {
            try
            {
                var prop = target.GetType().GetProperty(propertyName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop == null || !prop.CanWrite) return false;
                prop.SetValue(target, value, null);
                return true;
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", propertyName + " nicht setzbar: " + ex.Message);
                return false;
            }
        }

        private static bool SetFloat(object target, string propertyName, float value)
        {
            try
            {
                var prop = target.GetType().GetProperty(propertyName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop == null || !prop.CanWrite) return false;
                prop.SetValue(target, value, null);
                return true;
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", propertyName + " nicht setzbar: " + ex.Message);
                return false;
            }
        }

        /// <summary>Holt ein Mitglied (zuerst Property, dann Feld) ueber Reflection.</summary>
        private static object GetMember(object target, string name)
        {
            if (target == null || string.IsNullOrEmpty(name)) return null;
            var type = target.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var prop = type.GetProperty(name, flags);
            if (prop != null && prop.CanRead)
            {
                try { return prop.GetValue(target, null); } catch { }
            }
            var field = type.GetField(name, flags);
            if (field != null)
            {
                try { return field.GetValue(target); } catch { }
            }
            return null;
        }
    }
}
