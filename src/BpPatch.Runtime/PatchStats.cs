using System.Collections.Generic;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Zaehlt, wie viele Patch-Regeln tatsaechlich angewendet wurden und welche
    /// uebersprungen wurden. Das ist der wichtigste Sicherheitsnetz gegen einen
    /// stillen Fehlschlag: passt keine einzige Regel zur Blue-Prism-Version der
    /// Zielinstallation (z. B. weil dort eine andere Version installiert ist als die,
    /// gegen die die Regeln gebaut wurden), startet Blue Prism zwar - aber ohne einen
    /// einzigen Fix. Der Launcher bricht in dem Fall ab, statt still zu scheitern.
    /// </summary>
    public class PatchStats
    {
        /// <summary>Anzahl erfolgreich angewendeter Regeln.</summary>
        public int Applied;

        /// <summary>Anzahl uebersprungener Regeln (Methode/Typ nicht gefunden, Signatur passt nicht).</summary>
        public int Skipped;

        /// <summary>Kurze Beschreibung der Ueberspruenge (max. 50 Eintraege).</summary>
        public readonly List<string> SkippedDetails = new List<string>();

        public void MarkApplied()
        {
            Applied++;
        }

        public void MarkSkipped(string detail)
        {
            Skipped++;
            if (!string.IsNullOrEmpty(detail) && SkippedDetails.Count < 50) SkippedDetails.Add(detail);
        }

        /// <summary>Fasst die Statistik fuer eine Assemblies-Gruppe zusammen.</summary>
        public void Merge(PatchStats other)
        {
            if (other == null) return;
            Applied += other.Applied;
            Skipped += other.Skipped;
            foreach (var d in other.SkippedDetails)
            {
                if (SkippedDetails.Count >= 50) break;
                SkippedDetails.Add(d);
            }
        }
    }
}
