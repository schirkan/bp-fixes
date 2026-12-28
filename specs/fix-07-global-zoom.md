# Fix 07: ein Zoom gilt fuer alle Seiten

Datum: 29.12.2026
Ziel: Blue Prism Enterprise 7.5.1
Feature-Flag: `fix07GlobalZoom` (Standard: an)

## 1. Anforderung

> "Wenn ich auf einer seite den zoom einstelle, soll er fuer alle pages gelten."

Bisher galt ein Zoomwechsel nur fuer die **aktive** Seite (`BluePrismProcess.ZoomPercent`
verweist auf `ActiveSubSheet`). Nach dem Fix gilt der eingestellte Zoom fuer **alle Seiten**
des Prozesses - die Seiten unterscheiden sich im Zoom nicht mehr.

## 2. Analyse

Alle Zoomwechsel laufen durch `AutomateUI.ctlProcessViewer.DoZoom(int percent)` (Z. 6370):

`@``csharp
public void DoZoom(int percent)
{
    mProcess.ZoomPercent = percent;               // setzt NUR den aktiven Subsheet
    if (mobjParentForm is IProcessViewingForm processViewingForm)
    {
        processViewingForm.ZoomUpdate(percent);   // Anzeige in der Toolbar
    }
    InvalidateView();                             // neu zeichnen
}
`@``

Weitere Wege dorthin:

- `ZoomIn()` / `ZoomOut()` -> `DoZoom(mProcess.IncrementZoom())`
- `frmProcess.UpdateZoomPercent(string)` (Z. 12173) -> `mProcessViewer.DoZoom(result)`
  - aufgerufen aus der Zoom-Kombobox (`mZoomToolStrip_SelectedIndexChanged`),
    aus `mZoomToolStrip_KeyDown` und aus dem dynamischen Zoom-Eintrag (`zDyn`)

Damit ist `DoZoom` der einzige noetige Eingriffspunkt - alle Bedienwege sind abgedeckt.

## 3. Umsetzung

Hook `ZoomResetHooks.ApplyZoomToAllPages(object viewer)` in `DoZoom`,
Position `aftercall InvalidateView` (damit der neue Zoom der aktiven Seite bereits gesetzt ist):

1. Feature-Flag `fix07GlobalZoom` pruefen.
2. Den neuen Zoom der aktiven Seite aus dem Prozess lesen (`process.ZoomPercent`).
3. Diesen Zoom auf **alle** Seiten setzen (`ProcessSubSheet.ZoomPercent`).
4. Den Sitzungs-Zoom merken (fuer den XML-Schutz aus Fix 06).
5. `InvalidateView()` erneut aufrufen, damit alle Seiten den neuen Zoom zeigen.

Regel in `patches/fix-07-global-zoom/patch.json`:

`@``json
{
  "targetAssembly": "AutomateUI",
  "typeName": "AutomateUI.ctlProcessViewer",
  "methodName": "DoZoom",
  "action": "injectHook",
  "hookAssembly": "BpPatch.Runtime",
  "hookType": "BpPatch.Runtime.Plugin.ZoomResetHooks",
  "hookMethod": "ApplyZoomToAllPages",
  "hookArgument": "this",
  "hookPosition": "aftercall",
  "hookAfterMethod": "InvalidateView",
  "feature": "fix07GlobalZoom"
}
`@``

## 4. Zusammenspiel mit Fix 06

Fix 06 schuetzt das XML (der gespeicherte Zoom bleibt unveraendert) und setzt den Startzoom
auf 100 %. Fix 07 bestimmt, dass ein Zoomwechsel fuer alle Seiten gilt. Beide arbeiten auf
demselben Modellwert, sind aber getrennt abschaltbar:

- Fix 06 aus: Startzoom bleibt der gespeicherte XML-Wert, das XML wird unveraendert geschrieben.
- Fix 07 aus: ein Zoomwechsel gilt wieder nur fuer die aktive Seite.

## 5. Nebenwirkungen

- Der Zoom ist damit **nicht mehr pro Seite** unterscheidbar - das ist die gewuenschte Wirkung.
- Die **Kamera** bleibt pro Seite (sie ist eine Weltkoordinate und wird ohnehin auf den
  sichtbaren Bereich begrenzt).
- Der Zoom wird **nicht** ins XML geschrieben (Fix 06) - die Seiten behalten im XML ihre
  urspruenglichen Zoomwerte.

## 6. Verifikation

- Patch-Engine: `injectHook AutomateUI.ctlProcessViewer.DoZoom -> ZoomResetHooks.ApplyZoomToAllPages (aftercall InvalidateView, this)`
- Rauchtest: `IL von DoZoom enthaelt den Hook-Aufruf` und `JIT-Compile von DoZoom erfolgreich`
- Feature-Flag-Test: `fix07GlobalZoom: false` -> 20 Regeln (die DoZoom-Regel faellt weg).
- **Offen**: der GUI-Nachweis (Seite 1 auf 150 % zoomen, Seite 2 anklicken - dort muss ebenfalls
  150 % stehen).
