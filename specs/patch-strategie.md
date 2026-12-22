# Patch-Strategie fuer Blue Prism 7.5.1

Stand: 22.12.2026. Ziel: Erweiterungen so bauen, dass sie update- und rollback-faehig bleiben.

## Schichten (von leicht nach schwer)

### 1. JavaScript / Skills (Empfehlung als Start)
- `skills/`-Verzeichnis der BP-Installation, `all-blueprism.js`, `AutomateC.exe` (BluePrism.JavaScriptInvoker.exe)
- Eigene Blue-Prism-Actions (Business Objects) als JS/Java-Code
- Vorteil: kein Eingriff in signierte Vendor-DLLs, updatefest, sofort testbar
- Ablage im Repo: `src/skills/<feature>/`, Deployment-Skript `patches/<patch>/apply.ps1`

### 2. Plugins / Logging
- `Plugins/LogPlugins.dll` ist ein realer Vendor-Extension-Punkt (Log-Ausgabe, z. B. Splunk-Format)
- Eigene Log-Ausgabe als Plugin oder zusaetzliches NLog-Target in `C:\ProgramData\Blue Prism Limited\Blue Prism\*.NLog.config`
- Vorteil: BP laeuft unveraendert, Konfiguration liegt ausserhalb der Program Files

### 3. IL-/Binary-Patches (BluePrism.*.dll)
- Zweck: Aktionen/UI/Auth-Verhalten, die es in 7.5.1 nicht gibt
- Toolchain vorhanden: .NET SDK 8/9/10/11 (dotnet 11.0.101) -> `dotnet tool install -g ilspycmd` (Decompile), dnlib/Mono.Cecil (Patch), `ildasm`
- Ablage: `src/decompiled/<Assembly>/`, Patch-Projekt `src/patches/<Assembly>/`, Ergebnis in `patches/<YYYY-MM-DD-name>/`
- Regeln: Original-DLL immer sichern; Apply-Skript mit Backup + Restore; Signatur-/Update-Bruch dokumentieren
- Risiko: Blue Prism Upgrades ueberschreiben Patches -> Version-Pinning im Patch-Metadaten

## Empfohlenes Vorgehen

1. Feature definieren (Wunschliste Martin)
2. Passende Schicht waehlen
3. Patch in `patches/` mit Apply-/Restore-Skript + Verifikationsschritt
4. Proof: Funktionstest + Log-Screenshot/Logauszug
5. Commit mit Bezug auf die Spec

## Toolchain-Status
- dotnet SDKs: 8.0.428 / 9.0.321 / 10.0.301 / 10.0.405 / 11.0.101
- ilspycmd: noch nicht installiert (Befehl: `dotnet tool install -g ilspycmd`)
- Blue Prism Admin-Passwort: siehe context/credentials.md (nicht im Git)