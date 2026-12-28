using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Signal-Flagge: Quelle (Eingangspin links, Spitze rechts) oder Ziel (Kerbe links, Ausgangspin rechts).
    /// </summary>
    public partial class SignalFlagControl : LogicGateBaseControl
    {
        private readonly SignalFlagViewModel _flag;

        private static readonly PointCollection SourceOutline = CreateOutline("10,5 75,5 90,20 75,35 10,35");
        private static readonly PointCollection TargetOutline = CreateOutline("10,5 90,5 90,35 10,35 25,20");

        /// <summary>Zur angegebenen Gegenstelle soll gesprungen werden.</summary>
        public event Action<SignalLocation>? JumpRequested;

        public SignalFlagControl(SignalFlagViewModel vm)
            : base(vm, vm.IsSource ? 1 : 0, vm.IsSource ? 0 : 1)
        {
            InitializeComponent();
            _flag = vm;

            if (vm.IsSource)
            {
                Body.Points = SourceOutline;
                Canvas.SetLeft(NameLabel, 14);
                Out1.Visibility = Visibility.Collapsed;
                vm.AddAnchorFromLine(In1, 0, true);
            }
            else
            {
                Body.Points = TargetOutline;
                Canvas.SetLeft(NameLabel, 27);
                In1.Visibility = Visibility.Collapsed;
                vm.AddAnchorFromLine(Out1, 0, false);
            }
        }

        /// <summary>Umriss einer Flagge als Bild für <see cref="Symbols.GateTypeIcon"/>.</summary>
        internal static Drawing GetOutlineDrawing(GateType type, Brush line)
        {
            var points = type == GateType.SignalSource ? SourceOutline : TargetOutline;
            var outline = new PathGeometry([new PathFigure(points[0], [new PolyLineSegment(points.Skip(1), isStroked: true)], closed: true)]);

            // Etwa so kräftig wie die übrigen Symbole, wenn das Bild auf Listengröße verkleinert ist
            return new GeometryDrawing(null, new Pen(line, 3), outline);
        }

        private static PointCollection CreateOutline(string points)
        {
            var outline = PointCollection.Parse(points);
            outline.Freeze();
            return outline;
        }

        private void Link_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (EditState is not { IsActivated: true, EditMode: EditMode.Select } || !_flag.HasCounterparts)
                return;

            e.Handled = true;
            if (_flag.Counterparts.Count == 1)
            {
                JumpRequested?.Invoke(_flag.Counterparts[0]);
                return;
            }

            var menu = new ContextMenu { PlacementTarget = (UIElement)sender };
            foreach (var page in _flag.Counterparts.GroupBy(l => l.PageId))
            {
                int number = 0;
                foreach (var location in page)
                {
                    number++;
                    string text = page.Count() > 1 ? $"{location.PageLabel} ({number}. Ziel)" : location.PageLabel;

                    // TextBlock, weil ein Unterstrich im Seitennamen sonst als Zugriffstaste gilt
                    var item = new MenuItem { Header = new TextBlock { Text = text } };
                    item.Click += (_, _) => JumpRequested?.Invoke(location);
                    menu.Items.Add(item);
                }
            }

            menu.IsOpen = true;
        }
    }
}
