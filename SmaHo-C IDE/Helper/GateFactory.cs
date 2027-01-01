using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Printing;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace SmaHo_C_IDE.Helper
{
    class GateFactory
    {
        private IdManager _IdMgr;
        public GateFactory(IdManager mgr)
        {
            _IdMgr = mgr;
        }

        public (LogicGateBaseModel, LogicGateBaseControl) CreateGate(GateType gt)
        {
            if (SignalFlagModel.IsSignalType(gt))
                return CreateWithReservedId(gt, LogicGateBaseModel.PlaceholderId);

            int nextGateId = _IdMgr.GetId(-1, gt);
            if (nextGateId < 0)
                throw new InvalidOperationException($"Keine freie ID mehr für {GateTypeInfo.GetDisplayName(gt)} – Kapazität des Controllers erreicht.");

            return CreateWithReservedId(gt, nextGateId);
        }

        /// <summary>Stellt ein gespeichertes Gatter mit seiner ID und seinen Einstellungen wieder her (ohne Position).</summary>
        /// <exception cref="InvalidDataException">ID ungültig oder doppelt, Typ oder Einstellungen ungültig.</exception>
        public (LogicGateBaseModel, LogicGateBaseControl) RestoreGate(GateDocument document)
        {
            if (document.Type == GateType.None)
                throw new InvalidDataException("Gatter ohne Typ in der Projektdatei.");

            string name = GateTypeInfo.GetDisplayName(document.Type);
            int id = LogicGateBaseModel.PlaceholderId;
            if (SignalFlagModel.IsSignalType(document.Type))
            {
                if (document.Id != null)
                    throw new InvalidDataException($"{name}: Signal-Flaggen haben keine ID.");
            }
            else
            {
                id = document.Id ?? throw new InvalidDataException($"{name}: ID fehlt.");
                if (id < 0 || _IdMgr.GetId(id, document.Type) < 0)
                    throw new InvalidDataException($"{name}: ID {id} ist ungültig oder doppelt vergeben.");
            }

            var (model, control) = CreateWithReservedId(document.Type, id);
            try
            {
                model.ReadSettings(document);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidDataException($"{name} {document.Id}: {ex.Message}", ex);
            }

            control.ViewModel.NotifySettingsApplied();
            return (model, control);
        }

        private (LogicGateBaseModel, LogicGateBaseControl) CreateWithReservedId(GateType gt, int id)
        {
            var vm = CreateModelViewModel(gt, id);
            var m = vm.Model;
            var v = CreateView(gt, vm);

            return (m, v);
        }

        /// <summary>
        /// Erzeugt ein reines Anzeige-Gatter mit Platzhalter-ID. Es wird keine ID reserviert,
        /// das Control darf daher ohne <see cref="FreeId"/> verworfen werden.
        /// </summary>
        public LogicGateBaseControl CreatePreview(GateType gt)
        {
            return CreateView(gt, CreateModelViewModel(gt, LogicGateBaseModel.PlaceholderId));
        }

        private LogicGateBaseControl CreateView(GateType gt, LogicGateBaseViewModel vm)
        {
            return gt switch
            {
                // Standardgatter
                GateType.And when vm is StandardGateViewModel std => new LogicAndGateControl(std),
                GateType.Or when vm is StandardGateViewModel std => new LogicOrGateControl(std),
                GateType.Nand when vm is StandardGateViewModel std => new LogicNandGateControl(std),
                GateType.Nor when vm is StandardGateViewModel std => new LogicNorGateControl(std),
                GateType.Xor when vm is StandardGateViewModel std => new LogicXorGateControl(std),
                GateType.Not when vm is StandardGateViewModel std => new LogicNotGateControl(std),
                GateType.RSFlipFlop when vm is StandardGateViewModel std => new RsFlipFlopGateControl(std),
                GateType.TFlipFlop when vm is StandardGateViewModel std => new TFlipFlopGateControl(std),

                // E/A
                GateType.DIn when vm is DigitalInputGateViewModel din => new DigitalInputGateControl(din),
                GateType.DOut when vm is DigitalOutputGateViewModel dout => new DigitalOutputGateControl(dout),
                GateType.VIn when vm is VirtualInputGateViewModel vin => new VirtualInputGateControl(vin),
                GateType.VOut when vm is VirtualOutputGateViewModel vout => new VirtualOutputGateControl(vout),
                GateType.Led when vm is LedGateViewModel led => new LedGateControl(led),

                // Sonderfunktionen
                GateType.Mds when vm is MdsGateViewModel mds => new MdsGateControl(mds),
                _ when vm is SignalFlagViewModel signal => new SignalFlagControl(signal),
                _ when vm is DelayGateViewModel delay => new DelayGateControl(delay),

                _ => throw new NotImplementedException($"Gate control for {gt} is not implemented yet."),
            };
        }

        private LogicGateBaseViewModel CreateModelViewModel(GateType gt, int id)
        {
            switch (gt)
            {
                case GateType.DIn:
                    return new DigitalInputGateViewModel(new DigitalInputGateModel(id));

                case GateType.DOut:
                    return new DigitalOutputGateViewModel(new DigitalOutputGateModel(id));

                case GateType.VIn:
                    return new VirtualInputGateViewModel(new VirtualInputGateModel(id));

                case GateType.VOut:
                    return new VirtualOutputGateViewModel(new VirtualOutputGateModel(id));

                case GateType.Led:
                    return new LedGateViewModel(new LedGateModel(id));

                case GateType.And:
                case GateType.Or:
                case GateType.Xor:
                case GateType.Not:
                case GateType.Nand:
                case GateType.Nor:
                case GateType.RSFlipFlop:
                case GateType.TFlipFlop:
                    return new StandardGateViewModel(new StandardGateModel(id, gt));

                case GateType.Mds:
                    return new MdsGateViewModel(new MdsGateModel(id));

                case GateType.DelayOn:
                case GateType.DelayOff:
                case GateType.DelayOnOff:
                case GateType.DelayStoreOn:
                case GateType.DelayPulse:
                case GateType.DelayTriggerPulse:
                case GateType.DelayStairLight:
                    return new DelayGateViewModel(new DelayGateModel(id, gt));

                case GateType.SignalSource:
                case GateType.SignalTarget:
                    return new SignalFlagViewModel(new SignalFlagModel(gt));

                default:
                    throw new NotImplementedException();
            }
        }

        /// <summary>Belegt die ID eines bereits vorhandenen Gatters.</summary>
        /// <exception cref="InvalidDataException">ID bereits vergeben.</exception>
        public void ReserveId(LogicGateBaseModel gate)
        {
            if (gate.HasControllerId && _IdMgr.GetId(gate.Id, gate.GateType) < 0)
                throw new InvalidDataException($"{GateTypeInfo.GetDisplayName(gate.GateType)}: ID {gate.Id} ist doppelt vergeben.");
        }

        /// <summary>Setzt einen Ein-/Ausgang auf einen anderen, freien Port.</summary>
        /// <exception cref="InvalidOperationException">Port unbekannt oder belegt; das Gatter bleibt unverändert.</exception>
        public void MoveToFreePort(IoGateModel gate, int id)
        {
            if (id < 0 || _IdMgr.GetId(id, gate.GateType) < 0)
                throw new InvalidOperationException($"Der Port {IoPort.GetLabel(gate.GateType, id)} ist nicht frei.");

            FreeId(gate);
            gate.SetPort(id);
        }

        public void FreeId(LogicGateBaseModel gate)
        {
            if (gate.HasControllerId && !_IdMgr.FreeId(gate.Id, gate.GateType))
                throw new InvalidOperationException("double free or invalid id/type combination");
        }
    }
}
