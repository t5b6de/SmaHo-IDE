namespace SmaHo_C_IDE.Core.Tests.V1
{
    /// <summary>
    /// Logikprozessor der Firmware ab 2.2, nachgebildet nach <c>logikprozessor.md</c> und <c>logicprocessor.c</c>. Läuft direkt mit
    /// dem EEPROM-Abbild und kennt nur die Gatter, die der Konverter benutzt.
    /// </summary>
    internal sealed class LogicSimulator
    {
        private const int NotConnected = 0xFFFF;
        private const int StandardBase = 0x0300;
        private const int DelayBase = 0x0EB8;
        private const int MdsBase = 0x0FF3;
        private const int ListBase = 0x10A7;

        private readonly byte[] _image;
        private readonly Queue<(int Target, bool State)> _queue = new();
        private readonly int[] _standard = new int[1000];
        private readonly (int Timer, bool Trigger, bool Value)[] _delays = new (int, bool, bool)[45];
        private readonly (int Pins, int Mode)[] _mds = new (int, int)[30];

        public LogicSimulator(byte[] image)
        {
            _image = image;
        }

        public bool[] Outputs { get; } = new bool[256];

        public void Start(IEnumerable<int> activeInputs)
        {
            // Offene Pins von AND gelten als 1
            var used = GetAllTargets().Where(t => t < 4 * _standard.Length).ToHashSet();
            for (int id = 0; id < _standard.Length; id++)
            {
                if (GetStandardType(id) == 0)
                    _standard[id] = Enumerable.Range(0, 4).Where(pin => !used.Contains((4 * id) + pin)).Sum(pin => 1 << pin);
            }

            for (int id = 0; id < _standard.Length; id++)
            {
                if (GetStandardType(id) is 0 or 1 or 2 && Calculate(id))
                    Send(ReadUInt16(StandardBase + (3 * id)), true);
                Settle();
            }

            foreach (int input in activeInputs.Order())
                SetInput(input, true);
        }

        public void SetInput(int input, bool state)
        {
            Send(ReadUInt16(2 * input), state);
            Settle();
        }

        public void Tick()
        {
            for (int id = 0; id < _delays.Length; id++)
            {
                ref var delay = ref _delays[id];
                if (delay.Timer == 0 || --delay.Timer > 0)
                    continue;

                int address = DelayBase + (7 * id);
                if (_image[address + 6] == 2) // Ein-/Ausschaltverzögerung
                {
                    Send(ReadUInt16(address), delay.Value);
                }
                else if (!delay.Value) // Wischrelais: Ende des Impulses, danach die Sperrzeit
                {
                    delay.Value = true;
                    Send(ReadUInt16(address), false);
                    delay.Timer = ReadUInt16(address + 4) + 1;
                }
            }

            Settle();
        }

        private IEnumerable<int> GetAllTargets() => Enumerable.Range(0, 384).Select(i => 2 * i)
            .Concat(Enumerable.Range(0, 1000).Select(i => StandardBase + (3 * i)))
            .Concat(Enumerable.Range(0, 45).Select(i => DelayBase + (7 * i)))
            .Concat(Enumerable.Range(0, 90).Select(i => MdsBase + (2 * i)))
            .Concat(Enumerable.Range(0, 45).Where(i => _image[ListBase + (33 * i)] <= 16)
                .SelectMany(i => Enumerable.Range(0, _image[ListBase + (33 * i)]).Select(m => ListBase + (33 * i) + 1 + (2 * m))))
            .Select(ReadUInt16);

        private void Settle()
        {
            for (int events = 0; _queue.TryDequeue(out var next); events++)
            {
                if (events > 1000)
                    throw new InvalidOperationException("Die Schaltung schwingt.");
                Work(next.Target, next.State);
            }
        }

        private void Send(int target, bool state)
        {
            if (target == NotConnected)
                return;
            if (_queue.Count >= 127)
                throw new InvalidOperationException("Die Queue der Firmware läuft über.");
            _queue.Enqueue((target, state));
        }

        private void Work(int target, bool state)
        {
            int gate = target >> 2;
            int pin = target & 3;
            if (target >= 0xFC00)
                Outputs[target - 0xFC00] = state;
            else if (gate < 1000)
                WorkStandard(gate, pin, state);
            else if (gate < 1045)
                WorkDelay(gate - 1000, pin, state);
            else if (gate < 1075)
                WorkMds(gate - 1045, pin, state);
            else
                WorkList(ListBase + (33 * (gate - 1075)), state);
        }

        private int GetStandardType(int id) => _image[StandardBase + (3 * id) + 2];

        private bool Calculate(int id) => GetStandardType(id) switch
        {
            0 => _standard[id] == 0b1111, // AND
            1 => _standard[id] != 0, // OR
            2 => (_standard[id] & 1) == 0, // NOT
            _ => throw new NotSupportedException()
        };

        private void WorkStandard(int id, int pin, bool state)
        {
            int old = _standard[id];
            int current = state ? old | (1 << pin) : old & ~(1 << pin);
            if (current == old)
                return;

            _standard[id] = current;
            int target = ReadUInt16(StandardBase + (3 * id));
            switch (GetStandardType(id))
            {
                case 6: // RS-Flipflop, Zustand in Bit 2; beide Eingänge 1 = unverändert
                    if ((current & 3) is not (1 or 2) || ((current & 3) == 1) == ((current & 4) != 0))
                        return;
                    _standard[id] ^= 4;
                    Send(target, (_standard[id] & 4) != 0);
                    break;
                case 7: // T-Flipflop, Zustand in Bit 1
                    if (!state)
                        return;
                    _standard[id] ^= 2;
                    Send(target, (_standard[id] & 2) != 0);
                    break;
                default:
                    Send(target, Calculate(id));
                    break;
            }
        }

        private void WorkDelay(int id, int pin, bool state)
        {
            ref var delay = ref _delays[id];
            if (pin != 0)
                throw new NotSupportedException();
            if (delay.Trigger == state)
                return;

            delay.Trigger = state;
            int address = DelayBase + (7 * id);
            int target = ReadUInt16(address);
            int time1 = ReadUInt16(address + 2);
            switch (_image[address + 6])
            {
                case 2 when state:
                    (delay.Timer, delay.Value) = (time1 + 1, true);
                    Send(target, false);
                    break;
                case 2:
                    delay.Value = false;
                    if (delay.Timer == 0)
                    {
                        delay.Timer = ReadUInt16(address + 4) + 1;
                    }
                    else
                    {
                        delay.Timer = 0;
                        Send(target, false);
                    }

                    break;
                case 5:
                    if (!state || delay.Timer > 0)
                        return;
                    (delay.Timer, delay.Value) = (time1 + 1, false);
                    Send(target, true);
                    break;
                default:
                    throw new NotSupportedException();
            }
        }

        private void WorkMds(int id, int pin, bool state)
        {
            ref var mds = ref _mds[id];
            int pins = state ? mds.Pins | (1 << pin) : mds.Pins & ~(1 << pin);
            if (pins == mds.Pins)
                return;

            mds.Pins = pins;
            int address = MdsBase + (6 * id);
            if (pin == 0)
            {
                if (mds.Mode == 0)
                    Send(ReadUInt16(address), state);
            }
            else if (state)
            {
                mds.Mode = (mds.Mode + (pin == 1 ? 1 : 2)) % 3; // AUTO, EIN, AUS
                Send(ReadUInt16(address), mds.Mode == 0 ? (pins & 1) != 0 : mds.Mode == 1);
                Send(ReadUInt16(address + 2), mds.Mode == 2); // Off
                Send(ReadUInt16(address + 4), mds.Mode == 1); // On
            }
        }

        private void WorkList(int address, bool state)
        {
            for (int i = 0; i < _image[address]; i++)
                Send(ReadUInt16(address + 1 + (2 * i)), state);
        }

        private int ReadUInt16(int address) => BitConverter.ToUInt16(_image, address);
    }
}
