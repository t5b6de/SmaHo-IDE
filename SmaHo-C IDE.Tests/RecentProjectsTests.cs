using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Untermenü "Zuletzt geöffnet" und seine Datei. Liste, Einstellungen, Sicherungen und Projekte liegen in einem eigenen
    /// temporären Ordner, nie im Benutzerprofil.
    /// </summary>
    [STATestClass]
    public sealed class RecentProjectsTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly List<BackupSession> _sessions = [];

        private string ListPath => Path.Combine(_folder, "Profil", "recent.json");
        private RecentProjectsStore Store => new(ListPath);

        public RecentProjectsTests() =>
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            foreach (var session in _sessions)
                session.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        private string CreateProject(string name)
        {
            string path = Path.Combine(_folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ProjectSerializer.Save(path, ProjectSerializer.Serialize(ProjectDocument.CreateEmpty()));
            return path;
        }

        private void WriteList(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ListPath)!);
            File.WriteAllText(ListPath, content);
        }

        private MainWindow CreateWindow(AppSettingsStore? settings = null, bool withBackups = false)
        {
            Func<SchematicEditor, AutoBackup>? createBackups = null;
            if (withBackups)
            {
                var session = new BackupSession(Path.Combine(_folder, "Sicherungen"));
                _sessions.Add(session);
                createBackups = editor => new AutoBackup(editor, session, false);
            }

            return new MainWindow(settings, null, createBackups, Store)
            {
                Ask = question => throw new AssertFailedException($"Unerwartete Frage: {question}"),
                Confirm = question => throw new AssertFailedException($"Unerwartete Frage: {question}"),
                ShowError = message => throw new AssertFailedException($"Unerwarteter Fehler: {message}"),
                ChooseFileToSave = (_, _) => throw new AssertFailedException("Unerwartete Frage nach dem Ziel")
            };
        }

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static void ClickFile(MainWindow window, string header) =>
            Click(window.FileMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == header));

        private static void Open(MainWindow window, string path)
        {
            window.ChooseFileToOpen = () => path;
            ClickFile(window, "Projekt öffnen...");
        }

        /// <summary>Klappt "Datei" auf und liefert die Projekte im Untermenü.</summary>
        private static List<MenuItem> OpenMenu(MainWindow window)
        {
            window.FileMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            return window.RecentMenu.Items.OfType<MenuItem>().SkipLast(1).ToList();
        }

        private static void Modify(MainWindow window)
        {
            var header = (PageTabHeader)((TabItem)window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = "geändert";
            header.FinishEdit();
            Assert.IsTrue(Editor(window).IsModified);
        }

        private static void Wait(Task task)
        {
            var end = DateTime.UtcNow.AddSeconds(30);
            while (!task.IsCompleted)
            {
                Assert.IsTrue(DateTime.UtcNow < end, "Zeitüberschreitung");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(5);
            }

            task.GetAwaiter().GetResult();
        }

        [TestMethod]
        public void Neuestes_Projekt_steht_oben_und_hoechstens_zehn_bleiben()
        {
            Assert.IsEmpty(Store.Load());
            for (int i = 1; i <= 12; i++)
                Store.Add($@"C:\Projekte\Haus{i}.smaho");

            CollectionAssert.AreEqual(
                Enumerable.Range(3, 10).Reverse().Select(i => $@"C:\Projekte\Haus{i}.smaho").ToList(), Store.Load().ToList());
        }

        [TestMethod]
        public void Jedes_Projekt_steht_nur_einmal_in_der_Liste()
        {
            Store.Add(@"C:\Projekte\Haus.smaho");
            Store.Add(@"C:\Projekte\Garage.smaho");
            Store.Add(@"c:\PROJEKTE\Alt\..\haus.SMAHO");

            CollectionAssert.AreEqual(new[] { @"c:\PROJEKTE\haus.SMAHO", @"C:\Projekte\Garage.smaho" }, Store.Load().ToList());

            Store.Remove(@"C:\projekte\HAUS.smaho");
            CollectionAssert.AreEqual(new[] { @"C:\Projekte\Garage.smaho" }, Store.Load().ToList());
        }

        [TestMethod]
        public void Sicherungen_werden_weder_aufgenommen_noch_gelesen()
        {
            for (int i = 0; i < BackupFiles.Count; i++)
                Store.Add($@"C:\Projekte\Haus.shc{i}");
            Assert.IsEmpty(Store.Load());

            WriteList("""{ "projects": [ "C:\\Haus.SHC3", "C:\\Haus.smaho" ] }""");
            CollectionAssert.AreEqual(new[] { @"C:\Haus.smaho" }, Store.Load().ToList());
        }

        [TestMethod]
        public void Ungueltige_Eintraege_werden_ignoriert()
        {
            WriteList("""
                { "projects": [ null, 5, "", " ", "Haus.smaho", "C:Haus.smaho", "C:\\Ordner\\", "C:\\a|b.smaho", "C:\\a?.smaho", "C:\\a\u0000.smaho",
                  "\ud800", {}, ["C:\\x.smaho"], "C:\\Haus.smaho", "c:\\haus.smaho", "\\\\server\\daten\\Büro.smaho" ], "neu": 1 }
                """);

            CollectionAssert.AreEqual(new[] { @"C:\Haus.smaho", @"\\server\daten\Büro.smaho" }, Store.Load().ToList());
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("kein JSON")]
        [DataRow("null")]
        [DataRow("[]")]
        [DataRow("{}")]
        [DataRow("""{ "projects": "C:\\Haus.smaho" }""")]
        [DataRow("""{ "projects": [ "C:\\Haus.smaho" """)]
        public void Unbrauchbare_Datei_ergibt_eine_leere_Liste_und_laesst_sich_ersetzen(string content)
        {
            WriteList(content);
            Assert.IsEmpty(Store.Load());

            Store.Add(@"C:\Neu.smaho");
            CollectionAssert.AreEqual(new[] { @"C:\Neu.smaho" }, Store.Load().ToList());
        }

        [TestMethod]
        public void Defekte_Liste_laesst_die_Einstellungen_unberuehrt_und_umgekehrt()
        {
            var settings = new AppSettingsStore(Path.Combine(_folder, "Profil", "settings.json"));
            var custom = new AppSettings { GridDisplay = new GridDisplaySettings { Style = GridDisplayStyle.Lines } };
            settings.Save(custom);
            WriteList("""{ "projects": [ 5 ] }""");

            var window = CreateWindow(settings);
            Assert.AreEqual(custom, Editor(window).AppSettings);
            Assert.AreNotEqual(StatusSeverity.Warning, Editor(window).StatusSeverity);
            Open(window, CreateProject("Haus.smaho"));
            Assert.AreEqual(custom, settings.Load(out bool isDamaged));
            Assert.IsFalse(isDamaged);

            // Das Speichern der Einstellungen verdrängt keine Einträge
            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.IsGridVisible = false;
                return true;
            };
            Click(window.SettingsMenuItem);
            Assert.IsFalse(settings.Load(out _).GridDisplay.IsVisible);
            Assert.HasCount(1, Store.Load());
        }

        [TestMethod]
        public void Gleichzeitige_Aenderungen_gehen_nicht_verloren()
        {
            var threads = Enumerable.Range(0, 8).Select(i => new Thread(() => Store.Add($@"C:\Projekte\Haus{i}.smaho"))).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());

            Assert.HasCount(8, Store.Load());
            CollectionAssert.AreEqual(new[] { ListPath }, Directory.GetFiles(Path.GetDirectoryName(ListPath)!));
        }

        [TestMethod]
        public void Gesperrte_Liste_wird_nicht_ueberschrieben_und_nur_in_der_Statusleiste_gemeldet()
        {
            Store.Add(@"C:\Alt.smaho");
            string project = CreateProject("Haus.smaho");
            var window = CreateWindow();
            Assert.HasCount(1, OpenMenu(window));

            using (new FileStream(ListPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Open(window, project);
                Assert.AreEqual(project, Editor(window).ProjectPath);
                Assert.AreEqual(StatusSeverity.Warning, Editor(window).StatusSeverity);
                Assert.HasCount(1, OpenMenu(window));
            }

            CollectionAssert.AreEqual(new[] { @"C:\Alt.smaho" }, Store.Load().ToList());
        }

        [TestMethod]
        public void Gleiche_Dateinamen_erhalten_so_viele_Ordner_wie_noetig()
        {
            CollectionAssert.AreEqual(
                new[] { "Garage.smaho", "Haus.smaho (A)", "haus.smaho (B)" },
                ProjectLabels.Create([@"C:\X\Garage.smaho", @"C:\X\A\Haus.smaho", @"C:\X\B\haus.smaho"]).ToList());

            CollectionAssert.AreEqual(
                new[] { @"Haus.smaho (A\Plan)", @"Haus.smaho (B\Plan)" },
                ProjectLabels.Create([@"C:\A\Plan\Haus.smaho", @"C:\B\Plan\Haus.smaho"]).ToList());

            CollectionAssert.AreEqual(
                new[] { "Haus.smaho (C:)", "Haus.smaho (D:)", "Haus.smaho (daten)" },
                ProjectLabels.Create([@"C:\Haus.smaho", @"D:\Haus.smaho", @"\\server\daten\Haus.smaho"]).ToList());
        }

        [TestMethod]
        public void Untermenue_steht_unter_Oeffnen_und_ist_ohne_Eintraege_ausgegraut()
        {
            var window = CreateWindow();
            var items = window.FileMenu.Items.OfType<MenuItem>().ToList();
            Assert.AreEqual("Projekt öffnen...", items[items.IndexOf(window.RecentMenu) - 1].Header);
            Assert.AreEqual("Zuletzt geöffnet", window.RecentMenu.Header);

            Assert.IsFalse(window.RecentMenu.IsEnabled);
            Assert.IsEmpty(OpenMenu(window));
            Assert.IsFalse(window.RecentMenu.IsEnabled);

            Store.Add(@"C:\Haus.smaho");
            Assert.HasCount(1, OpenMenu(window));
            Assert.IsTrue(window.RecentMenu.IsEnabled);
        }

        [TestMethod]
        public void Eintraege_zeigen_Dateiname_und_Pfad()
        {
            Store.Add(@"C:\Projekte\Mein_Haus.smaho");
            Store.Add(@"C:\Projekte\Garage.smaho");
            var window = CreateWindow();

            var items = OpenMenu(window);

            // Der doppelte Unterstrich erscheint im Menü als einer
            CollectionAssert.AreEqual(new[] { "Garage.smaho", "Mein__Haus.smaho" }, items.Select(i => i.Header).ToList());
            CollectionAssert.AreEqual(
                new[] { @"C:\Projekte\Garage.smaho", @"C:\Projekte\Mein_Haus.smaho" }, items.Select(i => i.ToolTip).ToList());
        }

        [TestMethod]
        public void Liste_leeren_steht_am_Ende_und_leert_alle_Fenster()
        {
            Store.Add(@"C:\Haus.smaho");
            var window = CreateWindow();
            var other = CreateWindow();
            OpenMenu(window);
            OpenMenu(other);

            var clear = (MenuItem)window.RecentMenu.Items[^1]!;
            Assert.AreEqual("Liste _leeren", clear.Header);
            Click(clear);

            foreach (var w in new[] { window, other })
            {
                Assert.IsEmpty(OpenMenu(w));
                Assert.IsFalse(w.RecentMenu.IsEnabled);
            }
        }

        [TestMethod]
        public void Mehrere_Fenster_ergaenzen_sich_und_zeigen_den_aktuellen_Stand()
        {
            var first = CreateWindow();
            var second = CreateWindow();
            OpenMenu(first);
            Open(first, CreateProject("Haus.smaho"));
            Open(second, CreateProject("Garage.smaho"));

            foreach (var window in new[] { first, second })
                CollectionAssert.AreEqual(new[] { "Garage.smaho", "Haus.smaho" }, OpenMenu(window).Select(i => i.Header).ToList());

            // Auch ein schon offenes Menü "Datei" zeigt beim Aufklappen des Untermenüs den neuen Stand
            Store.Add(@"C:\Neu.smaho");
            first.RecentMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            Assert.AreEqual("Neu.smaho", ((MenuItem)first.RecentMenu.Items[0]!).Header);
        }

        [TestMethod]
        public void Oeffnen_erstes_Speichern_und_Speichern_unter_nehmen_auf()
        {
            var window = CreateWindow();
            string opened = CreateProject("Offen.smaho");
            string saved = Path.Combine(_folder, "Neu.smaho");
            string copy = Path.Combine(_folder, "Kopie.smaho");

            ClickFile(window, "Neues Projekt");
            Assert.IsEmpty(Store.Load());

            window.ChooseFileToSave = (_, _) => null;
            ClickFile(window, "Projekt speichern");
            Assert.IsEmpty(Store.Load());

            window.ChooseFileToSave = (_, _) => saved;
            ClickFile(window, "Projekt speichern");
            window.ChooseFileToSave = (_, _) => copy;
            ClickFile(window, "Projekt speichern unter...");
            Open(window, opened);
            CollectionAssert.AreEqual(new[] { opened, copy, saved }, Store.Load().ToList());

            // Weiteres Speichern ist kein neues Öffnen
            Store.Clear();
            ClickFile(window, "Projekt speichern");
            Assert.IsEmpty(Store.Load());
        }

        [TestMethod]
        public void Fehlgeschlagenes_Oeffnen_und_Speichern_nimmt_nichts_auf()
        {
            var window = CreateWindow();
            int errors = 0;
            window.ShowError = _ => errors++;
            string broken = Path.Combine(_folder, "defekt.smaho");
            File.WriteAllText(broken, "defekt");

            Open(window, broken);
            window.ChooseFileToSave = (_, _) => Path.Combine(_folder, "fehlt", "Haus.smaho");
            ClickFile(window, "Projekt speichern");

            Assert.AreEqual(2, errors);
            Assert.IsEmpty(Store.Load());
        }

        [TestMethod]
        public void Geoeffnete_Sicherung_kommt_erst_als_gespeichertes_Projekt_in_die_Liste()
        {
            string backup = CreateProject("Haus.shc3");
            string target = Path.Combine(_folder, "Haus.smaho");
            var window = CreateWindow(withBackups: true);

            Open(window, backup);
            Assert.IsEmpty(Store.Load());

            window.ChooseFileToSave = (_, _) => target;
            ClickFile(window, "Projekt speichern");
            CollectionAssert.AreEqual(new[] { target }, Store.Load().ToList());
        }

        [TestMethod]
        public void Wiederherstellung_nach_Absturz_nimmt_nichts_auf()
        {
            string project = CreateProject("Haus.smaho");
            var crashed = CreateWindow(withBackups: true);
            Open(crashed, project);
            Modify(crashed);
            crashed.Backups!.BackUpNow();
            _sessions[0].Dispose();
            Store.Clear();

            var window = CreateWindow(withBackups: true);
            window.Ask = _ => MessageBoxResult.Yes;
            window.OfferCrashedSessions();
            var end = DateTime.UtcNow.AddSeconds(30);
            while (!Editor(window).IsModified && DateTime.UtcNow < end)
                Wait(Task.Delay(5));

            Assert.AreEqual("geändert", Editor(window).CurrentPage.Title);
            Assert.IsEmpty(Store.Load());
        }

        [TestMethod]
        public void Klick_oeffnet_das_Projekt_und_setzt_es_nach_oben()
        {
            string house = CreateProject("Haus.smaho");
            string garage = CreateProject("Garage.smaho");
            Store.Add(house);
            Store.Add(garage);
            var window = CreateWindow();
            var item = OpenMenu(window)[1];

            Click(item);
            while (Editor(window).ProjectPath == null)
                Wait(Task.Delay(5));

            Assert.AreEqual(house, Editor(window).ProjectPath);
            CollectionAssert.AreEqual(new[] { house, garage }, Store.Load().ToList());
        }

        [TestMethod]
        [DataRow(MessageBoxResult.Cancel, false)]
        [DataRow(MessageBoxResult.No, true)]
        [DataRow(MessageBoxResult.Yes, true)]
        public void Ungespeicherte_Aenderungen_loesen_die_uebliche_Rueckfrage_aus(MessageBoxResult answer, bool isOpened)
        {
            string current = CreateProject("Aktuell.smaho");
            string house = CreateProject("Haus.smaho");
            var window = CreateWindow();
            Open(window, current);
            string before = File.ReadAllText(current);
            Modify(window);
            int questions = 0;
            window.Ask = _ =>
            {
                questions++;
                return answer;
            };

            Wait(window.OpenRecentAsync(house));

            Assert.AreEqual(1, questions);
            Assert.AreEqual(isOpened ? house : current, Editor(window).ProjectPath);
            Assert.AreEqual(!isOpened, Editor(window).IsModified);
            Assert.AreEqual(answer != MessageBoxResult.Yes, File.ReadAllText(current) == before);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Fehlende_Datei_laesst_das_Projekt_offen_und_bietet_das_Entfernen_an(bool remove)
        {
            string current = CreateProject("Aktuell.smaho");
            string missing = Path.Combine(_folder, "weg", "Haus.smaho");
            Store.Add(missing);
            var window = CreateWindow();
            Open(window, current);
            Modify(window);
            string? question = null;
            window.Confirm = text =>
            {
                question = text;
                return remove;
            };

            // Ask würde scheitern: Ohne Datei wird nicht nach dem Speichern gefragt
            Wait(window.OpenRecentAsync(missing));

            StringAssert.Contains(question, missing);
            Assert.AreEqual(current, Editor(window).ProjectPath);
            Assert.IsTrue(Editor(window).IsModified);
            CollectionAssert.AreEqual(remove ? new[] { current } : new[] { current, missing }, Store.Load().ToList());
        }

        [TestMethod]
        public void Menue_greift_nicht_auf_die_Projekte_zu()
        {
            Store.Add(@"\\server\daten\Haus.smaho");
            var window = CreateWindow();
            window.FileExists = path => throw new AssertFailedException($"Unerwarteter Zugriff: {path}");

            Assert.HasCount(1, OpenMenu(window));
        }

        [TestMethod]
        public void Nicht_erreichbares_Laufwerk_haelt_das_Fenster_nicht_an()
        {
            using var answer = new ManualResetEventSlim();
            var window = CreateWindow();
            var content = (UIElement)window.Content;
            window.ProjectSearchTimeout = TimeSpan.FromMilliseconds(300);
            window.FileExists = _ => answer.Wait(TimeSpan.FromSeconds(30));
            int questions = 0;
            window.Confirm = _ =>
            {
                Assert.IsTrue(content.IsEnabled);
                questions++;
                return false;
            };

            var watch = Stopwatch.StartNew();
            var opening = window.OpenRecentAsync(@"\\server\daten\Haus.smaho");
            Assert.IsLessThan(5, watch.Elapsed.TotalSeconds);
            Assert.IsFalse(opening.IsCompleted);
            Assert.IsFalse(content.IsEnabled);

            Wait(opening);
            answer.Set();

            Assert.AreEqual(1, questions);
            Assert.IsTrue(content.IsEnabled);
            Assert.IsNull(Editor(window).ProjectPath);
        }

        [TestMethod]
        public void Langsames_Laufwerk_oeffnet_das_Projekt_nach_der_Antwort()
        {
            string house = CreateProject("Haus.smaho");
            using var answer = new ManualResetEventSlim();
            var window = CreateWindow();
            window.ProjectSearchTimeout = TimeSpan.FromSeconds(30);
            window.FileExists = _ => answer.Wait(TimeSpan.FromSeconds(30));

            var opening = window.OpenRecentAsync(house);
            Assert.IsFalse(opening.IsCompleted);
            answer.Set();
            Wait(opening);

            Assert.AreEqual(house, Editor(window).ProjectPath);
            Assert.IsTrue(((UIElement)window.Content).IsEnabled);
        }

        [TestMethod]
        public void Schliessen_waehrend_der_Suche_bricht_sie_ab()
        {
            using var answer = new ManualResetEventSlim();
            var window = CreateWindow();
            window.FileExists = _ => answer.Wait(TimeSpan.FromSeconds(30));
            var opening = window.OpenRecentAsync(CreateProject("Haus.smaho"));

            window.Close();
            answer.Set();
            Wait(opening);

            Assert.IsNull(Editor(window).ProjectPath);
        }

        [TestMethod]
        public void Fenster_ohne_Angabe_fuehrt_keine_Liste()
        {
            var window = new MainWindow();
            Open(window, CreateProject("Haus.smaho"));

            Assert.IsEmpty(OpenMenu(window));
            Assert.IsFalse(window.RecentMenu.IsEnabled);
            Assert.IsFalse(File.Exists(ListPath));
        }

        [TestMethod]
        public void Pfade_stehen_lesbar_in_der_Datei()
        {
            Store.Add(@"C:\Küche & Bad\Haus.smaho");

            string text = File.ReadAllText(ListPath);
            StringAssert.Contains(text, "Küche & Bad");
            using var document = JsonDocument.Parse(text);
            Assert.AreEqual(1, document.RootElement.GetProperty("projects").GetArrayLength());
        }
    }
}
