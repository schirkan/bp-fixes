using System;
using System.Collections.Generic;
using System.IO;

namespace BpPatch.Runtime
{
    /// <summary>
    /// Wird per CreateInstanceFromAndUnwrap in die BP-AppDomain geladen und startet dort
    /// die Original-Anwendung. Der Resolver laedt unsere Laufzeit-/Hook-Assemblies aus dem
    /// externen Patch-Verzeichnis; die gepatchten BP-Assemblies werden per codeBase gebunden.
    /// </summary>
    public class Bootstrapper : MarshalByRefObject
    {
        public void Run(string bpDir, string patchDir, string planPath, string logPath, string entryAssembly, string[] args, string shadowDir = null)
        {
            var rules = PatchPlanLoader.Load(planPath);
            var resolver = new PatchResolver(bpDir, patchDir, rules, logPath, shadowDir);
            AppDomain.CurrentDomain.AssemblyResolve += resolver.Resolve;
            resolver.Log("Bootstrapper: " + rules.Count + " Regel(n), AppDomain-Base=" + AppDomain.CurrentDomain.BaseDirectory);
            resolver.Log("Bootstrapper: Apartment des startenden Threads = " + System.Threading.Thread.CurrentThread.GetApartmentState()
                + " (STA erforderlich fuer Zwischenablage/OLE)");
            try { Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory; } catch { }
            var entryPath = Path.Combine(bpDir, entryAssembly);
            if (!File.Exists(entryPath)) entryPath = Path.Combine(patchDir, entryAssembly);
            resolver.Log("Bootstrapper: starte " + entryPath);
            AppDomain.CurrentDomain.ExecuteAssembly(entryPath, args);
        }

        public override object InitializeLifetimeService() { return null; }
    }
}