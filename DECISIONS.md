# DECISIONS

## 2026-12-22 - Lokales Git-Repo ohne GitHub-Remote
Martin: 'Git repo vorerst nur lokal.' -> `git init` ohne Remote, Standard-Branch `main`.
Veroeffentlichung/Remote nur auf explizite Freigabe.

## 2026-12-22 - Projektname bp-fixes
Topic 'BP Fixes' -> bereinigter Projektordner `projects/bp-fixes/` (Workspace-Regel).

## 2026-12-23 - Eigenstaendigkeit
Martin: Projekt bleibt eigenstaendig; andere BP-Projekte (bp-analyzer, bp-generator, bp-git,
bp-log-viewer-cli) nur lesend als Referenz, kein Schreiben.

## 2026-12-23 - Patch-Mechanismus: Shadow-Anwendungsbasis + eigener Launcher
Vorgabe: keine DLL im Anwendungsverzeichnis des Zielsystems; decompilieren, externes Plugin
zur Laufzeit. Bewertete und verworfene Alternativen: `codeBase`/bindingRedirect (bei nicht
stark benannten Assemblies wirkungslos), vorab geladene Assembly (wird nicht wiederverwendet),
AppDomain-Resolver allein (Probing gewinnt). Gewaehlt: Shadow-Basis mit Junctions/Hardlinks
+ gepatchten DLLs unter Originalnamen, gestartet ueber eigenen Launcher.

## 2026-12-23 - Demo-Patch als Nachweis
Ziel: `Internationalisation.Locales.IsUnicode(string)` -> Hook im externen Plugin.
Ungepatcht `True`, gepatcht `False`; geladene Datei aus `shadow\\`, nicht aus Program Files.
## 2026-12-23 - Fix 02: Filterwert nur im Arbeitsspeicher
Martin: 'Der filter wert muss nur in memory gespeichert werden' -> Variante D (statisches Feld in der
externen Runtime-Assembly), keine UserConfig, keine DB, keine Registry. Der Wert ueberlebt damit
den Tab-Wechsel (die Studio-View wird neu erzeugt), aber keinen BP-Neustart.

## 2026-12-23 - Fix 02: Restore-Hook an ctlDevelopView.OnLoad
Beim Wechsel in den Studio-Tab erzeugt `frmApplication.ShowPage` eine neue `ctlDevelopView`-Instanz.
Der Restore-Hook sitzt deshalb am Ende von `OnLoad` (dort werden die Baeume per `qa`/`qb` aufgebaut)
und setzt den Text im neu erzeugten `FilterTextBox`; das erneute Filter-Ereignis wird unterdrueckt,
damit der Filter nicht doppelt angewandt wird.

## 2026-12-23 - Patch-Engine: Aktion 'injectHook'
Statt Methodenruempfe zu ersetzen (replaceBody) wird der bestehende Code erhalten und ein Aufruf
einer statischen Hook-Methode eingefuegt (Position start/end, Argument none/this/param1/param2).
Damit bleiben die BP-Originalmethoden semantisch unveraendert - der Eingriff ist minimal.

## 2026-12-23 - Fix 02: Restore-Hook per 'aftercall' statt ans Methodenende
Befund aus dem Laufzeit-Rauchtest: eine Injektion vor dem letzten `ret` einer Methode mit
try/finally erzeugt ungueltiges IL (InvalidProgramException beim JIT-Compile). Loesung:
Position `aftercall` einfuehren (Injektion mitten in der Methode, direkt nach einem Aufruf)
und Position `end` bei finally-/Fault-Handlern ablehnen. Restore-Hook sitzt damit direkt nach
dem Aufruf von `qb` in `ctlDevelopView.OnLoad` - dort sind Prozess- und Objektbaum fertig.

## 2026-12-23 - Fix 01 Stufe 1: Filterlauf ersetzen statt Einzelpatchen
Stufe 1 (A + C + D + E) wird nicht als Serie von Kleinstpatchen umgesetzt, sondern der
komplette Filterlauf in `GroupTreeControl.aps` wird durch einen Hook ersetzt. Grund: A (Debounce)
und E (Cache) liegen in dieser Methode, C (Expand) und D (Match) in `FilterableTreeView`.
Ein gemeinsamer Hook kann alle vier Massnahmen konsistent ausfuehren und den Filterzustand
(FilterState, `IsFiltered`) mitpflegen. Die Snapshot-/Klon-Logik von `FilterableTreeView`
wird bewusst weiterverwendet, damit `ClearFilter` den Originalbaum wiederherstellt;
ein Klon-Verzicht (Massnahme B) bleibt Stufe 2.
Folge: die Engine brauchte `replaceBodyWithThis` (Hook bekommt `this`), und die
Parameterbehandlung musste korrigiert werden - dnlib fuehrt den `this`-Parameter bei
Instanzmethoden in der Parameterliste mit.

