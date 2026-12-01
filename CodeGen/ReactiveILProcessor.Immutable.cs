using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using Unity.CompilationPipeline.Common.Diagnostics;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private const string ImmutableAttribute = "Reactive.Runtime.ImmutableAttribute";
        private const string IsReadOnlyAttribute = "System.Runtime.CompilerServices.IsReadOnlyAttribute";

        private static bool RewriteImmutableAccesses(MethodDefinition method, Dictionary<TypeReference, bool> immutableTypes,
            List<DiagnosticMessage> diagnostics, out HashSet<Instruction> rawReads)
        {
            rawReads = null;
            var addresses = new List<(Instruction Address, Instruction Use, FieldReference Field)>();
            var stores = new List<Instruction>();
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.Operand is not FieldReference field)
                    continue;

                var code = instruction.OpCode.Code;
                if (code == Code.Stfld && IsImmutable(field.DeclaringType, immutableTypes))
                {
                    // A value-type constructor can initialize storage before all fields have been assigned.
                    if (method.IsConstructor && !method.IsStatic &&
                        method.DeclaringType.FullName == field.DeclaringType.GetElementType().FullName)
                        continue;

                    if (HasStorePrefix(instruction))
                    {
                        ReportImmutable(diagnostics, method, instruction,
                            $"[Immutable] cannot replace the whole value for a prefixed write to member '{field.Name}'.");
                        continue;
                    }

                    stores.Add(instruction);
                }
                else if (code is Code.Ldflda or Code.Ldsflda)
                {
                    if (code == Code.Ldflda && IsImmutable(field.DeclaringType, immutableTypes))
                    {
                        ReportImmutable(diagnostics, method, instruction, $"Cannot take the address of [Immutable] member '{field.Name}'.");
                        continue;
                    }

                    if (!IsImmutable(ClosedFieldType(field), immutableTypes))
                        continue;

                    if (!TryFindAddressUse(method, instruction, out var use, out int depth) ||
                        !IsDirectFieldAccess(use, field) && !IsReadOnlyCall(use, depth))
                    {
                        (rawReads ??= new HashSet<Instruction>()).Add(instruction);
                        ReportImmutable(diagnostics, method, instruction,
                            $"[Immutable] field '{field.Name}' supports direct member reads and assignments. " +
                            "Use an explicit copy and assign it back for ref/out, compound assignments, and mutating method calls.");
                        continue;
                    }

                    addresses.Add((instruction, use, field));
                }
            }

            if (addresses.Count == 0 && stores.Count == 0)
                return false;

            method.Body.SimplifyMacros();
            var il = method.Body.GetILProcessor();
            var redirectedStores = new HashSet<Instruction>();
            foreach (var (address, use, field) in addresses)
            {
                var load = address.OpCode.Code == Code.Ldsflda ? OpCodes.Ldsfld : OpCodes.Ldfld;
                if (use.OpCode.Code == Code.Stfld)
                {
                    if (HasStorePrefix(use) || !IsReactive(field.Resolve()))
                        continue;

                    rawReads ??= new HashSet<Instruction>();
                    RewriteReactiveMemberStore(il, address, use, field, load, rawReads);
                    redirectedStores.Add(use);
                }
                else
                {
                    address.OpCode = load;
                    if (use.OpCode.Code != Code.Ldfld)
                    {
                        var copy = AddImmutableLocal(method, ClosedFieldType(field));
                        var save = il.Create(OpCodes.Stloc, copy);
                        il.InsertAfter(address, save);
                        il.InsertAfter(save, il.Create(OpCodes.Ldloca, copy));
                    }
                }
            }

            foreach (var store in stores)
                if (!redirectedStores.Contains(store))
                    RewriteImmutableMemberStore(il, store);

            method.Body.OptimizeMacros();
            return true;
        }

        private static void RewriteReactiveMemberStore(ILProcessor il, Instruction address, Instruction store,
            FieldReference field, OpCode load, HashSet<Instruction> rawReads)
        {
            bool isStatic = load == OpCodes.Ldsfld;
            // Preserve the receiver and check it before the RHS, as ldflda did.
            // Read the copy again at the actual store, so changes made by the RHS are preserved.
            var check = isStatic ? address : il.Create(load, field);
            if (!isStatic)
            {
                address.OpCode = OpCodes.Dup;
                address.Operand = null;
                il.InsertAfter(address, check);
            }
            else
            {
                address.OpCode = load;
            }

            var discard = il.Create(OpCodes.Pop);
            il.InsertAfter(check, discard);
            rawReads.Add(check);

            var member = (FieldReference)store.Operand;
            var value = AddImmutableLocal(il.Body.Method, ClosedFieldType(member));
            var copy = AddImmutableLocal(il.Body.Method, ClosedFieldType(field));
            ReplaceImmutableStore(store, value);

            var read = il.Create(load, field);
            rawReads.Add(read);
            var tail = store;
            if (!isStatic)
                InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Dup));
            InsertImmutableInstruction(il, ref tail, read);
            EmitImmutableCopyUpdate(il, ref tail, member, value, copy);
            InsertImmutableInstruction(il, ref tail, il.Create(isStatic ? OpCodes.Stsfld : OpCodes.Stfld, field));
        }

        private static void RewriteImmutableMemberStore(ILProcessor il, Instruction store)
        {
            var member = (FieldReference)store.Operand;
            var value = AddImmutableLocal(il.Body.Method, ClosedFieldType(member));
            var copy = AddImmutableLocal(il.Body.Method, member.DeclaringType);
            ReplaceImmutableStore(store, value);

            var tail = store;
            // Keep the original managed address on the stack for the whole-value writeback.
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Dup));
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Ldobj, copy.VariableType));
            EmitImmutableCopyUpdate(il, ref tail, member, value, copy);
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Stobj, copy.VariableType));
        }

        private static void ReplaceImmutableStore(Instruction store, VariableDefinition value)
        {
            // Retain the instruction so existing branches and exception boundaries remain valid.
            store.OpCode = OpCodes.Stloc;
            store.Operand = value;
        }

        private static bool HasStorePrefix(Instruction store)
            => store.Previous?.OpCode.OpCodeType == OpCodeType.Prefix;

        private static void EmitImmutableCopyUpdate(ILProcessor il, ref Instruction tail, FieldReference member,
            VariableDefinition value, VariableDefinition copy)
        {
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Stloc, copy));
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Ldloca, copy));
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Ldloc, value));
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Stfld, member));
            InsertImmutableInstruction(il, ref tail, il.Create(OpCodes.Ldloc, copy));
        }

        private static void InsertImmutableInstruction(ILProcessor il, ref Instruction tail, Instruction next)
        {
            il.InsertAfter(tail, next);
            tail = next;
        }

        private static VariableDefinition AddImmutableLocal(MethodDefinition method, TypeReference type)
        {
            var local = new VariableDefinition(type);
            method.Body.Variables.Add(local);
            return local;
        }

        private static bool IsDirectFieldAccess(Instruction instruction, FieldReference outer)
            => instruction.OpCode.Code is Code.Ldfld or Code.Stfld && instruction.Operand is FieldReference member &&
               member.DeclaringType.FullName == ClosedFieldType(outer).FullName;

        private static bool IsReadOnlyCall(Instruction instruction, int valuesAboveReceiver)
        {
            if (instruction.OpCode.Code is not (Code.Call or Code.Callvirt) ||
                instruction.Operand is not MethodReference called || !called.HasThis ||
                called.Parameters.Count != valuesAboveReceiver || called.ReturnType.IsByReference)
                return false;

            try
            {
                var definition = called.Resolve();
                return definition != null && (definition.CustomAttributes.Any(item => item.AttributeType.FullName == IsReadOnlyAttribute) ||
                    definition.DeclaringType.CustomAttributes.Any(item => item.AttributeType.FullName == IsReadOnlyAttribute));
            }
            catch (AssemblyResolutionException)
            {
                return false;
            }
        }

        private static bool IsImmutable(TypeReference type, Dictionary<TypeReference, bool> cache)
        {
            if (!type.IsValueType || type is GenericParameter)
                return false;
            type = type.GetElementType();
            if (cache.TryGetValue(type, out bool immutable))
                return immutable;

            try
            {
                immutable = type.Resolve()?.CustomAttributes.Any(item => item.AttributeType.FullName == ImmutableAttribute) == true;
            }
            catch (AssemblyResolutionException)
            {
                immutable = false;
            }

            cache.Add(type, immutable);
            return immutable;
        }

        private static TypeReference ClosedFieldType(FieldReference field)
            => field.DeclaringType is GenericInstanceType instance
                ? SubstituteImmutableTypeArguments(field.FieldType, instance)
                : field.FieldType;

        private static TypeReference SubstituteImmutableTypeArguments(TypeReference type, GenericInstanceType context)
        {
            if (type is GenericParameter { Type: GenericParameterType.Type } parameter)
                return context.GenericArguments[parameter.Position];
            if (type is ArrayType array)
                return new ArrayType(SubstituteImmutableTypeArguments(array.ElementType, context), array.Rank);
            if (type is GenericInstanceType generic)
            {
                var closed = new GenericInstanceType(generic.ElementType);
                foreach (var argument in generic.GenericArguments)
                    closed.GenericArguments.Add(SubstituteImmutableTypeArguments(argument, context));
                return closed;
            }
            return type;
        }

        private static bool TryFindAddressUse(MethodDefinition method, Instruction address, out Instruction use, out int useDepth)
        {
            // Follow the values above the managed address until one instruction consumes it.
            // Branches in the RHS are valid if they agree on the stack depth and converge at that use.
            use = null;
            useDepth = 0;
            var visited = new Dictionary<Instruction, int>();
            var pending = new Stack<(Instruction Instruction, int Depth)>();
            pending.Push((address.Next, 0));
            while (pending.Count > 0)
            {
                var (instruction, depth) = pending.Pop();
                if (instruction == null || instruction == address)
                    return false;
                if (visited.TryGetValue(instruction, out int seen))
                {
                    if (seen != depth)
                        return false;
                    continue;
                }

                visited.Add(instruction, depth);
                if (instruction.OpCode.FlowControl == FlowControl.Throw)
                    continue;
                if (!TryGetImmutableStackEffect(instruction, out int popped, out int pushed))
                    return false;
                if (popped > depth)
                {
                    if (use != null && use != instruction)
                        return false;
                    use = instruction;
                    useDepth = depth;
                    continue;
                }

                foreach (var next in ImmutableBranches(instruction))
                    pending.Push((next, depth - popped + pushed));
                if (ImmutableFallsThrough(instruction))
                    pending.Push((instruction.Next, depth - popped + pushed));
            }

            if (use == null)
                return false;

            // An outside edge could reach the same store with a different managed address.
            foreach (var instruction in method.Body.Instructions)
                if (instruction != address && !visited.ContainsKey(instruction) &&
                    (ImmutableBranches(instruction).Any(visited.ContainsKey) ||
                     ImmutableFallsThrough(instruction) && instruction.Next != null && visited.ContainsKey(instruction.Next)))
                    return false;

            return !method.Body.ExceptionHandlers.Any(handler => visited.ContainsKey(handler.HandlerStart) ||
                handler.FilterStart != null && visited.ContainsKey(handler.FilterStart));
        }

        private static IEnumerable<Instruction> ImmutableBranches(Instruction instruction)
        {
            if (instruction.OpCode.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch)
            {
                if (instruction.Operand is Instruction target)
                    yield return target;
                else if (instruction.Operand is Instruction[] targets)
                    foreach (var branch in targets)
                        yield return branch;
            }
        }

        private static bool ImmutableFallsThrough(Instruction instruction)
            => instruction.OpCode.FlowControl is not (FlowControl.Branch or FlowControl.Return or FlowControl.Throw);

        private static bool TryGetImmutableStackEffect(Instruction instruction, out int popped, out int pushed)
        {
            if (instruction.Operand is MethodReference called &&
                instruction.OpCode.Code is Code.Call or Code.Callvirt or Code.Newobj)
            {
                bool constructor = instruction.OpCode.Code == Code.Newobj;
                popped = called.Parameters.Count + (called.HasThis && !constructor ? 1 : 0);
                pushed = constructor || called.ReturnType.MetadataType != MetadataType.Void ? 1 : 0;
                return true;
            }

            popped = instruction.OpCode.StackBehaviourPop switch
            {
                StackBehaviour.Pop0 => 0,
                StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
                StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or
                    StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or
                    StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
                StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or
                    StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
                _ => -1
            };
            pushed = instruction.OpCode.StackBehaviourPush switch
            {
                StackBehaviour.Push0 => 0,
                StackBehaviour.Push1_push1 => 2,
                StackBehaviour.Varpush => -1,
                _ => 1
            };
            return popped >= 0 && pushed >= 0;
        }

        private static void ReportImmutable(List<DiagnosticMessage> diagnostics, MethodDefinition method,
            Instruction instruction, string message)
        {
            var location = method.DebugInformation.SequencePoints.LastOrDefault(point => !point.IsHidden && point.Offset <= instruction.Offset);
            Report(diagnostics, $"{message} Method: {method.FullName}", location);
        }
    }
}
