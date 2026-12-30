# BP Fixes

Patches und Funktionserweiterungen fuer **Blue Prism Enterprise 7.5.1** - ohne Eingriff in die
Installation. Es wird **keine DLL in das Anwendungsverzeichnis** (`Program Files`) gelegt:
Blue Prism startet ueber einen eigenen Launcher, der eine *Shadow-Anwendungsbasis* mit den
gepatchten Assemblies erzeugt.

Stand: 29.12.2026 | 8 Fixes | 22 Patchregeln | Blue Prism 7.5.1.18099, .NET Framework 4.8

---

## Schnellstart

```powershell
# 1. Bauen (Runtime, Tests, Launcher) und in artifacts\patchdir ablegen
dotnet build src\bp-fixes.slnx -c Release

# 2. Blue Prism gepatcht starten
artifacts\patchdir\BpLauncher.exe --bp-dir "C:\Program Files\Blue Prism Limited\Blue Prism Automate" `
                                    --patch-dir "<Projekt>\artifacts\patchdir" `
                                    --plan "<Projekt>\artifacts\patchdir\patch.json"
```

Blue Prism laeuft danach normal - der Fenstertitel endet auf ` (patched)`. Die Original-
installation bleibt unangetastet; Rueckbau = regulaere Verknuepfung starten.

### Build

Der Build laeuft ueber die Solution `src/bp-fixes.slnx`. Die Build-Schritte liegen in
`src/Directory.Solution.targets` und werden von MSBuild automatisch eingebunden, sobald
die Solution gebaut wird. Derselbe Aufruf funktioniert damit in Visual Studio 2026
(Build -> Solution bauen) und auf der Kommandozeile:

```powershell
dotnet build src\bp-fixes.slnx -c Release
```

Voraussetzungen: .NET SDK (ab 10.0, fuer `.slnx`) und das .NET-Framework-4.8-Developer-Pack
(die Projekte zielen auf `net48`). Ein installiertes Blue Prism wird fuer den Build **nicht**
benoetigt - das ist erst fuer `deploy`, `run`, `uia-test` und `measure` noetig.

### Release-Build (GitHub Actions)

Zwei Workflows liegen unter `.github/workflows/`:

| Workflow | Ausloeser | Ergebnis |
|----------|-----------|----------|
| `ci.yml` | jeder Push, jeder Pull Request | baut die Solution, fuehrt die Logiktests aus, prueft den Deployment-Ordner |
| `release.yml` | Tag `v*`, veroeffentlichtes Release, manueller Start | baut, erzeugt `bp-fixes-<tag>.zip` und haengt es an das GitHub-Release |

Ein Release entsteht damit mit einem Tag:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

Das ZIP enthaelt den Deployment-Ordner (die 9 Dateien fuer ein Zielsystem plus das
Startskript `Start-BluePrism-gepatcht.cmd`) - **keine Blue-Prism-Original-DLLs und kein
dekompilierter Originalcode**. Zusaetzlich liegt das ZIP als Workflow-Artifact 90 Tage
lang abrufbar.

Die Logiktests (`BpPatch.Test.exe`) laufen ohne Blue Prism-Installation - sie pruefen die
Filterlogik und den Restore. Die GUI-Tests (`uia-test`) brauchen dagegen eine installierte
Blue Prism und laufen deshalb nicht in der CI.

Nur patchen, ohne die Anwendung zu starten:

```powershell
artifacts\patchdir\BpLauncher.exe --bp-dir "C:\Program Files\Blue Prism Limited\Blue Prism Automate" `
                                    --patch-dir "artifacts\patchdir" --plan "artifacts\patchdir\patch.json" `
                                    --prepare-only
```

### Zentrale Konfiguration

`artifacts\patchdir\bp-patch.config.json` steuert alle Fixes ueber Feature-Flags und
Default-Werte. Ein abgeschaltetes Flag wirkt auf **zwei** Ebenen:

1. **Patch-Zeit** - die Regel wird gar nicht erst angewendet (der Originalcode bleibt).
2. **Laufzeit** - der Hook prueft das Flag zusaetzlich und verhaelt sich wie vorher.