## 2026-12-23 - Launcher: STA-Modus ist zwingend fuer Blue Prism
Befund aus dem ersten GUI-Test: der Login funktionierte nicht, das Einfuegen des Passworts
warf `ThreadStateException` ("STA-Modus erforderlich") aus `Clipboard.GetDataObject()`.
Ursache: der Launcher startet Blue Prism per `AppDomain.ExecuteAssembly`. Die AppDomain
**erbt den Apartment-Modus des erzeugenden Threads** - der Launcher lief ohne
`[STAThread]` also in MTA, und damit lief auch die BP-Oberflaeche in MTA.
Nachweis (`BpPatch.Test --apartment`): AppDomain aus MTA-Thread -> Thread der AppDomain = MTA;
aus STA-Thread -> STA. Im MTA-Fall liefert die Zwischenablage zudem keine Daten.
Fix: `[STAThread]` auf dem Einstiegspunkt des Launchers. Der Bootstrapper protokolliert den
Apartment-Modus beim Start, damit der Zustand im Log nachweisbar ist.
Merksatz: jede AppDomain, die eine WinForms-/OLE-Anwendung startet, muss aus einem
STA-Thread erzeugt werden - sonst funktionieren Zwischenablage und Drag-and-drop nicht.

## 2026-12-23 - Fix 02: Filterwert bereits beim Tippen merken, Logpfad vereinheitlichen
- Das Blue-Prism-Filterereignis feuert erst ~1 s nach der letzten Eingabe (Timer im
  FilterTextBox). Ein Tabwechsel in diesem Fenster verliert den Wert - deshalb merkt ein
  neuer Hook in FilterTextBox.OnTextChanged den Text sofort. Scope ueber den Elternpfad
  (GroupTreeControl), damit andere Blue-Prism-Filterfelder nicht mitgemerkt werden.
- Der Launcher setzt BP_PATCH_LOG, damit Hooks und Launcher in dieselbe Logdatei schreiben.
  Vorher lagen die Hook-Logs im Shadow-Verzeichnis - ohne Logzeile war nicht erkennbar,
  ob ein Hook gelaufen ist.
- Neue Integrationstests TC-1..TC-3 mit echten Blue-Prism-Typen (gepatchte AutomateUI.dll +
  echte AutomateControls.dll) statt nur nachgebauten Typen.

## 2026-12-24 - Loader: die gepatchte Assembly muss den Shadow-Eintrag physisch ersetzen
Befund: der Fenstertitel zeigte zwar den Patch-Marker, aber im Log gab es keine einzige
StudioFilter.*-Zeile. Ursache: die Shadow-Anwendungsbasis enthaelt die Blue-Prism-DLLs als
Hardlink auf die Originaldatei. ShadowBuilder hat vorhandene Eintraege uebersprungen
("Datei existiert, ueberspringen") - dadurch lag im Shadow das Original, und das Probing
der AppDomain lud die ungepatchte Fassung.
Fix: ShadowBuilder entfernt vorhandene Eintraege vor dem Kopieren (Hardlink loeschen,
Originaldatei unveraendert) und legt die gepatchte Fassung neu an. Verifikation im Log:
"[BP-PATCH] PRUEFUNG OK: AutomateUI.dll im Shadow entspricht der gepatchten Fassung".

## 2026-12-24 - Loader: die Runtime-Assembly muss im Load-Kontext vorliegen
Nach dem Shadow-Fix schlug der Hook-Aufruf mit "Der Typ BpPatch.Runtime.Plugin.MainWindowTitle
... konnte nicht geladen werden" fehl. Grund: die ueber einen AssemblyResolve-Handler geladene
BpPatch.Runtime liegt im LoadFrom-Kontext; die gepatchte AutomateUI.dll (Load-Kontext) bindet
den Hook-Typen aber ueber die eigene Assembly-Referenz und sucht ihn im Load-Kontext.
Fix: PatchResolver laedt BpPatch.Runtime per Assembly.Load(byte[]) in den Load-Kontext;
zusaetzlich wird die DLL in die Shadow-Anwendungsbasis kopiert.

## 2026-12-24 - Lade-Nachweis ueber den Fenstertitel
Der Hook MainWindowTitle.MarkLoaded (Regeln auf AutomateUI.frmApplication.bxr und ShowPage,
Position start, Argument this) haengt den Marker [BP-Patch: Fix01/02/03] an den Fenstertitel.
Das ist der Nachweis, dass die gepatchte Fassung laeuft - im Log waere ein Hook sonst nicht
von einem Originalstart zu unterscheiden.

