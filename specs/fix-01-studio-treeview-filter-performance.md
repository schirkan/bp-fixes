# Fix 01 - Performance der Filterung im Studio-Treeview

Status: **Stufe 1 gebaut** (A + C + D + E), 2026-12-23. Bezug: BPE 7.5.1.18099, decompiliert
mit ILSpy 11.3 (`src/decompiled/`, git-ignored). Der gueltige GUI- und Performance-Test
im Zielsystem steht noch aus.

## Umsetzung (Stufe 1)

Der gesamte Filterlauf wird ersetzt: `GroupTreeControl.aps(string)` (der einzige Aufruf der
die Filterung ausloest) bekommt einen neuen Rumpf, der nur noch unseren Hook aufruft:

    ldarg.0                                  // this = GroupTreeControl
    ldarg a                                  // der Filtertext
    call BpPatch.Runtime.Plugin.StudioFilterPerf::OnFilterRequested
    ret

Patch-Plan: `patches/fix-01-studio-treeview-filter-performance/patch.json`
(Aktion `replaceBodyWithThis` - neu in der Patch-Engine, uebergibt `this` an den Hook).

Der Hook `StudioFilterPerf` (in `src/BpPatch.Runtime/StudioFilterPerf.cs`) macht:

| Massnahme | Umsetzung |
|---|---|
| **A - Debounce** | `OnFilterRequested` startet einen WinForms-Timer (300 ms) neu; der Filter laeuft erst nach Ruhe. Leerer Filtertext wird sofort angewandt. Der Timer wird beim Dispose des Controls entfernt. |
| **C - gezieltes Expandieren** | Statt `ExpandAll()` wird pro Treffer nur der unterste noch eingeklappte Vorfahre aufgeklappt - der Treffer selbst bleibt zu. |
| **D - Match auf Daten** | Match auf `TreeNode.Name` (der echte Datenname) mit `OrdinalIgnoreCase`. Zusatzlich wird `TreeNode.Text` (lokalisierter Anzeigename) als Fallback geprueft, damit die Suche in einer lokalisierten Oberflaeche weiterhin greift - ebenfalls `OrdinalIgnoreCase`. |
| **E - Cache nicht pro Tastendruck** | `ClearGroupCache()` wird nur beim Start einer Filtersitzung aufgerufen, nicht bei jedem Tastendruck. |

Die Snapshot-/Klon-Logik von `FilterableTreeView` (private `TreeState`) wird weiter genutzt,
damit `ClearFilter()` den Originalbaum wiederherstellt - nur Prune und Expand sind neu.
Die Zustandsklasse wird ueber ihre **Form** gefunden (verschachtelter Typ mit
TreeView-Konstruktor + Restore-Methode), nicht ueber den obfuskierten Namen.

Nebenwirkungen, die bewusst so gewaehlt sind:
- `mIsFiltered` des GroupTreeControl wird vom Hook gesetzt (die Original-Zuweisung
  `mIsFiltered = tvGroups.IsFiltered` entfaellt mit dem ersetzten Rumpf).
- Das `FilterApplied`-Ereignis des TreeViews wird per Reflection ausgeloest, damit sich
  das Verhalten gegenueber dem Original nicht aendert.
- Der Gruppen-Cache wird nicht mehr bei jedem Tastendruck geleert. Beim Neuaufbau des
  Baums (`GroupTreeControl.Clear()`) wird er weiterhin geleert - dort wird es gebraucht.

## Stufe 2 (noch offen, bewusst nicht gebaut)
- **B - kein Klonen**: der Snapshot klont den Baum weiterhin vollstaendig (O(n) je Filterlauf).
  Verlustlos moeglich, wenn die entfernten Aeste separat gemerkt und beim Leeren zurueckgehaengt werden.
- **F - Gruppen-Index**: `GetSourceGroup` per Dictionary statt `FindSubGroup`-DFS.
- **G - Rechteabfragen buendeln** (Reload-Pfad) und **H - Filter im Modell** (strukturelle Loesung).

## Nachweis (automatisiert)
- `BpPatch.Inspect`: IL von `aps` = `ldarg.0 / ldarg a / call StudioFilterPerf::OnFilterRequested / ret`;
  Hook-Referenz und `AssemblyRef` auf `BpPatch.Runtime` vorhanden.
- `BpPatch.Test --smoke`: `RuntimeHelpers.PrepareMethod` kompiliert `aps` fehlerfrei
  (IL gueltig), der Hook laeuft ueber die Assembly-Grenze.
