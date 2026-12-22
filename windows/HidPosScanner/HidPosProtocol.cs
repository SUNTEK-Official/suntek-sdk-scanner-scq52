using System;
using System.IO;
using System.Text;

namespace HidPosScanner
{
    /// <summary>
    /// Managed encoder, decoder, and multi-packet assembler for the 64-byte USB HID-POS protocol.
    /// </summary>
    public static class HidPosProtocol
    {
        public const int ReportSize = 64;
        public const int InputHeaderSize = 5;
        public const int ContinuationIndex = 63;
        public const int MaxPayloadPerReport = ReportSize - InputHeaderSize - 1; // 58 bytes

        public const byte InputReportId = 0x02;
        public const byte OutputReportId = 0x04;
        public const byte SerialOutputReportId = 0xFD;

        private static readonly byte[] CmdStartDecode = { 0x16, 0x54, 0x0D, 0x21 }; // SYN T CR !
        private static readonly byte[] CmdStopDecode = { 0x16, 0x55, 0x0D, 0x21 };  // SYN U CR !

        /// <summary>
        /// Builds a 64-byte HID-POS output report for a software trigger command.
        /// </summary>
        public static byte[] BuildTriggerReport(TriggerCommand command)
        {
            byte[] payload;
            if (command == TriggerCommand.StartDecode)
            {
                payload = CmdStartDecode;
            }
            else if (command == TriggerCommand.StopDecode)
            {
                payload = CmdStopDecode;
            }
            else
            {
                throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported trigger command.");
            }

            byte[] report = new byte[ReportSize];
            report[0] = OutputReportId;
            report[1] = (byte)payload.Length;
            Buffer.BlockCopy(payload, 0, report, 2, payload.Length);
            return report;
        }

        /// <summary>
        /// Translates C-style escape sequences (\r, \n, \t, \v, \a, \\, \ooo, \xHH) into raw bytes.
        /// </summary>
        public static byte[] TranslateEscapedCommand(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                throw new ArgumentException("Command must not be null or empty.", nameof(input));
            }

            using (MemoryStream output = new MemoryStream(input.Length))
            {
                int i = 0;
                int n = input.Length;
                while (i < n)
                {
                    char ch = input[i];
                    if (ch == '\\' && i + 1 < n)
                    {
                        char next = input[i + 1];
                        if (next == 'r')
                        {
                            output.WriteByte(0x0D);
                            i += 2;
                        }
                        else if (next == 'n')
                        {
                            output.WriteByte(0x0A);
                            i += 2;
                        }
                        else if (next == 't')
                        {
                            output.WriteByte(0x09);
                            i += 2;
                        }
                        else if (next == 'v')
                        {
                            output.WriteByte(0x0B);
                            i += 2;
                        }
                        else if (next == 'a')
                        {
                            output.WriteByte(0x07);
                            i += 2;
                        }
                        else if (next == '\\')
                        {
                            output.WriteByte((byte)'\\');
                            i += 2;
                        }
                        else if (next == 'x' && i + 3 < n && TryParseHexByte(input[i + 2], input[i + 3], out byte hexValue))
                        {
                            output.WriteByte(hexValue);
                            i += 4;
                        }
                        else if (IsOctalDigit(next) && i + 3 < n && IsOctalDigit(input[i + 2]) && IsOctalDigit(input[i + 3]))
                        {
                            int octVal = ((next - '0') << 6)
                                | ((input[i + 2] - '0') << 3)
                                | (input[i + 3] - '0');
                            output.WriteByte((byte)(octVal & 0xFF));
                            i += 4;
                        }
                        else
                        {
                            output.WriteByte((byte)'\\');
                            i += 2;
                        }
                    }
                    else
                    {
                        byte[] utf8 = Encoding.UTF8.GetBytes(new[] { ch });
                        output.Write(utf8, 0, utf8.Length);
                        i++;
                    }
                }
                return output.ToArray();
            }
        }

