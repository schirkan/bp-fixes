# TODO - BP Fixes

## Erledigt
- [x] Projektordner + lokales Git-Repo (kein Remote)
- [x] Umgebungs-Inventar (BPE 7.5.1.18099, .NET Framework 4.8)
- [x] Decompile-Toolchain: ILSpy (dotnet tool install -g ilspycmd), `scripts/decompile.ps1`
- [x] IL-Patch-Engine (dnlib) mit `trace`, `replaceBody` und `injectHook`
- [x] Patch-Plan-Format (`patch.json`) + externer Hook-Assemblies
- [x] Shadow-Anwendungsbasis (Junctions/Hardlinks) + eigener Launcher
- [x] Nachweis: gepatchte Assembly wird aus externem Ordner geladen, Hook laeuft, Original bleibt unangetastet
- [x] Echter Start von Automate.exe unter dem Launcher (BP-Log: Process=BpLauncher)
- [x] **Fix 01 Analyse**: Studio-Treeview-Filterung - Ursachen belegt (Klon + ExpandAll + Cache-Invalidierung + FindSubGroup-DFS + Rechteabfragen), Massnahmen A-H priorisiert
- [x] **Fix 02 Analyse**: Filterpersistenz - Zustand nur in `_txtFilter`, Persistenzoptionen (UserConfig empfohlen) und Fallstricke
- [x] **Fix 02 umgesetzt (In-Memory)**: 3 Hooks in `AutomateUI.dll` (aql/aqm/ctlDevelopView.OnLoad),
      Hook-Klasse `StudioFilterHooks` mit statischem Wert, Patch-Plan `patches/single/fix-02-studio-filter-memory`
- [x] Verifikationswerkzeuge: `BpPatch.Inspect` (statischer IL-Nachweis), `BpPatch.Test` (Logik-, Restore- und Laufzeit-Rauchtest),
      `--prepare-only` im Launcher fuer Patch ohne App-Start

## Offen
- [ ] **Blue Prism 7.4.1 auf dem Zielsystem**: der Patch-Plan ist gegen 7.5.1 gebaut (obfuskierte
      Methodennamen). Benoetigt werden die 7.4.1-Assemblies `AutomateUI.dll`, `AutomateControls.dll`
      und `AutomateProcessCore.dll` der Zielinstallation, um die alternativen Methodennamen je
      Regel (`methodNames`) zu ergaenzen.
- [ ] **Netzlaufwerk als Deployment-Ort**: umgesetzt und verifiziert (lokales Arbeitsverzeichnis
      `%LOCALAPPDATA%\BpPatch\work-<BP-Version>`), inkl. echtem Start ueber einen UNC-Pfad.
- [x] **Fix 04 Analyse**: Toolbar-Anordnung im Prozess-/Objekt-Editor - Initialanordnung
      (Designer + `EnforceToolbarOrder`), Persistenzschicht vorhanden (Tabelle `BPAToolPosition`,
      Prefs `studio.tools.save-positions`/`lock-positions`) aber per Default AUS, dazu sechs
      Befunde als Ursachen fuer 'durcheinander'/'ausgeblendet'.
      Spec: `specs/fix-04-editor-toolbar-layout.md`
- [x] **Fix 04 umgesetzt**: neue Initialisierung der Editor-Toolbars in `frmProcess.OnShown` (nach `UpdateToolStripPositioning()`).
      `SkillsToolbarPanel` initial ausgeblendet, Positionen und Sichtbarkeit der oberen Toolbars aus der zentralen Config.
      Die linke Werkzeugpalette (`toolstripTools`) wird bewusst nicht angefasst (Vorgabe vom 25.12.2026: keine Erzwingung).
      Hook: `EditorToolbarLayout.ApplyLayout`, Regel in `patches/combined/patch.json` (Feature `fix04EditorToolbarLayout`).
      Spec: `specs/fix-04-editor-toolbar-layout.md` (Abschnitt 9)
- [x] **Fix 05 umgesetzt**: Schliessen des Editorfensters loest keinen Reload des Studio-Tabs mehr aus.
      Eingriff in `ctlDevelopView.pd` (`replaceBodyWithThis`): Lock-Status des Process-Knotens wird weiterhin aktualisiert,
      der Reload (`pb()` -> `pa()` -> Baum neu materialisieren + `ls.RefreshView()`) entfaellt.
      Hook: `StudioRefreshHooks.OnEditorFormClosed`, Feature `fix05NoStudioRefreshOnEditorClose`.
      Spec: `specs/fix-05-editor-close-studio-refresh.md`
- [x] **Zentrale Config mit Feature-Flags**: `bp-patch.config.json` neben dem Launcher (`artifacts/patchdir`, Vorlage `config/bp-patch.config.json`).
      Flags fuer Fix 01-05; Regeln mit abgeschaltetem Flag werden gar nicht erst angewendet (Originalcode bleibt).
      Spec: `specs/central-config-feature-flags.md`