## 2026-12-24 - UIA-Test: Blue Prisms Passwortfeld braucht echte Tastatureingabe
Der Login liest ctlAutomateInputSecurePassword.SecurePassword - nicht den sichtbaren Text.
SecurePasswordTextBox fuellt diesen Wert nur ueber IsInputChar (echte Tastatureingabe) oder
ProcessPasteClipboard/ProcessSetText (WM_PASTE/WM_SETTEXT). Nachgemessen:
- WM_CHAR per PostMessage umgeht die WinForms-Verarbeitung -> Feld bleibt leer.
- WM_SETTEXT/ValuePattern fuellt nur den maskierten Text, nicht das SecurePassword.
- Funktionierender Weg: Feld per Mausklick fokussieren (setzt Fokus und Vordergrund) und
  danach per SendInput mit KEYEVENTF_UNICODE wirklich tippen.
Zusaetzlich: Benutzername und Passwort werden ueber die AutomationId (txtUsername/txtPassword)
adressiert - die heuristische Edit-Suche lieferte zusaetzlich das Verbindungs-ComboBox.
Merksatz: bei BP-Feldern immer AutomationId nutzen, nie Name.

## 2026-12-24 - Passwort und Benutzername verifiziert
Der Benutzername admin und das Passwort wurden gegen die LocalDB geprueft:
(localdb)\BluePrismLocalDB, Datenbank BluePrism, Tabelle BPAUser (username=admin) und
BPAPassword (Salt + PBKDF2-Hash, 64000 Iterationen, Ableitung nach
BluePrism.Common.Security.PBKDF2PasswordHasher). Der Hash stimmt mit dem Passwort aus der
Desktop-Datei ueberein. Die Anmeldefehler waren reine Bedienfehler des Testprogramms.

## 2026-12-24 - Fix 03: Messpunkte an den Aufrufer haengen, nicht ans Methodenende
Die Queue-Baum-Messung lag an Position `end` von `hx()` - diese Stelle wird im Normalfall
nicht erreicht, die Messung blieb aus (im Log stand nur `ControlRoom geladen: Dauer=0 ms`).
Regel: eine Position `end` immer gegen den tatsaechlichen Codepfad pruefen. Robuster ist der
Aufrufer als Messpunkt: `hz()` ruft `hx()` - mit `aftercall hx` sitzt der Ende-Hook direkt
nach dem Aufruf und wird immer erreicht. Zusaetzlich fehlte der Start-Hook des Tab-Aufbaus.
Messwerte (09:03): Control Room gesamt 1097 ms, davon Queue-Baum 24 ms.

## 2026-12-24 - Fix 01 gilt jetzt fuer alle GroupTreeControls (Ressourcen, Warteschlangen)
Martins Beobachtung: im Control Room sind nicht die Queues das Problem, sondern die
Ressourcen und der Ressourcen-Baum auf der rechten Seite.
Befund im Code: die Belege zeigen, dass rechts im Control Room die ctlResourceView
haengt (Spalten Version/State/Session Info/Members/Connection/Resource Type). Der
Ressourcen-Baum selbst ist ein GroupTreeControl in ctlResourceManagement
(Seite System > Resources) - und der war bisher vom optimierten Filterlauf ausgenommen:
der Guard IsStudioTree schickte alle anderen GroupTreeControls in den
Originalfilterlauf (ExpandAll, Cache-Invalidierung pro Tastendruck, Match auf
TreeNode.Text mit CurrentCultureIgnoreCase).
Der Patch ersetzt GroupTreeControl.aps aber typweit - der Guard entschied nur,
welcher Algorithmus lief. Deshalb reicht eine Aenderung des Guards:
- alle GroupTreeControls bekommen jetzt den optimierten Lauf,
- der Debounce (300 ms) bleibt auf den Studio-Baum beschraenkt (dort war das
  Flackern der rechten Leiste die Ursache),
- die uebrigen Baeume werden synchron gefiltert (kein Verzoegern).
Das Log nennt jetzt den Eltern-Kontext des Baums, damit sich die Laufzeit je Baum
zuordnen laesst.
Merksatz: ein typweiter Patch (hier aps) wirkt auf alle Instanzen - der Guard im
Hook entscheidet nur ueber das Verhalten, nicht ueber die Patch-Wirkung.

