# Reactive for Unity

Reactive adds change tracking to ordinary C# fields in Unity. Mark a field with `[Reactive]`, then call `Watch` with an expression that reads it. Unity's IL post-processor instruments the reads and writes when it compiles your scripts.

## Install

Reactive targets Unity 6.0.

To install this source checkout, open **Window → Package Manager**, choose **Install package from disk**, and select this package's `package.json`. Package Manager resolves the Unity dependencies from the manifest.

Add a reference to `Reactive.Runtime` in any custom `.asmdef` that uses Reactive or accesses Reactive fields.

To install from OpenUPM, add this scoped registry under **Edit → Project Settings → Package Manager**.

| Setting | Value |
| --- | --- |
| Name | OpenUPM |
| URL | `https://package.openupm.com` |
| Scopes | `com.poi.reactive` |

In **Window → Package Manager**, choose **Install package by name** and enter `com.poi.reactive`.

To install from GitHub, choose **Install package from git URL** and enter `https://github.com/Maiden1969/Reactive.git#v0.12.0`.

## Watch an expression

Save this component as `PlayerStats.cs` and attach it to a GameObject. During Play mode, the component logs the total once and again each time the result changes.

```csharp
using Reactive.Runtime;
using UnityEngine;

public sealed class PlayerStats : MonoBehaviour
{
    [Reactive] public int hp = 100;
    [Reactive] public int attack = 10;

    private StopFunc stopWatching;

    private void OnEnable()
    {
        stopWatching = ReactiveAPI.Watch(
            () => hp + attack,
            (_, total) => Debug.Log($"Total: {total}"),
            runImmediately: true);
    }

    private void OnDisable()
    {
        stopWatching?.Stop();
        stopWatching = null;
    }

    public void TakeDamage(int damage)
    {
        hp -= damage;
    }
}
```

`Watch` returns a `StopFunc`. Call `Stop()` or `Dispose()` to cancel the subscription. Repeated calls have no effect.

Watch accepts `WatchGetter<T>` for selectors and `WatchHandler`, `WatchHandler<T>`, or `WatchHandler<T1, T2>` for callbacks. Watch uses `WatchHandler<T, T>` to pass the old and new values of a selector. Lambdas and matching method groups are converted to these types automatically. To raise an event that uses its own delegate type, pass a lambda from inside the class that declares the event:

```csharp
ReactiveAPI.Watch(() => rank, () =>
{
    if (rank == 1) OnBecomeFirst?.Invoke();
});
```

Watchers run synchronously. Reactive does not install a PlayerLoop hook.

As of 0.5.0, existing single-argument callbacks that need the new value after a write should use `(_, newValue) => ...`. To keep receiving the old value before a write, use `(oldValue, _) => ...`.

## Watch lifetimes

In woven MonoBehaviour instance methods, direct calls to Watch automatically stop on destruction of the calling component. This includes instance [Watch] registrations and works alongside [Until]. A callback may be a lambda. A registration made *inside* a lambda, local function, constructor, coroutine, async state machine, static method or plain class needs an explicit owner or Scope.

```csharp
private void OnEnable()
{
    ReactiveAPI.Watch(() => hp, RefreshHP, runImmediately: true)
        .Bind(this, BindStrategy.Disable);
}
```

Bind accepts a MonoBehaviour, GameObject, CancellationToken or Scope. Multiple bindings are additive. The first owner to end permanently stops the subscription. Destroy is the default. Disable stops before user OnDisable code and immediately if the target is already inactive. It requires an instrumented component and throws NotSupportedException if no hook is available. GameObjects share a hidden relay. Binding follows registration, so an initial callback can already have run.

```csharp
var scope = new Scope().Bind(this);
scope.Run(() =>
{
    ReactiveAPI.Watch(() => hp, RefreshHP);
    Scope.Current.OnDispose(ReleaseResources);
});
// Later, when this group is no longer needed
scope.Stop();
```

Run is synchronous. New scopes become children of the current scope. Explicit parent bindings cannot form cycles. Callbacks restore their creation scope, including for nested subscriptions. Additional bindings only control cancellation. Nested watchers live until stopped or their scope ends. They are not replaced on each callback.

StopFunc and Scope expose IsStopped and implement IDisposable. Stop and Dispose are idempotent. Scope stops watches, then children, then runs cleanup in reverse order, logging individual errors. Run on a stopped scope throws ObjectDisposedException. Register, bind and dispose on Unity's main thread. CancellationToken may be cancelled on a worker. It marks the group stopped immediately and schedules main-thread cleanup.

