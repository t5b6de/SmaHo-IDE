using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Dialogs;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Umschalten zwischen hellem und dunklem Design. Statt der App bekommt das jeweilige Fenster das Verzeichnis.</summary>
    [STATestClass]
    public class ThemeSwitcherTests
    {
        /// <summary>Ohne App ist die Schreibweise der Adressen von XAML-Dateien sonst noch nicht angemeldet.</summary>
        public ThemeSwitcherTests() => _ = System.Windows.Application.Current;

        private static ThemeSwitcher For(FrameworkElement root) => new(root.Resources, () => true, () => false);

        private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void Show(Window window, Action test)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -10000;
            window.ShowActivated = false;
            if (window is MainWindow main)
                main.Ask = _ => MessageBoxResult.No;
            window.Show();
            try
            {
                Pump();
                test();
            }
            finally
            {
                window.Close();
            }
        }

        private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject =>
            Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i))
                .SelectMany(child => (child is T match ? new[] { match } : []).Concat(FindAll<T>(child)));

        private static void PressEnter(Window window) => ((UIElement)FocusManager.GetFocusedElement(window)).RaiseEvent(
            new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        private static Color GetColor(Brush brush) => ((SolidColorBrush)brush).Color;

        [TestMethod]
        [DataRow(AppTheme.Light, false, false, false)]
        [DataRow(AppTheme.Light, true, false, false)]
        [DataRow(AppTheme.Dark, false, false, true)]
        [DataRow(AppTheme.Dark, true, false, true)]
        [DataRow(AppTheme.System, false, false, false)]
        [DataRow(AppTheme.System, true, false, true)]
        [DataRow(AppTheme.Dark, false, true, false)]
        [DataRow(AppTheme.System, true, true, false)]
        public void Einstellung_und_Windows_bestimmen_das_Design(AppTheme theme, bool isSystemDark, bool isHighContrast, bool isDark)
        {
            var resources = new ResourceDictionary();
            var switcher = new ThemeSwitcher(resources, () => isSystemDark, () => isHighContrast);

            switcher.Apply(theme);

            Assert.AreEqual(isDark, switcher.IsDark);
            Assert.HasCount(isDark ? 1 : 0, resources.MergedDictionaries);
        }

        [TestMethod]
        public void Folgt_Windows_waehrend_der_Laufzeit()
        {
            bool isSystemDark = false, isHighContrast = false;
            var resources = new ResourceDictionary();
            var switcher = new ThemeSwitcher(resources, () => isSystemDark, () => isHighContrast);
            void AssertAfterChange(bool isDark)
            {
                switcher.Refresh();
                switcher.Refresh();
                Assert.AreEqual(isDark, switcher.IsDark);
                Assert.HasCount(isDark ? 1 : 0, resources.MergedDictionaries);
            }

            switcher.Apply(AppTheme.System);
            AssertAfterChange(false);
            isSystemDark = true;
            AssertAfterChange(true);
            isHighContrast = true;
            AssertAfterChange(false);
            isHighContrast = false;
            AssertAfterChange(true);

            // Eine feste Wahl hängt nicht mehr von Windows ab
            switcher.Apply(AppTheme.Dark);
            isSystemDark = false;
            AssertAfterChange(true);
            switcher.Apply(AppTheme.Light);
            isSystemDark = true;
            AssertAfterChange(false);
        }

        [TestMethod]
        public void Projekt_Verlauf_und_Auswahl_bleiben()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            Show(window, () =>
            {
                editor.LoadProject(ColorSchemeTests.CreateSample());
                editor.SelectAll();
                editor.DeleteSelection();
                editor.Undo();
                editor.SelectAll();
                Pump();
                var page = editor.CurrentPage;
                string project = ProjectSerializer.Serialize(editor.ExportProject());
                string? redo = editor.RedoText;
                bool isModified = editor.IsModified;
                string status = editor.StatusText;

                var theme = For(window);
                foreach (var design in new[] { AppTheme.Dark, AppTheme.Light, AppTheme.System })
                {
                    theme.Apply(design);
                    Pump();

                    Assert.AreSame(page, editor.CurrentPage);
                    Assert.AreEqual(project, ProjectSerializer.Serialize(editor.ExportProject()));
                    Assert.AreEqual(isModified, editor.IsModified);
                    Assert.IsTrue(editor.CanRedo);
                    Assert.IsFalse(editor.CanUndo);
                    Assert.AreEqual(redo, editor.RedoText);
                    Assert.AreEqual(status, editor.StatusText);
                }

                // Die Auswahl gilt noch: Löschen entfernt alles
                editor.DeleteSelection();
                Assert.IsEmpty(editor.ExportProject().Pages[0].Gates);
            });
        }

        [TestMethod]
        public void Laufendes_Umbenennen_geht_weiter()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            Show(window, () =>
            {
                var header = FindAll<PageTabHeader>(window).First();
                header.BeginEdit();
                header.TitleBox.Text = "Halb fertig";
                header.TitleBox.Select(2, 3);
                Pump();
                Assert.AreSame(header.TitleBox, Keyboard.FocusedElement);

                var theme = For(window);
                foreach (var design in new[] { AppTheme.Dark, AppTheme.Light })
                {
                    theme.Apply(design);
                    Pump();

                    Assert.IsTrue(header.IsEditing, design.ToString());
                    Assert.IsTrue(header.TitleBox.IsVisible);
                    Assert.AreSame(header.TitleBox, Keyboard.FocusedElement);
                    Assert.AreEqual("Halb fertig", header.TitleBox.Text);
                    Assert.AreEqual("lb ", header.TitleBox.SelectedText);
                }

                editor.HandleEscape();
            });
        }

        [TestMethod]
        public void Laufendes_Ziehen_eines_Reiters_geht_weiter()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            Show(window, () =>
            {
                editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "A" }, new PageDocument { Title = "B" }] });
                Pump();
                var tabs = window.PagesTabControl;
                var tab = (TabItem)tabs.Items[0];
                var header = (PageTabHeader)tab.Header;
                Assert.IsTrue(header.CaptureMouse());
                editor.TabDrag.Press(tab, new Point(10, 10));
                editor.TabDrag.MoveTo(new Point(30, 10));

                For(window).Apply(AppTheme.Dark);
                Pump();

                Assert.IsTrue(editor.TabDrag.IsDragging);
                Assert.IsTrue(header.IsMouseCaptured);
                editor.TabDrag.Cancel();
                header.ReleaseMouseCapture();
            });
        }

        [TestMethod]
        public void Laufende_Leitung_geht_weiter()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            Show(window, () =>
            {
                editor.LoadProject(ColorSchemeTests.CreateSample());
                editor.CurrentEditMode = EditMode.Connect;
                var page = editor.CurrentPage;
                var gates = page.Export().Gates;
                var from = gates.Single(g => g.Type == GateType.TFlipFlop);
                page.HandleStartWireDrag(new Point(from.X + 80, from.Y + 40));
                page.UpdateConnectHoverAndDrag(new Point(from.X + 115, from.Y + 120));
                Pump();

                For(window).Apply(AppTheme.Dark);
                Pump();

                var preview = ((SolidColorBrush)ColorSchemeTests.LoadScheme("DarkScheme")[SchemeColors.ActionPreview]).Color;
                Assert.Contains(preview, ColorSchemeTests.GetVisualColors(page.Viewport.Canvas).ToList());
                editor.HandleEscape();
            });
        }

        [TestMethod]
        public void Eingabe_in_offenen_Dialogen_geht_weiter()
        {
            var overview = new SchematicEditor(new TabControl()).CreateIoOverview();
            var names = new IoOverviewDialog(overview);
            Show(names, () =>
            {
                names.SearchBox.Focus();
                PressEnter(names);
                PressEnter(names);
                TextBox Focused() => (TextBox)Keyboard.FocusedElement;
                Focused().Text = "Flur";
                Focused().Select(1, 2);
                var theme = For(names);
                foreach (var design in new[] { AppTheme.Dark, AppTheme.Light })
                {
                    theme.Apply(design);
                    Pump();

                    // Die Zeilen entstehen neu, die Eingabe steht trotzdem noch in derselben
                    Assert.AreSame(overview.Rows[1], Focused().DataContext);
                    Assert.AreEqual("Flur", Focused().Text);
                    Assert.AreEqual("lu", Focused().SelectedText);
                }

                // Esc kennt noch den Namen vor der Eingabe
                Focused().RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(names)!, 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Assert.AreEqual("", overview.Rows[1].Name);
            });

            var settings = new SettingsDialog(new SettingsDialogViewModel(new AppSettings(), new ProjectSettings()));
            Show(settings, () =>
            {
                settings.AppView.GridVisibleBox.Focus();
                var theme = For(settings);
                foreach (var design in new[] { AppTheme.Dark, AppTheme.Light })
                {
                    theme.Apply(design);
                    Pump();
                    Assert.AreSame(settings.AppView.GridVisibleBox, Keyboard.FocusedElement);
                }
            });
        }

        [TestMethod]
        public void Gewaehlte_Gatterfarbe_bleibt_und_wechselt_nur_den_Ton()
        {
            var tabs = new TabControl();
            var editor = new SchematicEditor(tabs, new AppSettings { GateColors = new GateColorSettings { Standard = GateColor.Turquoise } });
            var theme = For(new Border { Child = tabs });
            foreach (var (design, scheme) in new[] { (AppTheme.Dark, "DarkScheme"), (AppTheme.Light, "LightScheme"), (AppTheme.Dark, "DarkScheme") })
            {
                theme.Apply(design);
                Pump();

                var expected = ColorSchemeTests.LoadScheme(scheme);
                Color Shown(ResourceKey key) => GetColor((Brush)editor.CurrentPage.Viewport.FindResource(key));
                Assert.AreEqual(GetColor((Brush)expected[SchemeColors.GateColorTurquoise]), Shown(SchemeColors.GateBodyStandard));
                Assert.AreEqual(GetColor((Brush)expected[SchemeColors.GateBodyDelay]), Shown(SchemeColors.GateBodyDelay));
                Assert.AreEqual(GateColor.Turquoise, editor.AppSettings.GateColors.Standard);
            }
        }

        [TestMethod]
        public void Alle_Fenster_werden_dunkel_und_wieder_hell()
        {
            var editor = new SchematicEditor(new TabControl());
            Func<Window>[] windows =
            [
                () => new MainWindow(),
                () => new AboutDialog(),
                () => new HelpWindow(),
                () => new IoOverviewDialog(editor.CreateIoOverview()),
                () => new SettingsDialog(new SettingsDialogViewModel(new AppSettings(), new ProjectSettings())),
                () => new GateSettingsDialog(new TextSettingsViewModel(new TextDocument { Text = "Hinweis" })),
                () => new PrintPreviewDialog(new PrintViewModel(editor.CreatePrintSource()!, new PrintSettings(), PrintTarget.Pdf, new FakePrintOutput(), new DateTime(2026, 3, 9)))
            ];

            // Ein neues Fenster braucht den Stil, sonst bleiben Hintergrund und Titelleiste hell
            Assert.HasCount(typeof(MainWindow).Assembly.GetTypes().Count(t => t.IsSubclassOf(typeof(Window))), windows);
            foreach (var create in windows)
            {
                var window = create();
                string name = window.GetType().Name;
                var light = window.Background;
                var theme = For(window);
                theme.Apply(AppTheme.Dark);
                Assert.AreSame(window.FindResource(ControlKeys.WindowBackground), window.Background, name);
                Assert.IsTrue(WindowFrame.GetIsDark(window), name);

                theme.Apply(AppTheme.Light);
                Assert.AreEqual(light?.ToString(), window.Background?.ToString(), name);
                Assert.IsFalse(WindowFrame.GetIsDark(window), name);
            }
        }

        [TestMethod]
        public void Tabelle_bleibt_im_dunklen_Design_virtualisiert_und_per_Tastatur_bedienbar()
        {
            var overview = new SchematicEditor(new TabControl()).CreateIoOverview();
            var dialog = new IoOverviewDialog(overview);
            For(dialog).Apply(AppTheme.Dark);
            Show(dialog, () =>
            {
                dialog.SearchBox.Focus();
                foreach (var row in overview.Rows.Take(300))
                {
                    PressEnter(dialog);
                    Assert.AreSame(row, ((TextBox)FocusManager.GetFocusedElement(dialog)).DataContext);
                }

                Pump();
                Assert.IsLessThan(300, FindAll<ListViewItem>(dialog.PortList).Count());
            });
        }

        [TestMethod]
        public void Dunkle_Elemente_sind_so_gross_wie_helle()
        {
            var panel = new StackPanel { Width = 300 };
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Eins", Content = "Inhalt" });
            tabs.Items.Add(new TabItem { Header = "Zwei" });
            UIElement[] elements =
            [
                new Button { Content = "Knopf" }, new ToggleButton { Content = "Knopf" }, new CheckBox { Content = "Haken" },
                new RadioButton { Content = "Option" }, new TextBox { Text = "Text" }, new ComboBox { ItemsSource = new[] { "Eins" }, SelectedIndex = 0 },
                new ListBox { ItemsSource = new[] { "Eins", "Zwei" } }, new GroupBox { Header = "Gruppe", Content = "Inhalt" }, tabs,
                new ScrollBar { Height = 80 }, new ScrollBar { Orientation = Orientation.Horizontal }, new Menu { Items = { new MenuItem { Header = "Datei" } } }
            ];
            foreach (var element in elements)
                panel.Children.Add(element);
            var window = new Window { Content = panel, SizeToContent = SizeToContent.WidthAndHeight };
            Show(window, () =>
            {
                var light = elements.Select(e => e.RenderSize).ToArray();
                For(window).Apply(AppTheme.Dark);
                Pump();
                CollectionAssert.AreEqual(light, elements.Select(e => e.RenderSize).ToArray());
            });
        }
    }
}
