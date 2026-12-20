#nullable enable
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.Build.Framework;

namespace MelonLoader.Build;

// Check the SDK's actual output, including code added by generators after partitioning.
public sealed class VerifyIntegrations : Microsoft.Build.Utilities.Task
{
    [Required] public string Assembly { get; set; } = "";
    [Required] public string Owner { get; set; } = "";
    public ITaskItem[] Targets { get; set; } = [];
    public ITaskItem[] Resources { get; set; } = [];

    public override bool Execute()
    {
        try
        {
            using var stream = File.OpenRead(Assembly);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();
            if (reader.GetString(reader.GetAssemblyDefinition().Name) != Owner)
                throw new InvalidDataException($"Expected assembly {Owner}.");
            var optional = Targets.SelectMany(t => new[] { t.ItemSpec, t.GetMetadata("ApiAssembly") }).ToHashSet();
            foreach (var handle in reader.AssemblyReferences)
            {
                var name = reader.GetString(reader.GetAssemblyReference(handle).Name);
                if (optional.Contains(name))
                    throw new InvalidDataException($"{Owner} still references optional assembly {name}.");
            }
            var entries = Targets.Select(t => t.GetMetadata("Entry")).ToHashSet();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                string name = reader.GetString(type.Name);
                if (!type.Namespace.IsNil) name = reader.GetString(type.Namespace) + "." + name;
                if (entries.Contains(name))
                    throw new InvalidDataException($"Integration entry {name} leaked into {Owner}.");
                foreach (var attribute in type.GetCustomAttributes())
                {
                    var ctor = reader.GetCustomAttribute(attribute).Constructor;
                    if (ctor.Kind != HandleKind.MemberReference) continue;
                    var parent = reader.GetMemberReference((MemberReferenceHandle)ctor).Parent;
                    if (parent.Kind != HandleKind.TypeReference) continue;
                    var marker = reader.GetTypeReference((TypeReferenceHandle)parent);
                    if (reader.StringComparer.Equals(marker.Name, "MelonIntegrationAttribute") &&
                        reader.StringComparer.Equals(marker.Namespace, "MelonLoader"))
                        throw new InvalidDataException($"An integration marker leaked into {Owner}. Include {name} in Compile before PackMelonIntegrations.");
                }
            }
            var expected = Resources.ToDictionary(r => r.GetMetadata("LogicalName"));
            foreach (var handle in reader.ManifestResources)
            {
                var resource = reader.GetManifestResource(handle);
                var name = reader.GetString(resource.Name);
                if (name != IntegrationModule.Index && !(name.StartsWith(Owner + ".", StringComparison.Ordinal) &&
                    name.EndsWith(".integration", StringComparison.Ordinal))) continue;
                if (!expected.Remove(name, out var file) || !resource.Implementation.IsNil)
                    throw new InvalidDataException($"Unexpected integration resource {name}.");
                var data = pe.GetSectionData(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress + checked((int)resource.Offset));
                if (!data.GetContent(4, data.GetReader().ReadInt32()).AsSpan().SequenceEqual(File.ReadAllBytes(file.ItemSpec)))
                    throw new InvalidDataException($"Stale integration resource {name}.");
            }
            if (expected.Count != 0)
                throw new InvalidDataException($"Missing integration resource {expected.Keys.First()}.");
            return true;
        }
        catch (Exception e)
        {
            Log.LogError("Integration verification for {0}: {1}", Owner, e.Message);
            return false;
        }
    }
}
