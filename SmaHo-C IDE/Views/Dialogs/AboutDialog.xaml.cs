using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Protocol;
using System.Windows;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>Name, Version und unterstützte Firmware.</summary>
    public partial class AboutDialog : Window
    {
        public AboutDialog()
        {
            InitializeComponent();
            VersionLabel.Text = $"Version {typeof(AboutDialog).Assembly.GetName().Version!.ToString(3)}";
            FirmwareLabel.Text = $"Unterstützte Firmware: ab dem aktuellen Stand von {ControllerInfo.MinFirmware}. Format der EEPROM-Abbilder: " +
                $"{EepromFormat.Current}, lesbar auch {EepromFormat.Legacy}";
        }
    }
}
