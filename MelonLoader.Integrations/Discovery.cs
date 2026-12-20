#nullable enable
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Semver;
using Module = MelonLoader.IntegrationModule;

namespace MelonLoader.Build;

public sealed partial class PackIntegrations
{
    private IEnumerable<Group> Discover(CSharpCompilation input)
    {
        var marker = input.GetTypeByMetadataName("MelonLoader.MelonIntegrationAttribute")
            ?? throw new InvalidDataException("Missing reference to the integration API.");
        var contract = input.GetTypeByMetadataName("MelonLoader.IMelonIntegration")
            ?? throw new InvalidDataException("Missing integration interface.");
        var typedContract = input.GetTypeByMetadataName("MelonLoader.IMelonIntegration`2");
        if (marker.ContainingAssembly.Name != "MelonLoader" || typedContract == null)
            throw new InvalidDataException("Reference the .NET 6 MelonLoader integration API.");

        foreach (var file in input.SyntaxTrees)
        {
            var model = input.GetSemanticModel(file);
            foreach (var declaration in file.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (declaration.AttributeLists.Count == 0 || model.GetDeclaredSymbol(declaration) is not { } type)
                    continue;
                var attr = type.GetAttributes().FirstOrDefault(a =>
                    SymbolEqualityComparer.Default.Equals(a.AttributeClass, marker));
                if (attr == null) continue;
                if (attr.AttributeConstructor == null || attr.ConstructorArguments.Length != attr.AttributeConstructor.Parameters.Length)
                    throw new InvalidDataException($"Invalid MelonIntegration arguments on {type}.");
                if (attr.ConstructorArguments.Length > 1 ||
                    attr.NamedArguments.Any(a => a.Key is "MinOwnerVersion" or "MaxOwnerVersionExclusive"))
                    throw new InvalidDataException($"{type}: explicit owner and owner versions are for standalone integrations only.");
                if (type.DeclaredAccessibility != Accessibility.Public || type.ContainingType != null ||
                    type.TypeKind != TypeKind.Class || type.IsAbstract || type.IsGenericType ||
                    type.DeclaringSyntaxReferences.Length != 1 ||
                    !type.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0))
                    throw new InvalidDataException($"{type} must be a public top-level IMelonIntegration with one declaration and a public parameterless constructor.");

                var args = attr.NamedArguments.ToDictionary(pair => pair.Key, pair => pair.Value);
                string? Text(string key) => args.TryGetValue(key, out var v)
                    ? v.Value as string ?? throw new InvalidDataException($"Invalid {key} on {type}.") : null;
                bool Flag(string key) => args.TryGetValue(key, out var v) && v.Value is true;
                var typed = type.Interfaces.Where(i =>
                    SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, typedContract)).ToArray();
                if (typed.Length > 1 || typed.Length == 0 && !type.Interfaces.Contains(contract, SymbolEqualityComparer.Default))
                    throw new InvalidDataException($"{type} must implement one integration interface directly.");
                var implementation = type.FindImplementationForInterfaceMember(
                    (typed.SingleOrDefault() ?? contract).GetMembers("Initialize").Single());
                if (implementation is not IMethodSymbol { IsAsync: false } ||
                    type.FindImplementationForInterfaceMember(contract.GetMembers("Initialize").Single()) is IMethodSymbol { IsAsync: true } ||
                    !SymbolEqualityComparer.Default.Equals(implementation.ContainingType, type))
                    throw new InvalidDataException($"{type} must implement Initialize directly and synchronously.");

                var api = Text("ApiAssembly");
                bool library = Flag("Library");
                string? target = attr.ConstructorArguments.Length == 0 ? null : attr.ConstructorArguments[0].Value as string ?? "";
                if (typed.Length == 1)
                {
                    if (library)
                        throw new InvalidDataException($"Use the non-generic IMelonIntegration for library entry {type}.");
                    var arguments = typed[0].TypeArguments;
                    if (!Implements(input, input.Assembly, arguments[0]))
                        throw new InvalidDataException($"{type}: expected an owner contract implemented by {Owner}'s MelonInfo type.");
                    var provider = arguments[1].ContainingAssembly;
                    if (provider == null || arguments[1].TypeKind == TypeKind.Error)
                        throw new InvalidDataException($"Missing optional SDK for {arguments[1]} on {type}.");
                    if (api != null && target == null)
                        throw new InvalidDataException($"{type}: specify both target and ApiAssembly for a split API.");
                    target ??= provider.Name;
                    if ((api ?? target) != provider.Name)
                        throw new InvalidDataException($"API type belongs to {provider.Name}. Correct the selector or specify ApiAssembly.");
                    if (api == null && !Implements(input, provider, arguments[1]))
                        throw new InvalidDataException($"{type}: expected {target}'s mod to implement {arguments[1]}. Specify the target and ApiAssembly for a split API.");
                }
                if (target == null || !ValidName(target) || target.Equals(Owner, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Specify a distinct target assembly name on {type}.");
                if (api != null && (!ValidName(api) || api.Equals(Owner, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException($"Invalid API assembly name '{api}' on {type}.");
                string? min = Text("MinVersion"), max = Text("MaxVersionExclusive");
                if (library ? !ValidRange(min, max, Version.Parse, (a, b) => a.CompareTo(b))
                            : !ValidRange(min, max, s => SemVersion.Parse(s), (a, b) => a.CompareByPrecedence(b)))
                    throw new InvalidDataException($"Invalid version bounds on {type}.");
                bool hasRequires = args.TryGetValue("Requires", out var list);
                string[] requires = hasRequires && !list.IsNull
                    ? list.Values.Select(v => (string)v.Value!).Distinct().Order(StringComparer.Ordinal).ToArray() : [];
                if (hasRequires && list.IsNull || requires.Any(s => !ValidName(s) || !s.EndsWith(".integration", StringComparison.Ordinal)))
                    throw new InvalidDataException($"Requires must list complete integration names on {type}.");
                string entry = type.ToDisplayString(new SymbolDisplayFormat(
                    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces));
                yield return new Group(new Module(target, entry, library, api, min, max, requires),
                    Flag("IncludeDirectory"), file, (AttributeSyntax)attr.ApplicationSyntaxReference!.GetSyntax());
            }
        }
    }

    // Match the runtime's integration file and assembly name contract.
    private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) &&
        !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
        name.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or ' ');

    private static bool ValidRange<T>(string? min, string? max, Func<string, T> parse, Func<T, T, int> compare) where T : class
    {
        var lower = min == null ? null : parse(min);
        var upper = max == null ? null : parse(max);
        return lower == null || upper == null || compare(lower, upper) < 0;
    }

    private static INamedTypeSymbol? Mod(IAssemblySymbol assembly) =>
        assembly.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "MelonLoader.MelonInfoAttribute")
            ?.ConstructorArguments.FirstOrDefault().Value as INamedTypeSymbol;