- `BpPatch.Test` (Filtertest gegen den **echten** `FilterableTreeView` aus der Installation):
  genau ein Treffer, nicht treffende Aeste entfernt, Elternknoten erhalten, Pfad zum Treffer
  aufgeklappt, Treffer selbst zu, `IsFiltered` gesetzt, `ClearFilter` stellt den Baum wieder her,
  lokalisierter Anzeigename wird weiterhin gefunden.
- Offen: **GUI- und Performance-Test im Zielsystem** (Dauer pro Tastendruck, Knotenzahl) sowie
  der Vergleich mit dem ungepatchten Stand.

## Betroffene views (belegt)

- Studio-Tab = `AutomateUI.ctlDevelopView` (Datei `AutomateUI/ctlDevelopView.cs`)
- Linker Baum = `gtGroups` vom Typ `AutomateUI.GroupTreeControl` (Datei `AutomateUI/GroupTreeControl.cs`)
- Rechte Details = `AutomateUI.ctlApplicationExplorer` (Datei `AutomateUI/ctlApplicationExplorer.cs`)
- Beide Baeume benutzen dieselbe Filter-Engine: `AutomateControls.Trees.FilterableTreeView`
  (Datei `AutomateControls/AutomateControls.Trees/FilterableTreeView.cs`)

## Filterpfad (Aufrufkette)

1. `FilterTextBox` (`GroupTreeControl.cnk`, Typ `AutomateControls.FilterTextBox`) feuert
   `FilterTextChanged` **pro Tastendruck** -> `GroupTreeControl.aps(text)` (`GroupTreeControl.cs:2400`)
2. `aps()` macht vier Dinge:

   a) `ClearGroupCache()` -> `ark()` -> `arl(tvGroups.Nodes)`: **Lauf ueber alle Knoten**; fuer jeden
      Gruppenknoten `groupMember.ClearLocalGroupCache()`. Bei `FilteringGroup` setzt das
      `mRefreshCache = true` (AutomateAppCore/Groups/FilteringGroup.cs:587) - danach ist jeder
      Group-Source-Lookup erneut zu fuehren. Anschliessend `mGroupInfoCache.Clear()`.

   b) `tvGroups.ClearFilter()` -> Restore des ungefilterten Baums aus dem TreeState-Snapshot.

   c) `tvGroups.FilterByNode(pred)` -> `FilterableTreeView.FilterByNode` (`FilterableTreeView.cs`):
      - `new TreeState(this)`: alle Knoten werden aus dem TreeView entfernt (Snapshot)
      - `c.c(this, b:true, c:true)`: **jeder Knoten wird geklont** (`TreeNodeCloner.Clone`) -
        O(n) Objektallokationen und -kopien pro Tastendruck
      - `TreeNodeSearcher.FindNodes(pred)`: vollstaendige Traversierung; Praedikat pro Knoten
        (`Contains(treeNode.Text, t, StringComparison.CurrentCultureIgnoreCase)` - kulturabhaengiger
        Vergleich, der teuer ist)
      - Treffer + Eltern werden in `clsSet<TreeNode>` gesammelt, danach `b(Nodes, set)` schneidet
        Nicht-Treffer ab (erneute Traversierung)
      - **`ExpandAll()`**: alle sichtbaren Knoten werden expandiert -> WinForms-Layout fuer den
        kompletten Baum

   d) `mIsFiltered = tvGroups.IsFiltered`

## Ursache der Performance-Probleme

### U1 - Filterung ist eine Volloperation pro Tastendruck (kein Debounce)
`FilterTextChanged` wird pro Zeichen ausgeloest; jeder Tastendruck laeuft die komplette
Kette (Snapshot + Klon + Traversierung + Prune + ExpandAll). Bei n Knoten ist das O(n) mit
hohen Konstanten, bei 10.000 Knoten und 10 Tastendruecken sichtbar als Freeeze.

### U2 - Klonen des gesamten Baums pro Filterlauf
`c.c(this, b:true, c:true)` klont jeden Knoten (inkl. Kindknoten). Das erzeugt jedes Mal
vollstaendige neue TreeNode-Objekte, die auch wieder in den Tree gehaengt und layoutet werden.
Fuer den reinen Filter ist das Overhead, nicht die Logik.

### U3 - `ExpandAll()` erzeugt das teuerste Layout
Expand ALL bedeutet: fuer jeden Knoten Layout, Scroll-Berechnung, Text-Messen. Das ist der
klassische WinForms-Killert bei vielen Knoten.

### U4 - Cache-Invalidierung pro Tastendruck -> quadratische Gruppensuche
`ClearGroupCache()` invalidiert die Source-Caches aller Gruppen. `FilteringGroup.SourceOrNull`
holt die Quelle dann ueber `mTree.GetSourceGroup(id)` -> `IGroupExtensions.FindSubGroup(RawTree.Root, id)`
-> `SearchFirst` = **vollstaendige Tiefensuche durch den Gruppenbaum** (kein Index).
Bei G Gruppen und mehreren Zugriffen pro Gruppe (Name, Count, IsEmpty, ImageKey) ist das O(G^2)
pro Neuaufbau. `FilteringGroup.Count`/`IsEmpty` enumerieren zusaetzlich alle Mitglieder und
wenden pro Element `mTree.PassesFilter` an (verkettete Prädikate).

