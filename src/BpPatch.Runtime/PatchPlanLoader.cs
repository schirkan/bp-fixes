using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BpPatch.Runtime
{
    public static class PatchPlanLoader
    {
        public static List<PatchRule> Load(string planPath)
        {
            if (!File.Exists(planPath)) return new List<PatchRule>();
            var json = File.ReadAllText(planPath, Encoding.UTF8);
            var ser = new DataContractJsonSerializer(typeof(PatchPlan));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var plan = (PatchPlan)ser.ReadObject(ms);
                return plan == null || plan.Rules == null ? new List<PatchRule>() : plan.Rules;
            }
        }
    }
}