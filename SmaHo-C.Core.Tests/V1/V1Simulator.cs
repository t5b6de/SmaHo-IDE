namespace SmaHo_C_IDE.Core.Tests.V1
{
    /// <summary>
    /// Verhalten der Firmware 1.20, nachgebildet nach <c>shc.c</c> (<c>shc_init</c>, <c>shc_handle_io</c>,
    /// <c>shc_handle_tmr</c>, <c>shc_set_tmr</c>) für die Funktionen, die der Konverter kennt.
    /// </summary>
    /// <param name="extraTicks">Verlängert alle Zeiten, um den zusätzlichen Takt der neuen Firmware auszugleichen.</param>
    internal sealed class V1Simulator(byte[] eeprom, int extraTicks = 0)
    {
        private enum Mode { Stop, Off, On, BlinkOff, BlinkOn }

        private sealed class Timer
        {
            public Mode Mode;
            public int Group;
            public int Counter;
        }

        private readonly bool[] _pins = new bool[256];
        private readonly bool[] _lastInput = new bool[256];
        private readonly byte[] _mdsStates = new byte[16];
        private readonly Timer[] _timers = Enumerable.Range(0, 16).Select(_ => new Timer()).ToArray();

        public bool[] Outputs { get; } = new bool[256];

        public void Start(IEnumerable<int> activeInputs)
        {
            foreach (int input in activeInputs)
                _pins[input] = true;
            for (int i = 0; i < 16; i++)
                _mdsStates[i] = eeprom[0x1200 + (4 * i)];

            // Eingänge der Erweiterungsplatinen kommen beim Start nicht vor
            for (int i = 0; i < 64; i++)
            {
                _lastInput[i] = _pins[i];
                HandleInput(i, _pins[i]);
            }
        }

        /// <summary>Gemeldet wird immer das ganze Byte, darin fallen auch frühere, noch unbekannte Änderungen auf.</summary>
        public void SetInput(int input, bool state)
        {
            _pins[input] = state;
            for (int i = input & ~7; i <= (input | 7); i++)
            {
                if (_pins[i] == _lastInput[i])
                    continue;
                _lastInput[i] = _pins[i];
                HandleInput(i, _pins[i]);
            }
        }

        public void Tick()
        {
            foreach (var timer in _timers.Where(t => t.Mode != Mode.Stop))
            {
                if (--timer.Counter > 0)
                    continue;

                (timer.Mode, bool? state) = timer.Mode switch
                {
                    Mode.BlinkOn => (Mode.BlinkOff, false),
                    Mode.BlinkOff => (Mode.BlinkOn, true),
                    Mode.On => (Mode.Off, false),
                    _ => (Mode.Stop, (bool?)null)
                };
                if (state is not { } on)
                    continue;
                timer.Counter = GetTime(timer.Group, on);
                SetGroup(timer.Group, on);
            }
        }

        private void HandleInput(int input, bool state)
        {
            int target = eeprom[(2 * input) + 1];
            switch (eeprom[2 * input])
            {
                case 0x02 when state:
                    var outputs = GetOutputs(target);
                    if (outputs.Length > 0)
                        SetGroup(target, !Outputs[outputs[0]]);
                    break;
                case 0x08 when state:
                    ToggleMds(target);
                    break;
                case 0x09:
                    _mdsStates[target] = (byte)((_mdsStates[target] & 0x7F) | (state ? 0x80 : 0));
                    if ((_mdsStates[target] & 0x7F) == 0)
                        SetGroup(eeprom[0x1200 + (4 * target) + 1], state);
                    break;
                case 0x0B:
                    SetBlinking(target, state);
                    break;
                case 0x0C when state:
                    if (FindTimer(target) is { Mode: Mode.Stop } timer)
                        StartTimer(timer, target, Mode.On);
                    break;
            }
        }

        private void ToggleMds(int index)
        {
            bool signal = (_mdsStates[index] & 0x80) != 0;
            int mode = ((_mdsStates[index] & 0x7F) + 1) % 3; // AUTO, EIN, AUS
            var config = eeprom.AsSpan(0x1200 + (4 * index), 4);
            SetGroup(config[1], mode == 0 ? signal : mode == 1);
            SetGroup(config[2], mode == 1);
            SetGroup(config[3], mode == 2);
            _mdsStates[index] = (byte)(mode | (signal ? 0x80 : 0));
        }

        private void SetBlinking(int group, bool state)
        {
            var timer = FindTimer(group);
            switch (timer.Mode, state)
            {
                case (Mode.Stop, true): StartTimer(timer, group, Mode.BlinkOn); break;
                case (Mode.On, true): timer.Mode = Mode.BlinkOn; break;
                case (Mode.Off, true): timer.Mode = Mode.BlinkOff; break;
                case (Mode.BlinkOn, false): timer.Mode = Mode.On; break;
                case (Mode.BlinkOff, false): timer.Mode = Mode.Off; break;
            }
        }

        private Timer FindTimer(int group) => Array.Find(_timers, t => t.Group == group) ?? _timers.First(t => t.Mode == Mode.Stop);

        private void StartTimer(Timer timer, int group, Mode mode)
        {
            (timer.Group, timer.Mode, timer.Counter) = (group, mode, GetTime(group, true));
            SetGroup(group, true);
        }

        private int GetTime(int group, bool on) => BitConverter.ToUInt16(eeprom, 0x0100 + (16 * group) + (on ? 12 : 14)) + extraTicks;

        private byte[] GetOutputs(int group)
        {
            int address = 0x0100 + (16 * group);
            return eeprom[address] <= 10 ? eeprom.AsSpan(address + 1, eeprom[address]).ToArray() : [];
        }

        private void SetGroup(int group, bool state)
        {
            foreach (byte output in GetOutputs(group))
                Outputs[output] = state;
        }
    }
}
