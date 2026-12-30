# BP Fixes - Blue Prism Patch-/Erweiterungsprojekt

## Ziel
Patches fuer Blue Prism Enterprise (BPE 7.5.1) bereitstellen bzw. Funktionalitaet erweitern.
Randbedingung von Martin (23.12.2026): Im Zielsystem darf **keine DLL im Anwendungsverzeichnis**
abgelegt werden. Vorgehen: dekompilieren, IL patchen, externes Plugin zur Laufzeit - ueber einen
eigenen Launcher bzw. eine Shadow-Anwendungsbasis.

## Umgebung (verifiziert)

- Blue Prism Enterprise **7.5.1.18099**, .NET Framework **4.8** (kein .NET Core)
- Installationspfad: `C:\Program Files\Blue Prism Limited\Blue Prism Automate`
- Server-Dienst: `Blue Prism Server` -> `BPServerService.exe` (Beobachtung: gestoppt)
- Konfiguration/Logs: `C:\ProgramData\Blue Prism Limited\Blue Prism\Logs`
- SQL Server vorhanden (Microsoft SQL Server)
- Admin-Zugang: Passwort in `context/credentials.md` (git-ignored)
- Toolchain: .NET SDK 8/9/10/11, ILSpy 11.3 (`dotnet tool install -g ilspycmd`), dnlib 3.6

## Aktueller Status
- Projektordner + lokales Git-Repo (ohne GitHub-Remote) eingerichtet
- Umgebungs-Inventar und Patch-Strategie dokumentiert (`specs/`)
- **Mechanismus implementiert und verifiziert**: Decompile -> IL-Patch (dnlib) -> Shadow-Anwendungsbasis -> eigener Launcher
- Nachweis: gepatchte BP-Assembly wird aus einem externen Ordner geladen, Hook laeuft, Originalinstallation unveraendert
- Echter BP-Start unter dem Launcher bestaetigt (BP-Log: `Process: BpLauncher`, V7.5.1.18099)
- **Analyse Fix 01** (Performance Studio-Treeview-Filterung) und **Fix 02** (Filterpersistenz) abgeschlossen:
  `specs/fix-01-studio-treeview-filter-performance.md`, `specs/fix-02-studio-tree-filter-persistenz.md`
- **Fix 02 umgesetzt (In-Memory)**: 3 IL-Hooks in `AutomateUI.dll` (Filter merken/leeren/wiederherstellen),
  Wert liegt ausschliesslich im Speicher der externen Runtime-Assembly.
  Plan: `patches/single/fix-02-studio-filter-memory/patch.json`, Spec: `specs/fix-02-studio-tree-filter-persistenz.md`
- **Fix 01 Stufe 1 umgesetzt**: der komplette Filterlauf in `GroupTreeControl.aps` wird durch den Hook
  `StudioFilterPerf` ersetzt (neue Engine-Aktion `replaceBodyWithThis`): Debounce 300 ms, gezieltes
  Expandieren der Trefferpfade, Match auf `TreeNode.Name` mit `OrdinalIgnoreCase` (Fallback auf den
  lokalisierten Anzeigamenamen), `ClearGroupCache` nur zu Beginn einer Filtersitzung.
  Plan: `patches/single/fix-01-studio-treeview-filter-performance/patch.json`, Spec: `specs/fix-01-...md`
- **Verifikation**: `BpPatch.Inspect` (statischer IL-Nachweis), `BpPatch.Test` (Logik-, Restore- und
  Laufzeit-Rauchtest inkl. JIT-Compile der gepatchten Methoden), `BpLauncher --prepare-only` (Patch ohne App-Start)
- **Fix 02 im echten Studio bestaetigt** (24.12.2026, UIA-Test): Filterwert "Rechnung" ueberlebt den
  Tabwechsel Studio -> Home -> Studio. Logzeilen `StudioFilter.Filtertext gemerkt` /
  `StudioFilter.Filter wiederhergestellt` / `StudioFilterPerf.Filter angewandt`.
