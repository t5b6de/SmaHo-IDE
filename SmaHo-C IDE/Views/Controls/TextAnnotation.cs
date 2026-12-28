using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>Mehrzeiliger Text; umbrochen wird nur, wo der Benutzer es vorgibt. Liegt vor Rahmen, hinter Gattern und Leitungen.</summary>
    public sealed class TextAnnotation : AnnotationControl
    {
        private readonly TextDocument _document;
        private FormattedText _text = null!;

        public override AnnotationType Type => AnnotationType.Text;

        /// <param name="document">Geprüfte Beschreibung; gehört danach diesem Element.</param>
        public TextAnnotation(TextDocument document)
        {
            _document = document;
            Panel.SetZIndex(this, -1);
            SetPosition(document.X, document.Y);
            Refresh();
        }

        public static double GetFontSize(TextSize size) => size switch
        {
            TextSize.Small => 10,
            TextSize.Large => 20,
            TextSize.Huge => 32,
            _ => 14
        };

        public TextDocument Describe() => _document with { X = Position.X, Y = Position.Y };

        public override bool IsHit(Point point, double tolerance) => Bounds.Contains(point);

        public override GateSettingsViewModelBase CreateSettingsViewModel() => new TextSettingsViewModel(_document);

        public override void Refresh()
        {
            _text = CreateText(_document.Text, GetFontSize(_document.Size), _document.IsBold ? FontWeights.Bold : FontWeights.Normal);
            Width = _text.WidthIncludingTrailingWhitespace;
            Height = _text.Height;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (IsSelected)
            {
                drawingContext.DrawRoundedRectangle(
                    this.GetBrush(SchemeColors.SelectionHalo), this.GetPen(SchemeColors.SelectionOutline, 1.5),
                    Rect.Inflate(new Rect(0, 0, Width, Height), 3, 1), 3, 3);
            }

            DrawText(drawingContext, _text, new Point(0, 0));
        }
    }
}
