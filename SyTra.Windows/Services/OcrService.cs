using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SyTra.Windows.Services
{
    public sealed class OcrService
    {
        private readonly OcrEngine? _engine;

        public OcrService()
        {
            var english = new Language("en-US");
            _engine = OcrEngine.IsLanguageSupported(english)
                ? OcrEngine.TryCreateFromLanguage(english)
                : OcrEngine.TryCreateFromUserProfileLanguages();
        }

        public bool IsAvailable => _engine != null;

        public async Task<string> RecognizeFromFileAsync(string filePath)
        {
            if (!File.Exists(filePath))
                return string.Empty;

            using var bmp = new Bitmap(filePath);
            return await RecognizeFromBitmapAsync(bmp);
        }

        public async Task<string> RecognizeFromBitmapAsync(Bitmap sourceBitmap)
        {
            if (_engine == null)
                throw new InvalidOperationException("موتور OCR ویندوز روی این سیستم در دسترس نیست.");

            Bitmap? upscaled = null;
            Bitmap targetBitmap = sourceBitmap;

            try
            {
                if (sourceBitmap.Width < 400 || sourceBitmap.Height < 140)
                {
                    upscaled = UpscaleBitmap(sourceBitmap, 2.0f);
                    targetBitmap = upscaled;
                }

                using var softwareBitmap = ConvertToSoftwareBitmap(targetBitmap);
                var result = await _engine.RecognizeAsync(softwareBitmap);

                if (result == null || result.Lines.Count == 0)
                    return string.Empty;

                return ReconstructParagraphs(result.Lines);
            }
            finally
            {
                upscaled?.Dispose();
            }
        }

        private static string ReconstructParagraphs(IReadOnlyList<OcrLine> lines)
        {
            if (lines.Count == 0) return string.Empty;
            if (lines.Count == 1) return lines[0].Text.Trim();

            double maxLineWidth = 0;
            var lineWidths = new double[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                var words = lines[i].Words;
                if (words.Count > 0)
                {
                    double left = words[0].BoundingRect.Left;
                    double right = words[words.Count - 1].BoundingRect.Right;
                    lineWidths[i] = Math.Max(0, right - left);
                    if (lineWidths[i] > maxLineWidth)
                        maxLineWidth = lineWidths[i];
                }
            }

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                string current = lines[i].Text.Trim();
                if (string.IsNullOrEmpty(current)) continue;

                if (sb.Length == 0)
                {
                    sb.Append(current);
                    continue;
                }

                string prev = lines[i - 1].Text.Trim();
                if (ShouldJoinLines(prev, current, lineWidths[i - 1], maxLineWidth))
                {
                    if (prev.EndsWith("-") && prev.Length > 1 && char.IsLetter(prev[^2]) && char.IsLetter(current[0]))
                    {
                        sb.Length--;
                        sb.Append(current);
                    }
                    else
                    {
                        sb.Append(' ').Append(current);
                    }
                }
                else
                {
                    sb.AppendLine().Append(current);
                }
            }

            return sb.ToString().Trim();
        }

        private static bool ShouldJoinLines(string prev, string current, double prevWidth, double maxWidth)
        {
            if (string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(current))
                return false;

            char lastChar = prev[^1];
            // اگر خط قبلی با نقطه، علامت سوال، تعجب یا دونقطه تمام شده باشد، جمله تمام شده است
            if (lastChar == '.' || lastChar == '!' || lastChar == '?' || lastChar == ':' || lastChar == ';')
                return false;

            // اگر خط بعدی با حرف کوچک شروع شود، قطعاً ادامه جمله قبلی است
            if (char.IsLower(current[0]))
                return true;

            // اگر خط قبلی با کاما یا خط تیره تمام شده باشد
            if (lastChar == ',' || lastChar == '-')
                return true;

            // اگر خط قبلی به اندازه کافی طولانی بوده (به انتهای ستون پاراگراف رسیده) و بیش از ۳ کلمه دارد
            if (maxWidth > 0 && prevWidth >= maxWidth * 0.65 && prev.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4)
                return true;

            return false;
        }

        private static Bitmap UpscaleBitmap(Bitmap source, float scale)
        {
            int newWidth = Math.Max(1, (int)(source.Width * scale));
            int newHeight = Math.Max(1, (int)(source.Height * scale));

            var dest = new Bitmap(newWidth, newHeight, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dest))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(source, 0, 0, newWidth, newHeight);
            }
            return dest;
        }

        private static SoftwareBitmap ConvertToSoftwareBitmap(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            var rect = new Rectangle(0, 0, width, height);

            BitmapData bmpData = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                const int bytesPerPixel = 4;
                int rowBytes = width * bytesPerPixel;
                byte[] pixels = new byte[rowBytes * height];

                if (bmpData.Stride == rowBytes)
                {
                    Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length);
                }
                else
                {
                    for (int y = 0; y < height; y++)
                    {
                        IntPtr srcRow = IntPtr.Add(bmpData.Scan0, y * bmpData.Stride);
                        Marshal.Copy(srcRow, pixels, y * rowBytes, rowBytes);
                    }
                }

                return SoftwareBitmap.CreateCopyFromBuffer(
                    pixels.AsBuffer(),
                    BitmapPixelFormat.Bgra8,
                    width,
                    height,
                    BitmapAlphaMode.Premultiplied);
            }
            finally
            {
                bitmap.UnlockBits(bmpData);
            }
        }
    }
}