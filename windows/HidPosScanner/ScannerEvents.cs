using System;

namespace HidPosScanner
{
    public sealed class ScanDataEventArgs : EventArgs
    {
        public ScanDataEventArgs(ScanResult result)
        {
            Result = result ?? throw new ArgumentNullException(nameof(result));
        }

        public ScanResult Result { get; }
    }

    public sealed class ScannerErrorEventArgs : EventArgs
    {
        public ScannerErrorEventArgs(ScannerErrorCode errorCode, string message)
        {
            ErrorCode = errorCode;
            Message = message ?? errorCode.Describe();
        }

        public ScannerErrorCode ErrorCode { get; }

        public string Message { get; }
    }
}
