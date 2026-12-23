using System.Collections.Generic;
using System.Runtime.Serialization;

namespace BpPatch.Runtime
{
    [DataContract]
    public class PatchRule
    {
        [DataMember(Name = "targetAssembly")] public string TargetAssembly { get; set; }
        [DataMember(Name = "typeName")] public string TypeName { get; set; }
        [DataMember(Name = "methodName")] public string MethodName { get; set; }
        /// <summary>"trace" (Methodenaufruf loggen) oder "replaceBody" (Methodenrumpf durch Hook ersetzen).</summary>
        [DataMember(Name = "action")] public string Action { get; set; }
        [DataMember(Name = "hookAssembly")] public string HookAssembly { get; set; }
        [DataMember(Name = "hookType")] public string HookType { get; set; }
        [DataMember(Name = "hookMethod")] public string HookMethod { get; set; }
    }

    [DataContract]
    public class PatchPlan
    {
        [DataMember(Name = "rules")] public List<PatchRule> Rules { get; set; }
    }
}