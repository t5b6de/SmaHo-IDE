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
        /// <summary>Abstand zu Umriss oder Fläche, wie beim Titel eines Rahmens.</summary>
        private const double cHorizontalPadding = 6;
        private const double cVerticalPadding = 2;

        private readonly TextDocument _document;
        private TextDocument? _preview;
        private FormattedText _text = null!;

        private TextDocument Shown => _preview ?? _document;

        private bool HasBox => Shown.HasFrame || Shown.HasBackground;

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
            _ => NormalFontSize
        };

        public TextDocument Describe() => _document with { X = Position.X, Y = Position.Y };

        public override bool IsHit(Point point, double tolerance) => Bounds.Contains(point);

        public override GateSettingsViewModelBase CreateSettingsViewModel() => new TextSettingsViewModel(_document);

        protected override void SetPreview(GateSettingsViewModelBase? settings) =>
            _preview = settings == null ? null : ((TextSettingsViewModel)settings).CreatePreview() ?? _preview;

        public override void Refresh()
        {
            _text = CreateText(Shown.Text, GetFontSize(Shown.Size), Shown.IsBold ? BoldWeight : FontWeights.Normal);
            Width = _text.WidthIncludingTrailingWhitespace + (HasBox ? 2 * cHorizontalPadding : 0);
            Height = _text.Height + (HasBox ? 2 * cVerticalPadding : 0);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (HasBox)
            {
                // Dieselben beiden durchscheinenden Lagen wie ein Rahmen, den sein Titel ganz ausfüllt
                var colors = SchemeColors.GetFrame(Shown.FrameColor);
                DrawBox(drawingContext, Shown.HasBackground ? colors.Fill : null, Shown.HasFrame ? colors.Outline : null);
                if (Shown.HasBackground)
                    drawingContext.DrawRoundedRectangle(this.GetBrush(colors.Title), null, new Rect(0, 0, Width, Height), CornerRadius, CornerRadius);
            }
            else if (ShowsSelection)
            {
                drawingContext.DrawRoundedRectangle(
                    this.GetBrush(SchemeColors.SelectionHalo), this.GetPen(SchemeColors.SelectionOutline, 1.5),
                    Rect.Inflate(new Rect(0, 0, Width, Height), 3, 1), 3, 3);
            }

            DrawText(
                drawingContext, _text, HasBox ? new Point(cHorizontalPadding, cVerticalPadding) : new Point(0, 0), SchemeColors.GetText(Shown.Color));
        }
    }
}
