using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        // Nur hier kommen die echten Benutzereinstellungen, Sicherungen, Drucker und Designs von Windows ins Spiel, damit Tests sie nie berühren
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var window = new MainWindow(
                new AppSettingsStore(AppSettingsStore.UserFilePath),
                new WindowsPrintOutput(),
                editor => new AutoBackup(editor, new BackupSession(BackupSession.UserFolder)),
                new RecentProjectsStore(RecentProjectsStore.UserFilePath),
                ThemeSwitcher.CreateFor(this));
            window.Show();
            window.OfferCrashedSessions();
        }
    }

}
