using System;
using System.Collections.Generic;
using System.Linq;
using Reactive.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Graph = Reactive.Editor.ReactiveGraphSnapshot;

namespace Reactive.Editor
{
    internal sealed class ReactiveGraphWindow : EditorWindow
    {
        private const string StyleGuid = "b3c31280edbe49b4a962dda7c3a6a718";
        private static readonly Color CanvasColor = new Color32(233, 244, 242, 255);
        private static readonly Color PanelColor = new Color32(248, 252, 251, 255);
        private static readonly Color Ink = new Color32(25, 64, 65, 255);
        private static readonly Color Muted = new Color32(65, 105, 106, 255);
        private static readonly Color Border = new Color32(169, 201, 197, 255);
        private static readonly Color Accent = new Color32(35, 124, 120, 255);

        private Label heading;
        private Label stats;
        private Label detail;
        private GraphCanvas canvas;
        private ulong revision;
        private int activeScene;
        private bool dirty;

        [MenuItem("Tools/Reactive/Dependency Graph")]
        private static void Open()
        {
            var window = GetWindow<ReactiveGraphWindow>();
            window.titleContent = new GUIContent("Reactive 依赖图");
            window.minSize = new Vector2(500, 320);
            window.Show();
        }

        private void OnEnable()
        {
            EditorApplication.hierarchyChanged += Invalidate;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            ObjectChangeEvents.changesPublished += OnObjectsChanged;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= Invalidate;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            ObjectChangeEvents.changesPublished -= OnObjectsChanged;
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            string stylePath = AssetDatabase.GUIDToAssetPath(StyleGuid);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(stylePath);
            if (sheet && !root.styleSheets.Contains(sheet))
                root.styleSheets.Add(sheet);
            root.style.backgroundColor = PanelColor;
            root.style.color = Ink;

            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.paddingLeft = 17;
            toolbar.style.paddingRight = 14;
            toolbar.style.height = 59;
            toolbar.style.flexShrink = 0;
            toolbar.style.borderBottomWidth = 1;
            toolbar.style.borderBottomColor = Border;
            root.Add(toolbar);

            var header = new VisualElement();
            header.style.flexGrow = 1;
            header.style.minWidth = 0;
            toolbar.Add(header);
            heading = Text("", 17, Ink, bold: true);
            stats = Text("", 11, Muted);
            header.Add(heading);
            header.Add(stats);

            canvas = new GraphCanvas(UpdateDetails);
            toolbar.Add(ToolButton("刷新", () => Refresh(), "重新读取当前场景和订阅表"));
            toolbar.Add(ToolButton("适应画布", canvas.Fit, "在窗口中显示整张图"));
            root.Add(canvas);

            detail = Text("", 11, Muted);
            detail.style.height = 29;
            detail.style.flexShrink = 0;
            detail.style.paddingLeft = 17;
            detail.style.unityTextAlign = TextAnchor.MiddleLeft;
            detail.style.borderTopWidth = 1;
            detail.style.borderTopColor = Border;
            root.Add(detail);

            Refresh();
            root.schedule.Execute(CheckForChanges).Every(350);
        }

        private void Invalidate() => dirty = true;
        private void OnPlayModeChanged(PlayModeStateChange _) => Invalidate();
        private void OnObjectsChanged(ref ObjectChangeEventStream changes)
        {
            if (changes.length > 0)
                Invalidate();
        }

        private void CheckForChanges()
        {
            if (!canvas.IsDragging && (dirty || revision != ReactiveGraphDebug.Revision ||
                                      activeScene != SceneManager.GetActiveScene().handle))
                Refresh();
        }

        private void Refresh()
        {
            var scene = SceneManager.GetActiveScene();
            bool sceneChanged = activeScene != scene.handle;
            activeScene = scene.handle;
            revision = ReactiveGraphDebug.Revision;
            dirty = false;

            var graph = Graph.Capture(scene);
            heading.text = string.IsNullOrEmpty(scene.name) ? "未命名场景" : scene.name;
            int fields = graph.Nodes.Count(node => node.Kind == Graph.Kind.Field);
            int computed = graph.Nodes.Count(node => node.Kind == Graph.Kind.Computed);
            int effects = graph.Nodes.Count(node => node.Kind == Graph.Kind.Effect);
            stats.text = $"{(EditorApplication.isPlaying ? "Play Mode" : "Edit Mode")}   ·   {fields} 个响应式字段   ·   " +
                         $"{computed} 个 Computed   ·   {effects} 个 Effect   ·   {graph.Links.Length} 条依赖";
            canvas.SetGraph(graph, sceneChanged);
        }

