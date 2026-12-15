using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SyTra.Windows.Services;
using Drawing = System.Drawing;

namespace SyTra.Windows.Views
{
    public partial class MainWindow : Window
    {
        private sealed class DictionaryDisplayItem
        {
            public string PartOfSpeech { get; set; } = string.Empty;
            public string MeaningsText { get; set; } = string.Empty;
        }

        private sealed class HistoryDisplayItem
        {
            public string SourceText { get; set; } = string.Empty;
            public string TranslatedText { get; set; } = string.Empty;
            public string TimeDisplay { get; set; } = string.Empty;
        }

        private bool _isLoadingSettings;

        public MainWindow()
        {
            InitializeComponent();
            InputTextBox.PreviewKeyDown += InputTextBox_PreviewKeyDown;
            LoadSettingsToUI();
            SwitchTab("Translate");
            RefreshHistoryUI();
            InputTextBox.Focus();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!App.IsExiting)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnClosing(e);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void MinimizeWindowBtn_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseToTrayBtn_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void TabButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tabName)
            {
                SwitchTab(tabName);
            }
        }

        private void SwitchTab(string tabName)
        {
            TranslatePanel.Visibility = tabName == "Translate" ? Visibility.Visible : Visibility.Collapsed;
            HistoryPanel.Visibility = tabName == "History" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPanel.Visibility = tabName == "Settings" ? Visibility.Visible : Visibility.Collapsed;

            UpdateTabStyle(TabTranslateBtn, tabName == "Translate");
            UpdateTabStyle(TabHistoryBtn, tabName == "History");
            UpdateTabStyle(TabSettingsBtn, tabName == "Settings");

            if (tabName == "History")
            {
                RefreshHistoryUI();
            }
        }

        private static void UpdateTabStyle(Button btn, bool active)
        {
            if (active)
            {
                btn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                btn.Foreground = Brushes.White;
                btn.FontWeight = FontWeights.Bold;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.SetResourceReference(Control.ForegroundProperty, "SecondaryTextBrush");
                btn.FontWeight = FontWeights.Normal;
            }
        }

        private async void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            if (ctrl && e.Key == Key.Enter)
            {
                e.Handled = true;
                await PerformTranslationAsync();
            }
            else if (ctrl && e.Key == Key.V && Clipboard.ContainsImage())
            {
                e.Handled = true;
                await HandlePastedClipboardImageAsync();
            }
        }

        private async Task HandlePastedClipboardImageAsync()
        {
            try
            {
                BitmapSource? bmpSource = Clipboard.GetImage();
                if (bmpSource == null) return;

                StatusBadgeText.Text = "OCR...";

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmpSource));
                using var ms = new MemoryStream();
                encoder.Save(ms);
                ms.Position = 0;

                using var bmp = new Drawing.Bitmap(ms);
                string extracted = await App.Ocr.RecognizeFromBitmapAsync(bmp);

                if (string.IsNullOrWhiteSpace(extracted))
                {
                    StatusBadgeText.Text = "No text";
                    return;
                }

                InputTextBox.Text = extracted;
                await PerformTranslationAsync();
            }
            catch
            {
                StatusBadgeText.Text = "Error";
            }
        }

        private async void TranslateButton_Click(object sender, RoutedEventArgs e)
        {
            await PerformTranslationAsync();
        }

        private async void SnipScreenButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
            await Task.Delay(220);

            try
            {
                var snipWindow = new SnipOverlayWindow();
                bool? ok = snipWindow.ShowDialog();

                Show();
                Activate();

                if (ok == true && snipWindow.CapturedRegion != null)
                {
                    using var cropped = snipWindow.CapturedRegion;
                    StatusBadgeText.Text = "OCR...";

                    string extractedText = await App.Ocr.RecognizeFromBitmapAsync(cropped);
                    if (string.IsNullOrWhiteSpace(extractedText))
                    {
                        StatusBadgeText.Text = "No text";
                        return;
                    }

                    InputTextBox.Text = extractedText;
                    await PerformTranslationAsync();
                }
                else
                {
                    StatusBadgeText.Text = "Ready ✓";
                }
            }
            catch
            {
                Show();
                StatusBadgeText.Text = "Error";
            }
        }

        private async void ImageFileButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select an image to extract and translate text",
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff"
            };

            if (dialog.ShowDialog() != true) return;

            try
            {
                StatusBadgeText.Text = "OCR...";
                string extractedText = await App.Ocr.RecognizeFromFileAsync(dialog.FileName);

                if (string.IsNullOrWhiteSpace(extractedText))
                {
                    StatusBadgeText.Text = "No text";
                    return;
                }

                InputTextBox.Text = extractedText;
                await PerformTranslationAsync();
            }
            catch
            {
                StatusBadgeText.Text = "Error";
            }
        }

        private async Task PerformTranslationAsync()
        {
            string input = InputTextBox.Text.Trim();
            if (string.IsNullOrEmpty(input))
            {
                StatusBadgeText.Text = "Empty";
                return;
            }

            TranslateButton.IsEnabled = false;
            StatusBadgeText.Text = "Translating...";

            var settings = App.Storage.Data.Settings;
            var result = await App.Translator.TranslateAsync(input, settings.SourceLanguage, settings.TargetLanguage);

            TranslateButton.IsEnabled = true;

            if (!result.IsSuccess)
            {
                OutputTextBox.Text = result.ErrorMessage ?? "Translation error";
                DictionaryHeader.Visibility = Visibility.Collapsed;
                DictionaryItemsControl.Visibility = Visibility.Collapsed;
                StatusBadgeText.Text = "Error";
                return;
            }

            OutputTextBox.Text = result.TranslatedText;

            if (result.DictionaryEntries.Count > 0)
            {
                DictionaryItemsControl.ItemsSource = result.DictionaryEntries.Select(d => new DictionaryDisplayItem
                {
                    PartOfSpeech = d.PartOfSpeech,
                    MeaningsText = string.Join("، ", d.Meanings)
                }).ToList();
                DictionaryHeader.Visibility = Visibility.Visible;
                DictionaryItemsControl.Visibility = Visibility.Visible;
            }
            else
            {
                DictionaryItemsControl.ItemsSource = new List<DictionaryDisplayItem>();
                DictionaryHeader.Visibility = Visibility.Collapsed;
                DictionaryItemsControl.Visibility = Visibility.Collapsed;
            }

            App.Storage.AddHistoryItem(input, result.TranslatedText, result.DetectedSourceLanguage, settings.TargetLanguage);
            RefreshHistoryUI();

            string src = string.IsNullOrWhiteSpace(result.DetectedSourceLanguage)
                ? settings.SourceLanguage.ToUpperInvariant()
                : result.DetectedSourceLanguage.ToUpperInvariant();
            DetectedLangText.Text = $"{src} → {settings.TargetLanguage.ToUpperInvariant()}";
            StatusBadgeText.Text = result.FromCache ? "Cached ✓" : "Done ✓";
        }

        private async void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(OutputTextBox.Text)) return;

            Clipboard.SetText(OutputTextBox.Text);
            CopyButton.Content = "Copied ✓";
            await Task.Delay(1200);
            CopyButton.Content = "Copy";
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            InputTextBox.Clear();
            OutputTextBox.Clear();
            DictionaryItemsControl.ItemsSource = null;
            DictionaryHeader.Visibility = Visibility.Collapsed;
            DictionaryItemsControl.Visibility = Visibility.Collapsed;
            StatusBadgeText.Text = "Ready ✓";
            InputTextBox.Focus();
        }

        public void RefreshHistoryUI()
        {
            string filter = HistorySearchBox?.Text?.Trim() ?? string.Empty;
            var items = App.Storage.Data.History
                .Where(h => string.IsNullOrEmpty(filter) ||
                            h.SourceText.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                            h.TranslatedText.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Select(h => new HistoryDisplayItem
                {
                    SourceText = h.SourceText,
                    TranslatedText = h.TranslatedText,
                    TimeDisplay = h.CreatedAt.ToString("yyyy-MM-dd  HH:mm")
                })
                .ToList();

            HistoryItemsControl.ItemsSource = items;
            EmptyHistoryText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void HistorySearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshHistoryUI();
        }

        private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            App.Storage.ClearHistory();
            RefreshHistoryUI();
        }

        private void CopyHistoryItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string text && !string.IsNullOrEmpty(text))
            {
                Clipboard.SetText(text);
                StatusBadgeText.Text = "Copied ✓";
            }
        }

        private void LoadSettingsToUI()
        {
            _isLoadingSettings = true;
            var s = App.Storage.Data.Settings;

            ThemeCombo.ItemsSource = ThemeService.ThemeNames;
            ThemeCombo.SelectedItem = ThemeService.ThemeNames.Contains(s.Theme) ? s.Theme : "Emerald Night";

            SelectComboByTag(SourceLangCombo, s.SourceLanguage);
            SelectComboByTag(TargetLangCombo, s.TargetLanguage);

            SnipHotkeyBox.Text = s.SnipHotkey;
            SelectionHotkeyBox.Text = s.SelectionHotkey;
            SaveHistoryCheck.IsChecked = s.SaveHistory;
            ContextMenuCheck.IsChecked = SyTra.Windows.Services.ContextMenuService.IsEnabled();
            DetectedLangText.Text = $"{s.SourceLanguage.ToUpperInvariant()} → {s.TargetLanguage.ToUpperInvariant()}";

            _isLoadingSettings = false;
        }

        private static void SelectComboByTag(ComboBox combo, string tag)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;

            if (ThemeCombo.SelectedItem is string themeName)
            {
                App.Storage.Data.Settings.Theme = themeName;
                App.Storage.Save();
                ThemeService.ApplyTheme(themeName);
            }
        }

        private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingSettings) return;

            if (SourceLangCombo.SelectedItem is ComboBoxItem src && src.Tag is string srcTag)
                App.Storage.Data.Settings.SourceLanguage = srcTag;

            if (TargetLangCombo.SelectedItem is ComboBoxItem tgt && tgt.Tag is string tgtTag)
                App.Storage.Data.Settings.TargetLanguage = tgtTag;

            App.Storage.Save();
            DetectedLangText.Text = $"{App.Storage.Data.Settings.SourceLanguage.ToUpperInvariant()} → {App.Storage.Data.Settings.TargetLanguage.ToUpperInvariant()}";
        }

        private void SaveHotkeysButton_Click(object sender, RoutedEventArgs e)
        {
            string snip = SnipHotkeyBox.Text.Trim();
            string sel = SelectionHotkeyBox.Text.Trim();

            if (!HotkeyService.TryParseHotkey(snip, out _, out _) ||
                !HotkeyService.TryParseHotkey(sel, out _, out _))
            {
                HotkeyStatusText.Text = "Invalid format (e.g. Alt+Q or Ctrl+Shift+Q)";
                return;
            }

            App.Storage.Data.Settings.SnipHotkey = snip;
            App.Storage.Data.Settings.SelectionHotkey = sel;
            App.Storage.Save();

            var (snipOk, selOk) = ((App)Application.Current).RegisterConfiguredHotkeys();
            HotkeyStatusText.Text = (snipOk && selOk)
                ? "Hotkeys saved & active."
                : "Warning: one hotkey is already used by another app.";
        }

        private void SaveHistoryCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            App.Storage.Data.Settings.SaveHistory = SaveHistoryCheck.IsChecked == true;
            App.Storage.Save();
        }

        private void ContextMenuCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSettings) return;

            bool enable = ContextMenuCheck.IsChecked == true;
            bool ok = enable
                ? SyTra.Windows.Services.ContextMenuService.Enable()
                : SyTra.Windows.Services.ContextMenuService.Disable();

            if (ok)
            {
                App.Storage.Data.Settings.ExplorerContextMenuEnabled = enable;
                App.Storage.Save();
            }
        }

        private void MinimizeToTrayButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void ExitAppButton_Click(object sender, RoutedEventArgs e)
        {
            ((App)Application.Current).ExitCompletely();
        }
    }
}