package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.link.docs.DocumentCodec
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import java.util.concurrent.TimeUnit

/** The command-line server as the cross-language test drives it: a real process. */
class MainTest {
    @get:Rule
    val folder = TemporaryFolder()
    private val started = mutableListOf<Process>()

    @After
    fun kill() = started.forEach { it.destroyForcibly() }

    private inner class Server {
        val process: Process = ProcessBuilder(
            File(System.getProperty("java.home"), "bin/java").path, "-cp", System.getProperty("java.class.path"),
            "com.areimel.quest3hud.link.server.MainKt",
            "--port", "0", "--code", CODE, "--data-dir", folder.root.path,
        ).redirectError(ProcessBuilder.Redirect.DISCARD).start().also(started::add)
        private val output = process.inputStream.bufferedReader()
        val port = output.readLine().removePrefix("READY ").toInt()

        fun ask(command: String): String {
            process.outputStream.write("$command\n".toByteArray())
            process.outputStream.flush()
            return output.readLine()
        }

        fun rest(): String = output.readText()

        fun exits(): Boolean = process.waitFor(2, TimeUnit.SECONDS)
    }

    @Test(timeout = 30_000)
    fun answersCommandsAndQuits() {
        val server = Server()
        val body = DocumentCodec.write(Defaults.prefs().copy(curveRadius = 0.6))
        val ok = server.ask("put prefs $body")
        assertTrue(ok, ok.matches(Regex("OK prefs [0-9]+ ph_[0-9a-f]{16}")))
        val doc = server.ask("get prefs")
        assertTrue(doc.startsWith("""DOC prefs {"rev":{"t":${ok.split(' ')[2]},"""))
        assertTrue(""""deleted":false,"body":{""" in doc)
        assertEquals("NONE notes/nothing", server.ask("get notes/nothing"))
        assertTrue(server.ask("put prefs {secret").startsWith("ERR prefs "))
        assertTrue("secret" !in server.ask("put prefs {\"secret\":1}"))
        assertEquals("OK align", server.ask("align"))
        server.process.outputStream.write("quit\n".toByteArray())
        server.process.outputStream.flush()
        assertTrue(server.exits())
        assertEquals(0, server.process.exitValue())
        assertEquals("", server.rest())
    }

    @Test(timeout = 30_000)
    fun keepsThePairingOverARestartAndStopsOnSigterm() = runBlocking {
        val headset = TestHeadset()
        val first = Server()
        assertTrue(headset.pairByCode(first.port).welcomed)
        first.process.destroy() // SIGTERM
        assertTrue(first.exits())
        val second = Server()
        assertTrue(headset.resume(second.port).welcomed)
        second.process.outputStream.close() // end of input
        assertTrue(second.exits())
    }
}
