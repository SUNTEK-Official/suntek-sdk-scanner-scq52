using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using HidPosScanner;

namespace HidPosScanner.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            TestDeviceIds();
            TestTriggerReports();
            TestSinglePacketAnd65ByteOffset();
            TestMultiPacketReassembly();
            TestBoundsAndUnsignedLength();
            TestOverflowResetsAssembler();
            TestEscapedSerialTranslation();
            TestNonWindowsFailsClosed();
            TestCapturedHardwarePackets();
            Console.WriteLine("PASS: All Windows HidPosScanner tests succeeded (9 groups).");
            return 0;
        }

        private static void TestDeviceIds()
        {
            AssertTrue(ScannerDeviceId.DefaultIds.Contains(new ScannerDeviceId(0x0C2E, 0x0967)), "primary missing");
            AssertTrue(ScannerDeviceId.DefaultIds.Contains(new ScannerDeviceId(0x0C2E, 0x0B93)), "0x0B93 missing");
            AssertTrue(ScannerDeviceId.DefaultIds.Contains(new ScannerDeviceId(0x060E, 0x0960)), "0x060E:0x0960 missing");
            AssertTrue(ScannerDeviceId.DefaultIds.Contains(new ScannerDeviceId(0x060E, 0x0967)), "0x060E:0x0967 missing");
            AssertEqual(4, ScannerDeviceId.DefaultIds.Count, "exact default ID count");
            AssertTrue(!ScannerDeviceId.DefaultIds.Contains(new ScannerDeviceId(0x1234, 0x5678)), "unknown VID:PID must be excluded");
        }

        private static void TestTriggerReports()
        {
            byte[] start = HidPosProtocol.BuildTriggerReport(TriggerCommand.StartDecode);
            AssertEqual(64, start.Length, "start length");
            AssertEqual((byte)0x04, start[0], "start id");
            AssertEqual((byte)0x04, start[1], "start len");
            AssertEqual((byte)0x16, start[2], "start SYN");
            AssertEqual((byte)0x54, start[3], "start T");
            AssertEqual((byte)0x0D, start[4], "start CR");
            AssertEqual((byte)0x21, start[5], "start !");

            byte[] stop = HidPosProtocol.BuildTriggerReport(TriggerCommand.StopDecode);
            AssertEqual((byte)0x55, stop[3], "stop U");
        }

        private static void TestSinglePacketAnd65ByteOffset()
        {
            HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);
            byte[] payload = Encoding.ASCII.GetBytes("6925614224311");
            byte[] pkt64 = BuildInputPacket(payload, 0x45, 0x01, 0x02, false);

            ScanResult r1 = assembler.Append(pkt64, 0, pkt64.Length, DateTimeOffset.UtcNow);
            AssertTrue(r1 != null && r1.Text == "6925614224311" && r1.PacketCount == 1, "64-byte single packet");
            AssertEqual((byte)0x45, r1.GetSymbologyHeader()[0], "symbology byte 0");

            byte[] pkt65 = new byte[65];
            pkt65[0] = 0x00;
            Buffer.BlockCopy(pkt64, 0, pkt65, 1, 64);
            int offset = HidPosProtocol.GetReportOffset(pkt65, 65, 65);
            AssertEqual(1, offset, "65-byte descriptor offset");
            ScanResult r2 = assembler.Append(pkt65, offset, 65 - offset, DateTimeOffset.UtcNow);
            AssertTrue(r2 != null && r2.Text == "6925614224311", "65-byte single packet");
        }

        private static void TestMultiPacketReassembly()
        {
            HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);
            byte[] p1 = Enumerable.Repeat((byte)'A', 58).ToArray();
            byte[] p2 = Enumerable.Repeat((byte)'B', 58).ToArray();
            byte[] p3 = Encoding.ASCII.GetBytes("END");

            AssertTrue(assembler.Append(BuildInputPacket(p1, 0x51, 0x01, 0x02, true), 0, 64, DateTimeOffset.UtcNow) == null, "p1 pending");
            AssertTrue(assembler.Append(BuildInputPacket(p2, 0x99, 0x99, 0x99, true), 0, 64, DateTimeOffset.UtcNow) == null, "p2 pending");
            ScanResult done = assembler.Append(BuildInputPacket(p3, 0x88, 0x88, 0x88, false), 0, 64, DateTimeOffset.UtcNow);
            AssertTrue(done != null, "p3 completes");
            AssertEqual(119, done.Length, "reassembled len");
            AssertEqual(3, done.PacketCount, "packet count");
            AssertEqual((byte)0x51, done.GetSymbologyHeader()[0], "symbology preserved");
            AssertTrue(done.Text.StartsWith("AAA") && done.Text.EndsWith("BBBEND"), "reassembled text");
        }

        private static void TestBoundsAndUnsignedLength()
        {
            HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);

            byte[] badFF = new byte[64];
            badFF[0] = 0x02;
            badFF[1] = 0xFF;
            ExpectProtocolError(() => assembler.Append(badFF, 0, 64, DateTimeOffset.UtcNow), ScannerErrorCode.ProtocolError, "0xFF");

            byte[] bad59 = new byte[64];
            bad59[0] = 0x02;
            bad59[1] = 59;
            ExpectProtocolError(() => assembler.Append(bad59, 0, 64, DateTimeOffset.UtcNow), ScannerErrorCode.ProtocolError, "59");

            ExpectProtocolError(() => assembler.Append(new byte[4], 0, 4, DateTimeOffset.UtcNow), ScannerErrorCode.ProtocolError, "short");
        }

        private static void TestOverflowResetsAssembler()
        {
            HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(64);
            byte[] p1 = Enumerable.Repeat((byte)'X', 50).ToArray();
            byte[] p2 = Enumerable.Repeat((byte)'Y', 20).ToArray();

            AssertTrue(assembler.Append(BuildInputPacket(p1, 0, 0, 0, true), 0, 64, DateTimeOffset.UtcNow) == null, "p1 queued");
            ExpectProtocolError(() => assembler.Append(BuildInputPacket(p2, 0, 0, 0, false), 0, 64, DateTimeOffset.UtcNow),
                ScannerErrorCode.BufferOverflow, "overflow");

            ScanResult clean = assembler.Append(BuildInputPacket(Encoding.ASCII.GetBytes("OK"), 0, 0, 0, false), 0, 64, DateTimeOffset.UtcNow);
            AssertTrue(clean != null && clean.Text == "OK", "recovery after overflow");
        }

        private static void TestEscapedSerialTranslation()
        {
            byte[] bytes = HidPosProtocol.TranslateEscapedCommand("\\x16T\\r!\\n\\t\\v\\a\\101\\\\");
            byte[] expected = { 0x16, (byte)'T', 0x0D, (byte)'!', 0x0A, 0x09, 0x0B, 0x07, (byte)'A', (byte)'\\' };
            AssertTrue(expected.SequenceEqual(bytes), "escaped bytes mismatch");

            byte[] report = HidPosProtocol.BuildSerialCommandReport(bytes);
            AssertEqual(64, report.Length, "serial len");
            AssertEqual((byte)0xFD, report[0], "serial id");
            AssertEqual((byte)bytes.Length, report[1], "serial payload len");
        }

        private static void TestNonWindowsFailsClosed()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                using (ScannerClient client = new ScannerClient())
                {
                    AssertEqual(ScannerErrorCode.UnsupportedPlatform, client.Open(), "non-Windows Open");
                    AssertEqual(ScannerErrorCode.UnsupportedPlatform, client.StartContinuousRead(), "non-Windows continuous");
                    AssertEqual(ScannerErrorCode.UnsupportedPlatform, client.TriggerStart(500), "non-Windows trigger");
                }
            }
        }

        private static void TestCapturedHardwarePackets()
        {
            HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);

            byte[] pkt1 = new byte[64];
            pkt1[0] = 0x02;
            pkt1[1] = 0x0E;
            pkt1[2] = 0x5D; // ']'
            pkt1[3] = 0x45; // 'E'
            pkt1[4] = 0x30; // '0' (AIM ID: EAN-13)
            byte[] data1 = Encoding.ASCII.GetBytes("4894819992504\r");
            Buffer.BlockCopy(data1, 0, pkt1, 5, data1.Length);
            pkt1[61] = 0x64;
            pkt1[62] = 0x45;
            pkt1[63] = 0x00;

            ScanResult r1 = assembler.Append(pkt1, 0, pkt1.Length, DateTimeOffset.UtcNow);
            AssertTrue(r1 != null && r1.Text == "4894819992504\r" && r1.Length == 14, "real packet 1");
            AssertTrue(new byte[] { 0x5D, 0x45, 0x30 }.SequenceEqual(r1.GetSymbologyHeader()), "real packet 1 AIM header");

            byte[] pkt2 = new byte[64];
            pkt2[0] = 0x02;
            pkt2[1] = 0x0E;
            pkt2[2] = 0x5D;
            pkt2[3] = 0x45;
            pkt2[4] = 0x30;
            byte[] data2 = Encoding.ASCII.GetBytes("6937900902827\r");
            Buffer.BlockCopy(data2, 0, pkt2, 5, data2.Length);
            pkt2[61] = 0x64;
            pkt2[62] = 0x45;
            pkt2[63] = 0x00;

            ScanResult r2 = assembler.Append(pkt2, 0, pkt2.Length, DateTimeOffset.UtcNow);
            AssertTrue(r2 != null && r2.Text == "6937900902827\r" && r2.PacketCount == 1, "real packet 2");
        }

        private static byte[] BuildInputPacket(byte[] payload, byte s0, byte s1, byte s2, bool hasMore)
        {
            byte[] report = new byte[64];
            report[0] = 0x02;
            report[1] = (byte)payload.Length;
            report[2] = s0;
            report[3] = s1;
            report[4] = s2;
            Buffer.BlockCopy(payload, 0, report, 5, payload.Length);
            report[63] = hasMore ? (byte)0x01 : (byte)0x00;
            return report;
        }

        private static void ExpectProtocolError(Action action, ScannerErrorCode expected, string label)
        {
            try
            {
                action();
                throw new Exception("Expected ProtocolException(" + expected + ") for " + label);
            }
            catch (HidPosProtocol.ProtocolException ex)
            {
                AssertEqual(expected, ex.ErrorCode, label);
            }
        }

        private static void AssertTrue(bool cond, string message)
        {
            if (!cond) throw new Exception("Assertion failed: " + message);
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
            {
                throw new Exception(message + ": expected=" + expected + ", actual=" + actual);
            }
        }
    }
}
