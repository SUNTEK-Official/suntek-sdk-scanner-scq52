package com.scanner.hidpos;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;

/**
 * Dependency-free self-tests for the HID-POS protocol core.
 */
public final class HidPosProtocolTest {
    public static void main(String[] args) throws Exception {
        testDeviceIds();
        testTriggerReports();
        testSinglePacketRead();
        testMultiPacketReassembly();
        testUnsignedLengthAndBoundsErrors();
        testOverflowResetsAssembler();
        testEscapedSerialTranslation();
        testErrorCodes();
        testCapturedHardwarePackets();
        System.out.println("PASS: All Android HidPosProtocol tests succeeded (9 groups).");
    }

    private static void testDeviceIds() {
        ScannerDeviceId primary = new ScannerDeviceId(0x0C2E, 0x0967);
        assertTrue(ScannerDeviceId.defaultIds().contains(primary), "primary VID:PID missing");
        assertTrue(ScannerDeviceId.defaultIds().contains(new ScannerDeviceId(0x0C2E, 0x0B93)), "variant 0x0B93 missing");
        assertTrue(ScannerDeviceId.defaultIds().contains(new ScannerDeviceId(0x060E, 0x0960)), "variant 0x060E:0x0960 missing");
        assertTrue(ScannerDeviceId.defaultIds().contains(new ScannerDeviceId(0x060E, 0x0967)), "variant 0x060E:0x0967 missing");
        assertEqual(4, ScannerDeviceId.defaultIds().size(), "exact default ID count");
        assertTrue(!ScannerDeviceId.defaultIds().contains(new ScannerDeviceId(0x1234, 0x5678)), "unknown VID:PID must be excluded");
    }

    private static void testTriggerReports() {
        byte[] start = HidPosProtocol.buildTriggerReport(TriggerCommand.START_DECODE);
        assertEqual(64, start.length, "start report length");
        assertEqual(0x04, start[0] & 0xFF, "start report id");
        assertEqual(0x04, start[1] & 0xFF, "start payload len");
        assertEqual(0x16, start[2] & 0xFF, "start SYN");
        assertEqual(0x54, start[3] & 0xFF, "start 'T'");
        assertEqual(0x0D, start[4] & 0xFF, "start CR");
        assertEqual(0x21, start[5] & 0xFF, "start '!'");
        assertEqual(0x00, start[6] & 0xFF, "start padding");

        byte[] stop = HidPosProtocol.buildTriggerReport(TriggerCommand.STOP_DECODE);
        assertEqual(64, stop.length, "stop report length");
        assertEqual(0x55, stop[3] & 0xFF, "stop 'U'");
    }

    private static void testSinglePacketRead() throws Exception {
        HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);
        byte[] data = "6925614224311".getBytes(StandardCharsets.US_ASCII);
        byte[] report = buildInputPacket(data, (byte) 0x45, (byte) 0x00, (byte) 0x00, false);

