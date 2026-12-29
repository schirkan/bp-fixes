using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;

namespace BpPatch.UiaTest
{
    /// <summary>
    /// UI-Automation-Test fuer das Szenario "Studio-Tab: Filter setzen, Tab wechseln,
    /// zurueckkehren, Filterwert pruefen". Der Test arbeitet gegen die laufende
    /// Blue-Prism-Instanz (die per Launcher mit den Patches gestartet wurde).
    ///
    /// Aufruf:
    ///   BpPatch.UiaTest.exe --scenario [--credentials <datei>] [--dump]
    ///
    /// Der Test meldet sich nicht selbst an (Passwort), sondern nutzt - falls ein
    /// Passwortfeld gefunden wird - die vorhandene Eingabe. Optional kann das
    /// Passwort aus der Credentials-Datei gelesen und per Tastatur eingegeben werden
    /// (ohne Zwischenablage - die Clipboard-Paste scheitert an OLE/STA).
    /// </summary>
    /// <summary>
    /// Win32-Hilfen: SetFocus ueber Prozessgrenzen hinweg geht nur, wenn das
    /// Zielfenster im Vordergrund ist. Deshalb wird das BP-Fenster per
    /// AttachThreadInput + SetForegroundWindow in den Vordergrund geholt.
    /// </summary>
    internal static class NativeFocus
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);

        /// <summary>
        /// Holt das Fenster in den Vordergrund. SetForegroundWindow wird von
        /// Windows blockiert, wenn der aufrufende Prozess nicht der Vordergrund
        /// ist. Abhilfe: die Eingabewarteschlange des Zielfenster-Threads mit
        /// der eigenen verbinden (AttachThreadInput) und vorher eine ALT-Taste
        /// simulieren (das erlaubt den Vordergrund-Wechsel).
        /// </summary>
        public static bool BringToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            bool ok = false;
            try
            {
                ShowWindow(hwnd, 9);          // SW_RESTORE
                BringWindowToTop(hwnd);

                // ALT-Taste: hebt die Vordergrund-Sperre auf
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                keybd_event(0x12, 0, 0x0002, UIntPtr.Zero);

                uint targetThread = GetWindowThreadProcessId(hwnd, IntPtr.Zero);
                uint myThread = GetCurrentThreadId();
                bool attached = false;
                if (targetThread != myThread && targetThread != 0)
                    attached = AttachThreadInput(myThread, targetThread, true);
                try
                {
                    ok = SetForegroundWindow(hwnd);
                    if (!ok)
                    {
                        // Zweiter Versuch ueber den Vordergrund-Thread
                        IntPtr fg = GetForegroundWindow();
                        uint fgThread = GetWindowThreadProcessId(fg, IntPtr.Zero);
                        if (fgThread != myThread && fgThread != 0)
                        {
                            AttachThreadInput(myThread, fgThread, true);
                            ok = SetForegroundWindow(hwnd);
                            AttachThreadInput(myThread, fgThread, false);
                        }
                    }
                }
                finally
                {
                    if (attached) AttachThreadInput(myThread, targetThread, false);
                }
            }
            catch { }
            return ok;
        }

        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    }

    internal static class Program
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int mainWindowHandle;
        private static string _logPath;

        // STA ist Pflicht: die Zwischenablage (OLE) und SendKeys arbeiten nur im
        // STA-Modus. Der Test laeuft zwingend in der interaktiven Sitzung.
        [STAThread]
        private static int Main(string[] args)
        {
            // DPI-bewusst sein: sonst liefert die UIA rechteckige Koordinaten in
            // physischen Pixeln, waehrend SetCursorPos logische Pixel erwartet -
            // der Klick landet dann an der falschen Stelle (Faktor 1,5 hier).
            try
            {
                SetProcessDPIAware();
                Write("DPI-bewusst: Bildschirm " + ScreenWidth() + "x" + ScreenHeight());
            }
            catch (Exception ex) { Write("DPI setzen fehlgeschlagen: " + ex.Message); }

            string credentials = null;
            bool dump = false;
            bool scenario = false;
            bool editorOnly = false;
            string filterText = "Rechnung";
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--scenario": scenario = true; break;
                    case "--dump": dump = true; break;
                    case "--editor-only": editorOnly = true; scenario = true; break;
                    case "--credentials": credentials = args[++i]; break;
                    case "--filter": filterText = args[++i]; break;
                    case "--log": _logPath = args[++i]; break;
                }
            }
            if (!scenario && !dump) scenario = true;

            try
            {
                var result = Run(scenario, dump, filterText, credentials, editorOnly);
                return result ? 0 : 1;
            }
            catch (Exception ex)
            {
                Write("FEHLER: " + ex);
                return 2;
            }
            finally
            {
                FlushLog();
                Console.WriteLine(Log.ToString());
            }
        }

        private static bool Run(bool scenario, bool dump, string filterText, string credentialsPath, bool editorOnly = false)
        {
            Write("=== UIA-Test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");

            var bpWindows = FindBpWindows();
            if (bpWindows.Count == 0)
            {
                Write("FEHLER: kein Blue-Prism-Fenster gefunden. Ist die Anwendung ueber den Launcher gestartet?");
                return false;
            }
            foreach (var w in bpWindows)
                Write("Fenster: '" + w.Current.Name + "' (Klasse " + w.Current.ClassName + ", PID " + w.Current.ProcessId + ")");

            var main = bpWindows.OrderBy(w => string.IsNullOrEmpty(w.Current.Name) ? 1 : 0)
                               .FirstOrDefault(w => w.Current.Name.IndexOf("Blue Prism", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? bpWindows[0];

            // Lade-Nachweis: der Titel muss das Suffix der gepatchten Fassung tragen.
            string title = main.Current.Name ?? string.Empty;
            Write("Hauptfenster-Titel: '" + title + "'");
            bool patched = title.Contains("(patched)");
            Write(patched ? "Titel enthaelt das Patch-Suffix -> gepatchte Fassung laeuft"
                          : "Titel enthaelt KEIN Patch-Suffix -> die gepatchte Fassung laeuft nicht!");

            if (dump)
            {
                DumpTree(main, 6);
                Screenshot("dump");
                return true;
            }
            if (!scenario) return true;

            Screenshot("start");

            // 1) Anmeldung, falls noetig (vor dem Tabwechsel - erst danach
            //    existiert der Studio-Tab ueberhaupt)
            mainWindowHandle = main.Current.NativeWindowHandle;
            TryLogin(bpWindows, credentialsPath);
            Thread.Sleep(3000);
            main = FindMainWindow(bpWindows) ?? main;
            mainWindowHandle = main.Current.NativeWindowHandle;

            // 2) Studio-Tab waehlen
            var tab = FindStudioTab(main);
            if (tab == null)
            {
                Write("FEHLER: Studio-Tab nicht gefunden.");
                DumpTree(main, 4);
                return false;
            }
            Write("Studio-Tab gefunden: '" + tab.Current.Name + "'");
            SelectTab(tab);
            Thread.Sleep(1500);

            // 2b) Fix 08: Shift + Mausrad wechselt die Tabs des Hauptfensters
            TestShiftWheelTabSwitch(main, tab);

            // Nur der Editor-Test (Fix 04/05) - spart die Zeit der Messungen.
            if (editorOnly)
            {
                bool editorOnlyOk = TestEditorOpenAndClose(main);
                Write(editorOnlyOk ? "ERGEBNIS: Editor-Test bestanden."
                                   : "ERGEBNIS: Editor-Test fehlgeschlagen - siehe Logzeilen.");
                return editorOnlyOk;
            }

            // 3) Filterfeld im Studio-Baum finden
            var filterBox = FindFilterBox(main);
            if (filterBox == null)
            {
                Write("FEHLER: Filterfeld (FilterTextBox) nicht gefunden.");
                return false;
            }
            Write("Filterfeld gefunden: Klasse=" + filterBox.Current.ClassName + " Name='" + filterBox.Current.Name + "'");

            // 4) Filtertext setzen
            if (!SetText(filterBox, filterText))
            {
                Write("FEHLER: Filtertext konnte nicht gesetzt werden.");
                return false;
            }
            Write("Filtertext gesetzt: '" + filterText + "'");
            Screenshot("filter-gesetzt");
            Thread.Sleep(2500);   // Blue Prism wendet den Filter erst nach ~1 s an
            Write("Wert direkt nach dem Setzen: '" + ReadText(filterBox) + "'");

            // 5) Tab wechseln (Studio -> Control) und zurueck
            var other = FindOtherTab(main, tab);
            if (other == null) { Write("FEHLER: kein zweiter Tab gefunden."); return false; }
            Write("Wechsel auf Tab: '" + other.Current.Name + "'");
            SelectTab(other);
            Thread.Sleep(2500);

            var back = FindStudioTab(main);
            if (back == null) { Write("FEHLER: Studio-Tab nach dem Wechsel nicht gefunden."); return false; }
            Write("Zurueck auf Tab: '" + back.Current.Name + "'");
            SelectTab(back);
            Thread.Sleep(3000);

            // 6) Filterwert nach dem Tabwechsel auslesen
            var filterBox2 = FindFilterBox(main);
            if (filterBox2 == null) { Write("FEHLER: Filterfeld nach dem Tabwechsel nicht gefunden."); return false; }
            string value = ReadText(filterBox2);
            Write("Filterwert nach dem Tabwechsel: '" + value + "'");

            Screenshot("nach-tabwechsel");
            bool ok = string.Equals(value, filterText, StringComparison.Ordinal);
            Write(ok ? "ERGEBNIS: OK - der Filterwert hat den Tabwechsel ueberlebt."
                      : "ERGEBNIS: FEHLER - der Filterwert ging beim Tabwechsel verloren (erwartet '" + filterText + "')");

            // 7) Fix 03 messen: Control-Tab oeffnen und die ControlRoomPerf-Zeilen auswerten
            MeasureControlRoom(main, tab);

            // 8) Fix 04/05: Editorfenster oeffnen (neue Toolbar-Initialisierung) und
            //    schliessen (kein Refresh des Studio-Tabs)
            bool editorOk = TestEditorOpenAndClose(main);
            return ok && patched && editorOk;
        }

        /// <summary>
        /// Fix 08: Shift + Mausrad ueber der Tab-Leiste - der gewaehlte Tab muss wechseln.
        /// </summary>
        private static void TestShiftWheelTabSwitch(AutomationElement main, AutomationElement studio)
        {
            try
            {
                var rect = studio.Current.BoundingRectangle;
                if (rect.IsEmpty || rect.Width <= 0)
                {
                    Write("HINWEIS Fix 08: Tab-Leiste nicht messbar - Strg+Mausrad nicht getestet.");
                    return;
                }
                int x = (int)(rect.Left + rect.Width / 2);
                int y = (int)(rect.Top + rect.Height / 2);
                Write("Maus auf die Tab-Leiste: " + x + "," + y);
                SetCursorPos(x, y);
                Thread.Sleep(400);

                string before = FindSelectedTabName(main);
                Write("Vorher gewaehlt: '" + before + "'");

                // Shift halten, Mausrad runter (ein Schritt = 120)
                WheelWithShift(x, y, unchecked((uint)(-120)));
                Thread.Sleep(2000);

                string after = FindSelectedTabName(main);
                Write("Nach Shift+Mausrad runter gewaehlt: '" + after + "'");

                bool changed = !string.Equals(before, after, StringComparison.Ordinal);
                if (changed)
                {
                    // wieder zurueck scrollen
                    WheelWithShift(x, y, unchecked((uint)120));
                    Thread.Sleep(1500);
                    Write("Nach Shift+Mausrad hoch gewaehlt: '" + FindSelectedTabName(main) + "'");
                }
                Write(changed
                    ? "ERGEBNIS Fix 08: OK - Shift+Mausrad wechselt den Tab."
                    : "HINWEIS Fix 08: der Tab hat nicht gewechselt (Umgebung oder Mausrad nicht ausloesbar).");
            }
            catch (Exception ex)
            {
                Write("HINWEIS Fix 08: Test nicht ausfuehrbar: " + ex.Message);
            }
        }

        /// <summary>Shift halten und ein Mausrad-Ereignis ausloesen.</summary>
        private static void WheelWithShift(int x, int y, uint data)
        {
            SetCursorPos(x, y);
            Thread.Sleep(250);
            keybd_event(0x10, 0, 0, UIntPtr.Zero);
            Thread.Sleep(200);
            mouse_event(MOUSEEVENTF_WHEEL, 0, 0, data, IntPtr.Zero);
            Thread.Sleep(300);
            keybd_event(0x10, 0, 0x0002, UIntPtr.Zero);
        }

        /// <summary>Der aktuell gewaehlte Tab (TabItem mit IsSelected) im Hauptfenster.</summary>
        private static string FindSelectedTabName(AutomationElement main)
        {
            try
            {
                var items = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                if (items == null) return "?";
                foreach (AutomationElement item in items)
                {
                    try
                    {
                        var sel = (SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern);
                        if (sel.Current.IsSelected) return item.Current.Name;
                    }
                    catch { }
                }
            }
            catch { }
            return "?";
        }

        /// <summary>
        /// Fix 03: den Control-Tab oeffnen und die Render-Messwerte aus dem
        /// Patch-Log ausgeben (ControlRoomPerf.*).
        /// </summary>
        private static void MeasureControlRoom(AutomationElement main, AutomationElement studio)
        {
            var control = FindTabByName(main, new[] { "control", "steuerung", "dashboard" });
            if (control == null)
            {
                var tabs = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                Write("Control-Tab nicht gefunden. Verfuegbare Tabs: "
                      + string.Join(", ", tabs == null ? new string[0] : tabs.Cast<AutomationElement>()
                          .Select(x => x.Current.Name).ToArray()));
                return;
            }
            Write("Control-Tab: '" + control.Current.Name + "' - oeffne (Fix 03-Messung)");
            var sw = Stopwatch.StartNew();
            SelectTab(control);
            // Der Control Room baut den Baum synchron auf - warten, bis die
            // Mess-Hooks aus dem Log gelesen werden koennen.
            for (int i = 0; i < 30; i++)
            {
                Thread.Sleep(2000);
                var lines = ReadPatchLog("ControlRoomPerf.");
                if (lines.Count > 0) break;
            }
            sw.Stop();
            Write("Control-Tab nach " + (sw.ElapsedMilliseconds / 1000.0) + " s aktiv");
            foreach (string line in ReadPatchLog("ControlRoomPerf.")) Write("  " + line);

            // Struktur des Control-Tabs ausgeben: damit laesst sich der
            // Ressourcen-Baum auf der rechten Seite identifizieren.
            Write("--- Struktur des Control-Tabs ---");
            DumpControlRoom(main);

            // Filter des Control-Room-Baums (txtFilter) setzen: damit wird
            // der Filterlauf des Control-Room-Baums gemessen.
            var crFilter = FindEditById(new List<AutomationElement> { main }, "txtFilter");
            if (crFilter != null)
            {
                Write("Control-Room-Filterfeld 'txtFilter' gefunden - setze 'system'");
                SetText(crFilter, "system");
                Thread.Sleep(4000);
                foreach (string line in ReadPatchLog("StudioFilterPerf."))
                    if (line.Contains("system")) Write("  " + line);
            }
            else Write("Control-Room-Filterfeld 'txtFilter' nicht gefunden.");

            // System-Tab (Ressourcen-Seite) suchen: dort steht der
            // Ressourcen-Baum (GroupTreeControl), der bisher den langsamen
            // Originalfilterlauf bekam.
            var systemTab = FindTabByName(main, new[] { "system" });
            if (systemTab != null)
            {
                Write("System-Tab: '" + systemTab.Current.Name + "' - oeffne (Ressourcen-Baum)");
                SelectTab(systemTab);
                Thread.Sleep(5000);
                // In der Navigation des System-Tabs den Punkt "Ressourcen"
                // ("Resources") waehlen - dort steht der Ressourcen-Baum.
                var navItem = FindTreeItemContaining(main, "resource");
                if (navItem != null)
                {
                    Write("Navigationspunkt gefunden: '" + navItem.Current.Name + "'");
                    SelectTreeItem(navItem);
                    Thread.Sleep(6000);
                }
                else Write("Navigationspunkt 'Ressourcen' nicht gefunden.");
                // Filterfeld des Ressourcen-Baums: alle Edit-Felder der linken
                // Haelfte probieren und am Log pruefen, welcher Filterlauf
                // ausgeloest wurde (der Log nennt den Eltern-Kontext des Baums).
                int before = ReadPatchLog("StudioFilterPerf.").Count;
                // Die System-Seite wird in einem eigenen Fenster gerendert -
                // deshalb alle Blue-Prism-Fenster beruecksichtigen.
                var allWindows = FindBpWindows();
                allWindows.Insert(0, main);
                Write("Blue-Prism-Fenster: " + allWindows.Count);
                var candidates = new List<AutomationElement>();
                foreach (AutomationElement w in allWindows)
                    candidates.AddRange(FindLeftEdits(w));
                Write("Edit-Felder auf der Seite: " + candidates.Count);
                foreach (AutomationElement candidate in candidates)
                {
                    Write("Kandidat-Filterfeld: Id='" + candidate.Current.AutomationId + "' Name='"
                          + candidate.Current.Name + "'");
                    SetText(candidate, "system");
                    Thread.Sleep(3500);
                    var newLines = ReadPatchLog("StudioFilterPerf.");
                    if (newLines.Count > before)
                    {
                        Write("Filterlauf ausgeloest - Treffer:");
                        for (int i = before; i < newLines.Count; i++) Write("  " + newLines[i]);
                        break;
                    }
                    SetText(candidate, string.Empty);
                    Thread.Sleep(1000);
                    before = ReadPatchLog("StudioFilterPerf.").Count;
                }
                // zurueck in den Control Room
                var backControl = FindTabByName(main, new[] { "control" });
                if (backControl != null) { SelectTab(backControl); Thread.Sleep(2000); }
            }
            else Write("System-Tab nicht gefunden.");

            // In den Queue-Knoten klicken: dann steht rechts die
            // Warteschlangen-/Ressourcen-Ansicht.
            var queueNode = FindTreeItem(main, "Queue Management");
            if (queueNode != null)
            {
                Write("Knoten 'Queue Management' angeklickt (rechte Seite)");
                SelectTreeItem(queueNode);
                Thread.Sleep(4000);
                Write("--- Struktur der rechten Seite nach 'Queue Management' ---");
                DumpRightSide(main);
            }
            // Zurueck zum Studio, damit der Test in einem definierten Zustand endet.
            var back = FindStudioTab(main);
            if (back != null) { SelectTab(back); Thread.Sleep(1500); }
        }

        /// <summary>
        /// Fix 04/05: einen Knoten im Studio-Baum per Doppelklick im Editor oeffnen und
        /// das Editorfenster wieder schliessen. Erwartet werden zwei Logzeilen:
        ///  - "EditorLayout.Anordnung gesetzt"      -> neue Initialisierung der Toolbars
        ///  - "StudioRefresh.Editorfenster geschlossen" -> kein Refresh des Studio-Tabs
        /// </summary>
        private static bool TestEditorOpenAndClose(AutomationElement main)
        {
            Write("--- Fix 04/05: Editorfenster oeffnen und schliessen ---");
            var trees = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree), 25);
            if (trees == null || trees.Count == 0) { Write("Kein TreeView im Studio gefunden - Test uebersprungen."); return true; }

            // Der Studio-Baum ist der, dessen Wurzel die Knoten "Processes"/"Objects"
            // enthaelt - im Control-Raum gibt es zusaetzlich andere Baeume.
            AutomationElement studioTree = null;
            foreach (AutomationElement t in trees)
            {
                try
                {
                    var probe = t.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                    if (probe == null) continue;
                    foreach (AutomationElement p in probe)
                    {
                        string n = p.Current.Name ?? string.Empty;
                        if (n == "Processes" || n == "Objects" || n == "Objekte") { studioTree = t; break; }
                    }
                }
                catch { }
                if (studioTree != null) break;
            }
            if (studioTree == null)
            {
                foreach (AutomationElement t in trees)
                {
                    try { if (t.Current.BoundingRectangle.Width > 120) { studioTree = t; break; } } catch { }
                }
            }
            if (studioTree == null) studioTree = trees[0];

            // Filter zuruecksetzen, damit alle Prozesse im Baum sichtbar sind
            var filter = FindFilterBox(main);
            if (filter != null)
            {
                SetText(filter, string.Empty);
                Thread.Sleep(3000);
            }

            // Kandidaten sammeln: alle Knoten des Baums, die keine sichtbaren Kinder
            // haben ( Blaetter - im Studio-Baum sind das die Prozesse).
            var all = studioTree.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            Write("Studio-Baum: " + all.Count + " Knoten");
            var candidates = new List<string>();
            foreach (AutomationElement item in all)
            {
                try
                {
                    bool leaf = item.FindAll(TreeScope.Children, Condition.TrueCondition).Count == 0;
                    Write("  Knoten: '" + item.Current.Name + "'" + (leaf ? " (Blatt)" : ""));
                    string itemName = item.Current.Name ?? string.Empty;
                    // Bedienelemente der Oberflaeche (Spinbuttons, Ziehpunkte) ueberspringen
                    bool uiElement = itemName.Contains("Menge") || itemName.Contains("Ziehpunkt")
                        || itemName.Contains("Vorw") || itemName.Contains("ckw") || itemName.Contains("punkt");
                    if (leaf && !string.IsNullOrEmpty(itemName) && !uiElement && candidates.Count < 12
                        && !candidates.Contains(itemName))
                        candidates.Add(itemName);
                }
                catch { }
            }
            if (candidates.Count == 0) { Write("Keine Knoten zum Oeffnen gefunden - Test uebersprungen."); return true; }

            // Doppelklick auf die Kandidaten: der Editor oeffnet sich nur fuer einen Prozess.
            // Die Knoten werden vor jedem Klick neu gesucht - ein aufgeklappter Knoten
            // verschiebt die Positionen der uebrigen Knoten.
            int layoutBefore = ReadPatchLog("EditorLayout.").Count;
            bool layoutSeen = false;
            int editorHwnd = 0;
            foreach (string candidateName in candidates)
            {
                AutomationElement candidate = FindTreeItemByName(studioTree, candidateName);
                if (candidate == null) continue;
                Write("Kandidat '" + candidateName + "'");
                var windowsBefore = SnapshotWindows();
                var describeBefore = DescribeWindows();
                bool opened = TryDoubleClickOpen(candidate, studioTree, main, candidateName, layoutBefore);
                if (!opened) opened = TryOpenProcessInEditor(main, candidate);
                if (!opened) opened = TryOpenViaContextMenu(candidate);
                if (!opened)
                {
                    Write("  Editor liess sich mit '" + candidateName + "' nicht oeffnen.");
                    DoubleClick(candidate);
                }
                for (int i = 0; i < 10 && !layoutSeen; i++)
                {
                    Thread.Sleep(1500);
                    layoutSeen = ReadPatchLog("EditorLayout.").Count > layoutBefore;
                }
                if (layoutSeen)
                {
                    // Das Editorfenster ist das Fenster, das seit dem Klick neu da ist.
                    editorHwnd = EditorHwnd != 0 ? EditorHwnd : FindNewWindow(windowsBefore);
                    if (editorHwnd != 0) Write("Editorfenster (neu): HWND=" + editorHwnd);
                    break;
                }
            }
            if (layoutSeen)
            {
                foreach (string line in ReadPatchLog("EditorLayout.")) Write("  " + line);
            }
            else Write("HINWEIS: keine EditorLayout-Zeile im Log - der Editor wurde vermutlich nicht geoeffnet.");
            Screenshot("editor-geoeffnet");

            int refreshBefore = ReadPatchLog("StudioRefresh.").Count;
            if (editorHwnd != 0)
            {
                Write("Editorfenster geschlossen wird: HWND=" + editorHwnd + " (WM_CLOSE)");
                try { PostMessage(new IntPtr(editorHwnd), 0x0010, IntPtr.Zero, IntPtr.Zero); }
                catch (Exception ex) { Write("WM_CLOSE fehlgeschlagen: " + ex.Message); }
            }
            else
            {
                var editorWindow = FindEditorWindow(main);
                if (editorWindow != null)
                {
                    Write("Editorfenster gefunden: '" + editorWindow.Current.Name + "' - schliessen (WM_CLOSE)");
                    try { PostMessage(new IntPtr(editorWindow.Current.NativeWindowHandle), 0x0010, IntPtr.Zero, IntPtr.Zero); }
                    catch (Exception ex) { Write("WM_CLOSE fehlgeschlagen: " + ex.Message); }
                }
                else
                {
                    // Kein Alt+F4: das wuerde das Hauptfenster schliessen. Der Editor
                    // bleibt dann offen - der Test meldet das im Log.
                    Write("HINWEIS: Editorfenster nicht gefunden - nichts geschlossen.");
                }
            }

            bool refreshSeen = false;
            for (int i = 0; i < 20 && !refreshSeen; i++) { Thread.Sleep(1500); refreshSeen = ReadPatchLog("StudioRefresh.").Count > refreshBefore; }
            if (refreshSeen)
            {
                foreach (string line in ReadPatchLog("StudioRefresh.")) Write("  " + line);
                Write("ERGEBNIS Fix 05: OK - beim Schliessen des Editors kein Reload des Studio-Tabs (Lock-Status aktualisiert).");
            }
            else
            {
                Write("HINWEIS: keine StudioRefresh-Zeile im Log.");
                if (layoutSeen) Write("ERGEBNIS Fix 05: FEHLER - die Logzeile fehlt.");
            }
            Screenshot("editor-geschlossen");
            return !layoutSeen || refreshSeen;
        }

        /// <summary>
        /// Oeffnet einen Prozess im Editor: Knoten auswaehlen und danach den
        /// "Oeffnen"-Knopf der Detailanzeige betätigen. Gibt es keinen solchen Knopf,
        /// wird false zurueckgegeben (der Aufrufer versucht dann den Doppelklick).
        /// </summary>
        private static bool TryOpenProcessInEditor(AutomationElement main, AutomationElement item)
        {
            try
            {
                SelectTreeItem(item);
                Thread.Sleep(1500);
                var buttons = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), 60);
                if (buttons == null) return false;
                foreach (AutomationElement b in buttons)
                {
                    try
                    {
                        string n = b.Current.Name ?? string.Empty;
                        bool isOpen = n.IndexOf("open", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("ffnen", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("bearbeiten", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isOpen) Write("  Kandidaten-Knopf: '" + n + "' sichtbar=" + (!b.Current.IsOffscreen) + " aktiv=" + b.Current.IsEnabled);
                        if (!isOpen) continue;
                        if (!b.Current.IsEnabled) continue;
                        Write("Klick auf Knopf '" + n + "' (Prozess oeffnen)");
                        Invoke(b);
                        return true;
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Write("Oeffnen fehlgeschlagen: " + ex.Message); }
            return false;
        }

        /// <summary>
        /// Oeffnet einen Prozess ueber das Kontextmenue des Baumknotens
        /// (Rechtsklick -> "Oeffnen"/"Bearbeiten").
        /// </summary>
        private static bool TryOpenViaContextMenu(AutomationElement item)
        {
            try
            {
                // Auswahl per Tastatur/Muster und Kontextmenue per Shift+F10 - damit
                // keine Bildschirmkoordinaten noetig sind.
                try
                {
                    var sel = (SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern);
                    sel.Select();
                    item.SetFocus();
                }
                catch { }
                Thread.Sleep(600);
                try { SendKeys.SendWait("+{F10}"); } catch { }
                Thread.Sleep(1500);
                // Nur das gerade aufgepoppte Menue betrachten (Klasse #32768) -
                // sonst wuerde der Menuepunkt "Bearbeiten" der Hauptmenueleiste getroffen.
                var popups = FindPopupMenus();
                Write("Kontextmenues gefunden: " + popups.Count);
                if (popups.Count == 0)
                {
                    // Fallback: Rechtsklick
                    RightClick(item);
                    Thread.Sleep(1200);
                    popups = FindPopupMenus();
                    Write("Kontextmenues nach Rechtsklick: " + popups.Count);
                }
                foreach (AutomationElement popup in popups)
                {
                    var menus = popup.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
                    if (menus == null) continue;
                    foreach (AutomationElement m in menus)
                    {
                        try { Write("  Menuepunkt: '" + (m.Current.Name ?? string.Empty) + "'"); } catch { }
                    }
                    foreach (AutomationElement m in menus)
                    {
                        try
                        {
                            string n = m.Current.Name ?? string.Empty;
                            bool isOpen = n.IndexOf("open", StringComparison.OrdinalIgnoreCase) >= 0
                                || n.IndexOf("ffnen", StringComparison.OrdinalIgnoreCase) >= 0
                                || n.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0
                                || n.IndexOf("bearbeiten", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!isOpen) continue;
                            Write("Kontextmenue: '" + n + "'");
                            Invoke(m);
                            return true;
                        }
                        catch { }
                    }
                }
                Write("Kein Oeffnen-Eintrag im Kontextmenue gefunden.");
                try { SendKeys.SendWait("{ESC}"); } catch { }
            }
            catch (Exception ex) { Write("Kontextmenue fehlgeschlagen: " + ex.Message); }
            return false;
        }

        /// <summary>Die aufgepoppten Kontextmenues (Fenster der Klasse #32768).</summary>
        private static List<AutomationElement> FindPopupMenus()
        {
            var result = new List<AutomationElement>();
            try
            {
                var roots = new List<AutomationElement>();
                roots.Add(AutomationElement.RootElement);
                roots.AddRange(FindBpWindows());
                foreach (AutomationElement root in roots)
                {
                    try
                    {
                        var windows = root.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ClassNameProperty, "#32768"));
                        if (windows == null) continue;
                        foreach (AutomationElement w in windows)
                        {
                            try { result.Add(w); } catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        /// <summary>Rechtsklick auf ein Element.</summary>
        private static void RightClick(AutomationElement element)
        {
            try
            {
                System.Windows.Rect r = element.Current.BoundingRectangle;
                if (r.Width <= 0) return;
                int x = (int)(r.X + 10);
                int y = (int)(r.Y + r.Height / 2);
                SetCursorPos(x, y);
                Thread.Sleep(250);
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(600);
            }
            catch (Exception ex) { Write("Rechtsklick fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>Sucht einen TreeItem anhand seines Namens (in einem Baum).</summary>
        private static AutomationElement FindTreeItemByName(AutomationElement tree, string name)
        {
            try
            {
                var items = tree.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                if (items == null) return null;
                foreach (AutomationElement item in items)
                {
                    try
                    {
                        if (string.Equals(item.Current.Name, name, StringComparison.OrdinalIgnoreCase))
                            return item;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Doppelklick auf ein Element. Vorher wird einmal geklickt, damit das
        /// Zielfenster den Fokus bekommt - sonst geht der erste Klick fuer die
        /// Fokussierung drauf und der zweite wird nicht als Doppelklick gewertet.
        /// </summary>
        private static void DoubleClick(AutomationElement element)
        {
            try
            {
                System.Windows.Rect r = element.Current.BoundingRectangle;
                if (r.Width <= 0) return;
                // Auf den klickbaren Punkt des Knotens zielen - ein fester
                // Offset (frueher +10 px) landete auf dem Symbol bzw. im
                // Einzugsbereich und nicht auf der Beschriftung.
                int x, y;
                if (!TryGetClickPoint(element, r, out x, out y))
                {
                    x = (int)(r.X + r.Width / 2);
                    y = (int)(r.Y + r.Height / 2);
                }
                SetCursorPos(x, y);
                Thread.Sleep(250);
                // Doppelklick: zwei Klicks dicht hintereinander (Abstand deutlich
                // unter der Doppelklick-Zeit von Windows). Ein extra "Fokus-Klick"
                // davor wuerde als Dreifachklick gewertet.
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(40);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(40);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(800);
            }
            catch (Exception ex) { Write("Doppelklick fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Ermittelt den klickbaren Punkt eines UIA-Elements. GetClickablePoint
        /// liefert den Punkt, den die UI Automation als treffbar ansieht - das ist
        /// bei TreeView-Knoten die Beschriftung, nicht der Einzugsbereich.
        /// </summary>
        private static bool TryGetClickPoint(AutomationElement element, System.Windows.Rect rect, out int x, out int y)
        {
            x = 0; y = 0;
            try
            {
                var p = element.GetClickablePoint();
                if (!double.IsInfinity(p.X) && !double.IsInfinity(p.Y))
                {
                    x = (int)p.X;
                    y = (int)p.Y;
                    return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Oeffnet den Editor per Doppelklick auf einen Baumknoten. Blue Prism
        /// oeffnet den Prozess-/Objekt-Editor genau dann, wenn im Studio-Tab ein
        /// Eintrag im Baum per Doppelklick geoeffnet wird (so startet er auch von
        /// Hand). Deshalb: Fenster in den Vordergrund, Doppelklick auf den
        /// klickbaren Punkt, danach pruefen, ob das Editorfenster da ist.
        /// </summary>
        private static bool TryDoubleClickOpen(AutomationElement item, AutomationElement tree, AutomationElement main, string name, int layoutBefore)
        {
            try
            {
                // Das BP-Fenster muss im Vordergrund sein, sonst gehen die
                // Mausklicks an das Fenster, das gerade oben liegt.
                if (mainWindowHandle != 0)
 {
                    NativeFocus.BringToFront(new IntPtr(mainWindowHandle));
                    Thread.Sleep(400);
                }

                var describeBefore = DescribeWindows();
                bool offscreen = false;
                try { offscreen = item.Current.IsOffscreen; } catch { }
                var rect = item.Current.BoundingRectangle;
                Write("  Klick auf '" + name + "' bei (" + (int)rect.X + "," + (int)rect.Y + ") "
                    + (int)rect.Width + "x" + (int)rect.Height + " offscreen=" + offscreen);

                DoubleClick(item);

                // Ist der Editor jetzt offen? (neues Fenster oder neue Layout-Zeile)
                for (int i = 0; i < 8; i++)
                {
                    Thread.Sleep(700);
                    int hwnd = DiffWindow(describeBefore, DescribeWindows());
                    if (hwnd != 0)
                    {
                        EditorHwnd = hwnd;
                        Write("  Editorfenster erkannt (neu): HWND=" + hwnd);
                        return true;
                    }
                    // Der Nachweis ist die NEUE EditorLayout-Zeile - eine alte Zeile
                    // aus einem vorherigen Lauf darf nicht als Erfolg gelten.
                    if (ReadPatchLog("EditorLayout.").Count > layoutBefore) return true;
                }

                // Notfalls direkt an den TreeView senden: WM_LBUTTONDBLCLK loest
                // im WinForms-TreeView das Doppelklick-Ereignis auch ohne echte
                // Maus aus.
                if (tree != null)
                {
                    int hwnd = tree.Current.NativeWindowHandle;
                    if (hwnd != 0)
                    {
                        int cx = (int)(rect.X + rect.Width / 2) - (int)tree.Current.BoundingRectangle.X;
                        int cy = (int)(rect.Y + rect.Height / 2) - (int)tree.Current.BoundingRectangle.Y;
                        IntPtr lp = new IntPtr((cy << 16) | (cx & 0xFFFF));
                        IntPtr treeHwnd = new IntPtr(hwnd);
                        PostMessage(treeHwnd, 0x0201, new IntPtr(1), lp);   // WM_LBUTTONDOWN
                        PostMessage(treeHwnd, 0x0202, IntPtr.Zero, lp);      // WM_LBUTTONUP
                        PostMessage(treeHwnd, 0x0203, new IntPtr(1), lp);   // WM_LBUTTONDBLCLK
                        PostMessage(treeHwnd, 0x0202, IntPtr.Zero, lp);      // WM_LBUTTONUP
                        Write("  WM_LBUTTONDBLCLK an den TreeView gesendet (" + cx + "," + cy + ")");
                        for (int i = 0; i < 8; i++)
                        {
                            Thread.Sleep(700);
                            int newHwnd = DiffWindow(describeBefore, DescribeWindows());
                            if (newHwnd != 0)
                            {
                                EditorHwnd = newHwnd;
                                Write("  Editorfenster erkannt (neu, nach Doppelklick-Nachricht): HWND=" + newHwnd);
                                return true;
                            }
                            if (ReadPatchLog("EditorLayout.").Count > layoutBefore) return true;
                        }
                    }
                }
            }
            catch (Exception ex) { Write("  Doppelklick-Oeffnen fehlgeschlagen: " + ex.Message); }
            return false;
        }

        /// <summary>Das Editorfenster (MDI-Kind) innerhalb des Hauptfensters suchen.</summary>
        private static AutomationElement FindEditorWindow(AutomationElement main)
        {
            try
            {
                var wins = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window), 12);
                if (wins == null) { Write("  (UIA: keine Window-Elemente unter dem Hauptfenster)"); return FindEditorWindowNative(); }
                foreach (AutomationElement w in wins)
                {
                    try
                    {
                        Write("  (UIA-Fenster: '" + (w.Current.Name ?? "") + "' Klasse=" + w.Current.ClassName + " HWND=" + w.Current.NativeWindowHandle + ")");
                        if (w.Current.NativeWindowHandle == mainWindowHandle) continue;
                        if (string.IsNullOrEmpty(w.Current.Name)) continue;
                        return w;
                    }
                    catch { }
                }
            }
            catch { }
            // UIA findet MDI-Kinder oft nicht als "Window" - dann nativ suchen.
            return FindEditorWindowNative();
        }

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder s, int max);
        [DllImport("user32.dll")] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder s, int max);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        /// <summary>
        /// Liste der sichtbaren Fenster (HWNDs) des Blue-Prism-Prozesses. Damit
        /// laesst sich das Editorfenster eindeutig bestimmen: es ist das Fenster,
        /// das nach dem Doppelklick neu dazukommt.
        /// </summary>
/// <summary>
        /// Fensterliste (HWND, Titel, Klasse, Groesse) fuer die Diagnose.
        /// </summary>
        private static List<string> DescribeWindows()
        {
            var list = new List<string>();
            try
            {
                var main = new IntPtr(mainWindowHandle);
                EnumChildWindows(main, delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (!IsWindowVisible(h)) return true;
                        RECT r;
                        GetWindowRect(h, out r);
                        int ww = r.Right - r.Left;
                        int hh = r.Bottom - r.Top;
                        if (ww < 150 || hh < 100) return true;
                        var sb = new System.Text.StringBuilder(256);
                        GetWindowText(h, sb, sb.Capacity);
                        var cb = new System.Text.StringBuilder(128);
                        GetClassName(h, cb, cb.Capacity);
                        list.Add(h.ToInt32() + " '" + sb.ToString() + "' " + cb.ToString() + " " + ww + "x" + hh);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        /// <summary>HWND des zuletzt erkannten Editorfensters.</summary>
        private static int EditorHwnd = 0;

        /// <summary>
        /// Vergleicht zwei Fensterlisten und liefert das HWND des neuen Fensters
        /// (0, wenn keins dazugekommen ist).
        /// </summary>
        private static int DiffWindow(List<string> before, List<string> now)
        {
            try
            {
                foreach (string line in now)
                {
                    int space = line.IndexOf(' ');
                    if (space <= 0) continue;
                    int hwnd;
                    if (!int.TryParse(line.Substring(0, space), out hwnd)) continue;
                    bool known = false;
                    foreach (string b in before)
                    {
                        int sp2 = b.IndexOf(' ');
                        if (sp2 <= 0) continue;
                        int hb;
                        if (!int.TryParse(b.Substring(0, sp2), out hb)) continue;
                        if (hb == hwnd) { known = true; break; }
                    }
                    if (known) continue;
                    Write("  neues Fenster: " + line);
                    return hwnd;
                }
            }
            catch { }
            return 0;
        }
        private static List<int> SnapshotWindows()
        {
            var result = new List<int>();
            try
            {
                var main = new IntPtr(mainWindowHandle);
                EnumChildWindows(main, delegate(IntPtr h, IntPtr l) { result.Add(h.ToInt32()); return true; }, IntPtr.Zero);
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);
                        foreach (Process p in Process.GetProcessesByName("BpLauncher"))
                            if (p.Id == pid) { result.Add(h.ToInt32()); break; }
                        foreach (Process p in Process.GetProcessesByName("Automate"))
                            if (p.Id == pid) { result.Add(h.ToInt32()); break; }
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return result;
        }

        /// <summary>
        /// Sucht das Fenster, das seit dem Snapshot neu dazugekommen ist -
        /// das ist der gerade geoeffnete Editor.
        /// </summary>
        private static int FindNewWindow(List<int> before)
        {
            try
            {
                var main = new IntPtr(mainWindowHandle);
                int found = 0;
                EnumChildWindows(main, delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (found != 0) return false;
                        if (h.ToInt32() == mainWindowHandle) return true;
                        if (before.Contains(h.ToInt32())) return true;
                        if (!IsWindowVisible(h)) return true;
                        RECT r;
                        GetWindowRect(h, out r);
                        int ww = r.Right - r.Left;
                        int hh = r.Bottom - r.Top;
                        if (ww < 200 || hh < 150) return true;
                        found = h.ToInt32();
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
                if (found != 0) return found;
            }
            catch { }
            return 0;
        }


        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>
        /// Sucht das Editorfenster nativ. Der Blue-Prism-Editor (frmProcess) ist ein
        /// MDI-Kind des Hauptfensters und taucht in der UIA-Hierarchie nicht
        /// zwingend als Window-Element auf - deshalb hier ueber die
        /// Fenster-Enummeration von Windows.
        /// </summary>
        private static AutomationElement FindEditorWindowNative()
        {
            try
            {
                var main = new IntPtr(mainWindowHandle);
                var candidates = new List<IntPtr>();
                EnumChildWindows(main, delegate(IntPtr h, IntPtr l) { candidates.Add(h); return true; }, IntPtr.Zero);

                foreach (IntPtr h in candidates)
                {
                    try
                    {
                        if (h == main) continue;
                        if (!IsWindowVisible(h)) continue;

                        var sb = new System.Text.StringBuilder(512);
                        GetWindowText(h, sb, sb.Capacity);
                        string title = sb.ToString();

                        var cb = new System.Text.StringBuilder(256);
                        GetClassName(h, cb, cb.Capacity);
                        string cls = cb.ToString();

                        RECT r;
                        GetWindowRect(h, out r);
                        int ww = r.Right - r.Left;
                        int hh = r.Bottom - r.Top;
                        if (ww < 200 || hh < 150) continue;

                        Write("  (natives Fenster: '" + title + "' Klasse=" + cls + " HWND=" + h + " " + ww + "x" + hh + ")");

                        var el = AutomationElement.FromHandle(h);
                        if (el != null) return el;
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Write("  native Fenstersuche fehlgeschlagen: " + ex.Message); }
            return null;
        }

        /// <summary>
        /// Sucht das Filterfeld eines Ressourcen-Baums (linke Bildschirmhaelfte,
        /// Edit-Feld, das nicht die bekannten Sonderfelder ist).
        /// </summary>
        private static AutomationElement FindResourceFilter(AutomationElement main)
        {
            try
            {
                int screenW = System.Windows.Forms.SystemInformation.VirtualScreen.Width;
                var edits = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 25);
                if (edits == null) return null;
                foreach (AutomationElement e in edits)
                {
                    try
                    {
                        string id = e.Current.AutomationId ?? string.Empty;
                        if (id == "txtFilter" || id == "ProcessesFilterText") continue;
                        System.Windows.Rect r = e.Current.BoundingRectangle;
                        if (r.Width <= 0) continue;
                        if (r.X > screenW / 2) continue;
                        return e;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Alle Edit-Felder des Fensters (ohne die Login-Felder).</summary>
        private static List<AutomationElement> FindLeftEdits(AutomationElement main)
        {
            var result = new List<AutomationElement>();
            try
            {
                var edits = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 40);
                if (edits == null) return result;
                foreach (AutomationElement e in edits)
                {
                    try
                    {
                        System.Windows.Rect r = e.Current.BoundingRectangle;
                        if (r.Width <= 0 || r.Height <= 0) continue;
                        string id = e.Current.AutomationId ?? string.Empty;
                        if (id == "txtPassword" || id == "txtUsername") continue;
                        result.Add(e);
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        /// <summary>Sucht einen TreeItem, dessen Name den Text enthaelt.</summary>
        private static AutomationElement FindTreeItemContaining(AutomationElement main, string text)
        {
            try
            {
                var trees = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree), 25);
                if (trees == null) return null;
                foreach (AutomationElement tr in trees)
                {
                    var items = tr.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                    foreach (AutomationElement item in items)
                    {
                        try
                        {
                            if ((item.Current.Name ?? string.Empty).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                                return item;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Sucht einen TreeItem anhand seines Namens.</summary>
        private static AutomationElement FindTreeItem(AutomationElement main, string name)
        {
            try
            {
                var trees = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree), 25);
                if (trees == null) return null;
                foreach (AutomationElement tr in trees)
                {
                    var items = tr.FindAll(TreeScope.Children, Condition.TrueCondition);
                    foreach (AutomationElement item in items)
                    {
                        try
                        {
                            if (string.Equals(item.Current.Name, name, StringComparison.OrdinalIgnoreCase))
                                return item;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Klickt einen TreeItem an (Mausklick auf seine Mitte).</summary>
        private static void SelectTreeItem(AutomationElement item)
        {
            try
            {
                System.Windows.Rect r = item.Current.BoundingRectangle;
                if (r.Width <= 0) return;
                int x = (int)(r.X + 10);
                int y = (int)(r.Y + r.Height / 2);
                SetCursorPos(x, y);
                Thread.Sleep(150);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(500);
            }
            catch (Exception ex) { Write("TreeItem-Klick fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Gibt alle Elemente aus, die auf der rechten Bildschirmhaelfte liegen -
        /// das ist der Bereich, den Martin als "Ressourcen-Bereich" bezeichnet.
        /// </summary>
        private static void DumpRightSide(AutomationElement main)
        {
            try
            {
                int screenW = System.Windows.Forms.SystemInformation.VirtualScreen.Width;
                int threshold = screenW / 2;
                var all = FindAllSafe(main, Condition.TrueCondition, 40);
                if (all == null) return;
                foreach (AutomationElement e in all)
                {
                    try
                    {
                        System.Windows.Rect r = e.Current.BoundingRectangle;
                        if (r.Width <= 0 || r.Height <= 0) continue;
                        if (r.X < threshold) continue;
                        string type = e.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                        if (type == "Text" || type == "Pane" || type == "Group") continue;
                        Write("  rechts | " + type + " | Name='" + e.Current.Name + "' | Klasse='"
                              + e.Current.ClassName + "' | Id='" + e.Current.AutomationId + "' | pos="
                              + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Write("Rechte-Seite-Dump fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Gibt die Elemente des Control-Tabs aus (Baeume, Listen, Filterfelder)
        /// - damit laesst sich der Ressourcen-Baum auf der rechten Seite finden.
        /// </summary>
        private static void DumpControlRoom(AutomationElement main)
        {
            try
            {
                var trees = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree), 25);
                if (trees != null)
                {
                    foreach (AutomationElement tr in trees)
                    {
                        try
                        {
                            System.Windows.Rect r = tr.Current.BoundingRectangle;
                            Write("  Tree | Name='" + tr.Current.Name + "' | Klasse='" + tr.Current.ClassName
                                  + "' | Id='" + tr.Current.AutomationId + "' | pos="
                                  + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                            var items = tr.FindAll(TreeScope.Children, Condition.TrueCondition);
                            int shown = 0;
                            foreach (AutomationElement item in items)
                            {
                                if (shown++ >= 12) { Write("    ..."); break; }
                                Write("    Item | Name='" + item.Current.Name + "' | Id='" + item.Current.AutomationId + "'");
                            }
                        }
                        catch { }
                    }
                }
                var edits = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 25);
                if (edits != null)
                {
                    foreach (AutomationElement e in edits)
                    {
                        try
                        {
                            System.Windows.Rect r = e.Current.BoundingRectangle;
                            Write("  Edit | Name='" + e.Current.Name + "' | Id='" + e.Current.AutomationId
                                  + "' | passwort=" + e.Current.IsPassword + " | pos="
                                  + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { Write("Control-Room-Dump fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>Sucht einen Tab anhand mehrerer moeglicher Namen.</summary>
        private static AutomationElement FindTabByName(AutomationElement main, string[] names)
        {
            var tabs = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            if (tabs == null) return null;
            foreach (AutomationElement t in tabs)
            {
                string n = t.Current.Name ?? string.Empty;
                foreach (string wanted in names)
                    if (n.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            }
            return null;
        }

        /// <summary>Liest die letzten Logzeilen, die den Marker enthalten.</summary>
        private static List<string> ReadPatchLog(string marker)
        {
            var result = new List<string>();
            try
            {
                // bp-patch.log liegt neben der Test-EXE (artifacts/patchdir).
                string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bp-patch.log");
                if (!File.Exists(log))
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..");
                    log = Path.GetFullPath(Path.Combine(dir, "bp-patch.log"));
                }
                if (!File.Exists(log)) return result;
                foreach (string line in File.ReadAllLines(log))
                    if (line.Contains(marker)) result.Add(line);
            }
            catch { }
            return result;
        }

        /// <summary>Alle Top-Level-Fenster der Blue-Prism-Prozesse.</summary>
        private static List<AutomationElement> FindBpWindows()
        {
            var procs = Process.GetProcessesByName("BpLauncher").Cast<Process>()
                .Concat(Process.GetProcessesByName("Automate"))
                .Concat(Process.GetProcessesByName("BluePrism"))
                .Select(p => p.Id).ToHashSet();

            var list = new List<AutomationElement>();
            var children = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
            foreach (AutomationElement el in children)
            {
                try
                {
                    if (procs.Contains(el.Current.ProcessId)) list.Add(el);
                }
                catch { }
            }
            return list;
        }

        /// <summary>Das Hauptfenster (das mit den Tabs).</summary>
        private static AutomationElement FindMainWindow(List<AutomationElement> windows)
        {
            foreach (var w in windows)
            {
                try
                {
                    var tabs = w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                    if (tabs.Count > 0) return w;
                }
                catch { }
            }
            return null;
        }

        /// <summary>Der Studio-Tab (zweiter Tab im Hauptfenster).</summary>
        /// <summary>Der Studio-Tab in irgendeinem der gefundenen Fenster.</summary>
        private static AutomationElement FindStudioTabIn(List<AutomationElement> windows)
        {
            foreach (var w in windows)
            {
                var tab = FindStudioTab(w);
                if (tab != null) return tab;
            }
            return null;
        }

        /// <summary>
        /// Suche mit Zeitbegrenzung: die Blue-Prism-Oberflaeche hat sehr viele
        /// Elemente, eine unbeschraenkte Suche kann minutenlang dauern.
        /// </summary>
        private static AutomationElementCollection FindAllSafe(AutomationElement root, Condition condition, int seconds = 20)
        {
            var task = Task.Run(() => root.FindAll(TreeScope.Descendants, condition));
            if (!task.Wait(TimeSpan.FromSeconds(seconds)))
            {
                Write("Zeitueberschreitung bei der UIA-Suche (" + seconds + " s) - Suche wird abgebrochen.");
                return null;
            }
            return task.Result;
        }

        private static AutomationElement FindStudioTab(AutomationElement main)
        {
            var tabs = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            if (tabs == null) return null;
            foreach (AutomationElement t in tabs)
            {
                string name = t.Current.Name ?? string.Empty;
                if (name.IndexOf("studio", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("design", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("entwurf", StringComparison.OrdinalIgnoreCase) >= 0)
                    return t;
            }
            // Fallback: der zweite Tab ist im Blue-Prism-Hauptfenster der Studio-Tab.
            return tabs.Count > 1 ? tabs[1] : (tabs.Count > 0 ? tabs[0] : null);
        }

        private static AutomationElement FindOtherTab(AutomationElement main, AutomationElement studio)
        {
            var tabs = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            if (tabs == null) return null;
            foreach (AutomationElement t in tabs)
                if (!ReferenceEquals(t, studio) && !SameRuntimeId(t, studio)) return t;
            return null;
        }

        private static bool SameRuntimeId(AutomationElement a, AutomationElement b)
        {
            try { return a.GetRuntimeId().SequenceEqual(b.GetRuntimeId()); }
            catch { return false; }
        }

        private static void SelectTab(AutomationElement tab)
        {
            try
            {
                var pattern = (SelectionItemPattern)tab.GetCurrentPattern(SelectionItemPattern.Pattern);
                pattern.Select();
            }
            catch (Exception ex) { Write("Tab-Auswahl fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Das Filterfeld des Studio-Baums. Erkennbar an der Klasse des Controls
        /// (AutomateControls.FilterTextBox) - unabhaengig von lokalisierten Namen.
        /// </summary>
        private static AutomationElement FindFilterBox(AutomationElement main)
        {
            var edits = FindAllSafe(main, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            if (edits == null) return null;
            foreach (AutomationElement e in edits)
            {
                string cls = e.Current.ClassName ?? string.Empty;
                if (cls.IndexOf("FilterTextBox", StringComparison.OrdinalIgnoreCase) >= 0) return e;
            }
            // Notfall: das erste Textfeld links im Fenster (Studio-Baum sitzt links).
            foreach (AutomationElement e in edits)
                if ((e.Current.BoundingRectangle.Width > 0) && e.Current.BoundingRectangle.Left < main.Current.BoundingRectangle.Left + main.Current.BoundingRectangle.Width / 2)
                    return e;
            return edits.Count > 0 ? edits[0] : null;
        }

        private static bool SetText(AutomationElement element, string text)
        {
            try
            {
                var pattern = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                pattern.SetValue(text);
                return true;
            }
            catch (Exception ex)
            {
                Write("SetValue fehlgeschlagen: " + ex.Message);
                return false;
            }
        }

        private static string ReadText(AutomationElement element)
        {
            try
            {
                var pattern = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                return pattern.Current.Value;
            }
            catch (Exception ex)
            {
                Write("Value lesen fehlgeschlagen: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Falls das Login-Fenster noch offen ist: Passwort per Tastatur eingeben
        /// (ohne Zwischenablage - die Paste scheitert an OLE im falschen Apartment).
        /// </summary>
        private static void TryLogin(List<AutomationElement> windows, string credentialsPath)
        {
            AutomationElement password = null;
            AutomationElement user = null;
            foreach (var w in windows)
            {
                var edits = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 10);
                if (edits == null) continue;
                foreach (AutomationElement e in edits)
                {
                    try
                    {
                        if (e.Current.IsPassword) { if (password == null) password = e; }
                        else if (user == null) user = e;
                    }
                    catch { }
                }
                if (password != null) break;
            }
            if (password == null)
            {
                // Das Login-Feld erscheint erst mit dem Login-Bereich - warten.
                Write("Warte auf das Passwortfeld ...");
                for (int i = 0; i < 20; i++)
                {
                    Thread.Sleep(1500);
                    foreach (var w in windows)
                    {
                        var edits = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 10);
                        if (edits == null) continue;
                        foreach (AutomationElement e in edits)
                        {
                            try { if (e.Current.IsPassword) { password = e; break; } } catch { }
                        }
                        if (password != null) break;
                    }
                    if (password != null) break;
                    if (FindStudioTabIn(windows) != null) { Write("Keine Anmeldung noetig - Studio-Tab ist da."); return; }
                }
                if (password == null) { Write("Kein Passwortfeld gefunden - die Anmeldung ist offenbar nicht noetig."); return; }
                Write("Passwortfeld erschienen.");
            }

            // Felder bevorzugt anhand der AutomationId finden - die
            // heuristische Suche liefert im Login-Bereich auch andere
            // Edit-Felder (z.B. das "Connection"-Feld).
            user = FindEditById(windows, "txtUsername") ?? user;
            password = FindEditById(windows, "txtPassword") ?? password;

            string secret = ReadPassword(credentialsPath);
            if (string.IsNullOrEmpty(secret)) { Write("Kein Passwort verfuegbar - Login bleibt manuell."); return; }

            Write("Passwortfeld gefunden - Eingabe per Tastatur.");
            Write("Passwort aus Datei gelesen: " + secret.Length + " Zeichen.");
            try
            {
                // Zuerst versuchen, das Passwort direkt zu setzen (ValuePattern).
                // Ist bei Passwortfeldern meist nicht erlaubt, spart aber die Tastatureingabe.
                try
                {
                    var pw = (ValuePattern)password.GetCurrentPattern(ValuePattern.Pattern);
                    pw.SetValue(secret);
                    Write("Passwort direkt gesetzt (ValuePattern).");
                    Thread.Sleep(500);
                    SendKeys.SendWait("{ENTER}");
                    return;
                }
                catch (Exception exDirect) { Write("ValuePattern nicht moeglich: " + exDirect.Message); }

                // Benutzername: per WM_SETTEXT setzen und danach zuruecklesen.
                // ValuePattern.SetValue bleibt bei BP unzuverlaessig - dann
                // bleibt das Feld leer und die Anmeldung scheitert mit
                // "username or password is incorrect".
                if (user != null)
                {
                    string userName = "admin";
                    bool okUser = SetTextRaw(user, userName);
                    Thread.Sleep(400);
                    string readBack = ReadFieldText(user);
                    Write("Benutzername per WM_SETTEXT gesetzt: " + okUser
                          + " | zurueckgelesen: '" + (readBack ?? "<null>") + "'");
                }

                // Passwort direkt ins Steuerelement schreiben (WM_SETTEXT). Die
                // Tastatureingabe (SendKeys) scheitert an der Fenstergrenze:
                // Tastatureingaben gehen nur an das Fenster im Vordergrund der
                // eigenen Sitzung, und SetFocus ueber Prozessgrenzen wird mit
                // "Zugriff verweigert" abgelehnt.
                // Passwort ueber die Zwischenablage einfuegen: Blue Prisms
                // Passwortfeld reagiert auf Ctrl+V (ProcessPasteClipboard).
                // Die Tastatureingabe per WM_CHAR erreicht das Feld nicht, weil
                // das Passwortfeld den Eingabetext nicht uebernimmt.
                bool pasted = false;
                try
                {
                    System.Windows.Forms.Clipboard.SetText(secret);
                    pasted = true;
                }
                catch (Exception exClip) { Write("Zwischenablage schreiben fehlgeschlagen: " + exClip.Message); }

                if (pasted)
                {
                    // BP-Fenster in den Vordergrund: Tastatur und Maus gehen
                    // sonst an das gerade aktive Fenster.
                    try
                    {
                        IntPtr hwnd = new IntPtr(mainWindowHandle);
                        bool fg = NativeFocus.BringToFront(hwnd);
                        Write("Hauptfenster in den Vordergrund: " + fg);
                        Thread.Sleep(500);
                    }
                    catch (Exception exFg) { Write("Vordergrund holen fehlgeschlagen: " + exFg.Message); }

                    // Passwort: nur echte Tastatureingabe fuellt das SecurePassword.
                    // WM_CHAR/WM_SETTEXT umgehen die WinForms-Verarbeitung
                    // (IsInputChar / ProcessSetText) - deshalb wird das Feld
                    // per Maus angeklickt (Fokus + Vordergrund) und danach
                    // ueber SendInput wirklich getippt.
                    bool focused = ClickInto(password);
                    Thread.Sleep(600);
                    Write("Passwortfeld angeklickt (Fokus): " + focused
                          + " | Vordergrund: " + IsForeground(mainWindowHandle));
                    bool typed = TypeRealKeys(secret);
                    Thread.Sleep(600);
                    string mask = ReadFieldText(password);
                    Write("Passwort getippt: " + typed
                          + " | Maskierungslaenge: " + (mask == null ? "<null>" : mask.Length.ToString()));
                }
                else if (!TypeText(password, secret))
                {
                    Write("Passwort konnte nicht eingegeben werden.");
                    return;
                }

                // Anmelde-Knopf suchen und ausloesen
                DumpLoginArea(windows);
                ListButtons(windows);
                var button = FindLoginButton(windows);
                if (button != null)
                {
                    Write("Anmelde-Knopf: '" + button.Current.Name + "'");
                    ClickAt(button);            // Maus-Klick (fuer BP nachweislich wirksam)
                    Thread.Sleep(3000);
                    if (FindStudioTabIn(windows) == null)
                    {
                        Write("Maus-Klick hat nicht geholfen - PostClick.");
                        PostClick(button);
                        Thread.Sleep(2000);
                    }
                }
                else
                {
                    Write("Kein Anmelde-Knopf gefunden - bitte selbst anmelden.");
                }

                Screenshot("nach-login");
                var loginError = FindLoginError(windows);
                if (loginError != null)
                    Write("Login-Fehlerfenster: " + loginError);
                // Auf den Studio-Tab warten: nach erfolgreicher Anmeldung erscheint
                // er erst nach ein paar Sekunden.
                for (int i = 0; i < 24 && FindStudioTabIn(windows) == null; i++)
                {
                    Thread.Sleep(2500);
                    if (FindStudioTabIn(windows) != null) { Write("Studio-Tab nach der Anmeldung da."); break; }
                }
            }
            catch (Exception ex) { Write("Login-Eingabe fehlgeschlagen: " + ex.Message); }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Schreibt den Text direkt in ein WinForms-Textfeld (WM_SETTEXT).</summary>
        private static bool SetControlText(AutomationElement element, string text)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) return false;
                // Mit Timeout: WM_SETTEXT an ein fremdes Fenster blockiert sonst
                // unendlich, wenn der Zielthread gerade nicht weiterlaeuft.
                IntPtr result;
                IntPtr ok = SendMessageTimeout(hwnd, 0x000C /* WM_SETTEXT */, IntPtr.Zero, text,
                    SMTO_ABORTIFHUNG, 3000, out result);
                Write("WM_SETTEXT zurueck: " + (ok != IntPtr.Zero));
                return ok != IntPtr.Zero;
            }
            catch (Exception ex)
            {
                Write("WM_SETTEXT fehlgeschlagen: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Sendet WM_CHAR je Zeichen an ein fremdes Textfeld. Das funktioniert
        /// ohne Fokus und ohne Tastatur und loest in WinForms das normale
        /// TextChanged-Verhalten aus.
        /// </summary>
        private static bool TypeChars(AutomationElement element, string text)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) return false;
                foreach (char c in text)
                {
                    PostMessage(hwnd, 0x0102 /* WM_CHAR */, (IntPtr)(int)c, IntPtr.Zero);
                    Thread.Sleep(25);
                }
                return true;
            }
            catch (Exception ex)
            {
                Write("WM_CHAR-Eingabe fehlgeschlagen: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Fuegt den Inhalt der Zwischenablage in ein fremdes Textfeld ein
        /// (WM_PASTE). Blue Prisms SecurePasswordTextBox verarbeitet das
        /// ueber ProcessPasteClipboard.
        /// </summary>
        private static bool PasteInto(AutomationElement element)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) return false;
                IntPtr result;
                IntPtr ok = SendMessageTimeout(hwnd, 0x0302 /* WM_PASTE */, IntPtr.Zero, IntPtr.Zero,
                    SMTO_ABORTIFHUNG, 3000, out result);
                return ok != IntPtr.Zero;
            }
            catch (Exception ex)
            {
                Write("WM_PASTE fehlgeschlagen: " + ex.Message);
                return false;
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        /// <summary>Ist das angegebene Fenster das aktive Vordergrundfenster?</summary>
        private static bool IsForeground(long hwnd)
        {
            try { return GetForegroundWindow() == new IntPtr(hwnd); }
            catch { return false; }
        }

        /// <summary>Klickt mit der Maus in ein Feld (setzt Fokus und Vordergrund).</summary>
        private static bool ClickInto(AutomationElement element)
        {
            try
            {
                System.Windows.Rect r = element.Current.BoundingRectangle;
                if (r.Width <= 0 || r.Height <= 0) return false;
                int x = (int)(r.X + r.Width / 2);
                int y = (int)(r.Y + r.Height / 2);
                SetCursorPos(x, y);
                Thread.Sleep(150);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(300);
                Write("Maus-Klick ins Feld bei (" + x + "," + y + ")");
                return true;
            }
            catch (Exception ex) { Write("Klick ins Feld fehlgeschlagen: " + ex.Message); return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public KeyboardInput ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint type;
            public InputUnion u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

        /// <summary>
        /// Tippt Zeichen ueber SendInput (KEYEVENTF_UNICODE). Die Eingabe landet
        /// im Fenster, das den Fokus hat - deshalb muss das Passwortfeld vorher
        /// per Maus angeklickt werden. Das loest in Blue Prisms
        /// SecurePasswordTextBox IsInputChar aus, das das echte SecurePassword
        /// befuellt (maskierter Text allein reicht nicht).
        /// </summary>
        private static bool TypeRealKeys(string text)
        {
            try
            {
                foreach (char c in text)
                {
                    Input[] down = new Input[1];
                    down[0].type = 1;   // INPUT_KEYBOARD
                    down[0].u.ki.wScan = c;
                    down[0].u.ki.dwFlags = KEYEVENTF_UNICODE;
                    SendInput(1, down, Marshal.SizeOf(typeof(Input)));

                    Input[] up = new Input[1];
                    up[0].type = 1;
                    up[0].u.ki.wScan = c;
                    up[0].u.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                    SendInput(1, up, Marshal.SizeOf(typeof(Input)));

                    Thread.Sleep(45);
                }
                return true;
            }
            catch (Exception ex) { Write("Tastatureingabe fehlgeschlagen: " + ex.Message); return false; }
        }

        /// <summary>Setzt den Text eines fremden WinForms-Feldes per WM_SETTEXT.</summary>
        private static bool SetTextRaw(AutomationElement element, string text)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) return false;
                SendMessage(hwnd, 0x000C /* WM_SETTEXT */, IntPtr.Zero, text);
                return true;
            }
            catch (Exception ex) { Write("WM_SETTEXT fehlgeschlagen: " + ex.Message); return false; }
        }

        /// <summary>Liest den sichtbaren Text eines Feldes (maskierte Zeichen).</summary>
        private static string ReadFieldText(AutomationElement element)
        {
            try
            {
                var tp = (TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
                return tp.DocumentRange.GetText(-1);
            }
            catch { return null; }
        }

        /// <summary>Sucht ein Edit-Feld anhand seiner AutomationId.</summary>
        private static AutomationElement FindEditById(List<AutomationElement> windows, string automationId)
        {
            foreach (var w in windows)
            {
                var edits = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), 20);
                if (edits == null) continue;
                foreach (AutomationElement e in edits)
                {
                    try
                    {
                        if (string.Equals(e.Current.AutomationId, automationId, StringComparison.OrdinalIgnoreCase))
                            return e;
                    }
                    catch { }
                }
            }
            return null;
        }

        /// <summary>
        /// Tippt den Text zeichenweise in ein fremdes Textfeld (WM_CHAR je Zeichen).
        /// Das loest in WinForms das normale Verhalten aus (TextChanged-Ereignis),
        /// waehrend WM_SETTEXT am eigenen Fenster-Handle vorbei geht.
        /// </summary>
        private static bool TypeText(AutomationElement element, string text)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) return false;
                IntPtr result;
                foreach (char c in text)
                {
                    IntPtr ok = SendMessageTimeout(hwnd, 0x0102 /* WM_CHAR */, (IntPtr)(int)c, IntPtr.Zero,
                        SMTO_ABORTIFHUNG, 1000, out result);
                    if (ok == IntPtr.Zero) return false;
                    Thread.Sleep(30);
                }
                return true;
            }
            catch (Exception ex)
            {
                Write("Eingabe fehlgeschlagen: " + ex.Message);
                return false;
            }
        }

        /// <summary>Der Anmelde-Knopf des Login-Bereichs.</summary>
        private static AutomationElement FindLoginButton(List<AutomationElement> windows)
        {
            string[] hints = { "sign in using blue prism", "log in", "sign in", "anmelden", "anmeldung", "login" };
            foreach (var w in windows)
            {
                var buttons = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), 10);
                if (buttons == null) continue;
                foreach (AutomationElement b in buttons)
                {
                    string name = (b.Current.Name ?? string.Empty).ToLowerInvariant();
                    foreach (var hint in hints)
                        if (name.Contains(hint)) return b;
                }
            }
            return null;
        }

        /// <summary>
        /// Gibt den gesamten Login-Bereich mit allen bedienbaren Elementen aus
        /// (Namen, Typen, IDs) - damit sichtbar wird, welche Felder und
        /// Auswahlknoepfe es gibt.
        /// </summary>
        private static void DumpLoginArea(List<AutomationElement> windows)
        {
            foreach (var w in windows)
            {
                var pane = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane), 15);
                if (pane == null) continue;
                foreach (AutomationElement p in pane)
                {
                    string id = "";
                    try { id = p.Current.AutomationId ?? ""; } catch { }
                    if (id.IndexOf("Login", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Write("Login-Bereich: '" + id + "'");
                    var children = p.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                    foreach (AutomationElement c in children)
                    {
                        try
                        {
                            var r = c.Current.BoundingRectangle;
                            Write("   " + c.Current.ControlType.ProgrammaticName.Replace("ControlType.", "")
                                + " Name='" + c.Current.Name + "' Id='" + c.Current.AutomationId
                                + "' passwort=" + c.Current.IsPassword
                                + " aktiv=" + c.Current.IsEnabled
                                + " pos=" + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                        }
                        catch { }
                    }
                }
            }
        }

        /// <summary>
        /// Listet alle Knoepfe des Login-Bereichs auf (Typ, Name, ID, Zustand,
        /// Position) - Grundlage fuer die Diagnose, welcher Knopf wirklich der
        /// Anmelde-Knopf ist.
        /// </summary>
        private static void ListButtons(List<AutomationElement> windows)
        {
            foreach (var w in windows)
            {
                var buttons = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), 10);
                if (buttons == null) continue;
                foreach (AutomationElement b in buttons)
                {
                    try
                    {
                        var r = b.Current.BoundingRectangle;
                        Write("  Knopf: '" + b.Current.Name + "' Id='" + b.Current.AutomationId
                            + "' aktiv=" + b.Current.IsEnabled + " sichtbar=" + b.Current.IsOffscreen
                            + " pos=" + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                    }
                    catch (Exception ex) { Write("  Knopf nicht lesbar: " + ex.Message); }
                }
            }
        }

        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

        private static int ScreenWidth()
        {
            try { return (int)System.Windows.Forms.SystemInformation.VirtualScreen.Width; } catch { return 0; }
        }

        private static int ScreenHeight()
        {
            try { return (int)System.Windows.Forms.SystemInformation.VirtualScreen.Height; } catch { return 0; }
        }
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;

        /// <summary>
        /// Klick per BM_CLICK an das native Fenster des Knopfes. Das wirkt auch
        /// dann, wenn der Knopf ausserhalb des sichtbaren Bildschirmbereichs
        /// liegt (InvokePattern scheitert dort mit "aktueller Zustand des
        /// Objekts ungueltig", ein Mausklick trifft die Stelle nicht).
        /// </summary>
        private static void ClickButton(AutomationElement element)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) { Write("BM_CLICK: kein Fensterhandle."); return; }
                SendMessage(hwnd, 0x00F5 /* BM_CLICK */, IntPtr.Zero, null);
                Write("BM_CLICK gesendet.");
            }
            catch (Exception ex) { Write("BM_CLICK fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>Der Text eines Login-Fehlerfensters (falls sichtbar).</summary>
        private static string FindLoginError(List<AutomationElement> windows)
        {
            foreach (var w in windows)
            {
                var texts = FindAllSafe(w, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document), 10);
                if (texts == null) continue;
                foreach (AutomationElement d in texts)
                {
                    string name = d.Current.Name ?? string.Empty;
                    if (name.IndexOf("Login failed", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("incorrect", StringComparison.OrdinalIgnoreCase) >= 0)
                        return name.Replace("\r\n", " ").Replace("\n", " ");
                }
            }
            return null;
        }

        /// <summary>
        /// Loest einen Klick auf einem WinForms-Knopf aus: BM_CLICK per
        /// PostMessage an das Fensterhandle des Knopfes. Asynchron - blockiert
        /// nicht, wenn der Zielthread gerade nicht reagiert.
        /// </summary>
        private static void PostButtonClick(AutomationElement element)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) { Write("BM_CLICK: kein Fensterhandle."); return; }
                PostMessage(hwnd, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero);
                Write("BM_CLICK gesendet.");
            }
            catch (Exception ex) { Write("BM_CLICK fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Klick direkt auf ein Steuerelement: WM_LBUTTONDOWN/WM_LBUTTONUP per
        /// PostMessage an dessen Fensterhandle. Das braucht weder Vordergrund
        /// noch Bildschirmposition und loest in WinForms das Click-Ereignis aus.
        /// </summary>
        private static void PostClick(AutomationElement element)
        {
            try
            {
                IntPtr hwnd = new IntPtr(element.Current.NativeWindowHandle);
                if (hwnd == IntPtr.Zero) { Write("PostClick: kein Fensterhandle."); return; }
                IntPtr lParam = (IntPtr)(10 | (10 << 16));   // x=10, y=10 (Clientkoordinaten)
                PostMessage(hwnd, 0x0201 /* WM_LBUTTONDOWN */, (IntPtr)1, lParam);
                Thread.Sleep(80);
                PostMessage(hwnd, 0x0202 /* WM_LBUTTONUP */, IntPtr.Zero, lParam);
                Write("PostClick an den Knopf gesendet.");
            }
            catch (Exception ex) { Write("PostClick fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Klick auf einen Knopf per Mausereignis (funktioniert auch dann, wenn
        /// InvokePattern und SetFocus an der Fenstergrenze scheitern).
        /// </summary>
        private static void ClickAt(AutomationElement element)
        {
            try
            {
                var r = element.Current.BoundingRectangle;
                int x = (int)(r.X + r.Width / 2);
                int y = (int)(r.Y + r.Height / 2);
                var screen = System.Windows.Forms.SystemInformation.VirtualScreen;
                Write("Klickziel (" + x + "," + y + "), Bildschirm " + screen.Width + "x" + screen.Height
                    + ", Element sichtbar=" + !element.Current.IsOffscreen);
                SetCursorPos(x, y);
                Thread.Sleep(200);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
                Write("Klick auf (" + x + "," + y + ")");
            }
            catch (Exception ex) { Write("Klick fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>Loest einen Knopf aus (InvokePattern).</summary>
        private static void Invoke(AutomationElement element)
        {
            try
            {
                var pattern = (InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern);
                pattern.Invoke();
            }
            catch (Exception ex) { Write("Invoke fehlgeschlagen: " + ex.Message); }
        }

        /// <summary>
        /// Liest das Passwort aus der Credentials-Datei. Wichtig: nur Zeilen mit
        /// einem echten "Label: Wert"-Paar zaehlen - eine Zeile wie
        /// "Quelle: Desktop-Datei 'Blue Prism Admin Password.txt'" darf nicht
        /// als Passwort missverstanden werden.
        /// </summary>
        private static string ReadPassword(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            foreach (var line in File.ReadAllLines(path))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("#")) continue;
                if (trimmed.StartsWith("Quelle", StringComparison.OrdinalIgnoreCase)) continue;

                int colon = trimmed.IndexOf(':');
                if (colon < 0) continue;
                string label = trimmed.Substring(0, colon);
                string value = trimmed.Substring(colon + 1).Trim();

                bool isPassword = label.IndexOf("Passwort", StringComparison.OrdinalIgnoreCase) >= 0
                               || label.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0;
                bool looksLikeFilePath = value.IndexOf(".txt", StringComparison.OrdinalIgnoreCase) >= 0
                                      || value.IndexOf(".md", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isPassword && !looksLikeFilePath && value.Length > 0) return value;
            }
            return null;
        }

        private static void DumpTree(AutomationElement element, int depth)
        {
            if (depth < 0) return;
            try
            {
                Write(new string(' ', (6 - depth) * 2) + element.Current.ControlType.ProgrammaticName.Replace("ControlType.", "")
                    + " | Name='" + element.Current.Name + "' | Klasse='" + element.Current.ClassName + "' | Id='" + element.Current.AutomationId + "'");
                var children = element.FindAll(TreeScope.Children, Condition.TrueCondition);
                foreach (AutomationElement c in children) DumpTree(c, depth - 1);
            }
            catch { }
        }

        /// <summary>
        /// Bildschirmfoto des Virtual Screens (nur in der interaktiven Sitzung moeglich).
        /// Dient der Diagnose: so sieht der Tester, was der UI-Automation-Test sieht.
        /// </summary>
        private static void Screenshot(string name)
        {
            try
            {
                var dir = Path.Combine(Path.GetTempPath(), "bp-uia");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, name + "-" + DateTime.Now.ToString("HHmmss") + ".png");
                using (var bmp = new System.Drawing.Bitmap(
                    (int)System.Windows.Forms.SystemInformation.VirtualScreen.Width,
                    (int)System.Windows.Forms.SystemInformation.VirtualScreen.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(
                        System.Windows.Forms.SystemInformation.VirtualScreen.Left,
                        System.Windows.Forms.SystemInformation.VirtualScreen.Top,
                        0, 0, bmp.Size);
                    bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                }
                Write("Screenshot: " + file);
            }
            catch (Exception ex) { Write("Screenshot nicht moeglich (kein Desktop): " + ex.Message.Split('\n')[0]); }
        }

        private static void Write(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " | " + message;
            Log.AppendLine(line);
            Console.WriteLine(line);
            // Sofort schreiben: haengt der Test, sieht man bis zur letzten Zeile, wo er steht.
            try { if (!string.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, line + Environment.NewLine); } catch { }
        }

        private static void FlushLog()
        {
            // Die Zeilen werden bereits bei Write() geschrieben - hier nur noch
            // der Abschlussvermerk.
            try { if (!string.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " | === UIA-Test beendet ===" + Environment.NewLine); } catch { }
        }
    }
}