        /// <summary>
        /// Wraps translated serial command bytes into a padded 64-byte vendor output report (0xFD).
        /// </summary>
        public static byte[] BuildSerialCommandReport(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                throw new ArgumentException("Payload must not be null or empty.", nameof(payload));
            }
            int maxLen = ReportSize - 2;
            if (payload.Length > maxLen)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(payload),
                    payload.Length,
                    "Payload exceeds maximum report capacity (" + maxLen + " bytes).");
            }

            byte[] report = new byte[ReportSize];
            report[0] = SerialOutputReportId;
            report[1] = (byte)payload.Length;
            Buffer.BlockCopy(payload, 0, report, 2, payload.Length);
            return report;
        }

        /// <summary>
        /// Strips an optional leading 0x00 report-number byte emitted by some 65-byte Windows HID descriptors.
        /// </summary>
        public static int GetReportOffset(byte[] rawBuffer, int bytesRead, int inputReportByteLength)
        {
            if (rawBuffer != null
                && rawBuffer.Length >= 2
                && inputReportByteLength == ReportSize + 1
                && bytesRead == ReportSize + 1
                && rawBuffer[0] == 0x00
                && rawBuffer[1] == InputReportId)
            {
                return 1;
            }
            return 0;
        }

        private static bool IsOctalDigit(char c)
        {
            return c >= '0' && c <= '7';
        }

        private static bool TryParseHexByte(char hi, char lo, out byte value)
        {
            int h = HexDigitValue(hi);
            int l = HexDigitValue(lo);
            if (h < 0 || l < 0)
            {
                value = 0;
                return false;
            }
            value = (byte)((h << 4) | l);
            return true;
        }

        private static int HexDigitValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        public sealed class ProtocolException : Exception
        {
            public ProtocolException(ScannerErrorCode errorCode, string message) : base(message)
            {
                ErrorCode = errorCode;
            }

            public ScannerErrorCode ErrorCode { get; }
        }

        /// <summary>
        /// Stateful assembler that validates individual 64-byte HID-POS input reports and
        /// concatenates continuation packets until byte 63 is 0x00.
        /// </summary>
        public sealed class ReportAssembler
        {
            private readonly int _maxBarcodeBytes;
            private readonly MemoryStream _buffer = new MemoryStream();
            private readonly byte[] _symbologyHeader = new byte[3];
            private int _packetCount;

            public ReportAssembler(int maxBarcodeBytes)
            {
                if (maxBarcodeBytes < MaxPayloadPerReport)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(maxBarcodeBytes),
                        maxBarcodeBytes,
                        "Must be >= " + MaxPayloadPerReport + ".");
                }
                _maxBarcodeBytes = maxBarcodeBytes;
            }

            public void Reset()
            {
                _buffer.SetLength(0);
                Array.Clear(_symbologyHeader, 0, _symbologyHeader.Length);
                _packetCount = 0;
            }

            public ScanResult Append(byte[] report, int offset, int length, DateTimeOffset timestamp)
            {
                if (report == null || offset < 0 || length < InputHeaderSize + 1 || offset + length > report.Length)
                {
                    Reset();
                    throw new ProtocolException(
                        ScannerErrorCode.ProtocolError,
                        "Invalid HID-POS input report length: " + length);
                }

                int payloadLen = report[offset + 1];
                int maxAvailable = Math.Min(length - InputHeaderSize, MaxPayloadPerReport);
                if (payloadLen > maxAvailable)
                {
                    Reset();
                    throw new ProtocolException(
                        ScannerErrorCode.ProtocolError,
                        "Declared payload length " + payloadLen + " exceeds packet capacity " + maxAvailable);
                }

                if (payloadLen > _maxBarcodeBytes - _buffer.Length)
                {
                    Reset();
                    throw new ProtocolException(
                        ScannerErrorCode.BufferOverflow,
                        "Barcode payload exceeds configured maximum of " + _maxBarcodeBytes + " bytes");
                }

                if (_packetCount == 0)
                {
                    _symbologyHeader[0] = report[offset + 2];
                    _symbologyHeader[1] = report[offset + 3];
                    _symbologyHeader[2] = report[offset + 4];
                }

                if (payloadLen > 0)
                {
                    _buffer.Write(report, offset + InputHeaderSize, payloadLen);
                }
                _packetCount++;

                bool hasMore = length > ContinuationIndex && report[offset + ContinuationIndex] != 0;
                if (hasMore)
                {
                    return null;
                }

                byte[] completed = _buffer.ToArray();
                byte[] headerCopy = (byte[])_symbologyHeader.Clone();
                int count = _packetCount;
                Reset();
                return new ScanResult(completed, headerCopy, count, timestamp);
            }
        }
    }
}
