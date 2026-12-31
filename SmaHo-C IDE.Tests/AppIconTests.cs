using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Symbole des Programms und seiner Fenster, erzeugt mit <c>Tools/Symbole/SymboleErzeugen.ps1</c>. Dass jedes Fenster eines
    /// hat, prüft <see cref="ThemeSwitcherTests"/>.
    /// </summary>
    [STATestClass]
    public class AppIconTests
    {
        private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

        [TestMethod]
        [DataRow("App")]
        [DataRow("Settings")]
        [DataRow("ElementSettings")]
        [DataRow("IoNames")]
        [DataRow("Print")]
        [DataRow("Help")]
        [DataRow("Info")]
        public void Symboldatei_enthaelt_alle_Groessen(string name)
        {
            using var file = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/SmaHo-C IDE;component/Resources/{name}.ico")).Stream;
            using var reader = new BinaryReader(file);
            Assert.AreEqual(0, reader.ReadInt16());
            Assert.AreEqual(1, reader.ReadInt16(), "Kein Symbol");
            var entries = new int[reader.ReadInt16()];
            for (int i = 0; i < entries.Length; i++)
            {
                int width = reader.ReadByte();
                Assert.AreEqual(width, reader.ReadByte(), "Höhe");
                reader.ReadInt32();
                Assert.AreEqual(32, reader.ReadInt16(), "Farbtiefe");
                reader.ReadInt64();
                entries[i] = width == 0 ? 256 : width;
            }
            CollectionAssert.AreEqual(Sizes, entries);

            // Auch die Bilder selbst: lesbar, in der angegebenen Größe und mit durchsichtigen Ecken
            file.Position = 0;
            var frames = new IconBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            CollectionAssert.AreEquivalent(Sizes, frames.Select(f => f.PixelWidth).ToArray());
            foreach (var frame in frames)
            {
                Assert.IsLessThan(255, GetAlpha(frame, 0, 0), $"{frame.PixelWidth} px: Ecke");
                Assert.AreEqual(255, GetAlpha(frame, frame.PixelWidth / 2, frame.PixelHeight / 4), $"{frame.PixelWidth} px: Fläche");
            }
        }

        [TestMethod]
        public void Info_Dialog_zeigt_das_Programmsymbol_auch_bei_hoher_Skalierung_scharf()
        {
            var header = (DockPanel)((StackPanel)new AboutDialog().Content).Children[0];
            var logo = header.Children.OfType<Image>().Single();
            // Nie vergrößert, auch nicht bei 400 % Skalierung
            Assert.IsGreaterThanOrEqualTo(logo.Width * 4, ((BitmapSource)logo.Source).PixelWidth);
        }

        private static int GetAlpha(BitmapSource image, int x, int y)
        {
            var pixel = new byte[4];
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        }
    }
}
