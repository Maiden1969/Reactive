using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private static TypeDefinition Parent(TypeDefinition type)
        {
            try { return type.BaseType?.Resolve(); }
            catch (AssemblyResolutionException) { return null; }
        }

        private static bool IsBehaviour(TypeDefinition type)
        {
            for (; type?.BaseType != null; type = Parent(type))
            {
                if (type.BaseType.FullName == "UnityEngine.MonoBehaviour") return true;
                if (type.BaseType.FullName == "System.Object") break;
            }
            return false;
        }

        private static MethodDefinition DisableMethod(TypeDefinition type) =>
            type.Methods.FirstOrDefault(m => m.Name == "OnDisable" && !m.IsStatic && !m.HasParameters);

        private static bool WeaveOwner(TypeDefinition type)
        {
            var module = type.Module;
            bool changed = false;
            foreach (var method in type.Methods)
            {
                if (!method.HasBody || method.IsStatic || method.IsConstructor || IsStateMachine(method) ||
                    method.Name.StartsWith("<") || IsCompilerGenerated(method) && !method.Name.StartsWith("__Reactive")) continue;
                var calls = method.Body.Instructions.Where(i => i.OpCode.Code == Code.Call &&
                    i.Operand is MethodReference call && call.DeclaringType.FullName == "Reactive.Runtime.ReactiveAPI" &&
                    call.Name == "Watch" && call.ReturnType.FullName == "Reactive.Runtime.StopFunc").ToArray();
                if (calls.Length == 0) continue;
                method.Body.SimplifyMacros();
                var il = method.Body.GetILProcessor();
                foreach (var call in calls)
                {
                    if (call.Next?.Next?.Operand is MethodReference existing && existing.Name == "BindOwner") continue;
                    var owner = il.Create(OpCodes.Ldarg_0);
                    il.InsertAfter(call, owner);
                    il.InsertAfter(owner, il.Create(OpCodes.Call, ImportWatchLifetimeMethod(module, "BindOwner")));
                    changed = true;
                }
                method.Body.OptimizeMacros();
            }

            var disable = DisableMethod(type);
            if (disable == null)
            {
                // Inherit the existing Unity message, including private base handlers.
                for (var parent = Parent(type); parent != null; parent = Parent(parent))
                    if (DisableMethod(parent) != null) return changed;

                disable = new MethodDefinition("OnDisable", MethodAttributes.Private | MethodAttributes.HideBySig,
                    module.TypeSystem.Void);
                type.Methods.Add(disable);
                MarkGenerated(disable);
                disable.Body.GetILProcessor().Emit(OpCodes.Ret);
            }
            const string marker = "Reactive.Runtime.ReactiveDisableHookAttribute";
            if (!disable.HasBody || disable.CustomAttributes.Any(a => a.AttributeType.FullName == marker)) return changed;
            var constructor = GetRuntimeType(module, marker).Methods.Single(m => m.IsConstructor);
            disable.CustomAttributes.Add(new CustomAttribute(module.ImportReference(constructor)));
            var processor = disable.Body.GetILProcessor();
            var entry = disable.Body.Instructions[0];
            processor.InsertBefore(entry, processor.Create(OpCodes.Ldarg_0));
            processor.InsertBefore(entry, processor.Create(OpCodes.Call, ImportWatchLifetimeMethod(module, "NotifyDisable")));
            return true;
        }
    }
}
