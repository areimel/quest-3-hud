package com.areimel.quest3hud.link.store

class MemoryDocStoreTest : DocStoreContract() {
    override fun newStore(): DocStore = MemoryDocStore()
}
