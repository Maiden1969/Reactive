# Reactive for Unity

Reactive adds change tracking to ordinary C# fields in Unity. Mark a field with `[Reactive]`, then call `Watch` with an expression that reads it. Unity's IL post-processor instruments the reads and writes when it compiles your scripts.

## Install

Reactive targets Unity 6.0. In Play mode, deferred watchers flush at the end of the Unity PlayerLoop's `PostLateUpdate` phase. In Edit mode, they flush during the editor update.

To install this source checkout, open **Window → Package Manager**, choose **Install package from disk**, and select this package's `package.json`. Package Manager resolves the Unity dependencies from the manifest.

Add a reference to `Reactive.Runtime` in any custom `.asmdef` that uses Reactive or accesses Reactive fields.

To install from OpenUPM, add this scoped registry under **Edit → Project Settings → Package Manager**.

| Setting | Value |
| --- | --- |
| Name | OpenUPM |
| URL | `https://package.openupm.com` |
| Scopes | `com.poi.reactive` |

In **Window → Package Manager**, choose **Install package by name** and enter `com.poi.reactive`.

To install from GitHub, choose **Install package from git URL** and enter `https://github.com/Maiden1969/Reactive.git#v0.3.0`.

## Watch an expression

Save this component as `PlayerStats.cs` and attach it to a GameObject. During Play mode, the component logs the total once and again each time the result changes.

```csharp
using System;
using Reactive.Runtime;
using UnityEngine;

public sealed class PlayerStats : MonoBehaviour
{
    [Reactive] public int hp = 100;
    [Reactive] public int attack = 10;

    private Action stopWatching;

    private void OnEnable()
    {
        stopWatching = ReactiveAPI.Watch(
            () => hp + attack,
            total => Debug.Log($"Total: {total}"),
            runImmediately: true);
    }

    private void OnDisable()
    {
        stopWatching?.Invoke();
        stopWatching = null;
    }

    public void TakeDamage(int damage)
    {
        hp -= damage;
    }
}
```

Use **Tools → Reactive → Dependency Graph** in the Unity Editor to inspect active subscriptions. For an immediate callback on a C# field write, pass `isDeferred: false` to `Watch`. The default defers callbacks and batches changes.

## License

[MIT](LICENSE.md)
