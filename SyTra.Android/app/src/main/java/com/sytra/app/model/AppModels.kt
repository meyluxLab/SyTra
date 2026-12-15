package com.sytra.app.model

data class DictionaryEntry(
    val partOfSpeech: String,
    val meanings: List<String>
)

data class TranslationResult(
    val isSuccess: Boolean,
    val originalText: String = "",
    val translatedText: String = "",
    val detectedSourceLanguage: String = "",
    val dictionaryEntries: List<DictionaryEntry> = emptyList(),
    val errorMessage: String? = null,
    val fromCache: Boolean = false
)

data class TranslationHistoryItem(
    val sourceText: String,
    val translatedText: String,
    val sourceLanguage: String,
    val targetLanguage: String,
    val createdAt: Long = System.currentTimeMillis()
)

data class AppSettings(
    var sourceLanguage: String = "auto",
    var targetLanguage: String = "fa",
    var saveHistory: Boolean = true,
    var theme: String = "Emerald Night",
    var bubbleOpacity: Int = 45
)