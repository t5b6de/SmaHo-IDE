using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Zentrale Ablage der Farben: vollständig, im Betrieb austauschbar, im Druck unabhängig vom Bildschirm.</summary>
    [STATestClass]
    public class ColorSchemeTests
    {
        private static readonly string cSchemeFolder = Path.Combine("Views", "Coloring") + Path.DirectorySeparatorChar;

        private static readonly HashSet<string> ColorNames = typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(p => p.Name).Where(n => n != nameof(Colors.Transparent)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        internal static List<PropertyInfo> KeyProperties => typeof(SchemeColors)
            .GetProperties(BindingFlags.Public | BindingFlags.Static).Where(p => p.PropertyType == typeof(ResourceKey)).ToList();

        internal static ResourceDictionary LoadScheme(string name) =>
            new() { Source = new Uri($"/SmaHo-C IDE;component/Views/Coloring/{name}.xaml", UriKind.Relative) };

        /// <summary>Schema, in dem jeder Schlüssel eine eigene, sonst nirgends benutzte Farbe hat.</summary>
        private static ResourceDictionary CreateTestScheme(byte blue)
        {
            var scheme = new ResourceDictionary();
            byte number = 0;
            foreach (var property in KeyProperties)
            {
                var brush = new SolidColorBrush(Color.FromRgb(3, ++number, blue));
                brush.Freeze();
                scheme.Add(property.GetValue(null)!, brush);
            }

            return scheme;
        }

        private static IEnumerable<Drawing> Flatten(Drawing? drawing) => drawing switch
        {
            null => [],
            DrawingGroup group => group.Children.SelectMany(Flatten),
            _ => [drawing]
        };

        private static IEnumerable<Color> GetColors(Drawing? drawing) => Flatten(drawing)
            .SelectMany(d => d switch
            {
                GeometryDrawing geometry => new[] { geometry.Brush, geometry.Pen?.Brush },
                GlyphRunDrawing text => [text.ForegroundBrush],
                _ => throw new AssertFailedException($"Unerwartete Zeichnung {d.GetType().Name}")
            })
            .OfType<SolidColorBrush>().Select(b => b.Color).Where(c => c.A > 0);

        /// <summary>Farben aller sichtbaren Elemente unterhalb von <paramref name="root"/>.</summary>
        internal static IEnumerable<Color> GetVisualColors(Visual root)
        {
            if (root is UIElement { Visibility: not Visibility.Visible })
                return [];

            return GetColors(VisualTreeHelper.GetDrawing(root)).Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
                .Select(i => VisualTreeHelper.GetChild(root, i)).OfType<Visual>().SelectMany(GetVisualColors));
        }

        /// <summary>Alle Gattertypen, Leitungen in allen Zuständen, alle Rahmenfarben und ein Text.</summary>
        internal static ProjectDocument CreateSample()
        {
            var gates = Enum.GetValues<GateType>().Where(t => t != GateType.None).Select((type, i) => new GateDocument
            {
                Key = i,
                Type = type,
                Id = SignalFlagModel.IsSignalType(type) ? null : i,
                Signal = type == GateType.SignalSource ? "Licht" : null,
                X = i % 6 * 160,
                Y = i / 6 * 160
            }).ToList();
            int Key(GateType type) => gates.Single(g => g.Type == type).Key;
            NetDocument Net(GateType from, int fromPin, GateType to, int toPin) => new()
            {
                Segments = [new SegmentDocument { From = new() { Gate = Key(from), Pin = fromPin }, To = new() { Gate = Key(to), Pin = toPin } }]
            };

            return new ProjectDocument
            {
                IoNames = [new IoNameDocument { Type = GateType.DIn, Id = Key(GateType.DIn), Name = "Taster" }],
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Alles",
                        Gates = gates,
                        Nets =
                        [
                            Net(GateType.And, 4, GateType.Or, 0),
                            Net(GateType.Not, 1, GateType.Not, 0),
                            Net(GateType.Xor, 0, GateType.RSFlipFlop, 0)
                        ],
                        Frames = Enum.GetValues<FrameColor>().Select((c, i) =>
                            new FrameDocument { X = i * 160, Y = 900, Width = 120, Height = 80, Title = "Titel", Color = c }).ToList(),
                        Texts = Enum.GetValues<TextColor>().Select((c, i) =>
                            new TextDocument { X = i * 160, Y = 1000, Text = "Hinweis", Color = c, HasFrame = i % 2 == 1, HasBackground = i > 2 }).ToList()
                    }
                ]
            };
        }

        private static void Pump(FrameworkElement element)
        {
            element.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        [TestMethod]
        public void Jede_Farbe_ist_genau_einmal_festgelegt()
        {
            var keys = KeyProperties.ToDictionary(p => p.GetValue(null)!, p => p.Name);
            Assert.HasCount(KeyProperties.Count, keys);

            var light = LoadScheme("LightScheme");
            var dark = LoadScheme("DarkScheme");
            var print = LoadScheme("PrintScheme");
            CollectionAssert.AreEquivalent(
                keys.Values.ToList(), light.Keys.Cast<object>().Concat(print.Keys.Cast<object>()).Select(k => keys[k]).ToList());

            foreach (var (key, name) in keys)
            {
                bool isPrintOnly = print.Keys.Cast<object>().Contains(key);
                Assert.IsInstanceOfType<SolidColorBrush>(print[key], name);
                Assert.AreEqual(!isPrintOnly, light.Contains(key), name);
                Assert.AreEqual(!isPrintOnly, dark.Contains(key) && dark[key] is SolidColorBrush, name);

                // Ohne eingetragenes Schema gilt das helle aus Themes/Generic.xaml
                Assert.AreEqual(!isPrintOnly, new FrameworkElement().TryFindResource(key) is SolidColorBrush { IsFrozen: true }, name);
            }
        }

        [TestMethod]
        public void Zeichenflaeche_folgt_einem_Wechsel_des_Farbschemas()
        {
            var tabs = new TabControl();
            var editor = new SchematicEditor(tabs);
            editor.LoadProject(CreateSample());
            using var window = new HwndSource(new HwndSourceParameters("Test", 1200, 1200) { WindowStyle = 0 }) { RootVisual = tabs };
            Pump(tabs);
            var canvas = editor.CurrentPage.Viewport.Canvas;
            var grid = editor.CurrentPage.Viewport.GridLayer;

            foreach (bool isSelected in new[] { false, true })
            {
                if (isSelected)
                    editor.SelectAll();

                foreach (byte blue in new byte[] { 1, 2 })
                {
                    tabs.Resources = CreateTestScheme(blue);
                    Pump(tabs);
                    var colors = GetVisualColors(canvas).Concat(GetVisualColors(grid)).ToList();

                    Assert.IsGreaterThan(100, colors.Count);
                    var wrong = colors.Where(c => c.R != 3 || c.B != blue).Distinct().ToList();
                    Assert.IsEmpty(wrong, $"Folgt dem Schema nicht: {string.Join(", ", wrong)}");
                }
            }
        }

        [TestMethod]
        public void Bedienhilfen_folgen_einem_Wechsel_des_Farbschemas()
        {
            var tabs = new TabControl();
            var editor = new SchematicEditor(tabs);
            editor.LoadProject(CreateSample());
            using var window = new HwndSource(new HwndSourceParameters("Test", 1200, 1200) { WindowStyle = 0 }) { RootVisual = tabs };
            var page = editor.CurrentPage;
            var output = page.Export().Gates.Single(g => g.Type == GateType.TFlipFlop);
            editor.CurrentEditMode = Services.EditMode.Connect;
            page.HandleStartWireDrag(new Point(output.X + 80, output.Y + 40));
            page.UpdateConnectHoverAndDrag(new Point(output.X + 115, output.Y + 120));
            Pump(tabs);

            var scheme = CreateTestScheme(7);
            tabs.Resources = scheme;
            Pump(tabs);

            var preview = ((SolidColorBrush)scheme[SchemeColors.ActionPreview]).Color;
            Assert.Contains(preview, GetVisualColors(page.Viewport.Canvas).ToList());
            Assert.IsTrue(GetVisualColors(page.Viewport.Canvas).All(c => c.B == 7));
        }

        [TestMethod]
        public void Leisten_folgen_einem_Wechsel_des_Farbschemas()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            editor.LoadProject(CreateSample());
            editor.CheckSchematic();
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1200, 900));
            content.Arrange(new Rect(0, 0, 1200, 900));
            Pump(content);
            var light = LoadScheme("LightScheme");
            var barKeys = new[]
            {
                SchemeColors.ToolbarBackground, SchemeColors.StatusBarBackground, SchemeColors.PanelBackground, SchemeColors.PanelBorder,
                SchemeColors.Splitter, SchemeColors.HeaderBackground, SchemeColors.ExpanderArrow, SchemeColors.BarText, SchemeColors.SecondaryText,
                SchemeColors.ErrorText, SchemeColors.WarningText, SchemeColors.Link, SchemeColors.IconLine, SchemeColors.IconFill,
                SchemeColors.IconGateBody, SchemeColors.IconWire, SchemeColors.IconDelete
            };
            AssertShown(light);

            var scheme = CreateTestScheme(9);
            window.Resources.MergedDictionaries.Add(scheme);
            Pump(content);
            AssertShown(scheme);

            void AssertShown(ResourceDictionary expected)
            {
                var colors = GetVisualColors(content).ToHashSet();
                foreach (var key in barKeys)
                    Assert.Contains(((SolidColorBrush)expected[key]).Color, colors, key.ToString()!);
            }
        }

        /// <summary>Körperfarben der Gatter auf der Zeichenfläche in der Reihenfolge der Einstellungen.</summary>
        private static Color[] GetGateBodies(SchematicEditor editor)
        {
            Pump(editor.CurrentPage.Viewport);
            return new[] { SchemeColors.GateBodyStandard, SchemeColors.GateBodyDelay, SchemeColors.GateBodyMds, SchemeColors.GateBodyVirtualIo }
                .Select(k => ((SolidColorBrush)editor.CurrentPage.Viewport.FindResource(k)).Color).ToArray();
        }

        private static Color[] GetListColors(params GateColor[] colors)
        {
            var light = LoadScheme("LightScheme");
            return colors.Select(c => ((SolidColorBrush)light[SchemeColors.GetGate(c)]).Color).ToArray();
        }

        [TestMethod]
        public void Farbliste_ist_vollstaendig_und_enthaelt_die_Standardfarben()
        {
            CollectionAssert.AreEqual(Enum.GetValues<GateColor>(), GateColorChoice.Options.Select(o => o.Color).ToArray());
            Assert.HasCount(GateColorChoice.Options.Count, GetListColors(Enum.GetValues<GateColor>()).Distinct().ToList());

            // Ohne Auswahl gelten die Farben des Schemas; sie müssen aussehen wie der angezeigte Eintrag der Liste
            var standard = new GateColorSettings();
            var editor = new SchematicEditor(new TabControl());
            CollectionAssert.AreEqual(
                GetListColors(standard.Standard, standard.Delay, standard.Mds, standard.VirtualIo), GetGateBodies(editor));
        }

        [TestMethod]
        public void Gatterfarben_gelten_sofort_nach_Undo_und_lassen_sich_zuruecksetzen()
        {
            var chosen = new GateColorSettings { Standard = GateColor.Turquoise, Delay = GateColor.Red, Mds = GateColor.Orange, VirtualIo = GateColor.Gray };
            var expected = GetListColors(chosen.Standard, chosen.Delay, chosen.Mds, chosen.VirtualIo);
            var standard = GetListColors(GateColor.Yellow, GateColor.Blue, GateColor.Green, GateColor.Purple);
            var tabs = new TabControl();
            var editor = new SchematicEditor(tabs);
            editor.LoadProject(CreateSample());
            using var window = new HwndSource(new HwndSourceParameters("Test", 1200, 1200) { WindowStyle = 0 }) { RootVisual = tabs };
            AssertShown(standard, expected);

            editor.ApplyAppSettings(new AppSettings { GateColors = chosen });
            AssertShown(expected, standard);

            editor.SelectAll();
            editor.DeleteSelection();
            editor.Undo();
            AssertShown(expected, standard);

            editor.ApplyAppSettings(new AppSettings { GateColors = chosen with { Delay = GateColor.Blue } });
            CollectionAssert.AreEqual(new[] { expected[0], standard[1], expected[2], expected[3] }, GetGateBodies(editor));

            editor.ApplyAppSettings(new AppSettings());
            AssertShown(standard, expected);

            void AssertShown(Color[] shown, Color[] hidden)
            {
                Pump(tabs);
                var colors = GetVisualColors(editor.CurrentPage.Viewport.Canvas).ToHashSet();
                Assert.IsTrue(shown.All(colors.Contains));
                Assert.IsFalse(hidden.Any(colors.Contains));
            }
        }

        [TestMethod]
        public void Gatterfarben_gelten_ab_dem_Start_aber_nicht_im_Druck()
        {
            var editor = new SchematicEditor(new TabControl(), new AppSettings { GateColors = new GateColorSettings { Standard = GateColor.Turquoise } });
            editor.LoadProject(CreateSample());
            var turquoise = GetListColors(GateColor.Turquoise)[0];
            Assert.AreEqual(turquoise, GetGateBodies(editor)[0]);

            var source = editor.CreatePrintSource()!;
            var printed = StaTask.Run(() => PageRenderer.Render(source)).GetAwaiter().GetResult()
                .SelectMany(p => p.Elements).SelectMany(e => GetColors(e.Drawing)).ToHashSet();
            Assert.DoesNotContain(turquoise, printed);
            Assert.Contains(GetListColors(GateColor.Yellow)[0], printed);
        }

        [TestMethod]
        public void Druck_bringt_alle_Farben_selbst_mit()
        {
            // Alles, was im eigenen Verzeichnis steht, sucht WPF nicht mehr bei der App und damit nicht im Schema des Bildschirms
            var print = PrintColors.CreateResources();
            foreach (var property in KeyProperties)
                Assert.IsTrue(print.Contains(property.GetValue(null)!), property.Name);

            var document = CreateSample();
            var elements = StaTask.Run(() => PageRenderer.Render(new PrintSource(document, [""], 0, "Haus"))).GetAwaiter().GetResult()
                .SelectMany(p => p.Elements).ToList();
            var allowed = print.Values.Cast<SolidColorBrush>().Select(b => b.Color).ToHashSet();
            var colors = elements.SelectMany(e => GetColors(e.Drawing)).ToList();
            Assert.IsGreaterThan(100, colors.Count);
            Assert.IsTrue(colors.All(allowed.Contains));
        }

        // ---- Wächter: keine festen Farben außerhalb von Views/Coloring ----

        /// <summary>Feste Farben in einer Quelldatei als "Zeile: Fundstelle"; "Transparent" ist erlaubt.</summary>
        private static List<string> FindFixedColors(string path, string source)
        {
            bool isXaml = path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);

            // Kommentare entfernen, Zeilenumbrüche für die Zeilennummern behalten
            source = Regex.Replace(source, isXaml ? "<!--.*?-->" : @"/\*.*?\*/|//[^\r\n]*",
                m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);

            var found = isXaml
                ? Regex.Matches(source, @"[\w.:]+\s*=\s*""\s*(?<c>#[0-9A-Fa-f]{3,8}|sc#[^""]*)\s*""|>\s*(?<c>#[0-9A-Fa-f]{3,8})\s*<")
                    .Concat(Regex.Matches(source, @"(?:Background|Foreground|Fill|Stroke|Brush|Color|Value)\s*=\s*""\s*(?<c>[A-Za-z]+)\s*""|>\s*(?<c>[A-Za-z]+)\s*</")
                        .Where(m => ColorNames.Contains(m.Groups["c"].Value)))
                    .Concat(Regex.Matches(source, @"<\s*(?:\w+:)?\w*(?:SolidColorBrush|GradientBrush|GradientStop)\b|\b(?:Brushes|Colors)\.(?!Transparent\b)[A-Z]\w*"))
                : Regex.Matches(source, @"\b(?:Brushes|Colors)\.(?!Transparent\b)[A-Z]\w*|\bColor\.From\w+|\bnew\s+(?:SolidColorBrush|LinearGradientBrush|RadialGradientBrush)\b|\b(?:BrushConverter|ColorConverter)\b|""#[0-9A-Fa-f]{3,8}""");

            return found.Select(m => $"{path}:{source.Take(m.Index).Count(c => c == '\n') + 1}: {m.Value.Trim()}").ToList();
        }

        [TestMethod]
        public void Keine_festen_Farben_ausserhalb_der_zentralen_Stelle()
        {
            string root = Path.Combine(GetTestFolder(), "..", "SmaHo-C IDE");
            var files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f))
                .Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                .Where(f => f.Split(Path.DirectorySeparatorChar)[0] is not ("obj" or "bin"))
                .ToList();
            Assert.IsGreaterThan(100, files.Count);

            // Die Stile des dunklen Designs liegen zwar im selben Ordner, ihre Farben aber in DarkScheme.xaml
            string controls = Path.Combine(cSchemeFolder, "DarkControls.xaml");
            Assert.IsEmpty(FindFixedColors(controls, File.ReadAllText(Path.Combine(root, controls))));
            Assert.IsNotEmpty(FindFixedColors("LightScheme.xaml", File.ReadAllText(Path.Combine(root, cSchemeFolder, "LightScheme.xaml"))));

            var found = files.Where(f => !f.StartsWith(cSchemeFolder, StringComparison.OrdinalIgnoreCase))
                .SelectMany(f => FindFixedColors(f, File.ReadAllText(Path.Combine(root, f)))).ToList();

            Assert.IsEmpty(found,
                $"Farben gehören nach Views/Coloring, siehe docs/how-to.md, \"New Color\":\n{string.Join("\n", found)}");
        }

        [TestMethod]
        [DataRow("a.xaml", "<Border Background=\"#FFF\" />", true)]
        [DataRow("a.xaml", "<Border\n  BorderBrush=\"darkorange\" />", true)]
        [DataRow("a.xaml", "<Setter Property=\"Foreground\" Value=\"#123456\" />", true)]
        [DataRow("a.xaml", "<Setter.Value>Red</Setter.Value>", true)]
        [DataRow("a.xaml", "<Line Stroke=\"{x:Static Brushes.Red}\" />", true)]
        [DataRow("a.xaml", "<DropShadowEffect Color=\"Black\" />", true)]
        [DataRow("a.xaml", "<Border Background=\"Transparent\" Tag=\"Red\" /><!-- Fill=\"Red\" -->", false)]
        [DataRow("a.xaml", "<Line Stroke=\"{DynamicResource {x:Static coloring:SchemeColors.GateOutline}}\" />", false)]
        [DataRow("a.cs", "x.Stroke = Brushes.Red;", true)]
        [DataRow("a.cs", "var c = Color.FromRgb(1, 2, 3);", true)]
        [DataRow("a.cs", "var b = new SolidColorBrush(c);", true)]
        [DataRow("a.cs", "x.Fill = Brushes.Transparent; // Brushes.Red\nvar k = SchemeColors.GateOutline;", false)]
        public void Waechter_erkennt_feste_Farben(string path, string source, bool isFixed)
        {
            Assert.AreEqual(isFixed, FindFixedColors(path, source).Count > 0);
        }

        private static string GetTestFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
    }
}
