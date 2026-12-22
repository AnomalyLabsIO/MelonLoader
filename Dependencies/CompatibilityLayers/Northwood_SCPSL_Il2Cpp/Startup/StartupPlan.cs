using System;
using System.Collections.Generic;

namespace MelonLoader.CompatibilityLayers;

internal enum StartupPhase { BeforePlugins, PreLoader, Loader }

// Each operation resolves its inputs first. The returned action owns application
// and any readback needed to verify it. Only scene phases have wrapper access.
internal sealed record StartupFeature(string Name, StartupPhase Phase, bool Required,
    Func<StartupScenes, Action> Prepare, Func<StartupScenes, bool> When = null,
    string DependsOn = null);

internal sealed class StartupPlan
{
    private readonly StartupFeature[] features;
    private readonly HashSet<string> completed = new();
    private readonly HashSet<StartupPhase> started = new();

    internal StartupPlan(params StartupFeature[] definitions)
    {
        features = (StartupFeature[])definitions.Clone();
        var known = new Dictionary<string, StartupFeature>();
        foreach (var feature in features)
        {
            if (feature.DependsOn is string key &&
                (!known.TryGetValue(key, out var prior) || prior.Phase > feature.Phase ||
                 (feature.Required && !prior.Required)))
                throw new ArgumentException($"Invalid dependency {feature.Name} -> {key}.");
            known.Add(feature.Name, feature);
        }
    }

    internal void Run(StartupPhase phase, StartupScenes scene = null)
    {
        if (!started.Add(phase))
            throw new InvalidOperationException($"Duplicate startup phase {phase}.");

        var pending = new List<(StartupFeature Feature, Action Apply)>();
        var available = new HashSet<string>(completed);
        foreach (var feature in features)
        {
            if (feature.Phase != phase) continue;
            try
            {
                if (feature.When != null && !feature.When(scene))
                {
                    Skip(feature, "disabled");
                    continue;
                }
                if (feature.DependsOn is string key && !available.Contains(key))
                    throw new InvalidOperationException($"Unavailable dependency {key}.");
                var apply = feature.Prepare(scene) ?? throw new InvalidOperationException("No operation.");
                pending.Add((feature, apply));
                available.Add(feature.Name);
            }
            catch (Exception ex) { Failed(feature, "prepare", ex); }
        }

        // A class initializer cannot be rolled back. Never continue past a
        // required failure, even if an earlier operation already succeeded.
        foreach (var (feature, apply) in pending)
        {
            if (feature.DependsOn is string key && !completed.Contains(key))
            {
                Failed(feature, "apply", new InvalidOperationException($"Dependency {key} did not complete."));
                continue;
            }
            try
            {
                apply();
                completed.Add(feature.Name);
                MelonDebug.Msg($"SCP:SL {phase} applied {feature.Name}.");
            }
            catch (Exception ex) { Failed(feature, "apply", ex); }
        }
    }

    private static void Failed(StartupFeature feature, string stage, Exception ex)
    {
        if (feature.Required)
            throw new InvalidOperationException($"Could not {stage} {feature.Name}.", ex);
        if (feature.Phase == StartupPhase.BeforePlugins)
            MelonLogger.Warning($"Could not {stage} SCP:SL {feature.Name}. {ex.GetBaseException().Message}");
        else
            Skip(feature, ex.GetBaseException().Message);
    }

    private static void Skip(StartupFeature feature, string reason) =>
        MelonDebug.Msg($"Skipping SCP:SL {feature.Name}. {reason}");
}