        private void UpdateDetails(Graph.Node node, int inputs, int outputs)
        {
            if (node == null)
                detail.text = "滚轮缩放 · 拖动空白处平移 · 拖动节点调整布局 · 双击定位对象";
            else
                detail.text = $"{node.Title}   ·   {node.Caption}   ·   {inputs} 个上游   ·   {outputs} 个下游";
        }

        private static Label Text(string value, int size, Color color, bool bold = false)
        {
            var label = new Label(value) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = color;
            label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            label.style.overflow = Overflow.Hidden;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.textOverflow = TextOverflow.Ellipsis;
            return label;
        }

        private static Button ToolButton(string label, Action action, string tooltip)
        {
            const string activated = "reactive-toolbar-button--activated";
            var button = new Button { text = label, tooltip = tooltip };
            button.AddToClassList("reactive-toolbar-button");
            var clearFeedback = button.schedule.Execute(() => button.RemoveFromClassList(activated));
            clearFeedback.Pause();
            button.clicked += () =>
            {
                button.AddToClassList(activated);
                clearFeedback.ExecuteLater(170);
                action();
            };
            return button;
        }

        private static void Outline(VisualElement element, Color color, float radius)
        {
            var style = element.style;
            style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 1;
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = color;
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = radius;
        }

        private sealed class GraphCanvas : VisualElement
        {
            private const float CardWidth = 224;
            private const float CardHeight = 65;
            private const float Row = 82;
            private const float Column = 328;
            private static readonly Color FieldTint = new Color32(248, 254, 252, 255);
            private static readonly Color ComputedTint = new Color32(233, 246, 251, 255);
            private static readonly Color EffectTint = new Color32(220, 241, 237, 255);
            private static readonly Color GridColor = new Color32(213, 231, 228, 255);
            private static readonly Color LinkColor = new Color32(91, 151, 151, 195);
            private static readonly Color FadedLink = new Color32(115, 170, 169, 42);

            private readonly VisualElement stage = new() { pickingMode = PickingMode.Ignore };
            private readonly Dictionary<Graph.Node, (Rect Rect, VisualElement Card)> cards = new();
            private readonly Dictionary<string, Vector2> manualPositions = new();
            private readonly HashSet<Graph.Node> neighbors = new();
            private readonly Action<Graph.Node, int, int> selectionChanged;
            private Graph graph;
            private Graph.Node selected;
            private Vector2 extent;
            private Vector2 pan;
            private Vector2 previousPointer;
            private Vector2 dragStart;
            private Rect dragRect;
            private float zoom = 1;
            private int panPointer = -1;
            private int nodePointer = -1;
            private bool nodeMoved;
            private bool autoFit = true;

            internal bool IsDragging => panPointer >= 0 || nodePointer >= 0;

            internal GraphCanvas(Action<Graph.Node, int, int> selectionChanged)
            {
                this.selectionChanged = selectionChanged;
                name = "dependency-canvas";
                style.flexGrow = 1;
                style.overflow = Overflow.Hidden;
                style.backgroundColor = CanvasColor;
                stage.style.position = Position.Absolute;
                stage.style.left = stage.style.top = 0;
                stage.style.transformOrigin = new TransformOrigin(0, 0);
                Add(stage);
                generateVisualContent += DrawConnections;

                RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    if (autoFit)
                        Fit();
                });
                RegisterCallback<WheelEvent>(ZoomAtPointer);
                RegisterCallback<PointerDownEvent>(StartPan, TrickleDown.TrickleDown);
                RegisterCallback<PointerMoveEvent>(Pan);
                RegisterCallback<PointerUpEvent>(EndPan);
                RegisterCallback<PointerCaptureOutEvent>(_ => panPointer = -1);
            }