Vorlage: `config/bp-patch.config.json` (wird beim Build nur kopiert, wenn noch keine Datei
existiert - eigene Werte bleiben erhalten).

Abschnitte der Config:

| Abschnitt | Schluessel | Standard |
|-----------|-----------|----------|
| `features` | `fix01…fix08` | alle `true` |
| `editorToolbars` | `skillsToolbarVisible`, `standardVisible`, `fontVisible`, `debugVisible`, `searchVisible`, `applyLayout`, `rows[]` | Skills-Leiste aus, uebrige an |
| `editorZoom` | `percent`, `resetCamera`, `applyToAllPages` | 100 / false / true |
| `editorShortcuts` | `shiftWheelSwitchesTabs`, `shiftWheelSwitchesEditorPages`, `altWheelCameraHorizontal` | alle `true` |
| `startup` | `abortOnNoPatch`, `expectedBpVersion` | `true` / leer (Plan-Version) |


### Netzlaufwerk, Mark of the Web und Blue-Prism-Version

**Netzlaufwerk und "Mark of the Web":** .NET Framework verweigert das Laden
einer Assembly, die als *Remote-Quelle* gilt. Das ist in zwei Faellen der Fall:

1. Das Patch-Verzeichnis liegt auf einem Netzlaufwerk (UNC oder gemapptes Laufwerk).
2. Die Dateien stammen aus einem ZIP und tragen die *Mark of the Web*
   (`Zone.Identifier`) - dieses Merkmal wandert beim Kopieren mit und bleibt auch
   an einer lokalen Kopie haften. Der Start bricht dann mit
   `Es wurde versucht, eine Assembly von einer Netzwerkadresse zu laden` ab.

Der Launcher behandelt beides: die Runtime wird **immer** lokal und ohne Markierung
nach `%LOCALAPPDATA%\BpPatch\work-<BP-Version>` kopiert, die Shadow-Anwendungsbasis
liegt bei einem Netzlaufwerk ebenfalls dort. Das Patch-Verzeichnis darf read-only
sein; die Logs bleiben dort.

**Versionspruefung:** Der Patch-Plan nennt in `bpVersion` die Blue-Prism-Version, gegen
die er gebaut wurde. Der Launcher liest die Version der Zielinstallation und warnt
deutlich, wenn sie abweicht (die obfuskierten Methodennamen unterscheiden sich je
Version). Passt **keine einzige** Regel, bricht der Start mit Exit-Code 4 ab, statt
Blue Prism ohne jeden Fix zu starten. Abschaltbar ueber
`startup.abortOnNoPatch = false` in der zentralen Config.

---

## Die Fixes

| # | Thema | Wirkung | Feature-Flag |
|---|-------|---------|--------------|
| 01 | Studio-Filterlauf | Der komplette Filterlauf in `GroupTreeControl.aps` wird durch einen Hook ersetzt: Debounce 300 ms, gezieltes Expandieren der Trefferpfade, Match auf `TreeNode.Name`. Statt Klon + `ExpandAll` + Cache-Invalidierung + Rechteabfragen je Knoten. | `fix01StudioFilterPerformance` |
| 02 | Filterwert merken | Der Filtertext des Studio-Baums bleibt beim Tabwechsel erhalten - **ausschliesslich im Arbeitsspeicher**, ohne Persistenz in UserConfig/DB/Registry. | `fix02StudioFilterMemory` |
| 03 | Control Room | Repaint-Bundelung um den Queue-Baumaufbau (ein Repaint statt 200) plus Mess-Hooks fuer OnLoad, Queue-Baum und RefreshView. | `fix03ControlRoomRenderPerformance` |
| 04 | Editor-Toolbars | Beim Oeffnen des Editors wird die Toolbar-Anordnung neu gesetzt: `SkillsToolbarPanel` initial ausgeblendet, Positionen und Sichtbarkeit aus der Config. Die linke Werkzeugpalette wird bewusst **nicht** angefasst. | `fix04EditorToolbarLayout` |
| 05 | Editor schliessen | Das Schliessen des Editorfensters loest keinen Reload des Studio-Tabs mehr aus (nur der Lock-Status des Knotens wird weiterhin aktualisiert). | `fix05NoStudioRefreshOnEditorClose` |
| 06 | Startzoom | Beim Laden eines Prozesses/Objekts wird der Zoom **aller Seiten** auf 100 % gesetzt - **ohne** das Prozess-XML zu aendern (der gespeicherte Zoom bleibt unangetastet). | `fix06ResetZoomOnLoad` |
| 07 | Globaler Zoom | Ein eingestellter Zoom gilt fuer **alle Seiten** des Prozesses, unabhaengig vom Bedienweg (ComboBox, Zoom-In/Out, dynamischer Zoom). | `fix07GlobalZoom` |
| 08 | Mausrad | **Shift** + Mausrad wechselt die Pages im Editor-Tabcontrol bzw. die Tabs im Hauptfenster. **Strg** + Mausrad zoomt unveraendert (Originalpfad), **Alt** + Mausrad bewegt die Kamera horizontal. | `fix08ShiftWheelTabSwitch` |

