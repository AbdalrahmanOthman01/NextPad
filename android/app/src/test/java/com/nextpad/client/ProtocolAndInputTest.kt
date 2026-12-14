package com.nextpad.client

import com.nextpad.client.input.InputProcessor
import com.nextpad.client.model.DrawTool
import com.nextpad.client.model.StringsCatalog
import com.nextpad.client.protocol.MessageType
import com.nextpad.client.protocol.PairingCrypto
import com.nextpad.client.protocol.PointerAction
import com.nextpad.client.protocol.PointerButton
import com.nextpad.client.protocol.PointerEventPacket
import com.nextpad.client.protocol.ProtocolConstants
import com.nextpad.client.protocol.ProtocolFrame
import com.nextpad.client.protocol.StylusAction
import com.nextpad.client.protocol.StylusEventPacket
import com.nextpad.client.protocol.StylusTool
import com.nextpad.client.protocol.VideoFramePacket
import com.nextpad.client.update.UpdateLogic
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.nio.ByteBuffer
import java.nio.ByteOrder

class ProtocolAndInputTest {

    @Test
    fun protocolFrame_roundTrip_matchesWindowsWireFormat() {
        val payload = """{"deviceId":"tab-1"}"""
        val frame = ProtocolFrame.fromJson(MessageType.HELLO, payload)
        val out = ByteArrayOutputStream()
        ProtocolFrame.write(out, frame)

        val bytes = out.toByteArray()
        assertEquals('N'.code.toByte(), bytes[0])
        assertEquals('P'.code.toByte(), bytes[1])
        assertEquals('A'.code.toByte(), bytes[2])
        assertEquals('D'.code.toByte(), bytes[3])
        assertEquals(ProtocolConstants.VERSION, bytes[4])
        assertEquals(MessageType.HELLO.id, bytes[5])

        val parsed = ProtocolFrame.read(ByteArrayInputStream(bytes))
        assertNotNull(parsed)
        assertEquals(MessageType.HELLO, parsed!!.type)
        assertEquals(payload, parsed.payloadAsUtf8())
    }

