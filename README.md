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

To install from GitHub, choose **Install package from git URL** and enter `https://github.com/Maiden1969/Reactive.git#v0.7.0`.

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
