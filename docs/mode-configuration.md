# USB HID-POS Mode Configuration Guide

By default, barcode scanners may ship in USB HID Keyboard (emulation) mode or Virtual COM mode. Both the Android and Windows SDKs require the scanner to operate in **USB HID-POS mode**.

---

## Before First Use

Scan the initialization barcode below once before first use while the scanner is powered on and connected via USB. Re-scan it after restoring factory defaults or switching to USB HID-POS mode.

![Device Initialization Barcode](./images/device-init.png)

- Expected feedback: confirmation beep followed by brief USB reconnection

---

## USB HID-POS Mode Setup

Perform the three scans below **in order** while the scanner is powered on and connected via USB:

### Step 1: Restore Factory Defaults

Scan the barcode below to reset the barcode scanner to factory default settings.

![Restore Factory Defaults Barcode](./images/mode-factory-default.png)

- Command code: `(800006.)`
- Expected feedback: confirmation beep / indicator flash

> [!NOTE]
> Restoring factory defaults clears prior USB setup. Always complete Steps 2 and 3 afterward.

### Step 2: Switch to USB HID-POS Mode

Scan the barcode below to switch the USB interface protocol to **HID-POS**.

![Switch to USB HID-POS Mode Barcode](./images/mode-usb-hid-pos.png)

- Command code: `881001131.`
- Expected feedback: confirmation beep followed by USB re-enumeration

### Step 3: Initialize Device

Scan the initialization barcode below to finalize setup after switching modes or resetting the scanner.

![Device Initialization Barcode](./images/device-init.png)

- Expected feedback: confirmation beep followed by brief USB reconnection

---

## Verification Checklist

1. **Windows**: Open **Device Manager -> Human Interface Devices**. Confirm a **HID-compliant vendor-defined device** appears under a matching `VID:PID` (`0x0C2E:0x0967` or `0x060E:0x0967` by default), rather than only a HID Keyboard Device.
2. **Android**: Verify `UsbManager.getDeviceList()` lists a device matching one of the default `VID:PID` entries in [`hid-pos-protocol.md`](./hid-pos-protocol.md) with a HID interface exposing both IN and OUT endpoints.
3. Re-scan any sample barcode using the demo app (`android/sample/` or `windows/sample/`).
