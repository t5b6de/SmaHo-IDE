using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Verschieben von Seiten-Reitern mit der Maus. Zeigt nur die Einfügestelle an und meldet das Loslassen;
    /// umsortiert wird erst dann und vom Editor. Der letzte Reiter ("+") bleibt immer am Ende.
    /// </summary>
    public sealed class PageTabDrag
    {
        /// <summary>So weit darf sich die Maus über oder unter den Reitern befinden; weiter weg gibt es keine Einfügestelle.</summary>
        private const double cVerticalTolerance = 30.0;

        private readonly TabControl _tabs;

        private TabItem? _pressedTab;
        private PageTabHeader? _capturedHeader;
        private Point _pressedPosition;
        private TabInsertMarker? _marker;

        /// <summary>Neue Position des Reiters ohne ihn selbst gezählt; null, wenn Loslassen nichts ändert.</summary>
        private int? _targetIndex;

        /// <summary>Aus dem Klick wurde ein Verschieben.</summary>
        public event Action? Started;

        /// <summary>Beendet, ohne dass etwas zu ändern ist: abgebrochen oder an der alten Stelle losgelassen.</summary>
        public event Action? Discarded;

        /// <summary>Losgelassen über einer neuen Stelle; der Index ist die Position nach dem Verschieben.</summary>
        public event Action<TabItem, int>? Dropped;

        public bool IsDragging { get; private set; }

        /// <summary>Lage der angezeigten Einfügestelle im <see cref="TabControl"/>; null, wenn keine zu sehen ist.</summary>
        internal Rect? MarkerArea { get; private set; }

        public PageTabDrag(TabControl tabs)
        {
            _tabs = tabs;
        }

        /// <summary>Macht den Reiter einer Seite verschiebbar.</summary>
        public void Attach(TabItem tab, PageTabHeader header)
        {
            header.Pressed += e =>
            {
                // Die Maus festhalten, damit auch eine schnelle Bewegung vom Reiter weg als Ziehen erkannt wird
                if (!header.CaptureMouse())
                    return;

                _capturedHeader = header;
                Press(tab, e.GetPosition(_tabs));
            };
            header.MouseMove += (_, e) => MoveTo(e.GetPosition(_tabs));
            header.MouseLeftButtonUp += (_, _) => Release();
            header.LostMouseCapture += (_, e) =>
            {
                // Maus entzogen (z. B. Fensterwechsel oder Kontextmenü): Das Loslassen käme nie an
                if (e.OriginalSource == header)
                    Cancel();
            };
        }

        internal void Press(TabItem tab, Point position)
        {
            _pressedTab = tab;
            _pressedPosition = position;
        }

        /// <param name="position">Mausposition im <see cref="TabControl"/>.</param>
        internal void MoveTo(Point position)
        {
            if (_pressedTab == null)
                return;

            if (!IsDragging)
            {
                Vector moved = position - _pressedPosition;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;

                IsDragging = true;
                Started?.Invoke();
            }

            UpdateTarget(position);
        }

        internal void Release()
        {
            if (_pressedTab is not { } tab)
                return;

            int? target = _targetIndex;
            bool wasDragging = End();
            if (target is int index && _tabs.Items.Contains(tab))
                Dropped?.Invoke(tab, index);
            else if (wasDragging)
                Discarded?.Invoke();
        }

        /// <summary>Bricht ab; der Reiter bleibt, wo er ist. False, wenn nichts gezogen wurde.</summary>
        public bool Cancel()
        {
            if (!End())
                return false;

            Discarded?.Invoke();
            return true;
        }

        private bool End()
        {
            bool wasDragging = IsDragging;
            var header = _capturedHeader;
            _pressedTab = null;
            _capturedHeader = null;
            _targetIndex = null;
            IsDragging = false;
            ShowMarker(null);

            // Zuletzt: Das Freigeben meldet sich über LostMouseCapture noch einmal hier
            if (header is { IsMouseCaptured: true })
                header.ReleaseMouseCapture();
            return wasDragging;
        }

        private void UpdateTarget(Point position)
        {
            _targetIndex = null;
            Rect? area = null;

            int oldIndex = _tabs.Items.IndexOf(_pressedTab);
            if (oldIndex >= 0 && FindGap(position) is var (gap, gapArea) && gap != oldIndex && gap != oldIndex + 1)
            {
                _targetIndex = gap > oldIndex ? gap - 1 : gap;
                area = gapArea;
            }

            ShowMarker(area);
        }

        /// <summary>
        /// Lücke zwischen zwei Reitern, die der Maus am nächsten liegt, als Index des Reiters dahinter. Passen nicht alle
        /// Reiter nebeneinander, ordnet WPF sie in mehreren Reihen an; dann zählt die Reihe unter der Maus.
        /// </summary>
        private (int Index, Rect Area)? FindGap(Point position)
        {
            var tabs = _tabs.Items.Cast<TabItem>()
                .Select((tab, index) => (Index: index, Area: new Rect(tab.TranslatePoint(new Point(), _tabs), tab.RenderSize)))
                .ToList();

            double Distance(Rect area) => Math.Max(0, Math.Max(area.Top - position.Y, position.Y - area.Bottom));

            var nearest = tabs.MinBy(t => Distance(t.Area)).Area;
            if (Distance(nearest) > cVerticalTolerance)
                return null;

            // Der ausgewählte Reiter ist etwas höher als die übrigen seiner Reihe
            double middle = nearest.Top + nearest.Height / 2;
            var row = tabs.Where(t => t.Area.Top < middle && t.Area.Bottom > middle).ToList();

            int next = row.FindIndex(t => position.X < t.Area.Left + t.Area.Width / 2);

            // Hinter "+" gibt es keine Stelle
            if (next < 0 && row[^1].Index == tabs.Count - 1)
                next = row.Count - 1;

            return next >= 0
                ? (row[next].Index, CreateArea(row[next].Area, row[next].Area.Left))
                : (row[^1].Index + 1, CreateArea(row[^1].Area, row[^1].Area.Right));

            static Rect CreateArea(Rect tab, double x) =>
                new(x - TabInsertMarker.Width / 2, tab.Top, TabInsertMarker.Width, tab.Height);
        }

        private void ShowMarker(Rect? area)
        {
            if (area == MarkerArea)
                return;

            MarkerArea = area;
            if (_marker != null)
            {
                (VisualTreeHelper.GetParent(_marker) as AdornerLayer)?.Remove(_marker);
                _marker = null;
            }

            if (area is Rect visible && AdornerLayer.GetAdornerLayer(_tabs) is { } layer)
            {
                _marker = new TabInsertMarker(_tabs, visible);
                layer.Add(_marker);
            }
        }

        /// <summary>Senkrechter Strich zwischen zwei Reitern mit Pfeilspitzen an den Enden.</summary>
        private sealed class TabInsertMarker : Adorner
        {
            public new const double Width = 8.0;

            private const double cLineThickness = 2.0;
            private const double cArrowHeight = 4.0;

            private readonly Rect _area;

            public TabInsertMarker(TabControl tabs, Rect area)
                : base(tabs)
            {
                _area = area;
                IsHitTestVisible = false;
                this.RedrawOnSchemeChange();
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                var brush = this.GetBrush(SchemeColors.SelectionOutline);
                double x = _area.Left + Width / 2;
                drawingContext.DrawRectangle(brush, null,
                    new Rect(x - cLineThickness / 2, _area.Top, cLineThickness, _area.Height));
                DrawArrow(_area.Top, cArrowHeight);
                DrawArrow(_area.Bottom, -cArrowHeight);

                void DrawArrow(double y, double height)
                {
                    var arrow = new StreamGeometry();
                    using (var context = arrow.Open())
                    {
                        context.BeginFigure(new Point(_area.Left, y), isFilled: true, isClosed: true);
                        context.LineTo(new Point(_area.Right, y), isStroked: false, isSmoothJoin: false);
                        context.LineTo(new Point(x, y + height), isStroked: false, isSmoothJoin: false);
                    }

                    drawingContext.DrawGeometry(brush, null, arrow);
                }
            }
        }
    }
}