- **Loader repariert**: ShadowBuilder ersetzt vorhandene Shadow-Eintraege (vorher lag dort das Original),
  `BpPatch.Runtime` wird im Load-Kontext geladen, `BpPatch.Runtime.dll` liegt zusaetzlich im Shadow.
- **Lade-Nachweis**: Fenstertitel endet auf ` (patched)`.
- **Automatisierter GUI-Test**: `src/BpPatch.UiaTest` + `scripts/run-uia-test.ps1` (Anmeldung, Studio-Tab,
  Filter setzen, Tabwechsel, Pruefung) - laeuft ueber `scripts/run-in-interactive-session.ps1`
  in der interaktiven Sitzung (der Gateway laeuft in Session 0 und sieht den Desktop nicht).
- **Fix 04 umgesetzt** (neue Initialisierung der Editor-Toolbars): Hook in `frmProcess.OnShown` nach
  `UpdateToolStripPositioning()` - `SkillsToolbarPanel` initial ausgeblendet,
  Positionen/Sichtbarkeit der oberen Toolbars aus der zentralen Config.
  Spec: `specs/fix-04-editor-toolbar-layout.md` (Abschnitt 9), Plan: `patches/single/fix-04-editor-toolbar-layout/patch.json`
- **Fix 05 umgesetzt** (Schliessen des Editors ohne Refresh des Studio-Tabs): Rumpf von
  `ctlDevelopView.pd` ersetzt - Lock-Status des Knotens wird weiterhin aktualisiert, der Reload entfaellt.
  Spec: `specs/fix-05-editor-close-studio-refresh.md`, Plan: `patches/single/fix-05-editor-close-studio-refresh/patch.json`
- **Zentrale Config mit Feature-Flags**: `bp-patch.config.json` neben dem Launcher (`artifacts/patchdir`,
  Vorlage `config/bp-patch.config.json`). Flags fuer Fix 01-05; abgeschaltete Fixes werden gar nicht erst gepatcht
  (Originalcode bleibt) und die Hooks pruefen das Flag zusaetzlich zur Laufzeit.
  Spec: `specs/central-config-feature-flags.md`
- **GUI-Nachweis Fix 04/05 steht aus**: der UI-Automat kann den Process Studio in dieser
  Installation nicht oeffnen (kein Kontextmenue, kein Editorfenster) - der Nachweis erfolgt manuell
  (Prozess doppelklicken, Editor schliessen, Studio-Tab beobachten). Der Test ist vorbereitet:
  `BpPatch.UiaTest.exe --editor-only` bzw. `scripts/run-uia-test.ps1 -EditorOnly`.
- **Fix 06**: Zoom-Reset beim Laden ohne XML-Aenderung (Hooks in `ctlProcessViewer.Startup` und
  `BluePrismProcess.GetSubSheetXML` in AutomateProcessCore, Feature `fix06ResetZoomOnLoad`, Config `editorZoom.percent`).
- **Fix 07**: ein Zoom gilt fuer alle Seiten (Hook in `ctlProcessViewer.DoZoom`, Feature `fix07GlobalZoom`).
- **Fix 08**: Shift + Mausrad wechselt die Pages im Editor-Tabcontrol (Hook `ShortcutHooks.EnableShiftWheelTabSwitch`
  in `frmApplication.OnShown`, MessageFilter auf WM_MOUSEWHEEL, Feature `fix08ShiftWheelTabSwitch`,
  Config `editorShortcuts`). Belegung: Strg = Zoom (unveraendert, Originalpfad), Shift = Seitenwechsel/Tabs,
  Alt = Kamera horizontal.
- **Fix 06/07 (Zoom)**: Startzoom 100 % auf allen Seiten ohne XML-Aenderung (Hook in
  `BluePrismProcess.GetSubSheetXML`), danach ein Zoom fuer alle Seiten (Hook in `ctlProcessViewer.DoZoom`).
