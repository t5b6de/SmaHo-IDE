using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record TextSizeOption(TextSize Size, string Name);

    /// <summary>Eigenschaften eines freien Textes, auch für die Eingabe direkt nach dem Setzen.</summary>
    public sealed class TextSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly TextDocument _document;
        private string _text;
        private TextSize _size;
        private bool _isBold;

        public TextSettingsViewModel(TextDocument document)
        {
            _document = document;
            _text = document.Text.ReplaceLineEndings();
            _size = document.Size;
            _isBold = document.IsBold;
        }

        public static IReadOnlyList<TextSizeOption> Sizes { get; } =
        [
            new(TextSize.Small, "Klein"),
            new(TextSize.Normal, "Normal"),
            new(TextSize.Large, "Groß"),
            new(TextSize.Huge, "Sehr groß")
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

        public override string? Validate() => AnnotationRules.ValidateText(AnnotationRules.NormalizeText(Text));

        public override void Apply()
        {
            _document.Text = AnnotationRules.NormalizeText(Text);
            _document.Size = Size;
            _document.IsBold = IsBold;
        }
    }
}
