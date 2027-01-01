using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using System.Buffers.Binary;
using System.Text;

namespace SmaHo_C_IDE.Compiler
{
    /// <param name="Image">Vollständiges Abbild (<see cref="EepromLayout.Size"/> Byte); null, wenn die Meldungen Fehler enthalten.</param>
    /// <param name="Messages">Alle Meldungen, auch die der Schaltplanprüfung.</param>
    /// <param name="Usage">Auslastung des Controllers, auch bei Fehlern; dann kann die Zahl der Listen unbekannt sein.</param>
    public sealed record EepromResult(byte[]? Image, IReadOnlyList<CompilerMessage> Messages, IReadOnlyList<ResourceUsage> Usage);

    /// <summary>
    /// Zweite Stufe des Compilers: übersetzt ein Projekt in das EEPROM-Abbild (Format 2.3).
    /// Die Schaltplanprüfung (<see cref="NetlistCompiler"/>) ist darin enthalten.
    /// </summary>
    public sealed class EepromCompiler
    {
        /// <summary>
        /// Die Prozess-Queue der Firmware fasst 127 Einträge und verwirft weitere stillschweigend.
        /// Die Doku empfiehlt, ab mehr als etwa 100 Ereignissen auf einmal zu warnen.
        /// </summary>
        public const int MaxEventsAtOnce = 100;

        private readonly byte[] _image = new byte[EepromLayout.Size];
        private int _usedLists;

        private EepromCompiler()
        {
            Array.Fill(_image, EepromLayout.Unused);
        }

        public static EepromResult Compile(ProjectDocument document)
        {
            var messages = new MessageCollector();
            var (netlist, netlistMessages) = NetlistCompiler.Compile(document);
            messages.AddRange(netlistMessages);
            CheckNames(document, messages);
            int? requiredLists = netlist == null ? null : CheckLists(document, netlist, messages);

            byte[]? image = netlist == null || messages.HasErrors ? null : new EepromCompiler().Build(document, netlist);
            return new EepromResult(image, messages.ToSortedList(), ResourceUsage.Count(document, requiredLists));
        }

        private static void CheckNames(ProjectDocument document, MessageCollector messages)
        {
            foreach (var (name, error) in IoNameTable.Check(document.IoNames))
            {
                if (error != null)
                    messages.Error(MessageCode.InvalidIoName, error, FindGates(document, name.Type, name.Id));
            }
        }

        /// <summary>Liefert die Zahl der benötigten Listen, auch wenn der Controller nicht so viele hat.</summary>
        private static int CheckLists(ProjectDocument document, Netlist netlist, MessageCollector messages)
        {
            foreach (var source in netlist.Sources)
            {
                // Der Verweis auf die nächste Liste belegt ebenfalls einen Platz in der Queue
                int events = source.Sinks.Count + Math.Max(0, GetListCount(source.Sinks.Count) - 1);
                if (events > MaxEventsAtOnce)
                {
                    messages.Warning(MessageCode.TooManyEvents,
                        $"{GetLabel(source.Source)} steuert {source.Sinks.Count} Eingänge zugleich an. Die Steuerung kann dabei Signale verlieren.",
                        FindGates(document, source.Source.GateType, source.Source.GateId));
                }
            }

            var branched = netlist.Sources.Where(s => GetListCount(s.Sinks.Count) > 0).ToList();
            int required = branched.Sum(s => GetListCount(s.Sinks.Count));
            if (required > EepromLayout.ListCount)
            {
                messages.Error(MessageCode.TooManyLists,
                    $"Zu viele Verzweigungen: Der Controller hat {EepromLayout.ListCount} Verteiler, gebraucht werden {required}. "
                    + $"Jeder Ausgang mit mehreren Zielen belegt mindestens einen: {string.Join(", ", branched.Select(s => GetLabel(s.Source)).Distinct())}.",
                    branched.SelectMany(s => FindGates(document, s.Source.GateType, s.Source.GateId)).Distinct().ToArray());
            }

            return required;
        }