- **Doku**: `README.md` ist die Projektuebersicht (Schnellstart, alle Fixes, Ordnerstruktur,
  Werkzeuge, Logzeilen, offene Punkte). `specs/README.md` und `patches/README.md` sind Indizes.
- **Hauptwerkzeug `BpTools.exe`** (net48, `src/BpTools`): ersetzt die PowerShell-Skripte
  `run-fixes.ps1`, `run-demo.ps1`, `run-uia-test.ps1`,
  `measure-filter-comparison.ps1` und `deploy-target.ps1` (die Skripte bleiben als
  Kompatibilitaets-Wrapper). Befehle: `deploy`, `run`, `demo`, `uia-test`, `measure`.
  `decompile.ps1` und `run-in-interactive-session.ps1` bleiben PowerShell. Der Build laeuft
  ueber die Solution `src/bp-fixes.slnx` (Build-Schritte in `src/Directory.Solution.targets`).
- **Deployment korrigiert**: `bp-patch.config.json` wird mitkopiert (ohne sie sind die
  Feature-Flags auf dem Zielsystem nicht abschaltbar). `deploy` bricht mit Exit-Code 3 ab,
  wenn die Config fehlt. `run` faellt auf das `patch.json` neben dem Launcher zurueck,
  wenn kein `patches/`-Ordner existiert (Zielsystem). `BP_PATCH_CONFIG` hat Vorrang vor der
  Config neben dem Launcher - damit laesst sich eine Flag-Kombination vorgeben, ohne die
  Datei im Deployment-Ordner zu ersetzen.
- Offen: belastbarer Fix-01-Messvergleich (Testfilter muss Knoten treffen), Fix 03 Messung,
  Zielsysteme, GUI-Nachweis fuer Fix 04/05 und Fix 08

## Git
- **Repo-Typ:** lokal ohne GitHub
- **Pfad:** `C:\Users\Admin\.openclaw\workspace\projects\bp-fixes`
- **Remote(s):** keiner (local-only)
- **Eingerichtet am:** 22.12.2026
- **.gitignore-Status:** vorhanden (ignoriert `artifacts/`, `src/decompiled/`, Secrets, Logs)
- **Standard-Branch:** `main`
- **Notizen:** Veroeffentlichung nur auf explizite Freigabe

## Projektdateien
- `AGENTS.md` - Uebersicht, Status, Git-Sektion
- `README.md` - Projektuebersicht: Schnellstart, alle Fixes, Ordnerstruktur, Werkzeuge, Logzeilen
- `DECISIONS.md` - Entscheidungen mit Begruendung
- `TODO.md` - offene und erledigte Punkte
- `specs/environment-inventory.md` - Ist-Zustand der BP-Installation
- `specs/patch-strategie.md` - Schichten der Erweiterung (JS/Skills, Plugins/Logging, IL)
- `specs/runtime-extension-mechanism.md` - **Kernspec**: Mechanismus, verworfene Alternativen, Nachweis, Deployment
- `specs/fix-01-studio-treeview-filter-performance.md` - Analyse: Ursachen + Massnahmenliste (Fix 01)
- `specs/fix-02-studio-tree-filter-persistenz.md` - Analyse: Persistenzoptionen + Fallstricke (Fix 02)
- `specs/fix-03-control-room-render-performance.md` - Control Room: Messpunkte, Stufe 1/2 (Fix 03)
- `specs/fix-04-editor-toolbar-layout.md` - Analyse (Abschnitte 1-8) + Umsetzung (Abschnitt 9) der Editor-Toolbars (Fix 04)
- `specs/fix-05-editor-close-studio-refresh.md` - Analyse und Umsetzung "Schliessen ohne Studio-Refresh" (Fix 05)
- `specs/central-config-feature-flags.md` - zentrale Config mit Feature-Flags fuer alle Fixes
- `specs/fix-08-shift-wheel-tab-switch.md` - Mausradbelegung: Shift wechselt die Pages (Fix 08)
- `config/bp-patch.config.json` - Vorlage der zentralen Config (wird beim Build nach `artifacts/patchdir` kopiert)
- `src/BpPatch.Runtime` - Patch-Engine, Resolver, Shadow-Bauer, Bootstrapper
- `src/BpLauncher` - Launcher (startet BP in AppDomain mit Shadow-Basis)
- `src/BpPatch.Demo` - Nachweis-Harness
- `src/BpPatch.Inspect` - statische Verifikation einer gepatchten Assembly (IL + Hook-Referenzen)
- `src/BpPatch.Test` - Logik-/Restore-Test und Laufzeit-Rauchtest der gepatchten Assembly
- `src/BpTools` - Hauptwerkzeug: deploy / run / demo / uia-test / measure
- `patches/combined` - **der einzige Patch-Plan** mit allen 22 Regeln (`BpTools.exe run`).
  Welche Fixes greifen, entscheidet die zentrale Config ueber die Feature-Flags - sie wirken
  schon beim Patchen (eine Regel mit ausgeschaltetem Flag wird nicht angewendet).
