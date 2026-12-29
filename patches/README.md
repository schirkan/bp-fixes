# patches/

Patch-Plaene je Fix. Der Plan ist eine JSON-Datei (`patch.json`) mit den Regeln, die die
Patch-Engine anwendet. Die Hooks selbst liegen in `src/BpPatch.Runtime`, die Analyse und
Umsetzung je Fix in [../specs/](../specs/).

Projektuebersicht: [../README.md](../README.md).

## Patch-Plan-Format (`patch.json`)

```json
{
  "rules": [
    {
      "targetAssembly": "AutomateUI",
      "typeName": "AutomateUI.frmProcess",
      "methodName": "OnShown",
      "action": "injectHook",
      "hookAssembly": "BpPatch.Runtime",
      "hookType": "BpPatch.Runtime.Plugin.EditorToolbarLayout",
      "hookMethod": "ApplyLayout",
      "hookArgument": "this",
      "hookPosition": "aftercall",
      "hookAfterMethod": "UpdateToolStripPositioning",
      "feature": "fix04EditorToolbarLayout"
    }
  ]
}
```

| Feld | Bedeutung |
|------|-----------|
| `targetAssembly` | Blue-Prism-Assembly, die gepatcht wird |
| `typeName` / `methodName` | Zieltyp und Zielmethode |
| `action` | `trace` | `replaceBody` | `replaceBodyWithThis` | `injectHook` |
| `hookAssembly` / `hookType` / `hookMethod` | Ziel des Hooks (immer die externe Runtime) |
| `hookArgument` | `none` | `this` | `param1` | `param2` |
| `hookPosition` | `start` | `end` | `aftercall` |
| `hookAfterMethod` | Methode, deren Aufruf als Einfuegepunkt dient (`aftercall`) |
| `feature` | Feature-Flag aus der zentralen Config - ist es aus, wird die Regel nicht angewendet |

### Aktionen im Detail

| Aktion | Wirkung |
|--------|---------|
| `trace` | ruft die Methode nur auf und protokolliert - Diagnose, keine Verhaltensaenderung |
| `replaceBody` | ersetzt den Rumpf durch Code im Plan (ersetzt den Original vollstaendig) |
| `replaceBodyWithThis` | ersetzt den Rumpf durch den Aufruf einer Hook-Methode - der Original-Rumpf muss nachgebaut werden |
| `injectHook` | fuegt einen Aufruf einer Hook-Methode ein, ohne den Original zu entfernen - die Regel der Wahl |

### Positionen

- `start` - der Hook laeuft am Anfang der Methode
- `end` - der Hook laeuft am Ende (nur bei Methoden ohne Exception-Handler, sonst bricht die
  Exception-Verarbeitung ab)
- `aftercall` - der Hook laeuft nach dem Aufruf der Methode aus `hookAfterMethod`

## Plaene

| Verzeichnis | Regeln | Inhalt |
|-------------|--------|--------|
| `combined/` | 22 | alle Fixes in einem Plan - der Deployment-Standard fuer den Launcher |
| `fix-01-studio-treeview-filter-performance/` | 1 | Fix 01 (Filterlauf im Studio-Baum) |
| `fix-02-studio-filter-memory/` | 4 | Fix 02 (Filterwert im Arbeitsspeicher) |
| `fix-03-control-room-render-performance/` | 8 | Fix 03 (Control Room: Repaint-Bundelung + Mess-Hooks) |
| `fix-04-editor-toolbar-layout/` | 1 | Fix 04 (neue Initialisierung der Editor-Toolbars) |
| `fix-05-editor-close-studio-refresh/` | 1 | Fix 05 (Schliessen ohne Refresh des Studio-Tabs) |
| `fix-06-reset-zoom-on-load/` | 3 | Fix 06 (Startzoom 100 %, ohne das XML zu aendern) |
| `fix-07-global-zoom/` | 1 | Fix 07 (ein Zoom gilt fuer alle Seiten) |
| `fix-08-shift-wheel-tab-switch/` | 1 | Fix 08 (Shift + Mausrad wechselt die Pages im Editor) |
| `fix-04-window-title-marker/` | 2 | historischer Name - enthaelt den Fenstertitel-Marker (jetzt in `combined/`) |
| `demo-trace/` | 1 | Nachweis-Harness (Methodenaufruf protokollieren) |

Der aktive Plan wird beim Start nach `artifacts/patchdir/patch.json` kopiert
(`scripts/run-fixes.ps1`, `scripts/run-uia-test.ps1`).

## Gepatchte Assemblies

| Assembly | Fixes |
|----------|-------|
| `AutomateUI.dll` | 01, 02, 03, 04, 05, 07, 08 |
| `AutomateProcessCore.dll` | 06 (XML-Schutz in `BluePrismProcess.GetSubSheetXML`) |
| `AutomateControls.dll` | 02 (Filtereingabe) |

Die Originalassemblies unter `Program Files` bleiben unangetastet - die gepatchten Fassungen
liegen in `artifacts/patchdir/patched/` und ersetzen dort die Shadow-Eintraege.
