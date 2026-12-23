# Fix 02 - Filter im Studio-Treeview intern merken (Analyse)

Status: **nur Analyse**, noch kein Bau.

## Ausgangslage (belegt)

- Der Filtertext existiert nur als Control-Zustand: `GroupTreeControl._txtFilter` (`FilterTextBox`,
  `AutomateUI/GroupTreeControl.cs:334`), zusaetzlich das Flag `mIsFiltered` (`GroupTreeControl.cs:368`).
- Es gibt **keine Persistenz**: `GroupTreeControl.aps(text)` (`GroupTreeControl.cs:2400`) wertet den
  Text nur aus; `RefreshTreeFilter()` (`:2386`) ruft `aps(cnk.Text)` auf; `ApplyEmptyFilter()`
  (`:2391`) leert ihn. Der Text wird nirgends gespeichert.
- Beim Neuaufbau des Studio-Tabs wird der Control neu erzeugt (`ctlDevelopView` + `GroupTreeControl`),
  damit ist der Filtertext verloren. Verwandte Stelle: `ctlDevelopView.pa()` macht
  `gtGroups.ApplyEmptyFilter()` -> `gtGroups.Clear(...)` -> Neuaufbau -> `gtGroups.RefreshTreeFilter()`,
  d. h. BP versucht bereits, einen aktiven Filter ueber einen Refresh hinweg zu erhalten - aber nur
  solange dieselbe Control-Instanz lebt.
- Es gibt zwar **zwei Datenquellen** (Prozesse und Objekte, `ctlDevelopView.qa()`/`qb()` mit
  `GroupTreeType.Processes` bzw. `GroupTreeType.Objects`), aber **einen TreeView und ein
  Filterfeld**: `GroupTreeControl.AddTree` (`:1606`) fuegt die Wurzeln beider Baeume in denselben
  TreeView (`tvGroups.Nodes`), gefiltert wird ueber das eine `FilterTextBox` (`cnk`).
  -> **Es genuegt genau eine Property** (Bestaetigung Martin, 23.12.2026).

## Zielbild
Beim Verlassen und Wiedereinsteigen in den Studio-Tab (und optional nach einem Neustart der
Blue Prism) ist die zuletzt verwendete Filtereinstellung wieder aktiv - inklusive der Auswahl
des gefilterten Elements, damit man exakt dort weitermacht, wo man war.

## Persistenzoptionen (bewertet)

| Variante | Ablage | Gueltig ueber | Aufwand | Bemerkung |
|---|---|---|---|---|
| **A: `UserConfig` (BP-Standard, empfohlen)** | `BluePrism.AutomateAppCore.UserConfig` (XML, pro Benutzer unter `%APPDATA%\\<Blue Prism>\\<Automate>`, Registry-Override `HKCU\\SOFTWARE\\Blue Prism Limited\\Automate\\ConfigLocation`) | App-Neustart | klein | BP pflegt das Muster bereits: Properties mit Auto-Save (`TrySave`) z. B. `SelectedConnectionName`, `SelectedLocale`. Kein Schema-/DB-Eingriff. |
| B: Registry `HKCU` | eigener Key unter `Blue Prism Limited` | Neustart | klein | einfach, aber ausserhalb des BP-Konfigurationsmodells; problematisch bei Service-/Roaming-Profilen |
| C: eigene Datei im Benutzerprofil | `%APPDATA%\\<Blue Prism>\\studio-tree-filter.json` | Neustart | klein | flexibel, aber ausserhalb der BP-Konvention |
| D: nur sessionintern (statisches Feld) | Prozessspeicher | Tab-Wechsel | sehr klein | loest nur den Tab-Wechsel, nicht den Neustart |
| E: DB-Tabelle | neue Tabelle in der BP-DB | dauerhaft | hoch | **nicht empfohlen**: Schema-Aenderung an der BP-DB, Update-/Support-Risiko |

## Empfohlene Umsetzung (Variante A)

1. In `BluePrism.AutomateAppCore.UserConfig` **eine** Property ergaenzen (mit Auto-Save):
   - `StudioTreeFilter` (string) - gilt fuer Prozess- **und** Objektwurzel gemeinsam
   - optional `StudioTreeSelectedMemberId` (Guid) fuer die Auswahl

2. In `AutomateUI.GroupTreeControl`:
   - beim Aufbau des Baums (`UpdateView`/`RefreshTreeFilter`) den gespeicherten Text laden,
     `cnk.Text` setzen und `aps(text)` ausfuehren,
   - bei jeder Nutzereingabe (`aps`) den Text zurueckschreiben,
   - Auswahl: bei Node-Auswahl die Member-ID sichern und beim Neuaufbau wiederherstellen
     (Vorbild: `ctlApplicationExplorer.mLastSelectedElement` + `LoadApplicationDefinition` in
     `AutomateUI/ctlApplicationExplorer.cs` - dort wird die zuletzt gewaehlte Element-ID bereits
     statisch gehalten und nach dem Neuaufbau wiederhergestellt; Muster direkt wiederverwendbar)
3. Zugriffsweg: `Options.Instance.UserConfig` (in `BluePrism.AutomateAppCore.Options` als
   `mUserConfig` vom Typ `UserConfig` gehalten, `Init(IConfigLocator)`).

## Fallstricke
- **Ein Filter, zwei Wurzeln**: die Property gilt fuer beide (Prozesse + Objekte) - das entspricht
  dem Verhalten des einen Filterfeldes.
- **Kontext (optional)**: Der Filter koennte pro Verbindung (Server/Datenbank) getrennt werden,
  sonst erscheint auf einem anderen System ein Filter, der dort nichts findet. Fuer den ersten
  Schritt reicht eine Property global pro Benutzer.
- **Leerer Filter** ist der Normalfall und muss den gespeicherten Wert wieder loeschen.
- **Zuruecksetzen**: der Filter-Clear-Button des `FilterTextBox` muss den gespeicherten Wert
  ebenfalls leeren (`ClearTreeFilter()` -> `cnk.Clear()` -> Persistenz aktualisieren).
- **Berechtigungen**: ein gespeicherter Filter zeigt nur Eintraege, die der angemeldete Benutzer
  sehen darf - die Sichtbarkeit wird weiterhin ueber `HasViewPermission` gefiltert, der
  gespeicherte Text aendert daran nichts.
- **Update-Tauglichkeit**: der Patch muss pruefen, ob die Zielmethode in der installierten Version
  noch identisch ist (Signatur/Hash), sonst greift er nicht.

## Betroffene Assemblies
| Assembly | Datei/Typ |
|---|---|
| `AutomateAppCore.dll` | `BluePrism.AutomateAppCore.UserConfig` (neue Properties), `Options` |
| `AutomateUI.dll` | `AutomateUI.GroupTreeControl` (Speichern/Laden, `aps`, `RefreshTreeFilter`), `ctlApplicationExplorer` (Muster fuer Auswahl) |