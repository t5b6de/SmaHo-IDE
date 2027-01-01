using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Programmeinstellungen und Einstellungsdialog. Verwendet nur Dateien in einem eigenen temporären Ordner,
    /// nie die Einstellungen des Benutzers.
    /// </summary>
    [STATestClass]
    public sealed class AppSettingsTests : IDisposable
    {
        private static readonly AppSettings Custom = new()
        {
            Theme = AppTheme.System,
            GridDisplay = new GridDisplaySettings { IsVisible = false, Style = GridDisplayStyle.Lines },
            GateColors = new GateColorSettings { Standard = GateColor.Pink, VirtualIo = GateColor.Gray },
            Controller = new ControllerSettings { Address = "steuerung.test", Port = 1234 },
            NewProject = new ProjectSettings { GridStepMillimeters = 5 }
        };

        private readonly string _folder = Path.Combine(Path.GetTempPath(), $"smaho-test-{Guid.NewGuid():N}");
        private string FilePath => Path.Combine(_folder, "SmaHo", "settings.json");
        private AppSettingsStore Store => new(FilePath);

        public void Dispose()
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        private void WriteFile(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, content);
        }

        private static void ClickSettings(MainWindow window) =>
            window.SettingsMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject =>
            Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i))
                .SelectMany(child => child is T match ? [match] : FindAll<T>(child));

        [TestMethod]
        public void Speichern_und_Laden_erhaelt_alle_Werte()
        {
            Store.Save(Custom);
            Assert.AreEqual(Custom, Store.Load(out bool isDamaged));
            Assert.IsFalse(isDamaged);

            Store.Save(new AppSettings());
            Assert.AreEqual(new AppSettings(), Store.Load(out _));
        }

        [TestMethod]
        public void Fehlende_Datei_ergibt_Standardwerte_und_legt_nichts_an()
        {
            Assert.AreEqual(new AppSettings(), Store.Load(out bool isDamaged));

            Assert.IsFalse(isDamaged);
            Assert.IsFalse(Directory.Exists(_folder));
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("kein JSON")]
        [DataRow("null")]
        [DataRow("[]")]
        [DataRow("{ \"gridDisplay\": ")]
        [DataRow("{ \"gridDisplay\": null }")]
        [DataRow("{ \"newProject\": null }")]
        [DataRow("{ \"controller\": null }")]
        [DataRow("{ \"gateColors\": null }")]
        [DataRow("{ \"gateColors\": { \"delay\": \"Kariert\" } }")]
        [DataRow("{ \"gridDisplay\": { \"style\": \"Kreise\" } }")]
        [DataRow("{ \"gridDisplay\": { \"isVisible\": \"ja\" } }")]
        public void Defekte_Datei_ergibt_Standardwerte_und_bleibt_unveraendert(string content)
        {
            WriteFile(content);

            Assert.AreEqual(new AppSettings(), Store.Load(out bool isDamaged));

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(content, File.ReadAllText(FilePath));
        }

        [TestMethod]
        [DataRow("0")]
        [DataRow("-2.5")]
        [DataRow("0.03")]
        [DataRow("1e999")]
        public void Ungueltiges_Rastermass_verwirft_nur_die_Vorgaben(string step)
        {
            WriteFile($$"""{ "gridDisplay": { "style": "Lines" }, "newProject": { "gridStepMillimeters": {{step}} } }""");

            var settings = Store.Load(out bool isDamaged);

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(GridDisplayStyle.Lines, settings.GridDisplay.Style);
            Assert.AreEqual(new ProjectSettings(), settings.NewProject);
        }

        [TestMethod]
        [DataRow("\"port\": 0")]
        [DataRow("\"port\": 65536")]
        [DataRow("\"address\": null")]
        [DataRow("\"address\": \"192.0.2.1:8234\"")]
        public void Ungueltige_Steuerung_verwirft_nur_diese_Angaben(string content)
        {
            WriteFile($$"""{ "gridDisplay": { "style": "Lines" }, "controller": { {{content}} } }""");

            var settings = Store.Load(out bool isDamaged);

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(GridDisplayStyle.Lines, settings.GridDisplay.Style);
            Assert.AreEqual(new ControllerSettings { Address = "", Port = 8234 }, settings.Controller);
        }

        [TestMethod]
        [DataRow("192.0.2.1", "8234", "192.0.2.1", 8234)]
        [DataRow("  steuerung.test ", "1", "steuerung.test", 1)]
        [DataRow("::1", "65535", "::1", 65535)]
        [DataRow("", "8234", "", 8234)]
        [DataRow("192.0.2.1:8234", "8234", null, 0)]
        [DataRow("meine Steuerung", "8234", null, 0)]
        [DataRow("192.0.2.1", "", null, 0)]
        [DataRow("192.0.2.1", "0", null, 0)]
        [DataRow("192.0.2.1", "65536", null, 0)]
        [DataRow("192.0.2.1", "abc", null, 0)]
        public void Adresse_und_Port_werden_im_Dialog_geprueft(string address, string port, string? savedAddress, int savedPort)
        {
            var viewModel = new SettingsDialogViewModel(Custom, new ProjectSettings());
            var dialog = new SettingsDialog(viewModel);
            var content = (FrameworkElement)dialog.Content;
            content.Measure(new Size(440, 900));
            content.Arrange(new Rect(0, 0, 440, 900));
            content.UpdateLayout();
            Assert.AreEqual("steuerung.test", dialog.AppView.ControllerAddressBox.Text);
            Assert.AreEqual("1234", dialog.AppView.ControllerPortBox.Text);

            dialog.AppView.ControllerAddressBox.Text = address;
            dialog.AppView.ControllerPortBox.Text = port;

            bool isValid = savedAddress != null;
            Assert.AreEqual(isValid, dialog.OkButton.IsEnabled);
            Assert.AreEqual(isValid ? Visibility.Collapsed : Visibility.Visible, dialog.AppView.ControllerErrorLabel.Visibility);
            Assert.AreEqual(
                isValid ? new ControllerSettings { Address = savedAddress!, Port = savedPort } : Custom.Controller,
                viewModel.App.ToSettings().Controller);
        }

        [TestMethod]
        public void Fehlende_und_unbekannte_Angaben_sind_kein_Fehler()
        {
            WriteFile("""{ "gridDisplay": { "isVisible": false }, "sprache": "de" }""");

            var settings = Store.Load(out bool isDamaged);

            Assert.IsFalse(isDamaged);
            Assert.AreEqual(new AppSettings { GridDisplay = new GridDisplaySettings { IsVisible = false } }, settings);
        }

        [TestMethod]
        public void Gesperrte_Datei_ergibt_Standardwerte()
        {
            Store.Save(Custom);
            using var locked = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            Assert.AreEqual(new AppSettings(), Store.Load(out bool isDamaged));
            Assert.IsTrue(isDamaged);
        }

        [TestMethod]
        public void Fenster_startet_mit_defekter_Datei_und_weist_darauf_hin()
        {
            WriteFile("defekt");

            var editor = Editor(new MainWindow(Store));

            Assert.AreEqual(new AppSettings(), editor.AppSettings);
            Assert.AreEqual(StatusSeverity.Warning, editor.StatusSeverity);
        }

        [TestMethod]
        public void Vorgaben_gelten_fuer_neue_aber_nicht_fuer_vorhandene_Projekte()
        {
            var editor = new SchematicEditor(new TabControl(), Custom);
            Assert.AreEqual(5, editor.GridStepMillimeters);
            Assert.IsFalse(editor.IsModified);

            editor.LoadProject(ProjectDocument.CreateEmpty());
            Assert.AreEqual(2.5, editor.GridStepMillimeters);

            editor.ApplyAppSettings(Custom with { NewProject = new ProjectSettings { GridStepMillimeters = 10 } });
            Assert.AreEqual(2.5, editor.GridStepMillimeters);

            editor.NewProject();
            Assert.AreEqual(10, editor.GridStepMillimeters);
            Assert.IsFalse(editor.IsModified);

            // Das Projekt arbeitet auf einer Kopie
            editor.GridStepMillimeters = 1.25;
            Assert.AreEqual(10, editor.AppSettings.NewProject.GridStepMillimeters);
        }

        [TestMethod]
        public void Ohne_Einstellungsdatei_gelten_die_Standardwerte()
        {
            Assert.AreEqual(new AppSettings(), Editor(new MainWindow()).AppSettings);
            Assert.AreEqual(new AppSettings(), new SchematicEditor(new TabControl()).AppSettings);
        }

        [TestMethod]
        public void Dialog_uebernimmt_und_speichert_beide_Bereiche()
        {
            var window = new MainWindow(Store);
            var editor = Editor(window);
            window.ShowSettingsDialog = dialog =>
            {
                Assert.AreEqual(2.5, dialog.Project.GridStepMillimeters);
                dialog.Project.GridStepMillimeters = 1.25;
                dialog.App.GridStyle = GridDisplayStyle.Lines;
                dialog.App.StandardGateColor.Color = GateColor.Turquoise;
                dialog.App.NewProject.GridStepMillimeters = 10;
                return true;
            };

            ClickSettings(window);

            Assert.AreEqual(new GateColorSettings { Standard = GateColor.Turquoise }, Store.Load(out _).GateColors);
            Assert.AreEqual(1.25, editor.GridStepMillimeters);
            Assert.IsTrue(editor.IsModified);
            Assert.IsFalse(editor.CanUndo);
            Assert.AreEqual(GridDisplayStyle.Lines, editor.CurrentPage.Viewport.GridLayer.DisplayStyle);
            Assert.AreEqual(editor.AppSettings, Store.Load(out _));
            Assert.AreEqual(10, Store.Load(out _).NewProject.GridStepMillimeters);
        }

        [TestMethod]
        public void Design_gilt_ab_dem_Start_und_sofort_nach_dem_Dialog()
        {
            Store.Save(new AppSettings { Theme = AppTheme.Dark });
            var resources = new ResourceDictionary();
            var theme = new ThemeSwitcher(resources, () => false, () => false);
            var window = new MainWindow(Store, theme: theme);
            Assert.IsTrue(theme.IsDark);
            Assert.HasCount(1, resources.MergedDictionaries);

            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.Theme = AppTheme.Light;
                return true;
            };
            ClickSettings(window);

            Assert.IsEmpty(resources.MergedDictionaries);
            Assert.AreEqual(AppTheme.Light, Store.Load(out _).Theme);
            Assert.IsFalse(Editor(window).IsModified);
        }

        [TestMethod]
        public void Abbrechen_aendert_und_speichert_nichts()
        {
            var window = new MainWindow(Store);
            var editor = Editor(window);
            window.ShowSettingsDialog = dialog =>
            {
                dialog.Project.GridStepMillimeters = 1.25;
                dialog.App.IsGridVisible = false;
                return false;
            };

            ClickSettings(window);

            Assert.AreEqual(new AppSettings(), editor.AppSettings);
            Assert.IsFalse(editor.IsModified);
            Assert.IsFalse(File.Exists(FilePath));
        }

        [TestMethod]
        public void Programmeinstellungen_aendern_das_Projekt_nicht()
        {
            var window = new MainWindow(Store);
            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.IsGridVisible = false;
                dialog.App.NewProject.GridStepMillimeters = 10;
                return true;
            };

            ClickSettings(window);

            Assert.IsFalse(Editor(window).IsModified);
            Assert.AreEqual(2.5, Editor(window).GridStepMillimeters);
        }

        [TestMethod]
        public void Rastermenue_und_Dialog_zeigen_denselben_Wert()
        {
            var window = new MainWindow();
            double? shown = null;
            window.ShowSettingsDialog = dialog =>
            {
                shown = dialog.Project.GridStepMillimeters;
                dialog.Project.GridStepMillimeters = 10;
                return true;
            };

            window.GridMenu.Items.OfType<MenuItem>().Single(i => i.Tag is 5.0).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            ClickSettings(window);
            Assert.AreEqual(5, shown);

            window.GridMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            Assert.AreEqual(10.0, window.GridMenu.Items.OfType<MenuItem>().Single(i => i.IsChecked).Tag);
        }

        [TestMethod]
        public void Rastermass_ausserhalb_der_Auswahl_bleibt_im_Dialog_erhalten()
        {
            var viewModel = new ProjectSettingsViewModel(new ProjectSettings { GridStepMillimeters = 0.1 });

            Assert.IsTrue(viewModel.GridSteps.Any(s => s.Millimeters == 0.1));
            Assert.AreEqual(0.1, viewModel.ToSettings().GridStepMillimeters);
        }

        [TestMethod]
        public void Dialogfelder_zeigen_und_aendern_die_Werte()
        {
            var viewModel = new SettingsDialogViewModel(Custom, new ProjectSettings { GridStepMillimeters = 1.25 });
            var dialog = new SettingsDialog(viewModel);
            var content = (FrameworkElement)dialog.Content;
            void Layout()
            {
                content.Measure(new Size(440, 700));
                content.Arrange(new Rect(0, 0, 440, 700));
                content.UpdateLayout();
            }

            Layout();
            Assert.IsFalse(dialog.AppView.GridVisibleBox.IsChecked);
            Assert.IsTrue(dialog.AppView.LinesButton.IsChecked);
            Assert.AreEqual(AppTheme.System, dialog.AppView.ThemeBox.SelectedValue);
            CollectionAssert.AreEqual(Enum.GetValues<AppTheme>(), AppSettingsViewModel.Themes.Select(t => t.Theme).ToArray());
            dialog.AppView.ThemeBox.SelectedValue = AppTheme.Dark;
            Assert.AreEqual(AppTheme.Dark, viewModel.App.ToSettings().Theme);
            dialog.AppView.GridVisibleBox.IsChecked = true;
            dialog.AppView.DotsButton.IsChecked = true;

            var colorBoxes = FindAll<ComboBox>(dialog.AppView.GateColorList).ToList();
            CollectionAssert.AreEqual(
                new[] { GateColor.Pink, GateColor.Blue, GateColor.Green, GateColor.Gray }, colorBoxes.Select(b => (GateColor)b.SelectedValue).ToArray());
            colorBoxes[2].SelectedValue = GateColor.Red;
            Assert.AreEqual(Custom.GateColors with { Mds = GateColor.Red }, viewModel.App.ToSettings().GateColors);
            dialog.AppView.ResetGateColorsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.AreEqual(GateColor.Green, colorBoxes[2].SelectedValue);
            Assert.AreEqual(new GateColorSettings(), viewModel.App.ToSettings().GateColors);

            dialog.Areas.SelectedIndex = 1;
            Layout();
            Assert.AreEqual(1.25, dialog.ProjectView.GridStepBox.SelectedValue);
            dialog.ProjectView.GridStepBox.SelectedValue = 10.0;

            Assert.AreEqual(new GridDisplaySettings { IsVisible = true, Style = GridDisplayStyle.Dots }, viewModel.App.ToSettings().GridDisplay);
            Assert.AreEqual(5, viewModel.App.ToSettings().NewProject.GridStepMillimeters);
            Assert.AreEqual(10, viewModel.Project.ToSettings().GridStepMillimeters);
        }
    }
}