        private static string GetLabel(NetlistPin pin) => $"{GatePool.Get(pin.GateType).Prefix}{pin.GateId}";

        private static MessageLocation[] FindGates(ProjectDocument document, GateType type, int id) => document.Pages
            .SelectMany((page, index) => page.Gates
                .Where(g => g.Type == type && g.Id == id)
                .Select(g => new MessageLocation(index, g.Key)))
            .ToArray();

        /// <summary>
        /// Listen für eine Quelle. Eine verkettete Liste verliert einen Eintrag an den Verweis auf die nächste,
        /// jede Liste bringt also netto 15 weitere Senken.
        /// </summary>
        private static int GetListCount(int sinkCount) =>
            sinkCount <= 1 ? 0 : (sinkCount - 1 + EepromLayout.ListEntries - 2) / (EepromLayout.ListEntries - 1);

        private byte[] Build(ProjectDocument document, Netlist netlist)
        {
            foreach (var gate in document.Pages.SelectMany(p => p.Gates))
                WriteSettings(gate);

            foreach (var (source, sinks) in netlist.Sources)
            {
                int address = EepromLayout.GetAddress(source.GateType, source.GateId) + (EepromLayout.TargetSize * source.Pin);
                WriteUInt16(address, Connect(sinks.Select(EepromLayout.GetInputId).ToList()));
            }

            foreach (var name in new IoNameTable(document.IoNames).Export())
                WriteName(name);

            EepromFormat.WritePage(_image);
            return _image;
        }

        /// <summary>Schreibt Typ und Zeiten; Eingänge und MDS haben keine.</summary>
        private void WriteSettings(GateDocument gate)
        {
            if (StandardGateModel.IsStandardType(gate.Type))
            {
                var model = new StandardGateModel(gate.Id!.Value, gate.Type);
                _image[EepromLayout.GetAddress(gate.Type, model.Id) + EepromLayout.StandardTypeOffset] = model.FirmwareTypeCode;
            }
            else if (DelayGateModel.IsDelayType(gate.Type))
            {
                var model = new DelayGateModel(gate.Id!.Value, gate.Type);
                model.ReadSettings(gate);
                int address = EepromLayout.GetAddress(gate.Type, model.Id);
                WriteUInt16(address + EepromLayout.DelayTime1Offset, model.Time1);
                WriteUInt16(address + EepromLayout.DelayTime2Offset, model.Time2); // ohne zweite Zeit 0, sonst ignoriert die Firmware das Gatter
                _image[address + EepromLayout.DelayTypeOffset] = model.FirmwareTypeCode;
            }
        }

        /// <summary>Liefert das Ziel für eine Quelle und legt bei mehreren Senken die nötigen Listen an.</summary>
        private ushort Connect(List<ushort> sinks)
        {
            if (sinks.Count <= 1)
                return sinks.Count == 0 ? EepromLayout.NotConnected : sinks[0];

            int first = _usedLists;
            int count = GetListCount(sinks.Count);
            _usedLists += count;

            for (int i = 0; i < count; i++)
            {
                var members = sinks.Skip(i * (EepromLayout.ListEntries - 1)).ToList();
                if (i < count - 1)
                {
                    members = members.Take(EepromLayout.ListEntries - 1).ToList();
                    members.Add(EepromLayout.GetListInputId(first + i + 1));
                }

                int address = EepromLayout.GetListAddress(first + i);
                _image[address] = (byte)members.Count;
                for (int m = 0; m < members.Count; m++)
                    WriteUInt16(address + EepromLayout.ListMembersOffset + (EepromLayout.TargetSize * m), members[m]);
            }

            return EepromLayout.GetListInputId(first);
        }

        private void WriteName(IoNameDocument name)
        {
            var target = _image.AsSpan(EepromLayout.GetNameAddress(name.Type, name.Id), IoPort.MaxNameBytes);
            target.Clear();
            Encoding.UTF8.GetBytes(name.Name, target);
        }

        private void WriteUInt16(int address, ushort value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(_image.AsSpan(address, 2), value);
    }
}
