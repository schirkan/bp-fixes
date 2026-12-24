# Fix 03 - Langer Render / Flackern im Tab 'Control' (Analyse)

Status: **Analyse**, noch kein Bau. Bezug: BPE 7.5.1.18099, decompiliert mit ILSpy 11.3
(`src/decompiled/`, git-ignored).

## Ziel (bestaetigt am 23.12.2026)
Es geht um den **Control Room** (`tpControlRoom` -> `ctlControlRoom`). Die Analyse unten
bezieht sich ausschliesslich darauf.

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
## Vertiefte Analyse (Control Room)

### 1. Knotenaufbau `ih(IGroup, TreeNode)` (:1819) - quadratischer Anteil
Pro Gruppenmitglied: Knoten suchen/einfuegen, Tag/Text/Name setzen, `jj(treeNode,
item.ImageKey)` (Icon-Key je Knoten), sortiertes Einfuegen (`ig`), Rekursion in Untergruppen.

- **`IGroupExtensions.ContainsInSubtree(obj, GroupMemberType.Queue)`** wird **pro Gruppe**
  aufgerufen. Das ist eine Tiefensuche durch den kompletten Teilbaum
  (`ContainsInSubtree` -> `SearchFirst` -> `Scan`, belegt in `IGroupExtensions`).
  Bei G Gruppen ist der Aufbau dadurch **O(G^2)** - dieselbe Klasse von Problem wie
  `FindSubGroup` im Studio (Fix-01-Spec U4).
- `jj(...)` setzt den Icon-Key je Knoten bei jedem Aufbau ( Bildlisten-/Ressourcen-Lookup).
- am Ende werden die nicht mehr gueltigen Knoten entfernt (HashSet-Vergleich, unkritisch).

### 2. `hx()` (:1582) - Server-Roundtrip und doppelte Materialisierung
Beim **ersten** Oeffnen:
- `GetTree(GroupTreeType.Queues, ..., fullReload: false, ...)` - Server-Roundtrip inkl.
  effektiver Rechte je Queue und Gruppe (3 SQL-Abfragen je Gruppe, 1 je Mitglied)
- `tree.GetFilteredView(QueueGroupMember.PassiveFilter)` - **Materialisierung 1**
- `ih(filteredView.Root, mQueueNode)` - Knotenaufbau fuer alle passiven Queues
- `app.gSv.GetControllableActiveQueueIds()` - weitere Serverabfrage
- `tree.GetFilteredView(QueueGroupMember.ActiveAndControllableFilter(ids))` - **Materialisierung 2**
- `ih(filteredView2.Root, mActiveQueueNode)` - **zweiter** Knotenaufbau fuer die aktiven Queues

Bei jedem **Refresh** (`RefreshView()` -> `hx()`):
- `groupTree.Reload()` - **erneuter Server-Roundtrip**
- `groupTree2.RawTree.GetFilteredView(ActiveAndControllableFilter(...))` - **dritte
  Materialisierung** (vom Rohbaum aus, also wieder der komplette Bestand)
- `ih(...)` zweimal - beide Teilbaeume werden neu aufgebaut

### 3. Flackern
- `hz()` (:1676) kapselt den Aufbau in `BeginUpdate()/EndUpdate()`. Der Refresh-Pfad
  `RefreshView()` -> `hx()` ruft `ih()` **ohne** diese Kapselung auf -> jeder Knotenaufbau
  loest ein Repaint aus -> sichtbares Flackern.
- `RefreshView()` wird zusaetzlich per `BeginInvoke(new c(RefreshView))` (:3351) asynchron
  angestossen (Ausloeser: `frmApplication.ImportCompleted`) -> zwei Durchlaeufe hintereinander.
- Der Refresh-Knopf (`ld` -> `RefreshView`) loest denselben teuren Pfad aus.

### 4. Rechte Seite
Bei Auswahl einer Queue erzeugt `jz(TreeNode)` (:2606) ein `ctlWorkQueueManagement`,
das die Warteschlangen-Items vom Server laedt; `IRefreshable.RefreshView()` dort
aktualisiert beide Listen (`mWorkQueueList.RefreshList()`, `mWorkQueueContents.RefreshList()`).

### Massnahmen (Vorschlag, noch nicht gebaut)
| # | Massnahme | Ort | Aufwand | Risiko | Wirkung |
|---|---|---|---|---|---|
| A | `RefreshView()` in `BeginUpdate()/EndUpdate()` kapseln, doppelte Anstossung entkoppeln (Dirty-Flag) | `ctlControlRoom.RefreshView` | klein | gering | hoch (Flackern) |
| B | `ContainsInSubtree` je Gruppe durch **einen** Bottom-up-Durchlauf ersetzen (je Gruppe einmal gemerkt, ob sie eine Queue enthaelt) | `ih()` | mittel | mittel | hoch (O(G^2) -> O(n)) |
| C | zweite Materialisierung vermeiden: aktive Queues aus dem bereits gefilterten View ableiten statt eigenem `GetFilteredView` | `hx()` | mittel | mittel | hoch |
| D | Queue-Baum cachen und inkrementell aktualisieren statt `Reload()` + Vollaufbau | `hx()` | mittel-hoch | mittel | hoch |
| E | Icon-Key je Knoten nur einmal je Aufbau zuweisen (statt bei jedem Rebuild) | `jj()` | klein | gering | mittel |
| F | Rechteberechnung der Queues cachen (vgl. Fix-01 F/G) | `clsServer`/`AutomateAppCore` | mittel-hoch | mittel | mittel |

