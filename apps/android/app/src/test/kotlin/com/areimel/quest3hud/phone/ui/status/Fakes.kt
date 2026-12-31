package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.NetworkState
import com.areimel.quest3hud.phone.SensorController
import com.areimel.quest3hud.phone.Sharing
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.flow.MutableStateFlow

fun linkStatus(
    headsetName: String? = null,
    connected: Boolean = false,
    synced: Boolean = false,
    lastSyncMs: Long? = null,
    problem: String? = null,
) = LinkStatus(true, 47800, problem, headsetName, connected, synced, lastSyncMs, emptyList(), false)

class FakeSharing : Sharing {
    val calls = mutableListOf<String>()
    var pairingFails = false
    var forgetFails = false
    val aligned = CompletableDeferred<Boolean>()
    override val on = MutableStateFlow(false)
    override val link = MutableStateFlow(linkStatus())
    override val offer = MutableStateFlow<PairingOffer?>(null)
    override val network = MutableStateFlow(NetworkState(NetworkKind.NONE, emptyList()))
    override fun start() { calls += "start" }
    override fun stop() { calls += "stop" }
    override suspend fun startPairing() {
        calls += "pair"
        check(!pairingFails)
    }
    override fun cancelPairing() { calls += "cancel" }
    override suspend fun forget() {
        calls += "forget"
        check(!forgetFails)
    }
    override suspend fun align(): Boolean {
        calls += "align"
        return aligned.await()
    }
    override fun permissionsChanged() { calls += "permissions" }
}

class FakeSensors : SensorController {
    var permissionCalls = 0
    override val enabled = MutableStateFlow(emptySet<SensorGroup>())
    override val readings = MutableStateFlow(SensorSnapshot())
    override val wanted = MutableStateFlow(emptySet<SensorGroup>())
    override fun setEnabled(group: SensorGroup, on: Boolean) {
        enabled.value = if (on) enabled.value + group else enabled.value - group
    }
    override fun want(groups: Set<SensorGroup>, live: Boolean) = Unit
    override fun snapshot() = readings.value
    override fun sharingStarted() = Unit
    override fun sharingStopped() = Unit
    override fun permissionsChanged() { permissionCalls++ }
}
