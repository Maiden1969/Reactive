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
        private const string WatchAttribute = "Reactive.Runtime.WatchAttribute";
        private const string FromAttribute = "Reactive.Runtime.FromAttribute";
        private const string UntilAttribute = "Reactive.Runtime.UntilAttribute";
        private const string BatchedAttribute = "Reactive.Runtime.BatchedAttribute";

        private sealed class WatchRegistration
        {
            public readonly MethodDefinition Callback;
            public readonly bool IsBatched;
            public readonly bool BeforeChange;
            public readonly MethodDefinition StopTarget;
            public FieldDefinition Subscription;

            public WatchRegistration(MethodDefinition callback, bool batched, bool beforeChange, MethodDefinition stopTarget)
            {
                Callback = callback;
                IsBatched = batched;
                BeforeChange = beforeChange;
                StopTarget = stopTarget;
            }
        }

        private static bool WeaveWatches(TypeDefinition type, List<DiagnosticMessage> diagnostics)
        {
            var registrations = new Dictionary<MethodDefinition, List<WatchRegistration>>();
            foreach (var effect in type.Methods)
            {
                var watch = effect.CustomAttributes.FirstOrDefault(item => item.AttributeType.FullName == WatchAttribute);
                if (watch == null)
                    continue;

                if (effect.IsConstructor || effect.HasParameters || effect.HasGenericParameters ||
                    effect.CallingConvention == MethodCallingConvention.VarArg || effect.ReturnType.MetadataType != MetadataType.Void ||
                    IsStateMachine(effect) || (!effect.IsStatic && type.IsValueType))
                {
                    ReportWatch(diagnostics, effect, "[Watch] requires a synchronous, non-generic void method with no parameters. Instance callbacks require a class.");
                    continue;
                }

                var from = effect.CustomAttributes.FirstOrDefault(item => item.AttributeType.FullName == FromAttribute);
                if (from == null)
                {
                    ReportWatch(diagnostics, effect, "[Watch] requires [From(nameof(startMethod))].");
                    continue;
                }

                string functionName = from.ConstructorArguments[0].Value as string;
                var target = ResolveWatchTarget(type, functionName, "start", effect, diagnostics);
                if (target == null)
                    continue;

                if (target.IsStatic && !effect.IsStatic)
                {
                    ReportWatch(diagnostics, effect, $"[Watch] static target '{functionName}' requires a static callback.");
                    continue;
                }

                var until = effect.CustomAttributes.FirstOrDefault(item => item.AttributeType.FullName == UntilAttribute);
                MethodDefinition stopTarget = null;
                if (until != null)
                {
                    string stopName = until.ConstructorArguments[0].Value as string;
                    stopTarget = ResolveWatchTarget(type, stopName, "stop", effect, diagnostics);
                    if (stopTarget == null)
                        continue;

                    if (stopTarget.IsStatic != target.IsStatic || (!target.IsStatic && type.IsValueType))
                    {
                        ReportWatch(diagnostics, effect, "[Watch] start and stop methods must both be static or both be instance methods on a class.");
                        continue;
                    }
                }

                bool batched = effect.CustomAttributes.Any(item => item.AttributeType.FullName == BatchedAttribute);
                bool beforeChange = watch.Properties.Any(property => property.Name == "BeforeChange" && property.Argument.Value is true);
                if (batched && beforeChange)
                {
                    ReportWatch(diagnostics, effect, "[Watch(BeforeChange = true)] cannot be combined with [Batched].");
                    continue;
                }

                if (!registrations.TryGetValue(target, out var effects))
                {
                    effects = new List<WatchRegistration>();
                    registrations.Add(target, effects);
                }
                effects.Add(new WatchRegistration(effect, batched, beforeChange, stopTarget));
            }

            bool changed = false;
            var stops = new Dictionary<MethodDefinition, List<FieldDefinition>>();
            foreach (var (target, effects) in registrations)
            {
                var visited = new HashSet<MethodDefinition>();
                if (effects.Any(effect => Reaches(effect.Callback, target, registrations, visited)))
                {
                    ReportWatch(diagnostics, target, "[Watch] registrations form a cycle. Watch invokes its callback during registration.");
                    continue;
                }

                if (!AddWatchEpilogue(target, effects, diagnostics))
                    continue;

                changed = true;
                foreach (var effect in effects.Where(effect => effect.Subscription != null))
                {
                    if (!stops.TryGetValue(effect.StopTarget, out var subscriptions))
                    {
                        subscriptions = new List<FieldDefinition>();
                        stops.Add(effect.StopTarget, subscriptions);
                    }
                    subscriptions.Add(effect.Subscription);
                }
            }
            foreach (var (target, subscriptions) in stops)
                AddWatchPrologue(target, subscriptions);
            return changed;
        }

        private static MethodDefinition ResolveWatchTarget(TypeDefinition type, string name, string role,
            MethodDefinition effect, List<DiagnosticMessage> diagnostics)
        {
            var matches = type.Methods.Where(method => method.Name == name).ToArray();
            if (matches.Length == 1 && matches[0].HasBody && !matches[0].IsConstructor && !IsStateMachine(matches[0]))
                return matches[0];

            ReportWatch(diagnostics, effect, $"[Watch] {role} target '{name}' must name a unique synchronous method with a body declared on {type.FullName}.");
            return null;
        }

        private static bool Reaches(MethodDefinition method, MethodDefinition target,
            Dictionary<MethodDefinition, List<WatchRegistration>> registrations, HashSet<MethodDefinition> visited) =>
            method == target || (visited.Add(method) && registrations.TryGetValue(method, out var effects) &&
                effects.Any(effect => Reaches(effect.Callback, target, registrations, visited)));

        private static bool IsStateMachine(MethodDefinition method) => method.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName is "System.Runtime.CompilerServices.AsyncStateMachineAttribute" or
                "System.Runtime.CompilerServices.IteratorStateMachineAttribute" or
                "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute");

        private static bool AddWatchEpilogue(MethodDefinition target, List<WatchRegistration> effects,
            List<DiagnosticMessage> diagnostics)
        {
            var body = target.Body;
            var returns = body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ret).ToArray();
            if (returns.Length == 0)
                return false;

            string helperName = "__ReactiveWatchAfter_" + target.Name;
            var type = target.DeclaringType;
            var existing = type.Methods.FirstOrDefault(method => method.Name == helperName);
            if (existing != null)
            {
                if (!existing.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == CompilerGenerated))
                    ReportWatch(diagnostics, target, $"[Watch] cannot generate '{helperName}' because the name is in use.");
                return false;
            }

            foreach (var registration in effects.Where(registration => registration.StopTarget != null))
            {
                string name = WatchSubscriptionName(registration.Callback);
                if (type.Fields.Any(field => field.Name == name))
                {
                    ReportWatch(diagnostics, registration.Callback, $"[Watch] cannot generate '{name}' because the name is in use.");
                    return false;
                }
            }

            var module = target.Module;
            var attributes = MethodAttributes.Private | MethodAttributes.HideBySig;
            if (target.IsStatic)
                attributes |= MethodAttributes.Static;
            var helper = new MethodDefinition(helperName, attributes, module.TypeSystem.Void);
            type.Methods.Add(helper);
            MarkGenerated(helper);
            EmitWatchRegistrations(helper, effects);

            body.SimplifyMacros();
            var il = body.GetILProcessor();
            var epilogue = il.Create(OpCodes.Nop);
            foreach (var handler in body.ExceptionHandlers)
            {
                handler.TryEnd ??= epilogue;
                handler.HandlerEnd ??= epilogue;
            }
            il.Append(epilogue);
            if (!target.IsStatic)
                il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, ParameterlessMethodReference(helper));
            il.Emit(OpCodes.Ret);

            // Keep the original instruction objects for existing jumps and debug information.
            // For non-void methods the return value stays below the helper call on the stack.
            foreach (var instruction in returns)
            {
                instruction.OpCode = OpCodes.Br;
                instruction.Operand = epilogue;
            }
            body.OptimizeMacros();
            return true;
        }

        private static void AddWatchPrologue(MethodDefinition target, List<FieldDefinition> subscriptions)
        {
            var stop = ImportWatchLifetimeMethod(target.Module, "Stop");
            var body = target.Body;
            body.SimplifyMacros();
            var il = body.GetILProcessor();
            var entry = body.Instructions[0];
            // Branches and exception handlers that reference the original entry stay in the method body.
            foreach (var subscription in subscriptions)
            {
                if (!subscription.IsStatic)
                    il.InsertBefore(entry, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(entry, il.Create(subscription.IsStatic ? OpCodes.Ldsflda : OpCodes.Ldflda,
                    FieldOnDeclaringType(subscription)));
                il.InsertBefore(entry, il.Create(OpCodes.Call, stop));
            }
            body.OptimizeMacros();
        }

        private static void EmitWatchRegistrations(MethodDefinition helper, List<WatchRegistration> effects)
        {
            var module = helper.Module;
            var api = GetRuntimeType(module, "Reactive.Runtime.ReactiveAPI");
            const string handlerType = "Reactive.Runtime.WatchHandler";
            var watch = module.ImportReference(api.Methods.Single(method =>
                method.Name == "Watch" && method.IsStatic && !method.HasGenericParameters &&
                method.ReturnType.FullName == "Reactive.Runtime.StopFunc" && method.Parameters.Count == 3 &&
                method.Parameters[0].ParameterType.FullName == handlerType &&
                method.Parameters[1].ParameterType.MetadataType == MetadataType.Boolean &&
                method.Parameters[2].ParameterType.MetadataType == MetadataType.Boolean));
            var handlerConstructor = new MethodReference(".ctor", module.TypeSystem.Void, watch.Parameters[0].ParameterType)
            {
                HasThis = true
            };
            handlerConstructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
            handlerConstructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));

            var il = helper.Body.GetILProcessor();
            foreach (var registration in effects)
            {
                bool bound = registration.StopTarget != null;
                if (bound)
                {
                    var attributes = FieldAttributes.Private | FieldAttributes.NotSerialized;
                    if (helper.IsStatic)
                        attributes |= FieldAttributes.Static;
                    var subscription = new FieldDefinition(WatchSubscriptionName(registration.Callback), attributes, watch.ReturnType);
                    helper.DeclaringType.Fields.Add(subscription);
                    registration.Subscription = subscription;

                    if (!helper.IsStatic)
                        il.Emit(OpCodes.Ldarg_0);
                    il.Emit(helper.IsStatic ? OpCodes.Ldsflda : OpCodes.Ldflda, FieldOnDeclaringType(subscription));
                }
                EmitBoundMethodPointer(il, registration.Callback);
                il.Emit(OpCodes.Newobj, handlerConstructor);
                il.Emit(registration.IsBatched ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                il.Emit(registration.BeforeChange ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Call, bound ? ImportWatchLifetimeMethod(module, "Start") : watch);
                if (!bound)
                    il.Emit(OpCodes.Pop);
            }
            il.Emit(OpCodes.Ret);
        }

        private static string WatchSubscriptionName(MethodDefinition callback) => "__ReactiveWatchStop_" + callback.Name;

        private static MethodReference ImportWatchLifetimeMethod(ModuleDefinition module, string name)
        {
            var lifetime = GetRuntimeType(module, "Reactive.Runtime.ReactiveWatchLifetime");
            return module.ImportReference(lifetime.Methods.Single(method => method.Name == name));
        }

        private static void EmitBoundMethodPointer(ILProcessor il, MethodDefinition method)
        {
            var reference = ParameterlessMethodReference(method);
            il.Emit(method.IsStatic ? OpCodes.Ldnull : OpCodes.Ldarg_0);
            if (method.IsVirtual && !method.IsFinal)
            {
                il.Emit(OpCodes.Dup);
                il.Emit(OpCodes.Ldvirtftn, reference);
            }
            else
            {
                il.Emit(OpCodes.Ldftn, reference);
            }
        }

        private static MethodReference ParameterlessMethodReference(MethodDefinition method) => method.DeclaringType.HasGenericParameters
            ? new MethodReference(method.Name, method.ReturnType, TypeInOwnGenericContext(method.DeclaringType))
                { HasThis = method.HasThis }
            : method;

        private static void ReportWatch(List<DiagnosticMessage> diagnostics, MethodDefinition method, string message) =>
            Report(diagnostics, $"{message} Method: {method.FullName}",
                method.DebugInformation.SequencePoints.FirstOrDefault(point => !point.IsHidden));
    }
}
