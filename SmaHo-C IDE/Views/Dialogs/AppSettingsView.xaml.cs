using SmaHo_C_IDE.ViewModels.Settings;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    public partial class AppSettingsView : UserControl
    {
        public AppSettingsView() => InitializeComponent();

        private void ResetGateColorsButton_Click(object sender, RoutedEventArgs e) => ((AppSettingsViewModel)DataContext).ResetGateColors();
    }
}
