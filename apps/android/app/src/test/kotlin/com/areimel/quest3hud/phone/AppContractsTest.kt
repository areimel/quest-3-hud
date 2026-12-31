package com.areimel.quest3hud.phone

import com.areimel.quest3hud.link.contract.Contract
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test

/** The unit test classpath of `:app` resolves and sees `:link`. */
class AppContractsTest {
    @Test
    fun seesTheLinkModule() = runTest {
        assertEquals(47800, Contract.DEFAULT_PORT)
        assertEquals(emptyList<String>(), NetworkState(NetworkKind.NONE, emptyList()).addresses)
    }
}
