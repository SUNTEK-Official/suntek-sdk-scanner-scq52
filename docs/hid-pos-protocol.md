# USB HID-POS Protocol Reference

This document specifies the 64-byte USB HID-POS framing implemented identically by both the Android SDK (`com.scanner.hidpos.HidPosProtocol`) and the Windows SDK (`HidPosScanner.HidPosProtocol`).

---

## 1. Supported USB Device Identifiers (`VID:PID`)

The SDKs search for attached USB HID devices matching the following default identifier list in priority order:

| Priority | Vendor ID (Hex / Dec) | Product ID (Hex / Dec) | Description |
| :---: | :--- | :--- | :--- |
| 1 | `0x0C2E` (`3118`) | `0x0967` (`2407`) | Primary HID-POS scanner interface |
| 2 | `0x0C2E` (`3118`) | `0x0B93` (`2963`) | Alternate HID-POS product ID |
| 3 | `0x060E` (`1550`) | `0x0960` (`2400`) | Alternate vendor/product ID (observed in USB HID Keyboard mode before switching) |
| 4 | `0x060E` (`1550`) | `0x0967` (`2407`) | Alternate vendor/product ID (observed in USB HID-POS mode after switching) |

> [!NOTE]
> Custom `VID:PID` pairs can be added or substituted at runtime through `ScannerConfig.Builder`.

---

## 2. Input Report Format (Device to Host, 64 Bytes)

Decoded barcode data is transferred from the scanner over a 64-byte HID Input Report:

| Byte Offset | Size | Field | Description |
| :---: | :---: | :--- | :--- |
| `0` | 1 | `ReportId` | Input Report ID (typically `0x02`; `ReportAssembler` validates frame length rather than hardcoding `0x02` for firmware compatibility) |
| `1` | 1 | `PayloadLength` | **Unsigned** number of valid decoded bytes in this packet (protocol ceiling `58`; `0x060E:0x0967` descriptor uses `0` - `56` bytes) |
| `2..4` | 3 | `SymbologyHeader` | 3-byte AIM symbology identifier (for example, `0x5D 0x45 0x30` = `"]E0"` for EAN-13; preserved from packet 1) |
| `5..(5 + PayloadLength - 1)` | `0..58` | `Payload` | Decoded barcode byte sequence (UTF-8 decoded in `ScanResult`; default config includes trailing CR `0x0D`) |
| `(5 + PayloadLength)..62` | - | `Padding / Reserved` | Zero padding up to byte `60`; on `0x060E:0x0967`, bytes `61..62` carry a 2-byte reserved field (observed `0x64 0x45`) |
| `63` | 1 | `ContinuationFlag` | `0x00` = final packet; non-zero = additional packets follow |

### Real Hardware Verification Notes (`0x060E:0x0967`)

- Verified `MaxInputReportSize = 64`, `MaxOutputReportSize = 64`, `MaxFeatureReportSize = 2`, `UsagePage = 0x008C`, `Usage = 0x02` (exact 64-byte reports, no leading `0x00` byte).
- Default scanner output appends a trailing carriage return (`0x0D`, `\r`), which is included in `PayloadLength`. Applications expecting bare barcode digits should trim trailing `\r` / `\n`.
- Example captured EAN-13 packet:

```text
02 0e 5d 45 30 34 38 39 34 38 31 39 39 39 32 35 30 34 0d 00 ... 00 64 45 00
```

  - `02` = Report ID, `0e` = 14 bytes, `5d 45 30` = `"]E0"` (EAN-13), `4894819992504\r` = payload, `64 45` = bytes `61..62`, `00` = final packet.
- Observed AIM symbology headers on hardware: `5d 45 30` (`"]E0"`, EAN-13), `5d 43 30` (`"]C0"`, Code 128), and `5d 51 31` (`"]Q1"`, QR multi-packet). On repeated back-to-back scans of the same Code 128 or QR code, some firmware revisions clear the middle AIM byte (`5d 00 30` / `5d 00 31`) while keeping the payload intact.
- Protocol ceiling remains `MAX_PAYLOAD_PER_REPORT = 58` to preserve compatibility with alternate firmware revisions whose data field spans bytes `5..62`.

