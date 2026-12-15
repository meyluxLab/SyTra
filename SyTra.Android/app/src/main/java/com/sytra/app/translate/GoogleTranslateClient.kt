package com.sytra.app.translate

import androidx.core.text.HtmlCompat
import com.sytra.app.model.DictionaryEntry
import com.sytra.app.model.TranslationResult
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

object GoogleTranslateClient {

    private const val MAX_CACHE = 40
    private val cacheLock = Any()
    private val cache = object : LinkedHashMap<String, TranslationResult>(MAX_CACHE, 0.75f, true) {
        override fun removeEldestEntry(eldest: MutableMap.MutableEntry<String, TranslationResult>?): Boolean {
            return size > MAX_CACHE
        }
    }

    private val mobileRegex = Regex("""class="result-container">(.*?)</div>""", setOf(RegexOption.DOT_MATCHES_ALL, RegexOption.IGNORE_CASE))
    @Volatile private var gtxCooldownUntil = 0L
    @Volatile private var mobileCooldownUntil = 0L

    suspend fun translate(
        text: String,
        sourceLang: String = "auto",
        targetLang: String = "fa"
    ): TranslationResult = withContext(Dispatchers.IO) {
        val cleanText = text.trim()
        if (cleanText.isEmpty()) {
            return@withContext TranslationResult(
                isSuccess = false,
                errorMessage = "Text is empty."
            )
        }

        val cacheKey = "$sourceLang|$targetLang|$cleanText"
        synchronized(cacheLock) {
            cache[cacheKey]?.let { cached ->
                return@withContext cached.copy(fromCache = true)
            }
        }

        try {
            val result = if (cleanText.length > 1600) {
                translateLongText(cleanText, sourceLang, targetLang)
            } else {
                translateChunkWithFallback(cleanText, sourceLang, targetLang)
            }

            if (result.isSuccess) {
                synchronized(cacheLock) {
                    cache[cacheKey] = result
                }
            }
            result
        } catch (e: Exception) {
            TranslationResult(
                isSuccess = false,
                originalText = cleanText,
                errorMessage = "Network error: ${e.localizedMessage ?: "Check internet connection"}"
            )
        }
    }

    private fun translateLongText(
        text: String,
        sourceLang: String,
        targetLang: String
    ): TranslationResult {
        val chunks = text.chunked(1500)
        val combined = StringBuilder()
        var detected = sourceLang

        for (chunk in chunks) {
            val part = translateChunkWithFallback(chunk, sourceLang, targetLang)
            if (!part.isSuccess) return part
            if (combined.isNotEmpty()) combined.append('\n')
            combined.append(part.translatedText)
            detected = part.detectedSourceLanguage
        }

        return TranslationResult(
            isSuccess = true,
            originalText = text,
            translatedText = combined.toString(),
            detectedSourceLanguage = detected
        )
    }

    private fun translateChunkWithFallback(
        text: String,
        sourceLang: String,
        targetLang: String
    ): TranslationResult {
        val now = System.currentTimeMillis()
        var lastError = "Translation service unavailable."

        if (now >= gtxCooldownUntil) {
            val (res, rateLimited, err) = tryGoogleGtx(text, sourceLang, targetLang)
            if (res != null) return res
            if (rateLimited) gtxCooldownUntil = now + 60_000L
            if (!err.isNullOrBlank()) lastError = err
        }

        if (now >= mobileCooldownUntil) {
            val (res, rateLimited, err) = tryGoogleMobile(text, sourceLang, targetLang)
            if (res != null) return res
            if (rateLimited) mobileCooldownUntil = now + 60_000L
            if (!err.isNullOrBlank()) lastError = err
        }

        tryMyMemory(text, sourceLang, targetLang)?.let { return it }

        return TranslationResult(
            isSuccess = false,
            originalText = text,
            errorMessage = lastError
        )
    }

    private fun tryGoogleGtx(
        text: String,
        sourceLang: String,
        targetLang: String
    ): Triple<TranslationResult?, Boolean, String?> {
        val urlStr = "https://translate.googleapis.com/translate_a/single?client=gtx" +
                "&sl=${URLEncoder.encode(sourceLang, "UTF-8")}" +
                "&tl=${URLEncoder.encode(targetLang, "UTF-8")}" +
                "&dt=t&dt=bd&q=${URLEncoder.encode(text, "UTF-8")}"

        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = "GET"
            connectTimeout = 10000
            readTimeout = 10000
            setRequestProperty("User-Agent", "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36")
        }

