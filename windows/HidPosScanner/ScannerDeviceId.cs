using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace HidPosScanner
{
    /// <summary>
    /// Immutable USB Vendor ID and Product ID pair identifying a supported HID-POS scanner.
    /// </summary>
    public sealed class ScannerDeviceId : IEquatable<ScannerDeviceId>
    {
        private static readonly IReadOnlyList<ScannerDeviceId> DefaultIdList =
            new ReadOnlyCollection<ScannerDeviceId>(new[]
            {
                new ScannerDeviceId(0x0C2E, 0x0967),
                new ScannerDeviceId(0x0C2E, 0x0B93),
                new ScannerDeviceId(0x060E, 0x0960),
                new ScannerDeviceId(0x060E, 0x0967)
            });

        public ScannerDeviceId(int vendorId, int productId)
        {
            if (vendorId < 0 || vendorId > 0xFFFF)
            {
                throw new ArgumentOutOfRangeException(nameof(vendorId), vendorId, "Must be between 0 and 0xFFFF.");
            }
            if (productId < 0 || productId > 0xFFFF)
            {
                throw new ArgumentOutOfRangeException(nameof(productId), productId, "Must be between 0 and 0xFFFF.");
            }
            VendorId = vendorId;
            ProductId = productId;
        }

        public int VendorId { get; }

        public int ProductId { get; }

        public static IReadOnlyList<ScannerDeviceId> DefaultIds => DefaultIdList;

        public bool Matches(int vendorId, int productId)
        {
            return VendorId == vendorId && ProductId == productId;
        }

        public bool Equals(ScannerDeviceId other)
        {
            if (ReferenceEquals(other, null))
            {
                return false;
            }
            return VendorId == other.VendorId && ProductId == other.ProductId;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as ScannerDeviceId);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (VendorId * 397) ^ ProductId;
            }
        }

        public override string ToString()
        {
            return string.Format("0x{0:X4}:0x{1:X4}", VendorId, ProductId);
        }
    }
}
