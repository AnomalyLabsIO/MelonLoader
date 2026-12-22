#if NET6_0_OR_GREATER && !BOOTSTRAP
[assembly: System.Reflection.AssemblyMetadata("MelonLoader.Distribution", MelonLoader.LoaderDisplay.Distribution)]
#endif

namespace MelonLoader;

internal static class LoaderDisplay
{
    // Keep the distribution label separate from the version used for mod compatibility.
    internal const string Distribution = "SL";

    internal static string NameAndVersion(string version)
    {
        var name = LoaderConfig.Current.Loader.Theme == LoaderConfig.CoreConfig.LoaderTheme.Lemon
            ? "LemonLoader" : "MelonLoader";
        return $"{name} v{version}-{Distribution}";
    }
}
