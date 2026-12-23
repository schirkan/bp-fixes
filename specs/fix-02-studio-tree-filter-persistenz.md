# Fix 02 - Filter im Studio-Treeview merken (In-Memory, umgesetzt)

Status: **gebaut und statisch verifiziert**. GUI-Nachweis im Studio steht aus (Martin).

## Ziel (Martin, 23.12.2026)
Der Filterwert wird **ausschliesslich im Arbeitsspeicher** gehalten: kein Neustart-Survivor,
keine UserConfig, keine DB, keine Registry. Der Wert soll beim Verlassen und Wiedereinsteigen
in den Studio-Tab wieder da sein.

## Befund zum Filterfeld (belegt)
- Es gibt **ein** Filterfeld und **einen** TreeView fuer beide Datenquellen:
  `GroupTreeControl.AddTree` (`:1606`) fuegt die Wurzeln von Prozessen (`ctlDevelopView.qa()`) und
  Objekten (`ctlDevelopView.qb()`) in denselben TreeView (`tvGroups.Nodes`); gefiltert wird ueber
  das eine `FilterTextBox` (`cnk` / Feld `_txtFilter`).
- Der Wert existiert bisher nur als Control-Zustand: `_txtFilter` (`:334`) plus Flag `mIsFiltered` (`:368`).
  Keine Persistenz: `aps(text)` (`:2400`) wertet nur aus, `RefreshTreeFilter()` (`:2386`) liest
  `cnk.Text`, `ApplyEmptyFilter()` (`:2391`) leert.

## Umsetzung
### 1. Patch-Engine: neue Aktion `injectHook`
`PatchEngine.InjectHook` injiziert einen Aufruf einer statischen Hook-Methode:
- **Position** `start` (Methodenanfang) oder `end` (vor dem letzten `ret` ausserhalb von Exception-Handlern)
- **Argument** `none`, `this` (`ldarg.0`), `param1` (`ldarg.1`), `param2` (`ldarg.2`)
- Der Hook-Parameter muss `object` sein, damit keine BP-Typen in der Runtime-Assembly noetig sind.
- `FindReturnIndex` bestimmt Handler-Bereiche ueber `HandlerStart` plus den ersten abschliessenden
  Terminator (`endfinally`/`throw`/`rethrow`/`leave`/`ret`) - auf `HandlerEnd` zu vertrauen war
  unzuverlaessig.

### 2. Hook-Klasse `StudioFilterHooks` (`src/BpPatch.Runtime/StudioFilterHooks.cs`)
- `CaptureFilterText(object)`: merkt den Text (statisches Feld, prozessweit). Wert kommt entweder
  als string oder als Objekt mit Property `FilterText` (FilterEventArgs). Leere Texte werden
  ignoriert, damit ein programmatisches Leeren (Refresh) den Wert nicht loescht.
- `ClearFilterText()`: setzt den Wert zurueck (Filterfeld geleert).
- `RestoreFilterText(object developView)`: findet per Reflexion das `GroupTreeControl`-Feld der
  Develop-View, darin das `FilterTextBox`-Feld, setzt den Text, unterdrueckt das erneute
  Filter-Ereignis (privates Feld `r` der `FilterTextBox`) und wendet den Filter ueber die
  oeffentliche `RefreshTreeFilter()` an. Fehlertolerant: fehlende Felder -> Log statt Exception.

### 3. Patch-Plan (`patches/fix-02-studio-filter-memory/patch.json`)
| Ziel | Methode | Position | Argument | Wirkung |
|---|---|---|---|---|
| `AutomateUI.GroupTreeControl.aql` | FilterTextChanged-Handler | start | param2 (FilterEventArgs) | Filtertext merken |
| `AutomateUI.GroupTreeControl.aqm` | FilterCleared-Handler | start | none | gemerkten Wert loeschen |
| `AutomateUI.ctlDevelopView.OnLoad` | Ende des View-Aufbaus | end | this | Filter wiederherstellen |

Warum `OnLoad`: beim Tab-Wechsel erzeugt `frmApplication.ShowPage` (`:3092` ff.) eine **neue**
`ctlDevelopView`-Instanz; deren `OnLoad` (`:588`) baut den Baum auf (`qa`/`qb`). Der Hook
laeuft danach und setzt den Text im neu erzeugten Filterfeld.

## Nachweis
- **Statisch** (`src/BpPatch.Inspect`, `BpPatch.Inspect.exe`): die gepatchte `AutomateUI.dll`
  enthaelt 3 Hook-Referenzen auf `BpPatch.Runtime.Plugin.StudioFilterHooks` und einen
  `AssemblyRef` auf `BpPatch.Runtime, Version=1.0.0.0`.
- **Laufzeit-Rauchtest** (`BpPatch.Test.exe --smoke`): die gepatchte Assembly laedt, der Typ
  `AutomateUI.GroupTreeControl` laedt, `GetMethodBody()` liefert die Hook-Aufrufe,
  `RuntimeHelpers.PrepareMethod` kompiliert `aql`/`aqm` fehlerfrei (IL gueltig), der
  `AssemblyRef` auf `BpPatch.Runtime` loest sich auf, und der Hook-Zustand ist ueber die
  Assembly-Grenze lesbar und zuruecksetzbar.
- **Logik-/Restore-Test** (`BpPatch.Test.exe`): Merken/Leeren/Ignorieren leerer Texte sowie die
  Restore-Logik an nachgebauten Typen (gleiche Feld-/Methodenstruktur wie `GroupTreeControl`).
- **Noch offen:** funktionaler GUI-Test im Studio (Filter bleibt beim Verlassen/Wiedereinsteigen
  erhalten) - kann nur Martin im laufenden Studio pruefen.

## Betrieb
- Start: `BpLauncher.exe --bp-dir "<BP-Installation>" --patch-dir "<Patchordner>" --plan "<plan.json>"`
- Der Original-Installationsordner bleibt unveraendert; die gepatchte `AutomateUI.dll` liegt im
  externen Shadow-Verzeichnis (`artifacts\\patchdir\\shadow`).
- Rueckbau: einfach ohne den Launcher starten (Originalinstallation) bzw. `patch.json` entfernen.
