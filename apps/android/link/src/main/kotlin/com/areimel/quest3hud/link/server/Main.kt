// The phone's server on a PC, driven by the cross-language test.
// Standard output carries only `READY <port>` and one answer for each command line.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.LinkLog
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.ParsedDoc
import com.areimel.quest3hud.link.pair.OfferBook
import com.areimel.quest3hud.link.pair.PhoneIdentity
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject
import java.io.File
import java.io.FileDescriptor
import java.io.FileOutputStream
import java.io.PrintStream
import kotlin.system.exitProcess

private const val USAGE = "--port <0..65535> --code <CODE> --data-dir <dir>"
private const val STOP_MS = 1500L

private object StderrLog : LinkLog {
    override fun info(message: String) = System.err.println(message)
    override fun warn(message: String) = System.err.println("warning: $message")
}

fun main(args: Array<String>) {
    // UTF-8 whatever the locale says: the commands and answers carry document text.
    val out = PrintStream(FileOutputStream(FileDescriptor.out), true, "UTF-8")
    System.setOut(System.err) // nothing else may reach the protocol's stream
    val options = args.toList().chunked(2).filter { it.size == 2 }.associate { it[0] to it[1] }
    val port = options["--port"]?.toIntOrNull()?.takeIf { it in 0..65535 }
    val code = options["--code"]
    val directory = options["--data-dir"]
    if (port == null || code == null || directory == null) {
        System.err.println("Usage: $USAGE")
        exitProcess(2)
    }
    try {
        run(out, port, code, File(directory))
    } catch (e: Exception) {
        System.err.println("The test server failed: ${e.javaClass.simpleName}")
        exitProcess(1)
    }
    exitProcess(0)
}

private fun run(out: PrintStream, port: Int, code: String, directory: File) = runBlocking {
    fun answer(line: String) {
        out.println(line)
        out.flush()
    }
    val pairing = FilePairingStore(directory)
    val clock = LinkClock(System::currentTimeMillis)
    val documents = Documents(MemoryDocStore(), pairing.deviceId, clock::now).apply { seed() }
    val server = LinkServer(
        PhoneIdentity(pairing.deviceId, { "Test phone" }, "test"), documents, pairing,
        ScriptedSensors(clock::ownNow), clock, { listOf("127.0.0.1") },
        OfferBook(System::currentTimeMillis, fixedCode = code), StderrLog, listenHost = "127.0.0.1",
    )
    // Runs on SIGTERM and on the normal exit alike.
    Runtime.getRuntime().addShutdownHook(Thread { runBlocking { withTimeoutOrNull(STOP_MS) { server.stop() } } })
    server.start(port)
    check(server.status.value.listening) { "not listening" }
    server.startPairing()
    answer("READY ${server.status.value.port}")

    val input = System.`in`.bufferedReader(Charsets.UTF_8)
    while (true) {
        val line = input.readLine()?.trim() ?: break
        if (line == "quit") break
        if (line.isNotEmpty()) answer(command(line, documents, server))
    }
}

/** One command, one line of answer. Never quotes a body in an error. */
private suspend fun command(line: String, documents: Documents, server: LinkServer): String {
    val parts = line.split(' ', limit = 3)
    val id = parts.getOrNull(1).orEmpty()
    return try {
        when (parts[0]) {
            "put" -> put(documents, id, parts.getOrNull(2).orEmpty())
            "get" -> get(documents, id)
            "align" -> {
                if (!server.align()) System.err.println("align: no headset is connected")
                "OK align"
            }
            else -> "ERR - unknown command"
        }
    } catch (e: Refused) {
        "ERR $id ${e.message}"
    } catch (e: Exception) {
        "ERR $id ${e.javaClass.simpleName}"
    }
}

private fun put(documents: Documents, id: String, text: String): String {
    val json = parseJson(text) ?: return "ERR $id not JSON"
    return when (val parsed = DocumentCodec.parse(id, json)) {
        is ParsedDoc.Rejected -> "ERR $id ${parsed.code}"
        is ParsedDoc.Ok -> {
            documents.commit(listOf(DocChange.Put(id, parsed.body)))
            val rev = documents.row(id)?.rev ?: return "ERR $id not stored"
            "OK $id ${rev.t} ${rev.d}"
        }
    }
}

private fun get(documents: Documents, id: String): String {
    val row = documents.row(id) ?: return "NONE $id"
    val json = buildJsonObject {
        putJsonObject("rev") {
            put("t", row.rev.t)
            put("d", row.rev.d)
        }
        put("deleted", row.body == null)
        row.body?.let { put("body", parseJson(it) ?: JsonNull) }
    }
    return "DOC $id $json"
}