    private static bool Implements(CSharpCompilation input, IAssemblySymbol assembly, ITypeSymbol contract) =>
        Mod(assembly) is { } mod && input.ClassifyConversion(mod, contract) is
            { IsIdentity: true } or { IsImplicit: true, IsReference: true };

    private static void ValidatePartition(CSharpCompilation input, Dictionary<SyntaxTree, Group> separate)
    {
        if (input.Assembly.GetAttributes().Any(a => a.ApplicationSyntaxReference is { } source &&
            separate.ContainsKey(source.SyntaxTree) && a.AttributeClass?.ToDisplayString() is
                "MelonLoader.MelonInfoAttribute" or "MelonLoader.MelonModInfoAttribute" or "MelonLoader.MelonPluginInfoAttribute"))
            throw new InvalidDataException("Keep MelonInfo in the owner, outside the integration source set.");
        foreach (var (tree, group) in separate)
        {
            var model = input.GetSemanticModel(tree);
            foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(declaration) is not { } type) continue;
                if (type.DeclaringSyntaxReferences.Any(r => separate.GetValueOrDefault(r.SyntaxTree) != group))
                    throw new InvalidDataException($"Partial type {type} is split across integration boundaries.");
                if (type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is
                    "MelonLoader.RegisterTypeInIl2Cpp" or "MelonLoader.RegisterTypeInIl2CppWithInterfaces"))
                    throw new InvalidDataException($"Automatic IL2CPP registration is unsupported on integration type {type}.");
                for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
                    if (parent.ToDisplayString() is "MelonLoader.MelonMod" or "MelonLoader.MelonPlugin" or "MelonLoader.MelonBase")
                        throw new InvalidDataException($"Move mod or plugin {type} outside the integration source set.");
            }
        }
    }

    private void ValidateAdapter(CSharpCompilation adapter, Module module)
    {
        var type = adapter.Assembly.GetTypeByMetadataName(module.Entry);
        var marker = type?.GetAttributes().SingleOrDefault(a =>
            a.AttributeClass?.ToDisplayString() == "MelonLoader.MelonIntegrationAttribute");
        if (Mod(adapter.Assembly) != null || adapter.AssemblyName != module.Name(Owner) || marker == null ||
            Loose && (marker.ConstructorArguments.Length != 2 || (string?)marker.ConstructorArguments[0].Value != Owner ||
                (string?)marker.ConstructorArguments[1].Value != module.Target ||
                marker.NamedArguments.Any(a => a.Key is "IncludeDirectory" or "Library")))
            throw new InvalidDataException($"Invalid isolated declaration for {module.Entry}.");
    }
}