## Signals

Initialize each signal once. Use `Signal` for a notification and `Signal<T>` for a payload. Both classes work without IL weaving. The Inspector shows serialized signal labels in Vite blue (#41D1FF).

```csharp
[Reactive] public float hp = 100;
public Signal<(float rawDamage, float multiplier)> onDamage = new();
public Signal onDeath = new();

private StopFunc stop;

private void OnEnable()
{
    stop = ReactiveAPI.Watch(() =>
    {
        if (onDamage)
        {
            var damage = onDamage.Value;
            hp -= damage.rawDamage * damage.multiplier;
        }
        if (onDeath) PlayDeathAnimation();
    });
}

private void OnDisable() => stop?.Stop();
private void Hit() => onDamage.Emit(10f, 2f);
```

The initial Watch run collects dependencies. A signal is true only inside a watcher receiving that emission. Reading `.Value` outside the callback returns `default`. Use `TryGet(out var value)` to distinguish a missing notification from a payload of zero or null. Copy payloads before awaiting or scheduling work. Use ordinary reactive fields for persistent and computed state.

```csharp
var listener = ReactiveAPI.Watch(onDamage, damage => Debug.Log(damage.rawDamage));
onDamage.Emit(10f, 2f);
onDamage.Emit((10f, 2f));
onDeath.Emit();
listener.Stop();
```

Use a selector such as `ReactiveAPI.Watch(() => currentPlayer.onDamage, () => LogDamage(currentPlayer.onDamage.Value))` to follow a reactive receiver. In an automatic Watch, read each signal via its boolean conversion, `IsEmitting`, `Value` or `TryGet` to subscribe. Each synchronous emission is delivered, including repeated identical payloads. Signals have no before-change phase.

Watch selectors can return a signal directly or as a tuple element, for example `Watch(() => (onDamage, hp), Refresh)`. Each emission triggers the watcher even when hp is unchanged. Old and new values contain the signal reference, with no payload history. A callback-only Watch retains its previous dependencies during an emission so `if (onDamage || hp > 0)` continues to observe hp after the short circuit. Ordinary evaluations refresh dynamic dependencies as usual.

Signal payloads are passed by value. The Value property is read-only. Reference-type payloads still share the same object. Use a delegate with a ref parameter when callers need a result written back.

### Explicit storage for generated C#

Keep attributes in Unity gameplay code. Source exporters that cannot run the IL post-processor can generate explicit storage and rewrite reads and writes to use `.Value`.

```csharp
var hp = new ReactiveVar<int>(100);
var doubled = new ComputedVar<int>(() => hp.Value * 2);
var hit = new Signal();
var stop = ReactiveAPI.Watch(() => (doubled.Value, hit.IsEmitting), Refresh);
hp.Value -= 5;
hit.Emit();
stop.Stop();
```

Preserve serialized data when generating wrappers. Reactive collections and signals implement their behavior directly in C#. Field replacement with `[Reactive]`, computed fields and automatic method registration still require weaving or equivalent source generation.

## Reactive collections

```csharp
public ReactiveList<int> items = new();
public ReactiveDictionary<string, int> inventory = new();
public ReactiveHashSet<int> unlocked = new();

private void Start()
{
    ReactiveAPI.Watch(() => items, () =>
    {
        if (items.Added(out var index, out var item)) Debug.Log($"Added {item} at {index}");
        if (items.Changed(out var edit)) Debug.Log($"{edit.oldValue} -> {edit.newValue}");
        if (items.Cleared(out var old)) Debug.Log($"Cleared {old.Count} entries");
    });
    ReactiveAPI.Watch(items.removed, entry => Debug.Log(entry.index));
    ReactiveAPI.Watch(() => inventory.GetOrDefault("Gold"), (_, gold) => Debug.Log(gold));
    ReactiveAPI.Watch(() => unlocked.Contains(7), () => Debug.Log("Level 7 changed"));
    items.AddRange(new[] { 1, 2, 3 });
}
```

All three collections are serializable and use green Inspector labels. Use `[Reactive]` on a collection field when a selector should also follow field replacement. Replacing the field switches subscriptions without emitting structural signals. Direct subscriptions to a signal instance stay attached to that instance. To follow replacement use `ReactiveAPI.Watch(() => items.added, () => handler(items.added.Value))`.

| Collection | Read-only view | Signals |
| --- | --- | --- |
| ReactiveList | IReadOnlyReactiveList | added, removed, changed, cleared, moved, reordered |
| ReactiveDictionary | IReadOnlyReactiveDictionary | added, removed, changed, cleared |
| ReactiveHashSet | IReadOnlyReactiveHashSet | added, removed, cleared |

- The classes implement IList, IDictionary and ISet respectively. Construct them from existing data or call ToList, ToDictionary or ToHashSet to copy. These are shallow copies. Custom comparers apply at runtime and are not serialized.
- Read Count, a position, a member or a key to track that dependency. Standard indexers still throw on missing entries. Use TryGet or GetOrDefault for missing positions or keys. Whole selectors observe structural changes. Use operation payloads for old values because both selector results can reference the same collection.
- Read operations inside an automatic Watch with `if (items.Added(out var data))` or `if (items.Added(out var index, out var value))`. The shortcut names correspond to the signal names in PascalCase. ReadOnlySignal exposes the current notification without an Emit method. Mutating an object's own fields does not replace a collection entry.
- Each successful operation notifies a watcher once, even when it tracks multiple affected dependencies. Bulk insertion, removal and set algebra deliver individual operations synchronously. An equal assignment, an unsuccessful removal or a duplicate set insertion emits nothing. Clear reports one shallow snapshot. Move reports both positions and the item. Sort and Reverse report the previous order when the order changes.
- Inspector edits are inferred from snapshots. Duplicate values and multi-step edits can yield several equivalent operation sequences. A set member replacement emits removal then addition. An empty result is interpreted as Clear. Observers see these edits after Unity applies the changes.

### Polymorphic managed references

Use a reference collection for serializable managed objects when derived fields or shared identities must survive a Unity save. Apply `[SerializeField]` to the collection. The built-in type picker acts on its elements without third-party attributes.

```csharp
[Serializable] public abstract class Buff { public int strength; }
[Serializable] public sealed class IceBuff : Buff { public float duration; }

[SerializeField] private ReactiveReferenceList<Buff> buffs = new();
[SerializeField] private ReactiveReferenceDictionary<string, Buff> byName = new();
[SerializeField] private ReactiveReferenceHashSet<Buff> active = new();
```

The dictionary keeps ordinary key serialization. Only its values are managed references. The Inspector offers compatible non-generic serializable classes with a parameterless constructor, including concrete implementations of closed generic bases. Choose None to clear an element. Use ordinary collections for value types and UnityEngine.Object references. Managed reference sharing is limited to one Unity serialization host.

On binding, initialize existing elements explicitly. Watch registration does not emit added for restored items. Handle null slots and changed notifications when replacing a subtype. Back up existing assets before changing field types. A null outer collection or data saved in another layout requires manual migration.

## Upgrading from 0.9

This release breaks source and asset compatibility. Back up assets before changing field types. No automatic data migration is included.

- Replace SerializedDictionary and SerializedHashSet with the new collections. Native collections only support reactive field replacement. Replace WatchList, WatchDictionary and WatchSet with Watch.
- Remove the batched parameter and Batched attribute. Check positional boolean arguments carefully. Use named runImmediately and beforeChange arguments. The one-argument selector callback receives the previous result. To use the current collection after replacement use `(_, current) => ...`.
- Collection edits and signals only notify after a change. A beforeChange watcher can still observe replacement of a reactive field.

## Observe a change before it is applied

```csharp
var stop = ReactiveAPI.Watch(
    () => hp,
    (previous, next) => Debug.Log($"HP will change from {previous} to {next}"),
    beforeChange: true);
```

The callback runs synchronously before the C# write. Reading a reactive field from the callback returns its current value. A single-argument callback receives the upcoming result with `beforeChange: true` and the previous result with `beforeChange: false`. Use the two-argument callback to receive `(oldValue, newValue)` in either mode. With `runImmediately: true`, the initial callback receives the current value. Use a side-effect-free selector. The library evaluates it against the live state and against the pending write, then compares the results. This also tracks conditional dependencies for subsequent writes.

The callback-only `Watch` overload runs once on registration to discover its dependencies. With `beforeChange: true`, subsequent calls discover dependencies from the state before each write. Use a selector overload when dependencies can change with the incoming value. For method annotations, set `[Watch(BeforeChange = true)]`.

Use Watch on Unity's main thread. Before-change callbacks may record or inspect state. A reactive write from such a callback throws, and an exception from the callback prevents the pending write. Inspector edits, deserialization, reflection, or code that bypasses IL weaving cannot deliver pre-write notifications. Ordinary Inspector watches continue to report supported changes after they occur.

## License

[MIT](LICENSE.md)
