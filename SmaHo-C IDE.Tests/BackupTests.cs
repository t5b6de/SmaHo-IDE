using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Automatische Sicherung über das Hauptfenster. Benutzerprofil und Projektordner sind temporäre Ordner; statt auf den
    /// Zeitgeber zu warten, rufen die Tests <see cref="AutoBackup.BackUpNow"/> auf.
    /// </summary>
    [STATestClass]
    public sealed class BackupTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly Dictionary<MainWindow, BackupSession> _sessions = [];

        private string Profile => Path.Combine(_folder, "Profil");
        private string ProjectPath => Path.Combine(_folder, "Hauptsteuerung.smaho");
        private string[] ProfileBackups => FindFiles("Backups");
        private string[] Markers => FindFiles("Sessions");

        public BackupTests() => File.WriteAllText(ProjectPath, CreateProject("gespeichert"));

        public void Dispose()
        {
            foreach (var session in _sessions.Values)
                session.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        private string[] FindFiles(string name)
        {
            string path = Path.Combine(Profile, name);
            return Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [];
        }

        private string Backup(int number) => Path.Combine(_folder, $"Hauptsteuerung.shc{number}");

        private static string CreateProject(string title) => ProjectSerializer.Serialize(new ProjectDocument
        {
            Settings = new ProjectSettings { GridStepMillimeters = 1.25 },
            IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 7, Name = "Küche \"links\"" }],
            Pages =
            [
                new PageDocument
                {
                    Title = title,
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.DIn, Id = 7 },
                        new GateDocument { Key = 1, Type = GateType.And, Id = 3, X = 200.5, Y = -20 }
                    ],
                    Nets =
                    [
                        new NetDocument
                        {
                            Segments =
                            [
                                new SegmentDocument
                                {
                                    From = new EndpointDocument { Gate = 0, Pin = 0 },
                                    To = new EndpointDocument { Gate = 1, Pin = 0 },
                                    Points = [new(80, 40), new(140, 40), new(140, 0), new(200.5, 0)]
                                }
                            ]
                        }
                    ]
                },
                new PageDocument { Title = "Zweite" }
            ]
        });

        private static string TitleOf(string path) => ProjectSerializer.Load(path).Pages[0].Title;

        private MainWindow CreateWindow(bool runInBackground = false, AppSettingsStore? settings = null)
        {
            var session = new BackupSession(Profile);
            var window = new MainWindow(settings, null, editor => new AutoBackup(editor, session, runInBackground));
            _sessions.Add(window, session);
            window.Ask = question => throw new AssertFailedException($"Unerwartete Frage: {question}");
            window.ShowError = message => throw new AssertFailedException($"Unerwarteter Fehler: {message}");
            window.ChooseFileToSave = (_, _) => throw new AssertFailedException("Unerwartete Frage nach dem Ziel");
            return window;
        }

        private MainWindow OpenWindow(string path)
        {
            var window = CreateWindow();
            Open(window, path);
            return window;
        }

        /// <summary>Gibt wie Windows nach einem Absturz nur die Dateien frei.</summary>
        private void Crash(MainWindow window) => _sessions[window].Dispose();

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        private static void Open(MainWindow window, string path)
        {
            window.ChooseFileToOpen = () => path;
            Click(window, "Projekt öffnen...");
        }

        private static void Click(MainWindow window, string header) =>
            FindItem(((DockPanel)window.Content).Children.OfType<Menu>().Single(), header)!
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static MenuItem? FindItem(ItemsControl parent, string header) => parent.Items.OfType<MenuItem>()
            .Select(i => i.Header as string == header ? i : FindItem(i, header))
            .FirstOrDefault(i => i != null);

        private static void Rename(MainWindow window, string title)
        {
            var header = (PageTabHeader)((TabItem)window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = title;
            header.FinishEdit();
        }

        /// <summary>Stürzt mit einer gesicherten Änderung ab.</summary>
        private void CrashWithChange(string title, string? path = null)
        {
            var window = path == null ? CreateWindow() : OpenWindow(path);
            Rename(window, title);
            window.Backups!.BackUpNow();
            Crash(window);
        }

        /// <summary>Startet ein Fenster und beantwortet die Fragen nach dem Absturz der Reihe nach.</summary>
        private (MainWindow Window, List<string> Questions) Restart(params MessageBoxResult[] answers)
        {
            var window = CreateWindow();
            var questions = new List<string>();
            window.Ask = question =>
            {
                questions.Add(question);
                return answers[questions.Count - 1];
            };
            window.StartAsync().GetAwaiter().GetResult();
            Assert.HasCount(answers.Length, questions);
            return (window, questions);
        }

        [TestMethod]
        public void Sicherung_ist_eine_vollstaendige_Projektdatei_neben_dem_Projekt()
        {
            var window = OpenWindow(ProjectPath);

            window.Backups!.BackUpNow();
            Assert.AreEqual(File.ReadAllText(ProjectPath), File.ReadAllText(Backup(0)));

            window.Backups.BackUpNow();
            Assert.IsFalse(File.Exists(Backup(1)));

            Rename(window, "geändert");
            window.Backups.BackUpNow();
            Assert.AreEqual(ProjectSerializer.Serialize(Editor(window).ExportProject()), File.ReadAllText(Backup(0)));
            Assert.AreEqual("geändert", TitleOf(Backup(0)));
            Assert.AreEqual("gespeichert", TitleOf(Backup(1)));
            Assert.IsEmpty(ProfileBackups);
        }

        [TestMethod]
        public void Neues_Projekt_wird_erst_mit_Aenderungen_im_Profil_gesichert()
        {
            var window = CreateWindow();
            window.Backups!.BackUpNow();
            Assert.IsEmpty(ProfileBackups);

            Rename(window, "geändert");
            window.Backups.BackUpNow();
            Assert.AreEqual("geändert", TitleOf(ProfileBackups.Single()));

            // Auch der Rückweg zum leeren Projekt ist ein neuer Stand
            Editor(window).Undo();
            window.Backups.BackUpNow();
            Assert.HasCount(2, ProfileBackups);
        }

        [TestMethod]
        public void Erstes_Speichern_entfernt_die_Sicherung_im_Profil()
        {
            var window = CreateWindow();
            Rename(window, "geändert");
            window.Backups!.BackUpNow();
            window.ChooseFileToSave = (name, folder) =>
            {
                Assert.AreEqual("Unbenannt", name);
                Assert.IsNull(folder);
                return Path.Combine(_folder, "Neu.smaho");
            };

            Click(window, "Projekt speichern");
            Assert.IsEmpty(ProfileBackups);

            window.Backups.BackUpNow();
            Assert.IsTrue(File.Exists(Path.Combine(_folder, "Neu.shc0")));
        }

        [TestMethod]
        public void Verwerfen_entfernt_nur_die_Sicherung_im_Profil()
        {
            var window = CreateWindow();
            Rename(window, "geändert");
            window.Backups!.BackUpNow();
            window.Ask = _ => MessageBoxResult.No;

            // Ohne gewählte Datei bleibt das Projekt offen, also auch seine Sicherung
            window.ChooseFileToOpen = () => null;
            Click(window, "Projekt öffnen...");
            Assert.HasCount(1, ProfileBackups);

            Open(window, ProjectPath);
            Assert.IsEmpty(ProfileBackups);

            Rename(window, "verworfen");
            window.Backups.BackUpNow();
            Click(window, "Neues Projekt");
            Assert.AreEqual("verworfen", TitleOf(Backup(0)));
        }

        [TestMethod]
        public void Speichern_unter_sichert_unter_dem_neuen_Namen_weiter()
        {
            var window = OpenWindow(ProjectPath);
            window.Backups!.BackUpNow();
            window.ChooseFileToSave = (_, _) => Path.Combine(_folder, "Kopie.smaho");
            Click(window, "Projekt speichern unter...");
            Rename(window, "Kopie");
            window.Backups.BackUpNow();

            Assert.AreEqual("Kopie", TitleOf(Path.Combine(_folder, "Kopie.shc0")));
            Assert.AreEqual("gespeichert", TitleOf(Backup(0)));
            Assert.IsFalse(File.Exists(Backup(1)));
        }

        [TestMethod]
        public void Beenden_raeumt_Merkdatei_und_Profil_auf_aber_nicht_neben_dem_Projekt()
        {
            var window = CreateWindow();
            Assert.HasCount(1, Markers);
            Rename(window, "geändert");
            window.Backups!.BackUpNow();

            window.Ask = _ => MessageBoxResult.Cancel;
            window.Close();
            Assert.HasCount(1, ProfileBackups);
            Assert.HasCount(1, Markers);

            window.Ask = _ => MessageBoxResult.No;
            window.Close();
            Assert.IsEmpty(ProfileBackups);
            Assert.IsEmpty(Markers);

            var second = OpenWindow(ProjectPath);
            second.Backups!.BackUpNow();
            second.Close();
            Assert.IsTrue(File.Exists(Backup(0)));
            Assert.IsEmpty(Markers);
        }

        [TestMethod]
        public void Geoeffnete_Sicherung_gilt_als_ungespeichert_und_ueberschreibt_keine()
        {
            File.WriteAllText(Backup(3), CreateProject("alt"));
            var window = OpenWindow(Backup(3));
            var editor = Editor(window);

            Assert.IsTrue(editor.IsModified);
            Assert.IsNull(editor.ProjectPath);
            Assert.AreEqual("Hauptsteuerung", editor.ProjectName);
            Assert.AreEqual("Hauptsteuerung* (Sicherung) – SmaHo IDE", editor.WindowTitle);

            window.Backups!.BackUpNow();
            Rename(window, "weiter");
            window.Backups.BackUpNow();
            Assert.HasCount(2, ProfileBackups);
            Assert.HasCount(1, Directory.GetFiles(_folder, "*.shc*"));
            Assert.AreEqual("alt", TitleOf(Backup(3)));

            window.ChooseFileToSave = (name, folder) =>
            {
                Assert.AreEqual("Hauptsteuerung.smaho", name);
                Assert.AreEqual(_folder, folder);
                return Path.Combine(folder!, name);
            };
            Click(window, "Projekt speichern");

            Assert.AreEqual("weiter", TitleOf(ProjectPath));
            Assert.IsFalse(editor.IsModified);
            Assert.AreEqual("Hauptsteuerung – SmaHo IDE", editor.WindowTitle);
            Assert.IsEmpty(ProfileBackups);
        }

        [TestMethod]
        public void Eigene_Sicherung_im_Profil_bleibt_beim_Oeffnen_erhalten()
        {
            var window = CreateWindow();
            Rename(window, "erster");
            window.Backups!.BackUpNow();
            string path = ProfileBackups.Single();
            Rename(window, "zweiter");
            window.Ask = _ => MessageBoxResult.No;

            Open(window, path);

            Assert.AreEqual("erster", TitleOf(path));
            Assert.IsNull(Editor(window).TargetPath);

            window.Close();
            Assert.IsEmpty(ProfileBackups);
        }

        [TestMethod]
        public void Sicherung_ist_kein_Ziel_zum_Speichern()
        {
            var window = OpenWindow(ProjectPath);
            window.Backups!.BackUpNow();
            string before = File.ReadAllText(Backup(0));
            string? error = null;
            window.ShowError = message => error = message;
            window.ChooseFileToSave = (_, _) => Backup(0);
            Rename(window, "geändert");

            Click(window, "Projekt speichern unter...");

            Assert.IsNotNull(error);
            Assert.AreEqual(before, File.ReadAllText(Backup(0)));
            Assert.AreEqual(ProjectPath, Editor(window).ProjectPath);
        }

        [TestMethod]
        public void Dateifilter_bietet_Projekte_und_Sicherungen_an()
        {
            string[] parts = MainWindow.OpenFilter.Split('|');
            Assert.HasCount(6, parts);
            Assert.AreEqual("*.smaho", parts[1]);
            StringAssert.StartsWith(parts[3], "*.shc0;*.shc1;");
            StringAssert.EndsWith(parts[3], ";*.shc9");
        }

        [TestMethod]
        public void Absturz_bietet_die_Sicherung_mit_Name_und_Zeitpunkt_an()
        {
            CrashWithChange("geändert", ProjectPath);
            File.SetLastWriteTime(Backup(0), new DateTime(2026, 12, 24, 18, 5, 9));
            File.SetLastWriteTime(ProjectPath, new DateTime(2026, 12, 24, 17, 0, 0));

            var (window, questions) = Restart(MessageBoxResult.Yes);

            StringAssert.Contains(questions[0], "\"Hauptsteuerung\"");
            StringAssert.Contains(questions[0], "24.12.2026, 18:05:09");
            Assert.DoesNotContain("Achtung", questions[0]);
            var editor = Editor(window);
            Assert.AreEqual("geändert", editor.CurrentPage.Title);
            Assert.IsTrue(editor.IsModified);
            Assert.IsNull(editor.ProjectPath);
            Assert.AreEqual(ProjectPath, editor.TargetPath);
            Assert.AreEqual("gespeichert", TitleOf(ProjectPath));

            // Noch ein Absturz vor der ersten eigenen Sicherung
            Crash(window);
            (window, _) = Restart(MessageBoxResult.Yes);
            Rename(window, "weiter");
            window.Backups!.BackUpNow();
            Assert.AreEqual("geändert", TitleOf(Backup(0)));

            // Danach zählt nur noch die neuere, das ursprüngliche Projekt bleibt das vorgeschlagene Ziel
            Crash(window);
            (window, _) = Restart(MessageBoxResult.Yes);
            Assert.AreEqual("weiter", Editor(window).CurrentPage.Title);
            Assert.AreEqual(ProjectPath, Editor(window).TargetPath);

            window.ChooseFileToSave = (_, _) => ProjectPath;
            Click(window, "Projekt speichern");
            Assert.IsEmpty(ProfileBackups);
            window.Close();
            Assert.IsEmpty(Markers);
            Restart();
        }

        [TestMethod]
        public void Ohne_verlorene_Aenderungen_wird_nichts_angeboten()
        {
            // Unverändert gesichert
            var window = OpenWindow(ProjectPath);
            window.Backups!.BackUpNow();
            Crash(window);
            Restart().Window.Close();

            // Nach der Sicherung gespeichert
            window = OpenWindow(ProjectPath);
            Rename(window, "geändert");
            window.Backups!.BackUpNow();
            Click(window, "Projekt speichern");
            Crash(window);
            Restart().Window.Close();

            // Bewusst verworfen, danach abgestürzt
            window = OpenWindow(ProjectPath);
            Rename(window, "verworfen");
            window.Backups!.BackUpNow();
            window.Ask = _ => MessageBoxResult.No;
            Click(window, "Neues Projekt");
            Crash(window);
            Restart().Window.Close();

            // Bewusst verworfen und beendet
            window = OpenWindow(ProjectPath);
            Rename(window, "verworfen");
            window.Backups!.BackUpNow();
            window.Ask = _ => MessageBoxResult.No;
            window.Close();
            Restart().Window.Close();

            Assert.IsEmpty(Markers);
        }

        [TestMethod]
        public void Woanders_noch_offenes_Projekt_wird_erst_spaeter_angeboten()
        {
            CrashWithChange("geändert", ProjectPath);
            var other = OpenWindow(ProjectPath);

            Restart().Window.Close();

            other.Close();
            Restart(MessageBoxResult.No).Window.Close();
            Restart().Window.Close();
            Assert.AreEqual("geändert", TitleOf(Backup(0)));
        }

        [TestMethod]
        public void Laufendes_Fenster_wird_nicht_angeboten()
        {
            var running = CreateWindow();
            Rename(running, "läuft");
            running.Backups!.BackUpNow();

            Restart();

            Assert.AreEqual("läuft", TitleOf(ProfileBackups.Single()));
        }

        [TestMethod]
        public void Nie_gespeichertes_Projekt_ueberlebt_mehrere_Abstuerze_bis_zum_Verwerfen()
        {
            CrashWithChange("geändert");
            Crash(Restart(MessageBoxResult.Cancel).Window);

            var (window, questions) = Restart(MessageBoxResult.Yes);
            StringAssert.Contains(questions[0], "endgültig gelöscht");
            Assert.AreEqual("geändert", Editor(window).CurrentPage.Title);
            Assert.IsNull(Editor(window).TargetPath);

            Rename(window, "weiter");
            window.Backups!.BackUpNow();
            Assert.HasCount(2, ProfileBackups);
            Crash(window);

            Restart(MessageBoxResult.No).Window.Close();
            Assert.IsEmpty(ProfileBackups);
            Assert.IsEmpty(Markers);
        }

        [TestMethod]
        public void Mehrere_Abstuerze_werden_der_Reihe_nach_angeboten()
        {
            CrashWithChange("neu");
            CrashWithChange("geändert", ProjectPath);
            File.SetLastWriteTime(ProfileBackups.Single(), DateTime.Now.AddHours(-1));

            var (window, questions) = Restart(MessageBoxResult.Yes);
            StringAssert.Contains(questions[0], "\"Hauptsteuerung\"");
            window.Ask = _ => MessageBoxResult.No;
            window.Close();

            Assert.AreEqual("neu", Editor(Restart(MessageBoxResult.Yes).Window).CurrentPage.Title);
        }

        [TestMethod]
        public void Angeboten_wird_der_eigene_Stand_auch_nach_Sicherungen_anderer_Fenster()
        {
            var crashed = OpenWindow(ProjectPath);
            var other = OpenWindow(ProjectPath);
            Rename(crashed, "abgestürzt");
            crashed.Backups!.BackUpNow();
            Rename(other, "anderes");
            other.Backups!.BackUpNow();
            Crash(crashed);
            other.Ask = _ => MessageBoxResult.Yes;
            other.Close();
            File.SetLastWriteTime(ProjectPath, DateTime.Now.AddHours(1));

            var (window, questions) = Restart(MessageBoxResult.Yes);

            Assert.AreEqual("abgestürzt", Editor(window).CurrentPage.Title);
            StringAssert.Contains(questions[0], "danach noch einmal gespeichert");
        }

        [TestMethod]
        public void Nicht_erreichbarer_Projektordner_verwirft_das_Angebot_nicht()
        {
            string folder = Directory.CreateDirectory(Path.Combine(_folder, "Laufwerk")).FullName;
            string path = Path.Combine(folder, "Haus.smaho");
            File.Copy(ProjectPath, path);
            CrashWithChange("geändert", path);

            Directory.Move(folder, folder + "-weg");
            Restart().Window.Close();
            Directory.Move(folder + "-weg", folder);

            Restart(MessageBoxResult.Yes);
        }

        [TestMethod]
        public void Unlesbare_Merkdatei_stoert_den_Start_nicht()
        {
            Directory.CreateDirectory(Path.Combine(Profile, "Sessions"));
            File.WriteAllText(Path.Combine(Profile, "Sessions", "defekt.json"), "{ \"ProjectName\": ");

            Restart().Window.Close();

            Assert.IsEmpty(Markers);
        }

        [TestMethod]
        public void Merkdatei_enthaelt_keine_Projektdaten()
        {
            CrashWithChange("GeheimerTitel", ProjectPath);

            string marker = File.ReadAllText(Markers.Single());

            StringAssert.Contains(marker, "Hauptsteuerung.smaho");
            Assert.DoesNotContain("GeheimerTitel", marker);
            Assert.DoesNotContain("links", marker);
        }

        [TestMethod]
        public void Fehler_erscheint_nur_in_der_Statusleiste_und_wird_spaeter_nachgeholt()
        {
            var window = OpenWindow(ProjectPath);
            window.Backups!.BackUpNow();
            Rename(window, "geändert");
            using (new FileStream(Backup(0), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                window.Backups.BackUpNow();
                Assert.AreEqual(StatusSeverity.Warning, Editor(window).StatusSeverity);
                StringAssert.StartsWith(Editor(window).StatusText, "Automatische Sicherung nicht möglich");
            }

            window.Backups.BackUpNow();
            Assert.AreEqual("geändert", TitleOf(Backup(0)));
            Assert.AreEqual("gespeichert", TitleOf(Backup(1)));
        }

        [TestMethod]
        public void Sicherung_laesst_laufende_Aktionen_und_Auswahl_unberuehrt()
        {
            var window = OpenWindow(ProjectPath);
            var editor = Editor(window);
            editor.CurrentPage.Selection.Clear();
            editor.SelectAll();
            var gate = editor.CurrentPage.Selection.Gates.First();
            var header = (PageTabHeader)((TabItem)window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = "halb getippt";

            window.Backups!.BackUpNow();

            Assert.IsTrue(header.IsEditing);
            Assert.AreSame(gate, editor.CurrentPage.Selection.Gates.First());
            Assert.AreEqual("gespeichert", TitleOf(Backup(0)));
        }

        [TestMethod]
        public void Sicherung_unterbricht_das_Zeichnen_einer_Leitung_nicht()
        {
            var window = OpenWindow(ProjectPath);
            var editor = Editor(window);
            var page = editor.CurrentPage;
            editor.CurrentEditMode = EditMode.Connect;
            var gate = page.Viewport.Canvas.Children.OfType<LogicGateBaseControl>().Last().ViewModel;
            var pin = gate.CurrentPosition + (Vector)gate.Anchors[1];
            page.HandleStartWireDrag(pin);
            page.HandleWireMouseUp(pin);
            page.UpdateConnectHoverAndDrag(pin + new Vector(-60, 100));
            Assert.IsTrue(page.IsOperationRunning);

            window.Backups!.BackUpNow();

            Assert.IsTrue(page.IsOperationRunning);
            Assert.HasCount(1, page.Viewport.Canvas.Children.OfType<Polyline>().ToList());
            Assert.AreEqual("gespeichert", TitleOf(Backup(0)));
        }

        [TestMethod]
        public void Hintergrundbetrieb_haelt_die_Reihenfolge_ein()
        {
            var window = CreateWindow(runInBackground: true);
            Open(window, ProjectPath);
            Rename(window, "geändert");
            window.Backups!.BackUpNow();
            window.Ask = _ => MessageBoxResult.No;

            // Close wartet auf die laufende Sicherung und räumt erst danach auf
            window.Close();

            Assert.AreEqual("geändert", TitleOf(Backup(0)));
            Assert.IsEmpty(Markers);
        }

        [TestMethod]
        public void Einstellung_schaltet_ab_und_bestimmt_den_Abstand()
        {
            var store = new AppSettingsStore(Path.Combine(_folder, "settings.json"));
            var window = CreateWindow(settings: store);
            Assert.IsTrue(window.Backups!.Timer.IsEnabled);
            Assert.AreEqual(TimeSpan.FromMinutes(5), window.Backups.Timer.Interval);

            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.BackupIntervalMinutes = 15;
                return true;
            };
            Click(window, "_Einstellungen...");
            Assert.AreEqual(TimeSpan.FromMinutes(15), window.Backups.Timer.Interval);
            Assert.IsTrue(window.Backups.Timer.IsEnabled);

            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.IsBackupEnabled = false;
                return true;
            };
            Click(window, "_Einstellungen...");
            Assert.IsFalse(window.Backups.Timer.IsEnabled);
            Assert.AreEqual(new BackupSettings { IsEnabled = false, IntervalMinutes = 15 }, store.Load(out _).Backup);

            // Ein neues Projekt schaltet sie nicht wieder ein
            Click(window, "Neues Projekt");
            Assert.IsFalse(window.Backups.Timer.IsEnabled);
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(121)]
        public void Ungueltiger_Abstand_verwirft_nur_diese_Einstellung(int minutes)
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllText(path, $$"""{ "gridDisplay": { "style": "Lines" }, "backup": { "intervalMinutes": {{minutes}} } }""");

            var settings = new AppSettingsStore(path).Load(out bool isDamaged);

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(new BackupSettings(), settings.Backup);
            Assert.AreEqual(GridDisplayStyle.Lines, settings.GridDisplay.Style);
        }

        [TestMethod]
        public void Abstand_ausserhalb_der_Auswahl_bleibt_im_Dialog_erhalten()
        {
            var viewModel = new AppSettingsViewModel(new AppSettings { Backup = new BackupSettings { IntervalMinutes = 7 } });

            Assert.IsTrue(viewModel.BackupIntervals.Any(i => i.Minutes == 7));
            Assert.AreEqual(7, viewModel.ToSettings().Backup.IntervalMinutes);
        }

        [TestMethod]
        public void Fenster_ohne_Angabe_sichert_nicht()
        {
            Assert.IsNull(new MainWindow().Backups);
        }
    }
}