### Messplan
- Hooks in `ctlControlRoom.OnLoad`, `hx()`, `ih()`: Dauer, Knotenzahl, Gruppenzahl protokollieren,
  Logformat wie Fix 01 (`StudioFilterPerf... Dauer=... ms`)
- Kontrolllauf mit und ohne Patch, identische Daten
- Testdaten: Anzahl Queues, Anzahl Queue-Gruppen, Anzahl Rollen/Berechtigungen
- Zielwerte: Tabwechsel < 1 s sichtbar, kein Flackern
## Umsetzung Stufe 1 (23.12.2026)
Patch-Plan: `patches/fix-03-control-room-render-performance/patch.json` (auf `AutomateUI.dll`),
Hook-Klasse: `src/BpPatch.Runtime/ControlRoomPerf.cs`.

| Massnahme | Umsetzung |
|---|---|
| **A - Repaint buendeln** | `OnQueueTreeStart`/`OnQueueTreeEnd` um `hx()` (Queue-Baumaufbau) setzen `BeginUpdate`/`EndUpdate` auf den TreeView. Damit erzeugt der Knotenaufbau einen Repaint statt 200 (bei 200 Queues). `RefreshView()` wird zusaetzlich ueber `aftercall hx` abgeschlossen. |
| **Messung** | `ctlControlRoom.OnLoad` (aftercall `hz`), `hx()` (start/end), `RefreshView()` (start/aftercall `hx`) und `ctlWorkQueueManagement.RefreshView` (start/end) protokollieren Dauer und Knotenzahl. |

Logzeilen (in `bp-patch.log`):
- ControlRoomPerf.ControlRoom geladen: Dauer=<n> ms Knoten=<n>
- ControlRoomPerf.ControlRoom Queue-Baum: Dauer=<n> ms Knoten=<n>
- ControlRoomPerf.Refresh: Dauer=<n> ms Knoten=<n>  (rechte Seite: 'kein Baum (rechte Seite)')

### Nicht umgesetzt (und warum)
- **C (doppelte Materialisierung)**, **D (Queue-Baum cachen)**, **F (Rechte cachen)** und **B
  (ContainsInSubtree)** waeren Eingriffe in den Rumpf von `hx()` bzw. in `AutomateAppCore`.
  `hx()` nutzt obfuskierte Ressourcen-IDs fuer die Berechtigungspruefung - eine Nachbildung
  des Rumpfes in der externen Runtime-Assembly ist damit nicht moeglich.
  Fuer B (O(G^2)) ist der Nutzen ohnehin gering: mit **2 Gruppen** ist der Anteil
  vernachlaessigbar; der teure Block ist der Server-Roundtrip mit den effektiven Rechten
  je Queue (200 Queues).
- Die Wirkung von A und der Messung ist im Studio zu verifizieren; danach entscheidet sich,
  ob C/D/F mit einem anderen Mechanismus (z. B. Eingriff in `clsServer.GetTree`) angegangen
  werden.
## Messung im echten Studio (24.12.2026, 09:03)
Automatisiert ueber den UIA-Test (Control-Tab oeffnen, Messzeilen aus `bp-patch.log` lesen).

Logzeilen:
- `ControlRoomPerf.ControlRoom geladen: Dauer=1097 ms Knoten=14`
- `ControlRoomPerf.ControlRoom Queue-Baum: Dauer=24 ms Knoten=4`

Einordnung:
- Der komplette Aufbau des Control-Room-Tabs dauert rund **1,1 s**,
  davon entfallen **24 ms** auf den Queue-Baum (`hx()`).
- Die restliche Zeit liegt in den anderen Teilen des Tab-Aufbaus (`ht()`, `hy()`, `ia()`,
  Scheduler-/Retired-Knoten, rechte Seite) - dort liegt der eigentliche Optimierungshebel.
- **Wichtig:** diese Installation hat nur 14 Knoten im Control Room und 4 im Queue-Baum.
  Martin berichtet von 200 Queues - die Messung auf diesem System ist damit **nicht**
  repraesentativ. Fuer einen belastbaren Vergleich braucht es die Zielinstallation mit
  dem vollen Datenbestand (oder Testdaten mit 200 Queues).

### Korrektur der Messpunkte (24.12.2026)
Der erste Plan hat die Queue-Baum-Messung an das Ende von `hx()` gehaengt (Position `end`).
Diese Stelle wird im Normalfall nicht erreicht - die Messung blieb dadurch aus. Zusaetzlich
fehlte der Start-Hook des Tab-Aufbaus (`Dauer=0 ms`).
Korrektur:
- `ctlControlRoom.OnLoad` Position `start` -> `OnLoadStart` (Start des Tab-Aufbaus),
- `ctlControlRoom.OnLoad` Position `aftercall hz` -> `OnLoadEnd` (Ende des Tab-Aufbaus),
- `ctlControlRoom.hx` Position `start` -> `OnQueueTreeStart`,
- `ctlControlRoom.hz` Position `aftercall hx` -> `OnQueueTreeEnd` (Ende des Queue-Baums).
Merkregel: bei Position `end` immer pruefen, ob die Stelle im Normalfall erreicht wird -
lieber den Aufrufer als Messpunkt nehmen (`aftercall` auf den Aufruf).
