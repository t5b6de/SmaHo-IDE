using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record FrameColorOption(FrameColor Color, string Name)
    {
        public FrameBrushes Brushes => AnnotationBrushes.Get(Color);
    }

    /// <summary>Titel und Farbe eines Rahmens. Lage und Größe ändert nur die Maus.</summary>
    public sealed class FrameSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly FrameDocument _document;
        private string _titleText;
        private FrameColor _color;

        public FrameSettingsViewModel(FrameDocument document)
        {
            _document = document;
            _titleText = document.Title ?? string.Empty;
            _color = document.Color;
        }

        public static IReadOnlyList<FrameColorOption> Colors { get; } =
        [
            new(FrameColor.Gray, "Grau"),
            new(FrameColor.Blue, "Blau"),
            new(FrameColor.Green, "Grün"),
            new(FrameColor.Yellow, "Gelb"),
            new(FrameColor.Red, "Rot")
        ];

        public override string Title => AnnotationTypeInfo.GetDisplayName(AnnotationType.Frame);

        public string TitleText
        {
            get => _titleText;
            set => SetField(ref _titleText, value);
        }

        public FrameColor Color
        {
            get => _color;
            set => SetField(ref _color, value);
        }

        public override string? Validate() => AnnotationRules.ValidateTitle(AnnotationRules.NormalizeTitle(TitleText));

        public override void Apply()
        {
            _document.Title = AnnotationRules.NormalizeTitle(TitleText);
            _document.Color = Color;
        }
    }
}
