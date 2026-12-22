using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Runtime;
using MelonLoader.NativeUtils;
using static Il2CppInterop.Runtime.Runtime.Il2CppTypeEnum;

namespace MelonLoader.CompatibilityLayers;

internal sealed partial class ScpslModule
{
    // The client reads NativeHttp.Config while subscribing to HttpQuery.OnException.
    // Keep the game's setup, task, coroutine and disposal paths, including inlined callers.
    // The transport only warns and returns an empty response. It never touches the network.
    private static unsafe class OfflineHttp
    {
        private delegate void Initialize(nint method);
        private delegate byte CanUseRelay(nint method);
        private delegate byte MoveNext(nint self, nint method);

        private const int ConfigSize = 40;
        private static Bindings* fields;
        private static nint config, emptyOutput;

        internal static Action Prepare(nint http, nint relay, nint news)
        {
            nint init = Method(http, ".cctor", IL2CPP_TYPE_VOID);
            nint canUse = Method(relay, "get_CanUseSDR", IL2CPP_TYPE_BOOLEAN);
            nint next = news == 0 ? 0 : Method(NestedType(news, "<_Request>d__", iteratorType: true), "MoveNext", IL2CPP_TYPE_BOOLEAN, instance: true);
            if (init == canUse || init == next || canUse == next)
                throw new InvalidOperationException("Unexpected shared HTTP method.");
            PrepareBindings(http);
            return () => Install(http, init, canUse, next);
        }

        private static void Install(nint http, nint init, nint canUse, nint next)
        {
            // This getter is shared by HTTP route selection and the relay's exception
            // handler. Do not dispatch requests through the alternate transport.
            var route = new NativeHook<CanUseRelay>(canUse, (nint)(delegate* unmanaged<nint, byte>)&Offline);
            // Keep NewsLoader.Start's UI setup. Its request iterator passes an
            // empty feed to a parser that expects at least one article.
            var request = next == 0 ? null : new NativeHook<MoveNext>(next, (nint)(delegate* unmanaged<nint, nint, byte>)&SkipNews);
            var initializer = new NativeHook<Initialize>(init, (nint)(delegate* unmanaged<nint, void>)&InitializeOffline);
            try
            {
                Attach(route);
                if (request != null) Attach(request);
                Attach(initializer);
                il2cpp_runtime_class_init(http);
                if (fields->NativeConfig != config)
                    throw new InvalidOperationException("NativeHttp did not select the offline transport.");
            }
            finally
            {
                initializer.Detach();
                if (fields->NativeConfig != config)
                {
                    request?.Detach();
                    route.Detach();
                }
            }
            MelonDebug.Msg("SCP:SL offline HTTP installed.");
        }

        // Both verified x64 clients use these layouts. Validate the game's metadata
        // before treating any of its static fields as a native pointer.
        [StructLayout(LayoutKind.Sequential)]
        private struct Bindings
        {
            public nint Module, NativeConfig;
            public delegate* unmanaged<nint, nint, nuint, nint, Result> NativeSendRequest;
            public delegate* unmanaged<nint, nint, nuint, nint, AsyncResult> NativeSendRequestAsync;
            public delegate* unmanaged<nint, Result> NativePollAsync;
            public delegate* unmanaged<nint, void> FreeLpString;
        }

