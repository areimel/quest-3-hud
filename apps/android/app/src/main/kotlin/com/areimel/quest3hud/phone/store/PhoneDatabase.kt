package com.areimel.quest3hud.phone.store

import android.content.ContentValues
import android.content.Context
import android.database.Cursor
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper
import com.areimel.quest3hud.link.store.DocRow
import com.areimel.quest3hud.link.store.DocStore
import com.areimel.quest3hud.link.store.Revision
import java.io.File

private const val FILE_NAME = "phone.db"
private const val VERSION = 1

/** Documents and the phone's own settings, in a directory that is never backed up. */
class PhoneDatabase(context: Context) :
    SQLiteOpenHelper(context, File(context.noBackupFilesDir, FILE_NAME).absolutePath, null, VERSION) {

    val documents: DocStore = TransactionalDocStore(Rows())
    val meta: Meta = MetaTable()

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL("CREATE TABLE documents (id TEXT PRIMARY KEY, t INTEGER NOT NULL, d TEXT NOT NULL, body TEXT)")
        db.execSQL("CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) = Unit

    private inner class Rows : RowTable {
        override fun begin() = writableDatabase.beginTransaction()

        override fun end(success: Boolean) {
            val db = writableDatabase
            try {
                if (success) db.setTransactionSuccessful()
            } finally {
                db.endTransaction()
            }
        }

        override fun read(id: String): DocRow? = query("id = ?", arrayOf(id)).firstOrNull()

        override fun readAll(): List<DocRow> = query(null, null)

        override fun write(row: DocRow) {
            val values = ContentValues().apply {
                put("id", row.id)
                put("t", row.rev.t)
                put("d", row.rev.d)
                put("body", row.body)
            }
            writableDatabase.insertWithOnConflict("documents", null, values, SQLiteDatabase.CONFLICT_REPLACE)
        }

        override fun delete(id: String) {
            writableDatabase.delete("documents", "id = ?", arrayOf(id))
        }

        private fun query(where: String?, args: Array<String>?): List<DocRow> =
            writableDatabase.query("documents", arrayOf("id", "t", "d", "body"), where, args, null, null, "rowid")
                .use { cursor -> cursor.rows { DocRow(getString(0), Revision(getLong(1), getString(2)), getString(3)) } }
    }

    private inner class MetaTable : Meta {
        override fun get(key: String): String? =
            writableDatabase.query("meta", arrayOf("value"), "key = ?", arrayOf(key), null, null, null)
                .use { cursor -> cursor.rows { getString(0) }.firstOrNull() }

        override fun put(values: Map<String, String?>) {
            val db = writableDatabase
            db.beginTransaction()
            try {
                for ((key, value) in values) {
                    if (value == null) {
                        db.delete("meta", "key = ?", arrayOf(key))
                    } else {
                        val row = ContentValues().apply {
                            put("key", key)
                            put("value", value)
                        }
                        db.insertWithOnConflict("meta", null, row, SQLiteDatabase.CONFLICT_REPLACE)
                    }
                }
                db.setTransactionSuccessful()
            } finally {
                db.endTransaction()
            }
        }
    }
}

private fun <T> Cursor.rows(read: Cursor.() -> T): List<T> {
    val rows = ArrayList<T>(count)
    while (moveToNext()) rows.add(read())
    return rows
}
