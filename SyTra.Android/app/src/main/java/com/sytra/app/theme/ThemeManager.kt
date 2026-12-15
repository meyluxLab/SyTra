package com.sytra.app.theme

import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import androidx.core.view.WindowCompat
import com.sytra.app.data.AppStorage

data class SyThemePalette(
    val appBg: Int,
    val cardBg: Int,
    val subCardBg: Int,
    val border: Int,
    val textPrimary: Int,
    val textSecondary: Int,
    val accent: Int,
    val danger: Int,
    val btnSecondary: Int,
    val isLight: Boolean
)

object ThemeManager {

    val themeNames = listOf(
        "Emerald Night",
        "White & Gold",
        "Black & Gold",
        "Nord Frost",
        "Catppuccin",
        "Tokyo Night",
        "Royal Violet",
        "Crimson Carbon",
        "Sage & Sand",
        "Dark",
        "Light",
        "Rose & Pearl"
    )

    private val palettes = mapOf(
        "Emerald Night" to p("#071316", "#0D1E22", "#081417", "#1A3238", "#F1F5F9", "#6B8B94", "#00A878", "#F43F5E", "#13292F", false),
        "White & Gold" to p("#FAF8F5", "#FFFFFF", "#F4EFE6", "#E2D5BE", "#1E1B16", "#7C705E", "#C59B27", "#DC2626", "#EFE7D8", true),
        "Black & Gold" to p("#09090B", "#121216", "#0D0D10", "#2A2518", "#FAF7F0", "#9E9175", "#D4A017", "#F43F5E", "#1E1B14", false),
        "Nord Frost" to p("#242933", "#2E3440", "#272C36", "#3B4252", "#ECEFF4", "#94A3B8", "#4F98AD", "#BF616A", "#3B4252", false),
        "Catppuccin" to p("#11111B", "#1E1E2E", "#181825", "#313244", "#CDD6F4", "#9399B2", "#8B5CF6", "#F38BA8", "#313244", false),
        "Tokyo Night" to p("#13141C", "#1A1B26", "#16161E", "#292E42", "#C0CAF5", "#787C99", "#4F7DF3", "#F7768E", "#24283B", false),
        "Royal Violet" to p("#0E0A18", "#171126", "#110C1D", "#2D2148", "#F3EFFE", "#9B8AB8", "#8B5CF6", "#F43F5E", "#221938", false),
        "Crimson Carbon" to p("#0B0B0D", "#151519", "#101014", "#2E1D21", "#F8FAFC", "#9A8A8E", "#E11D48", "#FB7185", "#24171B", false),
        "Sage & Sand" to p("#F3F2ED", "#FAF9F5", "#EAE8DF", "#D4D0C3", "#232B24", "#657063", "#588157", "#C94A4A", "#E0DDD2", true),
        "Dark" to p("#0F172A", "#1E293B", "#131C2E", "#334155", "#F8FAFC", "#94A3B8", "#3B82F6", "#EF4444", "#334155", false),
        "Light" to p("#F1F5F9", "#FFFFFF", "#F8FAFC", "#CBD5E1", "#0F172A", "#64748B", "#2563EB", "#E11D48", "#E2E8F0", true),
        "Rose & Pearl" to p("#FDF6F8", "#FFFFFF", "#F9ECF0", "#EAD2DA", "#2D1B22", "#8A6A75", "#D9467A", "#E11D48", "#F3DCE4", true)
    )

    private fun p(
        appBg: String,
        cardBg: String,
        subCardBg: String,
        border: String,
        textPrimary: String,
        textSecondary: String,
        accent: String,
        danger: String,
        btnSecondary: String,
        isLight: Boolean
    ) = SyThemePalette(
        Color.parseColor(appBg),
        Color.parseColor(cardBg),
        Color.parseColor(subCardBg),
        Color.parseColor(border),
        Color.parseColor(textPrimary),
        Color.parseColor(textSecondary),
        Color.parseColor(accent),
        Color.parseColor(danger),
        Color.parseColor(btnSecondary),
        isLight
    )

    fun current(context: Context): SyThemePalette {
        val name = AppStorage(context).settings.theme
        return palettes[name] ?: palettes.getValue("Emerald Night")
    }

    fun applySystemBars(activity: Activity, palette: SyThemePalette) {
        activity.window.statusBarColor = palette.appBg
        activity.window.navigationBarColor = palette.appBg
        val controller = WindowCompat.getInsetsController(activity.window, activity.window.decorView)
        controller.isAppearanceLightStatusBars = palette.isLight
        controller.isAppearanceLightNavigationBars = palette.isLight
    }

    fun cardDrawable(context: Context, palette: SyThemePalette): GradientDrawable {
        val d = context.resources.displayMetrics.density
        return GradientDrawable().apply {
            setColor(palette.cardBg)
            setStroke((1 * d).toInt().coerceAtLeast(1), palette.border)
            cornerRadius = 14f * d
        }
    }

    fun inputDrawable(context: Context, palette: SyThemePalette): GradientDrawable {
        val d = context.resources.displayMetrics.density
        return GradientDrawable().apply {
            setColor(palette.subCardBg)
            setStroke((1 * d).toInt().coerceAtLeast(1), palette.border)
            cornerRadius = 10f * d
        }
    }
}