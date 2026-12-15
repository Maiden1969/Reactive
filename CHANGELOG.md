# Changelog

## [0.12.0]

- **Breaking:** Use Watch with inferred tuples or a single tuple type argument, instance Emit, Stop or Dispose, and selector Watch for dynamic signals. The legacy ReactiveVar hierarchy, graph debugger and old weaving helpers have been removed. Recompile dependent assemblies.
- Automatically bind direct instance Watch calls and method annotations to MonoBehaviour destruction in woven assemblies.
- Add Bind for MonoBehaviour, GameObject, Scope and CancellationToken. Disable stops permanently before user OnDisable logic.
- Add nested Scope, creation-context inheritance, cleanup callbacks, IsStopped and IDisposable.
- Keep signal payloads read-only and use typed temporary storage for nested emissions.

## [0.11.0]

- Add ReactiveReferenceList, ReactiveReferenceHashSet and ReactiveReferenceDictionary for polymorphic managed references. Dictionary keys retain ordinary serialization.
- Include a lightweight Inspector subtype picker with editing, clearing and Undo support. No third-party selector is required.
- Handle missing collection storage safely in IMGUI and UI Toolkit.
- Use [SerializeField] on the collection itself. Back up existing assets before changing field types. No automatic migration is included.

## [0.10.0]

- Introduce serializable ReactiveList, ReactiveDictionary and ReactiveHashSet with green Inspector labels, read-only views, per-position/key/member tracking and read-only operation signals.
- Use Watch for entire collections and individual operations. Deliver one synchronous notification per watcher per operation. Bulk methods deliver successive individual changes.
- Support old values, Clear snapshots, Move, Sort, Reverse and Inspector change detection. Field replacement remains opt-in via [Reactive].
- **Breaking:** Remove native collection call weaving, WatchList, WatchSet, WatchDictionary, SerializedDictionary and SerializedHashSet. Existing assets require manual migration.
- **Breaking:** Remove batched arguments, [Batched] and PlayerLoop integration. Review positional boolean arguments. Collection edits no longer support beforeChange.

## [0.9.0]

- Add `Signal` and `Signal<T>` for transient notifications with optional payloads, including named tuples. Use `Emit`, `Watch` and `WatchSignal` without field weaving.
- Track signals returned directly or in tuple selectors alongside reactive state. Keep nested notifications isolated and retain the latest payload per signal in batched watchers.
- Display read-only signal signatures in Vite blue in the Inspector and include signal dependencies in the Reactive graph.
- Expose `ReactiveVar<T>`, `ComputedVar<T>` and supporting runtime types for generated C#.

## [0.8.0]

- Track individual members of reactive `HashSet<T>` and keys of reactive `Dictionary<TKey, TValue>`, including through their generic interfaces. Track collection counts and enumeration separately.
- Add `WatchSet` and `WatchDictionary` for watching whole collections.
- Add `SerializedDictionary<TKey, TValue>` and `SerializedHashSet<T>` for Unity serialization and Inspector editing.
- Notify watchers after Inspector edits to reactive serialized sets and dictionaries.
- Highlight serialized `[Reactive]` field names in Vue green in the Inspector, with a compact badge when a field label cannot be styled.

## [0.7.0]

- Use `WatchGetter<T>` and the `WatchHandler` delegate family for `Watch` and `WatchList`. Two-argument callbacks use `WatchHandler<T, T>` and receive `(oldValue, newValue)`. Existing lambdas and matching method groups still work. Wrap a delegate value of another type in a lambda.

## [0.6.0]

- Return `StopFunc` from `Watch` and `WatchList`. Store the handle as `StopFunc` and replace `stop()` with `stop.Stop()`. `Call()` and `Kill()` are aliases.

## [0.5.0]

- Change single-argument Watch callbacks to receive the upcoming value before a write and the previous observed value after a write. This also applies to tuple overloads.

## [0.4.1]

- Pass the old value to single-argument Watch callbacks with `beforeChange: true`, including tuple overloads.

## [0.4.0]

- Add synchronous `beforeChange` watchers for woven field, event, and list changes.
- Rename the `isDeferred` option to `batched` and make Watch synchronous by default.
- Replace `[Deferred]` and `[Immediate]` with opt-in `[Batched]`.

## [0.3.2]

- Reduce watcher allocations by reusing dependency sets and subscriber snapshots.
- Reuse list position notification buffers and cache bound Computed delegates.
- Skip Player dependency lookups before a field is first observed, while supporting older woven assemblies.

## [0.3.1]

- Track indexed list reads by position, including shifts and Inspector changes.

## [0.3.0]

- Allow `[Reactive]` on field-like C# events to observe subscription changes.

## [0.2.0]

- Track mutations of generic lists stored in `[Reactive]` fields and observe their contents with `WatchList`.

## [0.1.1]

- Remove the UniTask dependency and schedule deferred watchers directly at the end of Unity's `PostLateUpdate` phase.

## [0.1.0]

- First UPM release of Reactive fields, watchers, computed values, and the Editor dependency graph.
