# Fix 02 - Filter im Studio-Treeview merken (In-Memory, umgesetzt)

Status: **gebaut, statisch verifiziert und im Studio per UIA-Test bestaetigt** (24.12.2026).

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
- **Position** `start` (Methodenanfang), `end` (vor dem letzten `ret` ausserhalb von Exception-Handlern)
  oder `aftercall` (direkt nach dem Aufruf der Methode aus `hookAfterMethod`)
- **Argument** `none`, `this` (`ldarg.0`), `param1` (`ldarg.1`), `param2` (`ldarg.2`)
- Der Hook-Parameter muss `object` sein, damit keine BP-Typen in der Runtime-Assembly noetig sind.

**Fallstrick IL-Validitaet:** Injektionen ans Methodenende sind nur dann gueltig, wenn das letzte
`ret` nicht hinter einem `endfinally` liegt - dort erzeugt der eingefuegte Code ungueltiges IL
(`InvalidProgramException` beim JIT). Deshalb:
- Position `end` wird bei `finally`-/Fault-Handlern **abgelehnt** (mit Log statt stillem Fehler),
- fuer den Restore-Hook wird Position `aftercall` verwendet: der Aufruf liegt mitten in der Methode,
  das IL bleibt gueltig.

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
| `AutomateUI.ctlDevelopView.OnLoad` | nach dem Aufruf von `qb` | aftercall (`qb`) | this | Filter wiederherstellen |

Warum `OnLoad`: beim Tab-Wechsel erzeugt `frmApplication.ShowPage` (`:3092` ff.) eine **neue**
`ctlDevelopView`-Instanz; deren `OnLoad` (`:588`) baut den Baum auf (`qa` fuer Prozesse,
`qb` fuer Objekte). Der Hook laeuft direkt nach `qb` - beide Baeume sind dann im TreeView und
der Filter kann angewandt werden. Er sitzt bewusst **nicht** am Methodenende: `OnLoad` endet mit
einem `try/finally`, eine Injektion vor dem letzten `ret` ergaebe ungueltiges IL.

## Nachweis
- **Statisch** (`src/BpPatch.Inspect`, `BpPatch.Inspect.exe`): die gepatchte `AutomateUI.dll`
  enthaelt 3 Hook-Referenzen auf `BpPatch.Runtime.Plugin.StudioFilterHooks` und einen
  `AssemblyRef` auf `BpPatch.Runtime, Version=1.0.0.0`.
- **Laufzeit-Rauchtest** (`BpPatch.Test.exe --smoke`): die gepatchte Assembly laedt, die Typen
  `AutomateUI.GroupTreeControl` und `AutomateUI.ctlDevelopView` laden, `GetMethodBody()` liefert
  die Hook-Aufrufe, `RuntimeHelpers.PrepareMethod` kompiliert alle drei Zielmethoden fehlerfrei
  (IL gueltig), der `AssemblyRef` auf `BpPatch.Runtime` loest sich auf, und der Hook-Zustand ist
  ueber die Assembly-Grenze lesbar und zuruecksetzbar.
- **IL-Beleg** (`BpPatch.Inspect.exe`): der Hook-Aufruf in `OnLoad` sitzt unmittelbar nach
  `call AutomateUI.ctlDevelopView::qb`, in `aql` am Methodenanfang, in `aqm` am Methodenanfang.
- **Logik-/Restore-Test** (`BpPatch.Test.exe`): Merken/Leeren/Ignorieren leerer Texte sowie die
  Restore-Logik an nachgebauten Typen (gleiche Feld-/Methodenstruktur wie `GroupTreeControl`).
- **Noch offen:** funktionaler GUI-Test im Studio (Filter bleibt beim Verlassen/Wiedereinsteigen
  erhalten) - kann nur Martin im laufenden Studio pruefen.

## Betrieb
- Start: `BpLauncher.exe --bp-dir "<BP-Installation>" --patch-dir "<Patchordner>" --plan "<plan.json>"`
- Der Original-Installationsordner bleibt unveraendert; die gepatchte `AutomateUI.dll` liegt im
  externen Shadow-Verzeichnis (`artifacts\\patchdir\\shadow`).
- Rueckbau: einfach ohne den Launcher starten (Originalinstallation) bzw. `patch.json` entfernen.

## Ergaenzung (23.12.2026, nach dem ersten GUI-Test)