- `patches/single/fix-*` - Einzelplaene je Fix: nur noch Referenz/Testvorlage, kein Bedienweg
- `patches/demo-trace` - Demo-Plan (`patch.json`) + Beschreibung; wird ueber `BpTools.exe demo` gestartet
- `src/BpPatch.UiaTest` - automatisierter GUI-Test (Anmeldung, Studio-Tab, Filter/Tabwechsel)
- `src/bp-fixes.slnx` + `src/Directory.Solution.targets` - Solution und Build-Schritte
- `src/Directory.Build.props` - gemeinsame Projekteigenschaften (net48-Referenzassemblies fuer CI)
- `.github/workflows/ci.yml` - Build + Logiktests bei jedem Push/PR
- `.github/workflows/release.yml` - Release-ZIP bei Tag `v*` (Deployment-Ordner, keine BP-Originale)
- `scripts/decompile.ps1`, `scripts/run-demo.ps1`, `scripts/deploy-target.ps1`
- `scripts/run-uia-test.ps1`, `scripts/run-in-interactive-session.ps1` - GUI-Test in der interaktiven Sitzung
- `scripts/run-fixes.ps1` - Start des Studios mit allen Fixes (GUI-/Performance-Test durch Martin)
  (einen Fix einzeln zu testen geht ueber die Feature-Flags in der zentralen Config,
  siehe README-Abschnitt "Einen Fix einzeln testen")

## Konventionen
- Patch = Plan (`patch.json`) + Quellcode/IL-Transformation + Apply-/Restore-Pfad
- Original-Binaries werden nie ohne Backup und Restore-Moeglichkeit ueberschrieben
- Passwoerter/Kredits ausschliesslich in `context/` (git-ignored)
- Beleg je Patch: Was, wo, wie angewendet, wie verifiziert, wie zurueckgerollt
- Andere BP-Projekte im Workspace nur **lesend** als Referenz

## Offene Punkte
1. GUI-Test Fix 02 durch Martin (Filter bleibt beim Verlassen/Wiedereinsteigen in den Studio-Tab erhalten)
   und GUI-/Performance-Test Fix 01 (Tastendruckreaktion, Filterlauf-Dauer, Logzeilen `StudioFilterPerf.`) - beide ueber `scripts/run-fixes.ps1`
2. Messaufbau/Testdaten fuer die Performance-Vergleichsmessung (Prozess-/Rollenanzahl)
3. Zielsystem(e): Blue-Prism-Version, Installationspfad, Benutzerrechte, Startweg (Verknuepfung/Task)?
4. Soll Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway/Named Pipes) parallel evaluiert werden?