            internal void SetGraph(Graph snapshot, bool resetCamera)
            {
                // Avoid rebuilding the UI for field-value edits that leave the graph intact.
                if (!resetCamera && SameTopology(snapshot))
                    return;

                string selectedKey = resetCamera ? null : selected?.Key;
                if (resetCamera)
                    manualPositions.Clear();
                graph = snapshot;
                stage.Clear();
                cards.Clear();
                extent = Vector2.zero;
                if (snapshot.Nodes.Length == 0)
                    AddEmptyState();
                else
                    Layout(snapshot);

                stage.style.width = extent.x;
                stage.style.height = extent.y;
                Select(snapshot.Nodes.FirstOrDefault(node => node.Key == selectedKey));
                if (resetCamera || autoFit)
                    Fit();
            }

            private bool SameTopology(Graph snapshot)
            {
                if (graph == null || graph.Nodes.Length != snapshot.Nodes.Length || graph.Links.Length != snapshot.Links.Length)
                    return false;

                for (int i = 0; i < graph.Nodes.Length; i++)
                {
                    var a = graph.Nodes[i];
                    var b = snapshot.Nodes[i];
                    if (a.Key != b.Key || a.Caption != b.Caption || a.Title != b.Title || a.InScene != b.InScene)
                        return false;
                }

                var links = new HashSet<(string, string)>(graph.Links.Select(link => (link.Source.Key, link.Target.Key)));
                return snapshot.Links.All(link => links.Contains((link.Source.Key, link.Target.Key)));
            }

            private void Layout(Graph snapshot)
            {
                var columns = new[] { Graph.Kind.Field, Graph.Kind.Computed, Graph.Kind.Effect }
                    .Select(kind => snapshot.Nodes.Where(node => node.Kind == kind).ToArray())
                    .Where(group => group.Length > 0).ToArray();

                float height = (columns.Max(group => group.Length) - 1) * Row;
                // Cluster inputs around their consumers before ordering the next column by its inputs.
                var outgoing = snapshot.Links.ToLookup(link => link.Source);
                var consumerPositions = new Dictionary<Graph.Node, float>();
                for (int column = columns.Length - 1; column >= 0; column--)
                {
                    columns[column] = columns[column].OrderBy(node => AveragePosition(outgoing[node]
                        .Select(link => link.Target), consumerPositions)).ToArray();
                    for (int row = 0; row < columns[column].Length; row++)
                        consumerPositions.Add(columns[column][row], (row + 0.5f) / columns[column].Length);
                }

                var positions = new Dictionary<Graph.Node, float>();
                var incoming = snapshot.Links.ToLookup(link => link.Target);
                for (int column = 0; column < columns.Length; column++)
                {
                    var group = columns[column].OrderBy(node => AveragePosition(incoming[node]
                        .Select(link => link.Source), positions)).ToArray();
                    float x = column * Column;
                    var title = Text(GroupName(group[0].Kind), 13, Muted, bold: true);
                    Place(title, new Rect(x, 1, CardWidth, 26));
                    stage.Add(title);

                    float y = 37 + (height - (group.Length - 1) * Row) * 0.5f;
                    foreach (var node in group)
                    {
                        var rect = new Rect(x, y, CardWidth, CardHeight);
                        positions.Add(node, rect.center.y);
                        if (manualPositions.TryGetValue(node.Key, out var position))
                            rect.position = position;
                        var card = CreateCard(node, rect);
                        cards.Add(node, (rect, card));
                        stage.Add(card);
                        y += Row;
                    }
                }
                extent = new Vector2((columns.Length - 1) * Column + CardWidth, 37 + height + CardHeight);
            }

            private static float AveragePosition(IEnumerable<Graph.Node> neighbors, Dictionary<Graph.Node, float> positions) =>
                neighbors.Where(positions.ContainsKey).Select(node => positions[node]).DefaultIfEmpty(float.PositiveInfinity).Average();

            private void AddEmptyState()
            {
                var title = Text("当前场景没有响应式节点", 17, Ink, bold: true);
                var help = Text("有 [Reactive] 字段的组件会显示在这里。Effect 注册后会出现依赖连线。", 12, Muted);
                title.style.unityTextAlign = help.style.unityTextAlign = TextAnchor.MiddleCenter;
                Place(title, new Rect(0, 0, 420, 29));
                Place(help, new Rect(0, 29, 420, 25));
                stage.Add(title);
                stage.Add(help);
                extent = new Vector2(420, 54);
            }