## 2026-12-24 - Fenstertitel ohne Patch-Marker
Martin wollte den Marker `[BP-Patch: Fix01/02/03]` aus dem Fenstertitel entfernt.
Entscheidung: der Lade-Nachweis bleibt, aber diskreter - der Titel endet jetzt nur noch
auf ` (patched)`. Das Suffix setzt dieselbe Hook-Stelle (`MainWindowTitle.MarkLoaded` auf
`frmApplication.bxr` und `ShowPage`) und erscheint daher weiterhin nur, wenn die
gepatchte AutomateUI.dll und die Runtime-Assembly geladen sind.
Umsetzung: der Titel wird als `Basis + Suffix` gesetzt. Der fruehere Marker wird nicht mehr
gesondert behandelt (auf Martins Wunsch - eine Bereinigung alter Titel ist nicht noetig).
Der UIA-Test prueft jetzt auf `(patched)` statt auf `[BP-Patch`.

## 2026-12-24 - Vergleichsmessung optimierter Filterlauf vs. Originalpfad
Um einen echten Vorher/Nachher-Vergleich zu bekommen, ohne eine zweite Installation
oder ein ungepatchtes Blue Prism bereitzustellen, gibt es zwei Wege: entweder ein
zweites Blue Prism ohne Patch - oder derselbe Baum, aber der Originalpfad im Hook.
Gewaehlt: der Originalpfad im Hook, gesteuert ueber die Umgebungsvariable
BP_PATCH_BASELINE=1. Damit laeuft in einem Blue-Prism-Prozess wahlweise
- der optimierte Lauf (Fix 01) oder
- der Originalpfad von `GroupTreeControl.aps` (ClearGroupCache -> ClearFilter ->
  FilterByNode mit CurrentCultureIgnoreCase auf TreeNode.Text; FilterByNode macht
  intern Snapshot/Klon und ExpandAll()).
Der Originalpfad wurde aus dem dekompilierten Quelltext und dem IL nachgebaut,
nicht geraten.
Skript: `scripts/measure-filter-comparison.ps1` (fuehrt beide Laeufe nacheinander aus,
schreibt `measure-optimiert.log` und `measure-baseline.log` und wertet die Dauern aus).
Ergebnis auf dieser Installation (Filter 'system', 3 Treffer, 7 Knoten):
- optimiert : 376 ms (1. Lauf), 109 ms, 107 ms
- Original  : 490 ms (1. Lauf),  57 ms, 123 ms
Bei nur 7 Knoten liegt der Unterschied im Rauschen - beide Pfade sind hier schnell.
Der Vorteil des Fixes (kein ExpandAll, kein Cache-Reset pro Tastendruck, Match auf
dem Daten-Namen mit OrdinalIgnoreCase) skaliert mit der Baumgroesse. Fuer den
belastbaren Nachweis braucht es die Zielinstallation mit vielen Prozessen und
Berechtigungen.
Merksatz: fuer einen Vergleich braucht man nicht zwingend einen ungepatchten
Stand - es reicht, den Originalpfad im gepatchten Build reproduzierbar zu machen.

## 2026-12-25 - Analyse: Toolbar-Anordnung im Editor (Fix 04)
Martins Beobachtung: im Editorfenster liegen mehrere Toolbars ueber mehrere Zeilen verteilt,
die Anordnung sollte persistiert werden, ist aber oft voellig durcheinander oder ausgeblendet.
Analyse (Details in `specs/fix-04-editor-toolbar-layout.md`):
- Der Editor ist ein eigenes MDI-Fenster `frmProcess` in `AutomateUI.dll`, nicht das
  Studio-Hauptfenster. Die Toolbars liegen in einem `ToolStripContainer`.
- **Initialanordnung:** Der Designer setzt `toolstripStandard` (4,44), `toolstripFont` (364,44),
  `toolstripDebug` (4,74), `toolstripSearch` (533,74) in das Top-Panel, `toolstripTools` links.
  `EnforceToolbarOrder()` (Konstruktor) ueberschreibt nur die X-Werte: Standard und Font in
  Zeile 1, Debug und Search in Zeile 2, jeweils linksbuendig. Zwei Zeilen sind also beabsichtigt.
- **Persistenz existiert:** Tabelle `BPAToolPosition` (UserID, Name, Position/Dock, X, Y,
  Mode 'p'/'o' fuer Prozess-/Objekt-Studio, Visible). Lesen ueber
  `clsServer.GetToolStripPositions`, Schreiben ueber `SetToolStripPositions`.
- **Aber per Default AUS:** Die Prefs `studio.tools.save-positions` (Default **false**) und
  `studio.tools.lock-positions` (Default **true**) fehlen in `BPAPref`, also greifen die Defaults.
  Folge: Positionen werden weder gespeichert noch wiederhergestellt, und die Toolbars sind
  gleichzeitig gegen Verschieben gesperrt. Datenbankbefund bestaetigt das: `BPAToolPosition`
  ist leer.
