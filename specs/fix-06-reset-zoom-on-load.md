# Fix 06: Zoom beim Laden eines Prozesses/Objekts auf 100 % zuruecksetzen

Datum: 28.12.2026
Ziel: Blue Prism Enterprise 7.5.1
Feature-Flag: `fix06ResetZoomOnLoad` (Standard: an)

## 1. Anforderung

> "Neuer fix: beim laden eines Prozesses / Objekts soll der zoom auf allen pages auf 100%
> zuruecksetzt werden."

Beim Oeffnen eines Prozesses (Process Studio) oder eines Geschäftsobjekts (Object Studio)
soll die Ansicht **immer** mit 100 % Zoom starten - und zwar auf **allen Seiten** (Subsheets),
nicht nur auf der gerade aktiven.

## 2. Ursache (Code-Analyse)

Blue Prism speichert pro Seite den Zoom **und** die Kameraposition im Prozess-XML:

- `AutomateProcessCore.BluePrismProcess` (Z. 3078): `public List<ProcessSubSheet> SubSheets`
- `AutomateProcessCore.BluePrismProcess` (Z. 3151/3163): `Zoom` / `ZoomPercent` sind
  reine Weiterleitungen auf `ActiveSubSheet` - der Zoom ist also **pro Seite** gespeichert.
- `AutomateProcessCore.ProcessSubSheet` (Z. 20585/20597): `Zoom` (float) und
  `ZoomPercent` (int, `Zoom = value * 1.25f / 100f`)
- Serialisierung: `GetSubSheetXML` (Z. 5437 ff.) schreibt `<view>` mit `camerax`,
  `cameray` und `zoom` in das `<subsheet>`-Element.
- Deserialisierung: `ReadXmlSingle`-Pfad (Z. 5579 ff. bzw. 5621 ff.) liest `view/zoom`
  wieder in `processSubSheet.Zoom` zurück.

Beim Laden eines Prozesses wird das XML aus der Datenbank gelesen (`ctlProcessViewer.DoOpenXML`
bzw. `OpenProcessXML`/`TryOpenProcessXML`) - damit ist der **zuletzt gespeicherte Zoom
jeder Seite** wieder aktiv. Wer vorher auf 400 % oder 25 % gezoomt hat, startet so in einem
unbrauchbaren Zustand.

## 3. Eingriffspunkt

Der Hook haengt sich an `AutomateUI.ctlProcessViewer.Startup` - die Methode, die den Prozess
laedt, die Seiten-Tabs aufbaut und die Ansicht zeichnet:

```csharp
// ctlProcessViewer.Startup (Ende der Methode)
mbLoaded = true;
UpdateSheetTabs();          // <- Hook wird direkt danach eingefuegt
UpdateStartParamsEnabled(Guid.Empty);
InvalidateView();           // erste Zeichnung mit dem neuen Zoom
mProcess.ResetChanged();    // dirty-Flag wird anschliessend zurueckgesetzt
```

Der Hook laeuft damit **nach** dem Laden des Prozesses und **vor** der ersten Zeichnung -
der erste sichtbare Frame ist bereits bei 100 %. Weil `ResetChanged()` danach folgt,
erzeugt das Zuruecksetzen kein "ungespeicherte Aenderungen"-Hinweis.

Die Regel im Patch-Plan (`patches/fix-06-reset-zoom-on-load/patch.json`):

```json
{
  "targetAssembly": "AutomateUI",
  "typeName": "AutomateUI.ctlProcessViewer",
  "methodName": "Startup",
  "action": "injectHook",
  "hookAssembly": "BpPatch.Runtime",
  "hookType": "BpPatch.Runtime.Plugin.ZoomResetHooks",
  "hookMethod": "ResetZoomOnLoad",
  "hookArgument": "this",
  "hookPosition": "aftercall",
  "hookAfterMethod": "UpdateSheetTabs",
  "feature": "fix06ResetZoomOnLoad"
}
```

Hinweis: `Startup` gibt es in zwei Ueberladungen. Die 3-Parameter-Variante (`Startup(mode, xml, id, ref ok)`)
ruft nur die grosse Variante auf und enthält selbst keinen `UpdateSheetTabs`-Aufruf - der Patch-Engine
meldet fuer sie "Aufruf UpdateSheetTabs nicht gefunden" und ueberspringt sie. Die Hook-Injektion
sitzt damit nur in der grossen Variante, die beide Aufrufpfade abdeckt.

