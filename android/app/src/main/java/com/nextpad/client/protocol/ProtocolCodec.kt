package com.nextpad.client.protocol

import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

object ProtocolConstants {
    val MAGIC = byteArrayOf('N'.code.toByte(), 'P'.code.toByte(), 'A'.code.toByte(), 'D'.code.toByte())
    const val VERSION: Byte = 1
    const val HEADER_SIZE = 12
    const val MAX_PAYLOAD_BYTES = 16 * 1024 * 1024
    const val DEFAULT_TCP_PORT = 47620
    const val DEFAULT_UDP_DISCOVERY_PORT = 47621
    const val DISCOVERY_MAGIC = "NEXTPAD_DISCOVER_V1"
    const val APP_VERSION = "1.5.0"
}

enum class MessageType(val id: Byte) {
    HELLO(0x01),
    HELLO_ACK(0x02),
    PAIR_REQUEST(0x03),
    PAIR_RESPONSE(0x04),
    DISPLAY_CONFIG(0x05),
    VIDEO_FRAME(0x06),
    POINTER_EVENT(0x07),
    STYLUS_EVENT(0x08),
    KEY_EVENT(0x09),
    CONTROL_COMMAND(0x0A),
    HEARTBEAT_PING(0x0B),
    HEARTBEAT_PONG(0x0C),
    TELEMETRY_REPORT(0x0D),
    ERROR_NOTICE(0x0E);

    companion object {
        fun fromByte(b: Byte): MessageType = entries.firstOrNull { it.id == b }
            ?: throw IOException("Unknown NEXTPAD message type: $b")
    }
}

data class ProtocolFrame(
    val type: MessageType,
    val flags: Short = 0,
    val payload: ByteArray
) {
    fun serialize(): ByteArray {
        if (payload.size > ProtocolConstants.MAX_PAYLOAD_BYTES) {
            throw IOException("Payload exceeds max limit: ${payload.size}")
        }
        val buf = ByteBuffer.allocate(ProtocolConstants.HEADER_SIZE + payload.size)
            .order(ByteOrder.LITTLE_ENDIAN)
        buf.put(ProtocolConstants.MAGIC)
        buf.put(ProtocolConstants.VERSION)
        buf.put(type.id)
        buf.putShort(flags)
        buf.putInt(payload.size)
        buf.put(payload)
        return buf.array()
    }

    fun payloadAsUtf8(): String = payload.toString(Charsets.UTF_8)

    companion object {
        fun fromJson(type: MessageType, json: String, flags: Short = 0): ProtocolFrame =
            ProtocolFrame(type, flags, json.toByteArray(Charsets.UTF_8))

        fun write(out: OutputStream, frame: ProtocolFrame) {
            out.write(frame.serialize())
            out.flush()
        }

        fun read(input: InputStream): ProtocolFrame? {
            val header = ByteArray(ProtocolConstants.HEADER_SIZE)
            val dis = DataInputStream(input)
            val first = input.read()
            if (first == -1) return null
            header[0] = first.toByte()
            try {
                dis.readFully(header, 1, ProtocolConstants.HEADER_SIZE - 1)
            } catch (_: EOFException) {
                return null
            }

            for (i in 0..3) {
                if (header[i] != ProtocolConstants.MAGIC[i]) {
                    throw IOException("Invalid NEXTPAD frame magic")
                }
            }
            if (header[4] != ProtocolConstants.VERSION) {
                throw IOException("Unsupported protocol version: ${header[4]}")
            }

            val bb = ByteBuffer.wrap(header).order(ByteOrder.LITTLE_ENDIAN)
            val type = MessageType.fromByte(header[5])
            val flags = bb.getShort(6)
            val length = bb.getInt(8)
            if (length < 0 || length > ProtocolConstants.MAX_PAYLOAD_BYTES) {
                throw IOException("Frame payload length out of bounds: $length")
            }

            val payload = ByteArray(length)
            if (length > 0) {
                dis.readFully(payload)
            }
            return ProtocolFrame(type, flags, payload)
        }
    }
}

