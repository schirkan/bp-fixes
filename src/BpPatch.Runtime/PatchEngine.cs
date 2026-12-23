using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BpPatch.Runtime.Plugin;
using dnlib.DotNet;
using dnlib.DotNet.Emit;

namespace BpPatch.Runtime
{
    /// <summary>
    /// IL-Patch-Engine (dnlib). arbeitet auf einer Kopie der Original-Assembly im Speicher;
    /// die Datei im Blue-Prism-Installationsverzeichnis wird nie veraendert.
    /// </summary>
    public static class PatchEngine
    {
        public static byte[] Apply(byte[] assemblyBytes, IList<PatchRule> rules, Action<string> log, string newAssemblyName = null)
        {
            if (rules == null || rules.Count == 0) return assemblyBytes;
            log?.Invoke("PatchEngine: " + rules.Count + " Regel(n)");
            using (var inStream = new MemoryStream(assemblyBytes))
            using (var module = ModuleDefMD.Load(inStream))
            {
                foreach (var rule in rules)
                {
                    if (rule == null || string.IsNullOrEmpty(rule.TypeName) || string.IsNullOrEmpty(rule.MethodName)) continue;
                    var type = module.Find(rule.TypeName, false);
                    if (type == null)
                    {
                        log?.Invoke("PatchEngine: Typ nicht gefunden " + rule.TypeName);
                        continue;
                    }
                    var methods = type.Methods.Where(m => m.Name == rule.MethodName).ToList();
                    if (methods.Count == 0)
                    {
                        log?.Invoke("PatchEngine: Methode nicht gefunden " + rule.TypeName + "." + rule.MethodName);
                        continue;
                    }
                    foreach (var method in methods)
                    {
                        try
                        {
                            if (string.Equals(rule.Action, "replaceBody", StringComparison.OrdinalIgnoreCase))
                                ReplaceBody(module, method, rule, log);
                            else
                                Trace(module, method, rule, log);
                        }
                        catch (Exception ex)
                        {
                            log?.Invoke("PatchEngine: Fehler bei " + rule.TypeName + "." + rule.MethodName + ": " + ex.Message);
                        }
                    }
                }
                if (!string.IsNullOrEmpty(newAssemblyName))
                {
                    module.Assembly.Name = new UTF8String(newAssemblyName);
                    module.Assembly.Version = new Version(1, 0, 0, 0);
                    module.Assembly.Culture = new UTF8String("");
                    module.Assembly.PublicKey = new PublicKey();
                    log?.Invoke("PatchEngine: Assembly umbenannt -> " + newAssemblyName);
                }
                var outStream = new MemoryStream();
                module.Write(outStream);
                return outStream.ToArray();
            }
        }

        private static void Trace(ModuleDefMD module, MethodDef method, PatchRule rule, Action<string> log)
        {
            if (method.IsAbstract || method.ImplMap != null || method.Body == null) return;
            var hook = module.Import(typeof(Hooks).GetMethod("TraceMethodCall"));
            var instructions = method.Body.Instructions;
            if (instructions.Count == 0) return;
            instructions.Insert(0, Instruction.Create(OpCodes.Call, hook));
            instructions.Insert(0, Instruction.Create(OpCodes.Ldstr, method.Name));
            instructions.Insert(0, Instruction.Create(OpCodes.Ldstr, method.DeclaringType.FullName));
            log?.Invoke("PatchEngine: trace " + method.DeclaringType.FullName + "." + method.Name);
        }

        private static void ReplaceBody(ModuleDefMD module, MethodDef method, PatchRule rule, Action<string> log)
        {
            if (method.IsAbstract || method.ImplMap != null || method.Body == null) return;
            if (method.HasGenericParameters) { log?.Invoke("PatchEngine: generische Methode uebersprungen " + method.Name); return; }

            var hookAssembly = string.IsNullOrEmpty(rule.HookAssembly) ? "BpPatch.Runtime" : rule.HookAssembly;
            var hookType = ResolveType(hookAssembly, rule.HookType);
            if (hookType == null) { log?.Invoke("PatchEngine: Hook-Typ nicht gefunden " + rule.HookType); return; }
            var hookMethod = hookType.GetMethod(rule.HookMethod, BindingFlags.Public | BindingFlags.Static);
            if (hookMethod == null) { log?.Invoke("PatchEngine: Hook-Methode nicht gefunden " + rule.HookMethod); return; }

            var targetParams = method.Parameters.Select(p => p.Type.FullName).ToList();
            var hookParams = hookMethod.GetParameters().Select(p => p.ParameterType.FullName).ToList();
            if (targetParams.Count != hookParams.Count || !targetParams.SequenceEqual(hookParams))
            {
                log?.Invoke("PatchEngine: Hook-Signatur passt nicht (" + string.Join(",", targetParams) + " vs " + string.Join(",", hookParams) + ")");
                return;
            }

            var importedHook = module.Import(hookMethod);
            var body = method.Body;
            body.Instructions.Clear();
            body.Variables.Clear();
            body.ExceptionHandlers.Clear();
            for (int i = 0; i < method.Parameters.Count; i++)
                body.Instructions.Add(Instruction.Create(OpCodes.Ldarg, method.Parameters[i]));
            body.Instructions.Add(Instruction.Create(OpCodes.Call, importedHook));
            body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            log?.Invoke("PatchEngine: replaceBody " + method.DeclaringType.FullName + "." + method.Name + " -> " + hookType.FullName + "." + hookMethod.Name);
        }

        private static Type ResolveType(string assemblyName, string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;
            var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == assemblyName);
            if (loaded != null)
            {
                var t = loaded.GetType(typeName, false);
                if (t != null) return t;
            }
            try { return Type.GetType(typeName + ", " + assemblyName, false); } catch { return null; }
        }
    }
}