- [x] **Fix 06 umgesetzt**: beim Laden eines Prozesses/Objekts wird der Zoom **aller Seiten** auf 100 % zuruecksetzt -
      **ohne** das Prozess-XML zu aendern (der gespeicherte Zoom bleibt unangetastet).
      Hooks: `ZoomResetHooks.ResetZoomOnLoad` in `ctlProcessViewer.Startup` (aftercall `UpdateSheetTabs`),
      `PrepareXmlZoom`/`RestoreSessionZoom` in `BluePrismProcess.GetSubSheetXML` (AutomateProcessCore, start/end).
      Zielwert aus der zentralen Config (`editorZoom.percent`, Standard 100), Feature `fix06ResetZoomOnLoad`.
      Spec: `specs/fix-06-reset-zoom-on-load.md`
- [x] **Fix 07 umgesetzt**: ein Zoomwechsel gilt fuer **alle Seiten** des Prozesses.
      Hook: `ZoomResetHooks.ApplyZoomToAllPages` in `ctlProcessViewer.DoZoom` (aftercall `InvalidateView`),
      Feature `fix07GlobalZoom`. Deckt alle Zoomwege ab (ComboBox, Zoom-In/Out, dynamischer Zoom).
      Spec: `specs/fix-07-global-zoom.md`
- [x] **GUI-Nachweis Fix 04/05 (automatisiert, 29.12.2026 19:38-19:39)** - der Editor laesst sich
      jetzt oeffnen: Doppelklick auf den TreeView-Knoten (WM_LBUTTONDBLCLK an den TreeView;
      der synthetische Maus-Doppelklick allein reicht in dieser Umgebung nicht), danach
      WM_CLOSE an das neu entstandene Fenster.
      Logzeilen: `EditorLayout.Anordnung gesetzt: Skills-Leiste=ausgeblendet, applyLayout=True`
      und `StudioRefresh.Editorfenster geschlossen - Studio-Refresh unterdrueckt
      (Lock-Status aktualisiert)` -> `ERGEBNIS Fix 05: OK`, `ERGEBNIS: Editor-Test bestanden`.
- [ ] **GUI-Nachweis Fix 04/05 zusaetzlich manuell (Martin)** - der UI-Automat oeffnet in dieser Installation
      den Process Studio nicht: Doppelklick auf den Baumknoten, Rechtsklick und Shift+F10 fuehren
      kein Popup und kein Editorfenster auf (kein Fenster mit der Klasse #32768 gefunden, keine
      UIA-Fensterbewegung). Der Editor-Test im UIA-Werkzeug (`--editor-only`) ist vorbereitet und
      schlaegt automatisch an, sobald der Editor sich oeffnen laesst.
      **Manuell in 30 Sekunden pruefbar**: Studio-Tab -> Prozess doppelklicken (Editor geht auf);
      Skills-Leiste rechts ausgeblendet, Toolbars in zwei Zeilen
      (Standard+Font / Debug+Search); Editor schliessen -> der Studio-Tab bleibt unveraendert
      (kein Neuaufbau des Baums). Erwartete Logzeilen in `artifacts/patchdir/bp-patch.log`:
      `EditorLayout.Anordnung gesetzt: ...` und `StudioRefresh.Editorfenster geschlossen - ...`.
- [x] **Fix 03 Stufe 1 gebaut**: Repaint-Bundelung um den Queue-Baumaufbau (`hx()`) - ein
      Repaint statt 200; Mess-Hooks fuer OnLoad, Queue-Baum, RefreshView und rechte Seite.
      Plan: `patches/single/fix-03-control-room-render-performance/patch.json`,
      Spec: `specs/fix-03-control-room-render-performance.md`
- [x] **Fix 03 Messung im Studio**: `ControlRoom geladen: Dauer=1097 ms Knoten=14`,
      `ControlRoom Queue-Baum: Dauer=24 ms Knoten=4`. Achtung: diese Installation hat nur
      14/4 Knoten - die Messung ist gegenueber 200 Queues nicht repraesentativ
      (Details in `specs/fix-03-control-room-render-performance.md`)
- [ ] **Fix 03 Stufe 2**: doppelte Materialisierung und Queue-Baum-Cache (C/D) sowie
      Rechte-Cache (F) - brauchen einen anderen Mechanismus als den Hook (Rumpf von `hx()`
      nutzt obfuskierte Ressourcen-IDs). Nutzhang bei 200 Queues / 2 Gruppen: Server-Roundtrip
      mit effektiven Rechten je Queue