Details je Fix: `specs/fix-XX-*.md`. Patch-Plaene: `patches/single/fix-XX-*/patch.json`.

### Neue Mausrad-Belegung (Fix 08)

| Eingabe | Wirkung |
|---------|---------|
| Strg + Mausrad | Zoom - unveraendert, der Originalcode laeuft unangetastet |
| **Shift + Mausrad** | Seitenwechsel (Pages im Editor, Tabs im Hauptfenster) |
| Alt + Mausrad | Kamera horizontal |
| Mausrad | Kamera vertikal |

Umsetzung ueber einen `IMessageFilter` auf `WM_MOUSEWHEEL`: bei Strg liefert der Filter
`false` zurueck (damit der Original-Zoom greift), geschluckt werden nur Shift und Alt.

---

## Wie der Mechanismus funktioniert

```
dekompilieren (ILSpy)  ->  IL patchen (dnlib)  ->  Shadow-Anwendungsbasis  ->  eigener Launcher
   src/decompiled/          patches/*.json        artifacts/patchdir/shadow    artifacts/patchdir/BpLauncher.exe
```

1. **Dekompilieren** - `scripts/decompile.ps1` legt den ILSpy-Output nach `src/decompiled/`.
2. **Patchen** - die Regeln in `patch.json` beschreiben den Eingriff: Ziel-Assembly, Methode,
   Aktion und Hook. Die Aktionen sind `trace`, `replaceBody`, `replaceBodyWithThis` und
   `injectHook`; die Hooks liegen in der externen Runtime-Assembly `BpPatch.Runtime.dll`.
3. **Shadow** - der Launcher legt eine vollstaendige Kopie der Blue-Prism-Installation an und
   ersetzt dort die gepatchten Assemblies. Die Originale bleiben unangetastet.
4. **Start** - Blue Prism laeuft mit dieser Anwendungsbasis; die Runtime-Assembly wird im
   Load-Kontext nachgeladen und registriert die Hooks zur Laufzeit.

Drei Fallen, die den Mechanismus erst funktionsfaehig gemacht haben: der Shadow-Eintrag muss
**physisch** ersetzt werden (Hardlink loeschen, nicht nur ueberschreiben), die Runtime-Assembly
muss per `Assembly.Load(byte[])` im Load-Kontext liegen, und der Lade-Nachweis laeuft ueber
den Fenstertitel.

Ausfuehrlich: `specs/runtime-extension-mechanism.md`.

### Patch-Plan-Format

```json
{
  "rules": [
    {
      "targetAssembly": "AutomateUI",
      "typeName": "AutomateUI.frmApplication",
      "methodName": "OnShown",
      "action": "injectHook",
      "hookAssembly": "BpPatch.Runtime",
      "hookType": "BpPatch.Runtime.Plugin.ShortcutHooks",
      "hookMethod": "EnableShiftWheelTabSwitch",
      "hookArgument": "this",
      "hookPosition": "start",
      "feature": "fix08ShiftWheelTabSwitch"
    }
  ]
}
```

