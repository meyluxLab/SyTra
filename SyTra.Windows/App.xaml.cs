using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SyTra.Windows.Services;
using SyTra.Windows.Views;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace SyTra.Windows
{
    public partial class App : Application
    {
        private const string MutexName = "SyTra_SingleInstance_Mutex_V1";
        private const string PipeName = "SyTra_SingleInstance_Pipe_V1";

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public static StorageService Storage { get; } = new StorageService();
        public static GoogleTranslateService Translator { get; } = new GoogleTranslateService();
        public static OcrService Ocr { get; } = new OcrService();
        public static HotkeyService Hotkeys { get; } = new HotkeyService();
        public static SelectionService Selection { get; } = new SelectionService();
        public static bool IsExiting { get; private set; }

        private Mutex? _instanceMutex;
        private CancellationTokenSource? _pipeCts;
        private Forms.NotifyIcon? _trayIcon;
        private IntPtr _trayIconHandle = IntPtr.Zero;
        private MainWindow? _mainWindow;
        private FloatingResultWindow? _activePopup;
        private bool _isProcessingHotkey;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _instanceMutex = new Mutex(true, MutexName, out bool isFirstInstance);
            string? imageArg = (e.Args.Length > 0 && File.Exists(e.Args[0])) ? e.Args[0] : null;

            if (!isFirstInstance)
            {
                string message = imageArg != null ? $"IMG:{imageArg}" : "SHOW";
                SendToRunningInstance(message);
                IsExiting = true;
                Shutdown();
                return;
            }

            ThemeService.ApplyTheme(Storage.Data.Settings.Theme);
            CreateTrayIcon();
            StartPipeServer();
            RegisterConfiguredHotkeys();

            if (imageArg != null)
            {
                _ = HandleImageFileAsync(imageArg);
            }
            else
            {
                ShowMainWindow();
            }
        }

        public void ShowMainWindow()
        {
            if (_mainWindow == null)
            {
                _mainWindow = new MainWindow();
            }

            _mainWindow.RefreshHistoryUI();
            if (!_mainWindow.IsVisible)
                _mainWindow.Show();

            if (_mainWindow.WindowState == WindowState.Minimized)
                _mainWindow.WindowState = WindowState.Normal;

            _mainWindow.Activate();
        }

        public (bool snipOk, bool selectionOk) RegisterConfiguredHotkeys()
        {
            Hotkeys.UnregisterAll();
            var settings = Storage.Data.Settings;

            bool snipOk = Hotkeys.Register(settings.SnipHotkey, () => _ = HandleSnipHotkeyAsync());
            bool selOk = Hotkeys.Register(settings.SelectionHotkey, () => _ = HandleSelectionHotkeyAsync());
            return (snipOk, selOk);
        }

        public async Task HandleSnipHotkeyAsync()
        {
            if (_isProcessingHotkey) return;
            _isProcessingHotkey = true;

            try
            {
                CloseActivePopup();

                var snipWindow = new SnipOverlayWindow();
                bool? ok = snipWindow.ShowDialog();

                if (ok == true && snipWindow.CapturedRegion != null)
                {
                    using var cropped = snipWindow.CapturedRegion;
                    var popup = ShowPopup(snipWindow.LastSelectionScreenPoint, "Extracting text (OCR)...");

                    string extractedText = await Ocr.RecognizeFromBitmapAsync(cropped);
                    if (string.IsNullOrWhiteSpace(extractedText))
                    {
                        popup.SetStatus("No text detected in the selected area.");
                        return;
                    }

                    await TranslateAndShowPopupAsync(popup, extractedText);
                }
            }
            catch (Exception ex)
            {
                ShowPopup(SelectionService.GetCursorScreenPoint(), $"Error: {ex.Message}");
            }
            finally
            {
                _isProcessingHotkey = false;
            }
        }

        private async Task HandleSelectionHotkeyAsync()
        {
            if (_isProcessingHotkey) return;
            _isProcessingHotkey = true;

            try
            {
                CloseActivePopup();

                string selectedText = await Selection.GetSelectedTextAsync();
                Point cursorPoint = SelectionService.GetCursorScreenPoint();

                if (string.IsNullOrWhiteSpace(selectedText))
                {
                    ShowPopup(cursorPoint, "No text selected. Highlight text first.");
                    return;
                }

                var popup = ShowPopup(cursorPoint, "Translating...");
                await TranslateAndShowPopupAsync(popup, selectedText);
            }
            catch (Exception ex)
            {
                ShowPopup(SelectionService.GetCursorScreenPoint(), $"Error: {ex.Message}");
            }
            finally
            {
                _isProcessingHotkey = false;
            }
        }

        private async Task HandleImageFileAsync(string imagePath)
        {
            var popup = ShowPopup(SelectionService.GetCursorScreenPoint(), "Reading image (OCR)...");
            try
            {
                string extracted = await Ocr.RecognizeFromFileAsync(imagePath);
                if (string.IsNullOrWhiteSpace(extracted))
                {
                    popup.SetStatus("No English text found in this image.");
                    return;
                }
                await TranslateAndShowPopupAsync(popup, extracted);
            }
            catch (Exception ex)
            {
                popup.SetStatus($"Image error: {ex.Message}");
            }
        }

        private async Task TranslateAndShowPopupAsync(FloatingResultWindow popup, string text)
        {
            popup.SetStatus("Translating...");
            var settings = Storage.Data.Settings;
            var result = await Translator.TranslateAsync(text, settings.SourceLanguage, settings.TargetLanguage);

            popup.ShowResult(result);

            if (result.IsSuccess)
            {
                Storage.AddHistoryItem(text, result.TranslatedText, result.DetectedSourceLanguage, settings.TargetLanguage);
                _mainWindow?.RefreshHistoryUI();
            }
        }

        public FloatingResultWindow ShowPopup(Point screenPoint, string initialStatus)
        {
            CloseActivePopup();
            _activePopup = new FloatingResultWindow(screenPoint, initialStatus);
            _activePopup.Show();
            return _activePopup;
        }

        private void CloseActivePopup()
        {
            if (_activePopup != null)
            {
                try { _activePopup.Close(); } catch { }
                _activePopup = null;
            }
        }

        private void CreateTrayIcon()
        {
            Drawing.Icon? trayIcon = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
                {
                    trayIcon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                }
            }
            catch
            {
            }

            if (trayIcon == null)
            {
                using var bmp = new Drawing.Bitmap(32, 32);
                using (var g = Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using var bgBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(0, 168, 120));
                    g.FillEllipse(bgBrush, 1, 1, 30, 30);

                    using var font = new Drawing.Font("Segoe UI", 16, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
                    using var sf = new Drawing.StringFormat
                    {
                        Alignment = Drawing.StringAlignment.Center,
                        LineAlignment = Drawing.StringAlignment.Center
                    };
                    g.DrawString("S", font, Drawing.Brushes.White, new Drawing.RectangleF(0, 1, 32, 32), sf);
                }
                _trayIconHandle = bmp.GetHicon();
                trayIcon = Drawing.Icon.FromHandle(_trayIconHandle);
            }

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open SyTra", null, (_, _) => Dispatcher.Invoke(ShowMainWindow));
            menu.Items.Add("Screen Capture (OCR)", null, (_, _) => Dispatcher.Invoke(() => _ = HandleSnipHotkeyAsync()));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit SyTra", null, (_, _) => Dispatcher.Invoke(ExitCompletely));

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = trayIcon,
                Text = "SyTra — Personal Translator",
                Visible = true,
                ContextMenuStrip = menu
            };

            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowMainWindow);
        }

        private void StartPipeServer()
        {
            _pipeCts = new CancellationTokenSource();
            var token = _pipeCts.Token;

            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                        await server.WaitForConnectionAsync(token);

                        using var reader = new StreamReader(server, Encoding.UTF8);
                        string? msg = await reader.ReadToEndAsync(token);

                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (msg == "SHOW")
                                    ShowMainWindow();
                                else if (msg.StartsWith("IMG:"))
                                    _ = HandleImageFileAsync(msg.Substring(4));
                            });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        await Task.Delay(200, token);
                    }
                }
            }, token);
        }

        private static void SendToRunningInstance(string message)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                client.Connect(1000);
                using var writer = new StreamWriter(client, Encoding.UTF8);
                writer.Write(message);
                writer.Flush();
            }
            catch
            {
            }
        }

        public void ExitCompletely()
        {
            IsExiting = true;
            _pipeCts?.Cancel();
            Hotkeys.Dispose();

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_trayIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_trayIconHandle);
                _trayIconHandle = IntPtr.Zero;
            }

            _instanceMutex?.ReleaseMutex();
            _instanceMutex?.Dispose();

            Shutdown();
        }
    }
}