#if NET6_0_OR_GREATER
#nullable enable
namespace MelonLoader;

// Shared with the build task as source. The containing assembly supplies the owner.
internal sealed record IntegrationModule(string Target, string Entry, bool Library, string? ApiAssembly,
    string? MinVersion, string? MaxVersionExclusive, string[] Requires)
{
    internal const string Index = "MelonLoader.Integrations.v1.json";
    internal string Name(string owner) => $"{owner}.{Target}.integration";
}
#endif
