# Connection to the Controller, `SmaHo-C Debugger` & MCU Wire Protocol

Located in `SmaHo-C Debugger/`. Functional WPF TCP client (default `10.0.10.145:8234`) kept as a reference; the IDE uses `SmaHo-C.Protocol` instead. The authoritative protocol description is `../SmahoC-Firmware/docs/uart-protokoll.md` (firmware repo); it describes the UART side, the Debugger sends the same packets over TCP.

## Library `SmaHo-C.Protocol` (`ControllerConnection.cs`, `PacketParser.cs`)
- `ControllerConnection.ConnectAsync` -> `PingAsync`, `ReadInfoAsync`, `ReadPageAsync`, `ReadEepromAsync`. `HostCommand` contains **only reading commands** until the upload is built; a test checks the list.
- **One open command** at a time (`ExecuteAsync`), 1 s timeout, 5 attempts (`ConnectionOptions`). Status packets do not say what they belong to, therefore:
  - `ST G` counts only after the command's own data packet. An earlier one belongs to an older command or its data was lost.
  - `DATA_EE` must carry the requested page and a correct CRC. Late or duplicate answers to other pages are skipped.
  - Everything received before sending is dropped. After a failed attempt the next one waits until no answers arrive for 200 ms (at most 1 s), because a late `ST G` could otherwise answer a command that expects only a status.
  - `ST R` and `ST F` are always events, never answers to the present commands. Events do not extend the timeout.
- **Parser**: no escaping, so lost bytes can make a `0x5A` inside data look like a start. Impossible lengths, also per known command, are skipped; an unfinished packet is dropped after a pause of 300 ms. Unknown commands are accepted.
- `ControllerException` carries a `ControllerError` (for code and tests) and a German message for the user.
- **For the upload**: `ExecuteAsync` repeats commands, so use it only for those that have the same effect twice. `WRITE_EE` does (compare the echo), `ENTER_CFG` does not: in programming mode it is answered with `ST I`. `INFO_REQ` is also refused there, so read the version first.

## Reading the Controller (`ControllerReadViewModel`, `Views/Controls/ControllerReadPanel`)
- `Werkzeuge > Schaltplan von Controller lesen` -> `MainWindow.ReadControllerAsync`. Address and port are an application setting (`AppSettings.Controller`, no default address); without an address a prompt leads to the settings.
- The editor stays **usable while reading**. Progress, result and errors are therefore shown in a panel above the status bar, not in message boxes that would appear in the middle of an edit. Only the user starts the next step there: save the image (`.bin`, all 64 KiB, the backup needed before an upload) or open it.
- Opening shares `OpenImageAsync` with the import of a file ([compiler.md](compiler.md), "Importing an Image"); the prompt for unsaved changes comes at that point. The panel stays open afterwards so that the image can still be saved.
- **All 512 pages** are read, not only the used ones, because the image is also the backup. There is no partial result.
- **Version**: firmware < 2.2 is refused before reading. The version says nothing about the content: after flashing, the EEPROM may still hold the layout of an older firmware (seen on the real controller). The decoder usually refuses it; the messages name this cause. All `0xFF` is a valid empty configuration.
- Closing the window cancels reading. Nothing connects at program start.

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
