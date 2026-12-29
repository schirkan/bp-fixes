# Fix 08: Strg + Mausrad wechselt die Pages im Editor

Datum: 29.12.2026
Ziel: Blue Prism Enterprise 7.5.1
Feature-Flag: `fix08CtrlWheelTabSwitch` (Standard: an)

## 1. Anforderung

> "Neues feature: switch tabs mit [ctrl] + mouse wheel up/down.
> Aktuell solltes das unbelegt sein. Der zoom wird mit shift + mouse wheel geaendert. (Korrekt?)"
>
> "Es geht hierbei auch um das editor fenster. Mit 'Tab' sind die pages im tabcontrol gemeint."

Korrektur zur Annahme: Strg + Mausrad war **nicht** unbelegt. Im Prozess-/Objekt-Editor
belegt es der Zoom (`ctlProcessViewer.OnMouseWheel`, Z. 4649):

```csharp
if ((Control.ModifierKeys & Keys.Control) != 0)      // Strg -> Zoom
    ZoomIn() / ZoomOut()
else if ((Control.ModifierKeys & Keys.Shift) != 0)    // Shift -> Kamera horizontal
    mProcess.SetCameraX(...)
else                                                  // ohne -> Kamera vertikal
    mProcess.SetCameraY(...)
```

## 2. Zielbelegung nach dem Fix

| Eingabe | Wirkung |
|---------|---------|
| **Strg + Mausrad** | Seitenwechsel: im Editor die **Pages im Tabcontrol** (`tcPages`), im Hauptfenster die Tabs (`tcModuleSwitcher`) |
| **Shift + Mausrad** | Zoom im Editor-Canvas |
| **Alt + Mausrad** | Kamera horizontal im Editor-Canvas |
| Mausrad | Kamera vertikal (unveraendert) |

Damit entspricht die Bedienung der Erwartung: Strg wechselt die "Tabs", der Zoom liegt auf Shift.

## 3. Umsetzung

Hook `ShortcutHooks.EnableCtrlWheelTabSwitch(object form)` in `AutomateUI.frmApplication.OnShown`
(`injectHook`, Position `start`). Der Hook registriert einen `IMessageFilter`:

- `PreFilterMessage` sieht `WM_MOUSEWHEEL` (0x020A), **bevor** die Controls sie bearbeiten.
- `true` = Nachricht wird geschluckt (das Control sieht sie nicht mehr), `false` = normal weiter.
- Ohne Modifikator wird die Nachricht durchgelassen (Kamera vertikal bleibt Original).
- Die Bildschirmkoordinaten stehen im LParam; damit wird das Editorfenster (`frmProcess`)
  unter dem Mauszeiger bestimmt - auch wenn der Editor ein MDI-Kind ist
  (`RectangleToScreen(ClientRectangle)`).

### Seitenwechsel im Editor

```csharp
var viewer = GetMember(editor, "mProcessViewer");   // ctlProcessViewer
var tabs  = GetMember(viewer, "tcPages") as TabControl;
int next = ((current + step) % count + count) % count;
tabs.SelectedIndex = next;
```

Das Setzen von `SelectedIndex` loest `tcPages_SelectedIndexChanged` des Viewers aus - damit
laeuft die Original-Logik: aktive Seite im Prozess setzen (`mProcess.SetActiveSubSheet`),
Startparameter aktivieren (`UpdateStartParamsEnabled`), Auswahl im Combo `cmbTabSelector`
nachziehen (`SelectTabSelectorByGuid`) und die Ansicht neu zeichnen (`InvalidateView`).

### Zoom / Kamera

- Shift: `viewer.ZoomIn()` / `viewer.ZoomOut()` (public) - der bestehende Weg, damit Fix 07
  (Zoom gilt fuer alle Seiten) weiter greift.
- Alt: `mProcess.SetCameraX` ueber die public Property `Process`; Schrittweite wie im
  Original: `1.4 * ciGridSize` (= 21 bei `ciGridSize = 15`).

## 4. Konfiguration

```json
"editorShortcuts": {
  "ctrlWheelSwitchesTabs": true,
  "ctrlWheelSwitchesEditorPages": true,
  "shiftWheelZooms": true,
  "altWheelCameraHorizontal": true
}
```

Der Schluessel `ctrlWheelInCanvas` (Werte `zoom`/`tabs`/`ignore`) aus der ersten
Fassung entfaellt - er ist durch die drei getrennten Schalter ersetzt.

## 5. Verifikation

- Build: 0 Fehler / 0 Warnungen.
- Patch-Apply: 22 Regeln aus `patch.json`, davon 19 in AutomateUI; Hook-Meldung
  `injectHook AutomateUI.frmApplication.OnShown -> ShortcutHooks.EnableCtrlWheelTabSwitch (start, this)`.
- Rauchtest: `IL von OnShown enthaelt den Hook-Aufruf` und `JIT-Compile von OnShown erfolgreich`.
- UIA-Test `TestCtrlWheelTabSwitch` (in `src/BpPatch.UiaTest/Program.cs`): setzt den Cursor auf
  die Tab-Leiste, haelt Strg und loest ein Mausrad-Ereignis aus; der gewaehlte Tab wird
  vor/nachher verglichen.

## 6. Offen

- Der GUI-Nachweis im echten Editor steht aus (der UIA-Automat oeffnet den Process Studio in
  dieser Installation nicht).
- Zu pruefen: die Seitenwechsel-Logik im laufenden Editor (`Shortcut.Seitenwechsel per Strg+Mausrad -> Page n von m`).
