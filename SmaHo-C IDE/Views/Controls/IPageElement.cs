using System.Windows;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>Was sich auf einer Seite auswählen, verschieben und löschen lässt: Gatter, Texte und Rahmen.</summary>
    public interface IPageElement
    {
        /// <summary>Hervorhebung; gesetzt von <see cref="Application.PageSelection"/>.</summary>
        bool IsSelected { get; set; }

        /// <summary>Linke obere Ecke in Zeicheneinheiten.</summary>
        Point Position { get; }

        /// <summary>Gesamter Umfang. Maßgeblich dafür, ob das Element vollständig in einem Auswahlrahmen oder Rahmen liegt.</summary>
        Rect Bounds { get; }

        void SetPosition(double x, double y);
    }
}
