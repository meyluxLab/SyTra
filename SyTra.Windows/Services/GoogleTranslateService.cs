using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SyTra.Windows.Models;

namespace SyTra.Windows.Services
{
    public sealed class GoogleTranslateService
    {
        private static readonly HttpClient HttpClient = CreateHttpClient();
        private static readonly Regex MobileResultRegex = new Regex(
            @"class=""result-container"">(.*?)</div>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private const int MaxCacheItems = 40;
        private readonly object _cacheLock = new object();
        private readonly Dictionary<string, TranslationResult> _cache = new Dictionary<string, TranslationResult>();
        private readonly Queue<string> _cacheOrder = new Queue<string>();

        private DateTime _gtxCooldownUntil = DateTime.MinValue;
        private DateTime _mobileCooldownUntil = DateTime.MinValue;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
            return client;
        }

        public async Task<TranslationResult> TranslateAsync(
            string text,
            string sourceLang = "auto",
            string targetLang = "fa",
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new TranslationResult
                {
                    IsSuccess = false,
                    ErrorMessage = "متنی برای ترجمه وارد نشده است."
                };
            }

            string cleanText = text.Trim();
            string cacheKey = $"{sourceLang}|{targetLang}|{cleanText}";

            lock (_cacheLock)
            {
                if (_cache.TryGetValue(cacheKey, out var cached))
                {
                    return new TranslationResult
                    {
                        IsSuccess = cached.IsSuccess,
                        OriginalText = cached.OriginalText,
                        TranslatedText = cached.TranslatedText,
                        DetectedSourceLanguage = cached.DetectedSourceLanguage,
                        DictionaryEntries = cached.DictionaryEntries,
                        FromCache = true
                    };
                }
            }

            try
            {
                TranslationResult result = cleanText.Length > 1800
                    ? await TranslateLongTextAsync(cleanText, sourceLang, targetLang, cancellationToken)
                    : await TranslateChunkWithFallbackAsync(cleanText, sourceLang, targetLang, cancellationToken);

                if (result.IsSuccess)
                {
                    AddToCache(cacheKey, result);
                }
                return result;
            }
            catch (TaskCanceledException)
            {
                return new TranslationResult
                {
                    IsSuccess = false,
                    OriginalText = cleanText,
                    ErrorMessage = "زمان اتصال به سرویس ترجمه به پایان رسید."
                };
            }
            catch (HttpRequestException)
            {
                return new TranslationResult
                {
                    IsSuccess = false,
                    OriginalText = cleanText,
                    ErrorMessage = "خطا در اتصال به اینترنت."
                };
            }
            catch (Exception ex)
            {
                return new TranslationResult
                {
                    IsSuccess = false,
                    OriginalText = cleanText,
                    ErrorMessage = $"خطای غیرمنتظره: {ex.Message}"
                };
            }
        }

        private async Task<TranslationResult> TranslateChunkWithFallbackAsync(
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken cancellationToken)
        {
            string lastError = "سرویس ترجمه در دسترس نیست.";

            // مسیر ۱: Google Translate اصلی (GTX)
            if (DateTime.UtcNow >= _gtxCooldownUntil)
            {
                var gtx = await TryGoogleGtxAsync(text, sourceLang, targetLang, cancellationToken);
                if (gtx.Result != null) return gtx.Result;
                if (gtx.IsRateLimited) _gtxCooldownUntil = DateTime.UtcNow.AddSeconds(60);
                if (!string.IsNullOrEmpty(gtx.Error)) lastError = gtx.Error;
            }

            // مسیر ۲: Google Translate نسخه وب موبایل (مسیر جداگانه بدون تداخل با ۴۲۹)
            if (DateTime.UtcNow >= _mobileCooldownUntil)
            {
                var mob = await TryGoogleMobileAsync(text, sourceLang, targetLang, cancellationToken);
                if (mob.Result != null) return mob.Result;
                if (mob.IsRateLimited) _mobileCooldownUntil = DateTime.UtcNow.AddSeconds(60);
                if (!string.IsNullOrEmpty(mob.Error)) lastError = mob.Error;
            }

            // مسیر ۳: سرویس پشتیبان رایگان MyMemory (در صورت بلاک بودن کامل IP روی گوگل)
            var fallback = await TryMyMemoryAsync(text, sourceLang, targetLang, cancellationToken);
            if (fallback != null) return fallback;

            return new TranslationResult
            {
                IsSuccess = false,
                OriginalText = text,
                ErrorMessage = lastError
            };
        }

