using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Zoom- und verschiebbarer Ausschnitt einer praktisch unbegrenzten Zeichenfläche.
    /// <para>
    /// Mausrad = Zoom um den Mauszeiger, Umschalt+Mausrad = senkrecht, zweites (waagerechtes) Mausrad oder
    /// Strg+Umschalt+Mausrad = waagerecht scrollen, gedrücktes Mausrad = Ausschnitt verschieben.
    /// </para>
    /// Die <see cref="Canvas"/> hat selbst keine Größe; Inhalte dürfen an beliebigen, auch negativen Koordinaten liegen.
    /// Mausereignisse deshalb an <see cref="Surface"/> abonnieren und Positionen relativ zur <see cref="Canvas"/> abfragen.
    /// </summary>
    public class SchematicViewport : Grid
    {
        public const double MinZoom = 0.1;
        public const double MaxZoom = 8.0;

        /// <summary>Technische Grenze der Zeichenfläche (in beide Richtungen ab dem Ursprung).</summary>
        private const double cWorldLimit = 100_000.0;

        private const double cWheelNotch = 120.0;
        private const double cZoomPerNotch = 1.2;
        private const double cScrollPerNotch = 60.0;
        private const double cFitMargin = 40.0;

        private readonly MatrixTransform _transform = new();
        private readonly ScrollBar _horizontalBar;
        private readonly ScrollBar _verticalBar;

        /// <summary>Zeichenkoordinate in der linken oberen Ecke des Ausschnitts.</summary>
        private Point _origin;

        private bool _isPanning;
        private Point _panStartMouse;
        private Point _panStartOrigin;
        private bool _extentUpdatePending;
        private bool _fitWhenShown;
        private Point? _pendingCenter;

        public Canvas Canvas { get; }
        public Border Surface { get; }
        public double Zoom { get; private set; } = 1.0;

        /// <summary>Hintergrund mit Raster; liegt hinter <see cref="Surface"/> und gehört nicht zum Inhalt.</summary>
        internal GridLayer GridLayer { get; } = new();

        /// <summary>Zeichenkoordinate unter dem Mauszeiger; null, wenn er sich nicht über der Zeichenfläche befindet.</summary>
        public Point? MousePosition => Surface.IsMouseOver ? Mouse.GetPosition(Canvas) : null;

        /// <summary>Zeichenkoordinate in der Mitte des Ausschnitts.</summary>
        public Point VisibleCenter => _origin + new Vector(Surface.ActualWidth, Surface.ActualHeight) / Zoom / 2;

        public event Action? ZoomChanged;

        /// <summary>Zoom oder Ausschnitt wurde geändert; die Maus steht damit über einer anderen Zeichenkoordinate.</summary>
        public event Action? ViewChanged;

        public SchematicViewport()
        {
            Canvas = new Canvas
            {
                Width = 0,
                Height = 0,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransform = _transform
            };

            Surface = new Border
            {
                Background = Brushes.Transparent, // nimmt Mausereignisse an, Farbe und Raster zeichnet GridLayer
                ClipToBounds = true,
                Child = Canvas
            };

            _horizontalBar = new ScrollBar { Orientation = Orientation.Horizontal };
            _verticalBar = new ScrollBar { Orientation = Orientation.Vertical };

            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetColumn(_verticalBar, 1);
            SetRow(_horizontalBar, 1);

            Children.Add(GridLayer);
            Children.Add(Surface);
            Children.Add(_horizontalBar);
            Children.Add(_verticalBar);

            Surface.SizeChanged += (_, _) =>
            {
                SetView(Zoom, _origin);
                SchedulePendingView();
            };
            Loaded += (_, _) => SchedulePendingView();
            Surface.MouseWheel += OnSurfaceMouseWheel;
            Surface.PreviewMouseDown += OnSurfacePreviewMouseDown;
            Surface.PreviewMouseMove += OnSurfacePreviewMouseMove;
            Surface.PreviewMouseUp += OnSurfacePreviewMouseUp;
            Surface.LostMouseCapture += (_, e) =>
            {
                if (e.OriginalSource == Surface)
                    EndPan();
            };
            _horizontalBar.Scroll += OnBarScroll;
            _verticalBar.Scroll += OnBarScroll;
        }

        /// <summary>Legt das sichtbare Raster fest.</summary>
        /// <param name="step">Arbeitsraster in Zeicheneinheiten.</param>
        public void SetGrid(double step, GridDisplaySettings display) => GridLayer.SetGrid(step, display);

        /// <summary>Verschiebt den Ausschnitt um Bildschirmeinheiten (positiv = nach rechts/unten).</summary>
        public void ScrollBy(double screenX, double screenY)
        {
            SetView(Zoom, new Point(_origin.X + screenX / Zoom, _origin.Y + screenY / Zoom));
        }

        /// <summary>Waagerechtes Scrollen über das zweite Mausrad (WM_MOUSEHWHEEL, positiv = nach rechts).</summary>
        public void ScrollHorizontallyByWheel(int delta)
        {
            if (!_isPanning)
                ScrollBy(delta / cWheelNotch * cScrollPerNotch, 0);
        }

        /// <summary>Setzt den Zoomfaktor und behält dabei die Mitte des Ausschnitts bei.</summary>
        public void ZoomToCenter(double zoom)
        {
            ZoomAt(new Point(Surface.ActualWidth / 2, Surface.ActualHeight / 2), zoom);
        }

        /// <summary>Zeigt den gesamten Inhalt an (höchstens 100 %); ohne Inhalt den Ursprung.</summary>
        public void ZoomToFit()
        {
            Rect content = VisualTreeHelper.GetDescendantBounds(Canvas);
            double width = Surface.ActualWidth;
            double height = Surface.ActualHeight;

            if (content.IsEmpty || width <= 0 || height <= 0)
            {
                SetView(1.0, new Point(0, 0));
                return;
            }

            double fit = Math.Min(
                Math.Max(1, width - 2 * cFitMargin) / Math.Max(1, content.Width),
                Math.Max(1, height - 2 * cFitMargin) / Math.Max(1, content.Height));
            double zoom = Math.Clamp(Math.Min(1.0, fit), MinZoom, MaxZoom);

            SetView(zoom, new Point(
                content.X + content.Width / 2 - width / zoom / 2,
                content.Y + content.Height / 2 - height / zoom / 2));
        }

        /// <summary>Zeigt den gesamten Inhalt, sobald die Zeichenfläche zum ersten Mal sichtbar ist und eine Größe hat.</summary>
        public void ZoomToFitWhenShown()
        {
            _fitWhenShown = true;
            SchedulePendingView();
        }

        /// <summary>
        /// Rückt eine Stelle in die Mitte. Ist die Zeichenfläche noch nicht sichtbar (Seitenwechsel), geschieht das
        /// nach dem Anzeigen und nach einem dann noch ausstehenden Einpassen.
        /// </summary>
        public void CenterOnWhenShown(Point center)
        {
            _pendingCenter = center;
            if (IsShown)
                ApplyPendingView();
            else
                SchedulePendingView();
        }

        /// <summary>WPF meldet Loaded auch für Seiten hinter einem anderen Reiter; diese haben noch keine Größe.</summary>
        private bool IsShown => IsLoaded && Surface.ActualWidth > 0 && Surface.ActualHeight > 0;

        private void SchedulePendingView()
        {
            // Erst nach dem Layout, vorher ist der Umfang des Inhalts unbekannt
            if (_fitWhenShown || _pendingCenter != null)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ApplyPendingView);
        }

        private void ApplyPendingView()
        {
            if (!IsShown)
                return;

            if (_fitWhenShown)
            {
                _fitWhenShown = false;
                ZoomToFit();
            }

            if (_pendingCenter is Point center)
            {
                _pendingCenter = null;
                SetView(Zoom, new Point(
                    center.X - Surface.ActualWidth / Zoom / 2,
                    center.Y - Surface.ActualHeight / Zoom / 2));
            }
        }

        /// <summary>Übernimmt Zoom und Ausschnitt einer Zeichenfläche, die durch diese ersetzt wird.</summary>
        public void CopyViewFrom(SchematicViewport other)
        {
            if (other._fitWhenShown)
                ZoomToFitWhenShown();
            else
                SetView(other.Zoom, other._origin);
        }

        /// <summary>
        /// Passt die Scrollbalken nach dem nächsten Layout an den geänderten Inhalt an.
        /// </summary>
        public void InvalidateExtent()
        {
            if (_extentUpdatePending)
                return;

            _extentUpdatePending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                _extentUpdatePending = false;
                UpdateScrollBars();
            });
        }

        private void ZoomAt(Point screen, double zoom)
        {
            zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
            _fitWhenShown = false; // ein ausdrücklich gewählter Zoom hat Vorrang

            // Der Punkt unter dem Mauszeiger bleibt stehen
            SetView(zoom, new Point(
                _origin.X + screen.X / Zoom - screen.X / zoom,
                _origin.Y + screen.Y / Zoom - screen.Y / zoom));
        }

        private void SetView(double zoom, Point origin, bool updateScrollBars = true)
        {
            bool zoomChanged = zoom != Zoom;
            Zoom = zoom;
            _origin = new Point(
                Math.Clamp(origin.X, -cWorldLimit, cWorldLimit),
                Math.Clamp(origin.Y, -cWorldLimit, cWorldLimit));
            _transform.Matrix = new Matrix(zoom, 0, 0, zoom, -_origin.X * zoom, -_origin.Y * zoom);
            GridLayer.SetView(zoom, _origin);

            if (updateScrollBars)
                UpdateScrollBars();

            if (zoomChanged)
                ZoomChanged?.Invoke();

            ViewChanged?.Invoke();
        }

        /// <summary>
        /// Der Scrollbereich umfasst Inhalt und aktuellen Ausschnitt plus einen halben Ausschnitt Rand. Dadurch lässt
        /// sich in jede Richtung immer weiterscrollen; beim Zurückkehren schrumpft der Bereich wieder.
        /// </summary>
        private void UpdateScrollBars()
        {
            double viewWidth = Surface.ActualWidth / Zoom;
            double viewHeight = Surface.ActualHeight / Zoom;
            if (viewWidth <= 0 || viewHeight <= 0)
                return;

            var extent = new Rect(_origin.X, _origin.Y, viewWidth, viewHeight);
            extent.Union(VisualTreeHelper.GetDescendantBounds(Canvas));
            extent.Inflate(viewWidth / 2, viewHeight / 2);

            UpdateBar(_horizontalBar, extent.Left, extent.Right, viewWidth, _origin.X);
            UpdateBar(_verticalBar, extent.Top, extent.Bottom, viewHeight, _origin.Y);
        }

        private void UpdateBar(ScrollBar bar, double start, double end, double viewSize, double value)
        {
            bar.Minimum = start;
            bar.Maximum = end - viewSize;
            bar.ViewportSize = viewSize;
            bar.SmallChange = cScrollPerNotch / Zoom;
            bar.LargeChange = viewSize * 0.9;
            bar.Value = value;
        }

        private void OnBarScroll(object sender, ScrollEventArgs e)
        {
            // Während des Ziehens bleibt der Bereich fest, sonst liefe der Schieber unter der Maus weg
            bool isTracking = e.ScrollEventType == ScrollEventType.ThumbTrack;
            var origin = sender == _horizontalBar
                ? new Point(e.NewValue, _origin.Y)
                : new Point(_origin.X, e.NewValue);
            SetView(Zoom, origin, updateScrollBars: !isTracking);
        }

        private void OnSurfaceMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (_isPanning)
                return;

            double notches = e.Delta / cWheelNotch;
            bool shift = KeyboardModifiers.Current.HasFlag(ModifierKeys.Shift);
            bool ctrl = KeyboardModifiers.Current.HasFlag(ModifierKeys.Control);

            if (shift && ctrl)
                ScrollBy(-notches * cScrollPerNotch, 0);
            else if (shift)
                ScrollBy(0, -notches * cScrollPerNotch);
            else
                ZoomAt(e.GetPosition(Surface), Zoom * Math.Pow(cZoomPerNotch, notches));
        }

        private void OnSurfacePreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_isPanning)
            {
                // Andere Tasten während des Verschiebens ignorieren
                e.Handled = true;
                return;
            }

            // Läuft bereits ein Ziehvorgang mit der linken Taste, behält dieser die Maus
            if (e.ChangedButton != MouseButton.Middle || Mouse.Captured != null || !Surface.CaptureMouse())
                return;

            _isPanning = true;
            _panStartMouse = e.GetPosition(Surface);
            _panStartOrigin = _origin;
            Mouse.OverrideCursor = Cursors.ScrollAll;
            e.Handled = true;
        }

        private void OnSurfacePreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
                return;

            Vector moved = e.GetPosition(Surface) - _panStartMouse;
            SetView(Zoom, _panStartOrigin - moved / Zoom);
            e.Handled = true;
        }

        private void OnSurfacePreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPanning)
            {
                if (e.ChangedButton == MouseButton.Middle)
                    Surface.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }

            // Verschobene Gatter/Leitungen können den Scrollbereich verändert haben
            InvalidateExtent();
        }

        private void EndPan()
        {
            if (!_isPanning)
                return;

            _isPanning = false;
            Mouse.OverrideCursor = null;
        }
    }
}
