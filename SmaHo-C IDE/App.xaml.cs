using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Threading;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        // Nur hier kommen die echten Benutzereinstellungen, Sicherungen, Drucker und Designs von Windows ins Spiel, damit Tests sie nie berühren
        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var window = new MainWindow(
                new AppSettingsStore(AppSettingsStore.UserFilePath),
                new WindowsPrintOutput(),
                editor => new AutoBackup(editor, new BackupSession(BackupSession.UserFolder)),
                new RecentProjectsStore(RecentProjectsStore.UserFilePath),
                ThemeSwitcher.CreateFor(this),
                new ControllerBackupFolder(ControllerBackupFolder.UserFolder));
            window.Show();

            // Erst das Fenster zeichnen lassen, damit Meldungen zur übergebenen Datei nicht über einer leeren Fläche stehen
            if (e.Args.Length > 0)
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            await window.StartAsync(e.Args);
        }
    }

}
