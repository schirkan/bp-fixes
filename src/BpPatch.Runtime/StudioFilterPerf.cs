using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 01: Performance der Filterung im Studio-Treeview (Blue Prism Enterprise 7.5.1).
    ///
    /// Die Original-Filterkette (GroupTreeControl.aps) laeuft pro Tastendruck komplett durch:
    /// Gruppen-Cache invalidieren, Baum klonen, suchen, zuschneiden, ExpandAll.
    /// Dieser Hook ersetzt diese Kette und setzt die Massnahmen A, C, D und E um:
    ///
    /// A - Debounce: der Filter wird erst nach ~300 ms Ruhe angewandt (WinForms-Timer).
    /// C - gezieltes Expandieren: nur die Pfade zu den Treffern werden aufgeklappt,
    ///     statt den ganzen gefilterten Baum mit ExpandAll aufzublaetten.
    /// D - Match auf den Daten-Namen (TreeNode.Name) mit OrdinalIgnoreCase statt auf
    ///     TreeNode.Text mit CurrentCultureIgnoreCase.
    /// E - der Gruppen-Cache wird nicht bei jedem Tastendruck invalidiert, sondern nur
    ///     einmal zu Beginn einer Filtersitzung (sonst O(G^2)-Gruppensuche pro Tastendruck).
    ///
    /// Die Snapshot-/Klon-Logik von FilterableTreeView wird weiter genutzt (damit
    /// ClearFilter den Originalbaum wiederherstellt), aber ohne ExpandAll und mit
    /// eigenem Match/Prune/Expand.
    /// </summary>
    public static class StudioFilterPerf
    {
        /// <summary>Ruhezeit in Millisekunden, bevor der Filter angewandt wird.</summary>
        public const int DebounceMilliseconds = 300;

        /// <summary>
        /// Vergleichsmodus: gesetzt die Umgebungsvariable BP_PATCH_BASELINE=1, laeuft
        /// der Filter ueber den Originalpfad (ClearGroupCache + CurrentCultureIgnoreCase-
        /// Match + ExpandAll-Verhalten) statt ueber den optimierten Lauf. Damit laesst sich
        /// auf demselben Baum mit demselben Filtertext ein echter Vorher/Nachher-
        /// Vergleich messen - die Umgebungsvariable erreicht den Blue-Prism-Prozess
        /// ueber die Vererbung der Prozessumgebung des Launchers.
        /// </summary>
        public static bool BaselineMode
        {
            get
            {
                string value = Environment.GetEnvironmentVariable("BP_PATCH_BASELINE");
                return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
            }
        }

        private sealed class Pending
        {
            public Timer Timer;
            public string Text;
        }

        private static readonly Dictionary<object, Pending> _pending = new Dictionary<object, Pending>();
        private static readonly Dictionary<object, string> _lastApplied = new Dictionary<object, string>();
        private static readonly object _sync = new object();

        /// <summary>
        /// Ersatz fuer GroupTreeControl.aps(string). Wird bei jedem Tastendruck und bei
        /// jedem Aufruf von RefreshTreeFilter/ApplyEmptyFilter aufgerufen.
        /// </summary>
        public static void OnFilterRequested(object control, string text)
        {
            if (control == null) return;
            try
            {
                // Der optimierte Filterlauf gilt fuer ALLE GroupTreeControls -
                // auch fuer den Ressourcen-Baum und die Warteschlangen-Baeume im
                // Control Room. Diese litten unter dem Originalverfahren (ExpandAll
                // und Cache-Invalidierung pro Tastendruck).
                //
                // Der Debounce bleibt auf den Studio-Baum beschraenkt: dort war das
                // Flackern der rechten Leiste die Ursache. Die uebrigen Baeume
                // werden synchron gefiltert (kein Verzoegern, aber trotzdem ohne
                // ExpandAll und mit Match auf dem Daten-Namen).
                bool studioTree = IsStudioTree(control);

                if (string.IsNullOrWhiteSpace(text))
                {
                    // Leeren Filter sofort anwenden - da gibt es nichts zu debouncen.
                    CancelPending(control);
                    ApplyFilter(control, string.Empty);
                    return;
                }

                // Vergleichsmodus: statt des optimierten Laufs den Originalpfad
                // (ClearGroupCache + FilterByNode mit ExpandAll) verwenden und
                // die Dauer messen. Damit gibt es einen echten Vorher/Nachher-
                // Vergleich auf demselben Baum mit demselben Filtertext.
                if (BaselineMode)
                {
                    ApplyBaselineFilter(control, text);
                    return;
                }

                if (!studioTree)
                {
                    // Kein Debounce: der Filter wird sofort angewandt.
                    ApplyFilter(control, text);
                    return;
                }

                lock (_sync)
                {
                    Pending pending;
                    if (!_pending.TryGetValue(control, out pending))
                    {
                        pending = new Pending();
                        pending.Timer = new Timer();
                        pending.Timer.Interval = DebounceMilliseconds;
                        var captured = control;
                        pending.Timer.Tick += (sender, e) => OnTimerTick(captured);
                        _pending[control] = pending;
                        var disposable = control as System.ComponentModel.Component;
                        if (disposable != null)
                        {
                            disposable.Disposed += (sender, e) => Forget(captured);
                        }
                    }
                    pending.Text = text;
                    pending.Timer.Stop();
                    pending.Timer.Start();
                }
            }
            catch (Exception ex)
            {
                Log("Filteranforderung fehlgeschlagen: " + ex.Message);
            }
        }

        private static void OnTimerTick(object control)
        {
            string text;
            lock (_sync)
            {
                Pending pending;
                if (!_pending.TryGetValue(control, out pending)) return;
                pending.Timer.Stop();
                text = pending.Text;
            }
            ApplyFilter(control, text);
        }

        /// <summary>Entfernt den Debounce-Timer eines Controls (z. B. beim Dispose).</summary>
        private static void Forget(object control)
        {
            lock (_sync)
            {
                Pending pending;
                if (!_pending.TryGetValue(control, out pending)) return;
                pending.Timer.Stop();
                pending.Timer.Dispose();
                _pending.Remove(control);
                _lastApplied.Remove(control);
            }
        }

        private static void CancelPending(object control)
        {
            lock (_sync)
            {
                Pending pending;
                if (!_pending.TryGetValue(control, out pending)) return;
                pending.Timer.Stop();
            }
        }

        /// <summary>
        /// Wendet den Filter tatsaechlich an. Wird nach der Ruhezeit (Debounce) oder
        /// direkt bei leerem Filtertext aufgerufen.
        /// </summary>
        public static void ApplyFilter(object control, string text)
        {
            if (control == null) return;
            var watch = Stopwatch.StartNew();
            try
            {
                TreeView tree = GetTreeView(control);
                if (tree == null)
                {
                    Log("Kein TreeView am Control gefunden - Filter nicht angewandt");
                    return;
                }

                if (string.IsNullOrWhiteSpace(text))
                {
                    InvokeClearFilter(tree);
                    SetIsFiltered(control, false);
                    RememberApplied(control, string.Empty);
                    Log("Filter geleert (" + watch.ElapsedMilliseconds + " ms)");
                    return;
                }

                // Massnahme E: den Gruppen-Cache nur zu Beginn einer Filtersitzung leeren,
                // nicht bei jedem Tastendruck (ClearLocalGroupCache -> O(G^2) bei der
                // anschliessenden Gruppensuche).
                EnsureGroupCacheClearedOnce(control, text);

                int matches = FilterTreeView(tree, text);
                SetIsFiltered(control, true);
                RememberApplied(control, text);
                Log("Filter angewandt" + TreeContext(control) + ": '" + text + "' Treffer=" + matches
                    + " Knoten=" + CountNodes(tree.Nodes)
                    + " Dauer=" + watch.ElapsedMilliseconds + " ms");
            }
            catch (Exception ex)
            {
                Log("Filter fehlgeschlagen: " + ex.Message);
            }
        }

        /// <summary>
        /// Filtert den TreeView: Snapshot + Klon (wie der Original), aber Match auf den
        /// Daten-Namen, Prune ohne ExpandAll und gezieltes Expandieren der Trefferpfade.
        /// </summary>
        public static int FilterTreeView(TreeView tree, string text)
        {
            if (tree == null) throw new ArgumentNullException("tree");
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("text");

            Type type = tree.GetType();
            Type stateType = FindStateType(type);
            if (stateType == null) throw new InvalidOperationException("FilterState-Typ nicht gefunden: " + type.FullName);

            FieldInfo stateField = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .FirstOrDefault(f => f.FieldType == stateType);
            if (stateField == null) throw new InvalidOperationException("FilterState-Feld nicht gefunden: " + type.FullName);

            ConstructorInfo ctor = stateType.GetConstructor(new[] { typeof(TreeView) });
            MethodInfo restore = stateType.GetMethod("c", new[] { typeof(TreeView), typeof(bool), typeof(bool) });
            if (ctor == null || restore == null) throw new InvalidOperationException("FilterState-API unerwartet: " + stateType.FullName);

            tree.BeginUpdate();
            try
            {
                object state = stateField.GetValue(tree);
                if (state == null)
                {
                    // Der Snapshot zieht die Knoten aus dem TreeView heraus (Originale bleiben
                    // im Snapshot) - danach werden Klone zurueckgespielt.
                    state = ctor.Invoke(new object[] { tree });
                    stateField.SetValue(tree, state);
                }
                restore.Invoke(state, new object[] { tree, true, true });

                var matches = new List<TreeNode>();
                CollectMatches(tree.Nodes, text, matches);

                var keep = new HashSet<TreeNode>();
                foreach (TreeNode match in matches)
                {
                    TreeNode node = match;
                    while (node != null)
                    {
                        keep.Add(node);
                        node = node.Parent;
                    }
                }

                Prune(tree.Nodes, keep);
                ExpandMatchPaths(matches);
                RaiseFilterApplied(tree);

                try
                {
                    if (tree.SelectedNode != null) tree.TopNode = tree.SelectedNode;
                    else if (tree.Nodes.Count > 0) tree.TopNode = tree.Nodes[0];
                }
                catch { }

                return matches.Count;
            }
            finally
            {
                tree.EndUpdate();
            }
        }

        /// <summary>
        /// Massnahme D: Match auf den Daten-Namen (TreeNode.Name) mit OrdinalIgnoreCase.
        /// Der Name ist der echte Objekt-/Gruppennamen; TreeNode.Text ist der lokalisierte
        /// Anzeigename. Damit die Suche auch in einer lokalisierten Oberflaeche greift,
        /// wird zusaetzlich der Anzeigename geprueft - ebenfalls OrdinalIgnoreCase
        /// (der Original verglich mit CurrentCultureIgnoreCase, das deutlich teurer ist).
        /// </summary>
        private static void CollectMatches(TreeNodeCollection nodes, string text, List<TreeNode> matches)
        {
            foreach (TreeNode node in nodes)
            {
                if (Matches(node.Name, text) || Matches(node.Text, text))
                {
                    matches.Add(node);
                }
                CollectMatches(node.Nodes, text, matches);
            }
        }

        private static bool Matches(string value, string text)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Entfernt alle Aeste, die keine Treffer enthalten (wie der Original).</summary>
        private static void Prune(TreeNodeCollection nodes, HashSet<TreeNode> keep)
        {
            foreach (TreeNode node in nodes.Cast<TreeNode>().ToList())
            {
                if (keep.Contains(node))
                    Prune(node.Nodes, keep);
                else
                    node.Remove();
            }
        }

        /// <summary>
        /// Massnahme C: klappt nur die Pfade zu den Treffern auf - der Original ruft
        /// ExpandAll() auf und thereby den kompletten gefilterten Baum.
        /// </summary>
        private static void ExpandMatchPaths(List<TreeNode> matches)
        {
            foreach (TreeNode match in matches)
            {
                TreeNode lowest = null;
                for (TreeNode ancestor = match.Parent; ancestor != null; ancestor = ancestor.Parent)
                {
                    if (!ancestor.IsExpanded) { lowest = ancestor; break; }
                }
                if (lowest != null) lowest.Expand();
            }
        }

        /// <summary>Loest das FilterApplied-Ereignis des TreeViews aus (wie der Original).</summary>
        private static void RaiseFilterApplied(TreeView tree)
        {
            try
            {
                MethodInfo raise = tree.GetType().GetMethod("OnFilterApplied", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(EventArgs) }, null);
                if (raise != null) raise.Invoke(tree, new object[] { EventArgs.Empty });
            }
            catch { }
        }

        /// <summary>Sucht den privaten FilterState-Typ (verschachtelte Klasse mit TreeView-Konstruktor).</summary>
        /// <summary>
        /// Liefert eine kurze Beschreibung des Baums (Kontext des Controls) fuer das Log.
        /// Damit ist sichtbar, welcher Baum (Studio, Ressourcen, Warteschlangen ...)
        /// wie lange braucht.
        /// </summary>
        private static string TreeContext(object control)
        {
            try
            {
                var names = new List<string>();
                object current = control;
                for (int i = 0; i < 10 && current != null; i++)
                {
                    string name = current.GetType().Name;
                    if (name != "GroupTreeControl" && name != "TreeViewAndFilter")
                        names.Add(name);
                    var parent = current.GetType().GetProperty("Parent", BindingFlags.Instance | BindingFlags.Public);
                    if (parent == null) break;
                    current = parent.GetValue(current, null);
                }
                if (names.Count == 0) return "";
                names.Reverse();
                return " [" + string.Join(" > ", names) + "]";
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Prueft, ob der Baum zum Studio gehoert. Der GroupTreeControl haengt in der
        /// ctlDevelopView (splitPanel.Panel1), also reicht der Elternpfad.
        /// </summary>
        private static bool IsStudioTree(object control)
        {
            object current = control;
            for (int i = 0; i < 8 && current != null; i++)
            {
                if (current.GetType().Name == "ctlDevelopView") return true;
                var parent = current.GetType().GetProperty("Parent", BindingFlags.Instance | BindingFlags.Public);
                if (parent == null) return false;
                current = parent.GetValue(current, null);
            }
            return false;
        }

        /// <summary>
        /// Vergleichslauf: bildet den Originalpfad von GroupTreeControl.aps exakt nach
        /// (ClearGroupCache -> ClearFilter bei aktivem Filter -> FilterByNode mit
        /// CurrentCultureIgnoreCase auf TreeNode.Text). FilterByNode macht intern
        /// Snapshot/Klon und ExpandAll() - genau die Teile, die Fix 01 vermeidet.
        /// Die gemessene Dauer ist damit die Vergleichsbasis (ungepatcht).
        /// </summary>
        private static void ApplyBaselineFilter(object control, string text)
        {
            if (control == null) return;
            var watch = Stopwatch.StartNew();
            try
            {
                try
                {
                    var clearCache = control.GetType().GetMethod("ClearGroupCache", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    if (clearCache != null) clearCache.Invoke(control, null);
                }
                catch (Exception ex)
                {
                    Log("ClearGroupCache fehlgeschlagen: " + (ex.InnerException ?? ex).Message);
                }

                TreeView tree = GetTreeView(control);
                if (tree == null) return;

                if (IsTreeFiltered(tree)) InvokeClearFilter(tree);

                var filterByNode = tree.GetType().GetMethod("FilterByNode", BindingFlags.Instance | BindingFlags.Public, null,
                    new[] { typeof(Func<TreeNode, bool>) }, null);
                if (filterByNode != null)
                {
                    var search = text;
                    Func<TreeNode, bool> predicate = node => node.Text != null
                        && node.Text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
                    filterByNode.Invoke(tree, new object[] { predicate });
                }

                Log("Baseline (Originalpfad)" + TreeContext(control) + ": '" + text + "'"
                    + " Knoten=" + CountNodes(tree.Nodes)
                    + " Dauer=" + watch.ElapsedMilliseconds + " ms");
            }
            catch (Exception ex)
            {
                Log("Baseline-Filterlauf fehlgeschlagen: " + ex.Message);
            }
        }

        /// <summary>
        /// Originalverhalten des Filterlaufs (wie Blue Prism es ohne Patch macht):
        /// Gruppen-Cache leeren, Filter zuruecksetzen, dann ueber TreeNode.Text mit
        /// CurrentCultureIgnoreCase filtern - ohne Debounce, sofort.
        /// </summary>
        private static void ApplyLegacyFilter(object control, string text)
        {
            try
            {
                // Der Cache-Reset darf den Filterlauf nicht abbrechen (im Studio gibt es
                // Knoten ohne IGroupMember-Tag, was in ClearGroupCache eine Ausnahme wirft).
                try
                {
                    var clearCache = control.GetType().GetMethod("ClearGroupCache", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                    if (clearCache != null) clearCache.Invoke(control, null);
                }
                catch (Exception ex)
                {
                    Log("ClearGroupCache fehlgeschlagen: " + (ex.InnerException ?? ex).Message);
                }

                TreeView tree = GetTreeView(control);
                if (tree == null) return;

                if (string.IsNullOrWhiteSpace(text))
                {
                    InvokeClearFilter(tree);
                    SetIsFiltered(control, false);
                    return;
                }

                if (IsTreeFiltered(tree)) InvokeClearFilter(tree);

                var filterByNode = tree.GetType().GetMethod("FilterByNode", BindingFlags.Instance | BindingFlags.Public, null,
                    new[] { typeof(Func<TreeNode, bool>) }, null);
                if (filterByNode != null)
                {
                    var search = text;
                    Func<TreeNode, bool> predicate = node => node.Text != null
                        && node.Text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
                    filterByNode.Invoke(tree, new object[] { predicate });
                }

                SetIsFiltered(control, IsTreeFiltered(tree));
            }
            catch (Exception ex)
            {
                Log("Originalfilterlauf fehlgeschlagen: " + ex.Message);
            }
        }

        private static bool IsTreeFiltered(TreeView tree)
        {
            try
            {
                var prop = tree.GetType().GetProperty("IsFiltered", BindingFlags.Instance | BindingFlags.Public);
                if (prop == null) return false;
                var value = prop.GetValue(tree, null);
                return value is bool && (bool)value;
            }
            catch { return false; }
        }
        private static Type FindStateType(Type treeType)
        {
            foreach (Type nested in treeType.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (nested.GetConstructor(new[] { typeof(TreeView) }) == null) continue;
                if (nested.GetMethod("c", new[] { typeof(TreeView), typeof(bool), typeof(bool) }) == null) continue;
                return nested;
            }
            return null;
        }

        private static TreeView GetTreeView(object control)
        {
            Type type = control.GetType();
            FieldInfo field = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .FirstOrDefault(f => f.Name == "tvGroups" && typeof(TreeView).IsAssignableFrom(f.FieldType));
            if (field == null)
            {
                field = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .FirstOrDefault(f => typeof(TreeView).IsAssignableFrom(f.FieldType));
            }
            if (field == null) return null;
            return field.GetValue(control) as TreeView;
        }

        private static void InvokeClearFilter(TreeView tree)
        {
            MethodInfo clear = tree.GetType().GetMethod("ClearFilter", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (clear != null) clear.Invoke(tree, null);
        }

        private static void SetIsFiltered(object control, bool value)
        {
            try
            {
                FieldInfo field = control.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .FirstOrDefault(f => f.FieldType == typeof(bool) && f.Name.IndexOf("IsFiltered", StringComparison.OrdinalIgnoreCase) >= 0);
                if (field != null) field.SetValue(control, value);
            }
            catch { }
        }

        /// <summary>
        /// Massnahme E: ClearGroupCache nur beim Start einer Filtersitzung aufrufen,
        /// damit die teure Gruppensuche nicht bei jedem Tastendruck wiederholt wird.
        /// </summary>
        private static void EnsureGroupCacheClearedOnce(object control, string text)
        {
            string previous;
            lock (_sync)
            {
                _lastApplied.TryGetValue(control, out previous);
            }
            if (!string.IsNullOrEmpty(previous)) return;

            try
            {
                MethodInfo clear = control.GetType().GetMethod("ClearGroupCache", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (clear != null) clear.Invoke(control, null);
            }
            catch { }
        }

        private static void RememberApplied(object control, string text)
        {
            lock (_sync)
            {
                _lastApplied[control] = text ?? string.Empty;
            }
        }

        private static int CountNodes(TreeNodeCollection nodes)
        {
            int count = 0;
            foreach (TreeNode node in nodes)
            {
                count += 1 + CountNodes(node.Nodes);
            }
            return count;
        }

        private static void Log(string message)
        {
            Hooks.TraceMethodCall("StudioFilterPerf", message);
        }
    }
}
