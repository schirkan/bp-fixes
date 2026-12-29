# Fix 08: Shift + Mausrad wechselt die Pages im Editor

Datum: 29.12.2026
Ziel: Blue Prism Enterprise 7.5.1
Feature-Flag: `fix08ShiftWheelTabSwitch` (Standard: an)

## 1. Anforderung

> "Neues feature: switch tabs mit [ctrl] + mouse wheel up/down."
>
> "Es geht hierbei auch um das editor fenster. Mit 'Tab' sind die pages im tabcontrol gemeint."
>
> "Tausche in den Tastenkombinationen strg und shift. Sodass zoom wieder unveraendert ist."

## 2. Analyse: die Belegung in Blue Prism 7.5.1

```csharp
// ctlProcessViewer.OnMouseWheel (Z. 4649)
if ((Control.ModifierKeys & Keys.Control) != 0)      // Strg  -> Zoom
    ZoomIn() / ZoomOut()
else if ((Control.ModifierKeys & Keys.Shift) != 0)    // Shift -> Kamera horizontal
    mProcess.SetCameraX(...)
else                                                  // ohne -> Kamera vertikal
    mProcess.SetCameraY(...)
```

Strg + Mausrad war also **nicht** unbelegt - es war der Zoom. Die Anforderung
"Zoom unveraendert" bedeutet deshalb: der Zoom bleibt auf Strg, der Seitenwechsel
wandert auf Shift.

## 3. Zielbelegung

| Eingabe | Wirkung |
|---------|---------|
| **Strg + Mausrad** | **Zoom - unveraendert**, der Originalpfad (`ctlProcessViewer.OnMouseWheel`) bleibt unangetastet |
| **Shift + Mausrad** | Seitenwechsel: im Editor die **Pages im Tabcontrol** (`tcPages`), im Hauptfenster die Tabs (`tcModuleSwitcher`) |
| **Alt + Mausrad** | Kamera horizontal im Editor-Canvas (die urspruengliche Shift-Belegung) |
| Mausrad | Kamera vertikal (unveraendert) |

## 4. Umsetzung

Hook `ShortcutHooks.EnableShiftWheelTabSwitch(object form)` in `AutomateUI.frmApplication.OnShown`
(`injectHook`, Position `start`). Der Hook registriert einen `IMessageFilter`:

- `PreFilterMessage` sieht `WM_MOUSEWHEEL` (0x020A), **bevor** die Controls sie bearbeiten.
- `true` = Nachricht wird geschluckt (das Control sieht sie nicht mehr), `false` = normal weiter.
- **Bei Strg liefert der Filter `false` zurueck** - damit laeuft der Original-Zoom unveraendert
  ueber `ctlProcessViewer.OnMouseWheel`. Der Filter fasst den Zoom also gar nicht an.
- Ohne Modifikator wird die Nachricht durchgelassen (Kamera vertikal bleibt Original).
- Kombinationen (Strg+Shift, Strg+Alt, Shift+Alt) werden durchgelassen.
- Die Bildschirmkoordinaten stehen im LParam; damit wird das Editorfenster (`frmProcess`)
  unter dem Mauszeiger bestimmt - auch wenn der Editor ein MDI-Kind ist
  (`RectangleToScreen(ClientRectangle)`).

### Seitenwechsel im Editor

```csharp
var viewer = GetMember(editor, "mProcessViewer");   // ctlProcessViewer
var tabs  = GetMember(viewer, "tcPages") as TabControl;
var page  = tabs.TabPages[next];
Guid guid = Guid.TryParse(page.Name) ? parsed : Guid.Empty;
InvokeSelectTabByGuid(viewer, guid);               // private Methode des Viewers
InvokeSetActiveSubSheet(process, guid);            // aktive Seite im Prozess
```

`SelectTabByGuid` loest `tcPages_SelectedIndexChanged` aus - damit laeuft die
Original-Logik des Viewers: aktive Seite im Prozess setzen, Startparameter aktivieren,
Auswahl im Combo `cmbTabSelector` nachziehen, Ansicht neu zeichnen.

### Kamera horizontal

`mProcess.SetCameraX` ueber die public Property `Process`; Schrittweite wie im
Original: `1.4 * ciGridSize` (= 21 bei `ciGridSize = 15`).

## 5. Konfiguration

```json
"editorShortcuts": {
  "shiftWheelSwitchesTabs": true,
  "shiftWheelSwitchesEditorPages": true,
  "altWheelCameraHorizontal": true
}
```

Der Zoom hat bewusst **keinen** Schalter - er ist Originalverhalten.

## 6. Verifikation

- Build: 0 Fehler / 0 Warnungen.
- Patch-Apply: 22 Regeln, Hook-Meldung
  `injectHook AutomateUI.frmApplication.OnShown -> ShortcutHooks.EnableShiftWheelTabSwitch (start, this)`.
- Rauchtest: `IL von OnShown enthaelt den Hook-Aufruf` und `JIT-Compile von OnShown erfolgreich`.
- UIA-Test `TestShiftWheelTabSwitch`: Cursor auf die Tab-Leiste, Shift halten, Mausrad
  ausloesen; der gewaehlte Tab wird vor/nachher verglichen.

## 7. Offen

- Der GUI-Nachweis im echten Editor steht aus (der UIA-Automat oeffnet den Process Studio in
  dieser Installation nicht).
- Logzeile im Betrieb: `Shortcut.Seitenwechsel per Shift+Mausrad -> Page n von m`.