| Feld | Bedeutung |
|------|-----------|
| `targetAssembly` / `typeName` / `methodName` | Eingriffspunkt in Blue Prism |
| `action` | `trace` \| `replaceBody` \| `replaceBodyWithThis` \| `injectHook` |
| `hookType` / `hookMethod` | Ziel des Hooks (immer in der externen Runtime) |
| `hookArgument` | `none` \| `this` \| `param1` \| `param2` |
| `hookPosition` | `start` \| `end` \| `aftercall` |
| `hookAfterMethod` | Methode, deren Aufruf als Einfuegepunkt dient (`aftercall`) |
| `feature` | Feature-Flag aus der zentralen Config - ist es aus, wird die Regel nicht angewendet |

---

## Ordnerstruktur

```
projects/bp-fixes/
├─ README.md                      diese Datei
├─ AGENTS.md                      Projektregeln, Status, offene Punkte
├─ DECISIONS.md                   dokumentierte Architekturentscheidungen
├─ TODO.md                        Erledigt / offen
├─ config/
│  └─ bp-patch.config.json        Vorlage der zentralen Config (Feature-Flags)
├─ context/                       Zugangsdaten (git-ignored)
├─ patches/                       Patch-Plaene
│  ├─ combined/patch.json         alle 22 Regeln - der einzige Plan
│  ├─ single/fix-01…fix-08-*/     Einzelplaene je Fix (nur Referenz)
│  └─ demo-trace/                 Nachweis-Harness
├─ scripts/
│  ├─ decompile.ps1               ILSpy-Dekompilierung
│  ├─ run-fixes.ps1               Wrapper -> BpTools.exe run
│  ├─ run-uia-test.ps1            Wrapper -> BpTools.exe uia-test
│  ├─ run-in-interactive-session.ps1  GUI-Test in Session 1 starten
│  ├─ measure-filter-comparison.ps1   Wrapper -> BpTools.exe measure
│  ├─ deploy-target.ps1           Wrapper -> BpTools.exe deploy
│  └─ run-demo.ps1               Wrapper -> BpTools.exe demo
├─ specs/                         Analyse und Umsetzung je Fix
├─ src/
│  ├─ BpPatch.Runtime/            Patch-Engine (dnlib) + Hooks + Config
│  ├─ BpLauncher/                 startet BP in der AppDomain mit Shadow-Basis
│  ├─ BpPatch.Test/               Logik-, Restore- und Laufzeit-Rauchtest
│  ├─ BpPatch.UiaTest/            automatisierter GUI-Test (UI Automation)
│  ├─ BpPatch.Inspect/            statische IL-Verifikation
│  ├─ BpPatch.Demo/               Nachweis-Harness
│  ├─ bp-fixes.slnx               Solution aller 7 Projekte (VS2026 / .NET SDK)
│  ├─ Directory.Solution.targets  Build-Schritte: sammelt die Binaries nach artifacts\patchdir
│  ├─ BpTools/                    Hauptwerkzeug (deploy/run/uia-test/measure)
│  └─ decompiled/                 ILSpy-Output (git-ignored)
└─ artifacts/patchdir/            Deployment-Ordner (git-ignored)
   ├─ BpLauncher.exe + .config    Start von Blue Prism
   ├─ BpPatch.Runtime.dll         die Hook-Assembly (wird zur Laufzeit geladen)
   ├─ BpPatch.*.exe               Test- und Inspektionswerkzeuge
   ├─ BpTools.exe                 Hauptwerkzeug (deploy/run/uia-test/measure)
   ├─ patch.json                  aktiver Patch-Plan
   ├─ bp-patch.config.json        zentrale Config (Feature-Flags)
   ├─ patched/                    die gepatchten Assemblies
   │  ├─ AutomateUI.dll           Fix 01-05, 07, 08
   │  ├─ AutomateProcessCore.dll   Fix 06 (XML-Schutz)
   │  └─ AutomateControls.dll      Fix 02
   ├─ shadow/                     Shadow-Anwendungsbasis (vollstaendige BP-Kopie)
   └─ *.log                       bp-patch.log, uia-test*.log, Messprotokolle
```

