using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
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
        /// <summary>Kleinster Abstand über und unter dem Titel.</summary>
        private const double cTitlePadding = 2;
        /// <summary>Höhe des hinterlegten Bereichs bei einer Zeile.</summary>
        private const double cTitleHeight = 20;
        private const string cEllipsis = "…";

        private readonly FrameDocument _document;
        private FormattedText? _title;
        /// <summary>Hinterlegter Bereich, bezogen auf die linke obere Ecke des Rahmens.</summary>
        private Rect _titleArea = Rect.Empty;

        public override AnnotationType Type => AnnotationType.Frame;

        /// <summary>Hinterlegter Titel auf der Zeichenfläche; <see cref="Rect.Empty"/> ohne Titel.</summary>
        public Rect TitleBounds => _title == null ? Rect.Empty : Rect.Offset(_titleArea, (Vector)Position);

        /// <summary>Angezeigter Titel, gegebenenfalls mit "…" gekürzt; null ohne Titel.</summary>
        internal string? DisplayedTitle => _title?.Text;

        /// <summary>Siehe <see cref="FrameDocument.WrapTitle"/>; wirkt ab dem nächsten <see cref="Refresh"/>.</summary>
        internal bool WrapsTitle
        {
            get => _document.WrapTitle;
            set => _document.WrapTitle = value;
        }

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
            _titleArea = Rect.Empty;
            if (_document.Title != null)
            {
                _title = _document.WrapTitle ? CreateWrappedTitle(_document.Title) : CreateSingleLineTitle(_document.Title);
                _titleArea = GetTitleArea(_title);
                // Erst nach dem Messen: Die Ausrichtung gilt für die ganze verfügbare Breite
                _title.TextAlignment = FrameTitleAlignment.GetHorizontal(_document.TitlePosition) switch
                {
                    HorizontalAlignment.Center => TextAlignment.Center,
                    HorizontalAlignment.Right => TextAlignment.Right,
                    _ => TextAlignment.Left
                };
            }

            InvalidateVisual();
        }

        private FormattedText CreateTitle(string text)
        {
            var title = CreateText(text, cTitleFontSize, FontWeights.SemiBold);
            title.MaxTextWidth = Math.Max(1, Width - 2 * cTitleMargin);
            return title;
        }

        private FormattedText CreateSingleLineTitle(string text)
        {
            var title = CreateTitle(text);
            title.MaxLineCount = 1;
            title.Trimming = TextTrimming.CharacterEllipsis;
            return title;
        }

        /// <summary>
        /// Bricht an der Rahmenbreite um und kürzt, was nicht in die Höhe passt. <see cref="FormattedText"/> kürzt selbst nur
        /// überbreite Zeilen: Vor einem Zeilenumbruch des Benutzers fehlte das "…".
        /// </summary>
        private FormattedText CreateWrappedTitle(string text)
        {
            double maxHeight = Height - 2 * cTitlePadding;
            var title = CreateTitle(BreakLongWords(text));
            if (title.Height <= maxHeight)
                return title;

            // Nur zwischen ganzen Zeichen trennen, nicht innerhalb von Emojis oder Akzenten
            int[] cuts = StringInfo.ParseCombiningCharacters(text);
            FormattedText Shorten(int count) => CreateTitle(BreakLongWords(text[..cuts[count]].TrimEnd() + cEllipsis));

            int fits = 0, tooLong = cuts.Length;
            while (tooLong - fits > 1)
            {
                int middle = (fits + tooLong) / 2;
                if (Shorten(middle).Height <= maxHeight)
                    fits = middle;
                else
                    tooLong = middle;
            }

            return Shorten(fits);
        }

        /// <summary>
        /// Teilt Wörter, die breiter als der Rahmen sind, durch Zeilenumbrüche. <see cref="FormattedText"/> bricht nur an
        /// Wortgrenzen um und ließe sie über den Rand hinausragen.
        /// </summary>
        private string BreakLongWords(string text)
        {
            double maxWidth = Math.Max(1, Width - 2 * cTitleMargin);
            return IsTooWide(text) ? string.Concat(Regex.Split(text, "([ \t\n]+)").Select(BreakWord)) : text;

            bool IsTooWide(string part) => CreateTitle(part).MinWidth > maxWidth;

            string BreakWord(string word)
            {
                if (string.IsNullOrWhiteSpace(word) || !IsTooWide(word))
                    return word;

                var result = new StringBuilder();
                string line = string.Empty;
                var characters = StringInfo.GetTextElementEnumerator(word);
                while (characters.MoveNext())
                {
                    string character = characters.GetTextElement();
                    if (line.Length > 0 && CreateText(line + character, cTitleFontSize, FontWeights.SemiBold).Width > maxWidth)
                    {
                        result.Append(line).Append('\n');
                        line = string.Empty;
                    }

                    line += character;
                }

                return result.Append(line).ToString();
            }
        }

        private Rect GetTitleArea(FormattedText title)
        {
            double width = Math.Min(Width, title.Width + 2 * cTitleMargin);
            double height = Math.Min(Height, _document.WrapTitle ? Math.Max(cTitleHeight, title.Height + 2 * cTitlePadding) : cTitleHeight);
            double x = FrameTitleAlignment.GetHorizontal(_document.TitlePosition) switch
            {
                HorizontalAlignment.Center => (Width - width) / 2,
                HorizontalAlignment.Right => Width - width,
                _ => 0
            };
            double y = FrameTitleAlignment.GetVertical(_document.TitlePosition) switch
            {
                VerticalAlignment.Center => (Height - height) / 2,
                VerticalAlignment.Bottom => Height - height,
                _ => 0
            };
            return new Rect(x, y, width, height);
        }

        /// <summary>
        /// Hinterlegung mit runden Ecken im Inneren des Rahmens. Seiten am Rand ragen um den Radius hinaus und werden dort vom
        /// Rahmen beschnitten, sonst entstünden Kerben an der Randlinie.
        /// </summary>
        private Rect GetTitleBackground()
        {
            const double tolerance = 0.01;
            double left = _titleArea.Left < tolerance ? -cCornerRadius : _titleArea.Left;
            double top = _titleArea.Top < tolerance ? -cCornerRadius : _titleArea.Top;
            double right = _titleArea.Right > Width - tolerance ? Width + cCornerRadius : _titleArea.Right;
            double bottom = _titleArea.Bottom > Height - tolerance ? Height + cCornerRadius : _titleArea.Bottom;
            return new Rect(new Point(left, top), new Point(right, bottom));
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

            // Der Titel darf nicht über die runden Ecken hinausragen
            drawingContext.PushClip(new RectangleGeometry(area, cCornerRadius, cCornerRadius));
            drawingContext.DrawRoundedRectangle(this.GetBrush(colors.Title), null, GetTitleBackground(), cCornerRadius, cCornerRadius);
            drawingContext.Pop();
            DrawText(drawingContext, _title, new Point(cTitleMargin, _titleArea.Y + (_titleArea.Height - _title.Height) / 2));
        }
    }
}
