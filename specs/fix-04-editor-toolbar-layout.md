# Fix 04 (Analyse): Toolbar-Anordnung im Prozess-/Objekt-Editor

Analysedatum: 25.12.2026
Ziel: Blue Prism Enterprise 7.5.1 (Build 7.5.1.18099)

## 1. Wo die Toolbars ueberhaupt liegen

Der Editor ist nicht das Studio-Hauptfenster, sondern ein eigenes Fenster
(`frmProcess` in `AutomateUI`, Klasse `frmForm`). Es wird als MDI-Kind
geoeffnet. Alle Toolbars haengen in einem `ToolStripContainer` (`toolstripCont`)
mit vier `ToolStripPanel`-Bereichen (Top/Bottom/Left/Right).

Anordnung laut Designer (`AutomateUI.frmProcess.resources`):

| Toolbar                | Panel              | Designer-Position |
|------------------------|--------------------|-------------------|
| `mnuMain` (Menueleiste)| TopToolStripPanel | (0, 3)            |
| `toolstripStandard`    | TopToolStripPanel | (4, 44)           |
| `toolstripFont`        | TopToolStripPanel | (364, 44)        |
| `toolstripDebug`       | TopToolStripPanel | (4, 74)           |
| `toolstripSearch`      | TopToolStripPanel | (533, 74)         |
| `toolstripTools`       | LeftToolStripPanel| (0, 4)            |
| `stsBar` (Statuszeile) | BottomToolStripPanel | (0, 0)        |

Die Y-Werte 44 und 74 zeigen: **zwei Zeilen sind von Haus aus beabsichtigt**
(Standard+Font in Zeile 1, Debug+Search in Zeile 2).

## 2. Wie die Anordnung initial gesetzt wird

Nach `InitializeComponent()` laeuft im Konstruktor `EnforceToolbarOrder()`:

```
toolstripStandard.Location = new Point(0, toolstripStandard.Location.Y);
toolstripFont.Location     = new Point(toolstripStandard.Width, toolstripFont.Location.Y);
toolstripDebug.Location    = new Point(0, toolstripDebug.Location.Y);
toolstripSearch.Location   = new Point(toolstripDebug.Width, toolstripSearch.Location.Y);
```

Es werden also nur die X-Werte gesetzt, die Y-Werte bleiben aus dem Designer.
Ergebnis: Standard und Font in Zeile 1 nebeneinander, Debug und Search in
Zeile 2 nebeneinander, jeweils linksbuendig. Das ist eine deterministische
Startanordnung.

Wichtig: `TopToolStripPanel` hat `Orientation = Horizontal`. Der
ToolStripPanel-Layoutalgorithmus gruppiert die Kinder nach ihren Y-Koordinaten
in Zeilen und bricht bei zu geringer Breiche in weitere Zeilen um. Das ist der
Mechanismus hinter "ueber mehrere Zeilen verteilt": wird das Editorfenster
schmaler, wandern Standard/Font/Debug/Search in weitere Zeilen. Das ist
WinForms-Verhalten, kein Blue-Prism-Bug.

## 3. Gibt es eine Persistenzschicht? - Ja, sie ist aber per Default AUS

### 3.1 Speicherort

Tabelle `BPAToolPosition` in der Blue-Prism-Datenbank:

| Spalte      | Typ             | Bedeutung                          |
|-------------|-----------------|------------------------------------|
| `UserID`    | uniqueidentifier | Benutzer                          |
| `Name`      | nvarchar(100)   | Name der Toolbar                   |
| `Position`  | nchar(1)        | Dock: 't'/'b'/'l'/'r'              |
| `X`         | int             | X-Position im Panel                 |
| `Y`         | int             | Y-Position im Panel                 |
| `Mode`      | nchar(1)        | 'p' = Prozess-Studio, 'o' = Objekt-Studio |
| `Visible`   | bit             | Sichtbarkeit                       |

