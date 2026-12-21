using MelonLoader.Il2CppAssemblyGenerator;

const string key = "SCPSL_METADATA_VERSION";
const string unity = "6000.4.11f1";
var previous = Environment.GetEnvironmentVariable(key);
var root = Path.Combine(Path.GetTempPath(), $"SCPSL fixture {Guid.NewGuid():N}");
var data = Path.Combine(root, "Metadata");
var source = Path.Combine(data, "global-metadata.dat");
var assembly = Path.Combine(root, "GameAssembly.dll");
var output = Path.Combine(root, "Generated.dll");
byte[] original = [0xAF, 0x1B, 0xB1, 0xFA, 1, 2, 3, 4, 5, 6];

ScpslMetadata Read() => ScpslMetadata.Read("SCPSL", root, unity);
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
    foreach (string value in new[] { "0", "-1", " 39", "39.0", "2147483648" })
    {
        Environment.SetEnvironmentVariable(key, value);
        Reject($"invalid version '{value}'");
    }
    Check(ScpslMetadata.Read("OtherGame", root, unity) == null, "unrelated games ignore override");
    Environment.SetEnvironmentVariable(key, "39");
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
    File.Delete(source);
    File.Delete(output);
    if (Directory.Exists(data)) Directory.Delete(data);
    if (Directory.Exists(root)) Directory.Delete(root);
}
