# specs/

Spezifikationen je Patch/Feature: Analyse, Design, Umsetzung und Nachweis.
Die Projektuebersicht mit allen Fixes, Bedienung und Ordnerstruktur steht in
[../README.md](../README.md).

## Uebersicht

| Datei | Inhalt |
|-------|--------|
| [environment-inventory.md](environment-inventory.md) | Ist-Zustand der Blue-Prism-Installation (Version, Pfade, Dienste, Rechte) |
| [patch-strategie.md](patch-strategie.md) | Schichten der Erweiterung (JS/Skills, Plugins/Logging, IL) |
| [runtime-extension-mechanism.md](runtime-extension-mechanism.md) | **Kernspec**: Shadow-Anwendungsbasis + eigener Launcher, Loader-Fallen, Nachweis, Deployment |
| [central-config-feature-flags.md](central-config-feature-flags.md) | zentrale Config mit Feature-Flags fuer alle Fixes |
| [fix-01-studio-treeview-filter-performance.md](fix-01-studio-treeview-filter-performance.md) | Studio-Filterlauf: Ursachen + Massnahmen, Fix 01 |
| [fix-02-studio-tree-filter-persistenz.md](fix-02-studio-tree-filter-persistenz.md) | Persistenzoptionen des Filterwerts + Fallstricke, Fix 02 |
| [fix-03-control-room-render-performance.md](fix-03-control-room-render-performance.md) | Control Room: Messpunkte, Stufe 1/2, Fix 03 |
| [fix-04-editor-toolbar-layout.md](fix-04-editor-toolbar-layout.md) | Analyse (1-8) + Umsetzung (9) der Editor-Toolbars, Fix 04 |
| [fix-05-editor-close-studio-refresh.md](fix-05-editor-close-studio-refresh.md) | Schliessen des Editors ohne Studio-Refresh, Fix 05 |
| [fix-06-reset-zoom-on-load.md](fix-06-reset-zoom-on-load.md) | Startzoom 100 % ohne XML-Aenderung, Fix 06 |
| [fix-07-global-zoom.md](fix-07-global-zoom.md) | ein Zoom gilt fuer alle Seiten, Fix 07 |
| [fix-08-shift-wheel-tab-switch.md](fix-08-shift-wheel-tab-switch.md) | Mausradbelegung: Shift wechselt die Pages, Fix 08 |

## Lesereihenfolge

1. [../README.md](../README.md) - Ueberblick, Bedienung, Ordnerstruktur
2. [runtime-extension-mechanism.md](runtime-extension-mechanism.md) - wie der Mechanismus funktioniert
3. [central-config-feature-flags.md](central-config-feature-flags.md) - wie Fixes ein- und ausgeschaltet werden
4. die Fix-Specs - Analyse und Umsetzung je Fix

Status und offene Punkte: [../TODO.md](../TODO.md).
Entscheidungen mit Begruendung: [../DECISIONS.md](../DECISIONS.md).
