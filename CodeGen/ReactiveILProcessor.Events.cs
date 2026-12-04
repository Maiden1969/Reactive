using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Unity.CompilationPipeline.Common.Diagnostics;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private static bool WeaveReactiveEvent(EventDefinition evt, HashSet<MethodDefinition> generated,
            List<DiagnosticMessage> diagnostics)
        {
            var marker = evt.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == AttributeName);
            if (marker == null) return false;

            var field = evt.DeclaringType.Fields.FirstOrDefault(f => f.Name == evt.Name &&
                f.FieldType.FullName == evt.EventType.FullName && IsCompilerGenerated(f));
            if (field == null || !IsSupported(field) || evt.AddMethod?.HasBody != true ||
                evt.RemoveMethod?.HasBody != true || !IsCompilerGenerated(evt.AddMethod) ||
                !IsCompilerGenerated(evt.RemoveMethod))
            {
                Report(diagnostics, $"[Reactive] requires a field-like event on a class. For custom add/remove accessors, mark the backing delegate field instead. Event: {evt.FullName}");
                return false;
            }

            // Reads and assignments inside the declaring class use the ordinary field weaver.
            bool changed = false;
            if (!IsReactive(field))
            {
                field.CustomAttributes.Add(new CustomAttribute(marker.Constructor));
                changed = true;
            }

            changed |= EmitEventAccessor(evt.AddMethod, field, true, generated);
            changed |= EmitEventAccessor(evt.RemoveMethod, field, false, generated);
            return changed;
        }

        private static bool IsCompilerGenerated(ICustomAttributeProvider member) =>
            member.CustomAttributes.Any(a => a.AttributeType.FullName == CompilerGenerated);

        private static bool EmitEventAccessor(MethodDefinition accessor, FieldDefinition field, bool add,
            HashSet<MethodDefinition> generated)
        {
            generated.Add(accessor);
            var module = accessor.Module;
            var runtime = GetRuntimeType(module, "Reactive.Runtime.ReactiveFields");
            var update = runtime.Methods.Single(m => m.Name == "UpdateEvent");
            if (accessor.Body.Instructions.Any(i => i.OpCode.Code == Code.Call &&
                i.Operand is MethodReference call && call.Name == update.Name &&
                call.DeclaringType.FullName == runtime.FullName))
                return false;

            accessor.Body = new MethodBody(accessor);
            accessor.DebugInformation.SequencePoints.Clear();
            accessor.DebugInformation.Scope = null;
            var il = accessor.Body.GetILProcessor();
            var storage = FieldOnDeclaringType(field);
            EmitOwner(il, storage, field.IsStatic);
            il.Emit(OpCodes.Ldstr, FieldKey(field));
            if (!field.IsStatic) il.Emit(OpCodes.Ldarg_0);
            il.Emit(field.IsStatic ? OpCodes.Ldsflda : OpCodes.Ldflda, storage);
            il.Emit(OpCodes.Ldarg, accessor.Parameters[0]);
            il.Emit(add ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
            var callUpdate = new GenericInstanceMethod(module.ImportReference(update));
            callUpdate.GenericArguments.Add(field.FieldType);
            il.Emit(OpCodes.Call, callUpdate);
            il.Emit(OpCodes.Ret);
            return true;
        }
    }
}
