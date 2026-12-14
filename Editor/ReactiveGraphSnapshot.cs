using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Reactive.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Reactive.Editor
{
    internal sealed class ReactiveGraphSnapshot
    {
        internal enum Kind { Field, Computed, Effect }

        internal sealed class Node
        {
            internal readonly string Key;
            internal readonly Kind Kind;
            internal readonly string Title;
            internal readonly string Caption;
            internal readonly Object Context;
            internal readonly bool InScene;

            internal Node(string key, Kind kind, string title, string caption, Object context, bool inScene)
            {
                Key = key;
                Kind = kind;
                Title = title;
                Caption = caption;
                Context = context;
                InScene = inScene;
            }
        }

        internal readonly struct Link
        {
            internal readonly Node Source;
            internal readonly Node Target;

            internal Link(Node source, Node target)
            {
                Source = source;
                Target = target;
            }
        }

        internal readonly Node[] Nodes;
        internal readonly Link[] Links;

        private ReactiveGraphSnapshot(Node[] nodes, Link[] links)
        {
            Nodes = nodes;
            Links = links;
        }

        internal static ReactiveGraphSnapshot Capture(Scene scene) => new Builder(scene).Build();

        private sealed class Builder
        {
            private sealed class Identity
            {
                internal readonly int Id = ++nextId;
            }

            private static readonly ConditionalWeakTable<object, Identity> identities = new();
            private static readonly Dictionary<Type, FieldInfo[]> fieldsByType = new();
            private static int nextId;

            private readonly Scene scene;
            private readonly Dictionary<int, (Object Context, string Path)> owners = new();
            private readonly Dictionary<string, Node> nodes = new();
            private readonly Dictionary<ReactiveDependency, Node> sources = new();
            private readonly Dictionary<Effect, Node> targets = new();
            private readonly List<Link> links = new();

            internal Builder(Scene scene) => this.scene = scene;

            internal ReactiveGraphSnapshot Build()
            {
                if (scene.IsValid() && scene.isLoaded)
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                            if (component)
                                Visit(component, component, "");

                foreach (var (owner, dependencies) in ReactiveFields.TrackedFields)
                    if (IsAlive(owner))
                        foreach (var (key, dependency) in dependencies)
                            sources.Add(dependency, ResolveField(owner, key, Kind.Field));

                foreach (var (owner, entries) in ReactiveFields.ComputedEntries)
                    if (IsAlive(owner))
                        foreach (var (key, entry) in entries)
                            if (entry is IComputedGraphEntry computed)
                            {
                                var node = ResolveField(owner, key, Kind.Computed);
                                sources.Add(computed.Dependency, node);
                                targets.Add(computed.Invalidator, node);
                            }

                foreach (var (effect, callback) in ReactiveGraphDebug.Watches)
                {
                    var context = FindCallbackOwner(callback.Target);
                    var mode = effect.BeforeChange ? "写入前" : effect.IsBatched ? "延迟批处理" : "同步";
                    string type = callback.Method.DeclaringType?.Name ?? "Watch";
                    string method = CallbackName(callback.Method.Name);
                    var caption = context ? $"{ContextName(context)} · {mode}" : $"{type} · {mode}";
                    var node = new Node($"watch/{Id(effect)}", Kind.Effect, method, caption, context, context);
                    targets.Add(effect, node);
                    nodes.Add(node.Key, node);
                }

                foreach (var (dependency, source) in sources)
                    foreach (var effect in dependency.DebugSubscribers())
                        if (targets.TryGetValue(effect, out var target))
                            links.Add(new Link(source, target));

                // Include every dependency of connected watches, even if some come from outside the scene.
                var bySource = links.ToLookup(link => link.Source);
                var byTarget = links.ToLookup(link => link.Target);
                var visible = new HashSet<Node>(nodes.Values.Where(node => node.InScene));
                var queue = new Queue<Node>(visible);
                while (queue.Count > 0)
                {
                    var node = queue.Dequeue();
                    foreach (var link in bySource[node])
                        if (visible.Add(link.Target))
                            queue.Enqueue(link.Target);
                    foreach (var link in byTarget[node])
                        if (visible.Add(link.Source))
                            queue.Enqueue(link.Source);
                }

                return new ReactiveGraphSnapshot(visible.OrderBy(node => node.Caption).ThenBy(node => node.Title)
                    .ThenBy(node => node.Key).ToArray(),
                    links.Where(link => visible.Contains(link.Source)).ToArray());
            }

            private void Visit(object owner, Object context, string path)
            {
                if (!IsAlive(owner) || !CanVisit(owner.GetType()) || owners.ContainsKey(Id(owner)))
                    return;

                if (owner is MonoBehaviour component)
                {
                    if (component.gameObject.scene != scene)
                        return;
                    (context, path) = (component, "");
                }
                else if (owner is ScriptableObject asset)
                {
                    (context, path) = (asset, "");
                }

                owners.Add(Id(owner), (context, path));

                if (owner is IList list)
                {
                    for (int index = 0; index < list.Count; index++)
                        Visit(list[index], context, $"{path}[{index}]");
                    return;
                }

                foreach (var field in InspectableFields(owner.GetType()))
                {
                    var title = Join(path, field.Name);
                    if (field.IsDefined(typeof(ReactiveAttribute), false) ||
                        typeof(SignalBase).IsAssignableFrom(field.FieldType) ||
                        field.IsDefined(typeof(ComputedAttribute), false))
                    {
                        var keyOwner = field.IsStatic ? field.DeclaringType : owner;
                        Kind kind = field.IsDefined(typeof(ComputedAttribute), false) ? Kind.Computed : Kind.Field;
                        var key = $"{Id(keyOwner)}/{FieldKey(field)}";
                        var caption = field.IsStatic ? $"{field.DeclaringType.Name} · 静态" : ContextName(context);
                        nodes.TryAdd(key, new Node(key, kind, field.IsStatic ? field.Name : title, caption, context, true));
                        if (typeof(SignalBase).IsAssignableFrom(field.FieldType) && field.GetValue(owner) is SignalBase signal)
                        {
                            sources.TryAdd(signal.Dependency, nodes[key]);
                            continue;
                        }
                    }

                    if (!field.IsStatic && CanVisit(field.FieldType))
                        Visit(field.GetValue(owner), context, title);
                }
            }

            private Node ResolveField(object owner, string fieldKey, Kind kind)
            {
                var key = $"{Id(owner)}/{fieldKey}";
                if (nodes.TryGetValue(key, out var node))
                    return node;

                var name = fieldKey.Substring(fieldKey.LastIndexOf("::", StringComparison.Ordinal) + 2);
                bool local = owners.TryGetValue(Id(owner), out var info);
                var context = local ? info.Context : owner as Object;
                var caption = context ? ContextName(context) : (owner as Type ?? owner.GetType()).Name;
                node = new Node(key, kind, local ? Join(info.Path, name) : name, caption, context, local);
                nodes.Add(key, node);
                return node;
            }

            private Object FindCallbackOwner(object target)
            {
                if (target == null)
                    return null;
                if (owners.TryGetValue(Id(target), out var owner))
                    return owner.Context;

                if (target.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false))
                    foreach (var field in target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        var capture = field.GetValue(target);
                        if (capture != null && owners.TryGetValue(Id(capture), out owner))
                            return owner.Context;
                    }

                return null;
            }

            private static string CallbackName(string name)
            {
                int end = name.IndexOf('>');
                return name.StartsWith("<", StringComparison.Ordinal) && end > 1
                    ? $"{name.Substring(1, end - 1)} · λ"
                    : name;
            }

            private static int Id(object owner) => identities.GetValue(owner, _ => new Identity()).Id;
            private static bool IsAlive(object owner) => owner != null && (owner is not Object obj || obj);
            private static string Join(string path, string member) => path.Length == 0 ? member : $"{path}.{member}";

            private static string ContextName(Object context)
            {
                if (context is not Component component)
                    return context.name;
                string path = component.name;
                for (var parent = component.transform.parent; parent; parent = parent.parent)
                    path = $"{parent.name}/{path}";
                return $"{path} · {component.GetType().Name}";
            }

            private static string FieldKey(FieldInfo field)
            {
                var type = field.DeclaringType;
                if (type.IsConstructedGenericType)
                    type = type.GetGenericTypeDefinition();
                return $"{type.Assembly.GetName().Name}:{type.FullName.Replace('+', '/')}::{field.Name}";
            }

            private static bool CanVisit(Type type)
            {
                if (type.IsArray)
                    return type.GetArrayRank() == 1 && CanVisit(type.GetElementType());
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                    return CanVisit(type.GetGenericArguments()[0]);

                if (type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsByRef ||
                    type == typeof(string) || typeof(Delegate).IsAssignableFrom(type))
                    return false;

                if (typeof(Object).IsAssignableFrom(type))
                    return typeof(MonoBehaviour).IsAssignableFrom(type) || typeof(ScriptableObject).IsAssignableFrom(type);

                var assembly = type.Assembly.GetName().Name;
                return type == typeof(object) || type.IsInterface ||
                       (type.Assembly != typeof(object).Assembly &&
                        !assembly.StartsWith("System", StringComparison.Ordinal) &&
                        !assembly.StartsWith("UnityEngine", StringComparison.Ordinal) &&
                        !assembly.StartsWith("UnityEditor", StringComparison.Ordinal));
            }

            private static FieldInfo[] InspectableFields(Type type)
            {
                if (fieldsByType.TryGetValue(type, out var cached))
                    return cached;

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var fields = new List<FieldInfo>();
                for (var current = type; current != null && current != typeof(MonoBehaviour) &&
                     current != typeof(ScriptableObject) && current != typeof(object); current = current.BaseType)
                    fields.AddRange(current.GetFields(flags));
                cached = fields.ToArray();
                fieldsByType.Add(type, cached);
                return cached;
            }
        }
    }
}
