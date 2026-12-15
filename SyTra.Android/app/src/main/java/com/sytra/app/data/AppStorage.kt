package com.sytra.app.data

import android.content.Context
import com.sytra.app.model.AppSettings
import com.sytra.app.model.TranslationHistoryItem
import org.json.JSONArray
import org.json.JSONObject
import java.io.File

class AppStorage(context: Context) {

    private val file = File(context.filesDir, "sytra_data.json")
    private val maxHistory = 50

    var settings: AppSettings = AppSettings()
        private set

    val history = mutableListOf<TranslationHistoryItem>()

    init {
        load()
    }

    @Synchronized
    private fun load() {
        try {
            if (!file.exists()) return
            val root = JSONObject(file.readText(Charsets.UTF_8))

            root.optJSONObject("settings")?.let { s ->
                settings = AppSettings(
                    sourceLanguage = s.optString("sourceLanguage", "auto"),
                    targetLanguage = s.optString("targetLanguage", "fa"),
                    saveHistory = s.optBoolean("saveHistory", true),
                    theme = s.optString("theme", "Emerald Night"),
                    bubbleOpacity = s.optInt("bubbleOpacity", 45).coerceIn(20, 100)
                )
            }

            history.clear()
            val arr = root.optJSONArray("history") ?: return
            for (i in 0 until arr.length()) {
                val obj = arr.optJSONObject(i) ?: continue
                history.add(
                    TranslationHistoryItem(
                        sourceText = obj.optString("sourceText", ""),
                        translatedText = obj.optString("translatedText", ""),
                        sourceLanguage = obj.optString("sourceLanguage", "en"),
                        targetLanguage = obj.optString("targetLanguage", "fa"),
                        createdAt = obj.optLong("createdAt", System.currentTimeMillis())
                    )
                )
            }
        } catch (_: Exception) {
        }
    }

    @Synchronized
    fun save() {
        try {
            val root = JSONObject()
            val s = JSONObject().apply {
                put("sourceLanguage", settings.sourceLanguage)
                put("targetLanguage", settings.targetLanguage)
                put("saveHistory", settings.saveHistory)
                put("theme", settings.theme)
                put("bubbleOpacity", settings.bubbleOpacity)
            }
            root.put("settings", s)

            val arr = JSONArray()
            for (item in history) {
                arr.put(JSONObject().apply {
                    put("sourceText", item.sourceText)
                    put("translatedText", item.translatedText)
                    put("sourceLanguage", item.sourceLanguage)
                    put("targetLanguage", item.targetLanguage)
                    put("createdAt", item.createdAt)
                })
            }
            root.put("history", arr)

            file.writeText(root.toString(), Charsets.UTF_8)
        } catch (_: Exception) {
        }
    }

    @Synchronized
    fun addHistory(source: String, translated: String, srcLang: String, tgtLang: String) {
        if (!settings.saveHistory) return
        val cleanSrc = source.trim()
        val cleanTgt = translated.trim()
        if (cleanSrc.isEmpty() || cleanTgt.isEmpty()) return

        if (history.isNotEmpty() && history[0].sourceText == cleanSrc) return

        history.add(
            0,
            TranslationHistoryItem(cleanSrc, cleanTgt, srcLang, tgtLang)
        )
        while (history.size > maxHistory) {
            history.removeAt(history.lastIndex)
        }
        save()
    }

    @Synchronized
    fun clearHistory() {
        history.clear()
        save()
    }
}