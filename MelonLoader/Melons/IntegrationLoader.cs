#if NET6_0_OR_GREATER
#nullable enable
using MelonLoader.Melons;
using Semver;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Text.Json;
using Assembly = System.Reflection.Assembly;
using Participant = MelonLoader.MelonStartup.Participant;

namespace MelonLoader;

internal static class IntegrationLoader
{
    private sealed record Connection(string Id, string[] Requires, MelonIntegrationContext Context);
    private static readonly List<Connection> Active = new();

    internal static void Start(List<Participant> ready)
    {
        // Keep selection and the graph out of the JIT path for ordinary mods.
        var bundles = new List<(Assembly, string[])>();
        int count = 0;
        foreach (var participant in ready)
        {
            if (!participant.Current) continue;
            count++;
            var assembly = participant.Mod.MelonAssembly.Assembly;
            if (assembly.IsDynamic) continue;
            try
            {
                var names = assembly.GetManifestResourceNames();
                if (names.Length >= 2 && Array.IndexOf(names, IntegrationModule.Index) >= 0)
                    bundles.Add((assembly, names));
            }
            catch (Exception ex) { MelonLogger.Warning($"Cannot inspect integration resources in {assembly.FullName}. {ex.Message}"); }
        }
        var files = count >= 2 ? DiscoverExternal() : new List<IntegrationCandidate>();
        if (bundles.Count != 0 || files.Count != 0)
            Select(ready, bundles, files);
    }

    private static void Select(List<Participant> ready, List<(Assembly, string[])> bundles, List<IntegrationCandidate> files)
    {
        var endpoints = new Dictionary<string, Participant>(StringComparer.Ordinal);
        var ambiguous = new List<string>();
        foreach (var group in ready.Where(p => p.Current).GroupBy(p => p.Mod.MelonAssembly.Assembly.GetName().Name!, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() == 1)
                endpoints.Add(group.Key, group.Single());
            else
                ambiguous.Add(group.Key);
        }

        // Freeze loaded libraries before reading any index or executing any adapter.
        // A normal mod with no index requires no JSON, dependency probes or resource streams.
        ILookup<string, Assembly>? loaded = null;
        ILookup<string, Assembly> Loaded() => loaded ??= AssemblyLoadContext.Default.Assemblies
            .Where(a => !a.IsDynamic).ToLookup(a => a.GetName().Name!, StringComparer.Ordinal);
        foreach (var (assembly, resources) in bundles)
        {
            var name = assembly.GetName().Name!;
            if (!endpoints.ContainsKey(name)) continue;
            try
            {
                string prefix = name + ".";
                const string suffix = ".integration";
                var snapshot = Loaded();
                // Inspect the owner's few resource names instead of allocating a name
                // for every assembly in the process. Do not probe a missing resource.
                if (resources.Any(resource =>
                {
                    if (resource.Length <= prefix.Length + suffix.Length ||
                        !resource.StartsWith(prefix, StringComparison.Ordinal) ||
                        !resource.EndsWith(suffix, StringComparison.Ordinal)) return false;
                    var target = resource[prefix.Length..^suffix.Length];
                    return endpoints.ContainsKey(target) || snapshot.Contains(target);
                }))
                    DiscoverBundled(files, assembly, name, resources.ToHashSet(StringComparer.Ordinal));
            }
            catch (Exception ex) { MelonLogger.Warning($"Rejected integration index in {name}. {ex.Message}"); }
        }
        if (files.Count == 0) return;
        foreach (string name in ambiguous)
            if (files.Any(f => name.Equals(f.Owner, StringComparison.OrdinalIgnoreCase) ||
                               name.Equals(f.Spec.Target, StringComparison.OrdinalIgnoreCase)))
                MelonLogger.Warning($"Ambiguous integration endpoint {name} has multiple initialized mods.");

        files.RemoveAll(f => !endpoints.ContainsKey(f.Owner) ||
            !(f.Spec.Library ? Loaded().Contains(f.Spec.Target) : endpoints.ContainsKey(f.Spec.Target)));
        if (files.Count > 1)
            RejectConflicts(files);

        var selected = new Dictionary<string, (IntegrationCandidate File, Participant? Target, Assembly Provider)>();
        foreach (var file in files)
        {
            if (MelonLaunchOptions.DisabledIntegrations.Contains(file.Id))
            {
                MelonDebug.Msg($"Disabled integration {file.Id} from {file.Path}");
                continue;
            }
            try
            {
                CheckVersion(endpoints[file.Owner].Mod, file.MinOwnerVersion, file.MaxOwnerVersionExclusive);
                var spec = file.Spec;
                Participant? target = spec.Library ? null : endpoints[spec.Target];
                Assembly provider;
                if (target is { } participant)
                {
                    provider = participant.Mod.MelonAssembly.Assembly;
                    CheckVersion(participant.Mod, spec.MinVersion, spec.MaxVersionExclusive);
                }
                else
                {
                    provider = Loaded()[spec.Target].Single();
                    if (provider.IsDefined(typeof(MelonInfoAttribute), false) ||
                        MelonAssembly.LoadedAssemblies.Any(a => a.Assembly == provider && a.LoadedMelons.Count != 0))
                        throw new InvalidDataException($"{spec.Target} is not a plain library.");
                    CheckLibraryVersion(provider, spec);
                }
                if (spec.ApiAssembly is { } api && !Loaded().Contains(api))
                    throw new InvalidDataException($"API assembly {api} is unavailable.");
                selected.Add(file.Id, (file, target, provider));
            }
            catch (Exception ex) { MelonLogger.Warning($"Skipping integration {file.Path}. {ex.Message}"); }
        }

        if (selected.Count == 0) return;
        var graph = selected.ToDictionary(p => p.Key, p => p.Value.File.Spec.Requires);
        IntegrationOrder.Run(graph, IsActive, id =>
        {
            var (file, target, provider) = selected[id];
            Activate(file, endpoints[file.Owner], target, provider);
        });
        if (Active.Count != 0)
            MelonEvents.OnApplicationDefiniteQuit.Subscribe(() => Disconnect(null), int.MinValue, true);
    }

