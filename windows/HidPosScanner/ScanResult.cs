using System;
using System.Text;

namespace HidPosScanner
{
    /// <summary>
    /// Immutable decoded barcode result returned by a single or multi-packet HID-POS transfer.
    /// </summary>
    public sealed class ScanResult
    {
        private readonly byte[] _rawBytes;
        private readonly byte[] _symbologyHeader;

        public ScanResult(byte[] rawBytes, byte[] symbologyHeader, int packetCount, DateTimeOffset timestamp)
        {
            _rawBytes = rawBytes == null ? new byte[0] : (byte[])rawBytes.Clone();
            _symbologyHeader = symbologyHeader == null ? new byte[3] : (byte[])symbologyHeader.Clone();
            PacketCount = packetCount;
            Timestamp = timestamp;
            Text = Encoding.UTF8.GetString(_rawBytes);
        }

        public byte[] GetRawBytes()
        {
            return (byte[])_rawBytes.Clone();
        }

        public byte[] GetSymbologyHeader()
        {
            return (byte[])_symbologyHeader.Clone();
        }

        public int Length => _rawBytes.Length;

        public int PacketCount { get; }

        public DateTimeOffset Timestamp { get; }

        public string Text { get; }

        public override string ToString()
        {
            return string.Format("ScanResult{{length={0}, packets={1}, text='{2}'}}", Length, PacketCount, Text);
        }
    }
}
