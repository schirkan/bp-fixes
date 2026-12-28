# Fix 06: initialer Zoom 100 % - ohne das Prozess-XML zu aendern

Datum: 28.12.2026 (erweitert am 29.12.2026)
Ziel: Blue Prism Enterprise 7.5.1
Feature-Flag: `fix06ResetZoomOnLoad` (Standard: an)

## 1. Anforderung

> "beim laden eines Prozesses / Objekts soll der zoom auf allen pages auf 100% zuruecksetzt werden"

und (29.12.2026) verfeinert:

> "Der initiale zoom soll weiterhin 100% sein - soll aber nicht das XML aendern."

Beim Oeffnen eines Prozesses (Process Studio) oder eines Geschaeftsobjekts (Object Studio)
soll die Ansicht immer mit **100 %** starten - auf **allen Seiten**. Der im Prozess-XML
gespeicherte Zoomwert darf dabei **nicht** veraendert werden.

## 2. Ursache (Code-Analyse)

Blue Prism speichert pro Seite den Zoom **und** die Kameraposition im Prozess-XML:

- `AutomateProcessCore.BluePrismProcess` (Z. 3078): `public List<ProcessSubSheet> SubSheets`
- `BluePrismProcess` (Z. 3151/3163): `Zoom` / `ZoomPercent` verweisen auf `ActiveSubSheet`
- `AutomateProcessCore.ProcessSubSheet` (Z. 20585/20597): `Zoom` (float),
  `ZoomPercent` (int, `Zoom = value * 1.25f / 100f`)
- Serialisierung: `BluePrismProcess.GetSubSheetXML` (Z. 5436 ff.) schreibt
  `<view><camerax/><cameray/><zoom/>` in das `<subsheet>`-Element
- Deserialisierung: Z. 5579 ff. bzw. 5621 ff. liest `view/zoom` zurueck

Beim Laden wird das XML aus der Datenbank gelesen - damit ist der **zuletzt gespeicherte
Zoom jeder Seite** wieder aktiv. Wer vorher auf 400 % oder 25 % gezoomt hat, startet in einem
unbrauchbaren Zustand.

## 3. Loesung: Modell vs. XML

Der Zoom wird an zwei Stellen unterschiedlich behandelt:

| Ort | Bedeutung | Behandlung |
|-----|-----------|------------|
| Modell (`ProcessSubSheet.Zoom`) | was gerade angezeigt wird | wird gesetzt (100 % bzw. global) |
| XML (`subsheet/view/zoom`) | dauerhaft gespeichert | **bleibt unveraendert** |

Der Schutz des XML erfolgt an der Quelle: `BluePrismProcess.GetSubSheetXML` ist die einzige
Stelle, die den Zoom schreibt. Dort wird per Hook der Originalwert der Seite eingesetzt und
nach dem Schreiben wieder der Sitzungs-Zoom hergestellt.

## 4. Eingriffspunkte

### 4.1 Startzoom (AutomateUI)

`ctlProcessViewer.Startup` - die Methode, die den Prozess laedt, die Seiten-Tabs aufbaut und
die Ansicht zeichnet:

`@``csharp
// ctlProcessViewer.Startup (Ende der Methode)
mbLoaded = true;
UpdateSheetTabs();          // <- Hook wird direkt danach eingefuegt
UpdateStartParamsEnabled(Guid.Empty);
InvalidateView();           // erste Zeichnung mit dem neuen Zoom
mProcess.ResetChanged();    // dirty-Flag wird anschliessend zurueckgesetzt
`@``

Der Hook laeuft **nach** dem Laden, aber **vor** der ersten Zeichnung - der erste sichtbare
Frame ist bereits bei 100 %. Weil `ResetChanged()` danach folgt, entsteht kein
"ungespeicherte Aenderungen"-Hinweis.

### 4.2 XML-Schutz (AutomateProcessCore)

`BluePrismProcess.GetSubSheetXML(XmlDocument, ProcessSubSheet)` (private) - die einzige
Stelle, die den Zoom ins XML schreibt:

`@``csharp
private XmlElement GetSubSheetXML(XmlDocument xmlDocument, ProcessSubSheet sheet)
{
    // <- PrepareXmlZoom: setzt alle Seiten auf ihre Originalwerte (aus dem XML)
    ...
    BPUtil.AppendTextElement(xmlElement2, "zoom", XmlConvert.ToString(sheet.Zoom));
    ...
    // <- RestoreSessionZoom: setzt alle Seiten wieder auf den Sitzungs-Zoom
    return xmlElement;
}
`@``

Damit bleibt das XML unveraendert - egal ob gespeichert, automatisch gesichert oder ein
Undo-Snapshot erzeugt wird (alle drei Wege laufen ueber `GenerateXML`).

## 5. Der Hook `ZoomResetHooks`

| Methode | Assembly/Ort | Aufgabe |
|---------|--------------|---------|
| `ResetZoomOnLoad(viewer)` | ctlProcessViewer.Startup | sichert die XML-Zoomwerte, setzt alle Seiten auf 100 % |
| `PrepareXmlZoom(process)` | GetSubSheetXML (start) | setzt die Originalwerte fuer das XML |
| `RestoreSessionZoom(process)` | GetSubSheetXML (end) | stellt den Sitzungs-Zoom wieder her |

Die Originalwerte liegen in einer `ConditionalWeakTable` (Seite -> Zoom), die Sitzung in einer
zweiten (Prozess -> Prozent). Beide werden beim Laden beziehungsweise beim Zoomwechsel gepflegt.

## 6. Konfiguration

Abschnitt `editorZoom` in `bp-patch.config.json` (neben dem Launcher):

`@``json
"editorZoom": {
  "_comment": "Fix 06/07: Zoom beim Laden eines Prozesses/Objekts.",
  "percent": 100,
  "resetCamera": false,
  "applyToAllPages": true
}
`@``

Feature-Flag `features.fix06ResetZoomOnLoad` (Standard `true`): ist es aus, wird die
Patch-Regel gar nicht erst angewendet (Originalcode bleibt) und der Hook prueft das Flag
zusaetzlich zur Laufzeit.

## 7. Verifikation

- Patch-Engine: `injectHook AutomateUI.ctlProcessViewer.Startup -> ZoomResetHooks.ResetZoomOnLoad`
  und `injectHook BluePrism.AutomateProcessCore.BluePrismProcess.GetSubSheetXML -> PrepareXmlZoom / RestoreSessionZoom`
- Shadow-Pruefung: `PRUEFUNG OK: AutomateProcessCore.dll im Shadow entspricht der gepatchten Fassung`
- Rauchtest: `IL von GetSubSheetXML enthaelt beide Zoom-Hooks`, `JIT-Compile von GetSubSheetXML erfolgreich`
- Feature-Flag-Test: `fix06ResetZoomOnLoad: false` -> 18 Regeln (die drei Zoom-XML-Regeln fallen weg),
  alle Flags an -> 21 Regeln.
- **Offen**: der GUI-Nachweis im echten Studio (Prozess mit gespeichertem Zoom > 100 % oeffnen,
  Zoom muss 100 % zeigen; danach speichern und pruefen, dass das XML unveraendert bleibt).
