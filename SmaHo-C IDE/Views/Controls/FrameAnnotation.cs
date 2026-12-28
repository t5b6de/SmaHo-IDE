using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Rechteck mit optionalem Titel hinter allem anderen. Anklickbar sind nur Rand und Titel. Was darin liegt, bestimmt
    /// allein die Lage; der Rahmen selbst kennt seinen Inhalt nicht.
    /// </summary>
    public sealed class FrameAnnotation : AnnotationControl
    {
        /// <summary>Eckenradius wie beim Körper der Gatter.</summary>
        private const double cCornerRadius = 4;
        private const double cStrokeThickness = 1.5;
        private const double cHaloThickness = 6;
        private const double cTitleFontSize = 12;
        private const double cTitleMargin = 6;
        private const double cTitleHeight = 20;

        private readonly FrameDocument _document;
        private FormattedText? _title;
        private double _titleWidth;

        public override AnnotationType Type => AnnotationType.Frame;

        /// <summary>Hinterlegter Titel in der linken oberen Ecke; <see cref="Rect.Empty"/> ohne Titel.</summary>
        public Rect TitleBounds => _title == null ? Rect.Empty : new Rect(Position, new Size(_titleWidth, Math.Min(cTitleHeight, Height)));

        /// <param name="document">Geprüfte Beschreibung; gehört danach diesem Element.</param>
        public FrameAnnotation(FrameDocument document)
        {
            _document = document;
            Panel.SetZIndex(this, -2);
            SetBounds(new Rect(document.X, document.Y, document.Width, document.Height));
        }

        public FrameDocument Describe() =>
            _document with { X = Position.X, Y = Position.Y, Width = Width, Height = Height };

        public void SetBounds(Rect bounds)
        {
            SetPosition(bounds.X, bounds.Y);
            Width = bounds.Width;
            Height = bounds.Height;
            Refresh();
        }

        public override bool IsHit(Point point, double tolerance)
        {
            var outer = Rect.Inflate(Bounds, tolerance, tolerance);
            if (!outer.Contains(point))
                return false;

            bool isInside = point.X > Bounds.Left + tolerance && point.X < Bounds.Right - tolerance
                && point.Y > Bounds.Top + tolerance && point.Y < Bounds.Bottom - tolerance;
            return !isInside || TitleBounds.Contains(point);
        }

        public override GateSettingsViewModelBase CreateSettingsViewModel() => new FrameSettingsViewModel(_document);

        public override void Refresh()
        {
            _title = null;
            _titleWidth = 0;
            if (_document.Title != null)
            {
                _title = CreateText(_document.Title, cTitleFontSize, FontWeights.SemiBold);
                _title.MaxLineCount = 1;
                _title.Trimming = TextTrimming.CharacterEllipsis;
                _title.MaxTextWidth = Math.Max(1, Width - 2 * cTitleMargin);
                _titleWidth = Math.Min(Width, _title.Width + 2 * cTitleMargin);
            }

            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var colors = SchemeColors.GetFrame(_document.Color);
            var area = new Rect(0, 0, Width, Height);
            if (IsSelected)
                drawingContext.DrawRoundedRectangle(null, this.GetPen(SchemeColors.SelectionHalo, cHaloThickness), area, cCornerRadius, cCornerRadius);

            var stroke = this.GetPen(IsSelected ? SchemeColors.SelectionOutline : colors.Outline, cStrokeThickness);
            drawingContext.DrawRoundedRectangle(this.GetBrush(colors.Fill), stroke, area, cCornerRadius, cCornerRadius);
            if (_title == null)
                return;

            var titleArea = new Rect(0, 0, _titleWidth, Math.Min(cTitleHeight, Height));
            // Der Titel darf nicht über die runden Ecken hinausragen
            drawingContext.PushClip(new RectangleGeometry(area, cCornerRadius, cCornerRadius));
            drawingContext.DrawRectangle(this.GetBrush(colors.Title), null, titleArea);
            drawingContext.Pop();
            DrawText(drawingContext, _title, new Point(cTitleMargin, (titleArea.Height - _title.Height) / 2));
        }
    }
}
