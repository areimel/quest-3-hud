package com.areimel.quest3hud.phone.ui.pair

import android.os.SystemClock
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.status.everySecond
import com.areimel.quest3hud.phone.ui.status.rememberShareGate

@Composable
fun PairScreen(graph: AppGraph) {
    val model = viewModel { PairViewModel(graph.sharing) }
    val link by graph.sharing.link.collectAsStateWithLifecycle()
    val offer by graph.sharing.offer.collectAsStateWithLifecycle()
    val network by graph.sharing.network.collectAsStateWithLifecycle()
    val work by model.work.collectAsStateWithLifecycle()
    // The offer's expiry is on the monotonic clock, which setting the phone's time does not move.
    val now = everySecond(graph.clock) { SystemClock.elapsedRealtime() }
    val gate = rememberShareGate(onAnswered = {
        graph.sensors.permissionsChanged()
        graph.sharing.permissionsChanged()
    })

    Column(
        Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        when (val ui = pairUi(link, offer, network, now)) {
            is PairUi.Unpaired -> Unpaired(ui, work) { gate(model::showCode) }
            is PairUi.Offering -> Offering(ui, model::cancel)
            is PairUi.Paired -> Paired(ui, model::forget)
        }
        if (work.saveFailed) {
            Text(stringResource(R.string.pair_save_failed), color = MaterialTheme.colorScheme.error)
        }
    }
}

@Composable
private fun Unpaired(ui: PairUi.Unpaired, work: PairWork, onShow: () -> Unit) {
    Text(stringResource(R.string.pair_intro))
    Text(stringResource(R.string.pair_turns_sharing_on))
    if (ui.noAddress) Text(stringResource(R.string.pair_no_network))
    ui.problem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
    if (work.failed) Text(stringResource(R.string.pair_failed), color = MaterialTheme.colorScheme.error)
    Button(onClick = onShow, enabled = !work.busy) {
        Text(stringResource(if (work.busy) R.string.pair_making_code else R.string.pair_show_code))
    }
}

@Composable
private fun Offering(ui: PairUi.Offering, onCancel: () -> Unit) {
    BrightSecureWindow()
    val qr = ui.qr
    if (qr != null) {
        QrCode(qr)
        Text(stringResource(R.string.pair_distance), textAlign = TextAlign.Center)
    }
    if (ui.addresses.isEmpty()) {
        Text(stringResource(R.string.pair_no_network))
    } else {
        ui.addresses.forEach { Text(stringResource(R.string.pair_address, it, ui.port)) }
    }
    if (ui.addresses.size > 1) Text(stringResource(R.string.pair_address_choice), textAlign = TextAlign.Center)
    if (ui.newCodeForQr) Text(stringResource(R.string.pair_new_code_for_qr), textAlign = TextAlign.Center)
    ui.problem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
    TypedCode(ui)
    // With neither code left there is nothing the time could be for.
    if (ui.code != null || qr != null) Text(stringResource(R.string.pair_time_left, ui.timeLeft))
    OutlinedButton(onClick = onCancel) { Text(stringResource(R.string.pair_cancel)) }
}

@Composable
private fun TypedCode(ui: PairUi.Offering) {
    val code = ui.code
    if (code == null) {
        Text(
            stringResource(R.string.pair_code_locked),
            color = MaterialTheme.colorScheme.error,
            textAlign = TextAlign.Center,
        )
        if (ui.qr != null) Text(stringResource(R.string.pair_qr_still_works), textAlign = TextAlign.Center)
        return
    }
    Text(stringResource(R.string.pair_typed_code))
    Text(
        code,
        style = MaterialTheme.typography.headlineLarge,
        fontFamily = FontFamily.Monospace,
        letterSpacing = 4.sp,
        textAlign = TextAlign.Center,
    )
}

/** Black on white in every theme, as wide as fits on the screen either way up. */
@Composable
private fun QrCode(text: String) {
    val matrix = remember(text) { QrMatrix.of(text) }
    val description = stringResource(R.string.pair_qr_description)
    Canvas(
        Modifier
            .widthIn(max = LocalConfiguration.current.screenHeightDp.dp)
            .fillMaxWidth()
            .aspectRatio(1f)
            .semantics { contentDescription = description },
    ) {
        val module = modulePixels(size.width, matrix.size)
        val side = module * matrix.size
        val left = ((size.width - side) / 2).toInt()
        drawRect(Color.White)
        for (y in 0 until matrix.size) {
            for (x in 0 until matrix.size) {
                if (!matrix.isDark(x, y)) continue
                drawRect(
                    Color.Black,
                    Offset((left + x * module).toFloat(), (left + y * module).toFloat()),
                    Size(module.toFloat(), module.toFloat()),
                )
            }
        }
    }
}

@Composable
private fun Paired(ui: PairUi.Paired, onForget: () -> Unit) {
    var confirming by rememberSaveable { mutableStateOf(false) }
    Text(stringResource(R.string.pair_paired_with, ui.name), style = MaterialTheme.typography.titleLarge)
    Text(stringResource(if (ui.connected) R.string.pair_connected else R.string.pair_not_connected))
    OutlinedButton(onClick = { confirming = true }) { Text(stringResource(R.string.pair_forget)) }
    if (confirming) {
        AlertDialog(
            onDismissRequest = { confirming = false },
            title = { Text(stringResource(R.string.pair_forget_title, ui.name)) },
            text = { Text(stringResource(R.string.pair_forget_text)) },
            confirmButton = {
                TextButton(onClick = {
                    confirming = false
                    onForget()
                }) { Text(stringResource(R.string.pair_forget_confirm)) }
            },
            dismissButton = {
                TextButton(onClick = { confirming = false }) { Text(stringResource(R.string.pair_keep)) }
            },
        )
    }
}
