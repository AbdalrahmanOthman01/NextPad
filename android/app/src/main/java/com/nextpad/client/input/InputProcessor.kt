package com.nextpad.client.input

import kotlin.math.pow

object InputProcessor {
    fun clampNormalized(value: Float): Float = value.coerceIn(0f, 1f)

    fun applyPressureCurve(
        rawPressure: Float,
        gamma: Float = 1.0f,
        deadzone: Float = 0.02f
    ): Float {
        val clamped = rawPressure.coerceIn(0f, 1f)
        if (clamped <= deadzone) return 0f
        val normalized = (clamped - deadzone) / (1f - deadzone).coerceAtLeast(0.001f)
        return normalized.coerceIn(0f, 1f).pow(gamma.coerceIn(0.25f, 4.0f)).coerceIn(0f, 1f)
    }

    fun shouldRejectPalm(
        palmRejectionEnabled: Boolean,
        isStylusInRange: Boolean,
        isFingerTouch: Boolean
    ): Boolean = palmRejectionEnabled && isStylusInRange && isFingerTouch

    fun computeTiltDegrees(tiltRad: Float, orientationRad: Float): Pair<Float, Float> {
        val tiltDeg = Math.toDegrees(tiltRad.toDouble()).toFloat().coerceIn(-90f, 90f)
        val tiltX = (tiltDeg * kotlin.math.sin(orientationRad.toDouble())).toFloat().coerceIn(-90f, 90f)
        val tiltY = (tiltDeg * kotlin.math.cos(orientationRad.toDouble())).toFloat().coerceIn(-90f, 90f)
        return tiltX to tiltY
    }

    /**
     * Maps a touch/stylus point inside the Display container to normalized [0..1] desktop coordinates,
     * accounting for letterboxing/pillarboxing when [fillScreen] is false (ContentScale.Fit) in both
     * Portrait and Landscape orientations.
     */
    fun mapTouchToFrame(
        x: Float,
        y: Float,
        boxWidth: Float,
        boxHeight: Float,
        frameWidth: Float,
        frameHeight: Float,
        fillScreen: Boolean
    ): Pair<Float, Float> {
        if (boxWidth <= 0f || boxHeight <= 0f) return 0f to 0f
        if (fillScreen || frameWidth <= 0f || frameHeight <= 0f) {
            return clampNormalized(x / boxWidth) to clampNormalized(y / boxHeight)
        }
        val boxAspect = boxWidth / boxHeight
        val frameAspect = frameWidth / frameHeight
        val renderedWidth: Float
        val renderedHeight: Float
        if (frameAspect > boxAspect) {
            renderedWidth = boxWidth
            renderedHeight = boxWidth / frameAspect
        } else {
            renderedHeight = boxHeight
            renderedWidth = boxHeight * frameAspect
        }
        val offsetX = (boxWidth - renderedWidth) * 0.5f
        val offsetY = (boxHeight - renderedHeight) * 0.5f
        val nx = clampNormalized((x - offsetX) / renderedWidth.coerceAtLeast(1f))
        val ny = clampNormalized((y - offsetY) / renderedHeight.coerceAtLeast(1f))
        return nx to ny
    }
}