- **Befunde:** (B1) `visible` wird dauerhaft gespeichert -> einmal ausgewaehlte Toolbar bleibt
  weg; (B2) `GetToolStripPanelFromDock` kann null liefern -> `NullReferenceException` im Restore,
  die Toolbars bleiben dann aus den Panels entfernt; (B3) nicht gespeicherte Toolbars landen
  immer im Top-Panel; (B4) `ToolstripComparer` sortiert nach aktueller statt gespeicherter
  Position; (B5) gespeicherte X/Y sind fensterabhaengige Pixelkoordinaten; (B6) der
  `Visible`-Setter in `clsUIElementPosition` setzt immer true (latent).
Entscheidung: erst analysieren, Vorschlaege F1-F7 in der Spec dokumentieren; Bauen erst nach
Abstimmung mit Martin.
Merksatz: Blue Prism persistiert UI-Layout in der Datenbank, aber die Steuer-Prefs sind
per Default so gesetzt, dass die Persistenz praktisch nie greift - 'es gibt eine
Persistenzschicht' und 'die Persistenz wirkt' sind zwei verschiedene Fragen.

## 2026-12-25 - Fix 04, zweite Analyse-Runde: die Toolbars sind absichtlich mehrzeilig
Die vollstaendige Auswertung der Designer-Resources (`AutomateUI.frmProcess.resx`,
BinaryFormatter-Deserialisierung) hat die Ausgangslage geklaert:
- Ein horizontales `ToolStripPanel` gruppiert seine Kinder nach Y-Koordinaten in Zeilen.
  Die Y-Werte 3 / 44 / 74 ergeben **drei Baender**: Menueleiste, Standard+Font, Debug+Search.
  "Mehrere Toolbars ueber mehrere Zeilen verteilt" ist also der Normalfall und **kein Bug**.
- `toolstripDebug` (648 px) + `toolstripSearch` (427 px) = 1075 px, das Top-Panel ist nur
  ca. 764 px breit -> Zeile 3 muss umbrechen. Das erklaert die praktisch aufgeplatzten Zeilen.
- `mToolStrips` enthaelt nur **vier** Toolbars (Standard, Font, Debug, Search). Die linke
  Toolbox `toolstripTools` wird weder gespeichert noch wiederhergestellt.
- Fuenfte Toolbar-Region: `SkillsToolbarPanel` (WPF, Dock=Right im ContentPanel). Ihre
  Sichtbarkeit folgt `skillModel.HasSkills` - sie erscheint bzw. verschwindet je nach
  Prozess und ist nicht in `BPAToolPosition`.
Merksatz: "Mehrere Zeilen" ist hier by design. Der Fix muss die *Stabilitaet* der Anordnung
und die Sichtbarkeit angleichen - nicht die Zeilenanzahl reduzieren.

<!-- project: path:C:\Users\Admin\.openclaw\workspace\projects\bp-fixes -->

## 2026-12-25 - Zentrale Config mit Feature-Flags fuer alle Fixes
Martin: "In einer zentralen config sollen alle fixes mit feature flags aktivier/deaktivierbar sein" und
"Baue eine neue initialisierung sodass ich in einer config datei (neben dem Script?) neue default werte
hinterlegen kann." -> Eine Datei `bp-patch.config.json` neben dem Launcher (`artifacts/patchdir`, Vorlage im Repo unter
`config/`). Das Feature-Flag wirkt auf zwei Ebenen: (1) Patch-Zeit filtert `PatchPlanLoader.Load` die Regeln mit
abgeschaltetem Flag - die Regel wird gar nicht angewendet, es bleibt der Originalcode der Installation;
(2) Laufzeit pruefen die Hooks dasselbe Flag. Damit ist "Fix aus" wirklich "Originalzustand".
Die Datei wird zusaetzlich in die Shadow-Basis kopiert und per Umgebungsvariable `BP_PATCH_CONFIG` gereicht,
damit Launcher und Hooks dieselbe Datei lesen. Der Build ueberschreibt eine vorhandene Datei nicht -
eigene Werte bleiben erhalten.

## 2026-12-25 - Fix 04: Eingriff in frmProcess.OnShown statt in die Toolbar-Persistenz
Die Anordnung der Toolbars wird bei jedem Oeffnen des Editors neu gesetzt (Hook nach
`UpdateToolStripPositioning()`). Begruendung: die Blue-Prism-Persistenz (`BPAToolPosition`) ist per Default
aus, speichert fensterabhaengige Pixelkoordinaten und ueberschreibt die Skills-Leiste beim naechsten
Oeffnen ohnehin. Die neue Initialisierung ist deshalb bewusst sessionweise und schlaegt gespeicherte
Positionen.

