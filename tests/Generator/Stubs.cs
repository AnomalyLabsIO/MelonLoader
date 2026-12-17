namespace MelonLoader.Il2CppAssemblyGenerator;

internal static class Core
{
    internal static readonly Log Logger = new();
    internal static HttpClient webClient;
    internal static bool AssemblyGenerationNeeded;
}

internal static class Config
{
    internal static void Save() { }
}

internal class LoaderConfig
{
    internal static readonly LoaderConfig Current = new();
    internal LoaderConfig UnityEngine => this;
    internal bool ForceOfflineGeneration { get; set; }
}

internal class Log
{
    internal readonly List<string> Messages = new();
    internal void Msg(string text) { lock (Messages) Messages.Add(text); }
    internal void Warning(string text) => Msg(text);
    internal void Error(string text) => Msg(text);
}
