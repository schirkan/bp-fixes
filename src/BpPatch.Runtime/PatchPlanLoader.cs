using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BpPatch.Runtime
{
    public static class PatchPlanLoader
    {
        /// <summary>
        /// Laedt den Patch-Plan und schaltet die Regeln ab, deren Feature-Flag in der
        /// zentralen Config deaktiviert ist. Dadurch bleibt beim Abschalten eines Fixes
        /// der Originalcode der Blue-Prism-Installation erhalten (die Regel wird gar nicht
        /// erst angewendet).
        /// </summary>
        public static List<PatchRule> Load(string planPath)
        {
            var all = LoadAll(planPath);
            var result = new List<PatchRule>();
            foreach (var rule in all)
            {
                if (rule == null) continue;
                if (!string.IsNullOrEmpty(rule.Feature) && !BpPatchConfig.IsFeatureEnabled(rule.Feature))
                {
                    BpPatchConfig.Log("Patch-Plan: Regel " + rule.TypeName + "." + rule.MethodName
                        + " entfaellt (Feature '" + rule.Feature + "' ist deaktiviert)");
                    continue;
                }
                result.Add(rule);
            }
            return result;
        }

        /// <summary>Alle Regeln des Plans ohne Filterung.</summary>
        public static List<PatchRule> LoadAll(string planPath)
        {
            var plan = LoadPlan(planPath);
            return plan.Rules ?? new List<PatchRule>();
        }

        /// <summary>
        /// Laedt den Plan komplett (Regeln + Versionsangabe). Die Versionsangabe
        /// ("bpVersion") wird vom Launcher gegen die Zielinstallation geprueft.
        /// </summary>
        public static PatchPlan LoadPlan(string planPath)
        {
            if (!File.Exists(planPath)) return new PatchPlan { Rules = new List<PatchRule>() };
            var json = File.ReadAllText(planPath, Encoding.UTF8);
            var ser = new DataContractJsonSerializer(typeof(PatchPlan));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var plan = (PatchPlan)ser.ReadObject(ms);
                if (plan == null) return new PatchPlan { Rules = new List<PatchRule>() };
                if (plan.Rules == null) plan.Rules = new List<PatchRule>();
                return plan;
            }
        }
    }
}
