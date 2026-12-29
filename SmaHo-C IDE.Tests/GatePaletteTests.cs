using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Symbols;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Gatter-Leiste: Inhalt, Platzieren per Klick, Tastatur und Ziehen, Hervorhebung und Einstellungen.</summary>
    [STATestClass]
    public sealed class GatePaletteTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), $"smaho-test-{Guid.NewGuid():N}");
        private readonly List<HwndSource> _sources = [];
        private string FilePath => Path.Combine(_folder, "settings.json");
        private AppSettingsStore Store => new(FilePath);

        public void Dispose()
        {
            foreach (var source in _sources)
                source.Dispose();
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        /// <summary>Fenster mit angeordnetem Inhalt, aber ohne es anzuzeigen.</summary>
        private static MainWindow CreateWindow(AppSettingsStore? store = null)
        {
            var window = new MainWindow(store);
            Layout(window);
            return window;
        }

        private static void Layout(MainWindow window)
        {
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1200, 800));
            content.Arrange(new Rect(0, 0, 1200, 800));
            content.UpdateLayout();
        }

        /// <summary>
        /// Verlegt den Fensterinhalt samt Tastenkürzeln in ein unsichtbares Fenster, das den Tastaturfokus haben kann.
        /// </summary>
        private HwndSource Host(MainWindow window)
        {
            var content = (FrameworkElement)window.Content;
            var editor = window.DataContext;
            window.Content = null;
            var root = new Border { Child = content, DataContext = editor };
            var handler = typeof(MainWindow).GetMethod("Window_PreviewKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            root.PreviewKeyDown += handler.CreateDelegate<KeyEventHandler>(window);

            var source = new HwndSource(new HwndSourceParameters("Test", 1200, 800) { WindowStyle = 0 }) { RootVisual = root };
            _sources.Add(source);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            return source;
        }

        private static void PressKey(HwndSource source, Key key)
        {
            var focused = (UIElement)Keyboard.FocusedElement;
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            focused.RaiseEvent(args);
            if (args.Handled)
                return;

            KeyboardState.ReleaseAllForWpf();
            focused.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        }

        private static GatePaletteEntryViewModel Entry(SchematicEditor editor, GateType type) =>
            editor.Palette.Groups.SelectMany(g => g.Entries).Single(e => e.Type == type);

        private static List<GateType> ActiveTypes(SchematicEditor editor) =>
            editor.Palette.Groups.SelectMany(g => g.Entries).Where(e => e.IsActive).Select(e => e.Type).ToList();

        private static TreeViewItem GroupItem(MainWindow window, int group) =>
            (TreeViewItem)window.PalettePanel.Tree.ItemContainerGenerator.ContainerFromIndex(group);

        private static TreeViewItem EntryItem(MainWindow window, int group, int entry) =>
            (TreeViewItem)GroupItem(window, group).ItemContainerGenerator.ContainerFromIndex(entry);

        private static void Click(MainWindow window, GateType type)
        {
            window.PalettePanel.Press(Entry(Editor(window), type), new Point(50, 50));
            window.PalettePanel.MovePressed(new Point(51, 51));
            window.PalettePanel.Release();
        }

        private static void DragOut(MainWindow window, GateType type)
        {
            window.PalettePanel.Press(Entry(Editor(window), type), new Point(50, 50));
            window.PalettePanel.MovePressed(new Point(80, 50));
            window.PalettePanel.Release();
        }

        private static void ClickAddGateButton(MainWindow window) =>
            typeof(ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window.AddGateButton, null);

        /// <summary>Löst ein Ziehen-Ereignis aus. WPF bietet dafür keinen öffentlichen Konstruktor.</summary>
        private static DragDropEffects RaiseDrag(UIElement target, RoutedEvent routedEvent, Point position)
        {
            var args = (DragEventArgs)typeof(DragEventArgs)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
                .Invoke([new DataObject("Test", "Test"), DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy, target, position]);
            args.RoutedEvent = routedEvent;
            target.RaiseEvent(args);
            return args.Effects;
        }

        private static List<LogicGateBaseControl> Controls(SchematicEditor editor) =>
            editor.CurrentPage.Viewport.Canvas.Children.OfType<LogicGateBaseControl>().ToList();

        private static void LoadOneGate(SchematicEditor editor) => editor.LoadProject(new ProjectDocument
        {
            Pages = [new PageDocument { Title = "Bad", Gates = [new GateDocument { Type = GateType.And, Id = 0, X = 100, Y = 100 }] }]
        });

        [TestMethod]
        public void Jeder_Gattertyp_kommt_genau_einmal_vor()
        {
            var expected = Enum.GetValues<GateType>().Where(t => t != GateType.None).ToList();
            var types = GatePalette.Groups.SelectMany(g => g.Types).ToList();

            CollectionAssert.AreEquivalent(expected, types);
            CollectionAssert.AreEqual(types,
                new GatePaletteViewModel(new GatePaletteSettings()).Groups.SelectMany(g => g.Entries)
                    .Where(e => e.Annotation == null).Select(e => e.Type).ToList());
        }

        [TestMethod]
        public void Beschriftungen_haben_eine_eigene_Gruppe()
        {
            var group = new GatePaletteViewModel(new GatePaletteSettings()).Groups[^1];

            Assert.AreEqual("Beschriftung", group.Title);
            CollectionAssert.AreEqual(new[] { "Text", "Rahmen" }, group.Entries.Select(e => e.Name).ToList());
            Assert.IsTrue(group.Entries.All(e => e.Type == GateType.None && e.ToolTip.Length > 0));
            Assert.AreEqual(1, GatePalette.Groups.Count(g => g.Annotations.Count > 0));
        }

        [TestMethod]
        public void Jede_Gruppe_hat_einen_eigenen_Schluessel()
        {
            var keys = GatePalette.Groups.Select(g => g.Key).ToList();

            Assert.HasCount(keys.Count, keys.Distinct());
            Assert.IsTrue(keys.All(k => int.PopCount((int)k) == 1));
            Assert.AreEqual(GatePaletteGroups.All, keys.Aggregate((a, b) => a | b));
        }

        [TestMethod]
        public void Eintraege_haben_Namen_Tooltip_und_Symbol()
        {
            foreach (var type in GatePalette.Groups.SelectMany(g => g.Types))
            {
                var entry = new GatePaletteEntryViewModel(type);
                Assert.AreEqual(GateTypeInfo.GetDisplayName(type), entry.Name);
                Assert.AreNotEqual(string.Empty, entry.ToolTip);
                Assert.IsFalse(GateTypeIcon.GetDrawing(type, Brushes.Black, Brushes.White)!.Bounds.IsEmpty);
            }

            StringAssert.Contains(GateTypeInfo.GetToolTip(GateType.SignalSource), "Signal für andere Zeichnungen bereitstellen");
            StringAssert.Contains(GateTypeInfo.GetToolTip(GateType.SignalTarget), "Signal einer anderen Zeichnung abgreifen");
        }

        [TestMethod]
        public void Baum_zeigt_alle_Gruppen_und_Eintraege()
        {
            var window = CreateWindow();

            for (int g = 0; g < GatePalette.Groups.Count; g++)
            {
                Assert.AreSame(Editor(window).Palette.Groups[g], GroupItem(window, g).DataContext);
                for (int i = 0; i < Editor(window).Palette.Groups[g].Entries.Count; i++)
                    Assert.IsGreaterThan(0, EntryItem(window, g, i).ActualHeight);
            }
        }

        [TestMethod]
        public void Klick_startet_das_Platzieren_und_hebt_nur_diesen_Typ_hervor()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            Assert.IsEmpty(ActiveTypes(editor));

            Click(window, GateType.Xor);
            Assert.AreEqual(EditMode.AddGate, editor.CurrentEditMode);
            CollectionAssert.AreEqual(new[] { GateType.Xor }, ActiveTypes(editor));

            Click(window, GateType.DelayOn);
            CollectionAssert.AreEqual(new[] { GateType.DelayOn }, ActiveTypes(editor));
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Text_und_Rahmen_werden_beim_Platzieren_hervorgehoben()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var entries = editor.Palette.Groups[^1].Entries;

            foreach (var (entry, mode) in new[] { (entries[0], EditMode.AddText), (entries[1], EditMode.AddFrame) })
            {
                window.PalettePanel.Press(entry, new Point(50, 50));
                window.PalettePanel.Release();

                Assert.AreEqual(mode, editor.CurrentEditMode);
                Assert.AreSame(entry, editor.Palette.Groups.SelectMany(g => g.Entries).Single(e => e.IsActive));

                editor.CurrentPage.Viewport.Surface.RaiseEvent(
                    new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonDownEvent });
                Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
                Assert.IsFalse(editor.Palette.Groups.Any(g => g.HasActiveEntry));
            }
        }

        [TestMethod]
        public void Gezogener_Text_wird_erst_nach_dem_Ablegen_bearbeitet()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var surface = editor.CurrentPage.Viewport.Surface;
            bool isDragging = false;
            editor.CurrentPage.ShowSettingsDialog = (settings, _) =>
            {
                Assert.IsFalse(isDragging);
                ((SmaHo_C_IDE.ViewModels.Settings.TextSettingsViewModel)settings).Text = "Notiz";
                return true;
            };
            window.RunDragDrop = _ =>
            {
                isDragging = true;
                Assert.AreEqual(DragDropEffects.Copy, RaiseDrag(surface, DragDrop.DragOverEvent, new Point(300, 300)));
                RaiseDrag(surface, DragDrop.DropEvent, new Point(300, 300));
                isDragging = false;
            };
            window.PalettePanel.Press(editor.Palette.Groups[^1].Entries[0], new Point(50, 50));
            window.PalettePanel.MovePressed(new Point(80, 50));

            Assert.AreEqual("Notiz", editor.ExportProject().Pages[0].Texts.Single().Text);
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsEmpty(Controls(editor));

            // Neben der Zeichenfläche losgelassen: weder Text noch Dialog
            window.RunDragDrop = _ => { };
            window.PalettePanel.Press(editor.Palette.Groups[^1].Entries[0], new Point(50, 50));
            window.PalettePanel.MovePressed(new Point(80, 50));
            Assert.HasCount(1, editor.ExportProject().Pages[0].Texts);
        }

        [TestMethod]
        public void Ziehen_eines_Rahmens_wechselt_nur_das_Werkzeug()
        {
            var window = CreateWindow();
            window.RunDragDrop = _ => Assert.Fail();
            window.PalettePanel.Press(Editor(window).Palette.Groups[^1].Entries[1], new Point(50, 50));
            window.PalettePanel.MovePressed(new Point(80, 50));

            Assert.AreEqual(EditMode.AddFrame, Editor(window).CurrentEditMode);
        }

        [TestMethod]
        public void Esc_Rechtsklick_und_Werkzeugwechsel_beenden_die_Hervorhebung()
        {
            var window = CreateWindow();
            var editor = Editor(window);

            Click(window, GateType.And);
            editor.HandleEscape();
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsEmpty(ActiveTypes(editor));

            Click(window, GateType.And);
            editor.CurrentPage.Viewport.Surface.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonDownEvent });
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsEmpty(ActiveTypes(editor));

            Click(window, GateType.And);
            editor.CurrentEditMode = EditMode.Connect;
            Assert.IsEmpty(ActiveTypes(editor));
        }

        [TestMethod]
        public void Rechtsklick_in_anderen_Modi_wechselt_das_Werkzeug_nicht()
        {
            var editor = Editor(CreateWindow());
            editor.CurrentEditMode = EditMode.Remove;

            editor.CurrentPage.Viewport.Surface.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonDownEvent });

            Assert.AreEqual(EditMode.Remove, editor.CurrentEditMode);
        }

        [TestMethod]
        public void Zugeklappte_Gruppe_weist_auf_den_aktiven_Typ_hin()
        {
            var editor = Editor(CreateWindow());
            editor.StartPlacing(GateType.Mds);

            Assert.AreEqual(GatePaletteGroups.FlipFlops, editor.Palette.Groups.Single(g => g.HasActiveEntry).Key);

            editor.CurrentEditMode = EditMode.Select;
            Assert.IsFalse(editor.Palette.Groups.Any(g => g.HasActiveEntry));
        }

        [TestMethod]
        public void Knopf_platziert_den_zuletzt_benutzten_Typ_und_blendet_die_Leiste_ein()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            editor.Palette.IsVisible = false;

            // Noch kein Typ benutzt: nur die Leiste zeigen
            ClickAddGateButton(window);
            Assert.IsTrue(editor.Palette.IsVisible);
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsFalse(window.AddGateButton.IsChecked);

            Click(window, GateType.Nor);
            editor.CurrentEditMode = EditMode.Select;
            editor.Palette.IsVisible = false;

            ClickAddGateButton(window);
            Assert.IsTrue(editor.Palette.IsVisible);
            Assert.AreEqual(EditMode.AddGate, editor.CurrentEditMode);
            CollectionAssert.AreEqual(new[] { GateType.Nor }, ActiveTypes(editor));
            Assert.IsTrue(window.AddGateButton.IsChecked);

            // Ein weiterer Klick ändert nichts, auch nicht das Aussehen des Knopfs
            ClickAddGateButton(window);
            Assert.AreEqual(EditMode.AddGate, editor.CurrentEditMode);
            Assert.IsTrue(window.AddGateButton.IsChecked);

            editor.HandleEscape();
            Assert.IsFalse(window.AddGateButton.IsChecked);
        }

        [TestMethod]
        public void Ziehen_setzt_ein_Gatter_als_einen_Undo_Schritt()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var surface = editor.CurrentPage.Viewport.Surface;
            int dragCount = 0;
            window.RunDragDrop = entry =>
            {
                var type = entry.Type;
                dragCount++;
                Assert.AreEqual(GateType.SignalSource, type);
                CollectionAssert.AreEqual(new[] { type }, ActiveTypes(editor));

                Assert.AreEqual(DragDropEffects.Copy, RaiseDrag(surface, DragDrop.DragOverEvent, new Point(300, 300)));
                Assert.IsFalse(Controls(editor).Single().IsHitTestVisible, "Vorschau");
                Assert.AreEqual(0, editor.CurrentPage.GateCount);

                RaiseDrag(surface, DragDrop.DropEvent, new Point(300, 300));

                // Ein zweites Ablegen im selben Vorgang bleibt ohne Wirkung
                RaiseDrag(surface, DragDrop.DropEvent, new Point(600, 300));
            };

            DragOut(window, GateType.SignalSource);

            Assert.AreEqual(1, dragCount);
            Assert.AreEqual(1, editor.CurrentPage.GateCount);
            Assert.HasCount(1, Controls(editor));
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsEmpty(ActiveTypes(editor));
            StringAssert.Contains(editor.StatusText, "platziert");

            editor.Undo();
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
            Assert.IsFalse(editor.CanUndo);
            editor.Redo();
            Assert.AreEqual(1, editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Abgebrochenes_Ziehen_setzt_nichts_und_kehrt_zum_Auswaehlen_zurueck()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var surface = editor.CurrentPage.Viewport.Surface;
            window.RunDragDrop = _ =>
            {
                RaiseDrag(surface, DragDrop.DragOverEvent, new Point(300, 300));
                RaiseDrag(surface, DragDrop.DragLeaveEvent, new Point(300, 300));
                Assert.IsEmpty(Controls(editor));
            };

            DragOut(window, GateType.Or);

            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
            Assert.IsFalse(editor.CanUndo);
        }

        [TestMethod]
        public void Ziehen_setzt_kein_Gatter_auf_ein_vorhandenes()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            LoadOneGate(editor);
            var gate = Controls(editor).Single();
            window.RunDragDrop = _ =>
            {
                Assert.AreEqual(DragDropEffects.None, RaiseDrag(gate, DragDrop.DragOverEvent, new Point(10, 10)));
                Assert.AreEqual(DragDropEffects.None, RaiseDrag(gate, DragDrop.DropEvent, new Point(10, 10)));
            };

            DragOut(window, GateType.Or);

            Assert.AreEqual(1, editor.CurrentPage.GateCount);
        }

        /// <summary>Etwa eine Datei aus dem Explorer oder ein Gattertyp aus einem anderen Fenster der IDE.</summary>
        [TestMethod]
        public void Fremdes_wird_nicht_angenommen()
        {
            var editor = Editor(CreateWindow());
            editor.StartPlacing(GateType.And);
            var surface = editor.CurrentPage.Viewport.Surface;

            Assert.AreEqual(DragDropEffects.None, RaiseDrag(surface, DragDrop.DragOverEvent, new Point(300, 300)));
            Assert.AreEqual(DragDropEffects.None, RaiseDrag(surface, DragDrop.DropEvent, new Point(300, 300)));
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Ohne_freie_ID_bleibt_nach_dem_Ziehen_die_Fehlermeldung_stehen()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Voll",
                        Gates = Enumerable.Range(0, GatePool.Get(GateType.Mds).Count)
                            .Select(i => new GateDocument { Key = i, Type = GateType.Mds, Id = i, X = i * 100 }).ToList()
                    }
                ]
            });
            int count = editor.CurrentPage.GateCount;
            window.RunDragDrop = _ => RaiseDrag(editor.CurrentPage.Viewport.Surface, DragDrop.DropEvent, new Point(0, 500));

            DragOut(window, GateType.Mds);

            Assert.AreEqual(count, editor.CurrentPage.GateCount);
            Assert.AreEqual(StatusSeverity.Error, editor.StatusSeverity);
        }

        [TestMethod]
        public void Pfeiltasten_und_Enter_bedienen_den_Baum()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var source = Host(window);
            var basics = GroupItem(window, 1);
            Assert.IsTrue(basics.Focus());

            PressKey(source, Key.Enter);
            Assert.IsFalse(editor.Palette.Groups[1].IsExpanded);
            PressKey(source, Key.Right);
            Assert.IsTrue(editor.Palette.Groups[1].IsExpanded);
            basics.UpdateLayout();
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);

            PressKey(source, Key.Down);
            PressKey(source, Key.Down);
            Assert.AreSame(Entry(editor, GateType.Or), window.PalettePanel.Tree.SelectedItem);
            Assert.IsEmpty(ActiveTypes(editor), "Auswählen allein platziert nicht");

            PressKey(source, Key.Enter);
            Assert.AreEqual(EditMode.AddGate, editor.CurrentEditMode);
            CollectionAssert.AreEqual(new[] { GateType.Or }, ActiveTypes(editor));

            PressKey(source, Key.Escape);
            Assert.AreEqual(EditMode.Select, editor.CurrentEditMode);
            Assert.IsEmpty(ActiveTypes(editor));
        }

        [TestMethod]
        public void Tastenkuerzel_wirken_auch_mit_Fokus_im_Baum()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            LoadOneGate(editor);
            var source = Host(window);
            Assert.IsTrue(EntryItem(window, 0, 0).Focus());

            editor.SelectAll();
            PressKey(source, Key.Delete);
            Assert.AreEqual(0, editor.CurrentPage.GateCount);

            KeyboardState.WithControl(() => PressKey(source, Key.Z));
            Assert.AreEqual(1, editor.CurrentPage.GateCount);

            PressKey(source, Key.F7);
            Assert.IsTrue(editor.Check.HasResult);
        }

        [TestMethod]
        public void Klick_auf_die_Gruppe_klappt_sie_um()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            var expander = (ToggleButton)GroupItem(window, 0).Template.FindName("Expander", GroupItem(window, 0));
            double expandedHeight = GroupItem(window, 0).ActualHeight;

            expander.IsChecked = false;
            Assert.IsFalse(editor.Palette.Groups[0].IsExpanded);
            Layout(window);
            Assert.IsLessThan(expandedHeight, GroupItem(window, 0).ActualHeight);

            expander.IsChecked = true;
            Assert.IsTrue(editor.Palette.Groups[0].IsExpanded);
        }

        [TestMethod]
        public void Sichtbarkeit_Breite_und_Gruppen_werden_gespeichert()
        {
            var window = CreateWindow(Store);
            Assert.IsFalse(File.Exists(FilePath));

            window.PaletteMenuItem.IsChecked = false;
            Assert.AreEqual(Visibility.Collapsed, window.PalettePanel.Visibility);
            Assert.IsFalse(Store.Load(out _).GatePalette.IsVisible);

            window.PaletteMenuItem.IsChecked = true;
            Assert.AreEqual(Visibility.Visible, window.PalettePanel.Visibility);
            Editor(window).Palette.Groups[3].IsExpanded = false;

            var thumb = window.PalettePanel.ResizeThumb;
            thumb.RaiseEvent(new DragDeltaEventArgs(40, 0));
            Assert.AreEqual(new GatePaletteSettings().Width, Store.Load(out _).GatePalette.Width);
            thumb.RaiseEvent(new DragCompletedEventArgs(40, 0, false));

            var expected = new GatePaletteSettings
            {
                Width = new GatePaletteSettings().Width + 40,
                ExpandedGroups = GatePaletteGroups.All & ~GatePaletteGroups.TimeFunctions
            };
            Assert.AreEqual(expected, Store.Load(out bool isDamaged).GatePalette);
            Assert.IsFalse(isDamaged);

            var restarted = CreateWindow(Store);
            Assert.AreEqual(expected, Editor(restarted).Palette.ToSettings());
            Assert.AreEqual(expected.Width, restarted.PalettePanel.ActualWidth);
            Assert.IsFalse(Editor(restarted).IsModified);
        }

        [TestMethod]
        public void Breite_bleibt_in_den_Grenzen()
        {
            var window = CreateWindow();
            var palette = Editor(window).Palette;
            var thumb = window.PalettePanel.ResizeThumb;

            thumb.RaiseEvent(new DragDeltaEventArgs(-5000, 0));
            Assert.AreEqual(GatePaletteSettings.MinWidth, palette.Width);
            thumb.RaiseEvent(new DragDeltaEventArgs(5000, 0));
            Assert.IsTrue(palette.Width is > GatePaletteSettings.MinWidth and <= GatePaletteSettings.MaxWidth);
        }

        [TestMethod]
        [DataRow("\"width\": 0")]
        [DataRow("\"width\": -200")]
        [DataRow("\"width\": 1e999")]
        [DataRow("\"width\": 100000")]
        public void Ungueltige_Breite_verwirft_nur_die_Angaben_zur_Leiste(string content)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(FilePath, $$"""{ "gridDisplay": { "style": "Lines" }, "gatePalette": { "isVisible": false, {{content}} } }""");

            var settings = Store.Load(out bool isDamaged);

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(new GatePaletteSettings(), settings.GatePalette);
            Assert.AreEqual(GridDisplayStyle.Lines, settings.GridDisplay.Style);
        }

        [TestMethod]
        [DataRow("null")]
        [DataRow("{ \"expandedGroups\": \"Unbekannt\" }")]
        [DataRow("{ \"expandedGroups\": \"64\" }")]
        [DataRow("{ \"expandedGroups\": 3 }")]
        [DataRow("{ \"width\": \"breit\" }")]
        [DataRow("{ \"isVisible\": 5 }")]
        public void Unlesbare_Angaben_ergeben_Standardwerte(string content)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(FilePath, $$"""{ "gatePalette": {{content}} }""");

            Assert.AreEqual(new AppSettings(), Store.Load(out bool isDamaged));
            Assert.IsTrue(isDamaged);
        }

        [TestMethod]
        public void Einstellungsdialog_und_Leiste_ueberschreiben_sich_nicht()
        {
            var window = CreateWindow(Store);
            var other = CreateWindow(Store);
            Editor(window).Palette.IsVisible = false;
            window.ShowSettingsDialog = dialog =>
            {
                dialog.App.GridStyle = GridDisplayStyle.Lines;
                return true;
            };
            window.SettingsMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.IsFalse(Store.Load(out _).GatePalette.IsVisible);

            // Das andere Fenster kennt die neue Rasterdarstellung nicht und darf sie nicht zurücksetzen
            Editor(other).Palette.Groups[0].IsExpanded = false;
            Assert.AreEqual(GridDisplayStyle.Lines, Store.Load(out _).GridDisplay.Style);
            Assert.AreEqual(GatePaletteGroups.All & ~GatePaletteGroups.InputsOutputs, Store.Load(out _).GatePalette.ExpandedGroups);
        }

        [TestMethod]
        public void Nicht_speicherbare_Einstellungen_ergeben_nur_eine_Warnung()
        {
            var window = CreateWindow(Store);
            Store.Save(new AppSettings());
            using var locked = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            Editor(window).Palette.IsVisible = false;

            Assert.AreEqual(StatusSeverity.Warning, Editor(window).StatusSeverity);
            Assert.IsFalse(Editor(window).Palette.IsVisible);
        }
    }
}
