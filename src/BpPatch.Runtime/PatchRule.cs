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
        /// <summary>
        /// Alternative Methodennamen fuer andere Blue-Prism-Versionen. Die Namen der
        /// Blue-Prism-Assemblies sind obfuskiert und unterscheiden sich je Version
        /// (z. B. 7.4.1 vs. 7.5.1). Der erste existierende Name gewinnt.
        /// </summary>
        [DataMember(Name = "methodNames", EmitDefaultValue = false)] public List<string> MethodNames { get; set; }
        /// <summary>"trace" (Methodenaufruf loggen), "replaceBody" (Methodenrumpf durch Hook ersetzen)
        /// oder "injectHook" (Hook-Aufruf in die Methode einfuegen).</summary>
        [DataMember(Name = "action")] public string Action { get; set; }
        [DataMember(Name = "hookAssembly")] public string HookAssembly { get; set; }
        [DataMember(Name = "hookType")] public string HookType { get; set; }
        [DataMember(Name = "hookMethod")] public string HookMethod { get; set; }
        /// <summary>Argument des Hooks: "none", "this" oder "param1".</summary>
        [DataMember(Name = "hookArgument")] public string HookArgument { get; set; }
        /// <summary>Einfuegeposition: "start" (Methodenanfang), "end" (vor dem letzten ret)
        /// oder "aftercall" (direkt nach dem Aufruf der Methode aus HookAfterMethod).</summary>
        [DataMember(Name = "hookPosition")] public string HookPosition { get; set; }
        /// <summary>Methodenname, deren Aufruf als Einfuegepunkt dient (Position "aftercall").</summary>
        [DataMember(Name = "hookAfterMethod")] public string HookAfterMethod { get; set; }
        /// <summary>
        /// Feature-Flag, das diese Regel steuert (siehe BpPatchConfig). Ist das Flag in
        /// der zentralen Config deaktiviert, wird die Regel nicht angewendet - dann bleibt
        /// der Originalcode der Blue-Prism-Installation erhalten.
        /// </summary>
        [DataMember(Name = "feature", EmitDefaultValue = false)] public string Feature { get; set; }
    }

    [DataContract]
    public class PatchPlan
    {
        [DataMember(Name = "rules")] public List<PatchRule> Rules { get; set; }
        /// <summary>
        /// Blue-Prism-Version, gegen die dieser Plan gebaut wurde (z. B. "7.5.1").
        /// Der Launcher vergleicht sie mit der Version der Zielinstallation und
        /// warnt deutlich, wenn sie abweicht.
        /// </summary>
        [DataMember(Name = "bpVersion", EmitDefaultValue = false)] public string BpVersion { get; set; }
    }
}
