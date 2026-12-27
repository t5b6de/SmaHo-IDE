using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using System.Windows;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        // Nur hier kommen die echten Benutzereinstellungen und Drucker ins Spiel, damit Tests sie nie berühren
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            new MainWindow(new AppSettingsStore(AppSettingsStore.UserFilePath), new WindowsPrintOutput()).Show();
        }
    }

}
