# BP Fixes - Blue Prism Patch-/Erweiterungsprojekt

## Ziel
Patches fuer Blue Prism Enterprise (BPE 7.5.1) bereitstellen bzw. Funktionalitaet erweitern.
Arbeitsweise: Erweiterungs-/Patchpunkte in der lokalen Installation analysieren, Aenderungen
als versionierbaren Patch (Quellcode + Build-/Apply-Skript) vorhalten, Installation damit
erneuerbar machen.

## Umgebung (verifiziert am 22.12.2026)
- Blue Prism Enterprise 7.5.1.18099 (Automate-Client)
- Installationspfad: C:\Program Files\Blue Prism Limited\Blue Prism Automate
- Server-/Central-Dienst: Windows-Service 'Blue Prism Server' -> BPServerService.exe (Status beim Check: gestoppt)
- Daten-/Konfiguration: C:\ProgramData\Blue Prism Limited\Blue Prism (Logs, NLog-Config, Messaging-Manifest)
- Admin-Zugang: Passwort liegt in Desktop-Datei 'Blue Prism Admin Password.txt' (Wert in context/credentials.md, nicht im Git)
- SQL Server (Microsoft SQL Server) ist auf dem System vorhanden
- Logs: C:\ProgramData\Blue Prism Limited\Blue Prism\Logs\*.jsonl

## Aktueller Status
- Projektordner + lokales Git-Repo (ohne GitHub-Remote) eingerichtet
- Installations-Inventar erstellt (Version, Extension Points)
- Offen: konkreten ersten Patch-Auftrag definieren

## Git
- **Repo-Typ:** lokal ohne GitHub
- **Pfad:** C:\Users\Admin\.openclaw\workspace\projects\bp-fixes
- **Remote(s):** keiner (local-only)
- **Eingerichtet am:** 22.12.2026
- **.gitignore-Status:** vorhanden
- **Standard-Branch:** main
- **Notizen:** Veroeffentlichung nur auf explizite Freigabe

## Konventionen
- Patch = Quellcode in src/ + Build-/Apply-Skript + Beschreibung in patches/
- Original-Binaries werden nie ohne Backup und Restore-Moeglichkeit ueberschrieben
- Passwoerter/Kredits ausschliesslich in context/ (git-ignored)
- Beleg je Patch: Was, wo, wie angewendet, wie verifiziert, wie zurueckgerollt

## Extension Points (Kandidaten)
- Plugins/ (z. B. LogPlugins.dll) - Log-Ausgabe erweitern
- skills/ (BP-7-Skills, JavaScript) - eigene Aktionen/Funktionen
- BackwardsCompatibilityPlugins/ - Kompatibilitaetsschicht
- all-blueprism.js, AutomateC (JavaScriptInvoker), DotNetGateway - Skript-/Gateway-Anbindung
- .NET-Assemblies (BluePrism.*.dll) - IL-Erweiterung (decompiliert unter src/decompiled/)

## Offene Punkte
1. Welche konkrete Funktionalitaet soll zuerst erweitert werden?
2. Sollen bestehende BP-nahe Projekte im Workspace (bp-analyzer, bp-generator, bp-git, bp-log-viewer-cli) mitgenutzt werden, oder bleibt bp-fixes strikt eigenstaendig?
3. Zielsystem der Patches: nur dieser Host (Automate lokal) oder auch Server/Central und weitere Clients?