## 2026-12-29 - Fix 08: Mausradbelegung - Shift wechselt Pages, Strg zoomt unveraendert
Annahme "Strg + Mausrad ist unbelegt" war nicht korrekt: im Editor belegt Strg den Zoom,
Shift die Kamera horizontal. Der Wunsch "Zoom unveraendert" fuehrt deshalb zur Umkehrung:
**Strg + Mausrad bleibt der Zoom** (Originalpfad `ctlProcessViewer.OnMouseWheel` wird nicht
angefasst), **Shift + Mausrad wechselt die Pages** im Tabcontrol des Editors bzw. die Tabs
im Hauptfenster, Alt + Mausrad bewegt die Kamera horizontal.
Umsetzung ueber einen MessageFilter (WM_MOUSEWHEEL) statt ueber einen Eingriff in
`ctlProcessViewer.OnMouseWheel`: bei Strg liefert der Filter `false` zurueck, damit der
Original-Zoom unveraendert laeuft; geschluckt werden nur Shift und Alt. Der Seitenwechsel
laeuft ueber `SelectTabByGuid` + `SetActiveSubSheet`, damit die Original-Logik des Viewers
greift (aktive Seite setzen, Startparameter, Neuzeichnen).

## 2026-12-29 - Fix 07: Zoom global pro Prozess, XML unangetastet
Der Zoom liegt pro Seite im Prozess-XML. Gefordert wurde: (a) ein eingestellter Zoom gilt fuer
alle Seiten, (b) der im XML gespeicherte Zoom darf sich nicht aendern. Umgesetzt wird das ueber
das Modell (Zoom wird auf allen Subsheets gesetzt) plus einen XML-Schutz in
`BluePrismProcess.GetSubSheetXML` - der einzigen Stelle, die den Zoom schreibt. Da dort der
Originalwert kurzzeitig eingesetzt und danach der Sitzungs-Zoom wiederhergestellt wird, bleibt
das XML unveraendert - fuer Speichern, Autosave und Undo-Snapshots gleichermassen. Damit wird
AutomateProcessCore als dritte gepatchte Assembly noetig; der Shadow-Mechanismus und die
Binding-Redirects tragen das unveraendert (PRUEFUNG OK).

## 2026-12-29 - Ein einziger Patch-Plan: combined
Die Einzelplaene (fix-01 bis fix-08) sind technisch ueberfluessig: die Feature-Flags in der
zentralen Config wirken schon **beim Patchen** - eine Regel mit ausgeschaltetem Flag wird
gar nicht erst angewendet, die Stelle im Code bleibt unveraendert. Damit kann die
Fix-Auswahl vollstaendig ueber die eine Config-Datei gesteuert werden.
Entscheidung von Martin (29.12.2026): `combined` ist der einzige Plan, es gibt keinen
zusaetzlichen Parameter zur Plan-Auswahl. Die Einzelplaene liegen als Referenz und
Testvorlage unter `patches/single/`.
Der Nachweis-Harness ist kein Fix, sondern patcht eine andere Assembly - er bekommt deshalb
den eigenen Befehl `BpTools.exe demo` (vorher `--plan demo`).
Damit einzelne Fixes trotzdem isoliert startbar bleiben, bekommt `BP_PATCH_CONFIG` im
Launcher Vorrang vor der Config neben dem Launcher (nachgewiesen: 6 statt 22 angewendete
Regeln mit einer Config, in der nur `fix02StudioFilterMemory` aktiv ist).
Das Sonder-Skript dafuer (`run-fix02.ps1`) ist entfallen - es war nur Komfort. Die
Bedienung steht jetzt im README-Abschnitt "Einen Fix einzeln testen": Config-Datei neben dem
Launcher anpassen oder eine Kopie per `BP_PATCH_CONFIG` uebergeben.

## 2026-12-29 - Werkzeug-Umstellung: BpTools.exe statt PowerShell-Skripte
Die Bedien-Skripte (`run-fixes`, `run-demo`, `run-uia-test`,
`measure-filter-comparison`, `deploy-target`) wurden zu einem einzigen Werkzeug
`BpTools.exe` (net48, keine zusaetzliche Abhaengigkeit) zusammengefasst - mit den
Befehlen `deploy`, `run`, `uia-test` und `measure`. Grund: dieselbe Logik lag
mehrfach in PowerShell, Fehler wurden beim Weiterreichen des Exit-Codes leicht
verschluckt, und die Ausgabe des Launchers ging durch `NativeConsole.AttachConsole`
verloren. Die Skripte bleiben als Kompatibilitaets-Wrapper erhalten, damit alte
Anleitungen und gewohnte Aufrufe weiter funktionieren.

