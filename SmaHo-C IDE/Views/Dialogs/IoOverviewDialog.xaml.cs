using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>Tabelle aller Ein-/Ausgänge zum zügigen Eingeben der Namen über die Tastatur.</summary>
    public partial class IoOverviewDialog : Window
    {
        private readonly IoOverviewViewModel _overview;

        /// <summary>Name der Zeile, als sie den Fokus erhielt; Esc stellt ihn wieder her.</summary>
        private string _nameBeforeEdit = string.Empty;

        public IoOverviewDialog(IoOverviewViewModel overview)
        {
            InitializeComponent();
            _overview = overview;
            DataContext = overview;
            SearchBox.PreviewKeyDown += SearchBox_PreviewKeyDown;
            Loaded += (_, _) => SearchBox.Focus();
        }

        /// <summary>Öffnet die Tabelle modal. Das Übernehmen der Namen ist Sache des Aufrufers.</summary>
        /// <returns>true, wenn der Dialog mit gültigen Namen bestätigt wurde.</returns>
        public static bool ShowFor(IoOverviewViewModel overview, Window? owner)
        {
            return new IoOverviewDialog(overview) { Owner = owner }.ShowDialog() == true;
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            if (_overview.IsValid)
                DialogResult = true;
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Enter or Key.Down)
            {
                FocusRow(0, 1);
                e.Handled = true;
            }
        }

        private void NameBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var row = (IoOverviewRow)((TextBox)sender).DataContext;
            _nameBeforeEdit = row.Name;
            PortList.SelectedItem = row;
        }

        private void NameBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var row = (IoOverviewRow)((TextBox)sender).DataContext;
            int index = PortList.Items.IndexOf(row);
            switch (e.Key)
            {
                case Key.Enter when KeyboardModifiers.Current == ModifierKeys.Shift:
                case Key.Up:
                    FocusRow(index - 1, -1);
                    break;
                case Key.Enter:
                case Key.Down:
                    FocusRow(index + 1, 1);
                    break;
                case Key.Escape when row.Name != _nameBeforeEdit:
                    // Erst die Eingabe dieser Zeile zurücknehmen, nicht gleich alle durch Schließen verwerfen
                    row.Name = _nameBeforeEdit;
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        /// <summary>
        /// Setzt den Fokus in das Namensfeld einer Zeile und markiert den Namen.
        /// Zugeklappte Gruppen werden in Richtung <paramref name="step"/> übersprungen.
        /// </summary>
        private void FocusRow(int index, int step)
        {
            while (index >= 0 && index < PortList.Items.Count && !((IoOverviewRow)PortList.Items[index]).Group.IsExpanded)
                index += step;
            if (index < 0 || index >= PortList.Items.Count)
                return;

            object row = PortList.Items[index];
            PortList.ScrollIntoView(row);
            PortList.UpdateLayout();
            if (PortList.ItemContainerGenerator.ContainerFromItem(row) is not ListViewItem container
                || FindNameBox(container) is not { } nameBox)
                return;

            nameBox.Focus();
            nameBox.SelectAll();
        }

        /// <summary>
        /// Wechselt Windows bei offener Tabelle das Design, bekommen alle Zeilen neue Eingabefelder. Wer gerade tippt, soll an
        /// derselben Stelle weiterschreiben können.
        /// </summary>
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != WindowFrame.IsDarkProperty || Keyboard.FocusedElement is not TextBox { DataContext: IoOverviewRow row } nameBox)
                return;

            var (start, length, nameBeforeEdit) = (nameBox.SelectionStart, nameBox.SelectionLength, _nameBeforeEdit);
            Dispatcher.BeginInvoke(() =>
            {
                FocusRow(PortList.Items.IndexOf(row), 1);
                if (Keyboard.FocusedElement is not TextBox newBox || newBox.DataContext != row)
                    return;

                newBox.Select(start, length);
                _nameBeforeEdit = nameBeforeEdit;
            }, DispatcherPriority.Loaded);
        }

        private static TextBox? FindNameBox(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if ((child as TextBox ?? FindNameBox(child)) is { } nameBox)
                    return nameBox;
            }

            return null;
        }
    }
}
