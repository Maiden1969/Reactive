using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private static bool RewriteCollectionCalls(MethodDefinition method, Dictionary<string, MethodDefinition> helpers)
        {
            bool changed = false;
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode.Code is not (Code.Callvirt or Code.Call) ||
                    instruction.Previous?.OpCode.Code == Code.Constrained ||
                    instruction.Operand is not MethodReference call || !call.HasThis ||
                    call.DeclaringType is not GenericInstanceType collection ||
                    (collection.Namespace != "System.Collections.Generic" &&
                     collection.ElementType.FullName is not ("Reactive.Runtime.SerializedHashSet`1" or
                         "Reactive.Runtime.SerializedDictionary`2")))
                    continue;

                string operation = call.Name switch
                {
                    "get_Count" => "Count",
                    "get_Item" => "Item",
                    "set_Item" => "SetItem",
                    "get_Keys" => "Keys",
                    "get_Values" => "Values",
                    "GetEnumerator" => "Enumerate",
                    _ => call.Name
                };
                string collectionName = collection.ElementType.FullName switch
                {
                    "Reactive.Runtime.SerializedHashSet`1" => "HashSet`1",
                    "Reactive.Runtime.SerializedDictionary`2" => "Dictionary`2",
                    _ => collection.ElementType.Name
                };
                if (collectionName == "Dictionary`2" && operation == "Remove" && call.Parameters.Count == 2)
                    operation = "RemoveValue";

                string prefix = collectionName switch
                {
                    "List`1" => "List",
                    "IList`1" => "IList",
                    "ICollection`1" => "ICollection",
                    "IEnumerable`1" => "IEnumerable",
                    "HashSet`1" => "HashSet",
                    "ISet`1" => "ISet",
                    "Dictionary`2" => "Dictionary",
                    "IDictionary`2" => "IDictionary",
                    _ => null
                };
                if (prefix == null || !helpers.TryGetValue(prefix + operation, out var helper) ||
                    helper.Parameters.Count != call.Parameters.Count + 1 ||
                    helper.GenericParameters.Count != collection.GenericArguments.Count)
                    continue;

                var wrapper = new GenericInstanceMethod(method.Module.ImportReference(helper));
                foreach (var argument in collection.GenericArguments)
                    wrapper.GenericArguments.Add(argument);
                instruction.OpCode = OpCodes.Call;
                instruction.Operand = wrapper;
                changed = true;
            }
            return changed;
        }
    }
}
