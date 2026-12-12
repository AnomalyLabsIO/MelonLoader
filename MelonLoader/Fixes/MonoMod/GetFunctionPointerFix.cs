using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace MelonLoader.Fixes.MonoMod;

// https://github.com/AnomalyLabsIO/Anomaly/pull/3
// MonoMod's own startup calls GetNativeStart before Harmony can patch it.
// Apply this to the loader's copy of RuntimeDetour 22.7.31.1 (net5.0, Windows x64).
internal static class GetFunctionPointerFix
{
    internal static void Install(ModuleDefinition module)
    {
        var platform = module.GetType("MonoMod.RuntimeDetour.Platforms.DetourRuntimeNETPlatform");
        var body = platform.Methods.Single(m => m.Name == "GetFunctionPointer").Body;

        // After following a CLR jump the scan probes a ushort at offsets 0..15.
        // At IL_03ae a body at ...ff0 therefore needs a byte from the next page.
        // Guard each operand, including displacements and probes after further jumps.
        var done = body.Instructions.Single(i => i.Offset == 0x0515);
        var loads = body.Instructions.Where(i => i.Offset >= 0x02ad &&
            i.OpCode.Name.StartsWith("ldind.", StringComparison.Ordinal)).ToArray();
        if (loads.Length != 19 || done.Previous.OpCode.FlowControl != FlowControl.Branch ||
            done.OpCode != OpCodes.Ldloc_2 || done.Next.OpCode != OpCodes.Ret)
            throw new InvalidDataException("Unexpected x64 GetFunctionPointer layout.");

        var read = AddReader(platform);
        var address = new VariableDefinition(module.TypeSystem.IntPtr);
        var value = new VariableDefinition(module.TypeSystem.Int64);
        var bytesRead = new VariableDefinition(module.TypeSystem.UIntPtr);
        body.Variables.Add(address);
        body.Variables.Add(value);
        body.Variables.Add(bytesRead);

        body.SimplifyMacros();
        var il = body.GetILProcessor();
        // Two probes have operands below the address. Discard them on failure
        // before returning the current candidate (ldloc.2 / ret).
        var popTwo = il.Create(OpCodes.Pop);
        var popOne = il.Create(OpCodes.Pop);
        il.InsertBefore(done, popTwo);
        il.InsertBefore(done, popOne);
        foreach (var load in loads)
        {
            int size = load.OpCode.Code switch
            {
                Code.Ldind_U1 => 1,
                Code.Ldind_U2 => 2,
                Code.Ldind_I4 or Code.Ldind_U4 => 4,
                Code.Ldind_I8 => 8,
                _ => throw new InvalidDataException(load.ToString())
            };

            var failure = load.Offset switch
            {
                0x02f5 => popTwo, // this and current in NotThePreStub
                0x0447 => popOne, // left side of the register comparison
                _ => done
            };

            // Only consume a complete copy. The original typed load reads the local,
            // so there is no second access to the potentially unmapped address.
            void Emit(Instruction instruction) => il.InsertBefore(load, instruction);
            Emit(il.Create(OpCodes.Stloc, address));
            Emit(il.Create(OpCodes.Ldc_I4_M1)); // current process pseudo-handle
            Emit(il.Create(OpCodes.Conv_I));
            Emit(il.Create(OpCodes.Ldloc, address));
            Emit(il.Create(OpCodes.Ldloca, value));
            Emit(il.Create(OpCodes.Ldc_I4, size));
            Emit(il.Create(OpCodes.Conv_U));
            Emit(il.Create(OpCodes.Ldloca, bytesRead));
            Emit(il.Create(OpCodes.Call, read));
            Emit(il.Create(OpCodes.Brfalse, failure));
            Emit(il.Create(OpCodes.Ldloc, bytesRead));
            Emit(il.Create(OpCodes.Ldc_I4, size));
            Emit(il.Create(OpCodes.Conv_U));
            Emit(il.Create(OpCodes.Bne_Un, failure));
            Emit(il.Create(OpCodes.Ldloca, value));
        }
        body.OptimizeMacros();
    }

    private static MethodDefinition AddReader(TypeDefinition platform)
    {
        var types = platform.Module.TypeSystem;
        var kernel = platform.Module.ModuleReferences.Single(m => m.Name == "kernel32.dll");
        var method = new MethodDefinition("ReadProcessMemory",
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.PInvokeImpl, types.Int32)
        {
            ImplAttributes = MethodImplAttributes.PreserveSig,
            PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CallConvWinapi | PInvokeAttributes.NoMangle, "ReadProcessMemory", kernel)
        };
        foreach (var type in new[] { types.IntPtr, types.IntPtr, types.Int64.MakeByReferenceType(),
                     types.UIntPtr, types.UIntPtr.MakeByReferenceType() })
            method.Parameters.Add(new ParameterDefinition(type));
        platform.Methods.Add(method);
        return method;
    }
}
