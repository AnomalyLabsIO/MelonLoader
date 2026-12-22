using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace MelonLoader.CompatibilityLayers;

// Generated game types are available after interop generation.
internal static class StartupTranslations
{
    private const string OldEnglish = "Translations/English (default)";
    private const string English = "Translations/en";
    private static Func<string, Il2CppStringArray> keys, fallbackKeys;
    [ThreadStatic] private static int itemLimit;

    internal static void PrepareCatalog(Type reader)
    {
        var path = reader.GetMethod("GetTranslationPath", Type.EmptyTypes);
        var getPath = path.CreateDelegate<Func<string>>();
        var loaded = reader.GetProperty("EverLoaded").GetMethod.CreateDelegate<Func<bool>>();
        var refresh = reader.GetMethod("Refresh", Type.EmptyTypes).CreateDelegate<Action>();
        if (getPath() is string selected && IsObsoleteEnglish(selected))
        {
            var patches = new HarmonyLib.Harmony("MelonLoader.SCPSL.StartupTranslations");
            patches.Patch(path, postfix: new HarmonyMethod(typeof(StartupTranslations), nameof(ResolveEnglish)));
        }

        // Death reasons can initialize before the first translation scene callback.
        if (!loaded())
            refresh();
    }

    internal static void PrepareItems(Type reader, Type items)
    {
        var reload = items.GetMethod("ReloadTranslations", Type.EmptyTypes);
        var get = reader.GetMethod("TryGet", [typeof(string), typeof(int), typeof(string).MakeByRefType()]);
        if (reload?.IsStatic != true || reload.ReturnType != typeof(void) ||
            get?.IsStatic != true || get.ReturnType != typeof(bool))
            throw new MissingMethodException("Unrecognized item translation API.");

        keys = reader.GetMethod("GetKeys", [typeof(string)]).CreateDelegate<Func<string, Il2CppStringArray>>();
        fallbackKeys = reader.GetMethod("GetFallbackKeys", [typeof(string)]).CreateDelegate<Func<string, Il2CppStringArray>>();
        var patches = new HarmonyLib.Harmony("MelonLoader.SCPSL.StartupTranslations.Items");
        try
        {
            patches.Patch(reload, new HarmonyMethod(typeof(StartupTranslations), nameof(BeginItems)),
                finalizer: new HarmonyMethod(typeof(StartupTranslations), nameof(EndItems)));
            patches.Patch(get, new HarmonyMethod(typeof(StartupTranslations), nameof(CheckItemRow)));
        }
        catch
        {
            patches.UnpatchSelf();
            throw;
        }
    }

    // An empty directory or one with just backup copies can shadow the real catalog.
    // Keep all selected languages, customized files and the saved preference intact.
    private static bool IsObsoleteEnglish(string path) =>
        path == OldEnglish && Directory.Exists(path) && File.Exists(English + "/manifest.json") &&
        File.Exists(English + "/DeathReasons.txt") &&
        Directory.EnumerateFiles(path).All(file => file.EndsWith(" - Copy.txt", StringComparison.OrdinalIgnoreCase));

    private static void ResolveEnglish(ref string __result)
    {
        if (__result == OldEnglish)
            __result = English;
    }

    // ReloadTranslations enumerates until TryGet returns false. Its final probe
    // otherwise asks the fallback reader for a nonexistent row on every scene.
    private static void BeginItems(out int __state)
    {
        __state = itemLimit;
        itemLimit = 0;
        try
        {
            if (keys("Items") is { Length: > 0 } local && fallbackKeys("Items") is { Length: > 0 } fallback)
                itemLimit = Math.Max(local.Length, fallback.Length);
        }
        catch (Exception ex) { MelonDebug.Msg($"Skipping SCP:SL item table bounds. {ex.GetBaseException().Message}"); }
    }

    private static void EndItems(int __state) => itemLimit = __state;

    private static bool CheckItemRow(string __0, int __1, ref string __2, ref bool __result)
    {
        if (itemLimit == 0 || __1 != itemLimit || __0 != "Items")
            return true;
        __2 = null;
        __result = false;
        return false;
    }
}
