#nullable enable
using System.Text;
using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Module = MelonLoader.IntegrationModule;

namespace MelonLoader.Build;

public sealed partial class PackIntegrations : Microsoft.Build.Utilities.Task
{
    [Required] public string Owner { get; set; } = "";
    [Required] public string OutputDir { get; set; } = "";
    [Required] public ITaskItem[] Sources { get; set; } = [];
    [Required] public ITaskItem[] References { get; set; } = [];
    [Required] public string Packaging { get; set; } = "";
    public ITaskItem[] CopyLocal { get; set; } = [];
    public string Defines { get; set; } = "";
    public string Language { get; set; } = "";
    public string Nullable { get; set; } = "";
    public string KeyFile { get; set; } = "";
    public bool CheckOverflow { get; set; }
    public bool Optimize { get; set; }
    public bool AllowUnsafe { get; set; }
    [Output] public ITaskItem[] SeparateSources { get; private set; } = [];
    [Output] public ITaskItem[] OptionalReferences { get; private set; } = [];
    [Output] public ITaskItem[] Payloads { get; private set; } = [];
    [Output] public ITaskItem[] Targets { get; private set; } = [];
    [Output] public string Stamp => Path.Combine(OutputDir, "build-cache.json");

    private bool Loose => Packaging.Equals("Separate", StringComparison.OrdinalIgnoreCase);
    private sealed record Group(Module Module, bool Directory, SyntaxTree Entry, AttributeSyntax Attribute);
    private static string PathOf(ITaskItem item) => item.GetMetadata("FullPath");

    public override bool Execute()
    {
        try { return PackIncremental(); }
        catch (Exception e)
        {
            Log.LogError("Integration packaging for {0}: {1}", Owner, e.Message);
            return false;
        }
    }