- [x] **Erneuter GUI-Test** nach der STA-Reparatur des Launchers: Anmeldung, Studio-Tab und
      Filterverhalten laufen automatisiert ueber scripts/run-uia-test.ps1 (UIA, interaktive Sitzung).
- [x] **GUI-Test Fix 02 (automatisierter UIA-Test)**: Der Filterwert ueberlebt den Tabwechsel.
      Nachweis aus artifacts/patchdir/uia-test-detail.log (24.12.2026, 08:50):
      'Filtertext gesetzt: Rechnung' -> Tabwechsel Home -> zurueck Studio ->
      'Filterwert nach dem Tabwechsel: Rechnung' -> 'ERGEBNIS: OK'.
      Die Anmeldung war der letzte Blocker (siehe DECISIONS).
- [x] **Fix 01 Stufe 1 gebaut**: `GroupTreeControl.aps` ersetzt (neue Engine-Aktion `replaceBodyWithThis`),
      Hook `StudioFilterPerf` mit Debounce (300 ms), gezieltem Expandieren, Match auf `TreeNode.Name`
      (OrdinalIgnoreCase, mit Fallback auf den lokalisierten Anzeigamenamen) und `ClearGroupCache`
      nur zu Beginn einer Filtersitzung; Tests gegen den echten `FilterableTreeView` gruen
- [x] **GUI-/Performance-Test Fix 01** (Log: StudioFilterPerf.*): Der Hook laeuft im echten Studio.
      Mit Filter 'system' gibt es Treffer: 'Treffer=3 Knoten=7' (erster Lauf 743 ms,
      danach 73-137 ms). Das Log nennt jetzt den Eltern-Kontext des Baums.
- [ ] **Ressourcen-Baum verifizieren** (System > Resources, ctlResourceManagement):
      Der optimierte Filterlauf gilt jetzt auch dort (Guard geaendert), die Seite
      rendert in dieser Installation per UIA-Test aber nicht (0 Edit-Felder) -
      Martin kann das manuell pruefen, die Logzeile nennt dann ctlResourceManagement.
- [x] Messaufbau fuer Performance-Vergleich: `scripts/measure-filter-comparison.ps1` faehrt den
      Filterlauf zweimal - einmal optimiert, einmal ueber den Originalpfad
      (Umgebungsvariable BP_PATCH_BASELINE=1). Ergebnis auf dieser Installation
      (7 Knoten, 3 Treffer): optimiert 376/109/107 ms, Originalpfad 490/57/123 ms.
      Bei so kleinen Baeumen liegt der Unterschied im Rauschen - der Effekt wird erst
      bei vielen Prozessen/Berechtigungen sichtbar (Zielsystem mit 200 Queues fehlt noch).
- [ ] Messaufbau auf dem Zielsystem wiederholen (viele Prozesse/Berechtigungen)
- [ ] Zielsystem(e) festlegen (BP-Version, Pfade, Benutzerrechte, Startweg)
- [x] Apply-/Restore-Skript fuer das Zielsystem (`BpTools.exe deploy --target <dir>`)
- [ ] Optional: Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway) als Alternative evaluieren
- [ ] Feature-Flags der zentralen Config einmal im echten Lauf durchspielen (Fix 04/05 aus -> Originalverhalten)
- [x] **Fix 08 umgesetzt**: Shift + Mausrad wechselt die Pages im Editor-Tabcontrol (`tcPages`),
      Strg + Mausrad zoomt unveraendert, Alt + Mausrad bewegt die Kamera horizontal.
      Hinweis: die Annahme "Zoom liegt auf Shift" war falsch - Original war Strg = Zoom,
      Shift = Kamera horizontal. Der Fix legt die Belegung neu fest.
      Hook `ShortcutHooks.EnableShiftWheelTabSwitch` (MessageFilter auf WM_MOUSEWHEEL),
      Plan `patches/single/fix-08-shift-wheel-tab-switch/patch.json`,
      Spec `specs/fix-08-shift-wheel-tab-switch.md`
- [ ] **GUI-Nachweis Fix 08**: im echten Editor Shift + Mausrad ueber der Page-Leiste ->
      die Page wechselt (Log: `Shortcut.Seitenwechsel per Shift+Mausrad -> Page n von m`)
- [x] **Projektuebersicht (README.md)**: alle Fixes, Bedienung, Ordnerstruktur, Werkzeuge,
      Nachweis-Logzeilen und offene Punkte in einer Datei. `specs/README.md` und
      `patches/README.md` sind jetzt Indizes mit Verweisen.
