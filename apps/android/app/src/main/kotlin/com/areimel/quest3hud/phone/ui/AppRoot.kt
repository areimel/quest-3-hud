package com.areimel.quest3hud.phone.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.ui.hud.HudScreen
import com.areimel.quest3hud.phone.ui.notes.NotesScreen
import com.areimel.quest3hud.phone.ui.pair.PairScreen
import com.areimel.quest3hud.phone.ui.status.StatusScreen
import com.areimel.quest3hud.phone.ui.timer.TimerScreen

@Composable
fun AppRoot(graph: AppGraph) = AppTheme {
    var tab by rememberSaveable { mutableStateOf(startTab(graph.sharing.link.value.headsetName)) }
    val snackbar = remember { SnackbarHostState() }
    val saved = rememberSaveableStateHolder()
    // Registered before the screens, so a screen's own back handler wins.
    BackHandler(enabled = backTarget(tab) != null) { backTarget(tab)?.let { tab = it } }
    CompositionLocalProvider(LocalSnackbar provides snackbar) {
        Scaffold(
            snackbarHost = { SnackbarHost(snackbar) },
            bottomBar = {
                NavigationBar {
                    for (item in Tab.entries) {
                        NavigationBarItem(
                            selected = item == tab,
                            onClick = { tab = item },
                            // The label says it, so the icon has no description of its own.
                            icon = { Icon(painterResource(item.icon), contentDescription = null) },
                            label = { Text(stringResource(item.label), maxLines = 1, overflow = TextOverflow.Ellipsis) },
                        )
                    }
                }
            },
        ) { inner ->
            Box(Modifier.fillMaxSize().padding(inner).consumeWindowInsets(inner).imePadding()) {
                saved.SaveableStateProvider(tab) {
                    when (tab) {
                        Tab.STATUS -> StatusScreen(graph)
                        Tab.HUD -> HudScreen(graph)
                        Tab.NOTES -> NotesScreen(graph)
                        Tab.TIMER -> TimerScreen(graph)
                        Tab.PAIR -> PairScreen(graph)
                    }
                }
            }
        }
    }
}
