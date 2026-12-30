# Runtime-Extension-Mechanismus fuer Blue Prism 7.5.1

Stand: 23.12.2026. Verifiziert auf OpenClawPC (BPE 7.5.1.18099, .NET Framework 4.8).

## Zielsetzung
Patches fuer Blue Prism bereitstellen, ohne im Zielsystem eine DLL im Anwendungsverzeichnis
(Program Files) ablegen zu muessen. Die Originalinstallation bleibt unveraendert; alles
Zusatzliche liegt in einem externen Patch-Ordner.

## Warum .NET Framework die Sache verkompliziert
Blue Prism 7.5.1 laeuft auf **.NET Framework 4.8** (kein .NET Core). Damit entfallen
`.NET-Core`-Mechanismen wie `AssemblyLoadContext` und `DOTNET_STARTUP_HOOKS`.

Messbare Befunde aus der Entwicklung:

| Ansatz | Ergebnis |
|---|---|
| `AssemblyResolve` im Default-Domain | greift nur, wenn das Probing scheitert - in der BP-AppDomain mit `ApplicationBase` = BP-Ordner scheitert es nie |
| Assembly vorab per `Assembly.Load(byte[])` laden | wird fuer spaetere Bindungsanfragen **nicht** wiederverwendet (zweite Instanz aus dem BP-Ordner) |
| `codeBase` in der AppDomain-Konfiguration | wird fuer **nicht stark benannte** Assemblies ignoriert (BP-Assemblies sind nicht stark benannt) |
| `bindingRedirect` auf umbenannte Assembly + `codeBase` | greift nicht (gleiche Ursache) |
| **Shadow-Anwendungsbasis** (Junctions + gepatchte DLLs) | **funktioniert** - verifiziert |

## Gewaehlte Architektur: Shadow-Anwendungsbasis + eigener Launcher

```
Patch-Ordner (extern, beliebig beschreibbar)
  |- BpLauncher.exe          startet BP in einer eigenen AppDomain
  |- BpPatch.Runtime.dll     Patch-Engine + Hooks (unser Code)
  |- dnlib.dll               IL-Manipulation
  |- patch.json              Patch-Plan (Regeln)
  |- patched\\<Assembly>.dll   gepatchte Kopien (Originalnamen)
  |- shadow\\                 Anwendungsbasis der BP-AppDomain
       |- <Verzeichnisse>    Junctions (mklink /J) -> BP-Installation
       |- <Dateien>          Hardlinks (mklink /H) -> BP-Installation
       |- <gepatchte DLL>    echte Kopie -> gewinnt gegen das Probing
       |- BpPatch.Runtime.dll, dnlib.dll (Hilfsdateien)
```

### Ablauf
1. `BpLauncher.exe` liest `patch.json` (Patch-Plan).
2. Gepatchte Assemblies werden mit dnlib erzeugt und nach `patched\\` geschrieben.
3. `shadow\\` wird aufgebaut: Junctions fuer Verzeichnisse, Hardlinks fuer Dateien, Kopien fuer gepatchte DLLs.
4. `AppDomain` mit `ApplicationBase = shadow\\` und `ConfigurationFile` = BP-Konfiguration.
5. `AssemblyResolve`-Handler laedt Fehlendes aus Patch-Ordner/Shadow/BP-Installation.
6. BP startet (`ExecuteAssembly` der Original-Automate.exe).

### Warum das funktioniert
Die CLR sucht Assemblies zuerst in der Anwendungsbasis. In der Shadow-Basis liegt die
gepatchte Datei mit **Originalnamen und Originalidentitaet**, also gewinnt sie gegen die
Originaldatei im BP-Ordner. Die Originalinstallation wird nie angefasst.

## Nachweis (23.12.2026)
- Demo-Patch: `Internationalisation.Locales.IsUnicode(string)` wird per IL-Rewrite auf
  `BpPatch.Runtime.Plugin.DemoHooks.IsUnicodeHook` umgeleitet.
- Ohne Patch: `IsUnicode("ae") = True` (Originalverhalten).
- Mit Patch: `IsUnicode("ae") = False`, Logeintrag `IsUnicode(redirected)`,
  geladene Assembly: `...\\patchdir\\shadow\\Internationalisation.dll` (nicht aus Program Files).
- Ressourcen der Original-Assembly bleiben erhalten (`Internationalisation.Resources.resources`).
- Echter Start von `Automate.exe` unter dem Launcher: BP-Log zeigt
  `Appname: Automate, Process: BpLauncher, Version: V7.5.1.18099`; der Lauf endete nur, weil
  das Testterminal nicht interaktiv war (modales Dialogfeld).

## Alternativen und Bewertung
| Variante | Eignung | Aufwand |
|---|---|---|
| A: Shadow-Basis + eigener Launcher (umgesetzt) | empfohlen fuer Client-Automate | mittel |
| B: CLR-Profiler (ICorProfilerCallback) + IL-Rewriter | auch fuer laufende Prozesse, kein Launcher noetig | hoch (nativ, Registry, Admin) |
| C: Attach an laufenden Prozess (ICorDebug/ClrMD) | nur wenn zwingend noetig | sehr hoch, fragil |
| D: Out-of-Process-Extension (JavaScriptInvoker, DotNetGateway, Named Pipes) | fuer Funktionserweiterungen ohne Eingriff in die UI | niedrig |

