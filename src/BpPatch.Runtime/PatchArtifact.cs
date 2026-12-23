namespace BpPatch.Runtime
{
    /// <summary>Ergebnis einer Patch-Vorbereitung: Original-Assembly -> extern benannte Patch-Assembly.</summary>
    public class PatchArtifact
    {
        public string OriginalName { get; set; }
        public string OriginalVersion { get; set; }
        public string NewName { get; set; }
        public string FilePath { get; set; }
    }
}