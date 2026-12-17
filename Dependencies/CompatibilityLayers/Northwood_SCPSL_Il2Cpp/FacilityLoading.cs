using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MelonLoader.CompatibilityLayers;

internal static class FacilityLoading
{
    // Separate lifetime from StartupLoading, whose patches end before the menu.
    private static readonly HarmonyLib.Harmony Patches = new("MelonLoader.SCPSL.FacilityLoading");

    internal static void Install()
    {
        try
        {
            var operation = Assembly.Load("Il2CppNorthwood.SCPSL")
                .GetType("Il2CppNetworkSceneManagement.FacilityLoadingOperationBase", true);
            Patches.Patch(operation.GetMethod("InitOperation", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(FacilityLoading), nameof(QueueWind)));
        }
        catch (Exception ex) { MelonDebug.Msg($"Skipping SCP:SL facility preloading. {ex.GetBaseException().Message}"); }
    }

    // Both clips are already resident in the menu. Resolve them afresh on
    // each transition, since the previous facility may have been unloaded.
    private static void QueueWind()
    {
        try
        {
            var audio = Assembly.Load("UnityEngine.AudioModule").GetType("UnityEngine.AudioClip", true);
            var find = typeof(Resources).GetMethod("FindObjectsOfTypeAll", Type.EmptyTypes).MakeGenericMethod(audio);
            Object inside = null, outside = null;
            foreach (Object clip in (IEnumerable)find.Invoke(null, null))
            {
                if (clip == null) continue;
                switch (clip.name)
                {
                    case "Int Wind":
                        if (inside != null) return;
                        inside = clip;
                        break;
                    case "EXT Wind":
                        if (outside != null) return;
                        outside = clip;
                        break;
                }
            }

            int queued = 0;
            foreach (var clip in new[] { inside, outside })
            {
                // LoadAudioData is synchronous for clips without the background flag.
                if (clip == null || !(bool)audio.GetProperty("loadInBackground").GetValue(clip) ||
                    (bool)audio.GetProperty("preloadAudioData").GetValue(clip) ||
                    (int)audio.GetProperty("channels").GetValue(clip) != 2 ||
                    audio.GetProperty("loadType").GetValue(clip).ToString() != "DecompressOnLoad" ||
                    audio.GetProperty("loadState").GetValue(clip).ToString() != "Unloaded")
                    continue;

                if ((bool)audio.GetMethod("LoadAudioData", Type.EmptyTypes).Invoke(clip, null))
                    queued++;
            }
            if (queued > 0) MelonDebug.Msg($"SCP:SL queued {queued} wind clips for facility loading.");
        }
        catch (Exception ex) { MelonDebug.Msg($"Skipping SCP:SL wind preload. {ex.GetBaseException().Message}"); }
    }
}
