package com.areimel.quest3hud.phone.ui.timer

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.repeatOnLifecycle
import com.areimel.quest3hud.link.actions.TimerView
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.ChoiceRow
import com.areimel.quest3hud.phone.ui.Hint
import com.areimel.quest3hud.phone.ui.Loading
import com.areimel.quest3hud.phone.ui.ScreenColumn
import com.areimel.quest3hud.phone.ui.SectionTitle
import com.areimel.quest3hud.phone.ui.ShowMessages
import com.areimel.quest3hud.phone.ui.rememberHolder
import kotlinx.coroutines.delay

private const val TICK_MS = 200L

@Composable
fun TimerScreen(graph: AppGraph) {
    val holder = rememberHolder("timer") { TimerHolder(graph.documents, graph.actions, it) }
    ShowMessages(holder)
    val owner = LocalLifecycleOwner.current
    // Ticks only while the screen is in front.
    val now by produceState(graph.clock.now(), owner) {
        owner.lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (true) {
                value = graph.clock.now()
                delay(TICK_MS)
            }
        }
    }
    val timer = holder.state.collectAsStateWithLifecycle().value ?: return Loading()
    val view = TimerView.of(timer, now)
    ScreenColumn {
        view.alert?.let { alert ->
            Card(Modifier.fillMaxWidth()) {
                Text(
                    alert.title,
                    Modifier.padding(start = 16.dp, top = 16.dp, end = 16.dp),
                    style = MaterialTheme.typography.titleMedium,
                    color = MaterialTheme.colorScheme.tertiary,
                )
                Text(alert.message, Modifier.padding(horizontal = 16.dp))
                Button(onClick = { holder.dismiss() }, Modifier.padding(16.dp)) {
                    Text(stringResource(R.string.timer_dismiss))
                }
            }
        }
        Text(view.caption, style = MaterialTheme.typography.titleMedium)
        Text(
            view.time,
            style = MaterialTheme.typography.displayLarge,
            color = if (view.urgent) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurface,
        )
        if (view.detail.isNotEmpty()) Hint(view.detail)
        Actions {
            Button(onClick = { holder.startOrPause(view.running) }, Modifier.heightIn(min = 48.dp)) {
                Text(view.primaryLabel)
            }
            OutlinedButton(onClick = { holder.reset() }, Modifier.heightIn(min = 48.dp), enabled = view.canReset) {
                Text(stringResource(R.string.timer_reset))
            }
        }
        SectionTitle(stringResource(R.string.timer_mode))
        ChoiceRow(Contract.timerModes, view.mode, { modeName(it) }) { if (it != view.mode) holder.setMode(it) }
        Lengths(holder, lengthChoice(view), timer.durationMs)
    }
}

@Composable
private fun modeName(mode: String): String = when (mode) {
    "Countdown" -> stringResource(R.string.timer_mode_countdown)
    "Stopwatch" -> stringResource(R.string.timer_mode_stopwatch)
    "Pomodoro" -> stringResource(R.string.timer_mode_pomodoro)
    else -> mode
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Actions(content: @Composable () -> Unit) =
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) { content() }

@Composable
private fun Lengths(holder: TimerHolder, choice: LengthChoice, durationMs: Long) {
    if (choice == LengthChoice.HIDDEN) return
    var typed by rememberSaveable { mutableStateOf("") }
    val open = choice == LengthChoice.OPEN
    SectionTitle(stringResource(R.string.timer_length))
    if (!open) Hint(stringResource(R.string.timer_length_locked))
    Actions {
        for (preset in holder.presets) {
            FilterChip(
                selected = preset == durationMs,
                onClick = { holder.setLength(preset) },
                enabled = open,
                label = { Text(TimerView.formatLength(preset)) },
                modifier = Modifier.heightIn(min = 48.dp),
            )
        }
    }
    OutlinedTextField(
        value = typed,
        onValueChange = { typed = it.take(MAX_TYPED) },
        label = { Text(stringResource(R.string.timer_own_length)) },
        supportingText = { Text(stringResource(R.string.timer_own_hint)) },
        singleLine = true,
        enabled = open,
        modifier = Modifier.fillMaxWidth(),
    )
    OutlinedButton(
        onClick = { holder.setTypedLength(typed) },
        enabled = open && typed.isNotBlank(),
        modifier = Modifier.heightIn(min = 48.dp),
    ) { Text(stringResource(R.string.timer_set)) }
}

private const val MAX_TYPED = 16
