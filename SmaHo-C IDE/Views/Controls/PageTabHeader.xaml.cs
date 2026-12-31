using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Beschriftung eines Seiten-Reiters, per Doppelklick umbenennbar. Enter übernimmt, Esc bricht ab;
    /// beim Verlassen des Feldes wird ein gültiger Name übernommen, ein leerer verworfen.
    /// Das Kontextmenü bietet Verschieben und Löschen der Seite an.
    /// </summary>
    public partial class PageTabHeader : UserControl
    {
        private bool _wasClicked;
        private Window? _window;

        public event Action? EditStarted;

        /// <summary>Enter wurde bei leerem Namen gedrückt; die Eingabe läuft weiter.</summary>
        public event Action? EmptyTitleRejected;

        /// <summary>Die Eingabe ist beendet; null = abgebrochen, sonst der neue, nicht leere Name.</summary>
        public event Action<string?>? EditEnded;

        /// <summary>"Seite löschen" wurde im Kontextmenü gewählt.</summary>
        public event Action? DeleteRequested;

        /// <summary>"Nach links" (-1) oder "Nach rechts" (+1) wurde im Kontextmenü gewählt.</summary>
        public event Action<int>? MoveRequested;

        /// <summary>Einfacher Klick auf den Reiter, aus dem ein Verschieben werden kann; nicht während der Eingabe.</summary>
        internal event Action<MouseButtonEventArgs>? Pressed;

        /// <summary>Prüft beim Öffnen des Kontextmenüs, ob die Seite um -1 oder +1 verschoben werden kann.</summary>
        internal Func<int, bool> CanMove { get; set; } = _ => false;

        public bool IsEditing { get; private set; }

        public string Title
        {
            get => TitleText.Text;
            set => TitleText.Text = value;
        }

        /// <summary>Sternchen hinter dem Namen: Die Seite weicht vom gespeicherten Stand ab. Beim Umbenennen ausgeblendet.</summary>
        public bool HasUnsavedChanges
        {
            get => ChangeMark.Visibility == Visibility.Visible;
            set
            {
                ChangeMark.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                ToolTip = value ? "Diese Zeichnung enthält ungespeicherte Änderungen." : null;
            }
        }

        public PageTabHeader(string title)
        {
            InitializeComponent();
            Title = title;
        }

        public void BeginEdit()
        {
            if (IsEditing)
                return;

            IsEditing = true;

            // Ein Rechtsklick ins Eingabefeld würde sonst das Menü öffnen und damit die Eingabe beenden
            ContextMenuService.SetIsEnabled(this, false);
            TitleBox.Text = Title;
            TitlePanel.Visibility = Visibility.Collapsed;
            TitleBox.Visibility = Visibility.Visible;
            TitleBox.Focus();
            TitleBox.SelectAll();

            // Die Zeichenfläche nimmt keinen Tastaturfokus an, ein Klick darauf würde die Eingabe sonst nicht beenden
            _window = Window.GetWindow(this);
            if (_window != null)
                _window.PreviewMouseDown += Window_PreviewMouseDown;

            EditStarted?.Invoke();
        }

        /// <summary>Beendet die Eingabe von außen: übernimmt einen gültigen Namen und verwirft einen leeren.</summary>
        public void FinishEdit()
        {
            string title = TitleBox.Text.Trim();
            EndEdit(title.Length == 0 ? null : title);
        }

        public void CancelEdit() => EndEdit(null);

        private void EndEdit(string? title)
        {
            if (!IsEditing)
                return;

            IsEditing = false;
            ContextMenuService.SetIsEnabled(this, true);
            if (_window != null)
                _window.PreviewMouseDown -= Window_PreviewMouseDown;
            _window = null;

            // Fokus auf den Reiter zurückgeben, statt ihn mit dem Eingabefeld zu verlieren
            if (TitleBox.IsKeyboardFocused)
                (Parent as TabItem)?.Focus();

            TitleBox.Visibility = Visibility.Collapsed;
            TitlePanel.Visibility = Visibility.Visible;
            EditEnded?.Invoke(title);
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsEditing)
                return;

            // Ein Doppelklick auf "+" trifft mit dem zweiten Klick den gerade erzeugten Reiter und zählt nicht
            if (e.ClickCount == 1)
            {
                _wasClicked = true;
                Pressed?.Invoke(e);
            }
            else if (e.ClickCount == 2 && _wasClicked)
            {
                BeginEdit();
                e.Handled = true;
            }
        }

        private void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            MoveLeftItem.IsEnabled = CanMove(-1);
            MoveRightItem.IsEnabled = CanMove(1);
        }

        private void MoveLeftItem_Click(object sender, RoutedEventArgs e) => MoveRequested?.Invoke(-1);

        private void MoveRightItem_Click(object sender, RoutedEventArgs e) => MoveRequested?.Invoke(1);

        private void DeleteItem_Click(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke();

        private void TitleBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (string.IsNullOrWhiteSpace(TitleBox.Text))
                    EmptyTitleRejected?.Invoke();
                else
                    FinishEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelEdit();
                e.Handled = true;
            }
        }

        private void TitleBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => FinishEdit();

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not Visual visual || !IsAncestorOf(visual))
                FinishEdit();
        }
    }
}
