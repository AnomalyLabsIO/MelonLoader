using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using MelonLoader.Il2CppAssemblyGenerator;
using MelonLoader.Il2CppAssemblyGenerator.Packages.Models;

if (args is ["--child"])
{
    Console.WriteLine("stdout captured");
    Console.Error.WriteLine("stderr captured");
    return Console.IsInputRedirected && Console.ReadLine() == null ? 17 : 1;
}

var root = Path.Combine(Path.GetTempPath(), "Generator tests " + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var server = new FakeHandler();
using var client = Core.webClient = new HttpClient(server);
try
{
    var process = new ExecutablePackage
    {
        Name = "fixture",
        ExeFilePath = Environment.ProcessPath,
        OutputFolder = Path.Combine(root, "dump")
    };
    Check(!process.Execute(["--child"]) && Core.Logger.Messages.Contains("fixture exited with code 17."),
        "closed input returns EOF and propagates failure");
    Check(Core.Logger.Messages.Contains("stdout captured") && Core.Logger.Messages.Contains("stderr captured"),
        "both output streams drained");

    string file = Path.Combine(root, "package.exe");
    const string url = "https://fixture.invalid/package";
    byte[] valid = { 1, 2, 3 };
    string expected = Convert.ToHexString(SHA256.HashData(valid));
    bool Verify(string path) => FileHandler.ValidFile(path, expected);
    void InstallFile(bool offline) => FileHandler.Install(url, file, file, offline, Verify);
    Reject(() => InstallFile(true), "missing offline package rejected");
    File.WriteAllText(file, "original");
    Reject(() => InstallFile(true), "invalid offline package rejected");
    Check(server.Requests == 0, "offline never contacts host");
    server.Data = new byte[] { 1 };
    Reject(() => InstallFile(false), "truncated download rejected");
    Check(File.ReadAllText(file) == "original", "failed download leaves original intact");
    server.Data = valid;
    InstallFile(false);
    Check(Verify(file), "verified replacement installed");
    InstallFile(true);
    Check(server.Requests == 2, "valid offline package reused");
    var package = new TestPackage { Name = "fixture", URL = url, Version = "1", FilePath = file, Destination = file };
    Check(package.Setup() && !Core.AssemblyGenerationNeeded, "valid cached package skips setup");
    File.WriteAllBytes(file, Array.Empty<byte>());
    LoaderConfig.Current.ForceOfflineGeneration = true;
    Check(!package.Setup() && server.Requests == 2, "missing offline contents fail without a request");
    LoaderConfig.Current.ForceOfflineGeneration = false;
    Check(package.Setup() && Verify(file) && Core.AssemblyGenerationNeeded, "invalid cache triggers repair and regeneration");

    string libs = Path.Combine(root, "UnityDependencies");
    Directory.CreateDirectory(libs);
    File.WriteAllBytes(Path.Combine(libs, "one.dll"), valid);
    File.WriteAllBytes(Path.Combine(libs, "two.dll"), valid);
    string signature = FileHandler.LibraryHash(libs);
    File.Delete(Path.Combine(libs, "one.dll"));
    bool VerifyLibs(string folder) => FileHandler.LibraryHash(folder) == signature;
    string archive = libs + ".zip";
    void InstallZip() => FileHandler.Install(url, archive, libs, false, VerifyLibs);
    ZipFile.CreateFromDirectory(libs, archive);
    server.Data = File.ReadAllBytes(archive);
    Reject(InstallZip, "incomplete local and remote archives rejected");
    Check(File.Exists(Path.Combine(libs, "two.dll")), "previous dependencies survive failed extraction");
    using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
    using (var entry = zip.CreateEntry("one.dll").Open())
        entry.Write(valid);
    server.Data = File.ReadAllBytes(archive);
    File.WriteAllText(archive, "invalid");
    InstallZip();
    Check(VerifyLibs(libs), "broken local zip repaired from staged download");
    Check(!Directory.EnumerateFiles(root, "*.part").Any() && Directory.GetDirectories(root).Length == 1,
        "staging cleaned");
    CacheTests.Run(root, Check);
    PerformanceTests.Run(root, Check, args.SingleOrDefault());
    return 0;
}
finally
{
    Directory.Delete(root, true);
}

static void Check(bool result, string name)
{
    if (!result) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

static void Reject(Action action, string name)
{
    try { action(); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new Exception(name);
}

sealed class TestPackage : PackageBase
{
    internal override bool ShouldSetup() => false;
}

sealed class FakeHandler : HttpMessageHandler
{
    internal int Requests;
    internal byte[] Data;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Data) });
    }
}
