using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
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
            var vm = CreateModelViewModel(gt);
            var m = vm.Model;
            var v = CreateView(gt, vm);

            return (m, v);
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

                // Sonderfunktionen
                GateType.Mds when vm is MdsGateViewModel mds => new MdsGateControl(mds),
                _ when vm is DelayGateViewModel delay => new DelayGateControl(delay),

                _ => throw new NotImplementedException($"Gate control for {gt} is not implemented yet."),
            };
        }

        private LogicGateBaseViewModel CreateModelViewModel(GateType gt)
        {
            int nextGateId = _IdMgr.GetId(-1, gt);
            if (nextGateId < 0)
                throw new InvalidOperationException($"Keine freie ID mehr für {GateTypeInfo.GetDisplayName(gt)} – Kapazität des Controllers erreicht.");

            switch (gt)
            {
                // TODO bei EA-Typen, Durchreichen des ID-Managers oder Event beim
                // Anpassen der ID, da diese den eigentlichen Ein/Ausgang bestimmt
                case GateType.DIn:
                    return new DigitalInputGateViewModel(new DigitalInputGateModel(nextGateId));

                case GateType.DOut:
                    return new DigitalOutputGateViewModel(new DigitalOutputGateModel(nextGateId));

                case GateType.VIn:
                    return new VirtualInputGateViewModel(new VirtualInputGateModel(nextGateId));

                case GateType.VOut:
                    return new VirtualOutputGateViewModel(new VirtualOutputGateModel(nextGateId));

                case GateType.And:
                case GateType.Or:
                case GateType.Xor:
                case GateType.Not:
                case GateType.Nand:
                case GateType.Nor:
                case GateType.RSFlipFlop:
                case GateType.TFlipFlop:
                    return new StandardGateViewModel(new StandardGateModel(nextGateId, gt));

                case GateType.Mds:
                    return new MdsGateViewModel(new MdsGateModel(nextGateId));

                case GateType.DelayOn:
                case GateType.DelayOff:
                case GateType.DelayOnOff:
                case GateType.DelayStoreOn:
                case GateType.DelayPulse:
                case GateType.DelayTriggerPulse:
                case GateType.DelayStairLight:
                    return new DelayGateViewModel(new DelayGateModel(nextGateId, gt));

                default:
                    throw new NotImplementedException();
            }
        }

        public void FreeId(LogicGateBaseModel gate)
        {
            if (!_IdMgr.FreeId(gate.Id, gate.GateType))
                throw new InvalidOperationException("double free or invalid id/type combination");
        }
    }
}