## 4. Der Hook `ZoomResetHooks.ResetZoomOnLoad(object viewer)`

1. Feature-Flag `fix06ResetZoomOnLoad` pruefen (zusaetzlich zur Patch-Zeit).
2. Zielwert aus der zentralen Config: `editorZoom.percent` (Standard 100).
3. `viewer.Process` (public property `BluePrismProcess Process` an `ctlProcessViewer`) holen.
4. `Process.SubSheets` (public `List<ProcessSubSheet>`) durchlaufen und fuer jede Seite
   `ZoomPercent` auf den Zielwert setzen. `ZoomPercent` ist ein `int`-Property mit Setter -
   die Umrechnung in `Zoom` (`* 1.25f / 100f`) macht Blue Prism selbst.
5. Optional `editorZoom.resetCamera` (Standard `false`): `CameraX`/`CameraY` der Seiten
   auf 0 setzen. Standardmaessig aus, weil die Kamera die Position im Diagram beschreibt
   und das Zuruecksetzen den Blickpunkt verschiebt.
6. Logzeile: `ZoomReset.Zoom auf 100 % gesetzt: Seiten=<n>`.

Da `ZoomPercent` pro Seite gesetzt wird, ist **jede** Seite betroffen - auch Seiten, die
erst spaeter angeklickt werden. Das ist der Punkt "auf allen pages".

## 5. Nebenwirkungen (bewusst)

- **Der Zoom wird mitgespeichert.** `GetSubSheetXML` schreibt `view/zoom` bei jedem Speichern
  des Prozesses mit. Nach diesem Fix steht im Prozess-XML also 100 % - die Ausgangsbasis ist
  damit dauerhaft 100 % und nicht mehr der letzte Zoom des Benutzers. Das ist die gewuenschte
  Wirkung ("Zoom soll zurueckgesetzt werden").
- **Kamera bleibt erhalten** (Standard). Die Kamera ist eine Weltkoordinate und wird durch
  `UpdateScrollbars` auf den sichtbaren Bereich begrenzt - der Prozess bleibt also an der
  richtigen Stelle.
- **Kein dirty-Flag**: `ResetChanged()` laeuft in `Startup` nach dem Hook.
- Gilt fuer **Prozesse und Objekte** (beide nutzen `ctlProcessViewer.Startup`) und damit auch
  fuer den Vergleichs-Dialog (`frmProcessComparison` startet ebenfalls ueber `Startup`).

## 6. Konfiguration

Abschnitt `editorZoom` in `bp-patch.config.json` (neben dem Launcher):

```json
"editorZoom": {
  "_comment": "Fix 06: Zoom beim Laden eines Prozesses/Objekts zuruecksetzen.",
  "percent": 100,
  "resetCamera": false
}
```

Feature-Flag `features.fix06ResetZoomOnLoad` (Standard `true`): ist es aus, wird die
Patch-Regel gar nicht erst angewendet (Originalcode bleibt) und der Hook prueft das Flag
zusaetzlich zur Laufzeit.

## 7. Verifikation

- Statisch: Patch-Engine meldet `injectHook AutomateUI.ctlProcessViewer.Startup ->
  BpPatch.Runtime.Plugin.ZoomResetHooks.ResetZoomOnLoad (aftercall UpdateSheetTabs, this)`.
- Rauchtest: `IL von Startup enthaelt den Hook-Aufruf` und
  `JIT-Compile von Startup erfolgreich`; zusaetzlich `Zoom-Hook ResetZoomOnLoad vorhanden`
  und `Zoom-Hook toleriert null-Eingabe`.
- Feature-Flag-Test: `fix06ResetZoomOnLoad: false` -> `Regeln aus ...: 17` (Regel faellt weg),
  mit `true` -> 18 Regeln.
- **Offen**: der GUI-Nachweis im echten Studio (Prozess mit gespeichertem Zoom > 100 % oeffnen,
  Zoom muss 100 % zeigen). Der UI-Automat oeffnet den Process Studio in dieser Installation
  nicht (siehe `specs/fix-04-editor-toolbar-layout.md`) - der Nachweis erfolgt manuell.
