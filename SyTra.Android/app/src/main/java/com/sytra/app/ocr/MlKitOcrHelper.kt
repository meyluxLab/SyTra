package com.sytra.app.ocr

import android.graphics.Bitmap
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.Text
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException

object MlKitOcrHelper {

    private val recognizer by lazy {
        TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS)
    }

    suspend fun recognizeBitmap(bitmap: Bitmap): String {
        val visionText = suspendCancellableCoroutine<Text> { cont ->
            val image = InputImage.fromBitmap(bitmap, 0)
            recognizer.process(image)
                .addOnSuccessListener { result ->
                    if (cont.isActive) cont.resume(result)
                }
                .addOnFailureListener { ex ->
                    if (cont.isActive) cont.resumeWithException(ex)
                }
        }

        return reconstructParagraphs(visionText)
    }

    private fun reconstructParagraphs(visionText: Text): String {
        if (visionText.textBlocks.isEmpty()) return ""

        val blocksOut = StringBuilder()
        for (block in visionText.textBlocks) {
            val lines = block.lines
            if (lines.isEmpty()) continue

            val blockSb = StringBuilder()
            for (i in lines.indices) {
                val current = lines[i].text.trim()
                if (current.isEmpty()) continue

                if (blockSb.isEmpty()) {
                    blockSb.append(current)
                    continue
                }

                val prev = lines[i - 1].text.trim()
                if (shouldJoinLines(prev, current)) {
                    if (prev.endsWith("-") && prev.length > 1 && prev[prev.length - 2].isLetter() && current[0].isLetter()) {
                        blockSb.deleteCharAt(blockSb.length - 1)
                        blockSb.append(current)
                    } else {
                        blockSb.append(' ').append(current)
                    }
                } else {
                    blockSb.append('\n').append(current)
                }
            }

            if (blockSb.isNotEmpty()) {
                if (blocksOut.isNotEmpty()) blocksOut.append('\n')
                blocksOut.append(blockSb)
            }
        }

        return blocksOut.toString().trim()
    }

    private fun shouldJoinLines(prev: String, current: String): Boolean {
        if (prev.isEmpty() || current.isEmpty()) return false
        val lastChar = prev.last()
        if (lastChar == '.' || lastChar == '!' || lastChar == '?' || lastChar == ':' || lastChar == ';') {
            return false
        }
        if (current[0].isLowerCase() || lastChar == ',' || lastChar == '-') {
            return true
        }
        return prev.split(' ').count { it.isNotBlank() } >= 4
    }
}