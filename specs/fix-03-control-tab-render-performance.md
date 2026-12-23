# Fix 03 - Langer Render / Flackern im Tab 'Control' (Analyse)

Status: **Analyse**, noch kein Bau. Bezug: BPE 7.5.1.18099, decompiliert mit ILSpy 11.3
(`src/decompiled/`, git-ignored).

## Offene Zuordnungsfrage (wichtig)
Blue Prism hat im Hauptfenster (`frmApplication`) einen Modul-Switcher mit den Tabs
Welcome, Design Studio, Release Manager, **Control Room**, Review/Dashboard, Digital
Exchange, System Manager und My Profile. Ein Tab exakt 'Control' gibt es dort nicht.
Zwei Kandidaten:

1. **Control Room** (`tpControlRoom` -> `ctlControlRoom`) - der einzige Tab mit 'Control' im Namen.
2. ein Tab **innerhalb des Process Modellers** (`ctlProcessViewer` hat Tab-Seiten je Prozessseite
   mit eigenem Paint-Handler) bzw. innerhalb der Stage-Properties-Dialoge
   (`frmStageProperties*` mit je 18 TabControl-Treffern).

Die Analyse unten bezieht sich auf den Control Room (Kandidat 1). Fuer Kandidat 2 waere
der Paint-Pfad des Process Viewers (`pbView_Paint`, Zoom, Drag-and-drop) zu untersuchen.
Fuer die Entscheidung wird ein Screenshot oder die genaue Position des Tabs gebraucht.

## Analyse Control Room (belegt am Code)

### Renderpfad beim Oeffnen des Tabs
`ctlControlRoom.OnLoad` (:3075) -> `hz()` (:1676) baut den Baum:

- `ht()` - Sessions
- `hx()` (:1582) - **Queues**
- `hy()` - Scheduler (nur Enterprise)
- `ia()`

`hx()` ist der teuerste Teil:

- `GetGroupStore(this).GetTree(GroupTreeType.Queues, null, null, fullReload: false,
  poolsAsGroups: false, getRetired: false)` - **Server-Roundtrip** fuer den Queue-Baum,
  inklusive effektiver Rechte je Queue und Gruppe (dieselbe Strecke wie im Studio, siehe
  Fix-01-Spec U5: 3 SQL-Abfragen je Gruppe, 1 je Mitglied).
- `tree.GetFilteredView(QueueGroupMember.PassiveFilter)` - **zweite Materialisierung** des
  Baums: der gefilterte View erzeugt eigene Knoten fuer alle passenden Queues.
- `app.gSv.GetControllableActiveQueueIds()` - weitere Serverabfrage.
- je Knoten `jj(node, id)` - Icon-Key je Knoten (Bildlisten-Lookup pro Knoten),
  danach Sortierung der Knoten.

### Warum es flackert
- `RefreshView()` (:3326) ruft `hx()` **erneut** auf: der Queue-Teil des Baums wird bei
  jedem Refresh komplett neu aufgebaut (Knoten + Icons).
- `RefreshView()` wird ueber `BeginInvoke(new c(RefreshView))` (:3353) zusaetzlich asynchron
  angestossen - also potenziell zwei Durchlaeufe hintereinander.
- `hz()` kapselt den Aufbau in `BeginUpdate()/EndUpdate()`, der eigenstaendige Aufruf von
  `hx()` aus `RefreshView()` aber **nicht** -> jeder Knotenaufbau loest ein Repaint aus
  -> sichtbares Flackern.
- Der Aufbau der Queue-Knoten erfolgt je Knoten mit Icon-Zuweisung (`jj`), also proportional
  zur Knotenzahl und nicht zusammengefasst.

### Hypothese zur Renderzeit
1. Server-Roundtrip + Rechteberechnung je Queue/Gruppe (dominant bei vielen Queues/Rollen)
2. zweite Materialisierung durch `GetFilteredView`
3. wiederholter Neuaufbau pro Refresh ohne `BeginUpdate` (fuer das Flackern)

## Messplan (vor dem Bau)
- Hook in `ctlControlRoom.OnLoad`, `hx()` und `RefreshView()`: Dauer, Knotenzahl, Anzahl
  Serverabfragen protokollieren - Logformat wie bei Fix 01
  (`StudioFilterPerf.Filter angewandt: ... Dauer=... ms`)
- Kontrolllauf mit und ohne Patch, gleiche Daten
- Testdaten: Anzahl Queues, Anzahl Gruppen, Anzahl Rollen/Berechtigungen
- Zielwerte: Tabwechsel < 1 s sichtbar, kein Repaint-Flickern

## Massnahmen (Vorschlag, noch nicht gebaut)
| # | Massnahme | Ort | Aufwand | Risiko |
|---|---|---|---|---|
| A | `RefreshView()` in `BeginUpdate()/EndUpdate()` kapseln, mehrfaches Anstossen entkoppeln (Dirty-Flag) | `ctlControlRoom.RefreshView` | klein | gering |
| B | Queue-Baum cachen und nur inkrementell aktualisieren statt komplett neu aufbauen | `ctlControlRoom.hx` | mittel | mittel |
| C | `GetFilteredView` einmal materialisieren und cachen statt pro Refresh neu erzeugen | `hx()` | mittel | mittel |
| D | Rechteberechnung der Queues cachen (vgl. Fix 01 F/G) | `clsServer`/`AutomateAppCore` | mittel-hoch | mittel |

## Offene Punkte
- Zuordnung des Tabs (Control Room oder Process-Modeller-Tab) - Screenshot noetig
- Testdaten im Zielsystem (Anzahl Queues/Gruppen/Rollen)
- GUI-Messung im Studio