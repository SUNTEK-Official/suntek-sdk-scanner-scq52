namespace HidPosScanner
{
    /// <summary>
    /// Unified error codes returned by HID-POS scanner operations.
    /// </summary>
    public enum ScannerErrorCode
    {
        Ok = 0,

        // Configuration and state errors (-1001 .. -1099)
        InvalidArgument = -1001,
        NotConnected = -1002,
        AlreadyOpen = -1003,
        DeviceNotFound = -1004,
        PermissionRequired = -1005,
        OpenFailed = -1006,
        InvalidCommand = -1007,
        UnsupportedPlatform = -1008,

        // Runtime I/O and protocol errors (-2001 .. -2099)
        IoFailed = -2001,
        Timeout = -2002,
        ProtocolError = -2003,
        BufferOverflow = -2004,
        Disconnected = -2005,
        AlreadyRunning = -2006
    }

    public static class ScannerErrorCodeExtensions
    {
        public static string Describe(this ScannerErrorCode code)
        {
            switch (code)
            {
                case ScannerErrorCode.Ok:
                    return "Success";
                case ScannerErrorCode.InvalidArgument:
                    return "Invalid argument";
                case ScannerErrorCode.NotConnected:
                    return "Scanner is not connected";
                case ScannerErrorCode.AlreadyOpen:
                    return "Scanner is already open";
                case ScannerErrorCode.DeviceNotFound:
                    return "No matching HID-POS scanner found";
                case ScannerErrorCode.PermissionRequired:
                    return "Device permission required";
                case ScannerErrorCode.OpenFailed:
                    return "Failed to open scanner HID interface";
                case ScannerErrorCode.InvalidCommand:
                    return "Unsupported trigger command";
                case ScannerErrorCode.UnsupportedPlatform:
                    return "Platform does not support native Windows HID access";
                case ScannerErrorCode.IoFailed:
                    return "USB/HID I/O transfer failed";
                case ScannerErrorCode.Timeout:
                    return "Operation timed out";
                case ScannerErrorCode.ProtocolError:
                    return "Malformed HID-POS report";
                case ScannerErrorCode.BufferOverflow:
                    return "Decoded barcode exceeds maximum buffer size";
                case ScannerErrorCode.Disconnected:
                    return "Scanner disconnected";
                case ScannerErrorCode.AlreadyRunning:
                    return "Continuous read loop is already running";
                default:
                    return "Unknown error (" + (int)code + ")";
            }
        }
    }
}
