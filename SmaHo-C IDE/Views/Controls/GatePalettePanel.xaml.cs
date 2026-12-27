using SmaHo_C_IDE.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Gatter-Leiste: Baum aller Gattertypen und Beschriftungen neben der Werkzeugleiste. DataContext ist ein <see cref="GatePaletteViewModel"/>.
    /// Meldet nur, was der Benutzer möchte; das Platzieren übernimmt der Editor.
    /// </summary>
    public partial class GatePalettePanel : UserControl
    {
        /// <summary>Höchster Anteil am Fensterinhalt beim Ziehen, damit die Zeichenfläche sichtbar bleibt.</summary>
        private const double cMaxWidthShare = 0.5;

        private GatePaletteEntryViewModel? _pressedEntry;
        private Point _pressedPosition;

        /// <summary>Klick oder Enter auf einem Eintrag.</summary>
        public event Action<GatePaletteEntryViewModel>? EntryActivated;

        /// <summary>Ein Eintrag wird mit gedrückter Maustaste aus dem Baum gezogen.</summary>
        public event Action<GatePaletteEntryViewModel>? EntryDragStarted;

        /// <summary>Die Breite wurde geändert und die Maus losgelassen.</summary>
        public event Action? ResizeCompleted;

        public GatePalettePanel()
        {
            InitializeComponent();
        }

        private void Entry_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Der Baum hält die Maus, damit auch eine schnelle Bewegung aus der Leiste heraus als Ziehen erkannt wird
            Tree.CaptureMouse();
            Press((GatePaletteEntryViewModel)((FrameworkElement)sender).DataContext, e.GetPosition(Tree));
        }

        private void Tree_MouseMove(object sender, MouseEventArgs e) => MovePressed(e.GetPosition(Tree));

        private void Tree_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => Release();

        private void Tree_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (e.OriginalSource == Tree)
                _pressedEntry = null;
        }

        internal void Press(GatePaletteEntryViewModel entry, Point position)
        {
            _pressedEntry = entry;
            _pressedPosition = position;
        }

        /// <summary>Aus dem Klick wird ein Ziehen, sobald sich die Maus merklich bewegt hat.</summary>
        internal void MovePressed(Point position)
        {
            if (_pressedEntry is not { } entry)
                return;

            Vector moved = position - _pressedPosition;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            EndPress();
            EntryDragStarted?.Invoke(entry);
        }

        internal void Release()
        {
            if (_pressedEntry is not { } entry)
                return;

            EndPress();
            EntryActivated?.Invoke(entry);
        }

        private void EndPress()
        {
            _pressedEntry = null;
            if (Tree.IsMouseCaptured)
                Tree.ReleaseMouseCapture();
        }

        private void Tree_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            switch (Tree.SelectedItem)
            {
                case GatePaletteEntryViewModel entry:
                    EntryActivated?.Invoke(entry);
                    e.Handled = true;
                    break;
                case GatePaletteGroupViewModel group:
                    group.IsExpanded = !group.IsExpanded;
                    e.Handled = true;
                    break;
            }
        }

        private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (DataContext is not GatePaletteViewModel palette)
                return;

            double max = Parent is FrameworkElement parent ? parent.ActualWidth * cMaxWidthShare : double.PositiveInfinity;
            palette.Width = Math.Min(palette.Width + e.HorizontalChange, max);
        }

        private void ResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e) => ResizeCompleted?.Invoke();
    }
}
