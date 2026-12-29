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

        [System.STAThread]
        private static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "--apartment")
            {
                return RunApartmentCheck();
            }
            if (args.Length >= 1 && args[0] == "--clipboard")
            {
                return RunClipboardCheck();
            }
            if (args.Length >= 2 && args[0] == "--clipboard-child")
            {
                return RunClipboardChild(args[1]);
            }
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


        /// <summary>
        /// Reproduziert den Login-Fehler: Blue Prism braucht STA fuer die Zwischenablage.
        /// Der Test startet dieselbe Executable in einer AppDomain - einmal aus einem
        /// STA-Thread (wie der reparierte Launcher) und einmal aus einem MTA-Thread
        /// (wie der alte Launcher) - und vergleicht das Verhalten der Zwischenablage.
        /// </summary>
        private static int RunClipboardCheck()
        {
            Console.WriteLine("Zwischenablage-Check (AppDomain + ExecuteAssembly)");
            Console.WriteLine("Elternthread im Test: " + System.Threading.Thread.CurrentThread.GetApartmentState());
            Console.WriteLine();

            string resultFile = Path.Combine(Path.GetTempPath(), "bp-clipboard-" + Guid.NewGuid().ToString("N") + ".txt");

            // Inhalt in die Zwischenablage legen - sonst bleibt der OLE-Pfad ungetestet
            var filler = new System.Threading.Thread(() =>
            {
                try { System.Windows.Forms.Clipboard.SetText("bp-clipboard-test"); } catch { }
            });
            filler.SetApartmentState(System.Threading.ApartmentState.STA);
            filler.Start();
            filler.Join();

            Console.WriteLine("Variante A: AppDomain aus STA-Thread (so startet der reparierte Launcher)");
            RunInDomain(true, resultFile);
            Console.WriteLine("  Ergebnis: " + (File.Exists(resultFile) ? File.ReadAllText(resultFile).Replace(Environment.NewLine, " | ") : "keine Antwort"));
            if (File.Exists(resultFile)) File.Delete(resultFile);

            Console.WriteLine();
            Console.WriteLine("Variante B: AppDomain aus MTA-Thread (so startete der alte Launcher)");
            RunInDomain(false, resultFile);
            Console.WriteLine("  Ergebnis: " + (File.Exists(resultFile) ? File.ReadAllText(resultFile).Replace(Environment.NewLine, " | ") : "keine Antwort"));
            if (File.Exists(resultFile)) File.Delete(resultFile);

            return 0;
        }

        private static void RunInDomain(bool sta, string resultFile)
        {
            Exception failure = null;
            System.Threading.Thread worker = null;
            if (sta)
            {
                worker = new System.Threading.Thread(() =>
                {
                    try { RunDomainChild(resultFile); }
                    catch (Exception ex) { failure = ex; }
                });
                worker.SetApartmentState(System.Threading.ApartmentState.STA);
                worker.Start();
                worker.Join();
            }
            else
            {
                RunDomainChild(resultFile);
            }
            if (failure != null) Console.WriteLine("  Ausnahme: " + failure.Message);
        }

        private static void RunDomainChild(string resultFile)
        {
            var domain = AppDomain.CreateDomain("clip", null, new AppDomainSetup { ApplicationBase = AppDomain.CurrentDomain.BaseDirectory });
            domain.ExecuteAssembly(typeof(Program).Assembly.Location, new[] { "--clipboard-child", resultFile });
        }

        /// <summary>Lauft in der AppDomain: Apartment pruefen und Zwischenablage testen.</summary>
        private static int RunClipboardChild(string resultFile)
        {
            string apartment = System.Threading.Thread.CurrentThread.GetApartmentState().ToString();
            string clipboard;
            try
            {
                // Genau der Aufruf, der in Blue Prism abstuerzt (SecurePasswordTextBox.ProcessPasteClipboard)
                var data = System.Windows.Forms.Clipboard.GetDataObject();
                clipboard = "GetDataObject: ok" + (data == null ? " (leer)" : " (Daten vorhanden)")
                    + " | GetText: " + (System.Windows.Forms.Clipboard.GetText() != null ? "ok" : "leer");
            }
            catch (Exception ex)
            {
                clipboard = "GetDataObject FEHLER: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0];
            }
            try { File.WriteAllText(resultFile, "Apartment=" + apartment + Environment.NewLine + clipboard); } catch { }
            return 0;
        }

        /// <summary>
        /// Prueft, welche Apartment-Semantik eine neu erzeugte AppDomain hat.
        /// Blue Prism braucht STA (OLE/Zwischenablage) - der Launcher laeuft aber in
        /// MTA, wenn er per ExecuteAssembly in einer AppDomain startet.
        /// </summary>
        private static int RunApartmentCheck()
        {
            Console.WriteLine("Apartment-Check");
            Console.WriteLine("Launcher-Hauptthread : " + System.Threading.Thread.CurrentThread.GetApartmentState());
            Console.WriteLine();

            ReportDomain("AppDomain aus MTA-Thread");
            var sta = new System.Threading.Thread(() => ReportDomain("AppDomain aus STA-Thread"));
            sta.SetApartmentState(System.Threading.ApartmentState.STA);
            sta.Start();
            sta.Join();

            Console.WriteLine();
            Console.WriteLine("Hinweis: Explizit als STA gesetzter Thread in der AppDomain:");
            Console.WriteLine("  " + ProbeStaThreadInDomain());
            return 0;
        }

        private static void ReportDomain(string label)
        {
            var domain = AppDomain.CreateDomain("probe", null, new AppDomainSetup { ApplicationBase = AppDomain.CurrentDomain.BaseDirectory });
            var probe = (ApartmentProbe)domain.CreateInstanceFromAndUnwrap(typeof(ApartmentProbe).Assembly.Location, typeof(ApartmentProbe).FullName);
            Console.WriteLine(label + ":");
            Console.WriteLine("  Thread der AppDomain      : " + probe.GetApartment());
            Console.WriteLine("  eigener STA-Thread darin : " + probe.GetStaThreadApartment());
        }

        private static string ProbeStaThreadInDomain()
        {
            var domain = AppDomain.CreateDomain("probe2", null, new AppDomainSetup { ApplicationBase = AppDomain.CurrentDomain.BaseDirectory });
            var probe = (ApartmentProbe)domain.CreateInstanceFromAndUnwrap(typeof(ApartmentProbe).Assembly.Location, typeof(ApartmentProbe).FullName);
            return probe.GetStaThreadApartment();
        }

        /// <summary>Probe-Objekt fuer den Apartment-Check (MarshalByRef fuer den AppDomain-Uebertritt).</summary>
        public class ApartmentProbe : MarshalByRefObject
        {
            public string GetApartment()
            {
                return System.Threading.Thread.CurrentThread.GetApartmentState().ToString();
            }

            public string GetStaThreadApartment()
            {
                string result = null;
                var thread = new System.Threading.Thread(() => result = System.Threading.Thread.CurrentThread.GetApartmentState().ToString());
                thread.SetApartmentState(System.Threading.ApartmentState.STA);
                thread.IsBackground = true;
                thread.Start();
                thread.Join();
                return result ?? "unbekannt";
            }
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
            var controlRoomType = patched.GetType("AutomateUI.ctlControlRoom", true);
            var workQueueType = patched.GetType("AutomateUI.ctlWorkQueueManagement", true);
            var processType = patched.GetType("AutomateUI.frmProcess", true);
            var processViewerType = patched.GetType("AutomateUI.ctlProcessViewer", true);
            var applicationType = patched.GetType("AutomateUI.frmApplication", true);
            foreach (var entry in new[]
            {
                new { Type = groupTreeControl, Name = "aql" },
                new { Type = groupTreeControl, Name = "aqm" },
                new { Type = developViewType, Name = "OnLoad" },
                new { Type = groupTreeControl, Name = "aps" },
                new { Type = controlRoomType, Name = "OnLoad" },
                new { Type = controlRoomType, Name = "hx" },
                new { Type = controlRoomType, Name = "RefreshView" },
                new { Type = workQueueType, Name = "RefreshView" },
                // Fix 04: neue Initialisierung der Editor-Toolbars
                new { Type = processType, Name = "OnShown" },
                // Fix 05: Schliessen des Editorfensters ohne Studio-Refresh
                new { Type = developViewType, Name = "pd" },
                // Fix 06: Zoom beim Laden eines Prozesses/Objekts zuruecksetzen
                new { Type = processViewerType, Name = "Startup" },
                // Fix 07: ein Zoom gilt fuer alle Seiten
                new { Type = processViewerType, Name = "DoZoom" },
                // Fix 08: Strg + Mausrad wechselt die Tabs des Hauptfensters
                new { Type = applicationType, Name = "OnShown" },
            })
            {
                var name = entry.Name;
                // Es gibt Methoden mit mehreren Ueberladungen (z. B. Startup) - dann
                // wird die Ueberladung mit den meisten Parametern geprueft.
                var method = entry.Type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .Where(m => m.Name == name)
                    .OrderByDescending(m => m.GetParameters().Length)
                    .FirstOrDefault();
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

            // Fix 06: XML-Schutz in AutomateProcessCore (GetSubSheetXML)
            try
            {
                var corePath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(patchedAssembly)), "AutomateProcessCore.dll");
                if (!File.Exists(corePath))
                {
                    Check("Gepatchte AutomateProcessCore.dll gefunden", false);
                }
                else
                {
                    var core = Assembly.LoadFrom(corePath);
                    var coreType = core.GetType("BluePrism.AutomateProcessCore.BluePrismProcess", true);
                    var subSheetXml = coreType.GetMethod("GetSubSheetXML",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    Check("Methode BluePrismProcess.GetSubSheetXML gefunden", subSheetXml != null);
                    if (subSheetXml != null)
                    {
                        var il = subSheetXml.GetMethodBody().GetILAsByteArray();
                        var calls = FindHookCalls(core, il);
                        Check("IL von GetSubSheetXML enthaelt beide Zoom-Hooks",
                            calls.Count >= 2 && calls.Exists(c => c.EndsWith("PrepareXmlZoom")) && calls.Exists(c => c.EndsWith("RestoreSessionZoom")));
                        foreach (var call in calls) Console.WriteLine("         -> " + call);
                        try
                        {
                            System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(subSheetXml.MethodHandle);
                            Check("JIT-Compile von GetSubSheetXML erfolgreich", true);
                        }
                        catch (Exception ex)
                        {
                            Check("JIT-Compile von GetSubSheetXML erfolgreich", false);
                            Console.WriteLine("         " + ex.GetType().Name + ": " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Check("AutomateProcessCore pruefbar", false);
                Console.WriteLine("         " + ex.GetType().Name + ": " + ex.Message);
            }

            // Fix 06: der Zoom-Hook muss mit beliebigem Eingabewert sicher umgehen
            try
            {
                var zoomHookType = runtimeAssemblyForZoom();
                if (zoomHookType == null)
                {
                    Check("Zoom-Hook-Typ (ZoomResetHooks) geladen", false);
                }
                else
                {
                    var reset = zoomHookType.GetMethod("ResetZoomOnLoad", BindingFlags.Public | BindingFlags.Static);
                    Check("Zoom-Hook ResetZoomOnLoad vorhanden", reset != null);
                    if (reset != null)
                    {
                        reset.Invoke(null, new object[] { null });
                        Check("Zoom-Hook toleriert null-Eingabe", true);
                    }
                }
            }
            catch (Exception ex)
            {
                Check("Zoom-Hook aufrufbar", false);
                Console.WriteLine("         " + ex.GetType().Name + ": " + ex.Message);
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
            RunIntegrationTests(patched, shadowDir);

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
        /// Integrationstest mit den ECHTEN Blue-Prism-Typen (gepatchte AutomateUI.dll
        /// + echte AutomateControls.dll aus der Installation):
        ///
        ///  TC-1  Echtes Filterfeld: Text setzen, Ereignis ausloesen -> Wert wird gemerkt
        ///  TC-2  Tabwechsel: neue Instanz des GroupTreeControl, Filterwert wird gesetzt
        ///  TC-3  Der gesetzte Filter wird angewandt (Debounce abwarten, Baum pruefen)
        ///
        /// Das entspricht dem Weg, den der Benutzer im Studio geht.
        /// </summary>
        private static void RunIntegrationTests(Assembly patched, string shadowDir)
        {
            Console.WriteLine();
            Console.WriteLine("Fix 01/02 - Integrationstest mit echten Blue-Prism-Typen");

            Type controlType;
            try
            {
                controlType = patched.GetType("AutomateUI.GroupTreeControl", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] GroupTreeControl nicht ladbar: " + ex.Message);
                _failures++;
                return;
            }

            object control;
            try
            {
                control = Activator.CreateInstance(controlType);
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [FAIL] GroupTreeControl nicht erzeugbar: " + ex.GetType().Name + ": " + ex.Message);
                _failures++;
                return;
            }
            Console.WriteLine("  [OK]   GroupTreeControl erzeugt");

            object textBox = FindFieldByTypeName(control, "FilterTextBox");
            Check("FilterTextBox am GroupTreeControl gefunden", textBox != null);
            if (textBox == null) return;

            // TC-1: echtes Filterfeld, echtes Ereignis
            StudioFilterHooks.ClearFilterText();
            SetControlText(textBox, "Rechnung");
            InvokePrivateNoArgs(textBox, "b");   // interne Commit-Methode des FilterTextBox
            Check("TC-1 Wert aus echtem Filterereignis gemerkt", StudioFilterHooks.LastFilterText == "Rechnung");

            // TC-4: der alte Tab wird beim Wechsel entsorgt (frmApplication.ShowPage macht
            // "mCurrPage.Dispose()"). Wenn dabei das gespeicherte Filterfeld geleert wird,
            // geht der Wert verloren - das ist der Verdacht aus dem Studio-Test.
            object controlOld = Activator.CreateInstance(controlType);
            object textBoxOld = FindFieldByTypeName(controlOld, "FilterTextBox");
            SetControlText(textBoxOld, "Rechnung");
            InvokePrivateNoArgs(textBoxOld, "b");
            Check("TC-4 Wert in der alten Instanz gemerkt", StudioFilterHooks.LastFilterText == "Rechnung");
            var disposableOld = controlOld as IDisposable;
            if (disposableOld != null) disposableOld.Dispose();
            Check("TC-4 Wert ueberlebt das Dispose der alten Instanz", StudioFilterHooks.LastFilterText == "Rechnung");

            // TC-2: Tabwechsel - neue Instanz, Filterwert wird uebernommen
            object control2 = Activator.CreateInstance(controlType);
            object textBox2 = FindFieldByTypeName(control2, "FilterTextBox");
            object tree2 = FindFieldByTypeName(control2, "FilterableTreeView");
            Check("zweite Instanz hat eigenes Filterfeld", textBox2 != null && !ReferenceEquals(textBox, textBox2));

            if (tree2 != null)
            {
                var tree = tree2 as System.Windows.Forms.TreeView;
                var root = new System.Windows.Forms.TreeNode("Gruppen") { Name = "Gruppen", Text = "Gruppen" };
                var group = new System.Windows.Forms.TreeNode("Rechnungen") { Name = "Rechnungen", Text = "Rechnungen" };
                group.Nodes.Add(new System.Windows.Forms.TreeNode("Rechnung 2024") { Name = "Rechnung 2024", Text = "Rechnung 2024" });
                group.Nodes.Add(new System.Windows.Forms.TreeNode("Einkauf") { Name = "Einkauf", Text = "Einkauf" });
                root.Nodes.Add(group);
                tree.Nodes.Add(root);
            }

            object view = CreateFakeDevelopView(controlType, control2);
            StudioFilterHooks.RestoreFilterText(view);
            Check("TC-2 Filterwert in der neuen Instanz gesetzt", ReadControlText(textBox2) == "Rechnung");

            // TC-3: der gesetzte Filter wird angewandt (Debounce 300 ms + Nachlauf)
            PumpMessages(1500);
            if (tree2 != null)
            {
                var tree = tree2 as System.Windows.Forms.TreeView;
                Check("TC-3 Treffer im Baum sichtbar", ContainsNode(tree.Nodes, "Rechnung 2024"));
                Check("TC-3 Nicht-Treffer ausgeblendet", !ContainsNode(tree.Nodes, "Einkauf"));
                var isFiltered = tree2.GetType().GetProperty("IsFiltered").GetValue(tree2, null);
                Check("TC-3 Filterzustand gesetzt", isFiltered is bool && (bool)isFiltered);

                // Aufraeumen: GroupTreeControl.Clear() laeuft ueber ClearGroupCache und
                // erwartet fuer jeden Knoten ein IGroupMember im Tag - unsere Testknoten
                // haben bewusst keinen. Deshalb vor dem Dispose den Baum leeren.
                tree.Nodes.Clear();
                var tree1 = FindFieldByTypeName(control, "FilterableTreeView") as System.Windows.Forms.TreeView;
                if (tree1 != null) tree1.Nodes.Clear();
            }

            // TC-5: ein Baum ausserhalb der Studio-View (z. B. Ressourcen, Warteschlangen)
            // muss das Originalverhalten behalten: sofort filtern, Match auf den Anzeigenamen.
            object control3 = Activator.CreateInstance(controlType);
            var tree3 = FindFieldByTypeName(control3, "FilterableTreeView") as System.Windows.Forms.TreeView;
            if (tree3 != null)
            {
                var root3 = new System.Windows.Forms.TreeNode("Gruppen") { Name = "G1", Text = "Gruppen" };
                root3.Nodes.Add(new System.Windows.Forms.TreeNode("Anzeigename") { Name = "Datenname", Text = "Anzeigename" });
                tree3.Nodes.Add(root3);
                object textBox3 = FindFieldByTypeName(control3, "FilterTextBox");
                SetControlText(textBox3, "Anzeigename");
                InvokePublicNoArgs(control3, "RefreshTreeFilter");
                PumpMessages(600);
                Check("TC-5 Originalpfad filtert nach dem Anzeigenamen", CountTreeNodes(tree3.Nodes) == 2);
                Check("TC-5 Trefferknoten bleibt erhalten", ContainsNode(tree3.Nodes, "Datenname"));
                tree3.Nodes.Clear();
                var d3 = control3 as IDisposable;
                if (d3 != null) d3.Dispose();
            }

            // Explizit entsorgen (sonst wirft der Finalizer spaeter eine Ausnahme)
            var disposable = control as IDisposable;
            if (disposable != null) disposable.Dispose();
            var disposable2 = control2 as IDisposable;
            if (disposable2 != null) disposable2.Dispose();
            GC.KeepAlive(control);
            GC.KeepAlive(control2);
        }

        private static object FindFieldByTypeName(object instance, string typeNameContains)
        {
            foreach (var field in instance.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (field.FieldType.Name.IndexOf(typeNameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var value = field.GetValue(instance);
                if (value != null) return value;
            }
            return null;
        }

        private static void SetControlText(object control, string text)
        {
            var prop = control.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
            if (prop != null && prop.CanWrite) prop.SetValue(control, text, null);
        }

        private static string ReadControlText(object control)
        {
            if (control == null) return null;
            var prop = control.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
            return prop == null ? null : prop.GetValue(control, null) as string;
        }

        private static void InvokePublicNoArgs(object instance, string methodName)
        {
            var method = instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (method == null) throw new InvalidOperationException("Methode nicht gefunden: " + methodName);
            method.Invoke(instance, null);
        }

        private static int CountTreeNodes(System.Windows.Forms.TreeNodeCollection nodes)
        {
            int count = 0;
            foreach (System.Windows.Forms.TreeNode node in nodes) count += 1 + CountTreeNodes(node.Nodes);
            return count;
        }

        private static void InvokePrivateNoArgs(object instance, string methodName)
        {
            var method = instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (method == null) throw new InvalidOperationException("Methode nicht gefunden: " + methodName);
            method.Invoke(instance, null);
        }

        /// <summary>
        /// Erzeugt einen Dummy-Typ mit einem privaten Feld vom Typ GroupTreeControl -
        /// so wie es ctlDevelopView mit _gtGroups haelt.
        /// </summary>
        private static object CreateFakeDevelopView(Type groupTreeControlType, object control)
        {
            var asm = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("BpPatch.Test.Dynamic"), System.Reflection.Emit.AssemblyBuilderAccess.Run);
            var module = asm.DefineDynamicModule("main");
            // Der Typ heisst bewusst "ctlDevelopView" und erbt von Control - so bildet der
            // Test den echten Aufbau ab (GroupTreeControl haengt in der ctlDevelopView) und
            // der optimierte Studio-Pfad wird getestet.
            var builder = module.DefineType("ctlDevelopView", TypeAttributes.Public | TypeAttributes.Class, typeof(System.Windows.Forms.Control));
            // DefineField auf einem TypeBuilder erzeugt immer ein Instanzfeld
            builder.DefineField("_gtGroups", groupTreeControlType, System.Reflection.FieldAttributes.Private);
            builder.DefineDefaultConstructor(MethodAttributes.Public);
            var viewType = builder.CreateType();
            var view = Activator.CreateInstance(viewType);
            viewType.GetField("_gtGroups", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(view, control);
            var host = view as System.Windows.Forms.Control;
            if (host != null) host.Controls.Add(control as System.Windows.Forms.Control);
            return view;
        }

        /// <summary>Pumpt die Nachrichtenwarteschlange - der Debounce-Timer braucht sie.</summary>
        private static void PumpMessages(int milliseconds)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(20);
            }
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

    private static Type runtimeAssemblyForZoom()
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "BpPatch.Runtime");
        if (asm == null) return null;
        return asm.GetType("BpPatch.Runtime.Plugin.ZoomResetHooks");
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
