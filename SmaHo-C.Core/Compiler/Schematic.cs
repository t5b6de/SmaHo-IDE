using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>Gatter oder Signal-Flagge des Schaltplans mit den angeschlossenen Netzen.</summary>
    internal sealed class SchematicGate
    {
        public SchematicGate(GateDocument document, int pageIndex)
        {
            Document = document;
            Location = new MessageLocation(pageIndex, document.Key);
            HasValidType = document.Type != GateType.None && Enum.IsDefined(document.Type);
            if (!HasValidType)
                return;

            Layout = GatePinLayout.Get(document.Type);
            Nets = new SchematicNet?[Layout.InputCount + Layout.OutputCount];
            if (IsFlag)
            {
                var model = new SignalFlagModel(Type);
                model.ReadSettings(document);
                SignalName = model.SignalName;
            }
        }

        public GateDocument Document { get; }
        public GateType Type => Document.Type;
        public MessageLocation Location { get; }

        /// <summary>Bei ungültigem Typ sind keine Anschlüsse bekannt.</summary>
        public bool HasValidType { get; }

        public GatePinLayout? Layout { get; }

        /// <summary>Netz je globalem Anschlussindex, null = offen.</summary>
        public SchematicNet?[] Nets { get; } = [];

        public string? SignalName { get; }

        /// <summary>Leitungen lassen sich nicht sicher zuordnen (schon als Fehler gemeldet); Folgemeldungen unterbleiben.</summary>
        public bool HasUncertainWiring { get; set; }

        public bool IsFlag => SignalFlagModel.IsSignalType(Type);
        public bool IsSignalSource => Type == GateType.SignalSource;
        public bool IsSignalTarget => Type == GateType.SignalTarget;

        public IEnumerable<SchematicNet?> InputNets => Nets.Take(Layout?.InputCount ?? 0);

        /// <summary>Bezeichnung wie im Schaltplan, z. B. "B12" oder "Signal-Ausgang "Licht"".</summary>
        public string Label
        {
            get
            {
                if (!HasValidType)
                    return "Gatter";
                if (IsFlag)
                    return (IsSignalSource ? "Signal-Ausgang" : "Signal-Eingang") + (SignalName == null ? " ohne Namen" : $" \"{SignalName}\"");

                return GatePool.Get(Type).Prefix + (Document.Id?.ToString() ?? "?");
            }
        }
    }

    /// <param name="Index">Globaler Anschlussindex: erst alle Eingänge, dann die Ausgänge.</param>
    internal readonly record struct SchematicPin(SchematicGate Gate, int Index)
    {
        public bool IsInput => Index < Gate.Layout!.InputCount;

        /// <summary>Index innerhalb der Eingänge bzw. Ausgänge.</summary>
        public int LocalIndex => IsInput ? Index : Index - Gate.Layout!.InputCount;

        /// <summary>Mit Pinnamen, sofern das Gatter mehrere Anschlüsse hat.</summary>
        public string Label => Gate.Nets.Length == 1
            ? Gate.Label
            : $"{Gate.Label} ({(IsInput ? Gate.Layout!.Inputs : Gate.Layout!.Outputs)[LocalIndex]})";
    }

    /// <summary>Elektrisch zusammenhängende Anschlüsse einer Seite.</summary>
    internal sealed class SchematicNet(int pageIndex)
    {
        public int PageIndex { get; } = pageIndex;

        /// <summary>Ausgänge am Netz, zulässig ist höchstens einer.</summary>
        public List<SchematicPin> Drivers { get; } = [];

        public List<SchematicPin> Inputs { get; } = [];

        /// <summary>Eine Leitung endet an einem unbekannten Anschluss (schon als Fehler gemeldet).</summary>
        public bool IsIncomplete { get; set; }
    }

    internal sealed record Schematic(IReadOnlyList<SchematicGate> Gates, IReadOnlyList<SchematicNet> Nets);
}
