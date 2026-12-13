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
}