---

## Werkzeuge

| Werkzeug | Zweck |
|----------|-------|
| `BpLauncher.exe` | Startet Blue Prism gepatcht; `--prepare-only` patcht ohne Start |
| `BpPatch.Test.exe` | Logik-, Restore- und Laufzeit-Rauchtest der gepatchten Assembly |
| `BpPatch.Inspect.exe` | statischer Nachweis: IL + Hook-Referenzen der gepatchten Methoden |
| `BpPatch.UiaTest.exe` | GUI-Test (Anmeldung, Studio-Tab, Shift-Mausrad) |
| `BpPatch.Demo.exe` | Nachweis-Harness fuer den Patch-Mechanismus |
| `BpTools.exe` | **Hauptwerkzeug**: deploy / run / uia-test / measure |

### BpTools.exe

`BpTools.exe` (net48, ohne weitere Abhaengigkeit) ersetzt die früheren
PowerShell-Skripte `run-fixes.ps1`, `run-demo.ps1`,
`run-uia-test.ps1`, `measure-filter-comparison.ps1` und `deploy-target.ps1`.
Die Skripte bleiben als Kompatibilitaets-Wrapper erhalten und rufen nur noch
`BpTools.exe` auf.

| Befehl | Zweck |
|--------|-------|
| `BpTools.exe deploy --target <dir> [--bp-dir <dir>] [--patch-dir <dir>]` | Deployment-Ordner auf ein Zielsystem kopieren |
| `BpTools.exe run [--bp-dir <dir>] [--patch-dir <dir>] [--prepare-only]` | Blue Prism ueber den Launcher starten bzw. nur vorbereiten |
| `BpTools.exe demo [--bp-dir <dir>] [--patch-dir <dir>]` | Nachweis-Harness (`BpPatch.Demo.exe`) statt Blue Prism |
| `BpTools.exe uia-test [--filter <text>] [--log <datei>] [--timeout <sek>] [--baseline] [--editor-only]` | GUI-Test (Anmeldung, Studio-Tab, Filter, Editor) |
| `BpTools.exe measure [--filter <text>]` | Vergleichsmessung Filterlauf optimiert vs. Original |

**Es gibt nur einen Patch-Plan: `combined`** (alle Fixes). Welche Fixes tatsaechlich greifen,
entscheidet die zentrale Config `bp-patch.config.json` ueber die Feature-Flags - und zwar
schon beim Patchen: eine Regel mit ausgeschaltetem Flag wird gar nicht erst angewendet,
die Stelle im Code bleibt unveraendert. Zum Umschalten genuegt daher, auf dem Zielsystem
die eine Config-Datei zu ersetzen (oder `BP_PATCH_CONFIG` zu setzen - die Umgebungsvariable
hat Vorrang vor der Datei neben dem Launcher).

Beispiele:

```powershell
artifacts\patchdir\BpTools.exe deploy --target C:\BP-Patches
artifacts\patchdir\BpTools.exe run --prepare-only
artifacts\patchdir\BpTools.exe uia-test --filter system --editor-only
```

**Wichtig beim Deployment:** `bp-patch.config.json` ist Pflichtbestandteil und wird
mitkopiert - ohne sie lassen sich die Feature-Flags auf dem Zielsystem nicht
abschalten. Fehlt sie, bricht `deploy` mit Exit-Code 3 ab.

### Einen Fix einzeln testen

Es gibt nur einen Patch-Plan (`combined`). Welche Fixes greifen, entscheidet die zentrale
Config ueber die Feature-Flags - sie wirken schon **beim Patchen**: eine Regel mit
ausgeschaltetem Flag wird gar nicht erst angewendet, die Stelle im Code bleibt unveraendert.

