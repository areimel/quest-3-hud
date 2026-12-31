package com.areimel.quest3hud.phone.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

private val colors = darkColorScheme(
    primary = Color(Palette.PRIMARY),
    onPrimary = Color(Palette.BACKGROUND),
    primaryContainer = Color(Palette.CONTAINER),
    onPrimaryContainer = Color(Palette.TEXT),
    secondary = Color(Palette.ACCENT),
    onSecondary = Color(Palette.BACKGROUND),
    secondaryContainer = Color(Palette.CONTAINER),
    onSecondaryContainer = Color(Palette.TEXT),
    tertiary = Color(Palette.LIVE),
    onTertiary = Color(Palette.BACKGROUND),
    error = Color(Palette.ALERT),
    onError = Color(Palette.BACKGROUND),
    background = Color(Palette.BACKGROUND),
    onBackground = Color(Palette.TEXT),
    surface = Color(Palette.BACKGROUND),
    onSurface = Color(Palette.TEXT),
    surfaceVariant = Color(Palette.SURFACE_HIGH),
    onSurfaceVariant = Color(Palette.MUTED),
    surfaceContainerLowest = Color(Palette.BACKGROUND),
    surfaceContainerLow = Color(Palette.SURFACE),
    surfaceContainer = Color(Palette.SURFACE),
    surfaceContainerHigh = Color(Palette.SURFACE_HIGH),
    surfaceContainerHighest = Color(Palette.SURFACE_HIGH),
    outline = Color(Palette.MUTED),
    outlineVariant = Color(Palette.CONTAINER),
)

@Composable
fun AppTheme(content: @Composable () -> Unit) = MaterialTheme(colorScheme = colors, content = content)
