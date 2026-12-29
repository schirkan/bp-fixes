# Zentrale Config mit Feature-Flags fuer alle Fixes

Datum: 25.12.2026
Ziel: Blue Prism Enterprise 7.5.1

## 1. Ziel

Ein einzelner Ort, an dem sich **alle** Fixes ein-/ausschalten lassen - und an
dem die neuen Default-Werte der Editor-Initialisierung (Fix 04) hinterlegt
werden. Vorgabe von Martin: "In einer zentralen config sollen alle fixes mit
feature flags aktivier/deaktivierbar sein." und "in einer config datei (neben dem
Script?) neue default werte hinterlegen".

## 2. Datei und Ort

| Was | Wert |
|-----|------|
| Dateiname | `bp-patch.config.json` |
| Ablageort | neben dem Launcher: `artifacts/patchdir/bp-patch.config.json` (Template: `config/bp-patch.config.json` im Repo) |
| Auswahl durch den Launcher | `--patch-dir`, sonst Verzeichnis des Launchers |
| Auswahl durch die Runtime | Umgebungsvariable `BP_PATCH_CONFIG` (setzt der Launcher) - sonst Datei im AppDomain-Basisverzeichnis |
| Kopie in die Shadow-Basis | ja (Launcher kopiert die Datei nach `shadow\`) |

Die Datei wird **nicht** nach `Program Files` gelegt - sie gehoert zum
Patch-Verzeichnis des Launchers, also ausserhalb der Blue-Prism-Installation.

## 3. Aufbau

```json
{
  "features": {
    "fix01StudioFilterPerformance": true,
    "fix02StudioFilterMemory": true,
    "fix03ControlRoomRenderPerformance": true,
    "fix04EditorToolbarLayout": true,
    "fix05NoStudioRefreshOnEditorClose": true,
    "fix06ResetZoomOnLoad": true,
    "fix07GlobalZoom": true
  },
  "editorZoom": {
    "_comment": "Fix 06: Zoom beim Laden eines Prozesses/Objekts zuruecksetzen.",
    "percent": 100,
    "resetCamera": false,
    "applyToAllPages": true
  },
  "editorToolbars": {
    "applyLayout": true,
    "skillsToolbarVisible": false,
    "standardVisible": true,
    "fontVisible": true,
    "debugVisible": true,
    "searchVisible": true,
    "rows": [
      { "y": 44, "toolbars": [ { "name": "standard", "x": 4 }, { "name": "font", "x": 364 } ] },
      { "y": 74, "toolbars": [ { "name": "debug", "x": 4 }, { "name": "search", "x": 533 } ] }
    ]
  }
}
```

- Nicht angegebene Werte = Standard (alle Fixes aktiv).
- Eine fehlerhafte Datei wird protokolliert und ignoriert - es gelten dann die
  Defaults, die Anwendung startet in jedem Fall.

## 4. Wirkung der Feature-Flags

Zwei Ebenen:

1. **Patch-Zeit (Launcher)**: Jede Patch-Plan-Regel kann ein Feld `feature`
   tragen. `PatchPlanLoader.Load` filtert die Regeln, deren Flag deaktiviert
   ist - die Regel wird dann **gar nicht angewendet**, es bleibt der
   Originalcode der Blue-Prism-Installation erhalten (kein Rueckbau noetig).
   Beispiel: `fix04EditorToolbarLayout: false` -> die Zeile
   `frmProcess.OnShown` wird nicht gepatcht.
2. **Laufzeit (Hooks)**: die Hooks pruefen dasselbe Flag ueber
   `BpPatchConfig.IsFeatureEnabled(...)`. Beispiel: der Fix-05-Hook ruft bei
   deaktiviertem Flag das Originalverhalten auf.

Damit ist "Fix aus" wirklich "Originalzustand" - auf beiden Ebenen.

## 5. Umsetzung

| Datei | Inhalt |
|-------|--------|
| `src/BpPatch.Runtime/BpPatchConfig.cs` | Datenklassen + Laden + `IsFeatureEnabled` |
| `src/BpPatch.Runtime/PatchRule.cs` | neues Feld `feature` |
| `src/BpPatch.Runtime/PatchPlanLoader.cs` | Regel-Filterung nach Feature-Flag |
| `src/BpLauncher/Program.cs` | Config finden, `BP_PATCH_CONFIG` setzen, in den Shadow kopieren |
| `config/bp-patch.config.json` | Vorlage (wird beim Build nur kopiert, wenn noch keine Datei existiert) |

## 6. Bedienung

- Datei editieren: `artifacts/patchdir/bp-patch.config.json`
- Wirkt beim naechsten Start ueber `BpLauncher.exe` (Patch-Vorbereitung + Laufzeit).
- Der Build legt die Vorlage nur an, wenn die Datei noch nicht existiert -
  eigene Werte bleiben dadurch erhalten.

## 7. Abschnitt `editorShortcuts` (Fix 08)

| Schluessel | Standard | Bedeutung |
|------------|----------|-----------|
| `ctrlWheelSwitchesTabs` | true | Strg + Mausrad wechselt die Tabs des Hauptfensters |
| `ctrlWheelSwitchesEditorPages` | true | Strg + Mausrad wechselt die Pages im Editor-Tabcontrol |
| `shiftWheelZooms` | true | Shift + Mausrad zoomt im Editor-Canvas |
| `altWheelCameraHorizontal` | true | Alt + Mausrad bewegt die Kamera horizontal |

Der frueher vorhandene Schluessel `ctrlWheelInCanvas` (`zoom`/`tabs`/`ignore`) ist
entfallen - die Belegung wird jetzt ueber die drei getrennten Schalter gesteuert.