Um z.B. nur Fix 02 zu testen, in `artifacts\patchdir\bp-patch.config.json` alle Flags
ausser `fix02StudioFilterMemory` auf `false` setzen und `BpTools.exe run` starten.

Wichtig: **nicht angegebene Flags sind aktiv** - es muessen also alle acht Flags
explizit gesetzt werden:

```json
{
  "features": {
    "fix01StudioFilterPerformance": false,
    "fix02StudioFilterMemory": true,
    "fix03ControlRoomRenderPerformance": false,
    "fix04EditorToolbarLayout": false,
    "fix05NoStudioRefreshOnEditorClose": false,
    "fix06ResetZoomOnLoad": false,
    "fix07GlobalZoom": false,
    "fix08ShiftWheelTabSwitch": false
  }
}
```

Die Originalconfig nicht veraendern zu wollen? Dann eine Kopie anlegen und per
Umgebungsvariable `BP_PATCH_CONFIG` uebergeben - sie hat Vorrang vor der Datei neben dem
Launcher (Patcher und Runtime lesen dieselbe Datei):

```powershell
$env:BP_PATCH_CONFIG = 'C:\BP-Patches\nur-fix-02.json'
artifacts\patchdir\BpTools.exe run
```


Das Deployment legt folgende Dateien ab:

| Datei | Zweck |
|-------|-------|
| `BpLauncher.exe` | Startet Blue Prism ueber die Shadow-Anwendungsbasis |
| `BpPatch.Runtime.dll` | die Hook-Assembly (wird zur Laufzeit geladen) |
| `BpPatch.Demo.exe`, `BpPatch.Test.exe`, `BpPatch.UiaTest.exe` | Nachweis- und Testwerkzeuge |
| `BpTools.exe` | Hauptwerkzeug (deploy/run/uia-test/measure) |
| `dnlib.dll` | IL-Bibliothek der Patch-Engine |
| `patch.json` | aktiver Patch-Plan |
| `bp-patch.config.json` | zentrale Config mit den Feature-Flags |
| `Start-BluePrism-gepatcht.cmd` | Startskript fuer das Zielsystem |

Rauchtest:

```powershell
artifacts\patchdir\BpPatch.Test.exe --smoke artifacts\patchdir\patched\AutomateUI.dll artifacts\patchdir\shadow
```

Erwartet: `ERGEBNIS: RAUCHTEST BESTANDEN` - mit IL-Nachweis und JIT-Compile je gepatchter Methode.

### GUI-Test

Der Gateway laeuft in Session 0 und sieht den Desktop nicht. Der GUI-Test laeuft deshalb ueber
eine geplante Aufgabe in der interaktiven Sitzung:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run-in-interactive-session.ps1 `
  -Script artifacts\patchdir\BpTools.exe -ScriptArgs 'uia-test --editor-only' `
  -LogPath "<Projekt>\artifacts\patchdir\uia-test-detail.log" -TimeoutSec 900