### Multi-Packet Reassembly Rules

1. The assembler appends `PayloadLength` bytes from offset `5` of each incoming packet.
2. `SymbologyHeader` (`bytes[2..4]`) is captured from the first packet of the sequence.
3. If `ContinuationFlag` (`byte[63]`) is non-zero, the assembler retains state and waits for the next report.
4. When `ContinuationFlag == 0x00`, the assembled buffer is returned as an immutable `ScanResult` and the assembler resets.
5. Packets with `length < 6`, `PayloadLength > min(length - 5, 58)`, or cumulative length exceeding `maxBarcodeBytes` (default `8192`) fail closed and reset partial state.

### Windows 65-Byte Report Descriptor Note

Certain Windows HID descriptors report `InputReportByteLength = 65` by prepending a leading `0x00` report-number byte ahead of `ReportId` (`0x02`). `HidPosProtocol.GetReportOffset(...)` detects this pattern (`rawBuffer[0] == 0x00 && rawBuffer[1] == 0x02`) and shifts parsing by 1 byte automatically.

---

## 3. Software Trigger Output Report (Host to Device, 64 Bytes)

Host applications can trigger or cancel decoding using a 64-byte HID Output Report (`ReportId = 0x04`):

| Byte Offset | `START_DECODE` (`1`) | `STOP_DECODE` (`2`) | Description |
| :---: | :---: | :---: | :--- |
| `0` | `0x04` | `0x04` | Output Report ID |
| `1` | `0x04` | `0x04` | Command payload length (`4` bytes) |
| `2` | `0x16` (`SYN`) | `0x16` (`SYN`) | Command prefix |
| `3` | `0x54` (`'T'`) | `0x55` (`'U'`) | Start / Stop trigger action |
| `4` | `0x0D` (`CR`) | `0x0D` (`CR`) | Carriage return terminator |
| `5` | `0x21` (`'!'`) | `0x21` (`'!'`) | Immediate execute suffix |
| `6..63` | `0x00` | `0x00` | Zero padding to 64 bytes |

> [!NOTE]
> The `0x04` 64-byte `SYN T CR !` / `SYN U CR !` format reflects the legacy specification. On `0x060E:0x0967` hardware, the HID descriptor declares `OUTPUT ID = 0x04` as a 2-byte bitfield (`bit 1 = Prevent Read`, `bit 2 = Initiate Barcode Read`) and `OUTPUT ID = 0xFD` as a 64-byte serial command report. Software trigger behavior should be confirmed on target Android/Windows Interrupt OUT endpoints against your shipped firmware revision.

---

## 4. Serial Command Passthrough Report (`0xFD`, 64 Bytes)

Both SDKs expose `sendSerialCommand` / `SendSerialCommand` to send escaped command strings over vendor Output Report ID `0xFD`:

| Byte Offset | Size | Field | Description |
| :---: | :---: | :--- | :--- |
| `0` | 1 | `ReportId` | Serial passthrough report ID (`0xFD`) |
| `1` | 1 | `PayloadLength` | Translated payload length (`1` - `62` bytes) |
| `2..(2 + PayloadLength - 1)` | `1..62` | `Payload` | Translated command bytes |
| `(2 + PayloadLength)..63` | - | `Padding` | Zero padding to 64 bytes |

### Supported Escape Sequences

| Sequence | Output Byte | Description |
| :--- | :--- | :--- |
| `\r` | `0x0D` | Carriage return |
| `\n` | `0x0A` | Line feed |
| `\t` | `0x09` | Horizontal tab |
| `\v` | `0x0B` | Vertical tab |
| `\a` | `0x07` | Bell |
| `\\` | `0x5C` | Literal backslash |
| `\xHH` | `0xHH` | Two-digit hexadecimal byte |
| `\ooo` | `0x00..0xFF` | Three-digit octal byte |