Lesen (`clsServer.GetToolStripPositions`):
```sql
select p.name, p.position, p.x, p.y, p.visible
from BPAToolPosition p
where p.userid = @userid and p.mode = @mode
order by p.y, p.x
```
Schreiben (`clsServer.SetToolStripPositions`): pro Toolbar ein
`delete` + `insert` in einer Transaktion.

### 3.2 Zwei User-Prefs steuern das Verhalten

- `studio.tools.save-positions`  ("Remember tool positions", Tools-Menue)
- `studio.tools.lock-positions`  ("Lock toolbar positions", Tools-Menue)

Bool-Prefs liegen in `BPAPref` (Name/ID) + `BPAIntegerPref` (Wert).
Beide Namen sind in dieser Installation **nicht** in `BPAPref` vorhanden, also
greifen die Defaults aus dem Code:

```csharp
// UpdateToolStripPositioning()
bool pref = app.gSv.GetPref("studio.tools.lock-positions", defaultValue: true);
bool pref2 = app.gSv.GetPref("studio.tools.save-positions", defaultValue: false);
if (!pref2) { return; }   // <- kein Restore ohne die Option
```

und

```csharp
// SaveToolStripPositions()
if (DesignMode || !mProcessViewer.ModeIsEditable() || !mnuToolsSavePositions.Checked) { return; }
```

**Damit ist der Auslieferungszustand: Positionen werden weder gespeichert noch
wiederhergestellt** - und zugleich sind die Toolbars ueber `GripStyle.Hidden`
gegen Verschieben gesperrt (`UpdateToolStripLocking()`, Default `true`).

Das deckt sich mit dem Datenbankbefund: `BPAToolPosition` ist leer, es wurde
also nie eine Position gespeichert.

### 3.3 Ablauf des Persistenzpfads

- Restore: `frmProcess.OnShown` -> `UpdateToolStripPositioning()`
- Save:    `frmProcess_Closing`  -> `SaveToolStripPositions()`
  (nur wenn `ModeIsEditable()`, also nicht in Preview/Debug)

## 4. Befunde, die "durcheinander" und "ausgeblendet" erklaeren

### B1 - Sichtbarkeit wird dauerhaft persistiert (erklaert "ausgeblendet")
Der gespeicherte `visible`-Wert wird beim Restore unveraendert uebernommen:

```csharp
value2.Visible = item4.Visible && !mHiddenToolStrips.Contains(value2);
((ToolStripMenuItem)value2.Tag).Checked = value2.Visible;
```

Wer im Tools-Menue einmal eine Toolbar abwaehlt (oder "Hide all" nutzt), hat sie
danach dauerhaft weg - auch in folgenden Sitzungen. Der Menue-Haken wird
passend mitgesetzt, sodass der Zustand konsistent wirkt, aber nicht
zuruecksetzbar ist (kein "zuruecksetzen"-Eintrag im Menue).

### B2 - Fehler im Restorepfad laesst Toolbars verschwinden
`GetToolStripPanelFromDock()` kann `null` liefern. Dann wirft
`toolStripPanelFromDock.BeginInit()` eine `NullReferenceException`. Der
`catch` zeigt nur eine Meldung - aber die Toolbars wurden vorher bereits aus
ihren Panels entfernt und werden **nicht** wieder eingefuegt. Ergebnis:
Toolbars fehlen komplett, bis das Fenster neu geoeffnet wird.

### B3 - Restore zieht Toolbars in das Top-Panel
Was nicht in den gespeicherten Positionen steckt, landet ueber
`toolstripCont.TopToolStripPanel.Join(value3, value3.Location)` immer im
Top-Panel - unabhaengig davon, wo es vorher war. Nur `toolstripTools`
(Left-Panel) ist von dem betroffen, weil es gar nicht in `mToolStrips` steht.

### B4 - Sortierung nutzt die aktuelle statt der gespeicherten Position
`ToolstripComparer.Compare()` vergleicht `mOwner.mToolStrips[a].Location`
- also die Designer-Position, nicht die aus der DB. Die Reihenfolge beim
Restore haengt damit an der Fenstergroesse beim Speichern.

