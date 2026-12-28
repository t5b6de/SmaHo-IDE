# `SmaHo-C Debugger` & MCU Wire Protocol

Located in `SmaHo-C Debugger/`. Functional WPF TCP client (default `10.0.10.145:8234`) useful as the reference for future IDE <-> MCU communication. The authoritative protocol description is `../SmahoC-Firmware/docs/uart-protokoll.md` (firmware repo); it describes the UART side, the Debugger sends the same packets over TCP.

## Frame Format (`Packet.cs`, `MainWindow.xaml.cs`)
```
[0x5A Sync] [Length = 1 + Payload.Length] [Command (1 byte)] [Payload (N bytes)]
```
- The firmware accepts `1 <= Length <= 149`; the Debugger's receive check still allows 150. There is no packet checksum and no escaping.
- **CRC-8** (`crc8()` in `SmaHo-C Debugger/MainWindow.xaml.cs`): Reflected polynomial `0x8C` (LSB-first, init `0x00`). For `WRITE_EE`, `payload[0x82] = crc8(payload, offset: 2, len: 0x80)` (2-byte page/block ID + 128 data bytes + 1 CRC byte).

## Known Commands (`ShcCommand.cs`)
| Hex | Name | Notes |
|---|---|---|
| `0xFF` | `ST` | Status, 1 byte: `G` ok, `F` expander failure, `I` invalid command, `M` missing data, `P` invalid parameter/CRC, `R` controller was reset |
| `0xFE` | `INFO` | ASCII text message |
| `0x01` | `PING` | Returns `ST+OK` |
| `0x02` / `0xA2` / `0xB2` | `OUT` / `OUT_CHG` / `VOUT_CHG` | `(portnum, state)` |
| `0x03` | `IN_CHG` | Input change |
| `0x04` / `0xA4` / `0xB4` | `STATE_REQ` / `MCP_STATE_RES` / `VIO_STATE_RES` | Port/expander state |
| `0x05` / `0xA5` | `INFO_REQ` / `INFO_RES` | Device info |
| `0x06` / `0xA6` / `0xB6` | `CFG_RNAME` / `CFG_ANAME` / `CFG_WNAME` | I/O pin names `(flag i/o, num, ...)`; **not implemented in the firmware**, access names via the EEPROM pages instead |
| `0x0D` | `VINP_SET` | Virtual input trigger `(index, state)` |
| `0x0E` | `LED_CTR` | LED control `(index, state)` |
| `0xCC` | `ENTER_CFG` | Enter programming mode; the logic keeps running, but only `PING`, `READ_EE`, `WRITE_EE`, `CFG_COMMIT` are accepted |
| `0x0A` / `0xAA` / `0xBA` | `READ_EE` / `DATA_EE` / `WRITE_EE` | EEPROM 128-byte page read/write + 2-byte page number (big endian, 0–511) + CRC; `WRITE_EE` only in programming mode, answered with a `DATA_EE` echo |
| `0x0F` | `CFG_COMMIT` | Leave programming mode; re-initializes the logic if pages were written |
