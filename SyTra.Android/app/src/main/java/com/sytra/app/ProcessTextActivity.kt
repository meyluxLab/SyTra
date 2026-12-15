package com.sytra.app

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.Button
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.lifecycleScope
import com.sytra.app.data.AppStorage
import com.sytra.app.translate.GoogleTranslateClient
import kotlinx.coroutines.launch

class ProcessTextActivity : AppCompatActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_process_text)
        setFinishOnTouchOutside(true)

        val langBadge = findViewById<TextView>(R.id.dialogLangBadge)
        val outputText = findViewById<TextView>(R.id.dialogOutputText)
        val dictText = findViewById<TextView>(R.id.dialogDictText)
        val copyBtn = findViewById<Button>(R.id.dialogCopyBtn)
        val closeBtn = findViewById<Button>(R.id.dialogCloseBtn)

        closeBtn.setOnClickListener { finish() }

        copyBtn.setOnClickListener {
            val txt = outputText.text.toString()
            if (txt.isNotBlank()) {
                val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                cm.setPrimaryClip(ClipData.newPlainText("SyTra", txt))
                Toast.makeText(this, "Copied!", Toast.LENGTH_SHORT).show()
            }
        }

        val incomingText = extractIncomingText(intent)
        if (incomingText.isNullOrBlank()) {
            outputText.text = "No text received."
            return
        }

        val storage = AppStorage(this)
        lifecycleScope.launch {
            val result = GoogleTranslateClient.translate(
                incomingText,
                storage.settings.sourceLanguage,
                storage.settings.targetLanguage
            )

            if (!result.isSuccess) {
                langBadge.text = "ERROR"
                outputText.text = result.errorMessage ?: "Translation failed."
                return@launch
            }

            langBadge.text = "${result.detectedSourceLanguage.uppercase()} → ${storage.settings.targetLanguage.uppercase()}"
            outputText.text = result.translatedText

            if (result.dictionaryEntries.isNotEmpty()) {
                dictText.text = result.dictionaryEntries.joinToString("\n") {
                    "${it.partOfSpeech}: ${it.meanings.joinToString("، ")}"
                }
                dictText.visibility = View.VISIBLE
            }

            storage.addHistory(
                incomingText,
                result.translatedText,
                result.detectedSourceLanguage,
                storage.settings.targetLanguage
            )
        }
    }

    private fun extractIncomingText(intent: Intent?): String? {
        if (intent == null) return null
        val fromProcess = intent.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT)?.toString()
        if (!fromProcess.isNullOrBlank()) return fromProcess.trim()

        val fromShare = intent.getStringExtra(Intent.EXTRA_TEXT)
        if (!fromShare.isNullOrBlank()) return fromShare.trim()

        return null
    }
}