using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace BpPatch.Runtime
{
    /// <summary>
    /// AssemblyResolve-Handler fuer die BP-AppDomain: laedt fehlende Assemblies aus dem
    /// externen Patch-Verzeichnis bzw. aus dem Shadow bzw. aus der BP-Installation.
    /// </summary>
    public class PatchResolver : MarshalByRefObject
    {
        private readonly string _bpDir;
        private readonly List<string> _probeDirs = new List<string>();
        private readonly List<PatchRule> _rules;
        private readonly string _logPath;
        private readonly HashSet<string> _loading = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Unsere eigene Runtime-Assembly. Sie wird bewusst per Assembly.Load(byte[])
        /// in den Load-Kontext geladen: die gepatchten BP-Assemblies liegen im
        /// Load-Kontext (Probing ueber das Shadow-Basisverzeichnis) und koennen nur
        /// dorthin gehoerende Assemblies binden. Ein per LoadFrom geladenes
        /// BpPatch.Runtime (anderer Kontext) fuehrt sonst zu
        /// "Der Typ ... konnte nicht geladen werden".
        /// </summary>
        private Assembly _runtimeAssembly;

        private const string RuntimeAssemblyName = "BpPatch.Runtime";

        public PatchResolver(string bpDir, string patchDir, List<PatchRule> rules, string logPath, string shadowDir = null)
        {
            _bpDir = bpDir;
            _rules = rules ?? new List<PatchRule>();
            _logPath = logPath;
            // Reihenfolge der Probe-Verzeichnisse: der Shadow (lokal, enthaelt die
            // gepatchten Assemblies) zuerst, dann das Patch-Verzeichnis, dann die
            // Blue-Prism-Installation.
            if (!string.IsNullOrEmpty(shadowDir)) _probeDirs.Add(shadowDir);
            if (!string.IsNullOrEmpty(patchDir)) _probeDirs.Add(patchDir);
            _probeDirs.Add(bpDir);
        }

        public Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name;
            try { name = new AssemblyName(args.Name).Name; } catch { return null; }
            if (string.IsNullOrEmpty(name)) return null;

            // Unsere Runtime-Assembly: immer die eigene Instanz im Load-Kontext liefern,
            // sonst kann die gepatchte BP-Assembly den Hook-Typ nicht binden.
            if (string.Equals(name, RuntimeAssemblyName, StringComparison.OrdinalIgnoreCase))
                return LoadRuntimeAssembly();

            // Bereits geladene Assemblies zuerst: so teilen sich Hook-Aufruf und Hook-Logik
            // garantiert dieselbe Assembly-Instanz (der In-Memory-Zustand waere sonst geteilt).
            var alreadyLoaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == name);
            if (alreadyLoaded != null)
            {
                Log("Resolver: " + name + " bereits geladen (" + alreadyLoaded.Location + ")");
                return alreadyLoaded;
            }

            var matching = _rules.Where(r => r.TargetAssembly == name).ToList();
            if (matching.Count > 0)
            {
                var original = Path.Combine(_bpDir, name + ".dll");
                if (File.Exists(original))
                {
                    try
                    {
                        var bytes = File.ReadAllBytes(original);
                        var patched = PatchEngine.Apply(bytes, matching, m => Log(m));
                        Log("Resolver: " + name + " gepatcht (" + bytes.Length + " -> " + patched.Length + " Bytes)");
                        return Assembly.Load(patched);
                    }
                    catch (Exception ex) { Log("Resolver: Patch fehlgeschlagen fuer " + name + ": " + ex.Message); }
                }
            }

            lock (_loading)
            {
                if (_loading.Contains(name))
                {
                    Log("Resolver: Rekursion bei " + name + " - uebersprungen");
                    return null;
                }
                _loading.Add(name);
            }
            try
            {
                foreach (var dir in _probeDirs)
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    var candidate = Path.Combine(dir, name + ".dll");
                    if (!File.Exists(candidate)) continue;
                    try
                    {
                        var an = AssemblyName.GetAssemblyName(candidate);
                        if (!string.Equals(an.Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            Log("Resolver: Dateiname passt nicht zur Assembly-Identitaet (" + name + " vs " + an.Name + ") - uebersprungen");
                            continue;
                        }
                    }
                    catch (Exception ex) { Log("Resolver: Identitaet von " + candidate + " unlesbar: " + ex.Message); continue; }
                    Log("Resolver: " + name + " aus " + candidate);
                    if (PathUtil.IsRemotePath(candidate))
                    {
                        // Auf einem Netzlaufwerk ist Assembly.LoadFrom blockiert
                        // ("Es wurde versucht, eine Assembly von einer Netzwerkadresse
                        // zu laden"). Deshalb ueber Bytes laden - das ist von einem
                        // Netzpfad aus erlaubt.
                        var remoteBytes = File.ReadAllBytes(candidate);
                        var loaded = Assembly.Load(remoteBytes);
                        Log("Resolver: " + name + " von Netzlaufwerk ueber Bytes geladen");
                        return loaded;
                    }
                    return Assembly.LoadFrom(candidate);
                }
            }
            finally
            {
                lock (_loading) { _loading.Remove(name); }
            }
            return null;
        }

        /// <summary>
        /// Laedt BpPatch.Runtime in den Load-Kontext (Assembly.Load(byte[])), damit die
        /// gepatchten BP-Assemblies (Load-Kontext) den Hook-Typ binden koennen.
        /// </summary>
        private Assembly LoadRuntimeAssembly()
        {
            if (_runtimeAssembly != null) return _runtimeAssembly;
            lock (this)
            {
                if (_runtimeAssembly != null) return _runtimeAssembly;
                foreach (var dir in _probeDirs)
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string candidate = Path.Combine(dir, RuntimeAssemblyName + ".dll");
                    if (!File.Exists(candidate)) continue;
                    try
                    {
                        var bytes = File.ReadAllBytes(candidate);
                        _runtimeAssembly = Assembly.Load(bytes);
                        Log("Resolver: " + RuntimeAssemblyName + " im Load-Kontext geladen (" + candidate + ")");
                        return _runtimeAssembly;
                    }
                    catch (Exception ex)
                    {
                        Log("Resolver: " + RuntimeAssemblyName + " konnte nicht geladen werden: " + ex.Message);
                    }
                }
            }
            return null;
        }

        public void Log(string message)
        {
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " | " + message;
            try { if (!string.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, line + Environment.NewLine); } catch { }
            try { Console.WriteLine("[BP-PATCH] " + line); } catch { }
        }

        public override object InitializeLifetimeService() { return null; }
    }
}