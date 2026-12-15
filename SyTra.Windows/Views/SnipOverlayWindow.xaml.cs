using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace SyTra.Windows.Views
{
    public partial class SnipOverlayWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private const int SM_XVIRTUALSCREEN = 76;
        private const int SM_YVIRTUALSCREEN = 77;
        private const int SM_CXVIRTUALSCREEN = 78;
        private const int SM_CYVIRTUALSCREEN = 79;

        private readonly Drawing.Bitmap _fullScreenBitmap;
        private readonly int _virtualX;
        private readonly int _virtualY;
        private readonly int _virtualWidth;
        private readonly int _virtualHeight;

        private bool _isDragging;
        private Point _startPoint;
        private Rect _selectedLogicalRect;

        private RectangleGeometry? _holeGeometry;

        public Drawing.Bitmap? CapturedRegion { get; private set; }
        public Point LastSelectionScreenPoint { get; private set; }

        public SnipOverlayWindow()
        {
            InitializeComponent();

            // ثبت فوری تصویر صفحه پیش از گرفتن Focus از برنامه زیرین
            _virtualX = GetSystemMetrics(SM_XVIRTUALSCREEN);
            _virtualY = GetSystemMetrics(SM_YVIRTUALSCREEN);
            _virtualWidth = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
            _virtualHeight = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

            _fullScreenBitmap = new Drawing.Bitmap(_virtualWidth, _virtualHeight, Imaging.PixelFormat.Format32bppRgb);
            using (var g = Drawing.Graphics.FromImage(_fullScreenBitmap))
            {
                g.CopyFromScreen(
                    _virtualX,
                    _virtualY,
                    0,
                    0,
                    new Drawing.Size(_virtualWidth, _virtualHeight),
                    Drawing.CopyPixelOperation.SourceCopy);
            }

            // نمایش تصویر فریز‌شده روی کل صفحه
            IntPtr hBitmap = _fullScreenBitmap.GetHbitmap();
            try
            {
                var bmpSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bmpSource.Freeze();
                FrozenScreenImage.Source = bmpSource;
            }
            finally
            {
                DeleteObject(hBitmap);
            }

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            Loaded += SnipOverlayWindow_Loaded;
            PreviewKeyDown += SnipOverlayWindow_PreviewKeyDown;
            Closed += SnipOverlayWindow_Closed;
        }

        private void SnipOverlayWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var fullRect = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
            _holeGeometry = new RectangleGeometry(new Rect(0, 0, 0, 0));

            DimOverlayPath.Data = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                fullRect,
                _holeGeometry);

            Activate();
            Focus();
        }

        private void SnipOverlayWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        }

        private void RootCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDragging = true;
            _startPoint = e.GetPosition(RootCanvas);
            _selectedLogicalRect = new Rect(_startPoint, new Size(0, 0));

            SelectionBorder.Visibility = Visibility.Visible;
            UpdateSelectionVisuals(_selectedLogicalRect);
            RootCanvas.CaptureMouse();
        }

        private void RootCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;

            Point current = e.GetPosition(RootCanvas);
            double x = Math.Min(_startPoint.X, current.X);
            double y = Math.Min(_startPoint.Y, current.Y);
            double w = Math.Abs(current.X - _startPoint.X);
            double h = Math.Abs(current.Y - _startPoint.Y);

            _selectedLogicalRect = new Rect(x, y, w, h);
            UpdateSelectionVisuals(_selectedLogicalRect);
            HintText.Text = $"{(int)w} × {(int)h}";
        }

        private void RootCanvas_MouseLeftButtonUp(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;

            _isDragging = false;
            RootCanvas.ReleaseMouseCapture();

            if (_selectedLogicalRect.Width < 6 || _selectedLogicalRect.Height < 6)
            {
                DialogResult = false;
                Close();
                return;
            }

            Point topLeftPx = RootCanvas.PointToScreen(_selectedLogicalRect.TopLeft);
            Point bottomRightPx = RootCanvas.PointToScreen(_selectedLogicalRect.BottomRight);

            int cropX = Math.Max(0, (int)Math.Round(topLeftPx.X) - _virtualX);
            int cropY = Math.Max(0, (int)Math.Round(topLeftPx.Y) - _virtualY);
            int cropRight = Math.Min(_virtualWidth, (int)Math.Round(bottomRightPx.X) - _virtualX);
            int cropBottom = Math.Min(_virtualHeight, (int)Math.Round(bottomRightPx.Y) - _virtualY);

            int cropW = cropRight - cropX;
            int cropH = cropBottom - cropY;

            if (cropW < 5 || cropH < 5)
            {
                DialogResult = false;
                Close();
                return;
            }

            LastSelectionScreenPoint = bottomRightPx;

            var cropped = new Drawing.Bitmap(cropW, cropH, Imaging.PixelFormat.Format32bppArgb);
            using (var g = Drawing.Graphics.FromImage(cropped))
            {
                g.DrawImage(
                    _fullScreenBitmap,
                    new Drawing.Rectangle(0, 0, cropW, cropH),
                    new Drawing.Rectangle(cropX, cropY, cropW, cropH),
                    Drawing.GraphicsUnit.Pixel);
            }

            CapturedRegion = cropped;
            DialogResult = true;
            Close();
        }

        private void UpdateSelectionVisuals(Rect rect)
        {
            if (_holeGeometry != null)
            {
                _holeGeometry.Rect = rect;
            }

            Canvas.SetLeft(SelectionBorder, rect.X);
            Canvas.SetTop(SelectionBorder, rect.Y);
            SelectionBorder.Width = rect.Width;
            SelectionBorder.Height = rect.Height;
        }

        private void SnipOverlayWindow_Closed(object? sender, EventArgs e)
        {
            FrozenScreenImage.Source = null;
            _fullScreenBitmap.Dispose();
        }
    }
}