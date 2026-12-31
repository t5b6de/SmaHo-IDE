using SmaHo_C_IDE.ViewModels.Settings;
using System.Windows;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Gemeinsamer Dialograhmen (OK/Abbrechen, Fehleranzeige) für Gatter, Texte und Rahmen.
    /// Der jeweilige Inhalt wird über ein DataTemplate für das jeweilige
    /// <see cref="GateSettingsViewModelBase"/> eingesetzt.
    /// </summary>
    public partial class GateSettingsDialog : Window
    {
        private const double cPreviewGap = 24;

        /// <summary>So viel Platz bleibt mindestens frei, denn ein neuer Text wächst erst beim Tippen.</summary>
        private static readonly Size MinPreviewSize = new(240, 60);

        private readonly GateSettingsViewModelBase _settings;

        public GateSettingsDialog(GateSettingsViewModelBase settings)
        {
            InitializeComponent();
            _settings = settings;
            DataContext = settings;
            // Nicht gebunden: Die Bindung wirkte erst nach Loaded, und dort muss die Größe schon feststehen
            SettingsContent.Content = settings;
            Title = settings.Title;
        }

        /// <summary>
        /// Öffnet den Einstellungsdialog modal. Das Übernehmen der Werte ist Sache des Aufrufers.
        /// </summary>
        /// <param name="preview">Element im Fenster <paramref name="owner"/>, das die Eingaben zeigt; der Dialog verdeckt es möglichst nicht.</param>
        /// <returns>true, wenn der Dialog mit gültigen Werten bestätigt wurde.</returns>
        public static bool ShowFor(GateSettingsViewModelBase settings, Window? owner, FrameworkElement? preview = null)
        {
            var dialog = new GateSettingsDialog(settings) { Owner = owner };
            if (owner != null && preview != null)
                dialog.Loaded += (_, _) => dialog.MoveBeside(preview, owner);

            return dialog.ShowDialog() == true;
        }

        private void MoveBeside(FrameworkElement preview, Window owner)
        {
            if (owner.Content is not FrameworkElement content || PresentationSource.FromVisual(content)?.CompositionTarget is not { } target)
                return;

            owner.UpdateLayout();
            if (!content.IsAncestorOf(preview))
                return;

            var area = preview.TransformToAncestor(content).TransformBounds(new Rect(0, 0, preview.Width, preview.Height));
            area.Width = Math.Max(area.Width, MinPreviewSize.Width);
            area.Height = Math.Max(area.Height, MinPreviewSize.Height);

            // Left und Top des Hauptfensters gelten nicht, wenn es maximiert ist
            Vector origin = (Vector)target.TransformFromDevice.Transform(content.PointToScreen(new Point(0, 0)));
            var available = Rect.Intersect(
                Rect.Offset(new Rect(content.RenderSize), origin),
                new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
            if (available.IsEmpty)
                return;

            Point position = FindPosition(new Size(ActualWidth, ActualHeight), available, Rect.Offset(area, origin));
            // Sonst rückt WPF das Fenster nach Loaded noch in die Mitte
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = position.X;
            Top = position.Y;
        }

        /// <summary>
        /// Mitte des verfügbaren Bereichs oder, falls das Element dort liegt, die Seite daneben, an der es am wenigsten verdeckt wird.
        /// </summary>
        internal static Point FindPosition(Size dialog, Rect available, Rect preview)
        {
            double centerX = available.X + (available.Width - dialog.Width) / 2;
            double centerY = available.Y + (available.Height - dialog.Height) / 2;
            Point[] candidates =
            [
                new(centerX, centerY),
                new(preview.Right + cPreviewGap, centerY),
                new(preview.Left - cPreviewGap - dialog.Width, centerY),
                new(centerX, preview.Bottom + cPreviewGap),
                new(centerX, preview.Top - cPreviewGap - dialog.Height)
            ];

            // Bei Gleichstand gewinnt die erste Stelle
            return candidates
                .Select(p => new Point(
                    Math.Max(available.Left, Math.Min(p.X, available.Right - dialog.Width)),
                    Math.Max(available.Top, Math.Min(p.Y, available.Bottom - dialog.Height))))
                .MinBy(p => Rect.Intersect(new Rect(p, dialog), preview) is { IsEmpty: false } hidden ? hidden.Width * hidden.Height : 0);
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            string? error = _settings.Validate();
            if (error != null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            DialogResult = true;
        }
    }
}
