// Unity can close handles during thread teardown, after NativeAOT has detached.
// Keep this callback entirely native, including the non-console path.
__declspec(dllimport) int __stdcall CloseHandle(void *handle);
typedef int (__stdcall *CloseHandleFn)(void *);

static void *outputHandle;
static void *errorHandle;

static int __stdcall CloseUnlessConsole(void *handle)
{
    if (handle && handle != (void *)-1 && (handle == outputHandle || handle == errorHandle))
        return 1;
    return CloseHandle(handle);
}

// Called once before Unity starts. The bootstrap stays loaded for the process lifetime.
CloseHandleFn __cdecl MLGetConsoleCloseGuard(void *output, void *error)
{
    outputHandle = output;
    errorHandle = error;
    return CloseUnlessConsole;
}
