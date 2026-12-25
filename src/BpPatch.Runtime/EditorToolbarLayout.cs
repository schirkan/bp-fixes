using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 04: neue Initialisierung der Editor-Toolbars.
    ///
    /// Beim Oeffnen des Editorfensters (frmProcess) wird die Anordnung der Toolbars
    /// normalisiert:
    ///  - die linke Werkzeugpalette (toolstripTools) ist immer sichtbar,
    ///  - die Skills-Leiste rechts (SkillsToolbarPanel) ist initial ausgeblendet,
    ///  - die oberen Toolbars werden gemaess der Zeilen aus der zentralen Config
    ///    platziert (Standard: dieselbe Aufteilung wie in den Designer-Resources).
    ///
    /// Die Vorgaben kommen aus der zentralen Config (bp-patch.config.json) neben dem
    /// Launcher - so lassen sich neue Defaults ohne Codeaenderung setzen.
    /// </summary>
    public static class EditorToolbarLayout
    {
        /// <summary>Standard-Anordnung aus den Designer-Resources (AutomateUI.frmProcess.resources).</summary>
        private static readonly Dictionary<string, int> DefaultX = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "standard", 4 },
            { "font", 364 },
            { "debug", 4 },
            { "search", 533 },
        };

        private static readonly Dictionary<string, int> DefaultY = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "standard", 44 },
            { "font", 44 },
            { "debug", 74 },
            { "search", 74 },
        };

        /// <summary>Toolbar-Name (Config) -> Feldname der ToolStrip-Eigenschaft in frmProcess.</summary>
        private static readonly Dictionary<string, string> ToolbarProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "standard", "toolstripStandard" },
            { "font", "toolstripFont" },
            { "debug", "toolstripDebug" },
            { "search", "toolstripSearch" },
            { "tools", "toolstripTools" },
        };

        /// <summary>Toolbar-Name (Config) -> Menuepunkt im Menue "Tools".</summary>
        private static readonly Dictionary<string, string> MenuProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "standard", "mnuToolsStandard" },
            { "font", "mnuToolsFont" },
            { "debug", "mnuToolsDebug" },
            { "search", "mnuToolsSearch" },
            { "tools", "mnuToolsTools" },
        };

        /// <summary>
        /// Wird nach der Positionswiederherstellung der Blue-Prism-Implementierung aufgerufen
        /// (frmProcess.OnShown, aftercall UpdateToolStripPositioning). Die Vorgaben aus der
        /// Config gewinnen damit gegenueber gespeicherten Positionen.
        /// </summary>
        public static void ApplyLayout(object form)
        {
            try
            {
                if (form == null) return;
                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix04))
                {
                    Hooks.TraceMethodCall("EditorLayout", "Fix 04 deaktiviert - Anordnung unveraendert");
                    return;
                }

                var cfg = BpPatchConfig.Current.EditorToolbars;
                bool applyLayout = BpPatchConfig.GetEditorFlag(c => c.ApplyLayout, true);
                bool toolsVisible = BpPatchConfig.GetEditorFlag(c => c.ToolsToolboxVisible, true);
                bool skillsVisible = BpPatchConfig.GetEditorFlag(c => c.SkillsToolbarVisible, false);

                var container = GetMember(form, "toolstripCont") as ToolStripContainer;
                if (container == null)
                {
                    Hooks.TraceMethodCall("EditorLayout", "toolstripCont nicht gefunden - Anordnung nicht angewendet");
                    return;
                }

                var top = container.TopToolStripPanel;
                var left = container.LeftToolStripPanel;

                // 1) Sichtbarkeit der oberen Toolbars
                var visible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                {
                    { "standard", BpPatchConfig.GetEditorFlag(c => c.StandardVisible, true) },
                    { "font", BpPatchConfig.GetEditorFlag(c => c.FontVisible, true) },
                    { "debug", BpPatchConfig.GetEditorFlag(c => c.DebugVisible, true) },
                    { "search", BpPatchConfig.GetEditorFlag(c => c.SearchVisible, true) },
                };

                // 2) Positionen: Zeilen aus der Config, sonst die Designer-Vorgabe
                var positions = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in DefaultX) positions[kv.Key] = new Point(kv.Value, DefaultY[kv.Key]);

                var rows = cfg == null ? null : cfg.Rows;
                if (rows != null && rows.Count > 0)
                {
                    foreach (var row in rows)
                    {
                        if (row == null || row.Toolbars == null) continue;
                        foreach (var entry in row.Toolbars)
                        {
                            if (entry == null || string.IsNullOrEmpty(entry.Name)) continue;
                            positions[entry.Name] = new Point(entry.X, row.Y);
                        }
                    }
                }

                foreach (var name in new[] { "standard", "font", "debug", "search" })
                {
                    var strip = GetMember(form, ToolbarProperties[name]) as ToolStrip;
                    if (strip == null) continue;
                    bool vis = visible[name];
                    SetVisible(strip, vis);
                    SetMenuChecked(form, MenuProperties[name], vis);
                    if (applyLayout)
                    {
                        Point p;
                        if (!positions.TryGetValue(name, out p)) continue;
                        MoveTo(top, strip, p);
                    }
                }

                // 3) Linke Werkzeugpalette: immer sichtbar, immer im linken Panel
                var tools = GetMember(form, "toolstripTools") as ToolStrip;
                if (tools != null)
                {
                    if (toolsVisible)
                    {
                        // Die Werkzeugpalette wird in manchen Modi in mHiddenToolStrips
                        // aufgenommen und dadurch ausgeblendet - das wird rueckgaengig
                        // gemacht, damit sie dauerhaft sichtbar bleibt.
                        var hidden = GetMember(form, "mHiddenToolStrips");
                        if (hidden != null)
                        {
                            var toRemove = new List<object>();
                            foreach (var item in (IEnumerable)hidden)
                            {
                                if (item != null && ReferenceEquals(item, tools)) toRemove.Add(item);
                            }
                            foreach (var item in toRemove) RemoveFromCollection(hidden, item);
                        }
                        if (left != null && !ReferenceEquals(tools.Parent, left))
                        {
                            if (tools.Parent != null) tools.Parent.Controls.Remove(tools);
                            left.Controls.Add(tools);
                        }
                        SetVisible(tools, true);
                        SetMenuChecked(form, "mnuToolsTools", true);
                    }
                    else
                    {
                        SetVisible(tools, false);
                        SetMenuChecked(form, "mnuToolsTools", false);
                    }
                }

                // 4) Skills-Leiste rechts: initial ausgeblendet
                var skillsPanel = GetMember(form, "SkillsToolbarPanel") as Control;
                if (skillsPanel != null)
                {
                    var menu = GetMember(form, "SkillToolbarVisiblityToolStripMenuItem") as ToolStripMenuItem;
                    if (menu != null && menu.Checked != skillsVisible)
                    {
                        // Das Setzen von Checked loest das CheckedChanged-Ereignis aus,
                        // das die Sichtbarkeit des Panels setzt.
                        menu.Checked = skillsVisible;
                    }
                    skillsPanel.Visible = skillsVisible;
                }

                Hooks.TraceMethodCall("EditorLayout", "Anordnung gesetzt: Werkzeugpalette="
                    + (tools != null && tools.Visible ? "sichtbar" : "ausgeblendet")
                    + ", Skills-Leiste=" + (skillsVisible ? "sichtbar" : "ausgeblendet")
                    + ", applyLayout=" + applyLayout);
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("EditorLayout", "FEHLER: " + ex.Message);
            }
        }

        /// <summary>Entfernt ein Element aus einer Collection (List oder generische ICollection).</summary>
        private static void RemoveFromCollection(object collection, object item)
        {
            try
            {
                var list = collection as IList;
                if (list != null)
                {
                    list.Remove(item);
                    return;
                }
                var remove = collection.GetType().GetMethod("Remove", BindingFlags.Instance | BindingFlags.Public);
                if (remove != null && remove.GetParameters().Length == 1)
                    remove.Invoke(collection, new object[] { item });
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("EditorLayout", "Element konnte nicht aus der Liste entfernt werden: " + ex.Message);
            }
        }

        /// <summary>ToolStrip in ein Panel umhaengen und positionieren.</summary>
        private static void MoveTo(ToolStripPanel panel, ToolStrip strip, Point location)
        {
            if (panel == null || strip == null) return;
            try
            {
                if (!ReferenceEquals(strip.Parent, panel))
                {
                    if (strip.Parent != null) strip.Parent.Controls.Remove(strip);
                    panel.Controls.Add(strip);
                }
                strip.Location = location;
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("EditorLayout", "Toolstrip konnte nicht platziert werden: " + ex.Message);
            }
        }

        private static void SetVisible(ToolStrip strip, bool visible)
        {
            if (strip == null) return;
            strip.Visible = visible;
        }

        /// <summary>Menuepunkt "Tools" passend zum Zustand der Toolbar setzen.</summary>
        private static void SetMenuChecked(object form, string propertyName, bool isChecked)
        {
            var menu = GetMember(form, propertyName) as ToolStripMenuItem;
            if (menu == null) return;
            try
            {
                if (menu.Checked != isChecked) menu.Checked = isChecked;
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("EditorLayout", "Menuepunkt " + propertyName + " nicht setzbar: " + ex.Message);
            }
        }

        /// <summary>
        /// Holt ein Mitglied (zuerst Property, dann Feld) ueber Reflection. Die BP-Felder
        /// sind zum Teil internal - deshalb werden auch nicht-oeffentliche Member gesucht.
        /// </summary>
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
