# BP Fixes - Blue Prism Patch-/Erweiterungsprojekt

## Ziel
Patches fuer Blue Prism Enterprise (BPE 7.5.1) bereitstellen bzw. Funktionalitaet erweitern.
Randbedingung von Martin (23.12.2026): Im Zielsystem darf **keine DLL im Anwendungsverzeichnis**
abgelegt werden. Vorgehen: dekompilieren, IL patchen, externes Plugin zur Laufzeit - ueber einen
eigenen Launcher bzw. eine Shadow-Anwendungsbasis.

## Umgebung (verifiziert)

- Blue Prism Enterprise **7.5.1.18099**, .NET Framework **4.8** (kein .NET Core)
- Installationspfad: `C:\Program Files\Blue Prism Limited\Blue Prism Automate`
- Server-Dienst: `Blue Prism Server` -> `BPServerService.exe` (Beobachtung: gestoppt)
- Konfiguration/Logs: `C:\ProgramData\Blue Prism Limited\Blue Prism\Logs`
- SQL Server vorhanden (Microsoft SQL Server)
- Admin-Zugang: Passwort in `context/credentials.md` (git-ignored)
- Toolchain: .NET SDK 8/9/10/11, ILSpy 11.3 (`dotnet tool install -g ilspycmd`), dnlib 3.6

## Aktueller Status
- Projektordner + lokales Git-Repo (ohne GitHub-Remote) eingerichtet
- Umgebungs-Inventar und Patch-Strategie dokumentiert (`specs/`)
- **Mechanismus implementiert und verifiziert**: Decompile -> IL-Patch (dnlib) -> Shadow-Anwendungsbasis -> eigener Launcher
- Nachweis: gepatchte BP-Assembly wird aus einem externen Ordner geladen, Hook laeuft, Originalinstallation unveraendert
- Echter BP-Start unter dem Launcher bestaetigt (BP-Log: `Process: BpLauncher`, V7.5.1.18099)
- **Analyse Fix 01** (Performance Studio-Treeview-Filterung) und **Fix 02** (Filterpersistenz) abgeschlossen:
  `specs/fix-01-studio-treeview-filter-performance.md`, `specs/fix-02-studio-tree-filter-persistenz.md`
- **Fix 02 umgesetzt (In-Memory)**: 3 IL-Hooks in `AutomateUI.dll` (Filter merken/leeren/wiederherstellen),
  Wert liegt ausschliesslich im Speicher der externen Runtime-Assembly.
  Plan: `patches/fix-02-studio-filter-memory/patch.json`, Spec: `specs/fix-02-studio-tree-filter-persistenz.md`
- **Fix 01 Stufe 1 umgesetzt**: der komplette Filterlauf in `GroupTreeControl.aps` wird durch den Hook
  `StudioFilterPerf` ersetzt (neue Engine-Aktion `replaceBodyWithThis`): Debounce 300 ms, gezieltes
  Expandieren der Trefferpfade, Match auf `TreeNode.Name` mit `OrdinalIgnoreCase` (Fallback auf den
  lokalisierten Anzeigamenamen), `ClearGroupCache` nur zu Beginn einer Filtersitzung.
  Plan: `patches/fix-01-studio-treeview-filter-performance/patch.json`, Spec: `specs/fix-01-...md`
- **Verifikation**: `BpPatch.Inspect` (statischer IL-Nachweis), `BpPatch.Test` (Logik-, Restore- und
  Laufzeit-Rauchtest inkl. JIT-Compile der gepatchten Methoden), `BpLauncher --prepare-only` (Patch ohne App-Start)
- Offen: GUI-Test Fix 02 (nur Martin im Studio), Freigabe/Bau Fix 01, Zielsysteme, Deployment-Skript

## Git
- **Repo-Typ:** lokal ohne GitHub
- **Pfad:** `C:\Users\Admin\.openclaw\workspace\projects\bp-fixes`
- **Remote(s):** keiner (local-only)
- **Eingerichtet am:** 22.12.2026
- **.gitignore-Status:** vorhanden (ignoriert `artifacts/`, `src/decompiled/`, Secrets, Logs)
- **Standard-Branch:** `main`
- **Notizen:** Veroeffentlichung nur auf explizite Freigabe

## Projektdateien
- `AGENTS.md` - Uebersicht, Status, Git-Sektion
- `README.md` - Schnellstart und Aufbau
- `DECISIONS.md` - Entscheidungen mit Begruendung
- `TODO.md` - offene und erledigte Punkte
- `specs/environment-inventory.md` - Ist-Zustand der BP-Installation
- `specs/patch-strategie.md` - Schichten der Erweiterung (JS/Skills, Plugins/Logging, IL)
- `specs/runtime-extension-mechanism.md` - **Kernspec**: Mechanismus, verworfene Alternativen, Nachweis, Deployment
- `specs/fix-01-studio-treeview-filter-performance.md` - Analyse: Ursachen + Massnahmenliste (Fix 01)
- `specs/fix-02-studio-tree-filter-persistenz.md` - Analyse: Persistenzoptionen + Fallstricke (Fix 02)
- `src/BpPatch.Runtime` - Patch-Engine, Resolver, Shadow-Bauer, Bootstrapper
- `src/BpLauncher` - Launcher (startet BP in AppDomain mit Shadow-Basis)
- `src/BpPatch.Demo` - Nachweis-Harness
- `src/BpPatch.Inspect` - statische Verifikation einer gepatchten Assembly (IL + Hook-Referenzen)
- `src/BpPatch.Test` - Logik-/Restore-Test und Laufzeit-Rauchtest der gepatchten Assembly
- `patches/fix-02-studio-filter-memory` - Patch-Plan Fix 02 (In-Memory-Filter)
- `patches/fix-01-studio-treeview-filter-performance` - Patch-Plan Fix 01 (Filter-Performance)
- `patches/combined` - Plan mit beiden Fixes (Deployment-Plan, `scripts/run-fixes.ps1`)
- `patches/demo-trace` - Demo-Plan (`patch.json`) + Beschreibung
- `scripts/build.ps1`, `scripts/decompile.ps1`, `scripts/run-demo.ps1`, `scripts/deploy-target.ps1`
- `scripts/run-fix02.ps1` - Start des Studios mit Fix-02-Patch (GUI-Test durch Martin)
- `scripts/run-fixes.ps1` - Start des Studios mit beiden Fixes (GUI-/Performance-Test durch Martin)

## Konventionen
- Patch = Plan (`patch.json`) + Quellcode/IL-Transformation + Apply-/Restore-Pfad
- Original-Binaries werden nie ohne Backup und Restore-Moeglichkeit ueberschrieben
- Passwoerter/Kredits ausschliesslich in `context/` (git-ignored)
- Beleg je Patch: Was, wo, wie angewendet, wie verifiziert, wie zurueckgerollt
- Andere BP-Projekte im Workspace nur **lesend** als Referenz

## Offene Punkte
1. GUI-Test Fix 02 durch Martin (Filter bleibt beim Verlassen/Wiedereinsteigen in den Studio-Tab erhalten)
   und GUI-/Performance-Test Fix 01 (Tastendruckreaktion, Filterlauf-Dauer, Logzeilen `StudioFilterPerf.`) - beide ueber `scripts/run-fixes.ps1`
2. Messaufbau/Testdaten fuer die Performance-Vergleichsmessung (Prozess-/Rollenanzahl)
3. Zielsystem(e): Blue-Prism-Version, Installationspfad, Benutzerrechte, Startweg (Verknuepfung/Task)?
4. Soll Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway/Named Pipes) parallel evaluiert werden?