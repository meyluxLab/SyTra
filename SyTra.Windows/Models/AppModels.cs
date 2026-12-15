using System;
using System.Collections.Generic;

namespace SyTra.Windows.Models
{
    public sealed class DictionaryEntry
    {
        public string PartOfSpeech { get; set; } = string.Empty;
        public List<string> Meanings { get; set; } = new List<string>();
    }

    public sealed class TranslationResult
    {
        public bool IsSuccess { get; set; }
        public string OriginalText { get; set; } = string.Empty;
        public string TranslatedText { get; set; } = string.Empty;
        public string DetectedSourceLanguage { get; set; } = string.Empty;
        public List<DictionaryEntry> DictionaryEntries { get; set; } = new List<DictionaryEntry>();
        public string? ErrorMessage { get; set; }
        public bool FromCache { get; set; }
    }

    public sealed class TranslationHistoryItem
    {
        public string SourceText { get; set; } = string.Empty;
        public string TranslatedText { get; set; } = string.Empty;
        public string SourceLanguage { get; set; } = "en";
        public string TargetLanguage { get; set; } = "fa";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    public sealed class AppSettings
    {
        public string SourceLanguage { get; set; } = "auto";
        public string TargetLanguage { get; set; } = "fa";
        public string SnipHotkey { get; set; } = "Alt+Q";
        public string SelectionHotkey { get; set; } = "Alt+W";
        public bool SaveHistory { get; set; } = true;
        public string Theme { get; set; } = "Emerald Night";
        public bool ExplorerContextMenuEnabled { get; set; } = false;
    }

    public sealed class AppData
    {
        public AppSettings Settings { get; set; } = new AppSettings();
        public List<TranslationHistoryItem> History { get; set; } = new List<TranslationHistoryItem>();
    }
}