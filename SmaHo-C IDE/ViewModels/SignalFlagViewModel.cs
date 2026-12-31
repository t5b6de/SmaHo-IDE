using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels.Settings;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Signal-Flagge (Quelle oder Ziel). Die Angaben zur Gegenstelle liefert <see cref="Update"/> nach jeder Änderung am Projekt.
    /// </summary>
    public class SignalFlagViewModel : LogicGateBaseViewModel
    {
        // null bei der Vorschau unter dem Mauszeiger, sie gehört nicht zum Projekt
        private SignalDirectory? _directory;

        public SignalFlagModel SignalModel { get; }

        public SignalFlagViewModel(SignalFlagModel model)
            : base(model)
        {
            SignalModel = model;
        }

        public bool IsSource => SignalModel.IsSource;
        public string? SignalName => SignalModel.SignalName;

        public IReadOnlyList<SignalLocation> Counterparts { get; private set; } = [];
        public bool HasCounterparts => Counterparts.Count > 0;

        /// <summary>Name fehlt oder das Ziel hat keine Quelle. Eine Quelle ohne Ziele ist harmlos.</summary>
        public bool HasWarning => _directory != null && (SignalName == null || (!IsSource && !HasCounterparts));

        public string NameText => SignalName ?? "?";

        /// <summary>Seite(n) der Gegenstelle für die Anzeige unter der Flagge.</summary>
        public string LinkText
        {
            get
            {
                if (_directory == null)
                    return string.Empty;
                if (SignalName == null)
                    return IsSource ? "ohne Namen" : "kein Signal";
                if (!HasCounterparts)
                    return IsSource ? "keine Ziele" : "keine Quelle";

                string pages = string.Join(", ", Counterparts.DistinctBy(l => l.PageId).Select(l => l.PageTitle));
                return IsSource ? $"→ {pages}" : $"← {pages}";
            }
        }

        public override string ToolTipText
        {
            get
            {
                string title = $"{GateTypeInfo.GetDisplayName(SignalModel.GateType)}: {SignalName ?? "noch ohne Signal"}";
                string details = HasCounterparts
                    ? $"{(IsSource ? "Ziele in Zeichnung" : "Quelle in Zeichnung")}\n" + string.Join("\n", Counterparts
                        .GroupBy(l => l.PageId)
                        .Select(g => g.Count() > 1 ? $"{g.First().PageLabel} ({g.Count()}×)" : g.First().PageLabel))
                    : LinkText;
                string jumpHint = HasCounterparts ? "\nKlick auf den Namen der Zeichnung: zur Gegenstelle springen" : string.Empty;
                return $"{title}\n{details}\n\nDoppelklick: {(IsSource ? "Namen eingeben" : "Signal wählen")}{jumpHint}";
            }
        }

        public override bool HasSettings => true;

        public override GateSettingsViewModelBase? CreateSettingsViewModel()
        {
            if (_directory == null)
                return null;

            return IsSource
                ? new SignalSourceSettingsViewModel(this, _directory)
                : new SignalTargetSettingsViewModel(this, _directory);
        }

        /// <summary>Übernimmt den aktuellen Stand aller Signale und aktualisiert die Anzeige.</summary>
        public void Update(SignalDirectory directory)
        {
            _directory = directory;
            Counterparts = directory.FindCounterparts(this);

            // Leerer Name = alle Eigenschaften neu lesen
            OnPropertyChanged(string.Empty);
        }
    }
}