        private async Task<(TranslationResult? Result, bool IsRateLimited, string? Error)> TryGoogleGtxAsync(
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken cancellationToken)
        {
            string url =
                $"https://translate.googleapis.com/translate_a/single?client=gtx" +
                $"&sl={Uri.EscapeDataString(sourceLang)}" +
                $"&tl={Uri.EscapeDataString(targetLang)}" +
                $"&dt=t&dt=bd&q={Uri.EscapeDataString(text)}";

            using var response = await HttpClient.GetAsync(url, cancellationToken);
            if ((int)response.StatusCode == 429)
                return (null, true, "محدودیت موقت سرور گوگل (429)");

            if (!response.IsSuccessStatusCode)
                return (null, false, $"کد خطای سرور: {(int)response.StatusCode}");

            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = ParseGoogleResponse(json, text, sourceLang);
            return parsed.IsSuccess ? (parsed, false, null) : (null, false, parsed.ErrorMessage);
        }

        private async Task<(TranslationResult? Result, bool IsRateLimited, string? Error)> TryGoogleMobileAsync(
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken cancellationToken)
        {
            string url =
                $"https://translate.google.com/m?hl={Uri.EscapeDataString(targetLang)}" +
                $"&sl={Uri.EscapeDataString(sourceLang)}" +
                $"&tl={Uri.EscapeDataString(targetLang)}" +
                $"&q={Uri.EscapeDataString(text)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.Clear();
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Linux; Android 12; Mobile) AppleWebKit/537.36");

            using var response = await HttpClient.SendAsync(request, cancellationToken);
            if ((int)response.StatusCode == 429)
                return (null, true, "محدودیت موقت سرور گوگل (429)");

            if (!response.IsSuccessStatusCode)
                return (null, false, $"کد خطای سرور: {(int)response.StatusCode}");

            string html = await response.Content.ReadAsStringAsync(cancellationToken);
            var match = MobileResultRegex.Match(html);
            if (!match.Success)
                return (null, false, "پاسخ گوگل قابل خواندن نبود.");

            string decoded = WebUtility.HtmlDecode(match.Groups[1].Value)
                .Replace("\r\n", "\n")
                .Replace("\n", Environment.NewLine)
                .Trim();

            if (string.IsNullOrWhiteSpace(decoded))
                return (null, false, "ترجمه خالی برگردانده شد.");

