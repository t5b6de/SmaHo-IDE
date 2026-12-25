using SmaHo_C_IDE.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SmaHo_C_IDE.Helper
{
    internal class IdManager
    {
        // Arrays beinhalten nur bools, index = ID, true = verwendet, false = frei
        private bool[] _DefaultGateIDs, _DelayGateIDs, _MdsGateIds;
        private bool[] _DOut, _DIn, _VOut, _VIn;
        public IdManager()
        {
            // TODO: dynamisch gestalten, je nach Mikrocontroller. Hier erstmal noch "Standardmengen"
            /*
             * 
                #define GATE_COUNT_STD 250
                #define GATE_COUNT_DELAY 30
                #define GATE_COUNT_MDS 20
                #define GATE_COUNT_LIST 30
                #define GATE_LIST_ENTRIES 16 
             */
            // Nach Initialisierung sind erst einmal alle False.
            _DIn = new bool[IoPort.GetCount(GateType.DIn)];
            _DOut = new bool[IoPort.GetCount(GateType.DOut)];
            _VIn = new bool[IoPort.GetCount(GateType.VIn)];
            _VOut = new bool[IoPort.GetCount(GateType.VOut)];

            _DefaultGateIDs = new bool[250];
            _DelayGateIDs = new bool[30];
            _MdsGateIds = new bool[20];
        }

        private bool[] GetPool(GateType type)
        {
            return type switch
            {
                GateType.DIn => _DIn,
                GateType.DOut => _DOut,
                GateType.VIn => _VIn,
                GateType.VOut => _VOut,
                GateType.And or GateType.Or or GateType.Xor or GateType.Not
                    or GateType.Nand or GateType.Nor or GateType.RSFlipFlop
                    or GateType.TFlipFlop => _DefaultGateIDs,
                GateType.Mds => _MdsGateIds,
                GateType.DelayOn or GateType.DelayOff or GateType.DelayOnOff
                    or GateType.DelayStoreOn or GateType.DelayPulse
                    or GateType.DelayTriggerPulse or GateType.DelayStairLight => _DelayGateIDs,
                _ => throw new NotImplementedException(),
            };
        }

        /// <summary>
        /// Gibt eine freie ID für ein Gatter der angegebenen Art zurück
        /// </summary>
        /// <param name="id"> Größer gleich 0: Wunsch-ID, beim laden, kleiner 0 nächste freie.</param>
        /// <param name="type">GateTyp, für die diese ID ermittelt und reserviert werden soll</param>
        /// <returns>Nächste/Gewünschte Gate-ID, -1 wenn nichts frei.</returns>
        /// <exception cref="NotImplementedException">Wird geworfen, wenn GateType ungültig ist.</exception>
        public int GetId(int id, GateType type)
        {
            bool[] dst = GetPool(type);

            if (id < 0) // nächste Freie erhalten
            {
                for (int i = 0; i < dst.Length; i++)
                {
                    if (dst[i])
                        continue;

                    dst[i] = true;
                    return i;
                }

                return -1;
            }
            else // Spezifische ID erhalten
            {
                if (id >= dst.Length || dst[id])
                    return -1;

                dst[id] = true;
                return id;
            }
        }

        public bool FreeId(int id, GateType type)
        {
            bool[] dst = GetPool(type);

            if (id < 0 || id >= dst.Length || !dst[id])
                return false;

            dst[id] = false;
            return true;
        }
    }
}