### U4b - Ist der Baum inkl. Berechtigungen gecacht? (Zwischenbefund, important)
- **Ja, clientseitig.** `DatabaseGroupStore.GetTree` (`AutomateAppCore/Groups/DatabaseGroupStore.cs`)
  laedt ueber `app.gSv.GetTree(tp, ca)` den Rohtree; `clsServer.GetTree`
  (`AutomateAppCore/clsServer.cs:33359 ff.) erzeugt dabei je Gruppe und je Mitglied ein
  vollstaendiges Objekt mit gesetzten `Permissions` (`item.Value.a.Permissions =
  GetEffectiveMemberPermissions(...)`). Das Ergebnis liegt danach als `GroupTree` -> `Group` ->
  `GroupMember` **vollstaendig im Speicher** - inklusive effektiver Rechte, Icons und lokalen
  Namen.
- **Die Filterung selbst ist daher DB-frei.** `GroupTreeControl.aps()` ruft **keinen** Server, kein
  `GetTree`, keine Rechteberechnung auf - nur lokale Cache-Invalidierung, Klonen, Suchen, Prune,
  ExpandAll.
- **Die DB-Kosten entstehen beim Reload**, nicht beim Tippen: `ctlDevelopView.pa()` ->
  `gtGroups.Clear()` -> `qa()/qb()` -> `GetTree(..., fullReload: true)` -> alle Rechte neu.
  (`DatabaseGroupStore.GetRawTree` ignoriert `fullReload` praktisch, es wird immer neu geladen.)
  D.h. die teure Rechteberechnung (U6) ist ein **Reload**-Problem, nicht ein Filterproblem.
- **Konsequenz fuer die Massnahmen**: Der Filter kann vollstaendig auf dem bereits gecachten
  Modell arbeiten. Die Filter-UI-Kette (Klon/ExpandAll/Suchlauf) ist reine Client-Arbeit und
  laesst sich ohne Server-Roundtrip optimieren (Massnahmen A-E).

### U5 - Berechtigungen: DB-Roundtrips und Abhaengigkeit von der Baumgroesse (beim Reload)
Beim Baumaufbau setzt `clsServer.GetTree` (AutomateAppCore/clsServer.cs:33359 ff.) fuer jede
Gruppe und jedes Mitglied die effektiven Rechte:
- je Gruppe: `GetEffectiveGroupPermissionsForGroup` = **3 SQL-Abfragen** (`IsPool`,
  `GetRestrictedAncestorGroupId`, `GetActualGroupPermissions`)
- je Prozess/Objekt: `GetGroupsForProcess` (1 Abfrage) + je zugehoeriger Gruppe die
  Permission-Abfragen
- Daempfer nur, wenn `ICacheConfiguration.Enabled` ist (`mEffectiveGroupPermissionsCache`,
  `mProcessGroupsCache`)
`ProcessGroupMember.ImageKey` haengt an `Permissions.IsRestricted` (Schloss-Icon) -> bei jedem
Neuaufbau wird der Icon-Key je Knoten neu gesetzt. **Mehr Berechtigungen = mehr Gruppen/Rollen
= groesserer Baum + teurere Rechteauswertung** - daher der Zusammenhang, den Martin beobachtet.

### U6 - kulturabhaengiger Stringvergleich pro Knoten
`Contains(treeNode.Text, t, StringComparison.CurrentCultureIgnoreCase)` ist um ein Vielfaches
teurer als `OrdinalIgnoreCase` und liefert bei .NET-Framework/ICU zusaetzlich locale-spezifische
Ergebnisse (z. B. Turkish-I).

## Massnahmen (nach Aufwand/Risiko sortiert)

| # | Massnahme | Ort | Aufwand | Risiko | Wirkung |
|---|---|---|---|---|---|
| A | **Debounce**: Filter erst nach ~300 ms Ruhe anwenden | `FilterTextBox.FilterTextChanged` in `GroupTreeControl` | klein | sehr gering | hoch (Tastendruck-Kosten entfallen) |
| B | **Kein Klonen**: statt Klonen nur Sichtbarkeit umschalten bzw. gematchte Knoten-Liste halten | `FilterableTreeView.FilterByNode` | mittel | mittel | hoch |
| C | **`ExpandAll()` ersetzen** durch gezieltes Expandieren der Trefferpfade | `FilterableTreeView.FilterByNode` | klein | gering | hoch (Layout-Kosten) |
| D | **Match auf Daten statt auf `TreeNode.Text`** + `OrdinalIgnoreCase` | `GroupTreeControl.aps` / `FilterableTreeView` | klein | gering | mittel-hoch |
| E | **`ClearGroupCache()` nicht pro Tastendruck**, sondern nur bei Server-Refresh | `GroupTreeControl.aps` | klein | gering | hoch (verhindert O(G^2) + Rechte-Neu berechnung) |
| F | **Gruppe-Index**: `GetSourceGroup` per Dictionary statt `FindSubGroup`-DFS | `FilteringGroupTree` (AutomateAppCore) | mittel | mittel | hoch bei vielen Gruppen |
| G | **Rechteabfragen buendeln (Reload-Pfad)**: `IsPool` + Ancestor + Actual in einem Query-Set statt 3 Einzelabfragen | `clsServer.GetEffectiveGroupPermissionsForGroup` | mittel-hoch | mittel | mittel (wirkt bei Tree-Load, nicht beim Tippen) |
| H | **Filter im Modell statt im View**: `IFilteringGroupTree`/`FilteringGroup` (mit `GetFilteredView`, `PassesFilter`) fuer die eigentliche Auswahl nutzen und nur Treffer materialisieren | `GroupTreeControl` + `FilteringGroupTree` | hoch | hoch | sehr hoch (loest U4/U5 strukturell) |
|
| **Empfehlung**: A + C + D + E als erste Stufe (alle klein, gemeinsam patchbar in `AutomateUI.dll`/`AutomateControls.dll`).
| B und F als zweite Stufe. H als langfristige Loesung, falls die Baumgroesse weiter wächst. |

## Baum-/Filter-Aufbau (bestaetigt)
- `GroupTreeControl` haelt **mehrere** `IGroupTree`s (`mTrees`), fuegt aber deren Wurzeln in
  **denselben** TreeView (`tvGroups.Nodes`) ein (`AddTree`, `GroupTreeControl.cs:1606`).
- `ctlDevelopView.qa()` (Prozesse) und `qb()` (Objekte) fuellen beide denselben TreeView ->
  **ein TreeView, ein Filterfeld** (`cnk`), Prozesse und Objekte werden gemeinsam gefiltert.
- Daraus folgt fuer Fix 02: **eine** Property reicht (siehe `fix-02-...md`).

## Betroffene Assemblies fuer den Patch
| Assembly | Was |
|---|---|
| `AutomateControls.dll` | `FilterableTreeView` (Klon/ExpandAll/Traversierung), `TreeNodeSearcher`, `TreeNodeCloner`, `FilterTextBox` |
| `AutomateUI.dll` | `GroupTreeControl` (aps, ClearGroupCache, RefreshTreeFilter), `ctlDevelopView` |
| `AutomateAppCore.dll` | `FilteringGroup`, `FilteringGroupTree`, `IGroupExtensions`, `clsServer` (Rechte/Queries) |

## Messempfehlung (bevor gebaut wird)
- Log in `bp-patch.log` (unser Hook) die Dauer von `FilterByNode`, `ClearGroupCache` und `TreeState`
- Knotenzahl im Baum protokollieren (Tag der Root-Nodes)
- 3 Testfaelle: (a) 2.000 Prozesse / 10 Gruppen / 20 Rollen, (b) 10.000 Prozesse / 50 Gruppen,
  (c) 10.000 Prozesse / 200 Berechtigungsregeln
- Zielwerte: 1 Tastendruck < 100 ms sichtbar, Filterlauf < 300 ms, keine UI-Freeze > 1 s
### Ergaenzung (23.12.2026, nach dem Studio-Test)
- **Der optimierte Filterlauf gilt nur fuer den Studio-Baum.** Andere `GroupTreeControl`
  (Ressourcen, Warteschlangen im Studio, Control Room) bekommen das Originalverhalten
  (sofort filtern, Match auf `TreeNode.Text` mit `CurrentCultureIgnoreCase`,
  `ClearGroupCache` wie zuvor). Grund: der verzoegerte Filterlauf (Debounce) hat dort
  sichtbares Flackern in der rechten Seitenleiste ausgeloest.
  Erkennung ueber den Elternpfad: der Studio-Baum haengt in der `ctlDevelopView`
  (`splitPanel.Panel1`).
- `ClearGroupCache` wird im Originalpfad separat abgefangen - ein Fehler dort (Knoten ohne
  `IGroupMember`-Tag) darf den Filterlauf nicht abbrechen.
- Testfall TC-5 sichert das Originalverhalten fuer Baeume ausserhalb der Studio-View ab.