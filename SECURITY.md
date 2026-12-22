# Security Policy

## Reporting a Vulnerability

**Please DO NOT open a public GitHub issue for security vulnerabilities.**

If you discover a potential security issue in this SDK or its sample applications,
please report it privately to:

- **Email**: [support@suntekai.com](mailto:support@suntekai.com)
- **Subject Format**: `[SECURITY] SCQ-52 Scanner SDK - <Brief Summary>`

We aim to acknowledge all security reports within **48 business hours** and coordinate
remediation before public disclosure.

## Supported Security Practices

- The Android SDK uses explicit `Intent` packages with `PendingIntent.FLAG_MUTABLE` on Android 12+ and `Context.RECEIVER_NOT_EXPORTED` on Android 13+ in sample code.
- Both Android and Windows SDKs enforce strict HID-POS packet length checks, unsigned length decoding, and configurable maximum barcode buffer limits (`8192` bytes by default).
- Neither SDK performs network requests, telemetry collection, or persistent local storage of scanned data.
