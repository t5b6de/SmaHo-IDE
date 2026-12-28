using Microsoft.Win32;
using SmaHo_C_IDE.Services;
using System.Windows;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Schaltet zwischen hellem und dunklem Design um. Hell heißt: Es ist nichts eingetragen, dann gelten das helle Farbschema aus
    /// <c>Themes/Generic.xaml</c> und das Aussehen von Windows. Dunkel ist ein einziges zusätzliches Verzeichnis, das alle Fenster
    /// sofort übernehmen.
    /// </summary>
    /// <param name="resources">Ressourcen der App.</param>
    /// <param name="isSystemDark">Zeigt Windows Apps dunkel an?</param>
    /// <param name="isHighContrast">Ist ein Kontrastdesign aktiv? Es hat Vorrang vor jeder Einstellung.</param>
    public sealed class ThemeSwitcher(ResourceDictionary resources, Func<bool> isSystemDark, Func<bool> isHighContrast)
    {
        private ResourceDictionary? _darkTheme;

        public AppTheme Theme { get; private set; } = AppTheme.Light;

        public bool IsDark { get; private set; }

        /// <summary>Für die laufende App; folgt Änderungen von Windows, solange das Programm läuft.</summary>
        public static ThemeSwitcher CreateFor(System.Windows.Application app)
        {
            var switcher = new ThemeSwitcher(app.Resources, IsWindowsDark, () => SystemParameters.HighContrast);

            // Beide Meldungen kommen auch bei anderen Änderungen; Refresh tut dann nichts
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(switcher.Refresh, DispatcherPriority.Normal);
            SystemParameters.StaticPropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.HighContrast))
                    app.Dispatcher.BeginInvoke(switcher.Refresh, DispatcherPriority.Normal);
            };
            return switcher;
        }

        /// <summary>Übernimmt die Programmeinstellung.</summary>
        public void Apply(AppTheme theme)
        {
            Theme = theme;
            Refresh();
        }

        /// <summary>Prüft erneut, was Windows vorgibt.</summary>
        public void Refresh()
        {
            bool isDark = !isHighContrast() && (Theme == AppTheme.Dark || Theme == AppTheme.System && isSystemDark());
            if (isDark == IsDark)
                return;

            IsDark = isDark;
            _darkTheme ??= new ResourceDictionary { Source = new Uri("/SmaHo-C IDE;component/Views/Coloring/DarkTheme.xaml", UriKind.Relative) };
            if (isDark)
                resources.MergedDictionaries.Add(_darkTheme);
            else
                resources.MergedDictionaries.Remove(_darkTheme);
        }

        private static bool IsWindowsDark()
        {
            try
            {
                return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or System.IO.IOException)
            {
                return false;
            }
        }
    }
}
