#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEditor;

namespace Reactive.Runtime
{
    internal sealed partial class Lifetime
    {
        partial void ConfigureEditorDispatch(ref Action dispatch)
        {
            // In Edit mode Unity may not pump the synchronization context.
            if (!Application.isPlaying) dispatch = () => EditorApplication.delayCall += Release;
        }
    }
}
#endif
