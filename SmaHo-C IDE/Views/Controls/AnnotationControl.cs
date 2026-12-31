using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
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
        /// <summary>Eckenradius wie beim Körper der Gatter.</summary>
        protected const double CornerRadius = 4;
        /// <summary>Schriftgröße eines Rahmentitels und eines Textes in "Normal"; beide sollen gleich aussehen.</summary>
        protected const double NormalFontSize = 12;

        /// <summary>Strichstärke eines Rahmentitels und eines fetten Textes.</summary>
        protected static readonly FontWeight BoldWeight = FontWeights.SemiBold;

        private const double cStrokeThickness = 1.5;
        private const double cHaloThickness = 6;

        private bool _isSelected;
        private bool _isPreviewing;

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

        /// <summary>Während der Vorschau ausgeblendet, sonst verdeckte die Hervorhebung die gewählten Farben.</summary>
        protected bool ShowsSelection => IsSelected && !_isPreviewing;

        public Point Position { get; private set; }

        public Rect Bounds => new(Position, new Size(Width, Height));

        protected AnnotationControl()
        {
            IsHitTestVisible = false;
            this.RedrawOnSchemeChange();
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

        /// <summary>
        /// Zeigt die Eingaben des Dialogs, ohne die Beschreibung des Elements zu ändern: Projekt, Verlauf und Sicherungen
        /// sehen sie erst nach <see cref="GateSettingsViewModelBase.Apply"/>. Bei ungültigen Eingaben bleibt die letzte Vorschau.
        /// </summary>
        public void ShowPreview(GateSettingsViewModelBase settings)
        {
            _isPreviewing = true;
            SetPreview(settings);
            Refresh();
        }

        public void EndPreview()
        {
            _isPreviewing = false;
            SetPreview(null);
            Refresh();
        }

        /// <param name="settings">null = wieder die eigene Beschreibung zeigen.</param>
        protected abstract void SetPreview(GateSettingsViewModelBase? settings);

        /// <summary>Übernimmt geänderte Eigenschaften in die Anzeige.</summary>
        public abstract void Refresh();

        /// <summary>Noch ohne Farbe, siehe <see cref="DrawText"/>.</summary>
        protected FormattedText CreateText(string text, double fontSize, FontWeight weight) => new(
            text,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            null,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        /// <summary>Umriss und Fläche mit den runden Ecken der Gatter, ausgewählt mit Hervorhebung.</summary>
        /// <param name="fill">null = ohne Fläche.</param>
        /// <param name="outline">null = nur ausgewählt mit Umriss.</param>
        protected void DrawBox(DrawingContext context, ResourceKey? fill, ResourceKey? outline)
        {
            var area = new Rect(0, 0, Width, Height);
            if (ShowsSelection)
            {
                context.DrawRoundedRectangle(null, this.GetPen(SchemeColors.SelectionHalo, cHaloThickness), area, CornerRadius, CornerRadius);
                outline = SchemeColors.SelectionOutline;
            }

            context.DrawRoundedRectangle(
                fill == null ? null : this.GetBrush(fill), outline == null ? null : this.GetPen(outline, cStrokeThickness),
                area, CornerRadius, CornerRadius);
        }

        protected void DrawText(DrawingContext context, FormattedText text, Point position, ResourceKey color)
        {
            text.SetForegroundBrush(this.GetBrush(color));
            context.DrawText(text, position);
        }
    }
}
