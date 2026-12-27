using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Settings;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Text oder Rahmen auf der Zeichenfläche. Reine Anzeige ohne eigene Mausereignisse: <c>EditorPage</c> sucht über
    /// <see cref="IsHit"/>, damit Gatter und Leitungen immer Vorrang haben und die Fläche eines Rahmens frei bleibt.
    /// </summary>
    public abstract class AnnotationControl : FrameworkElement, IPageElement
    {
        private bool _isSelected;

        public abstract AnnotationType Type { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                InvalidateVisual();
            }
        }

        public Point Position { get; private set; }

        public Rect Bounds => new(Position, new Size(Width, Height));

        protected AnnotationControl()
        {
            IsHitTestVisible = false;
        }

        public virtual void SetPosition(double x, double y)
        {
            Position = new Point(x, y);
            Canvas.SetLeft(this, x);
            Canvas.SetTop(this, y);
        }

        /// <param name="tolerance">Erlaubter Abstand zu dünnen Linien in Zeicheneinheiten.</param>
        public abstract bool IsHit(Point point, double tolerance);

        /// <summary>Kopie der Eigenschaften für den Dialog; danach ist <see cref="Refresh"/> aufzurufen.</summary>
        public abstract GateSettingsViewModelBase CreateSettingsViewModel();

        /// <summary>Übernimmt geänderte Eigenschaften in die Anzeige.</summary>
        public abstract void Refresh();

        protected FormattedText CreateText(string text, double fontSize, FontWeight weight) => new(
            text,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            AnnotationBrushes.Text,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
