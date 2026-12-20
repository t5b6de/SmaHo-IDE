using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Einstellungen eines Verzögerungsglieds: Zeit 1 / Zeit 2 in Sekunden (Auflösung 0,1 s).
    /// </summary>
    public class DelayGateSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly DelayGateModel _model;
        private string _time1Text;
        private string _time2Text;

        private ushort _parsedTime1;
        private ushort _parsedTime2;

        public DelayGateSettingsViewModel(DelayGateModel model)
        {
            _model = model;
            _time1Text = TimeFormat.ToSecondsText(model.Time1);
            _time2Text = TimeFormat.ToSecondsText(model.Time2);
        }

        public override string Title => $"{GateTypeInfo.GetDisplayName(_model.GateType)} – D{_model.Id}";

        public string Description => _model.BehaviorDescription;

        public string Time1Label => _model.Time1Label;
        public string Time2Label => _model.Time2Label;
        public bool UsesTime2 => _model.UsesTime2;

        public string RangeHint => $"Zulässig: 0 – {TimeFormat.ToSecondsText(DelayGateModel.MaxTime)} s ({DelayGateModel.MaxTime / 600} min), Auflösung 0,1 s.";

        public string Time1Text
        {
            get => _time1Text;
            set => SetField(ref _time1Text, value);
        }

        public string Time2Text
        {
            get => _time2Text;
            set => SetField(ref _time2Text, value);
        }

        public override string? Validate()
        {
            if (!TimeFormat.TryParseSeconds(Time1Text, out _parsedTime1))
                return $"{Time1Label}: ungültiger Wert. {RangeHint}";

            if (UsesTime2)
            {
                if (!TimeFormat.TryParseSeconds(Time2Text, out _parsedTime2))
                    return $"{Time2Label}: ungültiger Wert. {RangeHint}";
            }
            else
            {
                _parsedTime2 = 0;
            }

            return null;
        }

        public override void Apply()
        {
            _model.Time1 = _parsedTime1;
            _model.Time2 = _parsedTime2;
        }
    }
}
