using System;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace MelonLoader.CompatibilityLayers;

// Interop visits several regions for each signature. Cache only a search hint.
// Interop still owns region selection, xrefs and fallback order.
internal sealed class Il2CppInteropSignatureFix
{
    [ThreadStatic] private static Il2CppInteropSignatureFix last;
    private readonly string pattern, mask;
    private readonly int anchor;

    internal static void Install()
    {
        var type = typeof(ClassInjector).Assembly.GetType("Il2CppInterop.Runtime.MemoryUtils");
        var method = type?.GetMethod("FindSignatureInBlock", BindingFlags.Public | BindingFlags.Static,
            null, [typeof(IntPtr), typeof(long), typeof(string), typeof(string), typeof(long)], null);
        if (method?.ReturnType != typeof(IntPtr))
            throw new MissingMethodException(type?.FullName, "FindSignatureInBlock");
        var patches = new HarmonyLib.Harmony("MelonLoader.SCPSL.SignatureSearch");
        try
        {
            patches.Patch(method, new HarmonyMethod(typeof(Il2CppInteropSignatureFix), nameof(Find)));
            MelonEvents.OnApplicationDefiniteQuit.Subscribe(patches.UnpatchSelf);
        }
        catch
        {
            MelonEvents.OnApplicationDefiniteQuit.Unsubscribe(patches.UnpatchSelf);
            patches.UnpatchSelf();
            throw;
        }
    }

    private Il2CppInteropSignatureFix(string pattern, string mask, ReadOnlySpan<byte> region)
    {
        this.pattern = pattern;
        this.mask = mask;
        // A common first byte produces millions of candidate positions. A small sample lets
        // Span.IndexOf skip to a rarer fixed byte. Every candidate still gets the full check.
        Span<int> counts = stackalloc int[256];
        counts.Clear();
        foreach (byte b in region[..Math.Min(region.Length, 16384)])
            counts[b]++;
        anchor = -1;
        for (int i = 0; i < mask.Length; i++)
            if (mask[i] != '?' && (anchor < 0 || counts[(byte)pattern[i]] < counts[(byte)pattern[anchor]]))
                anchor = i;
    }

    private static unsafe bool Find(IntPtr __0, long __1, string __2, string __3, long __4, ref IntPtr __result)
    {
        if (__0 == IntPtr.Zero || __1 is < 65536 or > int.MaxValue || __2 == null ||
            string.IsNullOrEmpty(__3) || __2.Length < __3.Length)
            return true;

        var region = new ReadOnlySpan<byte>((void*)__0, (int)__1);
        if (last == null || last.pattern != __2 || last.mask != __3)
            last = new Il2CppInteropSignatureFix(__2, __3, region);
        if (last.anchor < 0)
            return true;
        int index = last.IndexOf(region);
        __result = index < 0 ? IntPtr.Zero : (nint)(__0.ToInt64() + index + __4);
        return false;
    }

    private int IndexOf(ReadOnlySpan<byte> region)
    {
        int pos = 0;
        while (pos <= region.Length - mask.Length)
        {
            int next = region.Slice(pos + anchor).IndexOf((byte)pattern[anchor]);
            if (next < 0)
                break;
            pos += next;
            if (pos > region.Length - mask.Length)
                break;
            int i = 0;
            while (i < mask.Length && (mask[i] == '?' || region[pos + i] == (byte)pattern[i]))
                i++;
            if (i == mask.Length)
                return pos;
            pos++;
        }
        return -1;
    }
}
