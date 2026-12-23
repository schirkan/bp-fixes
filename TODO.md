# TODO - BP Fixes

## Erledigt
- [x] Projektordner + lokales Git-Repo (kein Remote)
- [x] Umgebungs-Inventar (BPE 7.5.1.18099, .NET Framework 4.8)
- [x] Decompile-Toolchain: ILSpy (dotnet tool install -g ilspycmd), `scripts/decompile.ps1`
- [x] IL-Patch-Engine (dnlib) mit `trace`- und `replaceBody`-Aktionen
- [x] Patch-Plan-Format (`patch.json`) + externer Hook-Assemblies
- [x] Shadow-Anwendungsbasis (Junctions/Hardlinks) + eigener Launcher
- [x] Nachweis: gepatchte Assembly wird aus externem Ordner geladen, Hook laeuft, Original bleibt unangetastet
- [x] Echter Start von Automate.exe unter dem Launcher (BP-Log: Process=BpLauncher)

## Offen
- [ ] Konkretes Feature/Patch-Ziel von Martin definieren
- [ ] Zielsystem(e) festlegen (BP-Version, Pfade, Benutzerrechte, Start via Verknuepfung/Task)
- [ ] Apply-/Restore-Skript fuer das Zielsystem (`scripts/deploy-target.ps1`)
- [ ] Verifikation je Patch (Logeintraege, Funktionstest)
- [ ] Optional: Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway) als Alternative evaluieren