using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int WM_MOUSEHWHEEL = 0x020E;

        private readonly SchematicEditor _Editor;

        public MainWindow()
        {
            InitializeComponent();
            _Editor = new SchematicEditor(PagesTabControl);
            this.DataContext = _Editor;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(WndProc);
        }

        /// <summary>WPF kennt kein Ereignis für das waagerechte Mausrad, daher direkt über die Fensternachricht.</summary>
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEHWHEEL)
            {
                int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                handled = _Editor.HandleHorizontalWheel(delta);
            }

            return IntPtr.Zero;
        }

        private void ZoomToFit_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToFit();

        private void ZoomToOriginalSize_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToOriginalSize();

        private void StandardGatterButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (sender is ToggleButton button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
            }
        }

        private void AddGate(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.Tag is GateType gateType)
            {
                _Editor.AddGateType(gateType);
                _Editor.CurrentEditMode = EditMode.AddGate;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _Editor.HandleEscape();
                e.Handled = true;
            }
            else if (e.Key == Key.Home && Keyboard.FocusedElement is not MenuItem)
            {
                _Editor.ZoomToFit();
                e.Handled = true;
            }
            else if (e.Key is Key.D0 or Key.NumPad0 && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _Editor.ZoomToOriginalSize();
                e.Handled = true;
            }
            else if (e.Key == Key.Back && _Editor.HandleBackspace())
            {
                e.Handled = true;
            }
        }
    }
}