- [x] **Werkzeug-Umstellung auf `BpTools.exe`** (net48): Befehle `deploy`, `run`, `demo`,
      `uia-test`, `measure`. Die Skripte `run-fixes.ps1`, `run-demo.ps1`, `run-uia-test.ps1`,
      `measure-filter-comparison.ps1` und `deploy-target.ps1` sind nur noch Wrapper;
      `run-fix02.ps1` ist entfallen (ein Fix einzeln testen geht ueber die Feature-Flags in
      der zentralen Config, siehe README).
      `decompile.ps1` und `run-in-interactive-session.ps1` bleiben PowerShell
      (Toolchain bzw. Session-1-Infrastruktur). Der Build laeuft ueber die Solution
      `src/bp-fixes.slnx` mit den Build-Schritten in `src/Directory.Solution.targets`;
      `scripts/build.ps1` ist entfallen.
- [x] **CI/Release-Pipeline**: `.github/workflows/ci.yml` (Build + Logiktests bei Push/PR) und
      `.github/workflows/release.yml` (Tag `v*` -> ZIP `bp-fixes-<tag>.zip` als Release-Asset).
      Der Build laeuft ohne installiertes Blue Prism; die net48-Referenzassemblies kommen aus
      `Microsoft.NETFramework.ReferenceAssemblies.net48` (`src/Directory.Build.props`).
- [x] **Deployment korrigiert**: `bp-patch.config.json` wird jetzt mitkopiert - ohne sie sind
      die Feature-Flags auf dem Zielsystem nicht abschaltbar. `deploy` bricht mit Exit-Code 3 ab,
      wenn die Config fehlt. `run` faellt auf das `patch.json` neben dem Launcher zurueck,
      wenn kein `patches/`-Ordner existiert (Zielsystem).
      Verifiziert: Deployment in einen leeren Zielordner, dort `run --prepare-only` ->
      Shadow gebaut, `PRUEFUNG OK` fuer alle drei gepatchten Assemblies, Exit-Code 0.
- [x] **Nur noch ein Patch-Plan (combined)**: Die Einzelplaene liegen als Referenz unter
      `patches/single/`; `BpTools.exe run` nutzt immer `combined`, `--plan` gibt es nicht mehr
      (wird mit einem Hinweis ignoriert). Der Nachweis-Harness hat den eigenen Befehl
      `BpTools.exe demo`. Welche Fixes greifen, entscheidet die zentrale Config ueber die
      Feature-Flags - sie wirken schon beim Patchen (mit Fix-02-Config: 6 statt 22 Regeln).
      `BP_PATCH_CONFIG` hat jetzt auch im Launcher Vorrang vor der Config neben dem Launcher.
- [x] **Demo-Modus verifiziert**: `BpTools.exe demo` -> `DEMO | IsUnicode=False |
      GEPATCHT | loc=...shadow...Internationalisation.dll`.
- [x] **`BpTools.exe measure` verifiziert** (29.12.2026, 19:02-19:21, interaktive Sitzung):
      zwei komplette Laeufe (optimiert / Baseline ueber den Originalpfad). Filterlauf `system`,
      3 Treffer / 7 Knoten:
      - optimiert (Fix 01): 396 ms (erster Lauf inkl. Aufbau), 60 ms, 66 ms -> Median 66 ms
      - Baseline (Originalpfad): 616 ms, 57 ms, 53 ms -> Median 57 ms
      Der Baseline-Pfad ist im Log nachweisbar: `StudioFilterPerf.Baseline (Originalpfad) ...
      'system' Knoten=7 Dauer=53 ms`.
      Wie erwartet bei 7 Knoten kein messbarer Unterschied - der Effekt wird erst bei vielen
      Prozessen/Berechtigungen sichtbar (Zielsystem mit 200 Queues fehlt noch).
      Bug dabei gefunden und behoben: die Auswertung in `BpTools measure` zaehlte auch die
      `ControlRoomPerf`-Zeilen - jetzt werden nur `StudioFilterPerf`-Zeilen ausgewertet.
- [x] **GUI-Test ueber `BpTools.exe uia-test` verifiziert** (29.12.2026, 18:52-19:01, interaktive Sitzung):
      Anmeldung, Studio-Tab, Filterlauf, Control Room und System-Tab liefen durch,
      `ERGEBNIS: OK - der Filterwert hat den Tabwechsel ueberlebt`, Exit-Code 0.
      Logzeilen heute: `MainWindowTitle ... (patched)`, `StudioFilter.Filtertext gemerkt: system` /
      `StudioFilter.Filter wiederhergestellt: system`, `StudioFilterPerf ... Treffer=3 Knoten=7
      Dauer=393/69/87 ms`, `ControlRoomPerf.ControlRoom geladen: Dauer=1111 ms Knoten=14`.
      Unveraendert offen: der Editor laesst sich in dieser Installation nicht per Automatik oeffnen
      (12 Kandidaten, `Kontextmenues gefunden: 0`) - Fix 04/05 und Fix 08 bleiben manuell zu pruefen.
