# Umgebungs-Inventar Blue Prism

Erstellt am 22.12.2026 (automatisiert erhoben).

## Produktversion
- Blue Prism Enterprise 7.5.1.18099 (Automate-Client, Automate.exe)
- BluePrism.Core.dll FileVersion 10.0.136.0, ProductVersion 7.5.1.18099 (release-BPE-7-5-1.39)

## Installationspfad
C:\Program Files\Blue Prism Limited\Blue Prism Automate

## Dienste / Daten
- Windows-Service Blue Prism Server -> BPServerService.exe (Beobachtung: gestoppt)
- C:\ProgramData\Blue Prism Limited\Blue Prism\Logs (jsonl-Logs: Automate, AutomateC, DotNetGateway, JavaScriptInvoker)
- SQL Server vorhanden (Microsoft SQL Server) - Verbindung fuer Central-DB noch offen

## Extension Points
- Plugins/LogPlugins.dll + Plugins/SplunkConfigFileFormat.txt
- skills/ (BP-7-Skill-Mechanik, JavaScript-basiert)
- BackwardsCompatibilityPlugins/ (Plugin_6105/6106/712/721/722.dll)
- AutomateC.exe / BluePrism.JavaScriptInvoker.exe / BluePrism.DotNetGateway.Host
- all-blueprism.js (JavaScript-Bibliothek)
- rund 200 .NET-Assemblies (BluePrism.*.dll) fuer IL-/Binary-Patches

## Relevante Kern-DLLs fuer Patches
BluePrism.Core.dll, BluePrism.Ui.Core.dll, BluePrism.Data.dll, BluePrism.Server.Core.dll, BluePrism.Ui.ApplicationModeller.dll, BluePrism.Skills.dll, BluePrism.UIAutomation.dll

## Offen
- Central-URL/Port und DB-Verbindung ermitteln (Dienst starten, Config pruefen)
- Ziel-DLL fuer ersten Patch festlegen