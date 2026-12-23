# BP Fixes

Patches und Funktionserweiterungen fuer Blue Prism Enterprise 7.5.1 - ohne Eingriff in die
Installation (keine DLL im Anwendungsverzeichnis).

## Schnellstart
```
powershell -File scripts\\build.ps1        # baut Runtime, Demo und Launcher
powershell -File scripts\\run-demo.ps1      # Nachweis: Patch wirkt
```

Blue Prism starten (gepatcht):
```
artifacts\\patchdir\\BpLauncher.exe --bp-dir "C:\\Program Files\\Blue Prism Limited\\Blue Prism Automate" --patch-dir "<Pfad>\\artifacts\\patchdir" --plan "<Pfad>\\artifacts\\patchdir\\patch.json"
```

## Aufbau
| Pfad | Inhalt |
|---|---|
| `src/BpPatch.Runtime` | Patch-Engine (dnlib), Resolver, Shadow-Bauer, Bootstrapper |
| `src/BpLauncher` | Startet BP in einer AppDomain mit Shadow-Anwendungsbasis |
| `src/BpPatch.Demo` | Nachweis-Harness |
| `patches/<patch>` | Patch-Plan (`patch.json`) + Beschreibung |
| `specs/` | Spezifikationen (Mechanismus, Umgebung, Strategie) |
| `scripts/` | build / decompile / run-demo |
| `artifacts/patchdir` | Deployment-Ordner (Runtime, Launcher, Plan, Shadow) |

Details zum Mechanismus: `specs/runtime-extension-mechanism.md`.
Umgebung: `specs/environment-inventory.md`. Regeln/Status: `AGENTS.md`.