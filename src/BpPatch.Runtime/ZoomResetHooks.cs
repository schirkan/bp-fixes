using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 06: beim Laden eines Prozesses oder Objekts den Zoom aller Seiten
    /// (Subsheets) auf 100 % zuruecksetzen.
    ///
    /// Blue Prism speichert pro Seite den Zoom und die Kameraposition im Prozess-XML
    /// (Element "subsheet/view/zoom" mit cameraX/cameraY) und stellt ihn beim
    /// naechsten Oeffnen wieder her. Dadurch startet ein Prozess oft in einem
    /// unbrauchbaren Zoom (z. B. 400 % oder 25 %).
    ///
    /// Der Hook laeuft nach dem Aufbau der Seiten-Tabs (UpdateSheetTabs) in
    /// ctlProcessViewer.Startup - also nachdem der Prozess geladen ist, aber bevor
    /// die Ansicht neu gezeichnet wird. Es werden ALLE Seiten des Prozesses
    /// zurueckgesetzt, nicht nur die aktive.
    /// </summary>
    public static class ZoomResetHooks
    {
        /// <summary>
        /// Setzt den Zoom aller Seiten des geladenen Prozesses auf den konfigurierten
        /// Wert (Standard 100 %). Parameter: der ctlProcessViewer (this).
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

                int percent = BpPatchConfig.GetEditorZoomPercent();
                bool resetCamera = BpPatchConfig.GetEditorZoomResetCamera();

                var process = GetMember(viewer, "Process");
                if (process == null) return;

                var subSheets = GetMember(process, "SubSheets") as IEnumerable;
                if (subSheets == null) return;

                int changed = 0;
                foreach (var sheet in subSheets)
                {
                    if (sheet == null) continue;
                    if (SetZoomPercent(sheet, percent)) changed++;
                    if (resetCamera)
                    {
                        SetFloat(sheet, "CameraX", 0f);
                        SetFloat(sheet, "CameraY", 0f);
                    }
                }

                Hooks.TraceMethodCall("ZoomReset", "Zoom auf " + percent + " % gesetzt: Seiten="
                    + changed + (resetCamera ? ", Kamera zurueckgesetzt" : ""));
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "FEHLER: " + ex.Message);
            }
        }

        /// <summary>Setzt ZoomPercent (und damit Zoom) einer Seite.</summary>
        private static bool SetZoomPercent(object sheet, int percent)
        {
            var prop = sheet.GetType().GetProperty("ZoomPercent",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop == null || !prop.CanWrite) return false;
            try
            {
                int current = Convert.ToInt32(prop.GetValue(sheet, null));
                if (current == percent) return false;
                prop.SetValue(sheet, percent, null);
                return true;
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", "ZoomPercent nicht setzbar: " + ex.Message);
                return false;
            }
        }

        private static void SetFloat(object target, string propertyName, float value)
        {
            var prop = target.GetType().GetProperty(propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop == null || !prop.CanWrite) return;
            try { prop.SetValue(target, value, null); }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("ZoomReset", propertyName + " nicht setzbar: " + ex.Message);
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
