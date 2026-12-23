using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BpPatch.Runtime;

namespace BpPatch.Demo
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var bpDir = args.Length > 0 ? args[0] : @"C:\Program Files\Blue Prism Limited\Blue Prism Automate";
            var patchDir = args.Length > 1 ? args[1] : AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            var planPath = args.Length > 2 ? args[2] : Path.Combine(patchDir, "patch.json");
            var logPath = args.Length > 3 ? args[3] : Path.Combine(patchDir, "bp-patch.log");

            Console.WriteLine("BP-Patch-Demo");
            Console.WriteLine("  bpDir    : " + bpDir);
            Console.WriteLine("  patchDir : " + patchDir);
            Console.WriteLine("  plan     : " + planPath);

            var rules = PatchPlanLoader.Load(planPath);
            Console.WriteLine("  Regeln   : " + rules.Count);

            var resolver = new PatchResolver(bpDir, patchDir, rules, logPath);
            AppDomain.CurrentDomain.AssemblyResolve += resolver.Resolve;

            Console.WriteLine("Geladene Assemblies (vorher): " + string.Join(", ", System.Linq.Enumerable.Select(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name + " " + a.GetName().Version)));
            Console.WriteLine("APP_CONFIG_FILE: " + AppDomain.CurrentDomain.GetData("APP_CONFIG_FILE"));
            try
            {
                var direct = Assembly.Load(new AssemblyName("BpPatched.Internationalisation, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"));
                Console.WriteLine("direkt geladen: " + direct.FullName + " | " + direct.Location);
            }
            catch (Exception ex) { Console.WriteLine("direkt geladen FEHLER: " + ex.Message); }
            var fullName = AssemblyName.GetAssemblyName(System.IO.Path.Combine(bpDir, "Internationalisation.dll"));
            var asm = Assembly.Load(fullName);
            Console.WriteLine("Geladene Assemblies (nachher): " + string.Join(", ", System.Linq.Enumerable.Select(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name + " " + a.GetName().Version)));
            Console.WriteLine("asm-Instanz: " + asm.FullName + " | Location=" + (asm.Location == "" ? "<memory>" : asm.Location));
            var type = asm.GetType("Internationalisation.Locales", true);
            var method = type.GetMethod("IsUnicode", new[] { typeof(string) });
            var result = (bool)method.Invoke(null, new object[] { "ä" });

            var raw = System.IO.File.ReadAllBytes(System.IO.Path.Combine(bpDir, "Internationalisation.dll"));
            var original = Assembly.Load(raw);
            Console.WriteLine("Ressourcen original : " + string.Join(",", original.GetManifestResourceNames()));
            Console.WriteLine("Ressourcen gepatcht : " + string.Join(",", asm.GetManifestResourceNames()));

            var packMethod = type.GetMethod("GetCefLanguagePack", new[] { typeof(string) });
            var pack = packMethod == null ? "<n/a>" : (string)packMethod.Invoke(null, new object[] { "de-DE" });

            Console.WriteLine();
            Console.WriteLine("IsUnicode(\"ä\") = " + result);
            Console.WriteLine("GetCefLanguagePack(\"de-DE\") = " + pack);
            var verdict = result ? "Originalverhalten (kein Patch aktiv)" : "GEPATCHT (Hook aus externem Plugin ausgefuehrt)";
            Console.WriteLine("  -> " + verdict);
            try
            {
                var logFile = Environment.GetEnvironmentVariable("BP_PATCH_LOG");
                if (string.IsNullOrEmpty(logFile)) logFile = Path.Combine(patchDir, "bp-patch.log");
                File.AppendAllText(logFile, "DEMO | IsUnicode=" + result + " | " + verdict + " | asm=" + asm.FullName + " | loc=" + (asm.Location == "" ? "<memory>" : asm.Location) + Environment.NewLine);
            }
            catch { }
            return 0;
        }
    }
}