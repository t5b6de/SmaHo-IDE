using SmaHo_C_IDE.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Ein- und ausklappbares Ergebnis der Schaltplanprüfung am unteren Fensterrand.
    /// DataContext ist ein <see cref="SchematicCheckViewModel"/>.
    /// </summary>
    public partial class CheckResultPanel : UserControl
    {
        private const double cMinContentHeight = 80.0;

        /// <summary>Höchster Anteil am Fensterinhalt beim Ziehen, damit die Zeichenfläche sichtbar bleibt.</summary>
        private const double cMaxHeightShare = 0.6;

        /// <summary>Doppelklick oder Enter auf einer Meldung; wiederholt soll das reihum zu allen Fundstellen führen.</summary>
        public event Action<CheckMessageViewModel>? MessageActivated;

        /// <summary>Klick auf eine einzelne Fundstelle.</summary>
        public event Action<CheckLocation>? LocationActivated;

        public CheckResultPanel()
        {
            InitializeComponent();
        }

        private void Message_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // WPF meldet den Doppelklick auch, wenn er einer Fundstelle in der Zeile gilt
            if (e.ChangedButton == MouseButton.Left && !IsInsideButton(e.OriginalSource))
                Activate(((ListBoxItem)sender).DataContext);
        }

        private void MessageList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || MessageList.SelectedItem == null)
                return;

            Activate(MessageList.SelectedItem);
            e.Handled = true;
        }

        private void Activate(object item)
        {
            if (item is CheckMessageViewModel message)
                MessageActivated?.Invoke(message);
        }

        private void Location_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is CheckLocation location)
                LocationActivated?.Invoke(location);
        }

        private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            double max = Parent is FrameworkElement parent ? parent.ActualHeight * cMaxHeightShare : double.PositiveInfinity;
            ContentArea.Height = Math.Clamp(ContentArea.Height - e.VerticalChange, cMinContentHeight, Math.Max(cMinContentHeight, max));
        }

        private static bool IsInsideButton(object source)
        {
            for (var current = source as Visual; current != null; current = VisualTreeHelper.GetParent(current) as Visual)
            {
                if (current is ButtonBase)
                    return true;
            }

            return false;
        }
    }
}
