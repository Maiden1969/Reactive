using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Unity.CompilationPipeline.Common.Diagnostics;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor : ILPostProcessor
    {
        private const string RuntimeAssembly = "Reactive.Runtime";
        private const string AttributeName = "Reactive.Runtime.ReactiveAttribute";
        private const string CompilerGenerated = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";

        public override ILPostProcessor GetInstance() => this;

        public override bool WillProcess(ICompiledAssembly assembly) =>
            assembly.Name == RuntimeAssembly || assembly.References.Any(path => Path.GetFileNameWithoutExtension(path) == RuntimeAssembly);

        public override ILPostProcessResult Process(ICompiledAssembly compiledAssembly)
        {
            using var resolver = new DefaultAssemblyResolver();
            foreach (var directory in compiledAssembly.References.Select(Path.GetDirectoryName).Distinct())
                if (!string.IsNullOrEmpty(directory))
                    resolver.AddSearchDirectory(directory);

            var input = compiledAssembly.InMemoryAssembly;
            using var pe = new MemoryStream(input.PeData);
            using var pdb = new MemoryStream(input.PdbData);
            bool hasSymbols = pdb.Length > 0;
            using var assembly = AssemblyDefinition.ReadAssembly(pe, new ReaderParameters
            {
                AssemblyResolver = resolver,
                ReadSymbols = hasSymbols,
                SymbolStream = hasSymbols ? pdb : null,
                SymbolReaderProvider = hasSymbols ? new PortablePdbReaderProvider() : null,
                InMemory = true
            });

            var diagnostics = new List<DiagnosticMessage>();
            bool isEditor = compiledAssembly.Defines.Contains("UNITY_EDITOR");
            bool changed = false;
            foreach (var module in assembly.Modules)
                changed |= Weave(module, isEditor, diagnostics);

            if (diagnostics.Count > 0)
                return new ILPostProcessResult(null, diagnostics);
            if (!changed)
                return null;

            using var outputPe = new MemoryStream();
            using var outputPdb = new MemoryStream();
            assembly.Write(outputPe, new WriterParameters
            {
                WriteSymbols = hasSymbols,
                SymbolStream = hasSymbols ? outputPdb : null,
                SymbolWriterProvider = hasSymbols ? new PortablePdbWriterProvider() : null
            });
            return new ILPostProcessResult(new InMemoryAssembly(outputPe.ToArray(), outputPdb.ToArray()), diagnostics);
        }

        private static bool Weave(ModuleDefinition module, bool isEditor, List<DiagnosticMessage> diagnostics)
        {
            var types = GetTypes(module.Types).ToArray();
            var generated = new HashSet<MethodDefinition>();
            var immutableTypes = new Dictionary<TypeReference, bool>();
            bool changed = false;

            foreach (var evt in types.SelectMany(type => type.Events))
                changed |= WeaveReactiveEvent(evt, generated, diagnostics);

            var flags = module.GetType("<ReactiveFieldFlags>");
            var existingFlags = flags?.Fields.ToDictionary(flag => flag.Name);
            foreach (var field in types.SelectMany(type => type.Fields).Where(field => IsReactive(field) || IsComputed(field)))
            {
                if (IsComputed(field))
                {
                    changed |= AddComputedGetter(module, field, generated, diagnostics);
                    continue;
                }

                if (!IsSupported(field))
                {
                    Report(diagnostics, $"[Reactive] requires a writable, non-volatile field on a reference type. Field: {field.FullName}");
                    continue;
                }

                var observed = isEditor ? null : GetObservationFlag(module, field, ref flags, existingFlags);

                changed |= AddAccessor(module, field, observed, false, isEditor && MayBeSerialized(field), generated, diagnostics);
                changed |= AddAccessor(module, field, observed, true, false, generated, diagnostics);
            }

            var collectionMethods = module.Assembly.Name.Name == RuntimeAssembly ? null :
                GetRuntimeType(module, "Reactive.Runtime.ReactiveLists").Methods
                    .Concat(GetRuntimeType(module, "Reactive.Runtime.ReactiveKeyedCollections").Methods)
                    .Where(m => m.IsPublic && m.HasGenericParameters).ToDictionary(m => m.Name);

            foreach (var method in types.SelectMany(type => type.Methods))
            {
                if (!method.HasBody || generated.Contains(method))
                    continue;

                changed |= RewriteImmutableAccesses(method, immutableTypes, diagnostics, out var rawReads);
                changed |= RewriteAccesses(method, diagnostics, rawReads);
                if (collectionMethods != null)
                    changed |= RewriteCollectionCalls(method, collectionMethods);
            }

            foreach (var type in types)
                changed |= WeaveWatches(type, diagnostics);

            return changed;
        }

        private static IEnumerable<TypeDefinition> GetTypes(IEnumerable<TypeDefinition> types)
        {
            foreach (var type in types)
            {
                yield return type;
                foreach (var nested in GetTypes(type.NestedTypes))
                    yield return nested;
            }
        }

        private static bool IsReactive(FieldDefinition field) =>
            field != null && field.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == AttributeName);

        private static bool IsSupported(FieldDefinition field) =>
            !field.IsInitOnly && IsSupportedStorage(field);

        private static bool IsSupportedStorage(FieldDefinition field) =>
            !field.DeclaringType.IsValueType && !field.IsLiteral &&
            field.FieldType is not (RequiredModifierType or OptionalModifierType or PointerType or
                FunctionPointerType or ByReferenceType);

        private static string AccessorName(string field, bool isSetter) =>
            (isSetter ? "__ReactiveSet_" : "__ReactiveGet_") + field;

        private static string FieldKey(FieldDefinition field) =>
            $"{field.Module.Assembly.Name.Name}:{field.DeclaringType.FullName}::{field.Name}";

        private static bool MayBeSerialized(FieldDefinition field) =>
            !field.IsStatic && !field.IsNotSerialized && (field.IsPublic || field.CustomAttributes.Any(attribute =>
                attribute.AttributeType.FullName is "UnityEngine.SerializeField" or "UnityEngine.SerializeReference"));

        // A flag on the business type itself could run its static initializer on an instance write.
        // The flag is conservative across all instances and closed generic forms of this field.
        private static FieldDefinition GetObservationFlag(ModuleDefinition module, FieldDefinition field,
            ref TypeDefinition flags, Dictionary<string, FieldDefinition> existingFlags)
        {
            if (flags == null)
            {
                flags = new TypeDefinition("", "<ReactiveFieldFlags>", TypeAttributes.NotPublic |
                    TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, module.TypeSystem.Object);
                module.Types.Add(flags);
            }

            string name = field.DeclaringType.FullName + "::" + field.Name;
            if (existingFlags != null && existingFlags.TryGetValue(name, out var existing)) return existing;
            var flag = new FieldDefinition(name, FieldAttributes.Assembly | FieldAttributes.Static, module.TypeSystem.Boolean);
            flags.Fields.Add(flag);
            return flag;
        }

        private static bool AddAccessor(ModuleDefinition module, FieldDefinition field, FieldReference observed, bool isSetter, bool validate,
            HashSet<MethodDefinition> generated, List<DiagnosticMessage> diagnostics)
        {
            var declaringType = field.DeclaringType;
            string name = AccessorName(field.Name, isSetter);
            var existing = declaringType.Methods.FirstOrDefault(method => method.Name == name);
            if (existing != null)
            {
                if (existing.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == CompilerGenerated))
                    generated.Add(existing);
                else
                    Report(diagnostics, $"[Reactive] cannot generate {name} for {field.FullName} because the name is in use.");
                return false;
            }

            // Field and method accessibility flags have the same values in ECMA-335.
            var attributes = (MethodAttributes)(field.Attributes & FieldAttributes.FieldAccessMask) |
                             MethodAttributes.HideBySig;
            if (field.IsStatic)
                attributes |= MethodAttributes.Static;
            var accessor = new MethodDefinition(name, attributes, isSetter ? module.TypeSystem.Void : field.FieldType);
            if (isSetter)
                accessor.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, field.FieldType));

            declaringType.Methods.Add(accessor);
            MarkGenerated(accessor);
            generated.Add(accessor);

            var runtimeType = GetRuntimeType(module, "Reactive.Runtime.ReactiveFields");
            var rawField = FieldOnDeclaringType(field);
            var il = accessor.Body.GetILProcessor();
            EmitOwner(il, rawField, field.IsStatic);
            il.Emit(OpCodes.Ldstr, FieldKey(field));

            if (isSetter)
            {
                if (!field.IsStatic)
                    il.Emit(OpCodes.Ldarg_0);
                il.Emit(field.IsStatic ? OpCodes.Ldsflda : OpCodes.Ldflda, rawField);
                il.Emit(field.IsStatic ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1);
                if (observed != null) il.Emit(OpCodes.Ldsfld, observed);
                string methodName = observed == null ? "Set" : "SetWoven";
                var set = new GenericInstanceMethod(module.ImportReference(runtimeType.Methods.Single(method => method.Name == methodName)));
                set.GenericArguments.Add(field.FieldType);
                il.Emit(OpCodes.Call, set);
            }
            else if (validate)
            {
                il.Emit(OpCodes.Ldtoken, rawField);
                il.Emit(OpCodes.Ldtoken, rawField.DeclaringType);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, rawField);
                var track = new GenericInstanceMethod(module.ImportReference(
                    runtimeType.Methods.Single(method => method.Name == "TrackSerialized")));
                track.GenericArguments.Add(field.FieldType);
                il.Emit(OpCodes.Call, track);
            }
            else
            {
                EmitOwner(il, rawField, field.IsStatic);
                il.Emit(OpCodes.Ldstr, FieldKey(field));
                if (observed != null) il.Emit(OpCodes.Ldsflda, observed);
                string methodName = observed == null ? "Track" : "TrackWoven";
                il.Emit(OpCodes.Call, module.ImportReference(runtimeType.Methods.Single(method => method.Name == methodName)));
                if (!field.IsStatic)
                    il.Emit(OpCodes.Ldarg_0);
                il.Emit(field.IsStatic ? OpCodes.Ldsfld : OpCodes.Ldfld, rawField);
                var readProjected = new GenericInstanceMethod(module.ImportReference(
                    runtimeType.Methods.Single(method => method.Name == "ReadProjected")));
                readProjected.GenericArguments.Add(field.FieldType);
                il.Emit(OpCodes.Call, readProjected);
            }

            if (!isSetter && field.FieldType is GenericInstanceType collection)
            {
                var (runtime, register) = collection.ElementType.FullName switch
                {
                    "System.Collections.Generic.List`1" or "System.Collections.Generic.IList`1" =>
                        ("Reactive.Runtime.ReactiveLists", validate ? "RegisterSerialized" : "Register"),
                    "System.Collections.Generic.HashSet`1" or "System.Collections.Generic.ISet`1" =>
                        ("Reactive.Runtime.ReactiveKeyedCollections", "RegisterSet"),
                    "Reactive.Runtime.SerializedHashSet`1" =>
                        ("Reactive.Runtime.ReactiveKeyedCollections", validate ? "RegisterSerializedSet" : "RegisterSet"),
                    "System.Collections.Generic.Dictionary`2" or "System.Collections.Generic.IDictionary`2" =>
                        ("Reactive.Runtime.ReactiveKeyedCollections", "RegisterDictionary"),
                    "Reactive.Runtime.SerializedDictionary`2" =>
                        ("Reactive.Runtime.ReactiveKeyedCollections", validate ? "RegisterSerializedDictionary" : "RegisterDictionary"),
                    _ => (null, null)
                };
                if (runtime != null)
                {
                    var helpers = GetRuntimeType(module, runtime);
                    var call = new GenericInstanceMethod(module.ImportReference(helpers.Methods.Single(m => m.Name == register)));
                    foreach (var argument in collection.GenericArguments)
                        call.GenericArguments.Add(argument);
                    il.Emit(OpCodes.Dup);
                    il.Emit(OpCodes.Call, call);
                }
            }

            il.Emit(OpCodes.Ret);
            return true;
        }

        private static TypeDefinition GetRuntimeType(ModuleDefinition module, string fullName)
        {
            var runtime = module.Assembly.Name.Name == RuntimeAssembly
                ? module
                : module.AssemblyResolver.Resolve(module.AssemblyReferences.FirstOrDefault(reference => reference.Name == RuntimeAssembly) ??
                    new AssemblyNameReference(RuntimeAssembly, new Version(0, 0, 0, 0))).MainModule;
            return runtime.GetType(fullName);
        }

        private static void MarkGenerated(MethodDefinition method)
        {
            var module = method.Module;
            var marker = new TypeReference("System.Runtime.CompilerServices", "CompilerGeneratedAttribute",
                module, module.TypeSystem.CoreLibrary);
            method.CustomAttributes.Add(new CustomAttribute(new MethodReference(".ctor", module.TypeSystem.Void, marker)
            {
                HasThis = true
            }));
        }

        private static FieldReference FieldOnDeclaringType(FieldDefinition field) => field.DeclaringType.HasGenericParameters
            ? new FieldReference(field.Name, field.FieldType, TypeInOwnGenericContext(field.DeclaringType))
            : field;

        private static TypeReference TypeInOwnGenericContext(TypeDefinition type)
        {
            if (!type.HasGenericParameters)
                return type;

            var declaringType = new GenericInstanceType(type);
            foreach (var parameter in type.GenericParameters)
                declaringType.GenericArguments.Add(parameter);
            return declaringType;
        }

        private static void EmitOwner(ILProcessor il, FieldReference field, bool isStatic)
        {
            if (!isStatic)
            {
                il.Emit(OpCodes.Ldarg_0);
                return;
            }

            var module = il.Body.Method.Module;
            var systemType = new TypeReference("System", "Type", module, module.TypeSystem.CoreLibrary);
            var typeHandle = new TypeReference("System", "RuntimeTypeHandle", module, module.TypeSystem.CoreLibrary, true);
            var getType = new MethodReference("GetTypeFromHandle", systemType, systemType);
            getType.Parameters.Add(new ParameterDefinition(typeHandle));
            il.Emit(OpCodes.Ldtoken, field.DeclaringType);
            il.Emit(OpCodes.Call, getType);
        }

        private static bool RewriteAccesses(MethodDefinition method, List<DiagnosticMessage> diagnostics,
            HashSet<Instruction> rawReads)
        {
            bool changed = false;
            bool initializing = method.IsConstructor && !method.IsStatic;

            foreach (var instruction in method.Body.Instructions)
            {
                if (initializing && IsConstructorChainCall(method, instruction))
                    initializing = false;

                if (rawReads?.Contains(instruction) == true || instruction.Operand is not FieldReference field ||
                    instruction.OpCode.Code is not (Code.Ldfld or Code.Ldsfld or Code.Stfld or Code.Stsfld or Code.Ldflda or Code.Ldsflda))
                    continue;

                FieldDefinition definition;
                try
                {
                    definition = field.Resolve();
                }
                catch (AssemblyResolutionException)
                {
                    continue;
                }

                bool computed = IsComputed(definition);
                if (computed ? !IsSupportedStorage(definition) : !IsReactive(definition) || !IsSupported(definition))
                    continue;

                bool isSetter = instruction.OpCode.Code is Code.Stfld or Code.Stsfld;
                if (instruction.OpCode.Code is Code.Ldflda or Code.Ldsflda || computed && isSetter)
                {
                    var location = method.DebugInformation.SequencePoints.LastOrDefault(point =>
                        !point.IsHidden && point.Offset <= instruction.Offset);
                    string restriction = computed
                        ? $"[Computed] field {definition.FullName} is read-only and cannot be assigned or passed by reference."
                        : $"[Reactive] cannot take the address of {definition.FullName} (for example, with ref/out).";
                    Report(diagnostics, $"{restriction} Method: {method.FullName}", location);
                    continue;
                }

                // C# emits instance field initializers before the base constructor call.
                if (initializing && instruction.OpCode.Code == Code.Stfld && definition.DeclaringType == method.DeclaringType)
                    continue;

                var accessor = new MethodReference(AccessorName(field.Name, isSetter),
                    isSetter ? method.Module.TypeSystem.Void : field.FieldType, field.DeclaringType)
                {
                    HasThis = !definition.IsStatic
                };
                if (isSetter)
                    accessor.Parameters.Add(new ParameterDefinition(field.FieldType));

                // Mutate the instruction in place to preserve branch and exception-handler targets.
                instruction.OpCode = definition.IsStatic ? OpCodes.Call : OpCodes.Callvirt;
                instruction.Operand = accessor;
                changed = true;
            }

            return changed;
        }

        private static bool IsConstructorChainCall(MethodDefinition method, Instruction instruction) =>
            instruction.OpCode.Code == Code.Call && instruction.Operand is MethodReference { Name: ".ctor" } called &&
            (called.DeclaringType.GetElementType().FullName == method.DeclaringType.FullName ||
             called.DeclaringType.GetElementType().FullName == method.DeclaringType.BaseType?.GetElementType().FullName);

        private static void Report(List<DiagnosticMessage> diagnostics, string message, SequencePoint location = null) =>
            diagnostics.Add(new DiagnosticMessage
            {
                DiagnosticType = DiagnosticType.Error,
                MessageData = message,
                File = location?.Document.Url,
                Line = location?.StartLine ?? 0,
                Column = location?.StartColumn ?? 0
            });
    }
}
