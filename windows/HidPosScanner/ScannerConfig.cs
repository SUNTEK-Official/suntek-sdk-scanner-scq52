using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace HidPosScanner
{
    /// <summary>
    /// Immutable configuration options for <see cref="ScannerClient"/>.
    /// </summary>
    public sealed class ScannerConfig
    {
        public const int StandardReadTimeoutMs = 1000;
        public const int StandardWriteTimeoutMs = 1000;
        public const int StandardMaxBarcodeBytes = 8192;
        public const uint StandardInputBufferCount = 64;

        private ScannerConfig(
            IReadOnlyList<ScannerDeviceId> deviceIds,
            int defaultReadTimeoutMs,
            int defaultWriteTimeoutMs,
            int maxBarcodeBytes,
            uint inputBufferCount)
        {
            DeviceIds = deviceIds;
            DefaultReadTimeoutMs = defaultReadTimeoutMs;
            DefaultWriteTimeoutMs = defaultWriteTimeoutMs;
            MaxBarcodeBytes = maxBarcodeBytes;
            InputBufferCount = inputBufferCount;
        }

        public IReadOnlyList<ScannerDeviceId> DeviceIds { get; }

        public int DefaultReadTimeoutMs { get; }

        public int DefaultWriteTimeoutMs { get; }

        public int MaxBarcodeBytes { get; }

        public uint InputBufferCount { get; }

        public static ScannerConfig Defaults => new Builder().Build();

        public sealed class Builder
        {
            private List<ScannerDeviceId> _deviceIds = ScannerDeviceId.DefaultIds.ToList();
            private int _defaultReadTimeoutMs = StandardReadTimeoutMs;
            private int _defaultWriteTimeoutMs = StandardWriteTimeoutMs;
            private int _maxBarcodeBytes = StandardMaxBarcodeBytes;
            private uint _inputBufferCount = StandardInputBufferCount;

            public Builder SetDeviceIds(IEnumerable<ScannerDeviceId> deviceIds)
            {
                if (deviceIds == null)
                {
                    throw new ArgumentNullException(nameof(deviceIds));
                }
                List<ScannerDeviceId> list = deviceIds.ToList();
                if (list.Count == 0 || list.Any(id => id == null))
                {
                    throw new ArgumentException("Device ID list must be non-empty and contain no nulls.", nameof(deviceIds));
                }
                _deviceIds = list;
                return this;
            }

            public Builder AddDeviceId(ScannerDeviceId deviceId)
            {
                if (deviceId == null)
                {
                    throw new ArgumentNullException(nameof(deviceId));
                }
                _deviceIds.Add(deviceId);
                return this;
            }

            public Builder SetDefaultReadTimeoutMs(int timeoutMs)
            {
                _defaultReadTimeoutMs = timeoutMs;
                return this;
            }

            public Builder SetDefaultWriteTimeoutMs(int timeoutMs)
            {
                if (timeoutMs <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(timeoutMs), timeoutMs, "Must be > 0.");
                }
                _defaultWriteTimeoutMs = timeoutMs;
                return this;
            }

            public Builder SetMaxBarcodeBytes(int maxBarcodeBytes)
            {
                if (maxBarcodeBytes < HidPosProtocol.MaxPayloadPerReport)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(maxBarcodeBytes),
                        maxBarcodeBytes,
                        "Must be >= " + HidPosProtocol.MaxPayloadPerReport + ".");
                }
                _maxBarcodeBytes = maxBarcodeBytes;
                return this;
            }

            public Builder SetInputBufferCount(uint bufferCount)
            {
                if (bufferCount < 2)
                {
                    throw new ArgumentOutOfRangeException(nameof(bufferCount), bufferCount, "Must be >= 2.");
                }
                _inputBufferCount = bufferCount;
                return this;
            }

            public ScannerConfig Build()
            {
                return new ScannerConfig(
                    new ReadOnlyCollection<ScannerDeviceId>(_deviceIds.ToList()),
                    _defaultReadTimeoutMs,
                    _defaultWriteTimeoutMs,
                    _maxBarcodeBytes,
                    _inputBufferCount);
            }
        }
    }
}
