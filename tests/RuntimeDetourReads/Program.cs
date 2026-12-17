using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using Mono.Cecil;
using MonoMod.RuntimeDetour;
using MonoMod.RuntimeDetour.Platforms;
using OpCodes = Mono.Cecil.Cil.OpCodes;

// Build the win-x64 loader first, then run dotnet run -c Release from this folder.
// The fixture pages contain data only. No code in them is executed.
internal static class Program
{
    private const int Page = 4096;
    private static int checks;
    private static readonly MethodInfo Example = typeof(Program).GetMethod(nameof(Setter))!;

    public static void Setter(int value) { }

    private static void Main()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64 || Environment.SystemPageSize != Page)
            throw new PlatformNotSupportedException("Requires Windows x64 with 4 KiB pages.");
        var path = typeof(DetourHelper).Assembly.Location;
        Console.WriteLine($"Runtime {Environment.Version}, RuntimeDetour {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}");
        var stock = new Resolver(Path.Combine(AppContext.BaseDirectory, "stock.dll"), trace: true);
        var guarded = new Resolver(path, trace: false);
        nint pages = VirtualAlloc(0, Page * 2, 0x3000, 4); // reserve + commit, PAGE_READWRITE
        if (pages == 0) throw new InvalidOperationException("VirtualAlloc failed.");
        try
        {
            nint edge = pages + Page, entry = pages + 64, body = pages + 256;
            Jump(entry, edge - 16);
            Write(edge - 16, 0x89, 0x51, 0x18, 0xc3); // PR #3 setter
            Equal(edge - 16, stock.Resolve(entry), "stock target");
            Equal(edge - 1, stock.LastScan, "stock two-byte read");
            Console.WriteLine("Stock scan read bytes +15 and +16 of the FF0 setter with both pages committed.");

            if (!VirtualFree(edge, Page, 0x4000)) throw new InvalidOperationException("Decommit failed.");
            Equal(edge - 16, guarded.Resolve(entry), "FF0 setter with next page reserved");
            Jump(edge - 6, body);
            Equal(body, guarded.Resolve(edge - 6), "complete six-byte CLR entry");
            Marshal.WriteByte(edge - 1, 0);
            Equal(edge - 6, guarded.Resolve(edge - 6), "non-CLR jump");
            Write(edge - 5, 0xe9, 0, 0, 0, 0);
            Equal(edge - 5, guarded.Resolve(edge - 5), "truncated entry");
            Write(edge - 4, 0xe8, 0, 0, 0);
            Equal(edge - 4, guarded.Resolve(edge - 4), "truncated fixup");

            // The second scan can restart at a new address or read a displacement
            // through byte 33. Check every truncation and the complete patterns.
            byte[] absolute = { 0x48, 0xb8, 0, 0, 0, 0, 0, 0, 0, 0, 0xff, 0xe0 };
            BinaryPrimitives.WriteInt64LittleEndian(absolute.AsSpan(2), body);
            byte[] conditional = new byte[34];
            conditional[15] = 0x48;
            conditional[16] = 0xb8;
            WriteBytes(conditional, 25, 0x66, 0xff, 0x08, 0x0f, 0x85);
            BinaryPrimitives.WriteInt32LittleEndian(conditional.AsSpan(30), checked((int)(body - edge)));
            byte[] ngen = new byte[33];
            BinaryPrimitives.WriteInt32LittleEndian(ngen, 1959363912);
            BinaryPrimitives.WriteInt32LittleEndian(ngen.AsSpan(5), 1224837960);
            BinaryPrimitives.WriteInt32LittleEndian(ngen.AsSpan(18), 1958886217);
            BinaryPrimitives.WriteUInt16LittleEndian(ngen.AsSpan(23), 47176);
            BinaryPrimitives.WriteInt64LittleEndian(ngen.AsSpan(25), body);
            foreach (byte[] pattern in new[] { absolute, conditional, ngen })
            {
                for (int available = 1; available <= pattern.Length; available++)
                {
                    nint start = edge - available;
                    Marshal.Copy(pattern, 0, start, available);
                    Jump(entry, start);
                    nint target = guarded.Resolve(pattern == ngen ? start : entry);
                    Equal(available == pattern.Length ? body : start, target, $"pattern {pattern.Length}, available {available}");
                }
            }

            Jump(entry, body);
            BinaryPrimitives.WriteInt64LittleEndian(absolute.AsSpan(2), edge - 16);
            Write(body, absolute);
            Write(edge - 16, 0x89, 0x51, 0x18, 0xc3);
            Equal(edge - 16, guarded.Resolve(entry), "second hop to FF0");
        }
        finally { VirtualFree(pages, 0, 0x8000); }

        // Also exercise the untouched build output through the same public API as Bootstrap.
        RuntimeHelpers.PrepareMethod(Example.MethodHandle);
        nint compiled = Example.GetNativeStart();
        if (compiled == 0) throw new InvalidOperationException("Missing code address.");
        DetourHelper.Runtime.Pin(Example);
        try { Equal(compiled, Example.GetNativeStart(), "pinned method"); }
        finally { DetourHelper.Runtime.Unpin(Example); }
        var dynamic = new DynamicMethod("Fixture", typeof(void), Type.EmptyTypes);
        dynamic.GetILGenerator().Emit(System.Reflection.Emit.OpCodes.Ret);
        var callback = (Action)dynamic.CreateDelegate(typeof(Action));
        callback();
        nint generated = dynamic.GetNativeStart();
        if (generated == 0) throw new InvalidOperationException("Missing dynamic code address.");
        Equal(generated, callback.Method.GetNativeStart(), "RTDynamicMethod");
        Console.WriteLine($"PASS {checks} checks");
    }

    // Only the in-memory fixture's base pointer supplier is replaced. The complete
    // guarded GetFunctionPointer runs unchanged. Observe the stock read *only*
    // with a mapped second page, avoiding an intentional process crash.
    private sealed class Resolver
    {
        private readonly FieldInfo entry, scan;
        private readonly Func<MethodBase, RuntimeMethodHandle, nint> resolve;

        internal Resolver(string path, bool trace)
        {
            using var module = ModuleDefinition.ReadModule(path);
            var platform = module.GetType(typeof(DetourRuntimeNETPlatform).FullName);
            var get = platform.Methods.Single(m => m.Name == "GetFunctionPointer");
            if (!trace && get.Body.Instructions.Count(i => i.Operand is MethodReference m && m.Name == "ReadProcessMemory") != 19)
                throw new InvalidOperationException("Build the guarded win-x64 loader before running this test.");
            var parent = module.GetType(typeof(DetourRuntimeILPlatform).FullName);
            var field = new FieldDefinition("Entry", Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, module.TypeSystem.IntPtr);
            var last = new FieldDefinition("LastScan", field.Attributes, field.FieldType);
            parent.Fields.Add(field);
            parent.Fields.Add(last);
            var supply = parent.Methods.Single(m => m.Name == "GetFunctionPointer").Body;
            supply.Instructions.Clear();
            supply.GetILProcessor().Emit(OpCodes.Ldsfld, field);
            supply.GetILProcessor().Emit(OpCodes.Ret);
            if (trace)
            {
                var il = get.Body.GetILProcessor();
                var load = get.Body.Instructions.Single(i => i.Offset == 0x03ae && i.OpCode == OpCodes.Ldind_U2);
                il.InsertBefore(load, il.Create(OpCodes.Dup));
                il.InsertBefore(load, il.Create(OpCodes.Stsfld, last));
            }
            using var copy = new MemoryStream();
            module.Write(copy);
            var assembly = Assembly.Load(copy.ToArray());
            var type = assembly.GetType(platform.FullName)!;
            entry = type.BaseType!.GetField(field.Name)!;
            scan = type.BaseType.GetField(last.Name)!;
            var method = type.GetMethod(get.Name, BindingFlags.NonPublic | BindingFlags.Instance)!;
            resolve = method.CreateDelegate<Func<MethodBase, RuntimeMethodHandle, nint>>(FormatterServices.GetUninitializedObject(type));
        }

        public nint LastScan => (nint)scan.GetValue(null)!;
        public nint Resolve(nint address)
        {
            entry.SetValue(null, address);
            return resolve(Example, Example.MethodHandle);
        }
    }

    private static void Equal(nint expected, nint actual, string description)
    {
        if (actual != expected) throw new Exception($"{description}: expected {expected:X}, got {actual:X}");
        checks++;
    }

    private static void Jump(nint from, nint to)
    {
        Marshal.WriteByte(from, 0xe9);
        Marshal.WriteInt32(from + 1, checked((int)(to - from - 5)));
        Marshal.WriteByte(from + 5, 0x5f);
    }

    private static void Write(nint address, params byte[] bytes) => Marshal.Copy(bytes, 0, address, bytes.Length);
    private static void WriteBytes(byte[] destination, int offset, params byte[] bytes) => bytes.CopyTo(destination, offset);

    [DllImport("kernel32.dll")] private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);
    [DllImport("kernel32.dll")] private static extern bool VirtualFree(nint address, nuint size, uint type);
}