Bewusst **PowerShell geblieben** sind: `decompile.ps1` (ILSpy-CLI) und
`run-in-interactive-session.ps1` (geplante Aufgabe in Session 1 - Agent-Infrastruktur,
nicht Projektaufgabe).

Der Build laeuft ueber die **Solution** `src/bp-fixes.slnx` (VS2026 / .NET SDK 10+).

## 2026-12-30 - Release-Pipeline: Build bei Tag, Ergebnis als ZIP
`ci.yml` baut bei jedem Push/PR, `release.yml` bei einem Tag `v*` (und beim veroeffentlichten
Release). Das Ergebnis ist das ZIP `bp-fixes-<tag>.zip` mit dem Deployment-Ordner - die 9
Dateien fuer ein Zielsystem plus das Startskript. Bewusst **nicht** im ZIP: die Blue-Prism-
Original-DLLs und die Shadow-Anwendungsbasis. Die Originalinstallation wird zur Laufzeit
vom Launcher aufgebaut, sie gehoert nicht in ein Artefakt.

Die net48-Projekte brauchen auf einem Build-Runner die Referenzassemblies des .NET Framework
4.8. Sie kommen aus `Microsoft.NETFramework.ReferenceAssemblies.net48`
(`src/Directory.Build.props`, `PrivateAssets=All`) - damit ist der Build unabhaengig vom
installierten Developer-Pack. Die Logiktests (`BpPatch.Test.exe`) laufen ohne Blue Prism;
GUI-Tests (`uia-test`) brauchen die Installation und laufen deshalb nicht in der CI.
Die Build-Schritte liegen in `src/Directory.Solution.targets` - MSBuild bindet die Datei
automatisch ein, wenn die Solution gebaut wird. Damit liefern `dotnet build`, der
Build-Befehl in Visual Studio 2026 und die Kommandozeile dasselbe Ergebnis, ohne ein
zusaetzliches PowerShell-Skript. `scripts/build.ps1` ist entfallen.

## 2026-12-29 - Deployment: die zentrale Config ist Pflichtbestandteil
`deploy-target.ps1` hat `bp-patch.config.json` nicht mitkopiert. Damit waren die
Feature-Flags auf dem Zielsystem nicht abschaltbar - die Deploy-Dateiiste ist jetzt
fest im Code definiert, die Config wird immer kopiert, und `deploy` bricht mit
Exit-Code 3 ab, wenn sie fehlt. Zusaetzlich faellt `run` auf das `patch.json`
neben dem Launcher zurueck, wenn kein `patches/`-Ordner existiert: auf dem
Zielsystem gibt es den nicht, dort liegt der aktive Plan flach neben dem Launcher.

## 2026-12-30 - Auch die "Mark of the Web" blockiert das Laden der Runtime
Der Netzlaufwerk-Fix allein hat auf dem Zielsystem nicht gereicht: die Runtime
wurde zwar lokal kopiert, .NET verweigerte das Laden trotzdem mit
"Es wurde versucht, eine Assembly von einer Netzwerkadresse zu laden". Ursache ist
nicht der Pfad, sondern der *alternale Datenstrom* `Zone.Identifier` (Mark of the
Web): die Dateien stammen aus dem Release-ZIP, und `File.Copy` kopiert diesen
Datenstrom mit. .NET behandelt jede so markierte Datei als Remote-Quelle - auch
unter einem lokalen Pfad. Nachgewiesen in einem isolierten Test: dieselbe Datei
mit `Zone.Identifier` laesst sich per `Assembly.LoadFrom` nicht laden, ohne
den Datenstrom schon.
Der Launcher entfernt die Markierung jetzt an jeder kopierten Datei
(`PathUtil.Unblock`, `DeleteFile` auf den Stream `Zone.Identifier`) und haelt die
Runtime **immer** lokal ohne Markierung bereit - unabhaengig davon, ob das
Patch-Verzeichnis auf einem Netzlaufwerk liegt. Der Shadow bekommt dieselbe
Behandlung fuer die dort abgelegten Hilfsdateien.
Verifiziert mit einem Deployment, in dem jede Datei mit `Zone.Identifier`
markiert war: vorher `FileLoadException` (0x80131515) beim Laden des Bootstrappers,
danach `Bootstrapper geladen` und Start mit Titel-Suffix '(patched)'.

