package com.areimel.quest3hud.link.store

class MemoryDocStore : DocStore {
    override fun <T> transaction(block: () -> T): T = TODO("android-5")
    override fun read(id: String): DocRow? = TODO("android-5")
    override fun readAll(): List<DocRow> = TODO("android-5")
    override fun write(row: DocRow): Unit = TODO("android-5")
    override fun delete(ids: Collection<String>): Unit = TODO("android-5")
}
