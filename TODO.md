# TODO - BP Fixes

## Erledigt
- [x] Projektordner + lokales Git-Repo (kein Remote)
- [x] Umgebungs-Inventar (BPE 7.5.1.18099, .NET Framework 4.8)
- [x] Decompile-Toolchain: ILSpy (dotnet tool install -g ilspycmd), `scripts/decompile.ps1`
- [x] IL-Patch-Engine (dnlib) mit `trace`, `replaceBody` und `injectHook`
- [x] Patch-Plan-Format (`patch.json`) + externer Hook-Assemblies
- [x] Shadow-Anwendungsbasis (Junctions/Hardlinks) + eigener Launcher
- [x] Nachweis: gepatchte Assembly wird aus externem Ordner geladen, Hook laeuft, Original bleibt unangetastet
- [x] Echter Start von Automate.exe unter dem Launcher (BP-Log: Process=BpLauncher)
- [x] **Fix 01 Analyse**: Studio-Treeview-Filterung - Ursachen belegt (Klon + ExpandAll + Cache-Invalidierung + FindSubGroup-DFS + Rechteabfragen), Massnahmen A-H priorisiert
- [x] **Fix 02 Analyse**: Filterpersistenz - Zustand nur in `_txtFilter`, Persistenzoptionen (UserConfig empfohlen) und Fallstricke
- [x] **Fix 02 umgesetzt (In-Memory)**: 3 Hooks in `AutomateUI.dll` (aql/aqm/ctlDevelopView.OnLoad),
      Hook-Klasse `StudioFilterHooks` mit statischem Wert, Patch-Plan `patches/fix-02-studio-filter-memory`
- [x] Verifikationswerkzeuge: `BpPatch.Inspect` (statischer IL-Nachweis), `BpPatch.Test` (Logik-, Restore- und Laufzeit-Rauchtest),
      `--prepare-only` im Launcher fuer Patch ohne App-Start

## Offen
- [x] **Fix 03 Stufe 1 gebaut**: Repaint-Bundelung um den Queue-Baumaufbau (`hx()`) - ein
      Repaint statt 200; Mess-Hooks fuer OnLoad, Queue-Baum, RefreshView und rechte Seite.
      Plan: `patches/fix-03-control-room-render-performance/patch.json`,
      Spec: `specs/fix-03-control-room-render-performance.md`
- [ ] **Fix 03 Messung im Studio**: Logzeilen `ControlRoomPerf.*` auswerten (Dauer/Knoten)
- [ ] **Fix 03 Stufe 2**: doppelte Materialisierung und Queue-Baum-Cache (C/D) sowie
      Rechte-Cache (F) - brauchen einen anderen Mechanismus als den Hook (Rumpf von `hx()`
      nutzt obfuskierte Ressourcen-IDs). Nutzhang bei 200 Queues / 2 Gruppen: Server-Roundtrip
      mit effektiven Rechten je Queue
- [ ] **Erneuter GUI-Test** nach der STA-Reparatur des Launchers (Zwischenablage/Paste im Login,
      Studio-Oberflaeche nach dem Login, Studio-Filterverhalten)
- [ ] **GUI-Test Fix 02**: Martin prueft im Studio, ob der Filter beim Verlassen und Wiedereinsteigen
      in den Studio-Tab erhalten bleibt (nur In-Memory, kein Neustart-Survivor).
      Technisch abgesichert durch Integrationstest TC-1..TC-3 mit echten BP-Typen
      (der Wert wird jetzt bereits beim Tippen gemerkt, nicht erst beim Apply)
- [x] **Fix 01 Stufe 1 gebaut**: `GroupTreeControl.aps` ersetzt (neue Engine-Aktion `replaceBodyWithThis`),
      Hook `StudioFilterPerf` mit Debounce (300 ms), gezieltem Expandieren, Match auf `TreeNode.Name`
      (OrdinalIgnoreCase, mit Fallback auf den lokalisierten Anzeigamenamen) und `ClearGroupCache`
      nur zu Beginn einer Filtersitzung; Tests gegen den echten `FilterableTreeView` gruen
- [ ] **GUI-/Performance-Test Fix 01** (Log: StudioFilterPerf.*) im Studio: Tastendruckreaktion, Filterlauf-Zeit, Knotenzahl
      (Logzeilen `StudioFilterPerf.Filter angewandt: ...`); Vergleich mit dem ungepatchten Stand
- [ ] Messaufbau fuer Performance-Vergleich (Testdaten: Prozess-/Gruppen-/Rollenanzahl, Zielwerte)
- [ ] Zielsystem(e) festlegen (BP-Version, Pfade, Benutzerrechte, Startweg)
- [ ] Apply-/Restore-Skript fuer das Zielsystem (`scripts/deploy-target.ps1` ist vorbereitet)
- [ ] Optional: Variante D (Out-of-Process-Extension via JavaScriptInvoker/DotNetGateway) als Alternative evaluieren
