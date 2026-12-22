# Changelog

All notable changes to this repository are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-12-22

### Added
- Initial release of the Android USB HID-POS SDK (`com.scanner.hidpos`, `hidpos-scanner-1.0.0.jar`) targeting API 24 through API 35.
- Initial release of the Windows `netstandard2.0` AnyCPU HID-POS SDK (`HidPosScanner`, `HidPosScanner.dll`) supporting both x86 and x64 processes without native wrapper DLLs.
- Complete 64-byte HID-POS protocol framing, unsigned payload length decoding, multi-packet reassembly, software trigger commands (`START_DECODE` / `STOP_DECODE`), and `0xFD` escaped serial command passthrough.
- Dependency-free protocol self-tests and sample applications for both Android and Windows.
- Developer documentation covering mode switching, protocol reference, Android/Windows API references, and segmented error codes.

### Security
- Enforced strict input report bounds checks, configurable barcode buffer limits, pinned overlapped I/O buffers on Windows, and explicit-package `PendingIntent.FLAG_MUTABLE` handling on Android 12+.
