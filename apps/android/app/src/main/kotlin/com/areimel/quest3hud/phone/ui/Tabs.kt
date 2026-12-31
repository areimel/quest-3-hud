package com.areimel.quest3hud.phone.ui

import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import com.areimel.quest3hud.phone.R

enum class Tab(@StringRes val label: Int, @DrawableRes val icon: Int) {
    STATUS(R.string.tab_status, R.drawable.ic_tab_status),
    HUD(R.string.tab_hud, R.drawable.ic_tab_hud),
    NOTES(R.string.tab_notes, R.drawable.ic_tab_notes),
    TIMER(R.string.tab_timer, R.drawable.ic_tab_timer),
    PAIR(R.string.tab_pair, R.drawable.ic_tab_pair),
}

/** Pair until a headset is paired, then Status. */
fun startTab(headsetName: String?): Tab = if (headsetName == null) Tab.PAIR else Tab.STATUS

/** Where back goes from `current`; null leaves the app. */
fun backTarget(current: Tab): Tab? = if (current == Tab.STATUS) null else Tab.STATUS
