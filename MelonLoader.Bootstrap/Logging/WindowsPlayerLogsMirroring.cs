#if WINDOWS
using System.Runtime.InteropServices;
using System.Text;

namespace MelonLoader.Bootstrap.Logging;

internal static class WindowsPlayerLogsMirroring
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int WriteFileFn(nint hFile, nint lpBuffer, int nNumberOfBytesToWrite,
        ref int lpNumberOfBytesWritten, nint lpOverlapped);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate nint CreateFileWFn(string lpFileName,
        uint dwDesiredAccess,
        int dwShareMode,
        nint lpSecurityAttributes,
        int dwCreationDisposition,
        int dwFlagsAndAttributes,
        nint hTemplateFile);

    private static readonly CreateFileWFn HookCreateFileWDelegate = HookCreateFileW;
    private static readonly WriteFileFn HookWriteFileDelegate = HookWriteFile;
    
    private static nint _logHandle;
    
    private static readonly StringBuilder LogBuffer = new(2048);

    internal static void SetupPlayerLogMirroring()
    {
        PltHook.InstallHooks(
        [
            ("CreateFileW", Marshal.GetFunctionPointerForDelegate(HookCreateFileWDelegate)),
            ("WriteFile", Marshal.GetFunctionPointerForDelegate(HookWriteFileDelegate))
        ]);
    }

    private static IntPtr HookCreateFileW(string lpfilename, uint dwdesiredaccess, int dwsharemode, IntPtr lpsecurityattributes, int dwcreationdisposition, int dwflagsandattributes, nint htemplatefile)
    {
        var handle = WindowsNative.CreateFileW(lpfilename, dwdesiredaccess, dwsharemode, lpsecurityattributes,
            dwcreationdisposition, dwflagsandattributes, htemplatefile);
        if (_logHandle == 0 && handle != -1 && (lpfilename.EndsWith("Player.log") || lpfilename.EndsWith("output_log.txt")))
        {
            _logHandle = handle;
            MelonDebug.Log($"Found player logs file with handle 0x{_logHandle:X} at: {lpfilename}");
        }
        return handle;
    }

    private static int HookWriteFile(nint hFile, nint lpBuffer, int nNumberOfBytesToWrite,
                                    ref int lpNumberOfBytesWritten, nint lpOverlapped)
    {
        bool writeToPlayerLog = _logHandle != 0 && hFile == _logHandle;
        bool writeToStandardHandles = ConsoleHandler.IsConsoleOutputHandle(hFile);
        if (writeToPlayerLog || writeToStandardHandles)
        {
            string log = Marshal.PtrToStringUTF8(lpBuffer, nNumberOfBytesToWrite);
            LogBuffer.Append(log);
            if (LogBuffer[^1] == '\n')
            {
                LogBuffer.Remove(LogBuffer.Length - 1, 1);
                Core.PlayerLogger.Msg(LogBuffer.ToString());
                LogBuffer.Clear();
            }
            if (writeToStandardHandles)
                return 1;
        }
        return WindowsNative.WriteFile(hFile, lpBuffer, nNumberOfBytesToWrite, ref lpNumberOfBytesWritten, lpOverlapped);
    }
}
#endif