        private static void PrepareBindings(nint http)
        {
            foreach (var slot in typeof(Bindings).GetFields())
            {
                nint field = il2cpp_class_get_field_from_name(http, slot.Name);
                if (field == 0 || il2cpp_field_get_parent(field) != http ||
                    (il2cpp_field_get_flags(field) & FieldAttributes.Static) == 0 ||
                    il2cpp_field_get_offset(field) != (nuint)Marshal.OffsetOf<Bindings>(slot.Name).ToInt32() ||
                    (Il2CppTypeEnum)il2cpp_type_get_type(il2cpp_field_get_type(field)) is not
                        (IL2CPP_TYPE_PTR or IL2CPP_TYPE_I or IL2CPP_TYPE_FNPTR))
                    throw new MissingFieldException("NativeHttp", slot.Name);
                RequireType(field, slot.Name switch
                {
                    nameof(Bindings.Module) => "System.Void*",
                    nameof(Bindings.NativeConfig) => "NativeHttp.Config*",
                    _ => "System.IntPtr"
                });
            }
            CheckSize("Result", sizeof(Result));
            CheckSize("AsyncResult", sizeof(AsyncResult));
            CheckSize("Config", ConfigSize);
            nint result = NestedType(http, "Result");
            nint asyncResult = NestedType(http, "AsyncResult");
            nint settings = NestedType(http, "Config");
            CheckMember(result, "Code", 0, IL2CPP_TYPE_I4);
            Pointer(result, "Output", 8, "NativeHttp.LpString*");
            CheckMember(asyncResult, "Result", 0, IL2CPP_TYPE_VALUETYPE, result);
            Pointer(asyncResult, "Handle", 16, "System.Void*");
            Pointer(settings, "CurlVersion", 0, "System.SByte*");
            Pointer(settings, "Proxy", 24, "System.SByte*");
            Pointer(settings, "ProxyBypass", 32, "System.SByte*");

            // Generated wrappers erase pointer targets. Check the native metadata.
            static void Pointer(nint owner, string name, int offset, string expected)
            {
                CheckMember(owner, name, offset, IL2CPP_TYPE_PTR);
                RequireType(il2cpp_class_get_field_from_name(owner, name), expected);
            }

            static void RequireType(nint field, string expected)
            {
                nint text = il2cpp_type_get_name(il2cpp_field_get_type(field));
                try
                {
                    if (Marshal.PtrToStringUTF8(text) != expected)
                        throw new TypeLoadException($"Expected NativeHttp field type {expected}.");
                }
                finally { il2cpp_free(text); }
            }
            fields = (Bindings*)il2cpp_class_get_static_field_data(http);
            if (fields == null || fields->Module != 0 || fields->NativeConfig != 0)
                throw new InvalidOperationException("NativeHttp is not awaiting initialization.");

            // Output needs a valid native-sized length even for an empty response.
            // Keep the zero length and disabled config alive for the game.
            ReadOnlySpan<byte> text = "Unavailable (offline mode)"u8;
            int size = ConfigSize + sizeof(nuint) + text.Length + 1;
            config = RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(OfflineHttp), size);
            var buffer = new Span<byte>((void*)config, size);
            buffer.Clear();
            emptyOutput = config + ConfigSize;
            text.CopyTo(buffer[(ConfigSize + sizeof(nuint))..]);
            *(nint*)config = emptyOutput + sizeof(nuint); // CurlVersion for the HTTP info command.

            void CheckSize(string name, int expected)
            {
                nint type = NestedType(http, name);
                if (il2cpp_class_is_valuetype(type) == 0 || il2cpp_class_value_size(type, out _) != expected)
                    throw new TypeLoadException($"Incompatible NativeHttp.{name} layout.");
            }
        }

        [UnmanagedCallersOnly]
        private static byte Offline(nint method) => 0;

        [UnmanagedCallersOnly]
        private static void InitializeOffline(nint method)
        {
            fields->NativeSendRequest = &Send;
            fields->NativeSendRequestAsync = &SendAsync;
            fields->NativePollAsync = &Poll;
            fields->FreeLpString = &Release;
            fields->NativeConfig = config;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Result { internal int Code; internal nint Output; }

        [StructLayout(LayoutKind.Sequential)]
        private struct AsyncResult { internal Result Result; internal nint Handle; }

        private static void Warn()
        {
            // Never allow a logger exception to cross the unmanaged callback boundary.
            try { MelonLogger.Warning("NativeHttp: Unsupported Operation in offline mode."); }
            catch (Exception) { }
        }

        [UnmanagedCallersOnly]
        private static byte SkipNews(nint self, nint method)
        {
            Warn();
            return 0;
        }

        [UnmanagedCallersOnly]
        private static Result Send(nint url, nint data, nuint length, nint contentType)
        {
            Warn();
            return new Result { Output = emptyOutput };
        }

        // A zero handle selects the game's already-completed path.
        [UnmanagedCallersOnly]
        private static AsyncResult SendAsync(nint url, nint data, nuint length, nint contentType)
        {
            Warn();
            return new AsyncResult { Result = new Result { Output = emptyOutput } };
        }

        [UnmanagedCallersOnly]
        private static Result Poll(nint handle) => new() { Output = emptyOutput };

        // All requests share the same immutable empty output.
        [UnmanagedCallersOnly]
        private static void Release(nint output) { }
    }
}