### B5 - Gespeicherte X/Y sind fensterabhaengig
Die Positionen sind Pixelkoordinaten im Panel. Wurde auf einem breiten
Monitor gespeichert und auf einem schmalen geoeffnet, stimmen die Werte nicht
mehr - der ToolStripPanel-Layoutalgorithmus rechnet daraus Zeilen und Spalten.
Das ist die wahrscheinlichste Ursache fuer "voellig durcheinander".

### B6 - `clsUIElementPosition.Visible` - Setter ist defekt (latent)
```csharp
public bool Visible
{
    get { return mVisible; }
    set { mVisible = true; }   // ignoriert den zugewiesenen Wert
}
```
Der Konstruktor setzt das Feld direkt, deshalb greift der Fehler im
Analyze-Pfad nicht. Er ist aber eine Falle fuer jeden, der die Klasse
verwendet.

## 5. Vorschlaege zur Behebung

### F1 - Persistenz standardmaessig aktivieren (kleinster Eingriff)
`studio.tools.save-positions` fuer den Benutzer auf 1 setzen, damit Restore
und Save greifen. Dann greift die vorhandene, funktionierende Schicht.

### F2 - "Reset" fuer die Toolbar-Anordnung anbieten
Im Tools-Menue einen Eintrag "Reset toolbar positions" ergaenzen, der die
Zeilen aus `BPAToolPosition` fuer den aktuellen User/Modus loescht und die
Designer-Anordnung wiederherstellt. Loest sowohl B1 (ausgeblendet) als auch
B5 (durcheinander) fuer den Anwender.

### F3 - Speichern auch im nicht-editierbaren Modus erlauben
`SaveToolStripPositions()` sollte nicht von `ModeIsEditable()` abhaengen -
die Positionen sind reine Fensteranordnung, nicht Prozessinhalt.

### F4 - Restore absichern (B2)
Den `catch`-Zweig so umbauen, dass die Toolbars in jedem Fall wieder in ihre
Panels gesetzt werden (z.B. `finally` mit Ruecksetzung auf `TopToolStripPanel`).

### F5 - Speichern von Fenstergroesse unabhaengig machen (B5)
Statt Pixelkoordinaten die Reihenfolge und den Dock-Style speichern und die
Position neu berechnen - oder beim Restore die X-Position auf die aktuelle
Panelbreite beschneiden.

### F6 - `Visible`-Flag nur sessionweise nutzen
Sichtbarkeit nicht dauerhaft speichern, sondern beim Restore immer auf `true`
setzen und die Menue-Haken aus dem aktuellen Zustand ableiten. Versteckt
wird dann nur noch die Ausblendung, die der View-Modus braucht
(`mHiddenToolStrips`).

### F7 - `clsUIElementPosition.Visible`-Setter korrigieren
`set { mVisible = value; }` statt `set { mVisible = true; }`.

## 6. Offene Punkte

- Welche der Ursachen bei Martin konkret zutrifft, laesst sich nur am echten
  Editorfenster beobachten (Einloggen, Prozess oeffnen, Tools-Menue pruefen,
  `BPAToolPosition` beobachten).
- Ob die Aenderung am Zielsystem (BP 7.5.1 ohne DLL im Anwendungsverzeichnis)
  per Runtime-Patch moeglich ist: `frmProcess` liegt in `AutomateUI.dll`,
  die Restore-/Save-Logik ist in derselben Assembly (`AutomateUI`) und der
  Datenbankzugriff in `AutomateAppCore.dll`. Ein Hook auf
  `frmProcess.UpdateToolStripPositioning` und `frmProcess.SaveToolStripPositions`
  reicht fuer F1/F2/F3/F4/F6.
- `clsUIElementPosition` liegt in `AutomateAppCore.dll` - F7 waere dort
  zu patchen (oder zur Laufzeit per Reflection korrigiert).