data class VideoFramePacket(
    val captureTimestampUs: Long,
    val sequenceNumber: Int,
    val width: Int,
    val height: Int,
    val codec: Byte,
    val flags: Byte,
    val encodedData: ByteArray
) {
    companion object {
        const val HEADER_SIZE = 18

        fun parse(bytes: ByteArray): VideoFramePacket {
            if (bytes.size < HEADER_SIZE) throw IOException("VideoFrame too short")
            val bb = ByteBuffer.wrap(bytes).order(ByteOrder.LITTLE_ENDIAN)
            val ts = bb.getLong(0)
            val seq = bb.getInt(8)
            val width = bb.getShort(12).toInt() and 0xFFFF
            val height = bb.getShort(14).toInt() and 0xFFFF
            val codec = bytes[16]
            val flags = bytes[17]
            val data = bytes.copyOfRange(HEADER_SIZE, bytes.size)
            return VideoFramePacket(ts, seq, width, height, codec, flags, data)
        }
    }
}

object PointerAction {
    const val RELATIVE_MOVE: Byte = 0
    const val ABSOLUTE_MOVE: Byte = 1
    const val BUTTON_DOWN: Byte = 2
    const val BUTTON_UP: Byte = 3
    const val VERTICAL_SCROLL: Byte = 4
    const val HORIZONTAL_SCROLL: Byte = 5
    const val PINCH_ZOOM: Byte = 6
}

object PointerButton {
    const val NONE: Byte = 0
    const val LEFT: Byte = 1
    const val RIGHT: Byte = 2
    const val MIDDLE: Byte = 3
}

data class PointerEventPacket(
    val action: Byte,
    val button: Byte = PointerButton.NONE,
    val normX: Float = 0f,
    val normY: Float = 0f,
    val deltaX: Float = 0f,
    val deltaY: Float = 0f,
    val scrollDelta: Float = 0f
) {
    fun toBytes(): ByteArray {
        val bb = ByteBuffer.allocate(24).order(ByteOrder.LITTLE_ENDIAN)
        bb.put(action)
        bb.put(button)
        bb.putShort(0)
        bb.putFloat(normX)
        bb.putFloat(normY)
        bb.putFloat(deltaX)
        bb.putFloat(deltaY)
        bb.putFloat(scrollDelta)
        return bb.array()
    }
}

object StylusAction {
    const val HOVER: Byte = 0
    const val DOWN: Byte = 1
    const val MOVE: Byte = 2
    const val UP: Byte = 3
    const val CANCEL: Byte = 4
}

object StylusTool {
    const val PEN: Byte = 0
    const val ERASER: Byte = 1
}

data class StylusEventPacket(
    val action: Byte,
    val toolType: Byte = StylusTool.PEN,
    val buttons: Short = 0,
    val normX: Float,
    val normY: Float,
    val pressure: Float,
    val tiltX: Float = 0f,
    val tiltY: Float = 0f,
    val orientation: Float = 0f,
    val contactId: Int = 1,
    val capabilityFlags: Int = 0
) {
    fun toBytes(): ByteArray {
        val bb = ByteBuffer.allocate(36).order(ByteOrder.LITTLE_ENDIAN)
        bb.put(action)
        bb.put(toolType)
        bb.putShort(buttons)
        bb.putFloat(normX)
        bb.putFloat(normY)
        bb.putFloat(pressure)
        bb.putFloat(tiltX)
        bb.putFloat(tiltY)
        bb.putFloat(orientation)
        bb.putInt(contactId)
        bb.putInt(capabilityFlags)
        return bb.array()
    }
}

object PairingCrypto {
    fun computeProofHex(secret: String, challengeHex: String): String {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(secret.toByteArray(Charsets.UTF_8), "HmacSHA256"))
        val digest = mac.doFinal(challengeHex.toByteArray(Charsets.UTF_8))
        return digest.joinToString("") { "%02x".format(it) }
    }
}