    @Test(expected = IOException::class)
    fun protocolFrame_oversizedPayloadHeader_throwsIOException() {
        val header = ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN)
        header.put(ProtocolConstants.MAGIC)
        header.put(ProtocolConstants.VERSION)
        header.put(MessageType.VIDEO_FRAME.id)
        header.putShort(0)
        header.putInt(32 * 1024 * 1024) // > 16 MiB limit
        ProtocolFrame.read(ByteArrayInputStream(header.array()))
    }

    @Test
    fun binaryPackets_pointerStylusVideo_haveExactSizesAndFields() {
        val ptr = PointerEventPacket(PointerAction.BUTTON_DOWN, PointerButton.LEFT, 0.25f, 0.75f, 2f, -3f, 1f)
        val ptrBytes = ptr.toBytes()
        assertEquals(24, ptrBytes.size)
        assertEquals(PointerAction.BUTTON_DOWN, ptrBytes[0])
        assertEquals(PointerButton.LEFT, ptrBytes[1])

        val sty = StylusEventPacket(StylusAction.MOVE, StylusTool.PEN, 1, 0.5f, 0.5f, 0.9f, 10f, -5f, 45f, 3, 7)
        val styBytes = sty.toBytes()
        assertEquals(36, styBytes.size)
        assertEquals(StylusAction.MOVE, styBytes[0])

        val videoBuf = ByteBuffer.allocate(18 + 4).order(ByteOrder.LITTLE_ENDIAN)
            .putLong(987654321L)
            .putInt(12)
            .putShort(1920)
            .putShort(1080)
            .put(1)
            .put(1)
            .put(byteArrayOf(1, 2, 3, 4))
            .array()
        val parsedVideo = VideoFramePacket.parse(videoBuf)
        assertEquals(12, parsedVideo.sequenceNumber)
        assertEquals(1920, parsedVideo.width)
        assertEquals(1080, parsedVideo.height)
        assertArrayEquals(byteArrayOf(1, 2, 3, 4), parsedVideo.encodedData)
    }

    @Test
    fun pairingCrypto_hmacSha256_isDeterministic64HexChars() {
        val proof1 = PairingCrypto.computeProofHex("123456", "abcdef0123456789")
        val proof2 = PairingCrypto.computeProofHex("123456", "abcdef0123456789")
        assertEquals(64, proof1.length)
        assertEquals(proof1, proof2)
    }

    @Test
    fun inputProcessor_pressureCurveAndPalmRejection() {
        assertEquals(0f, InputProcessor.applyPressureCurve(0.01f, gamma = 1.0f, deadzone = 0.05f), 0.001f)
        assertEquals(1f, InputProcessor.applyPressureCurve(1.0f, gamma = 2.0f, deadzone = 0.05f), 0.001f)
        assertTrue(InputProcessor.shouldRejectPalm(true, isStylusInRange = true, isFingerTouch = true))
        assertFalse(InputProcessor.shouldRejectPalm(true, isStylusInRange = true, isFingerTouch = false))
    }

    @Test
    fun localization_arabicRtlAndEnglishLtr() {
        assertTrue(StringsCatalog.isRtl("ar"))
        assertFalse(StringsCatalog.isRtl("en"))
        assertEquals("اتصال", StringsCatalog.t("ar", "nav_connect"))
        assertEquals("Connect", StringsCatalog.t("en", "nav_connect"))
    }

    @Test
    fun updateLogic_semVerTrustCheckAndReleaseParsing() {
        assertTrue(UpdateLogic.isNewerVersion("v1.2.0", "1.1.0"))
        assertFalse(UpdateLogic.isNewerVersion("1.1.0", "1.1.0"))
        assertFalse(UpdateLogic.isNewerVersion("1.0.0", "1.1.0"))

        assertTrue(UpdateLogic.isTrustedDownloadUrl("https://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.1.0/NextPad.apk"))
        assertFalse(UpdateLogic.isTrustedDownloadUrl("http://evil.example.com/NextPad.apk"))

        val json = """
            [
              {
                "tag_name": "v1.2.0",
                "name": "NEXTPAD v1.2.0",
                "body": "New update",
                "draft": false,
                "published_at": "2026-12-15T10:00:00Z",
                "html_url": "https://github.com/AbdalrahmanOthman01/NextPad/releases/tag/v1.2.0",
                "assets": [
                  {
                    "name": "NextPad.apk",
                    "size": 41000000,
                    "browser_download_url": "https://github.com/AbdalrahmanOthman01/NextPad/releases/download/v1.2.0/NextPad.apk"
                  }
                ]
              }
            ]
        """.trimIndent()
        val parsed = UpdateLogic.parseGitHubReleasesJson(json)
        assertEquals(1, parsed.size)
        assertEquals("1.2.0", parsed[0].version)
        assertNotNull(parsed[0].apkUrl)
    }

    @Test
    fun annotateAndFullDisplay_allProToolsAndStringsAvailable() {
        assertTrue(DrawTool.entries.contains(DrawTool.PEN))
        assertTrue(DrawTool.entries.contains(DrawTool.HIGHLIGHTER))
        assertTrue(DrawTool.entries.contains(DrawTool.LINE))
        assertTrue(DrawTool.entries.contains(DrawTool.ARROW))
        assertTrue(DrawTool.entries.contains(DrawTool.RECTANGLE))
        assertTrue(DrawTool.entries.contains(DrawTool.ELLIPSE))
        assertTrue(DrawTool.entries.contains(DrawTool.LASER))
        assertTrue(DrawTool.entries.contains(DrawTool.ERASER))
        assertEquals("Full Display", StringsCatalog.t("en", "full_display"))
        assertEquals("ملء الشاشة", StringsCatalog.t("ar", "full_display"))
        assertEquals("About NEXTPAD & Developers", StringsCatalog.t("en", "about_title"))
        assertEquals("عن NEXTPAD والمطورون", StringsCatalog.t("ar", "about_title"))
        assertTrue(StringsCatalog.t("ar", "dev1_role") != "dev1_role")
        assertTrue(StringsCatalog.t("ar", "dev2_role") != "dev2_role")
        assertEquals("Auto Landscape", StringsCatalog.t("en", "orient_auto_land"))
        assertEquals("أفقي تلقائي", StringsCatalog.t("ar", "orient_auto_land"))
    }

    @Test
    fun inputProcessor_mapTouchToFrame_handlesLandscapeAndPortraitFit() {
        // 16:9 frame (1920x1080) inside a 20:9 landscape screen (2400x1080) -> side pillarboxes of 240px each
        val (leftX, midY) = InputProcessor.mapTouchToFrame(
            x = 240f, y = 540f,
            boxWidth = 2400f, boxHeight = 1080f,
            frameWidth = 1920f, frameHeight = 1080f,
            fillScreen = false
        )
        assertEquals(0f, leftX, 0.001f)
        assertEquals(0.5f, midY, 0.001f)

        val (rightX, _) = InputProcessor.mapTouchToFrame(
            x = 2160f, y = 540f,
            boxWidth = 2400f, boxHeight = 1080f,
            frameWidth = 1920f, frameHeight = 1080f,
            fillScreen = false
        )
        assertEquals(1f, rightX, 0.001f)

        // Fill mode maps across full box width
        val (fillX, _) = InputProcessor.mapTouchToFrame(
            x = 1200f, y = 540f,
            boxWidth = 2400f, boxHeight = 1080f,
            frameWidth = 1920f, frameHeight = 1080f,
            fillScreen = true
        )
        assertEquals(0.5f, fillX, 0.001f)
    }
}