<!-- project: path:C:\Users\Admin\.openclaw\workspace\projects\bp-fixes -->


## 7. Nachtrag (25.12.2026, zweite Analyse-Runde): tatsaechliche Zeilenstruktur

Die Designer-Resources wurden jetzt vollstaendig ausgewertet (BinaryFormatter-
Deserialisierung der `AutomateUI.frmProcess.resx`, nicht nur Positionsangaben):

| Element            | Panel              | Dock | Location        | Size (W x H)      |
|--------------------|--------------------|------|-----------------|-------------------|
| `mnuMain`          | Top                | None | (0, 3)          | Menueleiste       |
| `toolstripStandard` | Top                | None | (4, 44)         | 432 x 28          |
| `toolstripFont`     | Top                | None | (364, 44)       | 314 x 28          |
| `toolstripDebug`    | Top                | None | (4, 74)         | 648 x 27          |
| `toolstripSearch`   | Top                | None | (533, 74)       | 427 x 28          |
| `toolstripTools`    | Left               | None | (0, 4)          | 122 x 561         |
| `stsBar`            | Bottom             | None | (0, 0)          | Statuszeile        |
| `SkillsToolbarPanel`| ContentPanel       | **Right** | (886, 0) | 0 x 565          |

TopToolStripPanel: `MaximumSize = {Width=0, Height=250}`.

### 7.1 Die Toolbars im Top-Panel sind bewusst ueber Y verteilt - das ist der Normalfall
Ein horizontales `ToolStripPanel` gruppiert seine Kinder nach den Y-Koordinaten
in **Zeilen**. Die Y-Werte 3 / 44 / 74 bilden daher genau **drei Bänder** ab:

1. Zeile 1 (Y=3): die Menueleiste `mnuMain`
2. Zeile 2 (Y=44): Standard + Font
3. Zeile 3 (Y=74): Debug + Search

Die Werkseinstellung ist also "mehrere Toolbars oben ueber mehrere Zeilen
verteilt" - **das ist so gewollt**, nicht der Fehler. `EnforceToolbarOrder()`
bestaetigt das: es ordnet nur innerhalb einer Zeile die X-Werte
(`toolstripFont.X = toolstripStandard.Width`), die Y-Werte (und damit die
Zeilenzuordnung) bleiben unangetastet.

### 7.2 Die Zeile Debug + Search ist breiter als das Panel
`toolstripDebug` (648 px) + `toolstripSearch` (427 px) = 1075 px, das
Top-Panel ist aber hoechstens so breit wie das ContentPanel (886 px) abzueglich
der linken Toolbox (122 px) = ca. 764 px. Zeile 3 passt damit **nicht** in
eine Zeile und der Panel-Layoutalgorithmus muss umbrechen/wrappen. Das ist die
wahrscheinlichste Erklaerung dafuer, dass die Zeilen in der Praxis weiter
aufgesplittert erscheinen als im Designer.

### 7.3 Nur vier Toolbars werden ueberhaupt persistiert
`mToolStrips` wird mit genau vier Eintraegen aufgebaut:

```csharp
ToolStrip[] array = new ToolStrip[4] { toolstripStandard, toolstripFont, toolstripDebug, toolstripSearch };
```

Die senkrechte Toolbox `toolstripTools` (29 Buttons, Left-Panel) ist **nicht**
darin. Folge:
- `SaveToolStripPositions()` iteriert ueber `mToolStrips.Values` -> die
  Toolbox wird nie gespeichert (Position **und** Sichtbarkeit).
- Beim Restore werden nur Controls mit passendem Namen aus den Panels entfernt;
  die Toolbox bleibt unangetastet im Left-Panel.
- Der Menuepunkt "Tools" im Tools-Menue schaltet die Toolbox trotzdem
  sichtbar/unsichtbar - dieser Zustand ist aber **nicht** persistiert.

