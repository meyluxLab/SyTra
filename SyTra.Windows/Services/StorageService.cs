using System;
using System.IO;
using System.Text.Json;
using SyTra.Windows.Models;

namespace SyTra.Windows.Services
{
    public sealed class StorageService
    {
        private const int MaxHistoryCount = 50;
        private readonly object _fileLock = new object();
        private readonly string _dataFilePath;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public AppData Data { get; private set; }

        public StorageService()
        {
            string appFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SyTra");

            Directory.CreateDirectory(appFolder);
            _dataFilePath = Path.Combine(appFolder, "data.json");
            Data = Load();
        }

        private AppData Load()
        {
            lock (_fileLock)
            {
                try
                {
                    if (!File.Exists(_dataFilePath))
                    {
                        return new AppData();
                    }

                    string json = File.ReadAllText(_dataFilePath);
                    return JsonSerializer.Deserialize<AppData>(json, JsonOptions) ?? new AppData();
                }
                catch
                {
                    return new AppData();
                }
            }
        }

        public void Save()
        {
            lock (_fileLock)
            {
                try
                {
                    string json = JsonSerializer.Serialize(Data, JsonOptions);
                    File.WriteAllText(_dataFilePath, json);
                }
                catch
                {
                    // در نسخه شخصی از کرش کردن برنامه جلوگیری می‌کنیم
                }
            }
        }

        public void AddHistoryItem(string sourceText, string translatedText, string sourceLang, string targetLang)
        {
            if (!Data.Settings.SaveHistory) return;
            if (string.IsNullOrWhiteSpace(sourceText) || string.IsNullOrWhiteSpace(translatedText)) return;

            lock (_fileLock)
            {
                // جلوگیری از ثبت تکراری پیاپی
                if (Data.History.Count > 0 &&
                    string.Equals(Data.History[0].SourceText, sourceText.Trim(), StringComparison.Ordinal))
                {
                    return;
                }

                Data.History.Insert(0, new TranslationHistoryItem
                {
                    SourceText = sourceText.Trim(),
                    TranslatedText = translatedText.Trim(),
                    SourceLanguage = sourceLang,
                    TargetLanguage = targetLang,
                    CreatedAt = DateTime.Now
                });

                if (Data.History.Count > MaxHistoryCount)
                {
                    Data.History.RemoveRange(MaxHistoryCount, Data.History.Count - MaxHistoryCount);
                }

                Save();
            }
        }

        public void ClearHistory()
        {
            lock (_fileLock)
            {
                Data.History.Clear();
                Save();
            }
        }
    }
}