## 2026-12-30 - Netzlaufwerk: lokales Arbeitsverzeichnis statt Laden aus der Freigabe
Am Zielsystem liegt das Patch-Verzeichnis auf einem Netzlaufwerk. .NET Framework blockiert
das Laden von Assemblies aus Remote-Quellen - je nach Konstellation schon beim Probing
ueber das App-Basis-Verzeichnis (`Assembly ... wurde nicht gefunden`), spaeter bei
`Assembly.LoadFrom` (`Es wurde versucht, eine Assembly von einer Netzwerkadresse zu laden`).
Statt den Nutzer zu zwingen, das Deployment lokal zu kopieren, erkennt der Launcher das
Netzlaufwerk (`PathUtil.IsRemotePath`) und legt lokal unter
`%LOCALAPPDATA%\BpPatch\work-<BP-Version>` ein Arbeitsverzeichnis an: die Runtime und
`dnlib` werden dorthin kopiert, die Shadow-Anwendungsbasis und die gepatchten Assemblies
entstehen dort. Das Patch-Verzeichnis darf read-only sein; die Logs bleiben dort.
Zusaetzlich laedt ein `AssemblyResolve`-Handler im Launcher die eigene Runtime lokal nach,
weil der Launcher sonst nicht einmal starten kann, wenn er selbst auf der Freigabe liegt.

## 2026-12-30 - Versionspruefung: kein stiller Start ohne Fixes
Die Regeln des Patch-Plans nennen obfuskierte Methodennamen, die sich je Blue-Prism-Version
unterscheiden. Auf einer anderen Version (7.4.1 statt 7.5.1) trifft keine oder nur eine
Teilmenge der Regeln - Blue Prism wuerde zwar starten, aber ohne jeden Fix. Das ist der
schlimmste Fall, weil es wie ein Fehler im Patch aussieht. Deshalb:
1. Der Plan traegt `bpVersion`; der Launcher vergleicht sie mit der Version der
   Zielinstallation und warnt bei Abweichung.
2. Die Patch-Engine zaehlt je Regel, ob der Hook-Aufruf wirklich im erzeugten IL landet
   (nicht nach der Logzeile, sondern nach dem IL).
3. Greift keine einzige Regel, bricht der Start mit Exit-Code 4 und einer klaren Meldung ab.
   Abschaltbar ueber `startup.abortOnNoPatch = false`.
Fuer mehrere Versionen sieht die Regelformatierung `methodNames` (alternativen Methodennamen)
vor - der erste existierende Name gewinnt. Damit ist die Anpassung an 7.4.1 eine reine
Datenaenderung im Plan.

## 2026-12-28 - Fix 06: Eingriff in ctlProcessViewer.Startup statt in die Prozessdaten
Der Zoom liegt pro Seite im Prozess-XML (`subsheet/view/zoom`) und wird beim Laden wiederhergestellt.
Statt die Persistenz zu entfernen (das wuerde das Prozess-XML und damit die Freigabeversion
veraendern) wird der Zoom beim **Laden** ueberschrieben: Hook in `ctlProcessViewer.Startup`
direkt nach `UpdateSheetTabs` - also nach dem Laden, aber vor der ersten Zeichnung und vor
`ResetChanged()` (kein dirty-Flag). Betroffen sind Prozesse, Objekte und der Vergleichs-Dialog,
weil alle ueber `Startup` laufen. Der Zielwert steht in der zentralen Config
(`editorZoom.percent`), abgeschaltet ueber das Feature-Flag `fix06ResetZoomOnLoad`.
Die Kameraposition bleibt unangetastet (Weltkoordinate, wird ohnehin begrenzt) - optional
ueber `editorZoom.resetCamera`.

## 2026-12-25 - Fix 04: keine Erzwingung der linken Werkzeugpalette
Urspruenglich war `toolstripTools` (linke Werkzeugpalette) fest auf "immer sichtbar" gesetzt
(Herausnahme aus `mHiddenToolStrips`, Umhaengen in das `LeftToolStripPanel`). Auf Wunsch von Martin
wurde das am 25.12.2026 zurueckgenommen: die Palette wird nicht angefasst, ihre Sichtbarkeit
steuert Blue Prism selbst (je nach Modus `mHiddenToolStrips`, umschaltbar ueber "Tools > Tools").
Der Config-Schluessel `editorToolbars.toolsToolboxVisible` entfaellt entsprechend.

## 2026-12-25 - Fix 05: Eingriff in ctlDevelopView.pd, nicht in pa/pb
`pb()` wird nur aus `pc` (Speichern) und `pd` (Schliessen) gerufen. Weil nur der Schliess-Pfad
veraendert werden soll, wird der Rumpf von `pd` ersetzt statt `pb()` - der Speicher-Pfad bleibt
unveraendert. Ersetzt wird nur der Reload; die fachlich noetige Aktualisierung des Lock-Status des
Process-Knotens bleibt erhalten (per Reflection auf `gtGroups` -> `GetNodeFor` -> `Tag` -> `UpdateLockStatus()`).
