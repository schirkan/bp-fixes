using System;
using System.Reflection;
using System.Windows.Forms;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 05: das Schliessen eines Editorfensters darf den Studio-Tab im Hauptfenster
    /// nicht mehr neu aufbauen.
    ///
    /// Originalverhalten (ctlDevelopView.pd): beim Schliessen des Editors wird der
    /// Lock-Status des Process-Knotens aktualisiert und anschliessend der komplette
    /// Gruppenbaum neu geladen (pb -> pa) sowie die Studio-Ansicht des Hauptfensters
    /// aktualisiert (ls.RefreshView). Genau dieser Reload erzeugt den sichtbaren
    /// Refresh des Studio-Tabs.
    ///
    /// Der Fix ersetzt nur diesen einen Rumpf: der Lock-Status des betroffenen Knotens
    /// wird weiterhin aktualisiert, der Reload entfaellt.
    /// </summary>
    public static class StudioRefreshHooks
    {
        /// <summary>
        /// Ersetzt den Rumpf von ctlDevelopView.pd (Ereignis FormClosed des Editors).
        /// </summary>
        public static void OnEditorFormClosed(object ctlDevelopView, object sender, FormClosedEventArgs args)
        {
            try
            {
                if (sender == null || sender.GetType().Name != "frmProcess")
                {
                    // Die Originalimplementierung handelt in diesem Fall ebenfalls nicht.
                    return;
                }

                if (!BpPatchConfig.IsFeatureEnabled(BpPatchConfig.Fix05))
                {
                    // Flag ist aus: das Originalverhalten wird nachgeahmt (Reload).
                    InvokeOriginalReload(ctlDevelopView);
                    return;
                }

                UpdateLockStatus(ctlDevelopView, sender);
                Hooks.TraceMethodCall("StudioRefresh", "Editorfenster geschlossen - Studio-Refresh unterdrueckt (Lock-Status aktualisiert)");
            }
            catch (Exception ex)
            {
                Hooks.TraceMethodCall("StudioRefresh", "FEHLER beim Schliessen des Editors: " + ex.Message);
            }
        }

        /// <summary>
        /// Aktualisiert den Lock-Status des Process-Knotens im Studio-Baum - das ist die
        /// einzige Aktion, die beim Schliessen des Editors noetig ist.
        /// </summary>
        private static void UpdateLockStatus(object ctlDevelopView, object editor)
        {
            var groups = GetMember(ctlDevelopView, "gtGroups");
            if (groups == null) return;

            var idMethod = editor.GetType().GetMethod("GetProcessID", BindingFlags.Instance | BindingFlags.Public);
            if (idMethod == null) return;
            var processId = idMethod.Invoke(editor, null);
            if (processId == null) return;

            var nodeMethod = groups.GetType().GetMethod("GetNodeFor", new[] { typeof(Guid) });
            if (nodeMethod == null) return;
            var node = nodeMethod.Invoke(groups, new object[] { processId });
            if (node == null) return;

            var tagProperty = node.GetType().GetProperty("Tag", BindingFlags.Instance | BindingFlags.Public);
            if (tagProperty == null) return;
            var tag = tagProperty.GetValue(node, null);
            if (tag == null) return;

            var lockMethod = tag.GetType().GetMethod("UpdateLockStatus", BindingFlags.Instance | BindingFlags.Public);
            if (lockMethod == null) return;
            lockMethod.Invoke(tag, null);
        }

        /// <summary>Ruft das Originalverhalten (privater Reload) auf - nur als Rueckfall.</summary>
        private static void InvokeOriginalReload(object ctlDevelopView)
        {
            if (ctlDevelopView == null) return;
            var reload = ctlDevelopView.GetType().GetMethod("pb", BindingFlags.Instance | BindingFlags.NonPublic);
            if (reload == null) return;
            reload.Invoke(ctlDevelopView, null);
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
