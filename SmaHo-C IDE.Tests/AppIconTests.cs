using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Symbole des Programms, seiner Fenster und der Projektdateien, erzeugt mit <c>Tools/Symbole/SymboleErzeugen.ps1</c>. Dass jedes Fenster eines
    /// hat, prüft <see cref="ThemeSwitcherTests"/>.
    /// </summary>
    [STATestClass]
    public class AppIconTests
    {
        private const uint LOAD_LIBRARY_AS_DATAFILE = 2;
        private const int RT_ICON = 3;
        private const int RT_GROUP_ICON = 14;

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
            using var file = OpenResource(name);
            CheckIcon(file);
        }

        /// <summary>Nur diese Symbole sieht Windows. Das Setup verweist auf ihre Nummern, und das erste steht für das Programm.</summary>
        [TestMethod]
        public void Exe_enthaelt_Programmsymbol_und_Symbol_der_Projektdateien()
        {
            IntPtr exe = LoadLibraryEx(Path.Combine(AppContext.BaseDirectory, "SmaHo-C IDE.exe"), IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE);
            Assert.AreNotEqual(IntPtr.Zero, exe, "exe nicht gefunden");
            try
            {
                var groups = new List<int>();
                EnumResourceNames(exe, RT_GROUP_ICON, (_, _, name, _) => { groups.Add((int)name); return true; }, IntPtr.Zero);
                CollectionAssert.AreEqual(new[] { 32512, 32513 }, groups);

                using var app = new MemoryStream();
                using (var resource = OpenResource("App"))
                    resource.CopyTo(app);
                CollectionAssert.AreEqual(app.ToArray(), ReadIcon(exe, 32512));

                byte[] project = ReadIcon(exe, 32513);
                CollectionAssert.AreNotEqual(app.ToArray(), project);
                CheckIcon(new MemoryStream(project));
            }
            finally
            {
                FreeLibrary(exe);
            }
        }

        private static Stream OpenResource(string name) =>
            System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/SmaHo-C IDE;component/Resources/{name}.ico")).Stream;

        private static void CheckIcon(Stream file)
        {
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

            // Auch die Bilder selbst: lesbar, in der angegebenen Größe und mit durchsichtiger Ecke
            file.Position = 0;
            var frames = new IconBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            CollectionAssert.AreEquivalent(Sizes, frames.Select(f => f.PixelWidth).ToArray());
            foreach (var frame in frames)
            {
                Assert.IsLessThan(255, GetAlpha(frame, frame.PixelWidth - 1, frame.PixelHeight - 1), $"{frame.PixelWidth} px: Ecke");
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

        /// <summary>Setzt ein Symbol der exe wieder zu einer .ico-Datei zusammen.</summary>
        private static byte[] ReadIcon(IntPtr exe, int id)
        {
            byte[] group = ReadResource(exe, RT_GROUP_ICON, id);
            int count = BitConverter.ToInt16(group, 4);
            var images = Enumerable.Range(0, count).Select(i => ReadResource(exe, RT_ICON, BitConverter.ToInt16(group, 6 + 14 * i + 12))).ToArray();

            using var icon = new MemoryStream();
            icon.Write(group, 0, 6);
            int offset = 6 + 16 * count;
            for (int i = 0; i < count; i++)
            {
                icon.Write(group, 6 + 14 * i, 12);
                icon.Write(BitConverter.GetBytes(offset));
                offset += images[i].Length;
            }
            foreach (byte[] image in images)
                icon.Write(image);
            return icon.ToArray();
        }

        private static byte[] ReadResource(IntPtr exe, IntPtr type, int id)
        {
            IntPtr resource = FindResource(exe, id, type);
            Assert.AreNotEqual(IntPtr.Zero, resource, $"Ressource {id} fehlt");
            var data = new byte[SizeofResource(exe, resource)];
            Marshal.Copy(LockResource(LoadResource(exe, resource)), data, 0, data.Length);
            return data;
        }

        private static int GetAlpha(BitmapSource image, int x, int y)
        {
            var pixel = new byte[4];
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        }

        private delegate bool EnumNameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);

        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumNameCallback callback, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

        [DllImport("kernel32.dll")]
        private static extern int SizeofResource(IntPtr module, IntPtr resource);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LockResource(IntPtr data);
    }
}
