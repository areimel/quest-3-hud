package com.areimel.quest3hud.phone

import android.app.Activity
import android.app.Application
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.provider.Settings
import android.util.Log
import com.areimel.quest3hud.link.actions.OpenMeteoPlaces
import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.server.LinkServer
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.SyncHistory
import com.areimel.quest3hud.link.sync.LinkClock
import com.areimel.quest3hud.phone.net.NetworkWatcher
import com.areimel.quest3hud.phone.sensors.LocationSharing
import com.areimel.quest3hud.phone.sensors.createSensorController
import com.areimel.quest3hud.phone.service.SharingController
import com.areimel.quest3hud.phone.store.MetaPairingStore
import com.areimel.quest3hud.phone.store.MetaSyncHistory
import com.areimel.quest3hud.phone.store.PhoneDatabase
import com.areimel.quest3hud.phone.store.deviceId
import com.areimel.quest3hud.phone.store.offsetMs
import com.areimel.quest3hud.phone.store.sharingOn
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import java.util.concurrent.Callable
import java.util.concurrent.Executors

private const val TAG = "Quest3Hud"

class PhoneApp : Application() {
    val graph: AppGraph by lazy { createAppGraph(this) }
}

private class Graph(
    override val documents: Documents,
    override val actions: PhoneActions,
    override val clock: LinkClock,
    override val sensors: SensorController,
    override val sharing: SharingController,
) : AppGraph

/** Takes only what `LinkLog` allows: ids, codes and counts. */
private object AndroidLog : LinkLog {
    override fun info(message: String) {
        Log.i(TAG, message)
    }

    override fun warn(message: String) {
        Log.w(TAG, message)
    }
}

/** The class name only: a message may hold data. */
private fun logFailure(name: String) {
    Log.w(TAG, "A task failed: $name")
}

/**
 * Builds the one graph of the process. Called on the main thread, which waits while the database is
 * read on another.
 */
fun createAppGraph(app: Application): AppGraph {
    val disk = Executors.newSingleThreadExecutor()
    val failures = CoroutineExceptionHandler { _, e -> logFailure(e.javaClass.simpleName) }
    val sensors = createSensorController(app)
    val watcher = NetworkWatcher(
        app, CoroutineScope(SupervisorJob() + Dispatchers.IO + failures), (sensors as LocationSharing)::setNetwork,
    )
    val name = phoneName(app)
    val version = app.packageManager.getPackageInfo(app.packageName, 0).versionName.orEmpty()

    val graph = disk.submit(
        Callable {
            val database = PhoneDatabase(app)
            val meta = database.meta
            val deviceId = meta.deviceId()
            // Saved on the disk thread: the clock is read inside database transactions, so writing
            // while it is locked could deadlock.
            val clock = LinkClock(System::currentTimeMillis, meta.offsetMs) { offset ->
                disk.guarded(::logFailure) { meta.offsetMs = offset }
            }
            // Saved on the disk thread too, for the same reason as the clock's offset.
            val saved = MetaSyncHistory(meta)
            val history = object : SyncHistory {
                override var everSynced: Boolean = saved.everSynced
                    set(value) {
                        field = value
                        disk.guarded(::logFailure) { saved.everSynced = value }
                    }
                override var unreadIds: Set<String> = saved.unreadIds
                    set(value) {
                        field = value
                        disk.guarded(::logFailure) { saved.unreadIds = value }
                    }
            }
            val documents = Documents(database.documents, deviceId, history, clock::now)
            documents.seed()
            // Loads the stored pairing here, so the first screen already sees the headset's name.
            val server = LinkServer(
                PhoneIdentity(deviceId, { name }, version), documents, MetaPairingStore(meta),
                sensors, clock, { watcher.refresh().addresses }, OfferBook(SystemClock::elapsedRealtime), AndroidLog,
            )
            val sharing = SharingController(
                app, CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate + failures), server, sensors,
                watcher, meta.sharingOn,
            ) { on -> disk.guarded(::logFailure) { meta.sharingOn = on } }
            Graph(documents, PhoneActions(documents, clock, OpenMeteoPlaces()), clock, sensors, sharing)
        },
    ).get()

    app.registerActivityLifecycleCallbacks(OnResume { graph.sharing.resume() })
    return graph
}

/** The name the owner gave the phone, else its model. */
private fun phoneName(app: Application): String {
    val given = Settings.Global.getString(app.contentResolver, Settings.Global.DEVICE_NAME)
    return Text.flat(given.orEmpty(), Contract.DEVICE_NAME_MAX_LENGTH)
        .ifEmpty { Text.flat(Build.MODEL.orEmpty(), Contract.DEVICE_NAME_MAX_LENGTH) }
        .ifEmpty { "Phone" }
}

private class OnResume(private val action: () -> Unit) : Application.ActivityLifecycleCallbacks {
    override fun onActivityResumed(activity: Activity) = action()
    override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) = Unit
    override fun onActivityStarted(activity: Activity) = Unit
    override fun onActivityPaused(activity: Activity) = Unit
    override fun onActivityStopped(activity: Activity) = Unit
    override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) = Unit
    override fun onActivityDestroyed(activity: Activity) = Unit
}