## Deployment auf ein Zielsystem ohne Schreibrecht auf Program Files
1. `artifacts\\patchdir` (ohne `shadow\\`) auf das Zielsystem kopieren, z. B. `C:\\BP-Patches`.
2. `BpLauncher.exe --bp-dir "<BP-Installationspfad>" --patch-dir "C:\\BP-Patches"` starten
   (z. B. als Verknuepfung oder als Ziel eines Tasks).
3. `shadow\\` wird beim Start automatisch aufgebaut (Junctions/Hardlinks).
4. Rollback: Originale Verknuepfung nutzen oder `patch.json` leeren - die Installation bleibt unveraendert.

## Reproduktion
```
dotnet build src\\bp-fixes.slnx -c Release  # Runtime, Demo, Launcher bauen
powershell -File scripts\\run-demo.ps1    # Startet ueber den Launcher, Ergebnis in bp-patch.log
```
Der Demo-Prozess laeuft bewusst **ueber den Launcher** (Shadow-Anwendungsbasis). Ein Start
ohne Launcher (reine `AssemblyResolve`-Route im Default-Domain) loest die CLR-Bindung nicht
zuverlaessig auf die gepatchte Fassung auf - die Shadow-Basis ist der verlaessliche Weg.

## Risiken
- Blue-Prism-Updates: IL-Patches beziehen sich auf Version 7.5.1.18099 - nach Update
  muessen Ziel-Assembly und Patch-Plan erneut geprueft werden.
- Der IL-Rewrite aendert die Dateigroesse deutlich (38 KB -> 26 KB im Demo) - Metadaten werden
  von dnlib neu geschrieben. Ressourcen bleiben erhalten (verifiziert), Signaturen/Strong-Name
  wuerden verloren gehen (BP-Assemblies sind nicht stark benannt).
- `replaceBody` verlangt exakt gleiche Hook-Signatur wie die Zielmethode; generische Methoden
  werden uebersprungen.
- Junction/Hardlink-Erstellung setzt lokales NTFS voraus; das Zielsystem muss das erlauben.
## Nachtrag 24.12.2026 - die drei Loader-Fallen und ihre Loesungen

### 1. Der Shadow-Eintrag muss physisch ersetzt werden
Die Shadow-Anwendungsbasis verweist per Hardlink auf die Original-DLLs. Ein "existiert schon"-
Skip liess deshalb die **Originaldatei** im Shadow liegen - das Probing der AppDomain lud die
ungepatchte Fassung, obwohl der Patchplan korrekt war. Symptom: keine einzige Hook-Zeile im Log.
`ShadowBuilder` entfernt den vorhandenen Eintrag jetzt (Hardlink loeschen, Original unveraendert)
und legt die gepatchte Fassung neu an. Der Log enthaelt danach:
`[BP-PATCH] PRUEFUNG OK: AutomateUI.dll im Shadow entspricht der gepatchten Fassung`.

### 2. Die Runtime-Assembly muss im Load-Kontext liegen
Die ueber `AssemblyResolve` geladene `BpPatch.Runtime` liegt im LoadFrom-Kontext. Die gepatchte
`AutomateUI.dll` bindet den Hook-Typen aber ueber ihre eigene Assembly-Referenz im
Load-Kontext - der Typ liess sich deshalb nicht laden. Loesung: `Assembly.Load(byte[])` im
Load-Kontext, zusaetzlich Kopie der DLL in die Shadow-Anwendungsbasis.

### 3. Lade-Nachweis ueber den Fenstertitel
Hook `MainWindowTitle.MarkLoaded` auf `frmApplication.bxr` und `frmApplication.ShowPage` haengt
das Suffix ` (patched)` an den Fenstertitel. Damit ist im Betrieb sofort erkennbar, ob die
gepatchte Fassung laeuft. (Stand 24.12.2026: der Marker `[BP-Patch: Fix01/02/03]` wurde auf
Martins Wunsch entfernt - der Titel lautet jetzt `Blue Prism - ... - v7.5.1 (patched)`.
Der alte Marker wird nicht gesondert bereinigt.)

### 4. Bedienhinweis fuer automatisierte GUI-Tests
Blue Prisms `SecurePasswordTextBox` fuellt sein `SecurePassword` nur bei echter
Tastatureingabe. `WM_CHAR`/`WM_SETTEXT` umgehen die WinForms-Verarbeitung und lassen das
Passwortfeld leer (Anmeldung schlaegt dann mit "username or password is incorrect" fehl,
obwohl Benutzername und Passwort korrekt sind). Funktionierender Weg: Feld per Mausklick
fokussieren, dann per `SendInput`/`KEYEVENTF_UNICODE` tippen; Felder ueber `AutomationId`
(`txtUsername`, `txtPassword`) adressieren.
