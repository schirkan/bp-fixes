# DECISIONS

## 2026-12-22 - Lokales Git-Repo ohne GitHub-Remote
Martin: 'Git repo vorerst nur lokal.' -> `git init` ohne Remote, Standard-Branch `main`.
Veroeffentlichung/Remote nur auf explizite Freigabe.

## 2026-12-22 - Projektname bp-fixes
Topic 'BP Fixes' -> bereinigter Projektordner `projects/bp-fixes/` (Workspace-Regel).

## 2026-12-23 - Eigenstaendigkeit
Martin: Projekt bleibt eigenstaendig; andere BP-Projekte (bp-analyzer, bp-generator, bp-git,
bp-log-viewer-cli) nur lesend als Referenz, kein Schreiben.

## 2026-12-23 - Patch-Mechanismus: Shadow-Anwendungsbasis + eigener Launcher
Vorgabe: keine DLL im Anwendungsverzeichnis des Zielsystems; decompilieren, externes Plugin
zur Laufzeit. Bewertete und verworfene Alternativen: `codeBase`/bindingRedirect (bei nicht
stark benannten Assemblies wirkungslos), vorab geladene Assembly (wird nicht wiederverwendet),
AppDomain-Resolver allein (Probing gewinnt). Gewaehlt: Shadow-Basis mit Junctions/Hardlinks
+ gepatchten DLLs unter Originalnamen, gestartet ueber eigenen Launcher.

## 2026-12-23 - Demo-Patch als Nachweis
Ziel: `Internationalisation.Locales.IsUnicode(string)` -> Hook im externen Plugin.
Ungepatcht `True`, gepatcht `False`; geladene Datei aus `shadow\\`, nicht aus Program Files.