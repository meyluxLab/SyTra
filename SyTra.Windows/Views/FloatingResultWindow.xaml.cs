using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SyTra.Windows.Models;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace SyTra.Windows.Views
{
    public partial class FloatingResultWindow : Window
    {
        private sealed class DictDisplay
        {
            public string PartOfSpeech { get; set; } = string.Empty;
            public string MeaningsText { get; set; } = string.Empty;
        }

        private readonly Point _targetScreenPx;
        private bool _isPinned;
        private bool _isPositioned;

        public FloatingResultWindow(Point targetScreenPx, string initialStatus = "Translating...")
        {
            InitializeComponent();
            _targetScreenPx = targetScreenPx;
            TranslatedTextBox.Text = initialStatus;

            Opacity = 0;
            Loaded += FloatingResultWindow_Loaded;
            SizeChanged += FloatingResultWindow_SizeChanged;
            Deactivated += FloatingResultWindow_Deactivated;
            PreviewKeyDown += FloatingResultWindow_PreviewKeyDown;
        }

        private void FloatingResultWindow_Loaded(object sender, RoutedEventArgs e)
        {
            PositionNearTarget();
            Opacity = 1;
            Activate();
        }

        private void FloatingResultWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_isPositioned)
            {
                ClampWithinScreen();
            }
        }

        private void FloatingResultWindow_Deactivated(object? sender, EventArgs e)
        {
            if (!_isPinned)
            {
                SafeClose();
            }
        }

        private void FloatingResultWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SafeClose();
            }
        }

        public void SetStatus(string statusText)
        {
            TranslatedTextBox.Text = statusText;
            DictionaryList.Visibility = Visibility.Collapsed;
        }

        public void ShowResult(TranslationResult result)
        {
            OriginalTextBox.Text = result.OriginalText;

            if (!result.IsSuccess)
            {
                TranslatedTextBox.Text = result.ErrorMessage ?? "Translation error";
                DictionaryList.Visibility = Visibility.Collapsed;
                LangBadge.Text = "ERROR";
                return;
            }

            TranslatedTextBox.Text = result.TranslatedText;
            LangBadge.Text = string.IsNullOrWhiteSpace(result.DetectedSourceLanguage)
                ? "OK"
                : $"{result.DetectedSourceLanguage.ToUpperInvariant()} → {App.Storage.Data.Settings.TargetLanguage.ToUpperInvariant()}";

            if (result.DictionaryEntries.Count > 0)
            {
                DictionaryList.ItemsSource = result.DictionaryEntries.Select(d => new DictDisplay
                {
                    PartOfSpeech = d.PartOfSpeech,
                    MeaningsText = string.Join("، ", d.Meanings)
                }).ToList();
                DictionaryList.Visibility = Visibility.Visible;
            }
            else
            {
                DictionaryList.ItemsSource = new List<DictDisplay>();
                DictionaryList.Visibility = Visibility.Collapsed;
            }
        }

        private void PositionNearTarget()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;
            double scaleY = dpi.DpiScaleY <= 0 ? 1.0 : dpi.DpiScaleY;

            double logicalX = _targetScreenPx.X / scaleX;
            double logicalY = _targetScreenPx.Y / scaleY;

            Left = logicalX + 12;
            Top = logicalY + 12;

            ClampWithinScreen();
            _isPositioned = true;
        }

        private void ClampWithinScreen()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;
            double scaleY = dpi.DpiScaleY <= 0 ? 1.0 : dpi.DpiScaleY;

            var screen = Forms.Screen.FromPoint(new Drawing.Point((int)_targetScreenPx.X, (int)_targetScreenPx.Y));
            var work = screen.WorkingArea;

            double workLeft = work.Left / scaleX;
            double workTop = work.Top / scaleY;
            double workRight = work.Right / scaleX;
            double workBottom = work.Bottom / scaleY;

            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : 220;

            if (Left + w > workRight)
                Left = Math.Max(workLeft, workRight - w - 8);
            if (Left < workLeft)
                Left = workLeft + 8;

            if (Top + h > workBottom)
                Top = Math.Max(workTop, workBottom - h - 8);
            if (Top < workTop)
                Top = workTop + 8;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void PinButton_Click(object sender, RoutedEventArgs e)
        {
            _isPinned = !_isPinned;
            if (_isPinned)
            {
                PinButton.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                PinButton.Foreground = Brushes.White;
                PinButton.Content = "Pinned";
            }
            else
            {
                PinButton.SetResourceReference(Control.BackgroundProperty, "SecondaryBtnBgBrush");
                PinButton.SetResourceReference(Control.ForegroundProperty, "SecondaryBtnFgBrush");
                PinButton.Content = "Pin";
            }
        }

        private async void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TranslatedTextBox.Text)) return;

            try
            {
                Clipboard.SetText(TranslatedTextBox.Text);
                CopyButton.Content = "Copied ✓";
                await Task.Delay(1200);
                CopyButton.Content = "Copy";
            }
            catch
            {
            }
        }

        private void ToggleOriginalButton_Click(object sender, RoutedEventArgs e)
        {
            bool show = OriginalTextSection.Visibility != Visibility.Visible;
            OriginalTextSection.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            ToggleOriginalButton.Content = show ? "Hide Original" : "Original";
        }

        private async void RetranslateButton_Click(object sender, RoutedEventArgs e)
        {
            string edited = OriginalTextBox.Text.Trim();
            if (string.IsNullOrEmpty(edited)) return;

            RetranslateButton.IsEnabled = false;
            TranslatedTextBox.Text = "Translating...";

            var settings = App.Storage.Data.Settings;
            var result = await App.Translator.TranslateAsync(edited, settings.SourceLanguage, settings.TargetLanguage);

            RetranslateButton.IsEnabled = true;
            ShowResult(result);

            if (result.IsSuccess)
            {
                App.Storage.AddHistoryItem(edited, result.TranslatedText, result.DetectedSourceLanguage, settings.TargetLanguage);
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            SafeClose();
        }

        private void SafeClose()
        {
            try { Close(); } catch { }
        }
    }
}