            private VisualElement CreateCard(Graph.Node node, Rect rect)
            {
                var card = new VisualElement();
                card.style.justifyContent = Justify.Center;
                card.style.paddingLeft = 12;
                card.style.paddingRight = 12;
                card.style.backgroundColor = node.Kind switch
                {
                    Graph.Kind.Computed => ComputedTint,
                    Graph.Kind.Effect => EffectTint,
                    _ => FieldTint
                };
                Outline(card, Border, 8);
                Place(card, rect);
                card.Add(Text(node.Title, 14, Ink, bold: true));
                var caption = Text(node.InScene ? node.Caption : $"外部 · {node.Caption}", 10, Muted);
                caption.style.marginTop = 3;
                card.Add(caption);
                card.tooltip = $"{node.Title}\n{node.Caption}";
                card.RegisterCallback<PointerDownEvent>(evt => StartNodeDrag(evt, node, card));
                card.RegisterCallback<PointerMoveEvent>(evt => DragNode(evt, node, card));
                card.RegisterCallback<PointerUpEvent>(evt => EndNodeDrag(evt.pointerId, card));
                card.RegisterCallback<PointerCancelEvent>(evt => EndNodeDrag(evt.pointerId, card));
                card.RegisterCallback<PointerCaptureOutEvent>(evt =>
                {
                    if (nodePointer == evt.pointerId)
                        nodePointer = -1;
                });
                return card;
            }

            private void StartNodeDrag(PointerDownEvent evt, Graph.Node node, VisualElement card)
            {
                if (evt.button != 0)
                    return;

                Select(node);
                if (evt.clickCount == 2 && node.Context)
                {
                    var context = node.Context is Component component ? component.gameObject : node.Context;
                    Selection.activeObject = context;
                    EditorGUIUtility.PingObject(context);
                }
                dragStart = evt.position;
                dragRect = cards[node].Rect;
                nodeMoved = false;
                nodePointer = evt.pointerId;
                card.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            }

            private void DragNode(PointerMoveEvent evt, Graph.Node node, VisualElement card)
            {
                if (nodePointer != evt.pointerId || !card.HasPointerCapture(evt.pointerId))
                    return;

                Vector2 delta = (Vector2)evt.position - dragStart;
                if (!nodeMoved && delta.sqrMagnitude < 9)
                    return;

                nodeMoved = true;
                autoFit = false;
                var rect = dragRect;
                rect.position += delta / zoom;
                cards[node] = (rect, card);
                manualPositions[node.Key] = rect.position;
                card.style.left = rect.x;
                card.style.top = rect.y;
                MarkDirtyRepaint();
                evt.StopPropagation();
            }

            private void EndNodeDrag(int pointerId, VisualElement card)
            {
                if (nodePointer == pointerId)
                    nodePointer = -1;
                if (card.HasPointerCapture(pointerId))
                    card.ReleasePointer(pointerId);
            }

            private static string GroupName(Graph.Kind kind) => kind switch
            {
                Graph.Kind.Computed => "Computed",
                Graph.Kind.Effect => "Effect",
                _ => "响应式字段"
            };

            private static void Place(VisualElement element, Rect rect)
            {
                element.style.position = Position.Absolute;
                element.style.left = rect.x;
                element.style.top = rect.y;
                element.style.width = rect.width;
                element.style.height = rect.height;
            }

            private void Select(Graph.Node node)
            {
                selected = node;
                neighbors.Clear();
                int inputs = 0, outputs = 0;
                if (node != null)
                {
                    neighbors.Add(node);
                    foreach (var link in graph.Links)
                    {
                        if (link.Target == node)
                        {
                            neighbors.Add(link.Source);
                            inputs++;
                        }
                        if (link.Source == node)
                        {
                            neighbors.Add(link.Target);
                            outputs++;
                        }
                    }
                }

                foreach (var (item, layout) in cards)
                {
                    layout.Card.style.opacity = node == null || neighbors.Contains(item) ? 1 : 0.35f;
                    Outline(layout.Card, item == node ? Accent : Border, 8);
                }
                selectionChanged(node, inputs, outputs);
                MarkDirtyRepaint();
            }