        return try {
            val code = conn.responseCode
            if (code == 429) return Triple(null, true, "Rate limited (429)")
            if (code !in 200..299) return Triple(null, false, "HTTP $code")

            val json = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            val parsed = parseResponse(json, text, sourceLang)
            if (parsed.isSuccess) Triple(parsed, false, null) else Triple(null, false, parsed.errorMessage)
        } finally {
            conn.disconnect()
        }
    }

    private fun tryGoogleMobile(
        text: String,
        sourceLang: String,
        targetLang: String
    ): Triple<TranslationResult?, Boolean, String?> {
        val urlStr = "https://translate.google.com/m?hl=${URLEncoder.encode(targetLang, "UTF-8")}" +
                "&sl=${URLEncoder.encode(sourceLang, "UTF-8")}" +
                "&tl=${URLEncoder.encode(targetLang, "UTF-8")}" +
                "&q=${URLEncoder.encode(text, "UTF-8")}"

        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            requestMethod = "GET"
            connectTimeout = 10000
            readTimeout = 10000
            setRequestProperty("User-Agent", "Mozilla/5.0 (Linux; Android 12; Mobile) AppleWebKit/537.36")
        }

        return try {
            val code = conn.responseCode
            if (code == 429) return Triple(null, true, "Rate limited (429)")
            if (code !in 200..299) return Triple(null, false, "HTTP $code")

            val html = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            val match = mobileRegex.find(html) ?: return Triple(null, false, "Could not parse mobile response")
            val decoded = HtmlCompat.fromHtml(match.groupValues[1], HtmlCompat.FROM_HTML_MODE_LEGACY).toString().trim()
            if (decoded.isEmpty()) return Triple(null, false, "Empty translation")

            Triple(
                TranslationResult(
                    isSuccess = true,
                    originalText = text,
                    translatedText = decoded,
                    detectedSourceLanguage = if (sourceLang == "auto") "en" else sourceLang
                ),
                false,
                null
            )
        } finally {
            conn.disconnect()
        }
    }

    private fun tryMyMemory(
        text: String,
        sourceLang: String,
        targetLang: String
    ): TranslationResult? {
        return try {
            val src = if (sourceLang.equals("auto", ignoreCase = true)) "en" else sourceLang
            val shortText = if (text.length > 490) text.substring(0, 490) else text
            val urlStr = "https://api.mymemory.translated.net/get?q=${URLEncoder.encode(shortText, "UTF-8")}&langpair=${URLEncoder.encode("$src|$targetLang", "UTF-8")}"

            val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
                requestMethod = "GET"
                connectTimeout = 8000
                readTimeout = 8000
            }
            try {
                if (conn.responseCode !in 200..299) return null
                val json = conn.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
                val root = JSONObject(json)
                val translated = root.optJSONObject("responseData")?.optString("translatedText", "")?.trim()
                if (!translated.isNullOrEmpty() && translated != "null") {
                    TranslationResult(
                        isSuccess = true,
                        originalText = text,
                        translatedText = HtmlCompat.fromHtml(translated, HtmlCompat.FROM_HTML_MODE_LEGACY).toString().trim(),
                        detectedSourceLanguage = src
                    )
                } else null
            } finally {
                conn.disconnect()
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun parseResponse(
        json: String,
        originalText: String,
        fallbackSourceLang: String
    ): TranslationResult {
        val root = JSONArray(json)
        if (root.length() == 0) {
            return TranslationResult(
                isSuccess = false,
                originalText = originalText,
                errorMessage = "Invalid translation response."
            )
        }

        val translatedBuilder = StringBuilder()
        val segments = root.optJSONArray(0)
        if (segments != null) {
            for (i in 0 until segments.length()) {
                val seg = segments.optJSONArray(i) ?: continue
                val part = seg.optString(0, "")
                if (part != "null") translatedBuilder.append(part)
            }
        }

        val dictEntries = mutableListOf<DictionaryEntry>()
        val dictArray = root.optJSONArray(1)
        if (dictArray != null) {
            for (i in 0 until dictArray.length()) {
                val entry = dictArray.optJSONArray(i) ?: continue
                val posRaw = entry.optString(0, "")
                val wordsArray = entry.optJSONArray(1) ?: continue
                val meanings = mutableListOf<String>()
                for (j in 0 until minOf(wordsArray.length(), 6)) {
                    val w = wordsArray.optString(j, "").trim()
                    if (w.isNotEmpty() && w != "null") meanings.add(w)
                }
                if (meanings.isNotEmpty()) {
                    dictEntries.add(DictionaryEntry(translatePos(posRaw), meanings))
                }
            }
        }

        val detected = root.optString(2, fallbackSourceLang).ifBlank { fallbackSourceLang }

        return TranslationResult(
            isSuccess = true,
            originalText = originalText,
            translatedText = translatedBuilder.toString().trim(),
            detectedSourceLanguage = detected,
            dictionaryEntries = dictEntries
        )
    }

    private fun translatePos(pos: String): String = when (pos.lowercase()) {
        "noun" -> "اسم"
        "verb" -> "فعل"
        "adjective" -> "صفت"
        "adverb" -> "قید"
        "pronoun" -> "ضمیر"
        "preposition" -> "حرف اضافه"
        "conjunction" -> "حرف ربط"
        "interjection" -> "حرف ندا"
        "abbreviation" -> "مخفف"
        else -> pos.ifBlank { "معنی" }
    }
}