    private static void DiscoverBundled(List<IntegrationCandidate> files, Assembly assembly, string owner, HashSet<string> names)
    {
        using var stream = assembly.GetManifestResourceStream(IntegrationModule.Index)
            ?? throw new InvalidDataException("Missing integration index.");
        var modules = JsonSerializer.Deserialize<IntegrationModule[]>(stream)
            ?? throw new InvalidDataException("Empty integration index.");
        foreach (var spec in modules)
        {
            if (spec == null || !IntegrationCandidate.ValidName(spec.Target) ||
                owner.Equals(spec.Target, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(spec.Entry) ||
                spec.ApiAssembly != null && !IntegrationCandidate.ValidName(spec.ApiAssembly) ||
                spec.Requires == null || spec.Requires.Any(r => !IntegrationCandidate.ValidName(r) ||
                    !r.EndsWith(".integration", StringComparison.Ordinal)) || !names.Contains(spec.Name(owner)))
            {
                MelonLogger.Warning($"Invalid integration declaration or missing payload in {owner} for {spec?.Target}.");
                continue;
            }
            files.Add(new($"embedded {spec.Name(owner)} in {owner}", owner, spec, Bundle: assembly));
        }
    }

    private static List<IntegrationCandidate> DiscoverExternal()
    {
        var files = new List<IntegrationCandidate>();
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        foreach (string folder in MelonFolderHandler.ModDirectories.Distinct(comparer))
        {
            try
            {
                foreach (string path in Directory.EnumerateFiles(folder, "*.integration", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        if (IntegrationCandidate.Inspect(path) is { } file)
                            files.Add(file);
                    }
                    catch (Exception ex) { MelonLogger.Warning($"Rejected integration {path}. {ex.Message}"); }
                }
            }
            catch (Exception ex) { MelonLogger.Warning($"Cannot inspect integrations in {folder}. {ex.Message}"); }
        }
        return files;
    }

    private static void RejectConflicts(List<IntegrationCandidate> files)
    {
        static (string, string) Pair(IntegrationCandidate f) => string.CompareOrdinal(f.Owner, f.Spec.Target) < 0
            ? (f.Owner, f.Spec.Target) : (f.Spec.Target, f.Owner);

        // Bundled mod pairs reserve both directions even if disabled, incompatible
        // or unsuccessful. Reciprocal bundles are distinct directed integrations.
        var reserved = files.Where(f => f.Bundle != null && !f.Spec.Library).Select(Pair).ToHashSet();
        files.RemoveAll(f => f.Bundle == null && reserved.Contains(Pair(f)));

        var rejected = new HashSet<IntegrationCandidate>();
        void Reject(IEnumerable<IntegrationCandidate> group)
        {
            if (!group.Skip(1).Any() || group.All(rejected.Contains))
                return;
            rejected.UnionWith(group);
            string kind = group.All(f => f.Bundle == null) ? "external integrations" : "integration identities";
            MelonLogger.Warning($"Conflicting {kind} disabled. " +
                string.Join(", ", group.Select(f => f.Path).OrderBy(p => p, StringComparer.Ordinal)));
        }
        foreach (var group in files.Where(f => f.Bundle == null).GroupBy(Pair))
            Reject(group);
        foreach (var group in files.GroupBy(f => f.Id, StringComparer.OrdinalIgnoreCase))
            Reject(group);
        files.RemoveAll(rejected.Contains);
    }

    private static void CheckVersion(MelonMod mod, string? min, string? max)
    {
        if (min == null && max == null)
            return;
        var lower = min == null ? null : SemVersion.Parse(min);
        var upper = max == null ? null : SemVersion.Parse(max);
        if (lower != null && upper != null && lower.CompareByPrecedence(upper) >= 0)
            throw new InvalidDataException($"Empty version range for {mod.Info.Name}.");
        var version = mod.Info.SemanticVersion;
        if (version == null)
            throw new InvalidDataException($"{mod.Info.Name} version '{mod.Info.Version}' is not a semantic version.");
        if (lower != null && version.CompareByPrecedence(lower) < 0 ||
            upper != null && version.CompareByPrecedence(upper) >= 0)
            throw new InvalidDataException($"{mod.Info.Name} v{mod.Info.Version} is outside [{min}, {max}).");
    }

    private static void CheckLibraryVersion(Assembly library, IntegrationModule spec)
    {
        if (spec.MinVersion == null && spec.MaxVersionExclusive == null) return;
        var lower = spec.MinVersion == null ? null : Version.Parse(spec.MinVersion);
        var upper = spec.MaxVersionExclusive == null ? null : Version.Parse(spec.MaxVersionExclusive);
        if (lower != null && upper != null && lower >= upper)
            throw new InvalidDataException($"Empty version range for {spec.Target}.");
        var version = library.GetName().Version;
        if (version == null || lower != null && version < lower || upper != null && version >= upper)
            throw new InvalidDataException($"{spec.Target} v{version} is outside [{lower}, {upper}).");
    }

    private static bool IsActive(string id) => Active.Any(c => c.Id == id);

    private static void Activate(IntegrationCandidate file, Participant owner, Participant? target, Assembly provider)
    {
        Connection? connection = null;
        void CheckCurrent()
        {
            if (!owner.Current || target is { Current: false } || !file.Spec.Requires.All(IsActive))
                throw new InvalidOperationException("An endpoint or prerequisite was disconnected.");
        }
        try
        {
            CheckCurrent();
            var adapter = file.Create();
            CheckCurrent();
            var context = new MelonIntegrationContext(owner.Mod, target?.Mod, provider);
            // Unregister can run inside Initialize. Make partial setup reversible
            // before either endpoint's deinitializer gets control.
            connection = new(file.Id, file.Spec.Requires, context);
            Active.Add(connection);
            adapter.Initialize(context);
            CheckCurrent();
            MelonLogger.MsgDirect($"Connected integration {file.Id} v{adapter.GetType().Assembly.GetName().Version} " +
                $"for {file.Owner} v{owner.Mod.Info.Version} and {file.Spec.Target} v{target?.Mod.Info.Version ?? provider.GetName().Version?.ToString()} from {file.Path}");
        }
        catch (Exception ex)
        {
            if (connection != null)
                Stop(connection);
            MelonLogger.Error($"Failed integration {file.Path}. {ex.GetBaseException().Message}", ex);
        }
    }

    internal static void Disconnect(MelonMod? endpoint)
    {
        if (Active.Count == 0)
            return;
        // Prerequisites precede dependents. Find the affected set in one forward
        // pass, then undo in reverse order. Cleanup itself can unregister a mod.
        var stop = new HashSet<string>();
        foreach (var link in Active)
            if (endpoint == null || link.Context.Owner == endpoint || link.Context.Provider == endpoint || link.Requires.Any(stop.Contains))
                stop.Add(link.Id);
        foreach (var link in Active.AsEnumerable().Reverse())
            if (stop.Contains(link.Id))
                Stop(link);
    }

    private static void Stop(Connection link)
    {
        // Keep it reachable during cleanup for reentrant endpoint removal.
        try { link.Context.Close(ex => MelonLogger.Error($"Integration {link.Id} cleanup failed. {ex.Message}", ex)); }
        finally { Active.Remove(link); }
    }
}
#endif
