# Fix 05: Schliessen des Editorfensters ohne Refresh des Studio-Tabs

Analysedatum / Umsetzungsdatum: 25.12.2026
Ziel: Blue Prism Enterprise 7.5.1 (Build 7.5.1.18099)

## 1. Verhalten

Beim Schliessen eines Prozess-/Objekt-Editors (MDI-Kind `frmProcess`) im Studio
wird der **Studio-Tab des Hauptfensters neu aufgebaut**: der Gruppenbaum wird
geleert und neu materialisiert und die Studio-Ansicht des Hauptfensters wird
aktualisiert. Der Benutzer sieht das als "Refresh" des Studio-Tabs.

Ursache liegt in `ctlDevelopView` (Datei
`src/decompiled/AutomateUI/AutomateUI/ctlDevelopView.cs`), nicht in Fix 03:
Fix 03 betrifft `ctlControlRoom`/`ctlWorkQueueManagement` (Control Room), der
Refresh-Pfad dieser Aenderung liegt im Studio.

## 2. Der Codepfad

Der Studio-View (`ctlDevelopView`) abonniert beim Start die Ereignisse des Editorfensters
(`frmProcess`):

- **Saved** (Prozess gespeichert) - fuehrt zum Reload
- **FormClosed** (Editor geschlossen) - fuehrt zum Reload

Der Reload-Pfad (entsprechend `pb()` im Original) arbeitet in drei Schritten:

1. Die aktuelle Auswahl im Gruppenbaum merken
2. Baum leeren und neu materialisieren (Prozess- und Objektbaum), danach den
   Gruppen-Cache leeren und die Auswahl wiederherstellen
3. Die Studio-Ansicht des Hauptfensters aktualisieren (Aufruf der Refresh-Schnittstelle)

Der Schliessen-Handler aktualisiert vorher noch den Lock-Status des Process-Knotens
(der Knoten-Status wird aus dem Prozessmodell neu bestimmt) und ruft den Reload nur
dann auf, wenn die Ansicht noch nicht disposed ist.

Der Reload wird **ausschliesslich** ueber die beiden Ereignisse ausgeloest (es gibt
keine weiteren Aufrufer im File). Damit ist der "FormClosed"-Zweig der richtige
Eingriffspunkt: nur der Pfad "Schliessen" wird geaendert, der Pfad "Speichern"
bleibt unveraendert.

`pb()` wird **ausschliesslich** aus `pc` (Speichern) und `pd` (Schliessen)
gerufen (belegt: keine weiteren Aufrufer im File). Damit ist `pd` der richtige
Eingriffspunkt: nur der Pfad "Schliessen" wird geaendert, der Pfad "Speichern"
bleibt unveraendert.

## 3. Umsetzung

Regel (Patch-Plan):

```json
{
  "targetAssembly": "AutomateUI",
  "typeName": "AutomateUI.ctlDevelopView",
  "methodName": "pd",
  "action": "replaceBodyWithThis",
  "hookType": "BpPatch.Runtime.Plugin.StudioRefreshHooks",
  "hookMethod": "OnEditorFormClosed",
  "feature": "fix05NoStudioRefreshOnEditorClose"
}
```

Der Hook `StudioRefreshHooks.OnEditorFormClosed(object ctlDevelopView, object sender,
FormClosedEventArgs args)`:

1. Ist `sender` kein `frmProcess`, passiert nichts (wie im Original).
2. Ist das Feature-Flag `fix05NoStudioRefreshOnEditorClose` aus, wird das
   Originalverhalten nachgeahmt (privates `pb()` per Reflection aufrufen) -
   im Normalfall ist die Regel dann gar nicht erst angewendet.
3. Sonst: **Lock-Status des Process-Knotens aktualisieren** (Reflection:
   `gtGroups` -> `GetNodeFor(Guid)` -> `TreeNode.Tag` -> `UpdateLockStatus()`)
   und **keinen** Reload ausloesen.

Damit bleibt die fachlich noetige Aktion (Schloss-Symbol im Baum aktualisieren)
erhalten, der sichtbare Refresh des Studio-Tabs entfaellt.

## 4. Verifikation

- Statisch: `BpPatch.Test --smoke` - IL von `ctlDevelopView.pd` enthaelt den
  Hook-Aufruf, JIT-Compile erfolgreich (kein ungueltiges IL).
- Laufzeit (UIA-Test, interaktive Sitzung): Editorfenster per Doppelklick im
  Studio-Baum oeffnen und wieder schliessen; erwartete Logzeile:
  `StudioRefresh.Editorfenster geschlossen - Studio-Refresh unterdrueckt (Lock-Status aktualisiert)`.
  **Stand 25.12.2026**: Der Editor-Teil des UI-Tests ist implementiert
  (`BpPatch.UiaTest --editor-only`), scheitert aber daran, den Process Studio
  zu oeffnen - Doppelklick, Rechtsklick und Shift+F10 auf dem Baumknoten
  erzeugen weder ein Kontextmenue (kein Fenster der Klasse `#32768`) noch ein
  Editorfenster. Der Nachweis muss daher manuell erfolgen (Prozess doppelklicken,
  Editor schliessen, Studio-Tab beobachten).

## 5. Hinweise

- Der Fix aendert nur das Verhalten beim **Schliessen**. Nach dem **Speichern**
  (`pc`) laeuft der Reload weiterhin - das ist gewollt, weil dann die
  Prozessliste tatsaechlich neu materialisiert werden muss.
- Der Hook arbeitet mit Reflection auf die BP-Typen. Faellt die Lock-Status-
  Aktualisierung aus (z. B. weil ein BP-Update die Feldnamen aendert), wird das
  protokolliert - der Studio-Refresh bleibt trotzdem aus.
