package com.areimel.quest3hud.phone.ui.pair

import com.google.zxing.BarcodeFormat
import com.google.zxing.EncodeHintType
import com.google.zxing.qrcode.QRCodeWriter
import com.google.zxing.qrcode.decoder.ErrorCorrectionLevel

internal const val QUIET_ZONE_MODULES = 4

/** A square of modules, quiet zone included. */
class QrMatrix(val size: Int, private val dark: BooleanArray) {
    fun isDark(x: Int, y: Int): Boolean = dark[y * size + x]

    companion object {
        fun of(text: String): QrMatrix {
            val hints = mapOf(
                EncodeHintType.ERROR_CORRECTION to ErrorCorrectionLevel.M,
                EncodeHintType.MARGIN to QUIET_ZONE_MODULES,
            )
            // Asked for no size, the writer gives one cell a module.
            val bits = QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, 0, 0, hints)
            val size = bits.width
            return QrMatrix(size, BooleanArray(size * size) { bits.get(it % size, it / size) })
        }
    }
}

/** Whole pixels per module that fit `widthPx`, so that no module edge is blurred. */
fun modulePixels(widthPx: Float, modules: Int): Int = (widthPx / modules).toInt()