    private bool Pack(out Module[] modules)
    {
        if (!LanguageVersionFacts.TryParse(Language, out var language))
            throw new InvalidDataException($"Unsupported C# version '{Language}'.");
        var parse = new CSharpParseOptions(language, preprocessorSymbols:
            Defines.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries).Distinct());
        var files = Sources.ToDictionary(s => CSharpSyntaxTree.ParseText(
            File.ReadAllText(PathOf(s)), parse, PathOf(s), Encoding.UTF8));
        var refs = References.ToDictionary(r => MetadataReference.CreateFromFile(PathOf(r),
            new MetadataReferenceProperties(aliases: [.. r.GetMetadata("Aliases").Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)])));
        Enum.TryParse<NullableContextOptions>(Nullable, ignoreCase: true, out var nullable);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            deterministic: true, allowUnsafe: AllowUnsafe, checkOverflow: CheckOverflow,
            nullableContextOptions: nullable,
            optimizationLevel: Optimize ? OptimizationLevel.Release : OptimizationLevel.Debug);

        // Resolve attribute symbols (including aliases) without running mod code.
        var all = CSharpCompilation.Create(Owner, files.Keys, refs.Keys, options);
        var groups = Discover(all).OrderBy(g => g.Module.Target, StringComparer.Ordinal).ToArray();
        modules = groups.Select(g => g.Module).ToArray();
        if (groups.Length == 0) return true;
        if (!ValidName(Owner))
            throw new InvalidDataException($"Invalid owner assembly name '{Owner}'.");
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var separate = new Dictionary<SyntaxTree, Group>();
        var paths = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var group in groups)
        {
            if (!targets.Add(group.Module.Target))
                throw new InvalidDataException($"Duplicate integration {group.Module.Name(Owner)}.");
            string folder = Path.GetDirectoryName(group.Entry.FilePath)! + Path.DirectorySeparatorChar;
            foreach (var tree in files.Keys)
            {
                if (tree != group.Entry && !(group.Directory && tree.FilePath.StartsWith(folder, paths)))
                    continue;
                if (!separate.TryAdd(tree, group))
                    throw new InvalidDataException($"Overlapping integration source sets at {tree.FilePath}.");
            }
        }
        SeparateSources = separate.Keys.Select(t => files[t]).ToArray();
        ValidatePartition(all, separate);

        var names = refs.Keys.ToDictionary(r => r, r => all.GetAssemblyOrModuleSymbol(r)?.Name ?? "");
        var optional = modules.SelectMany(m => new[] { m.Target, m.ApiAssembly ?? m.Target }).ToHashSet(StringComparer.Ordinal);
        var excluded = names.Where(p => optional.Contains(p.Value)).Select(p => p.Key).ToArray();
        OptionalReferences = excluded.Select(r => refs[r]).ToArray();
        foreach (var module in modules)
            if (!names.Values.Contains(module.ApiAssembly ?? module.Target))
                throw new InvalidDataException($"Missing optional SDK '{module.ApiAssembly ?? module.Target}' for {module.Entry}.");
        foreach (var item in OptionalReferences)
            if (item.GetMetadata("CopyLocal").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                CopyLocal.Any(c => PathOf(c) == PathOf(item)))
                throw new InvalidDataException($"Set Private=\"false\" on optional reference '{item.ItemSpec}'.");
        if (Packaging.Equals("Disabled", StringComparison.OrdinalIgnoreCase)) return true;

        // The SDK still compiles the real owner. Give adapters only its public metadata.
        var core = all.RemoveSyntaxTrees(separate.Keys).RemoveReferences(excluded);
        if (KeyFile.Length != 0)
            core = core.WithOptions(options.WithStrongNameProvider(new DesktopStrongNameProvider())
                .WithCryptoKeyFile(Path.GetFullPath(KeyFile)).WithDelaySign(true));
        using var api = new MemoryStream();
        if (!Emit(core, api, referenceOnly: true)) return false;
        var ownerApi = MetadataReference.CreateFromImage(api.ToArray());
        var globals = core.SyntaxTrees.Where(t => t.FilePath.EndsWith(".GlobalUsings.g.cs", StringComparison.Ordinal));
        var outputs = new List<ITaskItem>();
        foreach (var group in groups)
        {
            if (Loose && group.Module.Library)
                throw new InvalidDataException("Separate packaging supports mod pairs only. Use Embedded for library integrations.");
            var inputs = separate.Where(p => p.Value == group).Select(p => p.Key)
                .Select(t => Loose && t == group.Entry ? Standalone(t, group) : t).Concat(globals);
            if (Loose)
                inputs = inputs.Append(CSharpSyntaxTree.ParseText(
                    $"[assembly: System.Reflection.AssemblyVersion(\"{all.Assembly.Identity.Version}\")]", parse));
            var allowed = names.Where(p => !optional.Contains(p.Value) ||
                p.Value == group.Module.Target || p.Value == group.Module.ApiAssembly).Select(p => p.Key);
            string id = group.Module.Name(Owner);
            var adapter = CSharpCompilation.Create(id, inputs, allowed.Cast<MetadataReference>().Append(ownerApi), options);
            using var image = new MemoryStream();
            if (!Emit(adapter, image, referenceOnly: false)) return false;
            ValidateAdapter(adapter, group.Module);
            outputs.Add(Save(id, image.ToArray()));
            Log.LogMessage(MessageImportance.Normal, "{0} integration {1}", Packaging, id);
        }
        if (!Loose)
            outputs.Add(Save(Module.Index, JsonSerializer.SerializeToUtf8Bytes(modules)));
        Payloads = outputs.ToArray();
        return true;
    }

    private SyntaxTree Standalone(SyntaxTree tree, Group group)
    {
        var marker = group.Attribute;
        var owner = SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(
            SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(Owner)));
        var target = SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(
            SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(group.Module.Target)));
        var args = (marker.ArgumentList?.Arguments ?? default)
            .Where(a => a.NameEquals != null && a.NameEquals.Name.Identifier.ValueText is not ("IncludeDirectory" or "Library"));
        var both = marker.WithArgumentList(SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList(args.Prepend(target).Prepend(owner))));
        return tree.WithRootAndOptions(tree.GetRoot().ReplaceNode(marker, both), tree.Options);
    }

    private bool Emit(CSharpCompilation compilation, Stream stream, bool referenceOnly)
    {
        var result = compilation.Emit(stream, options: referenceOnly
            ? new EmitOptions(metadataOnly: true, includePrivateMembers: false) : null);
        foreach (var d in result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
        {
            var span = d.Location.GetMappedLineSpan();
            Log.LogError(null, d.Id, null, span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1, "{0}: {1}", compilation.AssemblyName, d.GetMessage());
        }
        return result.Success;
    }
}
