#if WINDOWS
using System.Runtime.InteropServices;
#endif

namespace MelonLoader.Bootstrap.Utils;

internal static class WineUtils
{
    public static bool IsWine { get; }

    static WineUtils()
    {
#if WINDOWS
        if (NativeLibrary.TryLoad("ntdll.dll", out var ntdll) && ModuleSymbolRedirect.GetSymbol(ntdll, "wine_get_version") != 0)
            IsWine = true;
#endif
#if LINUX
        IsWine = false;
#endif
    }
}
