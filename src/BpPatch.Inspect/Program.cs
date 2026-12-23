using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using dnlib.DotNet;
using dnlib.DotNet.Emit;

namespace BpPatch.Inspect
{
    /// <summary>
    /// Statische Verifikation: prueft eine gepatchte Assembly auf die erwarteten
    /// Hook-Aufrufe und zeigt das IL der relevanten Methoden.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("Aufruf: BpPatch.Inspect <gepatchte.dll> [typ:method ...]");
                return 2;
            }

            string path = args[0];
            using (var module = ModuleDefMD.Load(path))
            {
                Console.WriteLine("Assembly: " + path);
                Console.WriteLine("Groesse : " + new FileInfo(path).Length + " Bytes");

                var hooks = module.GetMemberRefs()
                    .Where(m => m.FullName.IndexOf("BpPatch.Runtime.Plugin", StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(m => m.FullName)
                    .Distinct()
                    .ToList();
                Console.WriteLine();
                Console.WriteLine("Hook-Referenzen in der Assembly: " + hooks.Count);
                foreach (var h in hooks) Console.WriteLine("  " + h);

                var bpRef = module.GetAssemblyRefs().FirstOrDefault(r => r.Name == "BpPatch.Runtime");
                Console.WriteLine();
                Console.WriteLine("AssemblyRef BpPatch.Runtime: " + (bpRef == null ? "FEHLT" : bpRef.FullName));

                int failures = 0;
                for (int i = 1; i < args.Length; i++)
                {
                    var parts = args[i].Split(':');
                    if (parts.Length != 2) continue;
                    string typeName = parts[0];
                    string methodName = parts[1];
                    var type = module.Find(typeName, false);
                    if (type == null)
                    {
                        Console.WriteLine();
                        Console.WriteLine("!! Typ nicht gefunden: " + typeName);
                        failures++;
                        continue;
                    }
                    var methods = type.Methods.Where(m => m.Name == methodName).ToList();
                    Console.WriteLine();
                    Console.WriteLine("=== " + typeName + "." + methodName + " (" + methods.Count + " Treffer) ===");
                    foreach (var m in methods)
                    {
                        Console.WriteLine("--- " + m.Name + " ---");
                        if (m.Body == null) { Console.WriteLine("  (kein Rumpf)"); continue; }
                        foreach (var ins in m.Body.Instructions)
                        {
                            string operand;
                            string marker = "";
                            if (ins.Operand is Instruction target)
                            {
                                operand = "IL_" + target.Offset.ToString("X4");
                            }
                            else if (ins.Operand is IMethod called)
                            {
                                operand = called.DeclaringType == null ? called.Name : called.DeclaringType.FullName + "::" + called.Name;
                                if (operand.IndexOf("BpPatch.Runtime.Plugin", StringComparison.OrdinalIgnoreCase) >= 0) marker = "   <<< HOOK";
                            }
                            else
                            {
                                operand = (ins.Operand as string) ?? (ins.Operand == null ? "" : ins.Operand.ToString());
                            }
                            Console.WriteLine("  " + ins.OpCode + " " + operand + marker);
                        }
                    }
                }

                if (hooks.Count == 0) { Console.WriteLine(); Console.WriteLine("ERGEBNIS: KEINE HOOKS GEFUNDEN"); failures++; }
                else Console.WriteLine();
                Console.WriteLine(failures == 0 ? "ERGEBNIS: OK" : "ERGEBNIS: " + failures + " PROBLEM(E)");
                return failures == 0 ? 0 : 1;
            }
        }
    }
}
