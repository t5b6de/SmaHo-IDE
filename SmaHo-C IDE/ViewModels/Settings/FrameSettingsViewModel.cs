using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using System.Windows;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record FrameColorOption(FrameColor Color, string Name);

    /// <summary>Titel, seine Lage und Farbe eines Rahmens. Lage und Größe ändert nur die Maus.</summary>
    public sealed class FrameSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly FrameDocument _document;
        private string _titleText;
        private FrameTitlePosition _titlePosition;
        private FrameColor _color;

        public FrameSettingsViewModel(FrameDocument document)
        {
            _document = document;
            _titleText = document.Title?.ReplaceLineEndings() ?? string.Empty;
            _titlePosition = document.TitlePosition;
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

        public FrameTitlePosition TitlePosition
        {
            get => _titlePosition;
            set
            {
                SetField(ref _titlePosition, value);
                OnPropertyChanged(nameof(VerticalTitleAlignment));
                OnPropertyChanged(nameof(HorizontalTitleAlignment));
            }
        }

        public VerticalAlignment VerticalTitleAlignment
        {
            get => FrameTitleAlignment.GetVertical(TitlePosition);
            set => TitlePosition = FrameTitleAlignment.Combine(value, HorizontalTitleAlignment);
        }

        public HorizontalAlignment HorizontalTitleAlignment
        {
            get => FrameTitleAlignment.GetHorizontal(TitlePosition);
            set => TitlePosition = FrameTitleAlignment.Combine(VerticalTitleAlignment, value);
        }

        public FrameColor Color
        {
            get => _color;
            set => SetField(ref _color, value);
        }

        public override string? Validate() => AnnotationRules.ValidateTitle(AnnotationRules.NormalizeTitle(TitleText));

        public override void Apply()
        {
            string? title = AnnotationRules.NormalizeTitle(TitleText);
            // Ein Titel aus einer älteren Datei bleibt einzeilig, solange nur die Farbe geändert wird
            if (title != _document.Title || TitlePosition != _document.TitlePosition)
                _document.WrapTitle = true;

            _document.Title = title;
            _document.TitlePosition = TitlePosition;
            _document.Color = Color;
        }
    }
}