        ScanResult result = assembler.append(report, report.length, 12345L);
        assertTrue(result != null, "single packet should complete immediately");
        assertEqual("6925614224311", result.getText(), "barcode text");
        assertEqual(1, result.getPacketCount(), "packet count");
        assertEqual(0x45, result.getSymbologyHeader()[0] & 0xFF, "symbology byte 0");
        assertEqual(12345L, result.getTimestampMillis(), "timestamp");
    }

    private static void testMultiPacketReassembly() throws Exception {
        HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);
        byte[] part1 = new byte[58];
        Arrays.fill(part1, (byte) 'A');
        byte[] part2 = new byte[58];
        Arrays.fill(part2, (byte) 'B');
        byte[] part3 = "END".getBytes(StandardCharsets.US_ASCII);

        assertTrue(assembler.append(buildInputPacket(part1, (byte) 0x51, (byte) 0x01, (byte) 0x02, true), 64, 1L) == null,
                "packet 1 must wait for continuation");
        assertTrue(assembler.append(buildInputPacket(part2, (byte) 0x99, (byte) 0x99, (byte) 0x99, true), 64, 2L) == null,
                "packet 2 must wait for continuation");
        ScanResult done = assembler.append(buildInputPacket(part3, (byte) 0x88, (byte) 0x88, (byte) 0x88, false), 64, 3L);
        assertTrue(done != null, "packet 3 must finish barcode");
        assertEqual(119, done.getRawBytes().length, "reassembled length");
        assertEqual(3, done.getPacketCount(), "packet count");
        assertEqual(0x51, done.getSymbologyHeader()[0] & 0xFF, "first packet symbology header preserved");
        assertTrue(done.getText().startsWith("AAA") && done.getText().endsWith("BBBEND"), "reassembled content");
    }

    private static void testUnsignedLengthAndBoundsErrors() {
        HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);

        // Out-of-range length 0xFF (-1 if read as signed byte) must fail closed
        byte[] badUnsigned = new byte[64];
        badUnsigned[0] = 0x02;
        badUnsigned[1] = (byte) 0xFF;
        expectProtocolError(() -> assembler.append(badUnsigned, 64, 1L), ScannerErrorCode.ERR_PROTOCOL_ERROR, "0xFF length");

        // Declared length 59 exceeds 58-byte payload slot before continuation flag at index 63
        byte[] bad59 = new byte[64];
        bad59[0] = 0x02;
        bad59[1] = 59;
        expectProtocolError(() -> assembler.append(bad59, 64, 1L), ScannerErrorCode.ERR_PROTOCOL_ERROR, "59 length");

        // Truncated packet shorter than header
        expectProtocolError(() -> assembler.append(new byte[4], 4, 1L), ScannerErrorCode.ERR_PROTOCOL_ERROR, "short packet");
    }

    private static void testOverflowResetsAssembler() throws Exception {
        HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(64);
        byte[] p1 = new byte[50];
        Arrays.fill(p1, (byte) 'X');
        byte[] p2 = new byte[20];
        Arrays.fill(p2, (byte) 'Y');

        assertTrue(assembler.append(buildInputPacket(p1, (byte) 0, (byte) 0, (byte) 0, true), 64, 1L) == null, "p1 queued");
        expectProtocolError(() -> assembler.append(buildInputPacket(p2, (byte) 0, (byte) 0, (byte) 0, false), 64, 2L),
                ScannerErrorCode.ERR_BUFFER_OVERFLOW, "overflow");

        // After overflow reset, a valid short scan must succeed cleanly with zero leftover bytes
        byte[] clean = "OK".getBytes(StandardCharsets.US_ASCII);
        ScanResult result = assembler.append(buildInputPacket(clean, (byte) 0, (byte) 0, (byte) 0, false), 64, 3L);
        assertTrue(result != null && "OK".equals(result.getText()), "clean recovery after overflow");
    }

    private static void testEscapedSerialTranslation() {
        byte[] bytes = HidPosProtocol.translateEscapedCommand("\\x16T\\r!\\n\\t\\v\\a\\101\\\\");
        byte[] expected = {0x16, 'T', 0x0D, '!', 0x0A, 0x09, 0x0B, 0x07, 'A', '\\'};
        assertTrue(Arrays.equals(expected, bytes), "escaped command mismatch: " + Arrays.toString(bytes));

        byte[] report = HidPosProtocol.buildSerialCommandReport(bytes);
        assertEqual(64, report.length, "serial report length");
        assertEqual(0xFD, report[0] & 0xFF, "serial report id");
        assertEqual(bytes.length, report[1] & 0xFF, "serial payload length");
        assertEqual(0x16, report[2] & 0xFF, "serial first byte");
    }

    private static void testErrorCodes() {
        assertEqual(0, ScannerErrorCode.OK, "OK code");
        assertTrue(!ScannerErrorCode.describe(ScannerErrorCode.ERR_TIMEOUT).isEmpty(), "describe timeout");
        assertTrue(TriggerCommand.fromCode(1) == TriggerCommand.START_DECODE, "fromCode 1");
        assertTrue(TriggerCommand.fromCode(2) == TriggerCommand.STOP_DECODE, "fromCode 2");
        assertTrue(TriggerCommand.fromCode(99) == null, "fromCode invalid");
    }

    private static void testCapturedHardwarePackets() throws Exception {
        HidPosProtocol.ReportAssembler assembler = new HidPosProtocol.ReportAssembler(256);

        byte[] pkt1 = new byte[64];
        pkt1[0] = 0x02;
        pkt1[1] = 0x0E;
        pkt1[2] = 0x5D; // ']'
        pkt1[3] = 0x45; // 'E'
        pkt1[4] = 0x30; // '0' (AIM ID: EAN-13)
        byte[] data1 = "4894819992504\r".getBytes(StandardCharsets.US_ASCII);
        System.arraycopy(data1, 0, pkt1, 5, data1.length);
        pkt1[61] = 0x64; // reserved trailing bytes observed on hardware
        pkt1[62] = 0x45;
        pkt1[63] = 0x00;

        ScanResult r1 = assembler.append(pkt1, pkt1.length, 100L);
        assertTrue(r1 != null, "real packet 1 should complete");
        assertEqual("4894819992504\r", r1.getText(), "real packet 1 text");
        assertEqual(14, r1.getRawBytes().length, "real packet 1 length");
        assertTrue(Arrays.equals(new byte[]{0x5D, 0x45, 0x30}, r1.getSymbologyHeader()), "real packet 1 AIM header");

        byte[] pkt2 = new byte[64];
        pkt2[0] = 0x02;
        pkt2[1] = 0x0E;
        pkt2[2] = 0x5D;
        pkt2[3] = 0x45;
        pkt2[4] = 0x30;
        byte[] data2 = "6937900902827\r".getBytes(StandardCharsets.US_ASCII);
        System.arraycopy(data2, 0, pkt2, 5, data2.length);
        pkt2[61] = 0x64;
        pkt2[62] = 0x45;
        pkt2[63] = 0x00;

        ScanResult r2 = assembler.append(pkt2, pkt2.length, 200L);
        assertTrue(r2 != null, "real packet 2 should complete");
        assertEqual("6937900902827\r", r2.getText(), "real packet 2 text");
        assertEqual(1, r2.getPacketCount(), "real packet 2 count");
    }

    private static byte[] buildInputPacket(byte[] payload, byte s0, byte s1, byte s2, boolean hasMore) {
        byte[] report = new byte[64];
        report[0] = 0x02;
        report[1] = (byte) payload.length;
        report[2] = s0;
        report[3] = s1;
        report[4] = s2;
        System.arraycopy(payload, 0, report, 5, payload.length);
        report[63] = hasMore ? (byte) 0x01 : (byte) 0x00;
        return report;
    }

    @FunctionalInterface
    private interface ThrowingRunnable {
        void run() throws Exception;
    }

    private static void expectProtocolError(ThrowingRunnable action, int expectedCode, String label) {
        try {
            action.run();
            throw new AssertionError("Expected ProtocolException(" + expectedCode + ") for " + label);
        } catch (HidPosProtocol.ProtocolException ex) {
            assertEqual(expectedCode, ex.getErrorCode(), label + " error code");
        } catch (Exception ex) {
            throw new AssertionError("Unexpected exception for " + label, ex);
        }
    }

    private static void assertTrue(boolean cond, String msg) {
        if (!cond) {
            throw new AssertionError("Assertion failed: " + msg);
        }
    }

    private static void assertEqual(Object expected, Object actual, String msg) {
        if (!expected.equals(actual)) {
            throw new AssertionError(msg + ": expected=" + expected + ", actual=" + actual);
        }
    }
}
