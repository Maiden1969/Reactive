# Reactive for Unity

Reactive adds change tracking to ordinary C# fields in Unity. Mark a field with `[Reactive]`, then call `Watch` with an expression that reads it. Unity's IL post-processor instruments the reads and writes when it compiles your scripts.

## Install

Reactive targets Unity 6.0. In Play mode, batched watchers flush at the end of the Unity PlayerLoop's `PostLateUpdate` phase. In Edit mode, they flush during the editor update.

To install this source checkout, open **Window → Package Manager**, choose **Install package from disk**, and select this package's `package.json`. Package Manager resolves the Unity dependencies from the manifest.

Add a reference to `Reactive.Runtime` in any custom `.asmdef` that uses Reactive or accesses Reactive fields.

To install from OpenUPM, add this scoped registry under **Edit → Project Settings → Package Manager**.

| Setting | Value |
| --- | --- |
| Name | OpenUPM |
| URL | `https://package.openupm.com` |
| Scopes | `com.poi.reactive` |

In **Window → Package Manager**, choose **Install package by name** and enter `com.poi.reactive`.

To install from GitHub, choose **Install package from git URL** and enter `https://github.com/Maiden1969/Reactive.git#v0.9.0`.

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

`Watch` and `WatchList` return a `StopFunc`. Call `Stop()`, `Call()`, or `Kill()` to cancel the subscription. Repeated calls have no effect.

Watch accepts `WatchGetter<T>` for selectors and `WatchHandler`, `WatchHandler<T>`, or `WatchHandler<T1, T2>` for callbacks. Watch uses `WatchHandler<T, T>` to pass the old and new values of a selector. Lambdas and matching method groups are converted to these types automatically. To raise an event that uses its own delegate type, pass a lambda from inside the class that declares the event:

```csharp
ReactiveAPI.Watch(() => rank, () =>
{
    if (rank == 1) OnBecomeFirst?.Invoke();
});
```

Use **Tools → Reactive → Dependency Graph** in the Unity Editor to inspect active subscriptions.

By default, watchers run synchronously after each change. Pass `batched: true` to coalesce changes until the next flush. For method annotations, add `[Batched]` to opt in. Migrate `isDeferred: true` and `[Deferred]` to `batched: true` and `[Batched]`, and remove `[Immediate]`. Add batching explicitly to existing calls that relied on the former default.

As of 0.5.0, existing single-argument callbacks that need the new value after a write should use `(_, newValue) => ...`. To keep receiving the old value before a write, use `(oldValue, _) => ...`.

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
ReactiveAPI.Emit(onDamage, 10f, 2f);
onDamage.Emit((10f, 2f));
onDeath.Emit();
listener.Stop();
```

Use a selector such as `ReactiveAPI.WatchSignal(() => currentPlayer.onDamage, LogDamage)` to follow a reactive receiver. In an automatic Watch, read each signal via its boolean conversion, `IsEmitting`, `Value` or `TryGet` to subscribe. Each synchronous emission is delivered, including repeated identical payloads. A batched Watch runs once per flush with the latest payload for each emitted signal. Signals have no before-change phase.

Watch selectors can return a signal directly or as a tuple element, for example `Watch(() => (onDamage, hp), Refresh)`. Each emission triggers the watcher even when hp is unchanged. Old and new values contain the signal reference, with no payload history. A callback-only Watch retains its previous dependencies during an emission so `if (onDamage || hp > 0)` continues to observe hp after the short circuit. Ordinary evaluations refresh dynamic dependencies as usual.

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

Preserve serialized data when generating wrappers. Collection operations still require the corresponding `ReactiveLists` and `ReactiveKeyedCollections` registration and operation helpers. The wrappers alone do not rewrite collection calls or automatic Watch lifetimes.

## Watch sets and dictionaries

Mark a `HashSet<T>`, `ISet<T>`, `Dictionary<TKey, TValue>`, or `IDictionary<TKey, TValue>` field with `[Reactive]`. The interface fields support standard `HashSet<T>` and `Dictionary<TKey, TValue>` instances and Reactive's serialized variants. The collection's comparer determines which members or keys share a dependency.

```csharp
[Reactive] private ISet<string> tags = new HashSet<string>();
[Reactive] private IDictionary<string, int> scores = new Dictionary<string, int>();

