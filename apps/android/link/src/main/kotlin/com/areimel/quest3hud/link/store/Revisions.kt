package com.areimel.quest3hud.link.store

/** When (link time, ms) and by which device a document last changed. */
data class Revision(val t: Long, val d: String)

data class ManifestEntry(val rev: Revision, val deleted: Boolean)
