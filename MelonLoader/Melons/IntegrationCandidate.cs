#if NET6_0_OR_GREATER
#nullable enable
using MelonLoader.Utils;
using Mono.Cecil;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Assembly = System.Reflection.Assembly;

namespace MelonLoader;

// Keep only the declaration between discovery and activation. No dependency resolution
// or attribute constructors are needed to decide which files are eligible.
internal sealed record IntegrationCandidate(string Path, string Owner, IntegrationModule Spec,
    string? MinOwnerVersion = null, string? MaxOwnerVersionExclusive = null, Assembly? Bundle = null)
{
    internal string Id { get; } = Spec.Name(Owner);
    private string? Identity { get; init; }
    private Guid Mvid { get; init; }
    private byte[]? Declaration { get; init; }

    internal static IntegrationCandidate? Inspect(string path)
    {
        using var file = File.OpenRead(path);
        return Read(file, path);
    }

    private static IntegrationCandidate? Read(Stream stream, string path, string? bundledOwner = null)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(stream);
        if (assembly.CustomAttributes.Any(a => a.AttributeType.FullName is "MelonLoader.MelonInfoAttribute"
            or "MelonLoader.MelonModInfoAttribute" or "MelonLoader.MelonPluginInfoAttribute"))
            throw new InvalidDataException("An integration cannot declare MelonInfo.");

        IntegrationCandidate? result = null;
        foreach (var type in assembly.MainModule.GetTypes())
        {
            if (type.BaseType?.FullName is "MelonLoader.MelonMod" or "MelonLoader.MelonPlugin" or "MelonLoader.MelonBase")
                throw new InvalidDataException("An integration cannot contain a mod or plugin.");

            foreach (var attribute in type.CustomAttributes)
            {
                if (attribute.AttributeType.FullName is "MelonLoader.RegisterTypeInIl2Cpp" or "MelonLoader.RegisterTypeInIl2CppWithInterfaces")
                    throw new InvalidDataException("Automatic IL2CPP type registration is unsupported in integrations.");
                if (!IsContract(attribute.AttributeType, typeof(MelonIntegrationAttribute)))
                    continue;
                if (result != null)
                    throw new InvalidDataException("Multiple integration entries.");

                var typed = ValidateEntry(type);
                var args = attribute.ConstructorArguments;
                string owner, target;
                if (bundledOwner == null)
                {
                    if (args.Count != 2)
                        throw new InvalidDataException("Expected two distinct mod assembly names.");
                    owner = (string)args[0].Value;
                    target = (string)args[1].Value;
                }
                else
                {
                    owner = bundledOwner;
                    target = args.Count switch
                    {
                        0 when typed != null => typed.GenericArguments[1].Scope.Name,
                        1 => (string)args[0].Value,
                        _ => throw new InvalidDataException("Bundled entries must declare or infer a target only.")
                    };
                }
                if (!ValidName(owner) || !ValidName(target) || owner.Equals(target, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Expected two distinct assembly names.");

                var properties = attribute.Properties.ToDictionary(p => p.Name, p => p.Argument.Value);
                string? Text(string key) => properties.Remove(key, out var value)
                    ? value as string ?? throw new InvalidDataException($"Invalid {key}.") : null;
                var api = Text(nameof(MelonIntegrationAttribute.ApiAssembly));
                if (api != null && !ValidName(api))
                    throw new InvalidDataException("Invalid API assembly name.");
                string[] requires = [];
                if (properties.Remove(nameof(MelonIntegrationAttribute.Requires), out var items))
                {
                    if (items is not CustomAttributeArgument[] names)
                        throw new InvalidDataException("Invalid Requires array.");
                    requires = names.Select(n => (string)n.Value).Distinct().ToArray();
                    if (requires.Any(n => !ValidName(n) || !n.EndsWith(".integration", StringComparison.Ordinal)))
                        throw new InvalidDataException("Requires must contain full integration names.");
                }
                bool library = false;
                string? minOwner = null, maxOwner = null;
                if (bundledOwner != null)
                {
                    properties.Remove(nameof(MelonIntegrationAttribute.IncludeDirectory));
                    if (properties.Remove(nameof(MelonIntegrationAttribute.Library), out var flag))
                        library = (bool)flag;
                    if (typed != null && (library || (api ?? target) != typed.GenericArguments[1].Scope.Name))
                        throw new InvalidDataException("Invalid typed integration target.");
                }
                else
                {
                    minOwner = Text(nameof(MelonIntegrationAttribute.MinOwnerVersion));
                    maxOwner = Text(nameof(MelonIntegrationAttribute.MaxOwnerVersionExclusive));
                }
                var spec = new IntegrationModule(target, type.FullName, library, api,
                    Text(nameof(MelonIntegrationAttribute.MinVersion)), Text(nameof(MelonIntegrationAttribute.MaxVersionExclusive)), requires);
                result = new(path, owner, spec, minOwner, maxOwner)
                {
                    Identity = assembly.Name.FullName, Mvid = assembly.MainModule.Mvid, Declaration = attribute.GetBlob()
                };
                if (properties.Count != 0 || attribute.HasFields)
                    throw new InvalidDataException(bundledOwner == null ? "Unsupported standalone integration options." : "Unsupported bundled integration options.");
                if (assembly.Name.Name != result.Id || bundledOwner == null && System.IO.Path.GetFileName(path) != result.Id)
                    throw new InvalidDataException($"Expected file and assembly name {result.Id}.");
            }
        }
        return result;
    }

    internal static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) &&
        !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
        name.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or ' ');

    private static bool IsContract(TypeReference reference, Type contract) =>
        reference.FullName == contract.FullName && reference.Scope is AssemblyNameReference scope &&
        scope.Name == contract.Assembly.GetName().Name;

    private static GenericInstanceType? ValidateEntry(TypeDefinition entry)
    {
        var typed = entry.Interfaces.Select(i => i.InterfaceType).OfType<GenericInstanceType>()
            .Where(i => IsContract(i.ElementType, typeof(IMelonIntegration<,>))).ToArray();
        if (typed.Length > 1)
            throw new InvalidDataException("Expected one typed integration per entry.");
        if (!entry.IsPublic || !entry.IsClass || entry.IsAbstract || entry.IsValueType || entry.HasGenericParameters ||
            !entry.Methods.Any(m => m.IsConstructor && m.IsPublic && !m.IsStatic && !m.HasParameters) ||
            typed.Length == 0 && !entry.Interfaces.Any(i => IsContract(i.InterfaceType, typeof(IMelonIntegration))))
            throw new InvalidDataException("Expected a public, concrete IMelonIntegration with a public parameterless constructor.");

        // A typed adapter dispatches through a default interface method. Inspect its
        // concrete overload too, including explicit interface implementations.
        bool found = false;
        foreach (var method in entry.Methods)
        {
            if (method.IsStatic || method.HasGenericParameters || (!method.IsPublic && !method.HasOverrides) ||
                method.ReturnType.MetadataType != MetadataType.Void ||
                !(method.Name == "Initialize" || method.Name.EndsWith(".Initialize", StringComparison.Ordinal)) ||
                method.Parameters.Count is not (1 or 3) ||
                !IsContract(method.Parameters[^1].ParameterType, typeof(MelonIntegrationContext)))
                continue;
            if (method.CustomAttributes.Any(a => a.AttributeType.FullName == typeof(AsyncStateMachineAttribute).FullName))
                throw new InvalidDataException("Integration Initialize must be synchronous.");
            found |= method.Parameters.Count == (typed.Length == 1 ? 3 : 1);
        }
        if (!found)
            throw new InvalidDataException("The integration entry must implement Initialize directly.");
        return typed.SingleOrDefault();
    }

    private byte[] Image()
    {
        if (Bundle == null)
            return File.ReadAllBytes(Path);
        using var resource = Bundle.GetManifestResourceStream(Id) ?? throw new InvalidDataException($"Missing resource {Id}.");
        using var reader = new BinaryReader(resource);
        return reader.ReadBytes(checked((int)resource.Length));
    }

    internal IMelonIntegration Create()
    {
        if (AssemblyLoadContext.Default.Assemblies.Any(a => Id.Equals(a.GetName().Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Assembly identity {Id} is already loaded.");

        byte[] image = Image();
        using var stream = new MemoryStream(image, writable: false);
        var actual = Read(stream, Path, Bundle == null ? null : Owner);
        if (actual == null)
            throw new InvalidDataException("Missing integration marker.");
        if (Bundle == null)
        {
            if (actual.Identity != Identity || actual.Mvid != Mvid || actual.Spec.Entry != Spec.Entry ||
                !Declaration.AsSpan().SequenceEqual(actual.Declaration))
                throw new InvalidDataException("Integration changed after discovery.");
        }
        else if (actual.Spec with { Requires = Spec.Requires } != Spec ||
                 !actual.Spec.Requires.ToHashSet(StringComparer.Ordinal).SetEquals(Spec.Requires))
            throw new InvalidDataException($"Integration declaration does not match its index for {Id}.");

        // A registered stream hook does not guarantee it ran for this load.
        var (ok, reason) = AssemblyVerifier.VerifyByteArray(image);
        if (!ok)
            throw new BadImageFormatException(reason);
        stream.Position = 0;
        var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        if (assembly.ManifestModule.ModuleVersionId != actual.Mvid || assembly.GetName().Name != Id)
            throw new InvalidDataException("Loaded integration identity differs from the selected image.");
        return (IMelonIntegration)Activator.CreateInstance(assembly.GetType(Spec.Entry, throwOnError: true)!)!;
    }
}
#endif
