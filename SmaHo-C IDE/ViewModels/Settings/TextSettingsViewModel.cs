using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record TextSizeOption(TextSize Size, string Name);

    public sealed record TextColorOption(TextColor Color, string Name);

    /// <summary>Eigenschaften eines freien Textes, auch für die Eingabe direkt nach dem Setzen.</summary>
    public sealed class TextSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly TextDocument _document;
        private string _text;
        private TextSize _size;
        private bool _isBold;
        private TextColor _color;
        private bool _hasFrame;
        private bool _hasBackground;
        private FrameColor _frameColor;

        public TextSettingsViewModel(TextDocument document)
        {
            _document = document;
            _text = document.Text.ReplaceLineEndings();
            _size = document.Size;
            _isBold = document.IsBold;
            _color = document.Color;
            _hasFrame = document.HasFrame;
            _hasBackground = document.HasBackground;
            _frameColor = document.FrameColor;
        }

        public static IReadOnlyList<TextSizeOption> Sizes { get; } =
        [
            new(TextSize.Small, "Klein"),
            new(TextSize.Normal, "Normal"),
            new(TextSize.Large, "Groß"),
            new(TextSize.Huge, "Sehr groß")
        ];

        public static IReadOnlyList<TextColorOption> Colors { get; } =
        [
            new(TextColor.Default, "Standard"),
            new(TextColor.Blue, "Blau"),
            new(TextColor.Green, "Grün"),
            new(TextColor.Orange, "Orange"),
            new(TextColor.Red, "Rot"),
            new(TextColor.Purple, "Lila")
        ];

        public override string Title => AnnotationTypeInfo.GetDisplayName(AnnotationType.Text);

        public string Text
        {
            get => _text;
            set => SetField(ref _text, value);
        }

        public TextSize Size
        {
            get => _size;
            set => SetField(ref _size, value);
        }

        public bool IsBold
        {
            get => _isBold;
            set => SetField(ref _isBold, value);
        }

        public TextColor Color
        {
            get => _color;
            set => SetField(ref _color, value);
        }

        public bool HasFrame
        {
            get => _hasFrame;
            set
            {
                if (SetField(ref _hasFrame, value))
                    OnPropertyChanged(nameof(UsesFrameColor));
            }
        }

        public bool HasBackground
        {
            get => _hasBackground;
            set
            {
                if (SetField(ref _hasBackground, value))
                    OnPropertyChanged(nameof(UsesFrameColor));
            }
        }

        /// <summary>Farbe von Rahmen und Hintergrund.</summary>
        public FrameColor FrameColor
        {
            get => _frameColor;
            set => SetField(ref _frameColor, value);
        }

        public bool UsesFrameColor => HasFrame || HasBackground;

        public override string? Validate() => AnnotationRules.ValidateText(AnnotationRules.NormalizeText(Text));

        /// <summary>
        /// Beschreibung mit den Eingaben für die Anzeige auf der Zeichenfläche, auch noch ohne Text; null, wenn sie sonst
        /// ungültig sind.
        /// </summary>
        public TextDocument? CreatePreview()
        {
            if (AnnotationRules.NormalizeText(Text).Length > 0 && Validate() != null)
                return null;

            var preview = _document with { };
            ApplyTo(preview);
            return preview;
        }

        public override void Apply() => ApplyTo(_document);

        private void ApplyTo(TextDocument document)
        {
            document.Text = AnnotationRules.NormalizeText(Text);
            document.Size = Size;
            document.IsBold = IsBold;
            document.Color = Color;
            document.HasFrame = HasFrame;
            document.HasBackground = HasBackground;
            document.FrameColor = FrameColor;
        }
    }
}