void StartWatching()
{
    ReactiveAPI.Watch(() => tags.Contains("VIP"), RefreshBadge);
    ReactiveAPI.Watch(
        () => scores.TryGetValue("Alice", out int score) ? (int?)score : null,
        RefreshAliceScore);
}
```

`Contains` on a set and `ContainsKey` on a dictionary track membership. A dictionary indexer or `TryGetValue` tracks the value at one key. Use `TryGetValue` when the key may be absent. Count and enumeration also track changes. Evaluating a dictionary's `Keys` or `Values` inside the watch tracks the key set or dictionary contents, respectively.

To watch the entire collection, use `WatchSet` or `WatchDictionary`:

```csharp
var stopTags = ReactiveAPI.WatchSet(() => tags, current => RenderTags(current));
var stopScores = ReactiveAPI.WatchDictionary(() => scores, RefreshLeaderboard, batched: true);
```

These methods accept a parameterless callback or a callback that receives the current collection. Like `WatchList`, they track both field replacement and in-place changes, return a `StopFunc`, and accept `batched` and `runImmediately`. Set and dictionary edits notify after the write. A write must go through a supported call in a woven assembly.

### Serialize sets and dictionaries in Unity

Use the collection types from `Reactive.Runtime` when you want Unity to save the contents of a field:

```csharp
[SerializeField, Reactive] private SerializedDictionary<string, int> scores = new();
[SerializeField, Reactive] private SerializedHashSet<string> tags = new();
```

In the Inspector, edit **Entries** on a dictionary or **Items** on a set. A dictionary row stores its key and value together. When Unity loads the data, the first row for each key supplies the value and null keys are skipped. A set retains one member per equality group. Keys, values, and members must be supported by Unity's serializer. A comparer passed in code applies to that instance and is outside the serialized data.

The types inherit the standard collection APIs and work with `Watch`, `WatchDictionary`, and `WatchSet`. Inspector edits to observed fields notify after Unity restores the contents. A dictionary value edit wakes the affected key's value watchers, but leaves key-presence and count watchers alone. The entry-list design is inspired by [ayellowpaper/SerializedDictionary](https://github.com/ayellowpaper/SerializedDictionary).

## Observe a change before it is applied

```csharp
var stop = ReactiveAPI.Watch(
    () => hp,
    (previous, next) => Debug.Log($"HP will change from {previous} to {next}"),
    beforeChange: true);
```

The callback runs synchronously before the C# write. Reading a reactive field from the callback returns its current value. A single-argument callback receives the upcoming result with `beforeChange: true` and the previous result with `beforeChange: false`. A batched watcher compares its last observed result with the result at flush time. Use the two-argument callback to receive `(oldValue, newValue)` in either mode. With `runImmediately: true`, the initial callback receives the current value. Use a side-effect-free selector. The library evaluates it against the live state and against the pending write, then compares the results. This also tracks conditional dependencies for subsequent writes.

The callback-only `Watch` overload runs once on registration to discover its dependencies. With `beforeChange: true`, subsequent calls discover dependencies from the state before each write. Use a selector overload when dependencies can change with the incoming value. For method annotations, set `[Watch(BeforeChange = true)]`. A before-change watcher cannot also use `batched: true` or `[Batched]`.

`WatchList` with `beforeChange: true` passes the current list before an edit or replacement. Copy its contents in the callback if you need a snapshot. List edits through woven `List<T>` or interface calls backed by `List<T>` support before-change reads of count, indexed elements, and enumeration. Custom list implementations with before-change observers reject in-place edits because their prospective contents are implementation-specific.

Use Watch on Unity's main thread. Before-change callbacks may record or inspect state. A reactive write from such a callback throws, and an exception from the callback prevents the pending write. Inspector edits, deserialization, reflection, or code that bypasses IL weaving cannot deliver pre-write notifications. Ordinary Inspector watches continue to report supported changes after they occur.

## License

[MIT](LICENSE.md)
