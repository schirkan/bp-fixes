using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 08: Mausrad-Belegung im Blue-Prism-Client.
    ///
    /// Vorher (Original):
    ///   Strg + Mausrad  -> Zoom (ctlProcessViewer.OnMouseWheel)
    ///   Shift + Mausrad -> Kamera horizontal
    ///   Mausrad         -> Kamera vertikal
    ///
    /// Nachher (Fix 08):
    ///   Strg + Mausrad  -> Seitenwechsel: im Prozess-/Objekt-Editor die Pages
    ///                      im Tabcontrol (tcPages), im Hauptfenster die Tabs
    ///                      (tcModuleSwitcher)
    ///   Shift + Mausrad -> Zoom im Editor-Canvas
    ///   Alt + Mausrad   -> Kamera horizontal im Editor-Canvas
    ///   Mausrad         -> Kamera vertikal (unveraendert)
    ///
    /// Umsetzung ueber einen MessageFilter: der Filter sieht WM_MOUSEWHEEL,
    /// bevor die Controls sie bearbeiten. Wird die Nachricht gefiltert
    /// (PreFilterMessage liefert true), sieht das Control sie nicht mehr -
    /// deshalb wird der Original-Zoom nicht doppelt ausgeloest.
    ///
    /// Der Seitenwechsel laeuft ueber tcPages.SelectedIndex. Damit laeuft die
    /// Original-Logik des Viewers (tcPages_SelectedIndexChanged): aktive Seite
    /// im Prozess setzen, Startparameter aktivieren, Ansicht neu zeichnen.
    /// </summary>
    public static class ShortcutHooks
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        /// <summary>Merkt, dass der Filter bereits registriert wurde.</summary>
        private static bool s_filterAdded;

        /// <summary>
        /// Wird beim Anzeigen des Hauptfensters aufgerufen (frmApplication.OnShown)
        /// und registriert den Mausrad-Filter.
        /// Parameter: das Hauptfenster (this).
        /// </summary>
        public static void EnableCtrlWheelTabSwitch(object form)
        {
            try
            {
                if (form == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix08))
                {
                    Hooks.TraceMethodCall("Shortcut", "Fix 08 deaktiviert - Mausrad unveraendert");
                    return;
                }
                if (!BpPatchConfig.GetShortcutFlag(c => c.CtrlWheelSwitchesTabs, true)
                    && !BpPatchConfig.GetShortcutFlag(c => c.CtrlWheelSwitchesEditorPages, true)
                    && !BpPatchConfig.GetShortcutFlag(c => c.ShiftWheelZooms, true)
                    && !BpPatchConfig.GetShortcutFlag(c => c.AltWheelCameraHorizontal, true))
                {
                    Hooks.TraceMethodCall("Shortcut", "Alle Mausrad-Flags aus - keine Aenderung");
                    return;
                }

                if (!s_filterAdded)
                {
                    Application.AddMessageFilter(new WheelMessageFilter());
                    s_filterAdded = true;
                }
                Hooks.TraceMethodCall("Shortcut",
                    "Mausrad aktiviert: Strg=Seitenwechsel/Tabs, Shift=Zoom, Alt=Kamera horizontal");
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("Shortcut", "FEHLER: " + ex.Message);
            }
        }

        /// <summary>
        /// Faengt die Mausrad-Nachricht ab und verteilt sie je nach Modifikator.
        /// </summary>
        private sealed class WheelMessageFilter : IMessageFilter
        {
            /// <summary>
            /// PreFilterMessage: true = Nachricht wird gefiltert (nicht weitergeben),
            /// false = Nachricht laeuft normal weiter.
            /// </summary>
            public bool PreFilterMessage(ref Message m)
            {
                try
                {
                    if (m.Msg != WM_MOUSEWHEEL) return false;

                    var keys = Control.ModifierKeys;
                    bool ctrl = (keys & Keys.Control) != 0;
                    bool shift = (keys & Keys.Shift) != 0;
                    bool alt = (keys & Keys.Alt) != 0;

                    // Ohne Modifikator: normales Scrollen (Kamera vertikal) - unveraendert.
                    if (!ctrl && !shift && !alt) return false;

                    // Strg+Shift oder Strg+Alt sind Kombinationen, die es nicht gibt.
                    if (ctrl && (shift || alt)) return false;

                    // LParam enthaelt die Bildschirmkoordinaten des Mauszeigers,
                    // WParam (high word) das Raddelta.
                    int lp = m.LParam.ToInt32();
                    var screen = new System.Drawing.Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                    int delta = (short)((long)m.WParam >> 16);

                    // 1) Editorfenster (frmProcess) unter dem Mauszeiger suchen.
                    var editor = FindEditorAt(screen);

                    if (ctrl)
                    {
                        // Im Editor: Pages im Tabcontrol wechseln.
                        if (editor != null
                            && BpPatchConfig.GetShortcutFlag(c => c.CtrlWheelSwitchesEditorPages, true))
                        {
                            return SwitchEditorPage(editor, delta);
                        }

                        // Im Hauptfenster: Tabs wechseln.
                        var main = FindMainForm();
                        if (main != null
                            && BpPatchConfig.GetShortcutFlag(c => c.CtrlWheelSwitchesTabs, true))
                        {
                            var tabs = GetMember(main, "tcModuleSwitcher") as TabControl;
                            if (tabs != null && tabs.Visible && tabs.TabCount > 1)
                            {
                                SwitchTab(tabs, delta < 0 ? 1 : -1);
                                return true;
                            }
                        }
                        return false;
                    }

                    // Ab hier: nur sinnvoll, wenn der Zeiger im Editor-Canvas steht.
                    if (editor == null) return false;

                    if (shift)
                    {
                        if (!BpPatchConfig.GetShortcutFlag(c => c.ShiftWheelZooms, true)) return false;
                        return Zoom(editor, delta);
                    }

                    if (alt)
                    {
                        if (!BpPatchConfig.GetShortcutFlag(c => c.AltWheelCameraHorizontal, true)) return false;
                        return MoveCameraX(editor, delta);
                    }

                    return false;
                }
                catch (Exception ex)
                {
                    Hooks.TraceMethodCall("Shortcut", "FEHLER (Mausrad): " + ex.Message);
                    return false;
                }
            }

            /// <summary>
            /// Wechselt die Page im Tabcontrol des Editors auf die naechste
            /// (Mausrad runter) bzw. vorherige (Mausrad hoch).
            /// </summary>
            private static bool SwitchEditorPage(object editor, int delta)
            {
                try
                {
                    var viewer = GetMember(editor, "mProcessViewer");
                    if (viewer == null) return false;

                    var tabs = GetMember(viewer, "tcPages") as TabControl;
                    if (tabs == null || !tabs.Visible) return false;

                    int count = tabs.TabCount;
                    if (count <= 1) return false;

                    int current = tabs.SelectedIndex;
                    int step = delta < 0 ? 1 : -1;
                    int next = ((current + step) % count + count) % count;
                    if (next == current) return false;

                    var page = tabs.TabPages[next];
                    if (page == null) return false;

                    // Die Seite des Processes bestimmen: der Name der TabPage ist
                    // die Guid des Subsheet (die erste Seite heisst "Global" und
                    // hat die leere Guid).
                    Guid guid = Guid.Empty;
                    Guid parsed;
                    if (!string.IsNullOrEmpty(page.Name) && Guid.TryParse(page.Name, out parsed))
                        guid = parsed;

                    // 1) Auswahl im Tabcontrol - loest die Original-Logik des
                    //    Viewers aus (Startparameter, Neuzeichnen).
                    InvokeSelectTabByGuid(viewer, guid);

                    // 2) Aktive Seite im Prozess setzen - der Ereignis-Handler
                    //    tut das nur, wenn er bei geladenem Viewer laeuft.
                    var process = GetMember(viewer, "Process");
                    if (process != null)
                    {
                        var active = GetGuid(process, "GetActiveSubSheet");
                        if (active != guid)
                            InvokeSetActiveSubSheet(process, guid);
                    }

                    Hooks.TraceMethodCall("Shortcut",
                        "Seitenwechsel per Strg+Mausrad -> Page " + next + " von " + count
                        + " (" + page.Text + ")");
                    return true;
                }
                catch (Exception ex)
                {
                    Hooks.TraceMethodCall("Shortcut", "FEHLER (Seitenwechsel): " + ex.Message);
                    return false;
                }
            }

            /// <summary>Ruft die private Methode SelectTabByGuid des Viewers auf.</summary>
            private static void InvokeSelectTabByGuid(object viewer, Guid guid)
            {
                try
                {
                    var mi = viewer.GetType().GetMethod("SelectTabByGuid",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi == null) return;
                    mi.Invoke(viewer, new object[] { guid });
                }
                catch { }
            }

            /// <summary>Ruft SetActiveSubSheet des Prozesses auf.</summary>
            private static void InvokeSetActiveSubSheet(object process, Guid guid)
            {
                try
                {
                    var mi = process.GetType().GetMethod("SetActiveSubSheet",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi == null) return;
                    mi.Invoke(process, new object[] { guid });
                }
                catch { }
            }

            /// <summary>Liest eine Guid aus einer Methode ohne Parameter (z. B. GetActiveSubSheet).</summary>
            private static Guid GetGuid(object target, string method)
            {
                try
                {
                    var mi = target.GetType().GetMethod(method,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi == null) return Guid.Empty;
                    var value = mi.Invoke(target, null);
                    return value is Guid ? (Guid)value : Guid.Empty;
                }
                catch { return Guid.Empty; }
            }

            /// <summary>Zoomt im Editor-Canvas (ersetzt die Originalbelegung Strg).</summary>
            private static bool Zoom(object editor, int delta)
            {
                try
                {
                    var viewer = GetMember(editor, "mProcessViewer");
                    if (viewer == null) return false;
                    if (!GetBoolMember(viewer, "MouseWheelEnabled", true)) return false;

                    string method = delta < 0 ? "ZoomOut" : "ZoomIn";
                    var mi = viewer.GetType().GetMethod(method,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi == null) return false;

                    mi.Invoke(viewer, null);
                    Hooks.TraceMethodCall("Shortcut", "Zoom per Shift+Mausrad -> " + method);
                    return true;
                }
                catch (Exception ex)
                {
                    Hooks.TraceMethodCall("Shortcut", "FEHLER (Zoom): " + ex.Message);
                    return false;
                }
            }

            /// <summary>Bewegt die Kamera horizontal (ersetzt die Originalbelegung Shift).</summary>
            private static bool MoveCameraX(object editor, int delta)
            {
                try
                {
                    var viewer = GetMember(editor, "mProcessViewer");
                    if (viewer == null) return false;
                    if (!GetBoolMember(viewer, "MouseWheelEnabled", true)) return false;

                    var process = GetMember(viewer, "Process");
                    if (process == null) return false;

                    float grid = 15f;
                    var gridMember = GetMember(viewer, "ciGridSize");
                    if (gridMember != null)
                    {
                        try { grid = Convert.ToSingle(gridMember); } catch { }
                    }
                    float step = 1.4f * grid;

                    float x = GetFloat(process, "GetCameraX");
                    if (float.IsNaN(x)) return false;
                    float target = delta < 0 ? x - step : x + step;

                    var setMethod = process.GetType().GetMethod("SetCameraX",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (setMethod == null) return false;
                    setMethod.Invoke(process, new object[] { target });

                    InvokeInvalidate(viewer);
                    Hooks.TraceMethodCall("Shortcut",
                        "Kamera horizontal per Alt+Mausrad -> x=" + target.ToString("0.##"));
                    return true;
                }
                catch (Exception ex)
                {
                    Hooks.TraceMethodCall("Shortcut", "FEHLER (Kamera): " + ex.Message);
                    return false;
                }
            }

            /// <summary>Wechselt auf den naechsten (Vorwaerts) bzw. vorherigen Tab.</summary>
            private static void SwitchTab(TabControl tabs, int direction)
            {
                try
                {
                    int count = tabs.TabCount;
                    if (count <= 1) return;

                    int current = tabs.SelectedIndex;
                    for (int step = 1; step <= count; step++)
                    {
                        int index = ((current + direction * step) % count + count) % count;
                        var page = tabs.TabPages[index];
                        if (page == null || !page.Enabled) continue;
                        if (index == current) continue;
                        tabs.SelectedIndex = index;
                        Hooks.TraceMethodCall("Shortcut", "Tabwechsel per Strg+Mausrad -> Index " + index);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Hooks.TraceMethodCall("Shortcut", "FEHLER (Tabwechsel): " + ex.Message);
                }
            }

            /// <summary>
            /// Das Editorfenster (frmProcess), in dem der Mauszeiger steht.
            /// null = der Zeiger steht nicht in einem Editor.
            /// </summary>
            private static object FindEditorAt(System.Drawing.Point screen)
            {
                try
                {
                    foreach (Form form in Application.OpenForms)
                    {
                        if (!string.Equals(form.GetType().Name, "frmProcess", StringComparison.Ordinal)) continue;
                        if (!form.Visible) continue;
                        // Bei MDI-Kindern liegen Bounds im Client des Elternfensters -
                        // deshalb den Clientbereich in Bildschirmkoordinaten rechnen.
                        if (form.RectangleToScreen(form.ClientRectangle).Contains(screen)) return form;
                        if (form.Bounds.Contains(screen)) return form;
                    }
                }
                catch { }
                return null;
            }

            /// <summary>Findet das Hauptfenster der Blue-Prism-Anwendung.</summary>
            private static Form FindMainForm()
            {
                try
                {
                    foreach (Form form in Application.OpenForms)
                    {
                        if (GetMember(form, "tcModuleSwitcher") != null) return form;
                    }
                }
                catch { }
                return null;
            }

            /// <summary>Ruft InvalidateView des Viewers auf (falls vorhanden).</summary>
            private static void InvokeInvalidate(object viewer)
            {
                try
                {
                    var mi = viewer.GetType().GetMethod("InvalidateView",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi != null) mi.Invoke(viewer, null);
                }
                catch { }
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

        /// <summary>Ein bool-Mitglied (Default, wenn nicht lesbar).</summary>
        private static bool GetBoolMember(object target, string name, bool defaultValue)
        {
            try
            {
                var value = GetMember(target, name);
                if (value is bool) return (bool)value;
                if (value == null) return defaultValue;
                return Convert.ToBoolean(value);
            }
            catch { return defaultValue; }
        }

        /// <summary>Ruft eine float-Methode ohne Parameter auf (z. B. GetCameraX).</summary>
        private static float GetFloat(object target, string method)
        {
            try
            {
                var mi = target.GetType().GetMethod(method,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mi == null) return float.NaN;
                var value = mi.Invoke(target, null);
                return value == null ? float.NaN : Convert.ToSingle(value);
            }
            catch { return float.NaN; }
        }
    }
}
