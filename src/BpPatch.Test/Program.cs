using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BpPatch.Runtime.Plugin;

namespace BpPatch.Test
{
    /// <summary>
    /// Laufzeit-Rauchtest: laedt die gepatchte AutomateUI.dll und prueft, dass
    /// - alle Abhaengigkeiten aufloesbar sind,
    /// - der Verweis auf BpPatch.Runtime zur Laufzeit aufgeloest wird,
    /// - die injizierten Hook-Aufrufe im IL vorhanden sind,
    /// - der Hook-Zustand (In-Memory) ueber die Assembly-Grenze hinweg funktioniert.
    ///
    /// Aufruf: BpPatch.Test.exe --smoke &lt;gepatchteDll&gt; &lt;shadowDir&gt;
    /// </summary>
    internal static class Program
    {
        private static int _failures;

        private static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "--smoke")
            {
                if (args.Length < 3)
                {
                    Console.WriteLine("Aufruf: --smoke <gepatchteDll> <shadowDir>");
                    return 2;
                }
                return Smoke(args[1], args[2]);
            }

            RunLogicTests();
            RunRestoreTests();
            return _failures == 0 ? 0 : 1;
        }

        private static void RunLogicTests()
        {
            Console.WriteLine("Fix 02 - Test der In-Memory-Filterlogik");
            Console.WriteLine();

            StudioFilterHooks.CaptureFilterText("Rechnung");
            Check("Filtertext wird gemerkt", StudioFilterHooks.LastFilterText == "Rechnung");

            StudioFilterHooks.CaptureFilterText(new FakeFilterEventArgs("Prozess"));
            Check("FilterEventArgs wird ausgewertet", StudioFilterHooks.LastFilterText == "Prozess");

            StudioFilterHooks.CaptureFilterText("");
            StudioFilterHooks.CaptureFilterText(null);
            StudioFilterHooks.CaptureFilterText(new FakeFilterEventArgs(""));
            Check("Leere Texte werden ignoriert", StudioFilterHooks.LastFilterText == "Prozess");

            StudioFilterHooks.CaptureFilterText("   ");
            Check("Whitespace wird ignoriert", StudioFilterHooks.LastFilterText == "Prozess");

            StudioFilterHooks.ClearFilterText();
            Check("Filter leeren setzt den Wert zurueck", StudioFilterHooks.LastFilterText == string.Empty);

            Check("Wert liegt nur im Speicher", typeof(StudioFilterHooks)
                .GetField("_lastFilterText", BindingFlags.Static | BindingFlags.NonPublic) != null);

            Console.WriteLine();
            Console.WriteLine(_failures == 0 ? "ERGEBNIS: ALLE TESTS BESTANDEN" : "ERGEBNIS: " + _failures + " FEHLER");
        }

        private static int Smoke(string patchedAssembly, string shadowDir)
        {
            Console.WriteLine("Laufzeit-Rauchtest der gepatchten Assembly");
            Console.WriteLine("  Assembly : " + patchedAssembly);
            Console.WriteLine("  Shadow   : " + shadowDir);
            Console.WriteLine();

            var probeDirs = new List<string> { shadowDir, Path.GetDirectoryName(patchedAssembly) };
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                string name;
                try { name = new AssemblyName(e.Name).Name; } catch { return null; }
                foreach (var dir in probeDirs)
                {
                    string candidate = Path.Combine(dir, name + ".dll");
                    if (!File.Exists(candidate)) continue;
                    try { return Assembly.LoadFrom(candidate); } catch { }
                }
                return null;
            };

            Assembly patched;
            try { patched = Assembly.LoadFrom(patchedAssembly); }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] Gepatchte Assembly nicht ladbar: " + ex.Message);
                return 1;
            }
            Console.WriteLine("  [OK]   Gepatchte Assembly geladen: " + patched.FullName);
            Console.WriteLine("         Ort: " + patched.Location);

            Type groupTreeControl;
            try { groupTreeControl = patched.GetType("AutomateUI.GroupTreeControl", true); }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] Typ AutomateUI.GroupTreeControl nicht ladbar: " + ex.Message);
                return 1;
            }
            Console.WriteLine("  [OK]   Typ AutomateUI.GroupTreeControl geladen");

            // IL der gepatchten Methoden lesen: erzwingt die Aufloesung der MemberRef
            var developViewType = patched.GetType("AutomateUI.ctlDevelopView", true);
            foreach (var entry in new[]
            {
                new { Type = groupTreeControl, Name = "aql" },
                new { Type = groupTreeControl, Name = "aqm" },
                new { Type = developViewType, Name = "OnLoad" },
                new { Type = groupTreeControl, Name = "aps" },
            })
            {
                var name = entry.Name;
                var method = entry.Type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (method == null)
                {
                    Console.WriteLine("  [FAIL] Methode " + name + " nicht gefunden");
                    _failures++;
                    continue;
                }
                try
                {
                    var body = method.GetMethodBody();
                    byte[] il = body == null ? new byte[0] : body.GetILAsByteArray();
                    var hookCalls = FindHookCalls(patched, il);
                    Check("IL von " + name + " enthaelt den Hook-Aufruf", hookCalls.Count > 0);
                    foreach (var call in hookCalls)
                        Console.WriteLine("         -> " + call);

                    // JIT-Compile erzwingen: faellt ein IL-Fehler auf, wird er hier sichtbar
                    try
                    {
                        System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                        Check("JIT-Compile von " + name + " erfolgreich", true);
                    }
                    catch (Exception ex)
                    {
                        Check("JIT-Compile von " + name + " erfolgreich", false);
                        Console.WriteLine("         " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("  [FAIL] IL von " + name + " nicht lesbar: " + ex.Message);
                    _failures++;
                }
            }

            // Verweis auf BpPatch.Runtime muss zur Laufzeit aufgeloest sein
            var runtimeAssembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "BpPatch.Runtime");
            Check("BpPatch.Runtime ist in der AppDomain geladen", runtimeAssembly != null);
            if (runtimeAssembly != null)
                Console.WriteLine("         Ort: " + runtimeAssembly.Location);

            // Zustand ueber die Assembly-Grenze: der Hook-Typ muss in derselben
            // Assembly-Instanz liegen, die der Hook aufruft.
            var hookType = runtimeAssembly == null ? null : runtimeAssembly.GetType("BpPatch.Runtime.Plugin.StudioFilterHooks");
            Check("Hook-Typ in der geladenen Runtime-Assembly", hookType != null);
            if (hookType != null)
            {
                var capture = hookType.GetMethod("CaptureFilterText", BindingFlags.Public | BindingFlags.Static);
                capture.Invoke(null, new object[] { "Rauchtest" });
                var last = (string)hookType.GetProperty("LastFilterText").GetValue(null, null);
                Check("Hook-Zustand ist ueber die Assembly-Grenze lesbar", last == "Rauchtest");
                hookType.GetMethod("ClearFilterText", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
                var cleared = (string)hookType.GetProperty("LastFilterText").GetValue(null, null);
                Check("Hook-Zustand laesst sich zuruecksetzen", cleared == string.Empty);
            }

            RunFilterTests(shadowDir);

            Console.WriteLine();
            Console.WriteLine(_failures == 0 ? "ERGEBNIS: RAUCHTEST BESTANDEN" : "ERGEBNIS: " + _failures + " FEHLER");
            return _failures == 0 ? 0 : 1;
        }


        /// <summary>
        /// Test der Restore-Logik an nachgebauten Typen: sie bildet die Struktur von
        /// GroupTreeControl (Feld FilterTextBox, Property Text, privates Feld "r",
        /// Methode RefreshTreeFilter) und ctlDevelopView (Feld GroupTreeControl) nach.
        /// </summary>
        private static void RunRestoreTests()
        {
            Console.WriteLine();
            Console.WriteLine("Fix 02 - Test der Restore-Logik");

            StudioFilterHooks.CaptureFilterText("Rechnung");
            Check("Ausgangswert gesetzt", StudioFilterHooks.LastFilterText == "Rechnung");

            var tree = new FakeGroupTreeControl();
            var view = new FakeDevelopView(tree);

            StudioFilterHooks.RestoreFilterText(view);
            Check("Filterfeld wurde gesetzt", tree.FilterTextBox.Text == "Rechnung");
            Check("Filter wurde angewandt", tree.FilterApplied);
            tree.FilterTextBox.Commit();
            Check("FilterEvent wurde nicht erneut ausgeloest", tree.FilterTextBox.Events == 0);
            Check("gemerkter Wert bleibt erhalten", StudioFilterHooks.LastFilterText == "Rechnung");

            // Restore ohne gemerkten Wert darf nichts tun
            StudioFilterHooks.ClearFilterText();
            tree.Reset();
            StudioFilterHooks.RestoreFilterText(view);
            Check("ohne gemerkten Wert passiert nichts", tree.FilterTextBox.Text == "" && !tree.FilterApplied);

            // Restore auf ein Objekt ohne passende Felder darf keine Ausnahme werfen
            StudioFilterHooks.CaptureFilterText("X");
            StudioFilterHooks.RestoreFilterText(new object());
            StudioFilterHooks.RestoreFilterText(null);
            Check("Restore mit unpassendem Objekt ist fehlertolerant", true);
        }

        /// <summary>
        /// Nachbau des echten FilterTextBox-Verhaltens: das Setzen von Text loest das
        /// Ereignis nicht sofort aus, sondern erst beim naechsten "Commit" (b()), und
        /// nur wenn sich der Text gegenueber dem zuletzt ausgeloesten Wert geaendert hat.
        /// </summary>
        private class FakeFilterTextBox
        {
            private string _text = "";
            private string r = "";

            public string Text
            {
                get { return _text; }
                set { _text = value; }
            }

            public int Events { get; private set; }

            public void Commit()
            {
                if (_text == r) return;
                r = _text;
                Events++;
            }
        }

        private class FakeGroupTreeControl
        {
            private FakeFilterTextBox _filterTextBox = new FakeFilterTextBox();
            public FakeFilterTextBox FilterTextBox { get { return _filterTextBox; } }
            public bool FilterApplied { get; private set; }

            public void Reset()
            {
                FilterApplied = false;
                _filterTextBox.Text = "";
            }

            public void RefreshTreeFilter()
            {
                FilterApplied = true;
            }
        }

        private class FakeDevelopView
        {
            private FakeGroupTreeControl _groupTreeControl;
            public FakeDevelopView(FakeGroupTreeControl tree) { _groupTreeControl = tree; }
        }


        /// <summary>
        /// Fix 01: Test der neuen Filterlogik gegen den echten FilterableTreeView
        /// aus der Blue-Prism-Installation (Shadow-Verzeichnis).
        /// Geprueft werden: Match auf den Daten-Namen, Zuschneiden der nicht
        /// treffenden Aeste, gezieltes Expandieren und das Zuruecksetzen des Filters.
        /// </summary>
        private static void RunFilterTests(string shadowDir)
        {
            Console.WriteLine();
            Console.WriteLine("Fix 01 - Test der Filterlogik (echter FilterableTreeView)");

            string controls = Path.Combine(shadowDir, "AutomateControls.dll");
            if (!File.Exists(controls))
            {
                Console.WriteLine("  [FAIL] AutomateControls.dll nicht gefunden: " + controls);
                _failures++;
                return;
            }

            Type treeType;
            object tree;
            try
            {
                var assembly = Assembly.LoadFrom(controls);
                treeType = assembly.GetType("AutomateControls.Trees.FilterableTreeView", true);
                tree = Activator.CreateInstance(treeType);
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] FilterableTreeView nicht ladbar: " + ex.Message);
                _failures++;
                return;
            }
            Console.WriteLine("  [OK]   FilterableTreeView geladen");

            var treeView = tree as System.Windows.Forms.TreeView;
            var root = new System.Windows.Forms.TreeNode("Gruppen") { Name = "Gruppen" };
            var group = new System.Windows.Forms.TreeNode("Rechnungen") { Name = "Rechnungen" };
            var match = new System.Windows.Forms.TreeNode("Rechnung 2024") { Name = "Rechnung 2024" };
            var other = new System.Windows.Forms.TreeNode("Einkauf") { Name = "Einkauf" };
            group.Nodes.Add(match);
            group.Nodes.Add(other);
            root.Nodes.Add(group);
            // Knoten mit lokalisiertem Anzeigename (Text) und abweichendem Daten-Namen (Name)
            var localised = new System.Windows.Forms.TreeNode("Prozess Deutsch") { Name = "RawProcess" };
            root.Nodes.Add(localised);
            treeView.Nodes.Add(root);

            // Handle erzeugen: Expand-Zustaende werden nur mit vorhandenem Fenster-Handle gefuehrt
            try { var _ = treeView.Handle; } catch { }

            int matches = 0;
            try
            {
                matches = StudioFilterPerf.FilterTreeView(treeView, "RECHNUNG 2024");
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] FilterTreeView geworfen: " + ex.GetType().Name + ": " + ex.Message);
                _failures++;
                return;
            }

            Check("Genau ein Treffer gefunden", matches == 1);
            Check("Trefferknoten ist vorhanden", ContainsNode(treeView.Nodes, "Rechnung 2024"));
            Check("Nicht treffender Ast ist entfernt", !ContainsNode(treeView.Nodes, "Einkauf"));
            Check("Elternknoten bleibt erhalten", ContainsNode(treeView.Nodes, "Rechnungen"));
            // Nach dem Filtern enthaelt der TreeView Klone - deshalb die Knoten
            // im Baum suchen und nicht die Originalobjekte pruefen.
            var groupInTree = FindNode(treeView.Nodes, "Rechnungen");
            var matchInTree = FindNode(treeView.Nodes, "Rechnung 2024");
            Check("Pfad zum Treffer ist aufgeklappt", groupInTree != null && groupInTree.IsExpanded);
            Check("Treffer selbst bleibt zu (gezieltes Expandieren)", matchInTree != null && !matchInTree.IsExpanded);

            var isFiltered = treeType.GetProperty("IsFiltered").GetValue(tree, null);
            Check("FilterableTreeView meldet Filterzustand", isFiltered is bool && (bool)isFiltered);

            // ClearFilter muss den Originalbaum wiederherstellen
            treeType.GetMethod("ClearFilter", Type.EmptyTypes).Invoke(tree, null);
            Check("ClearFilter stellt den Baum wieder her", ContainsNode(treeView.Nodes, "Einkauf"));

            // Fallback: der lokalisierte Anzeigename muss weiterhin treffen
            int localisedMatches = 0;
            try
            {
                localisedMatches = StudioFilterPerf.FilterTreeView(treeView, "prozess deutsch");
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] zweiter Filterlauf geworfen: " + ex.Message);
                _failures++;
            }
            Check("Lokalisierter Anzeigename wird gefunden", localisedMatches == 1);
            Check("Treffer mit abweichendem Daten-Namen vorhanden", ContainsNode(treeView.Nodes, "RawProcess"));
        }

        private static System.Windows.Forms.TreeNode FindNode(System.Windows.Forms.TreeNodeCollection nodes, string name)
        {
            foreach (System.Windows.Forms.TreeNode node in nodes)
            {
                if (node.Name == name) return node;
                var child = FindNode(node.Nodes, name);
                if (child != null) return child;
            }
            return null;
        }

        private static bool ContainsNode(System.Windows.Forms.TreeNodeCollection nodes, string name)
        {
            foreach (System.Windows.Forms.TreeNode node in nodes)
            {
                if (node.Name == name) return true;
                if (ContainsNode(node.Nodes, name)) return true;
            }
            return false;
        }

        /// <summary>
        /// Loest die call-Tokens im IL auf und liefert die Hook-Methoden.
        /// Das erzwingt die Aufloesung des AssemblyRef auf BpPatch.Runtime zur Laufzeit.
        /// </summary>
        private static List<string> FindHookCalls(Assembly assembly, byte[] il)
        {
            var result = new List<string>();
            if (il == null) return result;
            var module = assembly.ManifestModule;
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x28) continue;
                int token = BitConverter.ToInt32(il, i + 1);
                if ((token & 0xFF000000) != 0x0A000000) continue;
                try
                {
                    var member = module.ResolveMember(token);
                    var method = member as MethodBase;
                    if (method == null) continue;
                    string owner = method.DeclaringType == null ? "?" : method.DeclaringType.FullName;
                    if (owner.IndexOf("BpPatch.Runtime.Plugin", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    result.Add(owner + "." + method.Name);
                }
                catch { }
            }
            return result;
        }

        private static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "  [OK]   " : "  [FAIL] ") + name);
            if (!ok) _failures++;
        }

        private class FakeFilterEventArgs
        {
            public string FilterText { get; private set; }
            public FakeFilterEventArgs(string filterText) { FilterText = filterText; }
        }
    }
}
