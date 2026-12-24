using SmaHo_C_IDE.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SmaHo_C_IDE.Helper
{
    public class EditState
    {
        public bool IsActivated { get; set; }
        public EditMode EditMode { get; set; }

        /// <summary>
        /// Gatter des letzten einfachen Klicks. Ein Doppelklick zählt nur, wenn beide Klicks dasselbe Gatter treffen;
        /// nach einem Sprung zu einer anderen Stelle läge der zweite sonst auf einem fremden.
        /// </summary>
        public object? ClickedGate { get; set; }

        /// <summary>Projektweites Raster, von allen Seiten gemeinsam genutzt.</summary>
        public DrawingGrid Grid { get; }

        public EditState(DrawingGrid grid)
        {
            Grid = grid;
        }

    }
}
