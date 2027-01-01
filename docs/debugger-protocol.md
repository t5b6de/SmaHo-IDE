# Connection to the Controller, `SmaHo-C Debugger` & MCU Wire Protocol

Located in `SmaHo-C Debugger/`. Functional WPF TCP client (default `10.0.10.145:8234`) kept as a reference; the IDE uses `SmaHo-C.Protocol` instead. **The Debugger no longer works with current firmware**: it sends packets without the CRC-16, which the firmware drops without an answer. It is not adapted. The authoritative protocol description is `../SmahoC-Firmware/docs/uart-protokoll.md` (firmware repo); it describes the UART side, the IDE sends the same packets over TCP.

## Library `SmaHo-C.Protocol` (`ControllerConnection.cs`, `PacketParser.cs`)
- `ControllerConnection.ConnectAsync` -> `PingAsync`, `ReadInfoAsync`, `ReadPageAsync`, `ReadEepromAsync`; for the upload `TryReadInfoAsync`, `EnterConfigModeAsync`, `WritePageAsync`, `CommitAsync`. `HostCommand` contains **no switching commands** (`OUT`, `VINP_SET`, `LED_CTR`); a test checks the list.
- **One open command** at a time (`ExecuteAsync`), 1 s timeout, 5 attempts (`ConnectionOptions`). Status packets do not say what they belong to, therefore:
  - `ST G` counts only after the command's own data packet. An earlier one belongs to an older command or its data was lost.
  - `DATA_EE` must carry the requested page and a correct CRC-8. Late or duplicate answers to other pages are skipped.
  - Everything received before sending is dropped. After a failed attempt the next one waits until no answers arrive for 300 ms (at most 1 s; longer than the parser's pause, which can hold back an answer), because a late `ST G` could otherwise answer a command that expects only a status.
  - `ST F` is always an event, `ST R` too except at the start of the answer to `CFG_COMMIT`. Events do not extend the timeout.
- **Parser**: no escaping, so lost bytes can make a `0x5A` inside length, data or CRC look like a start. After an invalid length or a wrong CRC-16 the search continues **at the length byte**, never behind the supposed packet.
  - A false start with a large length would hold back a complete answer behind it. After 200 ms without data `ReceiveAsync` therefore calls `Flush`: every unfinished start is dropped and the rest searched again. This needs a timer; checking the pause only when new data arrives is too late, because nothing may follow an answer.
  - No length check per command: with a correct CRC-16 the packet is genuine, and newer firmware may append data. `ControllerConnection.HasRequiredData` only protects the evaluation from packets that are too short. Unknown commands are accepted.
- **Damaged packets** get no answer from the firmware, and the IDE drops them as well. Both end in a timeout and a repetition, finally `NoAnswer`. `WrongChecksum` only means the CRC-8 of a page inside an intact packet, which points to the controller and not to the line.
- **Old firmware** (up to 2.2 and early states of 2.3, packets without CRC-16) answers the `PING` with exactly `5A 02 FF 47`. The parser counts these bytes outside valid packets, also when split. Only `PingAsync` evaluates them, after the timeout and only if no valid packet has ever arrived on this connection, because they can occur in other data by chance. Result: `FirmwareTooOld`, and the connection refuses to send anything else. `PING` must therefore be the first command. There is no fallback to the old format.
- `ControllerException` carries a `ControllerError` (for code and tests) and a German message for the user.
- `ExecuteAsync` repeats commands, so use it only for those that have the same effect twice (not `ENTER_CFG` and `CFG_COMMIT`, see "Writing to the Controller").

## Reading the Controller (`ControllerReadViewModel`, `Views/Controls/ControllerReadPanel`)
- `Werkzeuge > Schaltplan von Controller lesen` -> `MainWindow.ReadControllerAsync`. Address and port are an application setting (`AppSettings.Controller`, no default address); without an address a prompt leads to the settings.
- The editor stays **usable while reading**. Progress, result and errors are therefore shown in a panel above the status bar, not in message boxes that would appear in the middle of an edit. Only the user starts the next step there: save the image (`.bin`, all 64 KiB, the backup needed before an upload) or open it.
- Opening shares `OpenImageAsync` with the import of a file ([compiler.md](compiler.md), "Importing an Image"); the prompt for unsaved changes comes at that point. The panel stays open afterwards so that the image can still be saved.
- **All 512 pages** are read, not only the used ones, because the image is also the backup. There is no partial result.
- **Version**: the connection needs the **current state of firmware 2.3** (`ControllerInfo.MinFirmware`, CRC-16); early states of 2.3 report the same number, so the messages ask for the current state and only the `PING` tells them apart. It says nothing about the content: after flashing, the EEPROM may still hold the layout of an older firmware (seen on the real controller).
- **Format** ([compiler.md](compiler.md), "Format Page"): any content is read completely and can be saved, the panel names the format; only opening depends on it. All `0xFF` is opened as an empty configuration.
- Closing the window cancels reading. Nothing connects at program start.

## Writing to the Controller (`ControllerWriteViewModel`, `Views/Controls/ControllerWritePanel`)
- `Werkzeuge > Schaltplan an Controller übertragen` -> `MainWindow.WriteControllerAsync` (compiles first, errors do not connect); `Sicherung an Controller zurückspielen...` -> `RestoreControllerAsync` (a `.bin` file). Both use the same path; the image is fixed before connecting, so editing continues. The question before writing is part of the panel for the same reason.
- **Sequence**: `PING`, version, read all 512 pages, compare, back up, ask, `ENTER_CFG`, write, `CFG_COMMIT`, read the managed pages again. Nothing changed = nothing written, no backup.
- **Pages** (`SmaHo-C.Core/Compiler/EepromUpdate.cs`): only changed pages of 0–44 (logic), 319–510 (names) and 511 (format page). The area between is neither compared nor written.
- **Order of writing**: the firmware reads its configuration live and the logic keeps running, so old and new gates are mixed for a while.
  1. Names first: no effect on the logic, a failure here leaves the old logic intact.
  2. Format page invalid (`0xFF`), only if the logic changes. From here on a restart gives empty logic instead of a mixture. The firmware checks the page only at the start and at `CFG_COMMIT`, so the running logic is not affected and the next steps are still needed.
  3. Blank everything that can start events: inputs (pages 0–5) and delays (29–31; a running delay reads its target when it ends, and a blank one does nothing). The outputs keep their state.
  4. Gates, then delays, inputs last. So nothing from outside reaches the logic until it is complete, and a failure leaves a passive controller.
  5. Valid format page, then `CFG_COMMIT`.
  - **Decision (2027-01-01)**: `uart-protokoll.md` §9.2 invalidates the format page before everything else. The IDE does it after the names, because otherwise a failure at a mere name would cost the old logic at the next restart. Nothing speaks against it: the firmware does not use the names for the logic, and the page is invalid before the first byte of the logic changes. If page 511 still holds old names of Q252–Q255, they are already safe in page 319 when it is overwritten; it has no valid CRC, so no separate step is needed. Exception: with a valid page of an **unknown version** it is invalidated first, because the pages of the names could hold logic there.
  - Blanking is skipped if only one logic page or only input pages change: writing one page is atomic enough, and inputs alone cannot form a dangerous mixture.
- **Reserved bytes** of a valid format page in the controller are kept (`EepromFormat.KeepReserved`). The merged image replaces `LastRequest`, because after an interrupted upload the controller no longer has them.
- **Unknown format version in the controller**: the question starts with a warning, since its firmware probably expects that version.
- **`EEP FMT ERR`** between `ST R` and `ST G` (`CommitResult.IsFormatRejected`): never a success, even if the comparison matches. The content does not show the rejection, so it is remembered per address for this session, and the next attempt writes the format page again instead of reporting "unchanged". If this text packet itself is lost, the rejection goes unnoticed; the protocol offers no way to ask for it.
- **Backup** (`Services/ControllerBackupFolder`): `Dokumente\SmaHo-C IDE\Sicherungen der Steuerung`, a new file for every upload, read back for comparison, never deleted automatically. No backup, no writing. If the controller was already in programming mode, the file name says that the content may be incomplete. The folder is connected only in `App.OnStartup`; without it (tests) nothing can be written.
- **Cancelling** and closing the window are possible until writing starts and again during the final check, not in between. Waiting times are bounded, so writing always ends.
- **Failures**: never `CFG_COMMIT` after an incomplete write. The message depends on the `Stage`: names, logic incomplete, format page possibly missing, or complete but unclear whether started. `Erneut versuchen` sends the same image again, also in programming mode. If the controller restarts while writing (`ST I` to `WRITE_EE`), programming mode is entered again and writing continues, because it would otherwise run with empty logic.
- **`ENTER_CFG` and `CFG_COMMIT`** are never repeated blindly: `INFO_REQ` tells afterwards whether programming mode is on (`ST I`) or off. `CFG_COMMIT` waits 5 s for `ST R` and then up to 30 s for `ST G`, because the initialization blocks the firmware: a good second with the configuration of the whole house according to the firmware docs, longer with very many gates. The limit is generous on purpose, giving up early would leave the result unclear.
- **`WRITE_EE`**: besides a different echo, the text `EEP WERR` counts as a failure even if the echo matches. If reading back fails as well, the firmware returns the received data unchanged.
- **Version in programming mode** is unknown. The last version read from this address in this session is used. Otherwise the question says "2.3 or newer": the answer to the `PING` proves the CRC-16 and thus a firmware with the same gates; whether it accepts the format shows only after `CFG_COMMIT`.
- **Restoring** (`MainWindow.PrepareRestore`), the file itself is never changed:
  - Format 2.2 is upgraded after a question, an unknown version is refused, a completely empty file becomes a valid empty configuration.
  - A damaged format page, dropped parts or an oscillating loop (does not compile) need an extra confirmation before connecting.
  - Without a valid format page and not decodable as 2.2 either, the file is probably from firmware 1.x/2.0/2.1. After a confirmation it is written **unchanged and without a valid format page**: the logic stays empty instead of running nonsense, and the old firmware finds everything in place after flashing it back. Here `EEP FMT ERR` is the expected result.
  - Data in the free area of the file is not written, the question mentions it.

## Frame Format (`Packet.cs`, `Crc16.cs`, `Crc8.cs`)
```
[0x5A Sync] [Length = 1 + Payload.Length + 2] [Command (1 byte)] [Payload (0-131 bytes)] [CRC-16 high] [CRC-16 low]
```
- `3 <= Length <= 134`. No escaping. `Packet.Data` is the payload without the CRC-16, which is added and checked only by `Packet.ToBytes` and `PacketParser`.
- **CRC-16/CCITT-FALSE** over length, command and payload: polynomial `0x1021`, init `0xFFFF`, not reflected, no final XOR. Calculated including the two CRC bytes the result is 0.
- Until firmware 2.2 (and in the Debugger): no CRC-16, `Length = 1 + Payload.Length`.
- **CRC-8** of an EEPROM page, additionally and part of the payload: Reflected polynomial `0x8C` (LSB-first, init `0x00`). For `WRITE_EE`, `payload[0x82] = crc8(payload, offset: 2, len: 0x80)` (2-byte page/block ID + 128 data bytes + 1 CRC byte).

## Known Commands (`ShcCommand.cs`)
| Hex | Name | Notes |
|---|---|---|
| `0xFF` | `ST` | Status, 1 byte: `G` ok, `F` expander failure, `I` invalid command, `M` missing data, `P` invalid parameter/CRC-8, `R` controller was reset |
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
| `0x0A` / `0xAA` / `0xBA` | `READ_EE` / `DATA_EE` / `WRITE_EE` | EEPROM 128-byte page read/write + 2-byte page number (big endian, 0–511) + CRC-8; `WRITE_EE` only in programming mode, answered with a `DATA_EE` echo |
| `0x0F` | `CFG_COMMIT` | Leave programming mode; re-initializes the logic if pages were written |
