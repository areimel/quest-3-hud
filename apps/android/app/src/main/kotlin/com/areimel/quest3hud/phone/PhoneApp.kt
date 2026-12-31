package com.areimel.quest3hud.phone

import android.app.Application

class PhoneApp : Application() {
    val graph: AppGraph by lazy { createAppGraph(this) }
}

/** Builds the one graph of the process. */
fun createAppGraph(app: Application): AppGraph = TODO("android-9")