```

`run-in-interactive-session.ps1` startet eine `.exe` direkt (ohne ExecutionPolicy-Bypass)
und ein `.ps1` ueber `powershell.exe`.

`BpTools.exe uia-test` kennt die Parameter `--filter <text>` (Standard `system`),
`--editor-only` (nur der Editor-Test) und `--baseline` (Filterlauf ueber den Originalpfad
fuer den Vorher/Nachher-Vergleich).

Der Editor-Test (`--editor-only`) oeffnet den Prozess-Editor per Doppelklick auf einen
Eintrag im Studio-Baum. In dieser Umgebung reicht der synthetische Maus-Doppelklick nicht -
der Test schickt deshalb `WM_LBUTTONDBLCLK` direkt an den TreeView und erkennt das Editorfenster
ueber den Fenster-Vorher/Nachher-Vergleich. Erwartete Logzeilen:

```
EditorLayout.Anordnung gesetzt: Skills-Leiste=ausgeblendet, applyLayout=True
StudioRefresh.Editorfenster geschlossen - Studio-Refresh unterdrueckt (Lock-Status aktualisiert)
ERGEBNIS Fix 05: OK - beim Schliessen des Editors kein Reload des Studio-Tabs (Lock-Status aktualisiert).
ERGEBNIS: Editor-Test bestanden.
```

---

## Nachweis-Logzeilen

Im Log `artifacts/patchdir/bp-patch.log`:

| Logzeile | Fix |
|----------|-----|
| `StudioFilterPerf.Filter angewandt [<baum>]: '<text>' Treffer=<n> Knoten=<n> Dauer=<n> ms` | 01 |
| `StudioFilter.Filtertext gemerkt: <text>` / `StudioFilter.Filter wiederhergestellt: <text>` | 02 |
| `ControlRoomPerf.ControlRoom geladen: Dauer=<n> ms Knoten=<n>` | 03 |
| `EditorLayout.Anordnung gesetzt: Skills-Leiste=ausgeblendet, applyLayout=True` | 04 |
| `StudioRefresh.Editorfenster geschlossen - Studio-Refresh unterdrueckt (Lock-Status aktualisiert)` | 05 |
| `ZoomReset.Startzoom <n> % gesetzt: Seiten=<n> (XML-Werte gesichert)` | 06 |
| `ZoomReset.Zoom <n> % auf alle Seiten gesetzt` | 07 |
| `Shortcut.Seitenwechsel per Shift+Mausrad -> Page <n> von <m>` | 08 |

Zusaetzlich protokolliert `ZoomReset.XML-Schutz: Originalzoom wiederhergestellt: Seiten=<n>` -
der Beleg, dass das Prozess-XML unveraendert bleibt.

---

## Offene Punkte

- **GUI-Nachweis Fix 08**: das Mausrad laesst sich in dieser Umgebung nicht ausloesen
  (`Nach Shift+Mausrad runter gewaehlt: 'Studio'` - der Tab bleibt). Die Pruefung erfolgt manuell:
  im echten Editor Shift + Mausrad ueber der Page-Leiste -> die Page wechselt
  (Log: `Shortcut.Seitenwechsel per Shift+Mausrad -> Page n von m`).
- **Messaufbau** auf einem Zielsystem mit vielen Prozessen, Gruppen und Berechtigungen
  (hier nur 7-14 Knoten, daher kein messbarer Unterschied).
- **Zielsystem** festlegen: Blue-Prism-Version, Installationspfad, Benutzerrechte, Startweg.
- **Blue Prism 7.4.1**: der Patch-Plan ist gegen **7.5.1** gebaut (die Methodennamen in den
  Blue-Prism-Assemblies sind obfuskiert und unterscheiden sich je Version). Fuer ein Zielsystem
  mit 7.4.1 muessen die alternativen Methodennamen je Regel ergaenzt werden (`methodNames` im
  Plan) - dafuer werden die 7.4.1-Assemblies (`AutomateUI.dll`, `AutomateControls.dll`,
  `AutomateProcessCore.dll`) der Zielinstallation benoetigt. Bis dahin bricht der Launcher mit
  Exit-Code 4 ab und nennt die erkannte Version, statt Blue Prism wirkungslos zu starten.
- **Deployment** auf ein Zielsystem ohne Schreibrecht auf `Program Files` ist umgesetzt
  (`BpTools.exe deploy --target <dir>`, die zentrale Config wird mitkopiert).
- **Fix 03 Stufe 2**: Queue-Baum- und Rechte-Cache - braucht einen anderen Mechanismus als den
  Hook, weil der Originalrumpf obfuskierte Ressourcen-IDs nutzt.

Gesamtuebersicht: `TODO.md`. Entscheidungen mit Begruendung: `DECISIONS.md`.

---

## Regeln

- Die Originalinstallation wird **nie** veraendert - alle gepatchten Assemblies liegen im
  Deployment-Ordner bzw. in der Shadow-Basis.
- Andere Blue-Prism-Projekte im Workspace werden nur **lesend** als Referenz verwendet.
- Zugangsdaten ausschliesslich unter `context/` (git-ignored).
- Das Git-Repo ist lokal ohne Remote; Veroeffentlichung nur auf explizite Freigabe.
