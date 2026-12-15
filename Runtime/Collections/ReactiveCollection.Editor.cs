#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Reactive.Runtime
{
    public abstract partial class ReactiveCollection
    {
        partial void ObserveEditor()
        {
            if (watching) return;
            EditorActive = watching = true;
            Capture();
        }

        partial void CaptureEditor()
        {
            if (watching) Capture();
        }

        [NonSerialized] private bool watching;
        internal static bool EditorActive;
        internal abstract void Capture();
        internal abstract void ValidateChanges();
        internal void ValidateEditor()
        {
            if (watching) ValidateChanges();
        }
    }
}
#endif
