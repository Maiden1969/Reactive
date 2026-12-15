using UnityEngine;

namespace Reactive.Runtime
{
    [ExecuteAlways]
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    internal sealed class ReactiveLifetimeRelay : MonoBehaviour
    {
        private void OnDisable() => ReactiveWatchLifetime.NotifyDisable(this);
    }
}
