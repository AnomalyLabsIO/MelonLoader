using MelonLoader;
using MelonLoader.Il2CppAssemblyGenerator;

[assembly: System.Reflection.AssemblyMetadata("MelonLoader.EarlyGeneration", "SCPSL_METADATA_VERSION")]
[assembly: System.Reflection.AssemblyMetadata("MelonLoader.EarlyGeneration", "Example_METADATA_VERSION")]

const string key = "SCPSL_METADATA_VERSION";
const string otherKey = "Example_METADATA_VERSION";
const string unity = "6000.4.11f1";
var previous = Environment.GetEnvironmentVariable(key);
var otherPrevious = Environment.GetEnvironmentVariable(otherKey);
var root = Path.Combine(Path.GetTempPath(), $"SCPSL fixture {Guid.NewGuid():N}");
var data = Path.Combine(root, "Metadata");
var source = Path.Combine(data, "global-metadata.dat");
var assembly = Path.Combine(root, "GameAssembly.dll");
var output = Path.Combine(root, "Generated.dll");
byte[] original = [0xAF, 0x1B, 0xB1, 0xFA, 1, 2, 3, 4, 5, 6];

string fixture = typeof(Program).Assembly.Location;
string layer = args.SingleOrDefault() ?? fixture;
ParserMetadata Read() => EarlyGeneration.ReadParserVersion("SCPSL", [layer]) is int version
    ? new ParserMetadata(root, version, unity)
    : null;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}
void Reject(string name)
{
    try { Read(); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new Exception(name);
}

try
{
    Environment.SetEnvironmentVariable(key, null);
    Check(Read() == null, "no override uses normal discovery");
    Check(EarlyGeneration.ReadParserVersion("SCPSL", [source]) == null, "no override avoids inspecting layers");
    foreach (string value in new[] { "0", "-1", " 39", "39.0", "2147483648" })
    {
        Environment.SetEnvironmentVariable(key, value);
        Reject($"invalid version '{value}'");
    }
    Check(EarlyGeneration.ReadParserVersion("OtherGame", [layer]) == null, "unrelated games ignore override");
    Check(EarlyGeneration.ReadParserVersion("SCPSL", []) == null, "a player variable alone does not enable early generation");
    Check(EarlyGeneration.ReadParserVersion("SCPSL", [typeof(Mono.Cecil.AssemblyDefinition).Assembly.Location]) == null,
        "unrelated layer ignores the player variable");
    Environment.SetEnvironmentVariable(key, "39");
    Check(EarlyGeneration.ReadParserVersion("scpsl", [layer]) == 39, "case-insensitive Windows executable match");
    Environment.SetEnvironmentVariable(otherKey, "31");
    Check(EarlyGeneration.ReadParserVersion("Example", [fixture]) == 31, "another declared player selects its own parser version");
    if (layer != fixture)
    {
        Check(EarlyGeneration.ReadParserVersion("Example", [layer]) == null, "packaged layer declines a different player");
        Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == Path.GetFileNameWithoutExtension(layer)),
            "reading the declaration does not load the packaged layer");
    }
    Directory.CreateDirectory(data);
    File.WriteAllBytes(source, original[..7]);
    Reject("truncated header");
    File.WriteAllBytes(source, new byte[8]);
    Reject("wrong signature");
    File.WriteAllBytes(source, original);
    var input = Read();
    Check(input.ParserVersion == 39 && BitConverter.ToInt32(original, 4) > 106,
        "parser version stays 39 when the original header exceeds the nightly threshold");
    string temporary = null;
    bool Inspect(string[] arguments)
    {
        temporary = arguments[3].Trim('"');
        Check(arguments.SequenceEqual(new[] { "--force-binary-path", $"\"{assembly}\"", "--force-metadata-path",
            $"\"{temporary}\"", "--force-unity-version", unity }), "Cpp2IL receives explicit inputs");
        Check(!temporary.StartsWith(root) && File.ReadAllBytes(temporary).SequenceEqual(
            new byte[] { 0xAF, 0x1B, 0xB1, 0xFA, 39, 0, 0, 0, 5, 6 }), "only parser version changes in temporary file");
        return true;
    }
    Check(input.RunCpp2IL(assembly, Inspect) && !File.Exists(temporary), "success cleanup");
    Check(!input.RunCpp2IL(assembly, a => !Inspect(a)) && !File.Exists(temporary), "failure cleanup");
    try { input.RunCpp2IL(assembly, a => { Inspect(a); throw new IOException(); }); }
    catch (IOException) { Check(!File.Exists(temporary), "exception cleanup"); }
    Check(File.ReadAllBytes(source).SequenceEqual(original), "runtime bytes unchanged");

    File.WriteAllText(output, "fixture");
    List<string> files = ["Generated.dll"];
    Check(Read().IsCurrent(input.Identity, files, root), "matching cache");
    Check(!Read().IsCurrent(null, files, root), "legacy cache");
    Check(!Read().IsCurrent(input.Identity, [], root), "empty cache");
    Check(!Read().IsCurrent(input.Identity, [.. files, "Missing.dll"], root), "missing output");
    Environment.SetEnvironmentVariable(key, "31");
    Check(!Read().IsCurrent(input.Identity, files, root), "parser version changes");
    Environment.SetEnvironmentVariable(key, "39");
    original[4]++;
    File.WriteAllBytes(source, original);
    Check(!Read().IsCurrent(input.Identity, files, root), "original header changes");
}
finally
{
    Environment.SetEnvironmentVariable(key, previous);
    Environment.SetEnvironmentVariable(otherKey, otherPrevious);
    File.Delete(source);
    File.Delete(output);
    if (Directory.Exists(data)) Directory.Delete(data);
    if (Directory.Exists(root)) Directory.Delete(root);
}