### 7.4 Die Skills-Toolbar ist eine fuenfte, komplett separate Toolbar-Region
`SkillsToolbarPanel` ist **kein** ToolStrip, sondern ein normales `Panel`
mit `Dock = Right` im ContentPanel, das einen WPF-`SkillsToolbar` ueber einen
`ElementHost` beherbergt. Ihre Sichtbarkeit haengt an
`SkillToolbarVisiblityToolStripMenuItem`:

```csharp
// Laufzeit, beim Laden des Prozesses:
SkillToolbarVisiblityToolStripMenuItem.Checked = skillModel.HasSkills;
// CheckedChanged-Handler:
SkillsToolbarPanel.Visible = SkillToolbarVisiblityToolStripMenuItem.Checked;
```

Das heisst: die Skills-Leiste erscheint bzw. verschwindet **je nach Prozess**
(hat der Prozess Skills oder nicht), und eine manuelle Umschaltung wird beim
naechsten Oeffnen durch `skillModel.HasSkills` ueberschrieben. Sie ist auch
**nicht** Teil von `BPAToolPosition`. Das ist eine eigenstaendige, bisher
nicht betrachtete Ursache fuer "die Toolbars sind jedes Mal anders".

### 7.5 Praezisierung zu B2
`GetToolStripPanelFromDock()` liefert nur dann `null`, wenn kein Panel mit
passendem `Dock` existiert. Da `CharToDock()` jeden unbekannten Char auf
`Top` abbildet und `ToolStripContainer` seine vier Panels intern auf
Top/Bottom/Left/Right dockt, ist der `null`-Pfad praktisch nicht erreichbar.
B2 bleibt als Robustheitsrisiko stehen (Fehlerbehandlung), ist aber nicht die
wahrscheinlichste Ursache.

## 8. Konsequenzen fuer die Behebung

- Die "mehreren Zeilen" sind **kein Bug** und muessen nicht "repariert" werden.
  Ein Fix, der die Toolbars in eine Zeile zwingt, waere die falsche Richtung.
- Das eigentliche Problem bleibt: die Anordnung wird nicht persistiert (Default
  aus), sie ist fensterabhaengig (B5), sie wird beim Restore mit gespeicherten
  Pixelkoordinaten rekonstruiert (B4/B5) und die Sichtbarkeit wird mit
  gespeichert (B1).
- **F8 (neu)**: `SkillsToolbarPanel` und die linke Toolbox (`toolstripTools`)
  von der Toolbar-Persistenz ausklammern bzw. ihr Zustand bewusst nur
  sessionweise behandeln - sonst schreibt man Zustand in die DB, der beim
  naechsten Oeffnen sofort ueberschrieben wird.
- **F9 (neu)**: Beim Restore die Y-Werte auf die tatsaechliche Zeilenzahl
  normalisieren (z. B. Y = Zeilenindex * Zeilenhoehe) statt absolute Pixel zu
  uebernehmen. Damit waere die Anordnung auch nach einem Wechsel der
  Bildschirmaufloesung stabil, und die Breite der Zeile Debug+Search (1075 px)
  wuerde als Umbruch behandelt, statt als "durcheinander".


## 9. Umsetzung (Fix 04): neue Initialisierung der Editor-Toolbars

Umsetzungsdatum: 25.12.2026

### 9.1 Vorgaben von Martin

- Die **linke Toolbar** (`toolstripTools`) macht nie Probleme und soll **immer
  sichtbar** sein.
  - **Zurueckgenommen am 25.12.2026**: die linke Werkzeugpalette wird nicht mehr
    erzwungen - Blue Prism steuert ihre Sichtbarkeit selbst.
- Die **rechte Leiste** `SkillsToolbarPanel` braucht keiner und soll **initial
  immer ausgeblendet** werden.
- Die **neue Initialisierung** soll ihre Default-Werte aus einer **Config-Datei
  neben dem Script** beziehen.

### 9.2 Eingriffspunkt

`frmProcess.OnShown`:

