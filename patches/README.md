# patches/

Patch-Beschreibungen, Diffs und Apply-/Restore-Skripte je Patch.
Naming: YYYY-MM-DD-<kurzname>/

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
| `feature` | **neu**: Feature-Flag aus der zentralen Config - ist es aus, wird die Regel nicht angewendet |

## Pläne

| Verzeichnis | Inhalt |
|-------------|--------|
| `combined/` | alle Fixes in einem Plan (Standard für den Launcher) |
| `fix-01-studio-treeview-filter-performance/` | Fix 01 (Filterlauf im Studio-Baum) |
| `fix-02-studio-filter-memory/` | Fix 02 (Filterwert im Arbeitsspeicher) |
| `fix-03-control-room-render-performance/` | Fix 03 (Control Room) |
| `fix-04-editor-toolbar-layout/` | Fix 04 (neue Initialisierung der Editor-Toolbars) |
| `fix-05-editor-close-studio-refresh/` | Fix 05 (Schliessen ohne Refresh des Studio-Tabs) |
| `fix-06-reset-zoom-on-load/` | Fix 06 (Startzoom 100 %, ohne das XML zu aendern) |
| `fix-07-global-zoom/` | Fix 07 (ein Zoom gilt fuer alle Seiten) |
| `fix-08-shift-wheel-tab-switch/` | Fix 08 (Shift + Mausrad wechselt die Pages im Editor) |
| `fix-04-window-title-marker/` | historischer Name - enthaelt den Fenstertitel-Marker (jetzt in `combined/`) |
| `demo-trace/` | Nachweis-Harness (Methodenaufruf protokollieren) |

Der aktive Plan wird beim Start nach `artifacts/patchdir/patch.json` kopiert
(`scripts/run-fixes.ps1`, `scripts/run-uia-test.ps1`).
