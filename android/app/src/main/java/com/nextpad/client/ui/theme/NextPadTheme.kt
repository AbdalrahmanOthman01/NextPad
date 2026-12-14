package com.nextpad.client.ui.theme

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.nextpad.client.model.ThemeMode
import com.nextpad.client.model.UiAccent
import com.nextpad.client.model.UiCorner
import com.nextpad.client.model.UiDensity
import com.nextpad.client.model.UiStyle

data class UiStyleConfig(
    val isDark: Boolean = true,
    val style: UiStyle = UiStyle.APPLE_GLASS,
    val accent: Color = Color(0xFF3B82F6),
    val cornerRadius: Dp = 18.dp,
    val cardPadding: Dp = 16.dp
)

val LocalUiStyleConfig = staticCompositionLocalOf { UiStyleConfig() }

@Composable
fun NextPadTheme(
    themeMode: ThemeMode,
    uiStyle: UiStyle = UiStyle.APPLE_GLASS,
    uiAccent: UiAccent = UiAccent.COBALT_BLUE,
    uiCorner: UiCorner = UiCorner.BALANCED,
    uiDensity: UiDensity = UiDensity.COMFORTABLE,
    isRtl: Boolean,
    content: @Composable () -> Unit
) {
    val darkTheme = when (themeMode) {
        ThemeMode.DARK -> true
        ThemeMode.LIGHT -> false
        ThemeMode.SYSTEM -> isSystemInDarkTheme()
    }
    val accentColor = Color(if (darkTheme) uiAccent.darkColor else uiAccent.lightColor)

    val scheme = if (darkTheme) {
        darkColorScheme(
            primary = accentColor,
            onPrimary = Color.White,
            secondary = Color(0xFF10B981),
            background = if (uiStyle == UiStyle.ELEVATED) Color(0xFF070B14) else Color(0xFF0B1120),
            surface = if (uiStyle == UiStyle.APPLE_GLASS) Color(0xB8162338) else Color(0xFF141D2E),
            surfaceVariant = if (uiStyle == UiStyle.APPLE_GLASS) Color(0x991E2D45) else Color(0xFF1E293B),
            onBackground = Color(0xFFF8FAFC),
            onSurface = Color(0xFFF8FAFC),
            onSurfaceVariant = Color(0xFF94A3B8),
            outlineVariant = if (uiStyle == UiStyle.APPLE_GLASS) Color(0x40FFFFFF) else Color(0xFF2B394F),
            error = Color(0xFFEF4444)
        )
    } else {
        lightColorScheme(
            primary = accentColor,
            onPrimary = Color.White,
            secondary = Color(0xFF059669),
            background = if (uiStyle == UiStyle.APPLE_GLASS) Color(0xFFECF2FA) else Color(0xFFF4F6FA),
            surface = if (uiStyle == UiStyle.APPLE_GLASS) Color(0xCCFFFFFF) else Color.White,
            surfaceVariant = if (uiStyle == UiStyle.APPLE_GLASS) Color(0xAAE2E8F0) else Color(0xFFEEF2F8),
            onBackground = Color(0xFF0F172A),
            onSurface = Color(0xFF0F172A),
            onSurfaceVariant = Color(0xFF475569),
            outlineVariant = if (uiStyle == UiStyle.APPLE_GLASS) Color(0xCCFFFFFF) else Color(0xFFD6DEE9),
            error = Color(0xFFDC2626)
        )
    }

    val styleConfig = UiStyleConfig(
        isDark = darkTheme,
        style = uiStyle,
        accent = accentColor,
        cornerRadius = uiCorner.dp.dp,
        cardPadding = uiDensity.padDp.dp
    )
    val direction = if (isRtl) LayoutDirection.Rtl else LayoutDirection.Ltr

    CompositionLocalProvider(
        LocalLayoutDirection provides direction,
        LocalUiStyleConfig provides styleConfig
    ) {
        MaterialTheme(
            colorScheme = scheme,
            content = content
        )
    }
}

@Composable
fun NextPadBackdrop(
    modifier: Modifier = Modifier,
    content: @Composable BoxScope.() -> Unit
) {
    val cfg = LocalUiStyleConfig.current
    val bgModifier = if (cfg.style == UiStyle.APPLE_GLASS) {
        val brush = if (cfg.isDark) {
            Brush.linearGradient(
                colors = listOf(
                    cfg.accent.copy(alpha = 0.24f),
                    Color(0xFF0B1120),
                    Color(0xFF0D1B2A)
                )
            )
        } else {
            Brush.linearGradient(
                colors = listOf(
                    cfg.accent.copy(alpha = 0.16f),
                    Color(0xFFEEF4FC),
                    Color(0xFFE3ECF8)
                )
            )
        }
        modifier.fillMaxSize().background(Color(if (cfg.isDark) 0xFF090E1A else 0xFFEDF3FA)).background(brush)
    } else {
        modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)
    }

    Box(modifier = bgModifier, content = content)
}

@Composable
fun NextPadSurfaceCard(
    modifier: Modifier = Modifier,
    content: @Composable ColumnScope.() -> Unit
) {
    val cfg = LocalUiStyleConfig.current
    val shape = RoundedCornerShape(cfg.cornerRadius)
    val border = when (cfg.style) {
        UiStyle.APPLE_GLASS -> BorderStroke(
            width = 1.dp,
            brush = Brush.verticalGradient(
                colors = if (cfg.isDark) {
                    listOf(Color.White.copy(alpha = 0.34f), Color.White.copy(alpha = 0.08f))
                } else {
                    listOf(Color.White.copy(alpha = 0.92f), Color(0xFFCBD5E1).copy(alpha = 0.45f))
                }
            )
        )
        UiStyle.ELEVATED -> BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)
        UiStyle.CLASSIC -> BorderStroke(0.8.dp, MaterialTheme.colorScheme.outlineVariant)
    }
    val elevation = when (cfg.style) {
        UiStyle.ELEVATED -> 6.dp
        UiStyle.APPLE_GLASS -> 2.dp
        UiStyle.CLASSIC -> 0.dp
    }

    Surface(
        modifier = modifier.fillMaxWidth(),
        shape = shape,
        color = MaterialTheme.colorScheme.surface,
        border = border,
        shadowElevation = elevation
    ) {
        Column(
            modifier = Modifier.padding(cfg.cardPadding).fillMaxWidth(),
            content = content
        )
    }
}
