package com.areimel.quest3hud.phone.ui.hud

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.selection.selectable
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.areimel.quest3hud.link.actions.ProfileChoice
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.ChoiceRow
import com.areimel.quest3hud.phone.ui.Loading
import com.areimel.quest3hud.phone.ui.ScreenColumn
import com.areimel.quest3hud.phone.ui.SectionTitle
import com.areimel.quest3hud.phone.ui.ShowMessages
import com.areimel.quest3hud.phone.ui.SwitchRow
import com.areimel.quest3hud.phone.ui.rememberHolder
import kotlin.math.roundToInt

@Composable
fun HudScreen(graph: AppGraph) {
    val holder = rememberHolder("hud") { HudHolder(graph.documents, graph.actions, it) }
    ShowMessages(holder)
    val model = holder.state.collectAsStateWithLifecycle().value ?: return Loading()
    val search by holder.search.collectAsStateWithLifecycle()
    val prefs = model.prefs
    ScreenColumn {
        SectionTitle(stringResource(R.string.hud_profiles))
        for (profile in model.profiles) ProfileRow(profile) { holder.activate(profile.id) }

        SectionTitle(stringResource(R.string.hud_display))
        SwitchRow(stringResource(R.string.hud_24_hour), prefs.use24Hour) { on -> holder.setPrefs { it.copy(use24Hour = on) } }
        SwitchRow(stringResource(R.string.hud_effects), prefs.effectsEnabled) { on ->
            holder.setPrefs { it.copy(effectsEnabled = on) }
        }
        SwitchRow(stringResource(R.string.hud_sound), prefs.soundEnabled) { on ->
            holder.setPrefs { it.copy(soundEnabled = on) }
        }
        SwitchRow(stringResource(R.string.hud_bright_room), prefs.brightRoom) { on ->
            holder.setPrefs { it.copy(brightRoom = on) }
        }
        val failures by holder.brightnessFailures.collectAsStateWithLifecycle()
        Brightness(prefs.brightness, failures) { holder.setBrightness(it) }

        Effect(R.string.hud_glow, prefs.glow) { level -> holder.setPrefs { it.copy(glow = level) } }
        Effect(R.string.hud_texture, prefs.displayTexture) { level -> holder.setPrefs { it.copy(displayTexture = level) } }
        Effect(R.string.hud_glass, prefs.glass) { level -> holder.setPrefs { it.copy(glass = level) } }
        Effect(R.string.hud_motes, prefs.motes) { level -> holder.setPrefs { it.copy(motes = level) } }

        WeatherSection(model, search, holder)
    }
}

@Composable
private fun ProfileRow(profile: ProfileChoice, onSelect: () -> Unit) = Row(
    modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)
        .selectable(selected = profile.active, role = Role.RadioButton, onClick = onSelect),
    verticalAlignment = Alignment.CenterVertically,
    horizontalArrangement = Arrangement.spacedBy(12.dp),
) {
    RadioButton(selected = profile.active, onClick = null)
    Text(profile.name, Modifier.weight(1f))
    if (profile.active) Text(stringResource(R.string.hud_profile_active), color = MaterialTheme.colorScheme.primary)
}

/** Holds the value while the slider moves and saves it on release. */
@Composable
private fun Brightness(stored: Double, failures: Int, onCommit: (Double) -> Unit) {
    val range = Contract.PrefsLimits.brightness
    var moving by remember { mutableStateOf(false) }
    var value by remember { mutableStateOf(stored.toFloat()) }
    LaunchedEffect(stored, failures) { if (!moving) value = stored.toFloat() }
    val label = stringResource(R.string.hud_brightness)
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
        Text(label)
        Text(stringResource(R.string.hud_percent, (value * 100).roundToInt()))
    }
    Slider(
        value = value,
        onValueChange = {
            moving = true
            value = it
        },
        onValueChangeFinished = {
            moving = false
            // Whole percents, so that the stored number stays short.
            onCommit((value * 100).roundToInt() / 100.0)
        },
        valueRange = range.min.toFloat()..range.max.toFloat(),
        modifier = Modifier.semantics { contentDescription = label },
    )
}

@Composable
private fun Effect(title: Int, level: String, onSelect: (String) -> Unit) {
    Text(stringResource(title))
    // The levels are the contract's own words: Off, Low, Full.
    ChoiceRow(Contract.effectLevels, level, { it }, onSelect)
}
