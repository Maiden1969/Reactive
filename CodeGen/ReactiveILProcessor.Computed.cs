using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Unity.CompilationPipeline.Common.Diagnostics;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private const string ComputedAttribute = "Reactive.Runtime.ComputedAttribute";

        private static CustomAttribute GetComputedAttribute(FieldDefinition field) =>
            field?.CustomAttributes.FirstOrDefault(attribute => attribute.AttributeType.FullName == ComputedAttribute);

        private static bool IsComputed(FieldDefinition field) => GetComputedAttribute(field) != null;

        private static bool AddComputedGetter(ModuleDefinition module, FieldDefinition field,
            HashSet<MethodDefinition> generated, List<DiagnosticMessage> diagnostics)
        {
            if (IsReactive(field) || !IsSupportedStorage(field))
            {
                Report(diagnostics, $"[Computed] requires a non-volatile field on a class without [Reactive]. Field: {field.FullName}");
                return false;
            }

            var type = field.DeclaringType;
            var name = GetComputedAttribute(field).ConstructorArguments[0].Value as string;
            var candidates = type.Methods.Where(method => method.Name == name && !method.IsConstructor &&
                !method.HasParameters && !method.HasGenericParameters && method.CallingConvention != MethodCallingConvention.VarArg &&
                method.ReturnType.FullName == field.FieldType.FullName && !IsStateMachine(method) &&
                (method.IsStatic || !field.IsStatic)).ToArray();
            if (candidates.Length != 1)
            {
                Report(diagnostics, $"[Computed] '{name}' must identify a parameterless synchronous method on {type.FullName} returning {field.FieldType.FullName}. A static field requires a static method. Field: {field.FullName}");
                return false;
            }

            string getterName = AccessorName(field.Name, false);
            var existing = type.Methods.FirstOrDefault(method => method.Name == getterName);
            if (existing != null)
            {
                if (existing.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == CompilerGenerated))
                    generated.Add(existing);
                else
                    Report(diagnostics, $"[Computed] cannot generate '{getterName}' because the name is in use. Field: {field.FullName}");
                return false;
            }

            var attributes = (MethodAttributes)(field.Attributes & FieldAttributes.FieldAccessMask) | MethodAttributes.HideBySig;
            if (field.IsStatic)
                attributes |= MethodAttributes.Static;
            var getter = new MethodDefinition(getterName, attributes, field.FieldType);
            type.Methods.Add(getter);
            MarkGenerated(getter);
            generated.Add(getter);
            field.IsNotSerialized = true;
            EmitComputedGetter(getter, field, candidates[0]);
            return true;
        }

        private static void EmitComputedGetter(MethodDefinition getter, FieldDefinition field, MethodDefinition compute)
        {
            var module = getter.Module;
            var fields = GetRuntimeType(module, "Reactive.Runtime.ReactiveFields");
            var tryRead = new GenericInstanceMethod(module.ImportReference(fields.Methods.Single(method => method.Name == "TryReadBoundComputed")));
            var read = new GenericInstanceMethod(module.ImportReference(fields.Methods.Single(method => method.Name == "ReadBoundComputed")));
            tryRead.GenericArguments.Add(field.FieldType);
            read.GenericArguments.Add(field.FieldType);

            var funcType = (GenericInstanceType)read.Parameters[2].ParameterType;
            var boundFuncType = new GenericInstanceType(funcType.ElementType);
            boundFuncType.GenericArguments.Add(field.FieldType);
            var constructor = new MethodReference(".ctor", module.TypeSystem.Void, boundFuncType) { HasThis = true };
            constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
            constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));

            var storage = FieldOnDeclaringType(field);
            var result = new VariableDefinition(field.FieldType);
            getter.Body.Variables.Add(result);

            var il = getter.Body.GetILProcessor();
            var miss = il.Create(OpCodes.Nop);
            EmitOwner(il, storage, field.IsStatic);
            il.Emit(OpCodes.Ldstr, FieldKey(field));
            il.Emit(OpCodes.Ldloca, result);
            il.Emit(OpCodes.Call, tryRead);
            il.Emit(OpCodes.Brfalse_S, miss);
            il.Emit(OpCodes.Ldloc, result);
            il.Emit(OpCodes.Ret);

            // Construct the delegate only when the owner first reads this computed field.
            il.Append(miss);
            EmitOwner(il, storage, field.IsStatic);
            il.Emit(OpCodes.Ldstr, FieldKey(field));
            EmitBoundMethodPointer(il, compute);
            il.Emit(OpCodes.Newobj, constructor);
            il.Emit(OpCodes.Call, read);
            il.Emit(OpCodes.Ret);
        }
    }
}
