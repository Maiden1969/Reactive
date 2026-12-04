using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Unity.Reactive.CodeGen
{
    public sealed partial class ReactiveILProcessor
    {
        private static bool RewriteListCalls(MethodDefinition method, Dictionary<string, MethodDefinition> helpers)
        {
            bool changed = false;
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode.Code is not (Code.Callvirt or Code.Call) ||
                    instruction.Previous?.OpCode.Code == Code.Constrained ||
                    instruction.Operand is not MethodReference call || !call.HasThis ||
                    call.DeclaringType is not GenericInstanceType collection ||
                    collection.Namespace != "System.Collections.Generic")
                    continue;

                string prefix = collection.ElementType.Name switch
                {
                    "List`1" => "List",
                    "IList`1" => "IList",
                    "ICollection`1" => "ICollection",
                    "IEnumerable`1" => "IEnumerable",
                    _ => null
                };
                if (prefix == null) continue;
                string operation = call.Name switch
                {
                    "get_Count" => "Count",
                    "get_Item" => "Item",
                    "set_Item" => "SetItem",
                    "GetEnumerator" => "Enumerate",
                    _ => call.Name
                };
                if (!helpers.TryGetValue(prefix + operation, out var helper)) continue;

                var wrapper = new GenericInstanceMethod(method.Module.ImportReference(helper));
                wrapper.GenericArguments.Add(collection.GenericArguments[0]);
                instruction.OpCode = OpCodes.Call;
                instruction.Operand = wrapper;
                changed = true;
            }
            return changed;
        }
    }
}
