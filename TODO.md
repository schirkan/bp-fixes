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
- [x] **Fix 01 Analyse**: Studio-Treeview-Filterung - Ursachen belegt (Klon + ExpandAll + Cache-Invalidierung + FindSubGroup-DFS + Rechteabfragen), Massnahmen A-H priorisiert
- [x] **Fix 02 Analyse**: Filterpersistenz - Zustand nur in `_txtFilter`, Persistenzoptionen (UserConfig empfohlen) und Fallstricke

## Offen
- [ ] Freigabe/Bau Fix 01 (Stufe 1: Debounce, kein ExpandAll, Match auf Daten, Cache nicht leeren)
- [ ] Freigabe/Bau Fix 02 (UserConfig-Properties + Wiederherstellung in GroupTreeControl)
- [ ] Messaufbau fuer Performance-Vergleich (Testdaten: Prozess-/Gruppen-/Rollenanzahl, Zielwerte)
- [ ] Zielsystem(e) festlegen (BP-Version, Pfade, Benutzerrechte, Startweg)
- [ ] Apply-/Restore-Skript fuer das Zielsystem (`scripts/deploy-target.ps1` ist vorbereitet)
- [ ] Optional: Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway) als Alternative evaluieren