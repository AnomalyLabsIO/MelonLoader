using System;
using Il2Cpp;
using Il2CppUtils.Http.SDR;
using MelonLoader;
using Request = Il2CppSystem.Threading.Tasks.Task<string>;

[assembly: MelonInfo(typeof(OfflineHttpSmoke), "OfflineHttpSmoke", "1.0.0", "SCPSL")]
[assembly: MelonGame("Northwood", "SCPSL")]

public sealed class OfflineHttpSmoke : MelonMod
{
    private const string Url = "http://127.0.0.1:1/offline";
    private const string Body = "offline-probe";
    private const string ContentType = "text/plain";
    private Request[] pending;
    private int frames, warnings;

    public override void OnSceneWasInitialized(int index, string name)
    {
        if (name != "NewMainMenu" || Array.IndexOf(Environment.GetCommandLineArgs(), "--scpsl-http-smoke") < 0)
            return;

        if (!HttpQuery.GetInfo().Contains("Unavailable (offline mode)") || HttpQuery.WeakSecurity ||
            SteamDatagramRelayHandler.CanUseSDR)
            throw new InvalidOperationException("Offline HTTP is not installed. No requests attempted.");

        LoggerInstance.Msg("Checking offline GET and POST through NativeHttp and HttpQuery.");
        MelonLogger.WarningCallbackHandler += CountWarning;
        if (NativeHttp.Get(Url) != "" || NativeHttp.Post(Url, Body, ContentType) != "" ||
            HttpQuery.Get(Url) != "" || HttpQuery.Post(Url, Body, ContentType) != "")
            throw new InvalidOperationException("Unexpected synchronous response.");

        Check(NativeHttp.GetCoroutine(Url));
        Check(NativeHttp.PostCoroutine(Url, Body, ContentType));
        Check(HttpQuery.GetCoroutine(Url));
        Check(HttpQuery.PostCoroutine(Url, Body, ContentType));
        pending = [NativeHttp.GetAsync(Url), NativeHttp.PostAsync(Url, Body, ContentType),
            HttpQuery.GetAsync(Url), HttpQuery.PostAsync(Url, Body, ContentType)];
    }

    private void CountWarning(string source, string message)
    {
        if (message == "NativeHttp: Unsupported Operation in offline mode.")
            warnings++;
    }

    private static void Check(HttpCoroutine request)
    {
        try
        {
            if (request.Wait() != float.NegativeInfinity)
                throw new InvalidOperationException("HTTP coroutine did not immediately complete.");
            request.CheckResult();
            // 15.0.0 exposes the completion status as a property as well.
            if (request.GetType().GetProperty("IsSuccessful")?.GetValue(request) is false)
                throw new InvalidOperationException("Offline coroutine reported an error.");
            if (request.GetText() != "" || request.GetBytes().Length != 0)
                throw new InvalidOperationException("Unexpected coroutine response.");
        }
        finally { request.Dispose(); }
    }

    public override void OnUpdate()
    {
        if (pending == null)
            return;

        if (++frames < 120 && Array.Exists(pending, request => !request.IsCompleted))
            return;

        var tasks = pending;
        pending = null;
        MelonLogger.WarningCallbackHandler -= CountWarning;
        if (warnings != 12)
            throw new InvalidOperationException($"Expected one warning per request. Received {warnings}.");
        foreach (var task in tasks)
            if (!task.IsCompleted || task.IsFaulted || task.IsCanceled || task.Result != "")
                throw new InvalidOperationException("Unexpected task status or response.");
        LoggerInstance.Msg($"PASS 12 offline requests, 4 coroutine disposals, 4 completed tasks ({frames} frames).");
    }
}