### Befund 1: der Filterwert war beim Tabwechsel weg
Der urspruengliche Weg (Capture nur beim FilterTextChanged) verliert den Wert, wenn der
Benutzer nach dem Tippen zuegig den Tab wechselt: Blue Prism feuert das FilterChanged-Ereignis
erst rund eine Sekunde nach der letzten Eingabe (eigener 1000-ms-Timer im FilterTextBox,
oder beim Fokussieren/Escape). Wird vorher gewechselt, feuert das Ereignis nie.

Loesung: neuer Hook in AutomateControls.FilterTextBox.OnTextChanged (Regel auf
AutomateControls.dll, hookArgument this) - der getippte Text wird sofort gemerkt. Damit das
Studio-Filterfeld nicht mit anderen Blue-Prism-Filtern kollidiert, wird der Elternpfad
geprueft: der FilterTextBox liegt direkt im GroupTreeControl (Controls.Add(cnk)), nur dieser
wird beruecksichtigt. Ein leeres Feld loescht den gemerkten Wert (wie FilterCleared).

### Befund 2: die Hook-Logs landeten in einer anderen Datei
Die Hooks laufen in der AppDomain (Basis = Shadow-Verzeichnis) und schrieben deshalb nach
artifacts/patchdir/shadow/bp-patch.log, waehrend der Launcher nach
artifacts/patchdir/bp-patch.log schreibt. Ohne Logzeile war nicht unterscheidbar, ob ein Hook
ueberhaupt gelaufen ist. Der Launcher setzt jetzt BP_PATCH_LOG (die Umgebungsvariable wird in
die AppDomain vererbt), Hooks.LogPath faellt zusaetzlich auf das Temp-Verzeichnis zurueck.

### Testfaelle (Integrationstest mit echten Blue-Prism-Typen)
BpPatch.Test.exe --smoke <gepatchteAutomateUI.dll> <shadow> enthaelt jetzt einen
Integrationstest mit den echten Typen (gepatchte AutomateUI.dll + echte AutomateControls.dll
aus der Installation):

- TC-1 echtes FilterTextBox: Text setzen, interne Commit-Methode ausloesen ->
  FilterTextChanged -> gepatchtes aql -> Wert ist gemerkt
- TC-2 Tabwechsel: zweite Instanz des GroupTreeControl erzeugen, Restore ausfuehren ->
  Filterfeld der neuen Instanz enthaelt den alten Wert
- TC-3 der wiederhergestellte Filter wird angewandt (Debounce abwarten) -> Treffer sichtbar,
  Nicht-Treffer ausgeblendet, IsFiltered gesetzt

Nebenbefund aus dem Test: GroupTreeControl.arl (in ClearGroupCache) dereferenziert
item.Tag as IGroupMember ohne Nullpruefung - ein Knoten ohne IGroupMember-Tag laesst
ClearGroupCache mit einer NullReferenceException enden. In Blue Prism selbst ist das
unproblematisch (alle Knoten tragen ein Tag), im Test wurde es deshalb aufgeraeumt.
## GUI-Nachweis (24.12.2026, 08:50) - Filterwert ueberlebt den Tabwechsel
Automatisiert ueber `src/BpPatch.UiaTest` (`scripts/run-uia-test.ps1`, gestartet in der
interaktiven Sitzung per Scheduled Task). Log: `artifacts/patchdir/uia-test-detail.log`.

Ablauf und Belege:
- Anmeldung als `admin` erfolgreich (Studio-Tab gefunden).
- `Filtertext gesetzt: Rechnung` / `Wert direkt nach dem Setzen: 'Rechnung'`
- `Wechsel auf Tab: 'Home'` -> `Zurueck auf Tab: 'Studio'`
- `Filterwert nach dem Tabwechsel: 'Rechnung'` -> **ERGEBNIS: OK**

Gleichzeitig bestaetigt der Lauf die Hook-Kette in `artifacts/patchdir/bp-patch.log`:
- `StudioFilter.Filtertext gemerkt: Rechnung`
- `StudioFilterPerf.Filter angewandt: 'Rechnung' Treffer=0 Knoten=0 Dauer=580 ms`
- `StudioFilter.Filter wiederhergestellt: Rechnung`
- `StudioFilterPerf.Filter angewandt: 'Rechnung' Treffer=0 Knoten=0 Dauer=240 ms`

Die Hooks laufen also in der echten Anwendung - der Filterwert wird beim Tippen gemerkt und
beim Wiederaufbau der Studio-View wiederhergestellt.

Hinweis zur Messung: `Treffer=0 Knoten=0` bedeutet, dass der Filterwert 'Rechnung' auf keinem
Knoten dieser Installation passt. Der Zeitvergleich Fix 01 alt/neu ist damit noch nicht
belastbar - dafuer ist ein Filterwert noetig, der tatsaechlich Knoten trifft.