```csharp
protected override void OnShown(EventArgs e)
{
    base.OnShown(e);
    UpdateToolStripPositioning();   // <- Restore der gespeicherten Positionen (falls aktiv)
}
```

Der Hook laeuft per `injectHook` **nach** `UpdateToolStripPositioning()`
(Position `aftercall`). Damit gewinnen die Vorgaben aus der Config gegenueber
gespeicherten Positionen - die "neue Initialisierung" ist damit auch dann
stabil, wenn jemand die Blue-Prism-Option "Remember tool positions" aktiviert
hat.

### 9.3 Regel

```json
{
  "targetAssembly": "AutomateUI",
  "typeName": "AutomateUI.frmProcess",
  "methodName": "OnShown",
  "action": "injectHook",
  "hookType": "BpPatch.Runtime.Plugin.EditorToolbarLayout",
  "hookMethod": "ApplyLayout",
  "hookArgument": "this",
  "hookPosition": "aftercall",
  "hookAfterMethod": "UpdateToolStripPositioning",
  "feature": "fix04EditorToolbarLayout"
}
```

### 9.4 Der Hook `EditorToolbarLayout.ApplyLayout(object form)`

Schritt 1 - **linke Werkzeugpalette**: **nicht angefasst** (siehe 9.1).
`toolstripTools` bleibt, wie Blue Prism es einrichtet: im `LeftToolStripPanel`,
bei Bedarf in `mHiddenToolStrips` ( Modi Preview, Debug, AdHoc) und umschaltbar
ueber den Menuepunkt "Tools > Tools". Der Config-Schluessel
`editorToolbars.toolsToolboxVisible` wurde entfernt.

Schritt 2 - **Skills-Leiste initial ausgeblendet**:
`SkillToolbarVisiblityToolStripMenuItem.Checked` wird auf `false` gesetzt (das
loest das `CheckedChanged`-Ereignis aus, das `SkillsToolbarPanel.Visible` setzt)
und `SkillsToolbarPanel.Visible` wird zusaetzlich direkt gesetzt. Die Leiste
kann damit weiterhin manuell eingeblendet werden - nur der Ausgangszustand
aendert sich.

Schritt 3 - **obere Toolbars**:
Positionen gemaess `editorToolbars.rows` aus der zentralen Config (Default:
Standard+Font in Zeile 1 (y=44), Debug+Search in Zeile 2 (y=74), x wie in den
Designer-Resources), Sichtbarkeit gemaess `standardVisible`/`fontVisible`/
`debugVisible`/`searchVisible`.

Alle Werte kommen aus `bp-patch.config.json` (siehe
`specs/central-config-feature-flags.md`); `applyLayout: false` laesst die
Positionen unangetastet und aendert nur die Sichtbarkeit.

### 9.5 Verifikation

- Statisch: `BpPatch.Test --smoke` - IL von `frmProcess.OnShown` enthaelt den
  Hook-Aufruf, JIT-Compile erfolgreich.
- Laufzeit (UIA-Test, interaktive Sitzung): Editorfenster im Studio oeffnen;
  erwartete Logzeile `EditorLayout.Anordnung gesetzt: ...`.
  **Stand 25.12.2026**: Der Editor-Teil des UI-Tests ist implementiert
  (`BpPatch.UiaTest --editor-only`), kann den Process Studio aber nicht
  oeffnen (siehe Fix-05-Spec) - der Nachweis erfolgt manuell.

### 9.6 Bewusst nicht umgesetzt

- Die von Blue Prism angebotene Toolbar-Persistenz (`BPAToolPosition`) bleibt
  unberuehrt - die neuen Defaults sind bewusst "sessionweise" und schlagen
  gespeicherte Positionen.
- `mToolStrips` (Persistenz der vier Top-Toolbars) bleibt unveraendert; die
  Werkzeugpalette und die Skills-Leiste sind von der Blue-Prism-Persistenz
  ohnehin nicht erfasst (Befund F8 aus der Analyse).
