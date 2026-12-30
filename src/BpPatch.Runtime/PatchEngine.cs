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
            return Apply(assemblyBytes, rules, log, null, newAssemblyName);
        }

        /// <summary>
        /// Wendet die Regeln an und zaehlt dabei angewendete und uebersprungene Regeln
        /// (stats). stats darf null sein.
        /// </summary>
        public static byte[] Apply(byte[] assemblyBytes, IList<PatchRule> rules, Action<string> log, PatchStats stats, string newAssemblyName = null)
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
                        stats?.MarkSkipped("Typ nicht gefunden: " + rule.TypeName);
                        continue;
                    }
                    // Der Methodenname ist in den Blue-Prism-Assemblies obfuskiert und
                    // kann sich von Version zu Version unterscheiden. Deshalb darf eine
                    // Regel alternative Namen mitbringen ("methodNames") - der erste
                    // passende gewinnt. Das erlaubt einen Plan fuer mehrere
                    // Blue-Prism-Versionen, ohne die Regeln zu duplizieren.
                    var candidateNames = new List<string>();
                    if (!string.IsNullOrEmpty(rule.MethodName)) candidateNames.Add(rule.MethodName);
                    if (rule.MethodNames != null)
                    {
                        foreach (var alt in rule.MethodNames)
                        {
                            if (string.IsNullOrEmpty(alt)) continue;
                            if (!candidateNames.Contains(alt)) candidateNames.Add(alt);
                        }
                    }
                    var methods = candidateNames
                        .Select(n => new { Name = n, Methods = type.Methods.Where(m => m.Name == n).ToList() })
                        .Where(x => x.Methods.Count > 0)
                        .SelectMany(x => x.Methods)
                        .ToList();
                    if (methods.Count == 0)
                    {
                        log?.Invoke("PatchEngine: Methode nicht gefunden " + rule.TypeName + "." + string.Join("/", candidateNames));
                        stats?.MarkSkipped("Methode nicht gefunden: " + rule.TypeName + "." + string.Join("/", candidateNames));
                        continue;
                    }
                    // Gezählt wird je Regel, nicht je Methode: eine Regel kann auf
                    // mehrere Überladungen treffen. Sie gilt als angewendet, wenn
                    // mindestens eine Überladung gepatcht wurde.
                    int appliedForRule = 0;
                    string lastFailure = null;
                    foreach (var method in methods)
                    {
                        try
                        {
                            if (string.Equals(rule.Action, "replaceBody", StringComparison.OrdinalIgnoreCase))
                                ReplaceBody(module, method, rule, log, false);
                            else if (string.Equals(rule.Action, "replaceBodyWithThis", StringComparison.OrdinalIgnoreCase))
                                ReplaceBody(module, method, rule, log, true);
                            else if (string.Equals(rule.Action, "injectHook", StringComparison.OrdinalIgnoreCase))
                                InjectHook(module, method, rule, log);
                            else
                                Trace(module, method, rule, log);

                            // Erfolg nicht am Log, sondern am erzeugten IL prüfen: die
                            // Hook-Methode muss jetzt im Rumpf aufgerufen werden. So
                            // zählt auch ein Regelteil als "übersprungen", der an
                            // einer Signatur- oder Handler-Prüfung gescheitert ist.
                            if (MethodInvokesHook(method, rule)) appliedForRule++;
                            else lastFailure = "Regel nicht wirksam: " + rule.TypeName + "." + method.Name;
                        }
                        catch (Exception ex)
                        {
                            log?.Invoke("PatchEngine: Fehler bei " + rule.TypeName + "." + rule.MethodName + ": " + ex.Message);
                            lastFailure = "Fehler bei " + rule.TypeName + "." + rule.MethodName + ": " + ex.Message;
                        }
                    }
                    if (appliedForRule > 0) stats?.MarkApplied();
                    else stats?.MarkSkipped(lastFailure ?? ("Methode nicht gefunden: " + rule.TypeName + "." + string.Join("/", candidateNames)));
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

        /// <summary>
        /// Prueft, ob die Methode im erzeugten IL die Hook-Methode aufruft.
        /// Nach einem erfolgreichen Patch muss genau das der Fall sein - so laesst sich
        /// anhand des IL (nicht anhand einer Logzeile) entscheiden, ob eine Regel
        /// wirklich gewirkt hat.
        /// </summary>
        private static bool MethodInvokesHook(MethodDef method, PatchRule rule)
        {
            if (method == null || method.Body == null) return false;
            if (string.Equals(rule.Action, "trace", StringComparison.OrdinalIgnoreCase))
                return BodyCallsMethod(method, "TraceMethodCall", "Hooks");
            return BodyCallsMethod(method, rule.HookMethod, SimpleTypeName(rule.HookType));
        }

        /// <summary>Der einfache Typname (ohne Namespace) einer vollstaendigen Typangabe.</summary>
        private static string SimpleTypeName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            int dot = fullName.LastIndexOf('.');
            return dot >= 0 ? fullName.Substring(dot + 1) : fullName;
        }

        /// <summary>Sucht im Rumpf einen Aufruf der genannten Methode (optional mit Typangabe).</summary>
        private static bool BodyCallsMethod(MethodDef method, string methodName, string declaringTypeSimpleName)
        {
            if (string.IsNullOrEmpty(methodName)) return false;
            foreach (var ins in method.Body.Instructions)
            {
                var im = ins.Operand as IMethod;
                if (im == null) continue;
                if (!string.Equals(im.Name, methodName, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(declaringTypeSimpleName))
                {
                    var dt = im.DeclaringType != null ? im.DeclaringType.Name : null;
                    if (!string.Equals(dt, declaringTypeSimpleName, StringComparison.Ordinal)) continue;
                }
                return true;
            }
            return false;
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

        /// <summary>
        /// Ersetzt den Methodenrumpf durch einen Aufruf der Hook-Methode.
        /// Bei passThis=true bekommt die Hook-Methode zusaetzlich das Zielobjekt
        /// (this) als erstes Argument - noetig, wenn der Hook auf den Zustand des
        /// aufrufenden Controls zugreifen soll (z. B. TreeView, Filter-Cache).
        /// </summary>
        private static void ReplaceBody(ModuleDefMD module, MethodDef method, PatchRule rule, Action<string> log, bool passThis)
        {
            if (method.IsAbstract || method.ImplMap != null || method.Body == null) return;
            if (method.HasGenericParameters) { log?.Invoke("PatchEngine: generische Methode uebersprungen " + method.Name); return; }

            var hookAssembly = string.IsNullOrEmpty(rule.HookAssembly) ? "BpPatch.Runtime" : rule.HookAssembly;
            var hookType = ResolveType(hookAssembly, rule.HookType);
            if (hookType == null) { log?.Invoke("PatchEngine: Hook-Typ nicht gefunden " + rule.HookType); return; }
            var hookMethod = hookType.GetMethod(rule.HookMethod, BindingFlags.Public | BindingFlags.Static);
            if (hookMethod == null) { log?.Invoke("PatchEngine: Hook-Methode nicht gefunden " + rule.HookMethod); return; }

            // dnlib fuehrt bei Instanzmethoden den this-Parameter in der Parameterliste mit.
            // Fuer den Vergleich und das erzeugte IL werden nur die echten Parameter verwendet.
            var realParams = GetRealParameters(method);
            var targetParams = realParams.Select(p => p.Type.FullName).ToList();
            var hookParamList = hookMethod.GetParameters();
            var hookParams = hookParamList.Select(p => p.ParameterType.FullName).ToList();

            if (passThis)
            {
                if (method.IsStatic) { log?.Invoke("PatchEngine: this ist bei statischer Methode nicht moeglich: " + method.Name); return; }
                if (hookParams.Count != targetParams.Count + 1 || hookParams[0] != typeof(object).FullName)
                {
                    log?.Invoke("PatchEngine: Hook-Signatur passt nicht (this + " + string.Join(",", targetParams) + " vs " + string.Join(",", hookParams) + ")");
                    return;
                }
                var rest = hookParams.Skip(1).ToList();
                if (!rest.SequenceEqual(targetParams))
                {
                    log?.Invoke("PatchEngine: Hook-Parameter passen nicht (" + string.Join(",", targetParams) + " vs " + string.Join(",", rest) + ")");
                    return;
                }
            }
            else if (targetParams.Count != hookParams.Count || !targetParams.SequenceEqual(hookParams))
            {
                log?.Invoke("PatchEngine: Hook-Signatur passt nicht (" + string.Join(",", targetParams) + " vs " + string.Join(",", hookParams) + ")");
                return;
            }

            var importedHook = module.Import(hookMethod);
            var body = method.Body;
            body.Instructions.Clear();
            body.Variables.Clear();
            body.ExceptionHandlers.Clear();
            if (passThis) body.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
            for (int i = 0; i < realParams.Count; i++)
            {
                // Der Parameter-Operand traegt den Index aus den Metadaten - bei
                // Instanzmethoden beginnt ldarg.1 mit dem ersten echten Parameter.
                body.Instructions.Add(Instruction.Create(OpCodes.Ldarg, realParams[i]));
            }
            body.Instructions.Add(Instruction.Create(OpCodes.Call, importedHook));
            body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            log?.Invoke("PatchEngine: replaceBody" + (passThis ? "WithThis" : "") + " " + method.DeclaringType.FullName + "." + method.Name + " -> " + hookType.FullName + "." + hookMethod.Name);
        }

        /// <summary>
        /// Die echten Parameter einer Methode. dnlib fuehrt bei Instanzmethoden den
        /// this-Parameter als erstes Element der Parameterliste mit - der ist hier
        /// nicht Teil der Signatur und darf nicht als Parameter behandelt werden.
        /// </summary>
        private static List<Parameter> GetRealParameters(MethodDef method)
        {
            var list = method.Parameters.ToList();
            if (method.HasThis && list.Count > 0 && list[0].Type.FullName == method.DeclaringType.FullName)
                list.RemoveAt(0);
            return list;
        }

        /// <summary>
        /// Injiziert einen Aufruf einer statischen Hook-Methode in die Zielmethode.
        /// Position: "start" (Methodenanfang) oder "end" (vor dem letzten ret ausserhalb
        /// von Exception-Handlern). Argument: "none", "this" oder "param1".
        /// </summary>
        private static void InjectHook(ModuleDefMD module, MethodDef method, PatchRule rule, Action<string> log)
        {
            if (method.IsAbstract || method.ImplMap != null || method.Body == null) return;
            if (method.HasGenericParameters) { log?.Invoke("PatchEngine: generische Methode uebersprungen " + method.Name); return; }

            var hookAssembly = string.IsNullOrEmpty(rule.HookAssembly) ? "BpPatch.Runtime" : rule.HookAssembly;
            var hookType = ResolveType(hookAssembly, rule.HookType);
            if (hookType == null) { log?.Invoke("PatchEngine: Hook-Typ nicht gefunden " + rule.HookType); return; }
            var hookMethod = hookType.GetMethod(rule.HookMethod, BindingFlags.Public | BindingFlags.Static);
            if (hookMethod == null) { log?.Invoke("PatchEngine: Hook-Methode nicht gefunden " + rule.HookMethod); return; }
            if (!hookMethod.IsStatic) { log?.Invoke("PatchEngine: Hook-Methode ist nicht statisch: " + rule.HookMethod); return; }

            var argMode = string.IsNullOrEmpty(rule.HookArgument) ? "none" : rule.HookArgument.Trim().ToLowerInvariant();
            var position = string.IsNullOrEmpty(rule.HookPosition) ? "start" : rule.HookPosition.Trim().ToLowerInvariant();
            var hookParams = hookMethod.GetParameters();
            var expectedParams = argMode == "none" ? 0 : 1;
            if (hookParams.Length != expectedParams)
            {
                log?.Invoke("PatchEngine: Hook-Parameteranzahl passt nicht (" + hookParams.Length + " vs erwartet " + expectedParams + ")");
                return;
            }
            if (expectedParams == 1 && hookParams[0].ParameterType != typeof(object))
            {
                log?.Invoke("PatchEngine: Hook-Parameter muss object sein: " + hookMethod.Name);
                return;
            }
            if (argMode == "this" && method.IsStatic) { log?.Invoke("PatchEngine: this ist bei statischer Methode nicht moeglich: " + method.Name); return; }
            if (argMode == "param1" && method.Parameters.Count < 1) { log?.Invoke("PatchEngine: param1 fehlt: " + method.Name); return; }
            if (argMode == "param2" && method.Parameters.Count < 2) { log?.Invoke("PatchEngine: param2 fehlt: " + method.Name); return; }

            var importedHook = module.Import(hookMethod);
            var instructions = method.Body.Instructions;
            var injected = new List<Instruction>();
            if (argMode == "this") injected.Add(Instruction.Create(OpCodes.Ldarg_0));
            else if (argMode == "param1") injected.Add(Instruction.Create(OpCodes.Ldarg_1));
            else if (argMode == "param2") injected.Add(Instruction.Create(OpCodes.Ldarg_2));
            injected.Add(Instruction.Create(OpCodes.Call, importedHook));

            if (position == "aftercall")
            {
                var target = rule.HookAfterMethod;
                if (string.IsNullOrEmpty(target)) { log?.Invoke("PatchEngine: hookAfterMethod fehlt fuer " + method.Name); return; }
                var callIndex = FindCallIndex(method, target);
                if (callIndex < 0)
                {
                    log?.Invoke("PatchEngine: Aufruf " + target + " in " + method.DeclaringType.FullName + "." + method.Name + " nicht gefunden");
                    return;
                }
                for (int i = 0; i < injected.Count; i++) instructions.Insert(callIndex + 1 + i, injected[i]);
                log?.Invoke("PatchEngine: injectHook " + method.DeclaringType.FullName + "." + method.Name
                    + " -> " + hookType.FullName + "." + hookMethod.Name + " (aftercall " + target + ", " + argMode + ")");
                return;
            }

            if (position == "end")
            {
                // Code direkt vor dem letzten ret einzufuegen erzeugt bei Methoden mit
                // Exception-Handlern ungueltiges IL (InvalidProgramException beim JIT):
                // der Einstiegspunkt liegt dann in der Mitte eines geschuetzten Blocks.
                // Deshalb ist "end" nur fuer Methoden ohne Exception-Handler erlaubt;
                // fuer alles andere gibt es die Position "aftercall".
                if (method.Body.ExceptionHandlers.Count > 0)
                {
                    log?.Invoke("PatchEngine: end-Injektion in " + method.DeclaringType.FullName + "." + method.Name
                        + " uebersprungen (Methode hat Exception-Handler -> ungueltiges IL; Position 'aftercall' verwenden)");
                    return;
                }

                var retIndex = FindReturnIndex(method);
                if (retIndex < 0)
                {
                    log?.Invoke("PatchEngine: kein geeignetes ret gefunden in " + method.DeclaringType.FullName + "." + method.Name);
                    return;
                }
                for (int i = 0; i < injected.Count; i++) instructions.Insert(retIndex + i, injected[i]);
            }
            else
            {
                for (int i = injected.Count - 1; i >= 0; i--) instructions.Insert(0, injected[i]);
            }
            log?.Invoke("PatchEngine: injectHook " + method.DeclaringType.FullName + "." + method.Name
                + " -> " + hookType.FullName + "." + hookMethod.Name + " (" + position + ", " + argMode + ")");
        }

        /// <summary>Index des Aufrufs der Methode mit dem angegebenen Namen.</summary>
        private static int FindCallIndex(MethodDef method, string targetName)
        {
            var instructions = method.Body.Instructions;
            for (int i = instructions.Count - 1; i >= 0; i--)
            {
                var op = instructions[i].OpCode;
                if (op != OpCodes.Call && op != OpCodes.Callvirt) continue;
                var called = instructions[i].Operand as IMethod;
                if (called == null) continue;
                if (string.Equals(called.Name, targetName, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        /// <summary>
        /// Index des letzten ret, das nicht in einem Exception-Handler liegt.
        /// Handler-Bereiche werden aus HandlerStart und dem ersten abschliessenden
        /// Terminator (endfinally, throw, rethrow, leave, ret) bestimmt - auf HandlerEnd
        /// zu vertrauen ist unzuverlaessig, weil manche Compiler das ret danach
        /// noch zum Handler zaehlen.
        /// </summary>
        private static int FindReturnIndex(MethodDef method)
        {
            var instructions = method.Body.Instructions;
            var handlerIndices = new HashSet<int>();
            foreach (var eh in method.Body.ExceptionHandlers)
            {
                int start = IndexOfInstruction(instructions, eh.HandlerStart);
                if (start < 0) continue;
                int end = start;
                while (end < instructions.Count && !IsHandlerTerminator(instructions[end])) end++;
                for (int i = start; i <= end && i < instructions.Count; i++) handlerIndices.Add(i);
            }
            for (int i = instructions.Count - 1; i >= 0; i--)
            {
                if (instructions[i].OpCode == OpCodes.Ret && !handlerIndices.Contains(i)) return i;
            }
            return -1;
        }

        private static bool IsHandlerTerminator(Instruction instruction)
        {
            var op = instruction.OpCode;
            return op == OpCodes.Ret || op == OpCodes.Endfinally || op == OpCodes.Throw
                || op == OpCodes.Rethrow || op == OpCodes.Leave || op == OpCodes.Leave_S;
        }

        private static int IndexOfInstruction(IList<Instruction> instructions, Instruction target)
        {
            if (target == null) return -1;
            for (int i = 0; i < instructions.Count; i++)
                if (ReferenceEquals(instructions[i], target)) return i;
            return -1;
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