            internal void Fit()
            {
                autoFit = true;
                if (layout.width <= 0 || layout.height <= 0 || extent == Vector2.zero ||
                    float.IsNaN(layout.width) || float.IsNaN(layout.height))
                    return;

                var viewport = layout.size;
                var bounds = new Rect(Vector2.zero, extent);
                foreach (var (rect, _) in cards.Values)
                {
                    bounds.xMin = Mathf.Min(bounds.xMin, rect.xMin);
                    bounds.yMin = Mathf.Min(bounds.yMin, rect.yMin);
                    bounds.xMax = Mathf.Max(bounds.xMax, rect.xMax);
                    bounds.yMax = Mathf.Max(bounds.yMax, rect.yMax);
                }
                zoom = Mathf.Clamp(Mathf.Min((viewport.x - 64) / bounds.width, (viewport.y - 52) / bounds.height), 0.025f, 1);
                pan = viewport * 0.5f - bounds.center * zoom;
                MoveStage();
            }

            private void ZoomAtPointer(WheelEvent evt)
            {
                autoFit = false;
                var point = this.WorldToLocal(evt.mousePosition);
                float previous = zoom;
                zoom = Mathf.Clamp(zoom * Mathf.Pow(1.10f, -evt.delta.y / 3f), 0.025f, 1.65f);
                pan = point - (point - pan) * (zoom / previous);
                MoveStage();
                evt.StopPropagation();
            }

            private void StartPan(PointerDownEvent evt)
            {
                if (evt.button != 2 && (evt.button != 0 || evt.target != this))
                    return;
                if (evt.button == 0)
                    Select(null);
                panPointer = evt.pointerId;
                previousPointer = evt.position;
                this.CapturePointer(panPointer);
                evt.StopPropagation();
            }

            private void Pan(PointerMoveEvent evt)
            {
                if (panPointer != evt.pointerId)
                    return;
                autoFit = false;
                Vector2 point = evt.position;
                pan += point - previousPointer;
                previousPointer = point;
                MoveStage();
            }

            private void EndPan(PointerUpEvent evt)
            {
                if (panPointer == evt.pointerId)
                    this.ReleasePointer(panPointer);
            }

            private void MoveStage()
            {
                stage.style.translate = new Translate(pan.x, pan.y);
                stage.style.scale = new Scale(new Vector3(zoom, zoom, 1));
                MarkDirtyRepaint();
            }

            private void DrawConnections(MeshGenerationContext context)
            {
                var painter = context.painter2D;
                const float spacing = 25;
                painter.lineWidth = 1;
                painter.strokeColor = GridColor;
                painter.BeginPath();
                for (float x = Mathf.Repeat(pan.x, spacing); x < layout.width; x += spacing)
                {
                    painter.MoveTo(new Vector2(x, 0));
                    painter.LineTo(new Vector2(x, layout.height));
                }
                for (float y = Mathf.Repeat(pan.y, spacing); y < layout.height; y += spacing)
                {
                    painter.MoveTo(new Vector2(0, y));
                    painter.LineTo(new Vector2(layout.width, y));
                }
                painter.Stroke();

                if (graph == null)
                    return;
                foreach (var link in graph.Links)
                {
                    var from = cards[link.Source].Rect;
                    var to = cards[link.Target].Rect;
                    var a = pan + new Vector2(from.xMax, from.center.y) * zoom;
                    var b = pan + new Vector2(to.xMin - 2, to.center.y) * zoom;
                    float bend = Mathf.Max(46 * zoom, Mathf.Abs(b.x - a.x) * 0.46f);
                    bool focused = selected == link.Source || selected == link.Target;
                    var color = focused ? Accent : selected == null ? LinkColor : FadedLink;
                    painter.strokeColor = painter.fillColor = color;
                    painter.lineWidth = focused ? 2.6f : 1.6f;
                    painter.BeginPath();
                    painter.MoveTo(a);
                    painter.BezierCurveTo(a + Vector2.right * bend, b - Vector2.right * bend, b);
                    painter.Stroke();

                    float arrow = Mathf.Clamp(6 * zoom, 2.5f, 7);
                    painter.BeginPath();
                    painter.MoveTo(b);
                    painter.LineTo(b - new Vector2(arrow, arrow * 0.55f));
                    painter.LineTo(b - new Vector2(arrow, -arrow * 0.55f));
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }
    }
}
