# Demo-Patch: externe Umleitung einer Blue-Prism-Methode

Ziel: `Internationalisation.Locales.IsUnicode(string)` aus der BP-Installation.
Der Methodenrumpf wird beim Laden der Assembly in-memory durch `BpPatch.Runtime.Hooks.DemoHooks.IsUnicodeHook` ersetzt.
Die Originaldatei im Installationsverzeichnis bleibt unveraendert.

## Anwenden (lokal, ohne Schreibzugriff auf Program Files noetig)
```
dotnet build src\bp-fixes.slnx -c Release
.\scripts\run-demo.ps1
```
Erwartetes Ergebnis: `IsUnicode("ä") = False` und ein Eintrag in `bp-patch.log`.
Ohne Plan (leere Regeln) liefert die unveraenderte Assembly `True`.