            return (new TranslationResult
            {
                IsSuccess = true,
                OriginalText = text,
                TranslatedText = decoded,
                DetectedSourceLanguage = sourceLang == "auto" ? "en" : sourceLang
            }, false, null);
        }

        private async Task<TranslationResult?> TryMyMemoryAsync(
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken cancellationToken)
        {
            try
            {
                string src = string.Equals(sourceLang, "auto", StringComparison.OrdinalIgnoreCase) ? "en" : sourceLang;
                string shortText = text.Length > 490 ? text.Substring(0, 490) : text;
                string url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(shortText)}&langpair={Uri.EscapeDataString(src)}|{Uri.EscapeDataString(targetLang)}";

                using var response = await HttpClient.GetAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode) return null;

                string json = await response.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("responseData", out var data) &&
                    data.TryGetProperty("translatedText", out var transProp))
                {
                    string? translated = transProp.GetString();
                    if (!string.IsNullOrWhiteSpace(translated))
                    {
                        return new TranslationResult
                        {
                            IsSuccess = true,
                            OriginalText = text,
                            TranslatedText = WebUtility.HtmlDecode(translated).Trim(),
                            DetectedSourceLanguage = src
                        };
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private async Task<TranslationResult> TranslateLongTextAsync(
            string text,
            string sourceLang,
            string targetLang,
            CancellationToken cancellationToken)
        {
            var chunks = SplitText(text, 1600);
            var combinedTranslation = new StringBuilder();
            string detectedLang = sourceLang;

            foreach (var chunk in chunks)
            {
                var part = await TranslateChunkWithFallbackAsync(chunk, sourceLang, targetLang, cancellationToken);
                if (!part.IsSuccess) return part;

                if (combinedTranslation.Length > 0)
                    combinedTranslation.Append(Environment.NewLine);

                combinedTranslation.Append(part.TranslatedText);
                detectedLang = part.DetectedSourceLanguage;
            }

            return new TranslationResult
            {
                IsSuccess = true,
                OriginalText = text,
                TranslatedText = combinedTranslation.ToString(),
                DetectedSourceLanguage = detectedLang
            };
        }

        private static TranslationResult ParseGoogleResponse(string json, string originalText, string fallbackSourceLang)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            {
                return new TranslationResult
                {
                    IsSuccess = false,
                    OriginalText = originalText,
                    ErrorMessage = "پاسخ دریافتی از سرویس ترجمه معتبر نبود."
                };
            }

            var translatedBuilder = new StringBuilder();
            if (root[0].ValueKind == JsonValueKind.Array)
            {
                foreach (var segment in root[0].EnumerateArray())
                {
                    if (segment.ValueKind == JsonValueKind.Array &&
                        segment.GetArrayLength() > 0 &&
                        segment[0].ValueKind == JsonValueKind.String)
                    {
                        translatedBuilder.Append(segment[0].GetString());
                    }
                }
            }

            var dictionaryEntries = new List<DictionaryEntry>();
            if (root.GetArrayLength() > 1 && root[1].ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in root[1].EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() < 2)
                        continue;

                    string posRaw = entry[0].ValueKind == JsonValueKind.String
                        ? entry[0].GetString() ?? string.Empty
                        : string.Empty;

                    var meanings = new List<string>();
                    if (entry[1].ValueKind == JsonValueKind.Array)
                    {
                        int count = 0;
                        foreach (var word in entry[1].EnumerateArray())
                        {
                            if (word.ValueKind == JsonValueKind.String)
                            {
                                string? val = word.GetString();
                                if (!string.IsNullOrWhiteSpace(val))
                                {
                                    meanings.Add(val);
                                    count++;
                                    if (count >= 6) break;
                                }
                            }
                        }
                    }

                    if (meanings.Count > 0)
                    {
                        dictionaryEntries.Add(new DictionaryEntry
                        {
                            PartOfSpeech = TranslatePartOfSpeech(posRaw),
                            Meanings = meanings
                        });
                    }
                }
            }

            string detectedLang = fallbackSourceLang;
            if (root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
            {
                detectedLang = root[2].GetString() ?? fallbackSourceLang;
            }

            string normalizedTranslation = translatedBuilder.ToString()
                .Replace("\r\n", "\n")
                .Replace("\n", Environment.NewLine)
                .Trim();

            return new TranslationResult
            {
                IsSuccess = true,
                OriginalText = originalText,
                TranslatedText = normalizedTranslation,
                DetectedSourceLanguage = detectedLang,
                DictionaryEntries = dictionaryEntries
            };
        }

        private void AddToCache(string key, TranslationResult result)
        {
            lock (_cacheLock)
            {
                if (_cache.ContainsKey(key)) return;

                if (_cache.Count >= MaxCacheItems)
                {
                    string oldestKey = _cacheOrder.Dequeue();
                    _cache.Remove(oldestKey);
                }

                _cache[key] = result;
                _cacheOrder.Enqueue(key);
            }
        }

        private static List<string> SplitText(string text, int maxChunkSize)
        {
            var chunks = new List<string>();
            var lines = text.Split('\n');
            var current = new StringBuilder();

            foreach (var line in lines)
            {
                if (current.Length + line.Length + 1 > maxChunkSize && current.Length > 0)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                }

                if (line.Length > maxChunkSize)
                {
                    for (int i = 0; i < line.Length; i += maxChunkSize)
                    {
                        int len = Math.Min(maxChunkSize, line.Length - i);
                        chunks.Add(line.Substring(i, len));
                    }
                }
                else
                {
                    if (current.Length > 0) current.Append('\n');
                    current.Append(line);
                }
            }

            if (current.Length > 0)
                chunks.Add(current.ToString());

            return chunks;
        }

        private static string TranslatePartOfSpeech(string pos)
        {
            return pos.ToLowerInvariant() switch
            {
                "noun" => "اسم",
                "verb" => "فعل",
                "adjective" => "صفت",
                "adverb" => "قید",
                "pronoun" => "ضمیر",
                "preposition" => "حرف اضافه",
                "conjunction" => "حرف ربط",
                "interjection" => "حرف ندا",
                "abbreviation" => "مخفف",
                "auxiliary verb" => "فعل کمکی",
                _ => string.IsNullOrWhiteSpace(pos) ? "معنی" : pos
            };
        }
    }
}