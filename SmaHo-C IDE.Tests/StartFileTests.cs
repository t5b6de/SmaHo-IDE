using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Öffnen einer auf der Befehlszeile übergebenen Datei, auch zusammen mit dem Angebot nach einem Absturz. Benutzerprofil
    /// und Projekte liegen in einem temporären Ordner.
    /// </summary>
    [STATestClass]
    public sealed class StartFileTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly Dictionary<MainWindow, BackupSession> _sessions = [];
        private readonly List<string> _errors = [];
        private readonly List<string> _questions = [];

        private string Profile => Path.Combine(_folder, "Profil");
        private RecentProjectsStore Recent => new(Path.Combine(Profile, "recent.json"));

        public StartFileTests() =>
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            foreach (var session in _sessions.Values)
                session.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        private string CreateProject(string name, string title = "gespeichert")
        {
            string path = Path.Combine(_folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ProjectSerializer.Save(path, ProjectSerializer.Serialize(new ProjectDocument { Pages = [new PageDocument { Title = title }] }));
            return path;
        }

        /// <param name="answers">Antworten auf die erwarteten Fragen; jede weitere Frage ist ein Fehler.</param>
        private MainWindow CreateWindow(bool runInBackground, AppSettingsStore? settings, params MessageBoxResult[] answers)
        {
            var session = new BackupSession(Profile);
            var remaining = new Queue<MessageBoxResult>(answers);
            var window = new MainWindow(settings, null, editor => new AutoBackup(editor, session, runInBackground), Recent)
            {
                Ask = question =>
                {
                    _questions.Add(question);
                    return remaining.TryDequeue(out var answer) ? answer : throw new AssertFailedException($"Unerwartete Frage: {question}");
                },
                ShowError = _errors.Add,
                ShowNotice = message => throw new AssertFailedException($"Unerwarteter Hinweis: {message}"),
                ChooseFileToSave = (_, _) => throw new AssertFailedException("Unerwartete Frage nach dem Ziel")
            };
            _sessions.Add(window, session);
            return window;
        }

        private MainWindow Start(string file, params MessageBoxResult[] answers)
        {
            var window = CreateWindow(false, null, answers);
            Wait(window.StartAsync(file));
            Assert.HasCount(answers.Length, _questions);
            return window;
        }

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        private static void Rename(MainWindow window, string title)
        {
            var header = (PageTabHeader)((TabItem)window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = title;
            header.FinishEdit();
        }

        /// <summary>Lässt ein Fenster mit einer gesicherten Änderung abstürzen; ohne Datei ist das Projekt nie gespeichert.</summary>
        private void CrashWithChange(string title, string? file = null)
        {
            var window = CreateWindow(false, null);
            window.Ask = _ => MessageBoxResult.Cancel; // frühere Abstürze bleiben bestehen
            if (file != null)
                Wait(window.StartAsync(file));
            Rename(window, title);
            window.Backups!.BackUpNow();
            _sessions[window].Dispose();
            Recent.Clear();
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

        private void AssertOpen(MainWindow window, string? project, string title)
        {
            Assert.AreEqual(project, Editor(window).ProjectPath);
            Assert.AreEqual(title, Editor(window).CurrentPage.Title);
        }

        private void AssertEmptyProject(MainWindow window)
        {
            Assert.IsNull(Editor(window).ProjectPath);
            Assert.IsFalse(Editor(window).IsModified);
            Assert.IsEmpty(Recent.Load());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Datei_mit_Leerzeichen_und_Umlauten_wird_geoeffnet(bool isRelative)
        {
            string path = CreateProject(Path.Combine("Mein Häuschen", "Küche & Bad größer.smaho"));

            var window = Start(isRelative ? Path.GetRelativePath(Environment.CurrentDirectory, path) : path);

            AssertOpen(window, path, "gespeichert");
            Assert.IsFalse(Editor(window).IsModified);
            CollectionAssert.AreEqual(new[] { path }, Recent.Load().ToList());
            Assert.IsEmpty(_errors);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow(" ")]
        public void Ohne_Datei_startet_die_IDE_mit_leerem_Projekt(string? argument)
        {
            var window = CreateWindow(false, null);
            Wait(argument == null ? window.StartAsync() : window.StartAsync(argument));

            AssertEmptyProject(window);
            Assert.IsEmpty(_errors);
        }

        [TestMethod]
        public void Sicherung_gilt_wie_ueber_das_Menue_als_ungespeichert()
        {
            var window = Start(CreateProject("Haus.shc3", "alt"));

            AssertOpen(window, null, "alt");
            Assert.IsTrue(Editor(window).IsModified);
            Assert.AreEqual(Path.Combine(_folder, "Haus.smaho"), Editor(window).TargetPath);
            Assert.IsEmpty(Recent.Load());
        }

        [TestMethod]
        [DataRow("fehlt.smaho")]
        [DataRow("fehlt.shc0")]
        [DataRow("un\0gültig.smaho")]
        [DataRow("")] // der Ordner selbst
        public void Fehlende_Datei_wird_gemeldet(string name)
        {
            string path = Path.Combine(_folder, name);

            var window = Start(path);

            StringAssert.Contains(_errors.Single(), "nicht gefunden");
            StringAssert.Contains(_errors.Single(), path);
            AssertEmptyProject(window);
        }

        [TestMethod]
        [DataRow("Foto.png", "\u0089PNG")]
        [DataRow("Daten.json", "{ \"name\": 1 }")]
        [DataRow("Leer.smaho", "")]
        [DataRow("Haus.shc0", "kaputt")]
        public void Fremde_oder_beschaedigte_Datei_wird_gemeldet(string name, string content)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, content);

            var window = Start(path);

            StringAssert.StartsWith(_errors.Single(), "Das Projekt konnte nicht geöffnet werden.");
            AssertEmptyProject(window);
        }

        [TestMethod]
        public void Gesperrte_Datei_wird_gemeldet()
        {
            string path = CreateProject("Haus.smaho");
            using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            AssertEmptyProject(Start(path));

            Assert.HasCount(1, _errors);
        }

        [TestMethod]
        public void Nicht_erreichbares_Laufwerk_haelt_das_Fenster_nicht_an()
        {
            using var answer = new ManualResetEventSlim();
            var window = CreateWindow(false, null);
            window.ProjectSearchTimeout = TimeSpan.FromMilliseconds(300);
            window.FileExists = _ => answer.Wait(TimeSpan.FromSeconds(30));

            var start = window.StartAsync(@"\\server\daten\Haus.smaho");
            Assert.IsFalse(((UIElement)window.Content).IsEnabled);
            Wait(start);
            answer.Set();

            Assert.IsTrue(((UIElement)window.Content).IsEnabled);
            Assert.HasCount(1, _errors);
            AssertEmptyProject(window);
        }

        [TestMethod]
        public void Weitere_Dateien_werden_genannt()
        {
            string house = CreateProject("Haus.smaho");
            string garage = CreateProject("Garage.smaho");
            var window = CreateWindow(false, null);
            string? notice = null;
            window.ShowNotice = message => notice = message;

            Wait(window.StartAsync(house, garage));

            AssertOpen(window, house, "gespeichert");
            StringAssert.Contains(notice, garage);
            Assert.DoesNotContain(house, notice!);
        }

        [TestMethod]
        public void Warnung_zu_den_Einstellungen_bleibt_sichtbar()
        {
            string settings = Path.Combine(_folder, "settings.json");
            File.WriteAllText(settings, "defekt");
            string path = CreateProject("Haus.smaho");
            var window = CreateWindow(false, new AppSettingsStore(settings));

            Wait(window.StartAsync(path));

            AssertOpen(window, path, "gespeichert");
            StringAssert.Contains(Editor(window).StatusText, "Programmeinstellungen");
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Absturz_desselben_Projekts_wird_trotz_uebergebener_Datei_angeboten(bool runInBackground)
        {
            string path = CreateProject("Haus.smaho");
            CrashWithChange("geändert", path);

            var window = CreateWindow(runInBackground, null, MessageBoxResult.Yes);
            Wait(window.StartAsync(path));

            StringAssert.Contains(_questions.Single(), "anstelle von \"Haus.smaho\"");
            AssertOpen(window, null, "geändert");
            Assert.IsTrue(Editor(window).IsModified);
            Assert.AreEqual(path, Editor(window).TargetPath);
            Assert.AreEqual("gespeichert", ProjectSerializer.Load(path).Pages[0].Title);
            CollectionAssert.AreEqual(new[] { path }, Recent.Load().ToList());

            // Der Hintergrund muss vor dem Löschen des Ordners fertig sein
            window.Ask = _ => MessageBoxResult.No;
            window.Close();
        }

        [TestMethod]
        public void Abbrechen_behaelt_Datei_und_Angebot_und_Nein_nur_die_Datei()
        {
            string path = CreateProject("Haus.smaho");
            CrashWithChange("anderes Projekt");

            var window = Start(path, MessageBoxResult.Cancel);
            AssertOpen(window, path, "gespeichert");
            window.Close();

            _questions.Clear();
            window = Start(path, MessageBoxResult.No);
            AssertOpen(window, path, "gespeichert");
            window.Close();

            _questions.Clear();
            AssertOpen(Start(path), path, "gespeichert");
        }

        [TestMethod]
        public void Wiederherstellung_eines_anderen_Projekts_ersetzt_die_Datei_erst_nach_der_Frage()
        {
            string house = CreateProject("Haus.smaho");
            string garage = CreateProject("Garage.smaho");
            CrashWithChange("geändert", garage);

            var window = Start(house, MessageBoxResult.Yes);

            StringAssert.Contains(_questions[0], "\"Garage\"");
            StringAssert.Contains(_questions[0], "anstelle von \"Haus.smaho\"");
            AssertOpen(window, null, "geändert");
            CollectionAssert.AreEqual(new[] { house }, Recent.Load().ToList());
        }

        [TestMethod]
        public void Nach_einer_fehlenden_Datei_folgt_das_uebliche_Angebot()
        {
            CrashWithChange("geändert");

            var window = Start(Path.Combine(_folder, "fehlt.smaho"), MessageBoxResult.Yes);

            Assert.HasCount(1, _errors);
            Assert.DoesNotContain("anstelle", _questions[0]);
            AssertOpen(window, null, "geändert");
        }

        [TestMethod]
        public void Geoeffnete_aeltere_Sicherung_wird_nicht_ohne_Rueckfrage_ersetzt()
        {
            string path = CreateProject("Haus.smaho");
            string older = CreateProject("Haus.shc5", "alt");
            CrashWithChange("geändert", path);

            var window = Start(older, MessageBoxResult.Yes, MessageBoxResult.Cancel);

            StringAssert.Contains(_questions[1], "speichern?");
            AssertOpen(window, null, "alt");
            window.Ask = _ => MessageBoxResult.No;
            window.Close();

            // Das Angebot besteht weiter
            _questions.Clear();
            AssertOpen(Start(path, MessageBoxResult.Yes), null, "geändert");
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        public void Uebergebene_Absturzsicherung_wird_ohne_Frage_wiederhergestellt(bool isInProfile, bool runInBackground)
        {
            string path = CreateProject("Haus.smaho");
            CrashWithChange("anderes Projekt", CreateProject("Garage.smaho"));
            CrashWithChange("geändert", isInProfile ? null : path);
            string backup = isInProfile
                ? Directory.GetFiles(Path.Combine(Profile, "Backups"), "*.shc0", SearchOption.AllDirectories).Single()
                : Path.Combine(_folder, "Haus.shc0");

            var window = CreateWindow(runInBackground, null);
            Wait(window.StartAsync(backup));

            AssertOpen(window, null, "geändert");
            Assert.AreEqual(isInProfile ? null : path, Editor(window).TargetPath);
            Assert.IsTrue(File.Exists(backup));
            window.Ask = _ => MessageBoxResult.No;
            window.Close();

            // Nur das andere Projekt wird beim nächsten Start noch angeboten
            Start(path, MessageBoxResult.Cancel);
            StringAssert.Contains(_questions[0], "\"Garage\"");
        }
    }
}
