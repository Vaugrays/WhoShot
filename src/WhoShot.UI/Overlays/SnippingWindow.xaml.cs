using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.Core.Capture;
using WhoShot.Core.Config;
using WhoShot.Core.Intelligence;
using WhoShot.Core.Native;
using WhoShot.Core.Pipelines;
using WhoShot.Core.Storage;
using WhoShot.UI.Helpers;
using WhoShot.UI.Views;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using PrintDialog = System.Windows.Controls.PrintDialog;
using IOPath = System.IO.Path;
using Rectangle = System.Windows.Shapes.Rectangle;
using Color = System.Windows.Media.Color;
using TextBox = System.Windows.Controls.TextBox;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Cursors = System.Windows.Input.Cursors;

namespace WhoShot.UI.Overlays;

public partial class SnippingWindow : Window
{
    private SKBitmap _fullScreenBitmap = null!;
    private BitmapSource _fullScreenWpf = null!;
    private Point _startPoint;
    private Rect _selectedRect;
    private bool _isSelecting;
    private bool _applyShadow = false;
    private int _stepPinCounter = 1;
    private string? _activeTool = null;
    private bool _isDrawing = false;

    public enum RadialWheelMode
    {
        Actions,
        Annotations,
        MoreActions
    }

    public enum FollowUpAction
    {
        None,
        Record,
        Pin
    }

    private RadialWheelMode _radialMode = RadialWheelMode.Actions;

    private enum ResizeGripType
    {
        None,
        TopLeft,
        TopCenter,
        TopRight,
        MiddleLeft,
        MiddleRight,
        BottomLeft,
        BottomCenter,
        BottomRight
    }

    private class RadialMenuItem
    {
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string Icon { get; set; } = "";
        public Color AccentColor { get; set; }
        public string? ToolTag { get; set; }
        public Action Action { get; set; } = null!;
    }

    private readonly List<RadialMenuItem> _radialItems = new();
    private bool _isDraggingRadialWheel = false;
    private Point _radialDragStart;
    private bool _isDraggingDock = false;
    private Point _dockDragStart;

    private bool _isResizingSelection = false;
    private ResizeGripType _activeResizeGrip = ResizeGripType.None;
    private Point _resizeStartPoint;
    private Rect _resizeStartRect;

    private bool _isMovingSelection = false;
    private readonly bool _isFullImmediate;
    private readonly FollowUpAction _selectionCompletion;
    private bool _isWindowMode;
    private Rect? _hoveredWindowRect;
    private Point _drawStartPoint;
    private Point _moveStartOffset;
    private UIElement? _currentDrawingElement = null;
    private readonly Stack<UIElement> _undoStack = new();
    private SolidColorBrush _activeBrush = new(System.Windows.Media.Color.FromRgb(239, 68, 68)); // Red default
    private readonly System.Drawing.Rectangle _screenBounds;
    private LocalVault? _vault;
    private LocalVault Vault => _vault ??= new LocalVault();
    private AppSettings _settings;
    private Rect _lastDimmingHole = new Rect(-9999, -9999, 0, 0);
    private RectangleGeometry? _cachedFullRectGeo;
    private int _lastLoupeCropX = -1;
    private int _lastLoupeCropY = -1;
    private Line[] _crosshairMainLines = Array.Empty<Line>();
    private Line[] _crosshairShadowLines = Array.Empty<Line>();
    private bool _crosshairsVisible;

    public SnippingWindow(
        bool isFullImmediate = false,
        bool isWindowMode = false,
        FollowUpAction selectionCompletion = FollowUpAction.None,
        System.Drawing.Rectangle? initialRegion = null)
    {
        InitializeComponent();

        _isFullImmediate = isFullImmediate;
        _isWindowMode = isWindowMode;
        _selectionCompletion = selectionCompletion;
        _settings = AppSettings.Current;

        // Tüm monitörleri kapsayacak sanal masaüstü sınırları (Her iki ekranda da seçim yapılabilmesi için)
        _screenBounds = Win32.GetVirtualScreenBounds();

        Left = _screenBounds.X;
        Top = _screenBounds.Y;
        Width = _screenBounds.Width;
        Height = _screenBounds.Height;

        FreezeScreen();

        if (initialRegion is { } previousRegion)
        {
            var localRegion = new Rect(
                previousRegion.X - _screenBounds.X,
                previousRegion.Y - _screenBounds.Y,
                previousRegion.Width,
                previousRegion.Height);
            localRegion.Intersect(new Rect(0, 0, Width, Height));
            if (!localRegion.IsEmpty && localRegion.Width > 20 && localRegion.Height > 20)
            {
                _selectedRect = localRegion;
                UpdateSelectionVisuals();
            }
        }

        byte dimAlpha = (byte)Math.Clamp((int)(_settings.DimmingOpacity * 255), 30, 240);
        DimmingPath.Fill = new SolidColorBrush(Color.FromArgb(dimAlpha, 0, 0, 0));
        if (!_settings.ShowCursorGuideBadge) CursorGuideBadge.Visibility = Visibility.Collapsed;
        ApplyCrosshairSettings();

        // Tembel Yükleme (Lazy Init): Yüzen Çubuk seçiliyse Radial Çark geometrilerini gereksiz hesaplama
        if (_settings.MenuStyle != "dock")
        {
            InitializeRadialMenuItems();
            BuildRadialWheel();
        }

        Loaded += SnippingWindow_Loaded;
    }

    private void SnippingWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isFullImmediate)
        {
            SelectCurrentMonitor();
        }
        else if (_selectedRect.Width > 20 && _selectedRect.Height > 20)
        {
            PositionToolbars();
        }
    }

    private void SelectCurrentMonitor()
    {
        // Fare imlecinin anlık bulunduğu monitörü bul ve SADECE O TEK MONİTÖRÜ seç (asla 2 monitör birleştirilmez)
        var mousePos = System.Windows.Forms.Cursor.Position;
        var screen = System.Windows.Forms.Screen.FromPoint(mousePos);
        var bounds = screen.Bounds;
        double localX = bounds.X - _screenBounds.X;
        double localY = bounds.Y - _screenBounds.Y;
        _selectedRect = new Rect(localX, localY, bounds.Width, bounds.Height);
        UpdateSelectionVisuals();
        PositionToolbars();
        RememberSelectedRegion();
        CompleteFollowUpAction();
    }

    private void RememberSelectedRegion()
    {
        if (_selectedRect.Width <= 20 || _selectedRect.Height <= 20) return;

        App.RememberCaptureRegion(new System.Drawing.Rectangle(
            (int)Math.Round(_screenBounds.X + _selectedRect.Left),
            (int)Math.Round(_screenBounds.Y + _selectedRect.Top),
            (int)Math.Round(_selectedRect.Width),
            (int)Math.Round(_selectedRect.Height)));
    }

    private void CompleteFollowUpAction()
    {
        if (_selectionCompletion == FollowUpAction.Record)
            BtnRecord_Click(this, new RoutedEventArgs());
        else if (_selectionCompletion == FollowUpAction.Pin)
            BtnPinScreen_Click(this, new RoutedEventArgs());
    }

    private void FreezeScreen()
    {
        // Tüm monitörlerin masaüstünü dondur
        _fullScreenBitmap = ScreenCaptureEngine.CaptureVirtualScreen();
        _fullScreenWpf = ToBitmapSource(_fullScreenBitmap);
        BackgroundImage.Source = _fullScreenWpf;
        UpdateDimming(new Rect(0, 0, 0, 0));
    }

    private void Window_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            Point pos = e.GetPosition(this);

            if (Resources["SelectionContextMenuKey"] is ContextMenu menu && menu.IsOpen)
            {
                menu.IsOpen = false;
            }

            if (IsToolbarHit(pos)) return;

            // Double-click anywhere when no region is selected: Select Current Monitor!
            if (e.ClickCount >= 2 && _selectedRect.Width <= 20)
            {
                SelectCurrentMonitor();
                return;
            }

            // Window mode: clicking on detected window instantly selects it
            if (_isWindowMode && _hoveredWindowRect.HasValue)
            {
                _selectedRect = _hoveredWindowRect.Value;
                _hoveredWindowRect = null;
                UpdateSelectionVisuals();
                PositionToolbars();
                RememberSelectedRegion();
                CompleteFollowUpAction();
                return;
            }

            // 0. Check if user clicked on any of the 8 resize grips (Photo 2)
            if (_selectedRect.Width > 15 && _selectedRect.Height > 15)
            {
                var grip = GetHitResizeGrip(pos);
                if (grip != ResizeGripType.None)
                {
                    _isResizingSelection = true;
                    _activeResizeGrip = grip;
                    _resizeStartPoint = pos;
                    _resizeStartRect = _selectedRect;
                    return;
                }
            }

            // 1. If selection exists and click is inside selection:
            if (_selectedRect.Width > 15 && _selectedRect.Height > 15 && _selectedRect.Contains(pos))
            {
                // Double-click inside active selection: Run user's configured DoubleClickAction (e.g. Copy & Close)
                if (e.ClickCount >= 2 && string.IsNullOrEmpty(_activeTool))
                {
                    ExecuteDoubleClickAction();
                    return;
                }

                // A) Step Pin tool
                if (_activeTool == "Pin")
                {
                    PlaceStepPin(pos);
                    return;
                }

                // B) Text tool
                if (_activeTool == "Text")
                {
                    PlaceTextBox(pos);
                    return;
                }

                // C) Other drawing tools (Pen, Line, Arrow, Rect, Highlight, Blur)
                if (!string.IsNullOrEmpty(_activeTool))
                {
                    if (_currentDrawingElement != null)
                    {
                        OverlayCanvas.Children.Remove(_currentDrawingElement);
                        _currentDrawingElement = null;
                    }

                    _isDrawing = true;
                    _drawStartPoint = pos;
                    CaptureMouse();
                    StartDrawingShape(pos);
                    return;
                }

                // D) No tool active: Move the selection box! (User request 3: "seçim kısmını taşıyabilelim")
                _isMovingSelection = true;
                _moveStartOffset = new Point(pos.X - _selectedRect.Left, pos.Y - _selectedRect.Top);
                Cursor = System.Windows.Input.Cursors.SizeAll;
                return;
            }

            // 2. Clicked outside selection: Start a new selection rectangle!
            _activeTool = null;
            ResetToolButtonHighlights();
            _startPoint = pos;
            _isSelecting = true;
            _selectedRect = new Rect(_startPoint, _startPoint);
            MagnifierLoupe.Visibility = Visibility.Visible;
            HideToolbars();
        }
    }

    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        Point pos = e.GetPosition(this);
        if (_selectedRect.Width > 20 && _selectedRect.Height > 20 && _selectedRect.Contains(pos))
        {
            if (Resources["SelectionContextMenuKey"] is ContextMenu menu)
            {
                menu.PlacementTarget = this;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                menu.IsOpen = true;
            }
        }
        else if (_selectedRect.Width > 20 && _selectedRect.Height > 20)
        {
            // Clicked outside selection: clear selection
            _selectedRect = new Rect(0, 0, 0, 0);
            UpdateSelectionVisuals();
        }
        else
        {
            // No selection active: right-click cancels snipping immediately
            Close();
        }
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        Point current = e.GetPosition(this);

        // A) If dragging the radial wheel menu (Photo 3)
        if (_isDraggingRadialWheel)
        {
            double curX = Canvas.GetLeft(RadialWheelContainer);
            double curY = Canvas.GetTop(RadialWheelContainer);
            if (double.IsNaN(curX)) curX = 100;
            if (double.IsNaN(curY)) curY = 100;

            double deltaX = current.X - _radialDragStart.X;
            double deltaY = current.Y - _radialDragStart.Y;

            double newX = Math.Clamp(curX + deltaX, 0, Width - 260);
            double newY = Math.Clamp(curY + deltaY, 0, Height - 260);

            Canvas.SetLeft(RadialWheelContainer, newX);
            Canvas.SetTop(RadialWheelContainer, newY);
            _radialDragStart = current;
            return;
        }

        // A2) If dragging floating dock
        if (_isDraggingDock)
        {
            double curX = Canvas.GetLeft(FloatingDockContainer);
            double curY = Canvas.GetTop(FloatingDockContainer);
            if (double.IsNaN(curX)) curX = 100;
            if (double.IsNaN(curY)) curY = 100;

            double deltaX = current.X - _dockDragStart.X;
            double deltaY = current.Y - _dockDragStart.Y;

            double newX = Math.Clamp(curX + deltaX, 0, Width - 100);
            double newY = Math.Clamp(curY + deltaY, 0, Height - 40);

            Canvas.SetLeft(FloatingDockContainer, newX);
            Canvas.SetTop(FloatingDockContainer, newY);
            _dockDragStart = current;
            return;
        }

        // B) If resizing selection box from 8 grips (Photo 2)
        if (_isResizingSelection)
        {
            double dx = current.X - _resizeStartPoint.X;
            double dy = current.Y - _resizeStartPoint.Y;

            double newLeft = _resizeStartRect.Left;
            double newTop = _resizeStartRect.Top;
            double newRight = _resizeStartRect.Right;
            double newBottom = _resizeStartRect.Bottom;

            const double minSize = 15;

            switch (_activeResizeGrip)
            {
                case ResizeGripType.TopLeft:
                    newLeft = Math.Min(_resizeStartRect.Right - minSize, _resizeStartRect.Left + dx);
                    newTop = Math.Min(_resizeStartRect.Bottom - minSize, _resizeStartRect.Top + dy);
                    break;
                case ResizeGripType.TopCenter:
                    newTop = Math.Min(_resizeStartRect.Bottom - minSize, _resizeStartRect.Top + dy);
                    break;
                case ResizeGripType.TopRight:
                    newRight = Math.Max(_resizeStartRect.Left + minSize, _resizeStartRect.Right + dx);
                    newTop = Math.Min(_resizeStartRect.Bottom - minSize, _resizeStartRect.Top + dy);
                    break;
                case ResizeGripType.MiddleLeft:
                    newLeft = Math.Min(_resizeStartRect.Right - minSize, _resizeStartRect.Left + dx);
                    break;
                case ResizeGripType.MiddleRight:
                    newRight = Math.Max(_resizeStartRect.Left + minSize, _resizeStartRect.Right + dx);
                    break;
                case ResizeGripType.BottomLeft:
                    newLeft = Math.Min(_resizeStartRect.Right - minSize, _resizeStartRect.Left + dx);
                    newBottom = Math.Max(_resizeStartRect.Top + minSize, _resizeStartRect.Bottom + dy);
                    break;
                case ResizeGripType.BottomCenter:
                    newBottom = Math.Max(_resizeStartRect.Top + minSize, _resizeStartRect.Bottom + dy);
                    break;
                case ResizeGripType.BottomRight:
                    newRight = Math.Max(_resizeStartRect.Left + minSize, _resizeStartRect.Right + dx);
                    newBottom = Math.Max(_resizeStartRect.Top + minSize, _resizeStartRect.Bottom + dy);
                    break;
            }

            newLeft = Math.Clamp(newLeft, 0, Width - minSize);
            newTop = Math.Clamp(newTop, 0, Height - minSize);
            newRight = Math.Clamp(newRight, newLeft + minSize, Width);
            newBottom = Math.Clamp(newBottom, newTop + minSize, Height);

            _selectedRect = new Rect(newLeft, newTop, newRight - newLeft, newBottom - newTop);
            UpdateSelectionVisuals();
            return;
        }

        // C) If actively drawing an annotation shape
        if (_isDrawing && _currentDrawingElement != null)
        {
            UpdateDrawingShape(current);
            return;
        }

        // D) If actively moving the selected region
        if (_isMovingSelection)
        {
            double newLeft = current.X - _moveStartOffset.X;
            double newTop = current.Y - _moveStartOffset.Y;

            // Clamp within screen bounds
            if (newLeft < 0) newLeft = 0;
            if (newTop < 0) newTop = 0;
            if (newLeft + _selectedRect.Width > Width) newLeft = Width - _selectedRect.Width;
            if (newTop + _selectedRect.Height > Height) newTop = Height - _selectedRect.Height;

            _selectedRect = new Rect(newLeft, newTop, _selectedRect.Width, _selectedRect.Height);
            UpdateSelectionVisuals();
            PositionToolbars();
            return;
        }

        // E) Check for grip hover cursor (Photo 2)
        if (_selectedRect.Width > 15 && _selectedRect.Height > 15 && !_isSelecting && !_isMovingSelection && !_isDrawing)
        {
            var hoverGrip = GetHitResizeGrip(current);
            if (hoverGrip != ResizeGripType.None)
            {
                Cursor = hoverGrip switch
                {
                    ResizeGripType.TopLeft or ResizeGripType.BottomRight => Cursors.SizeNWSE,
                    ResizeGripType.TopRight or ResizeGripType.BottomLeft => Cursors.SizeNESW,
                    ResizeGripType.TopCenter or ResizeGripType.BottomCenter => Cursors.SizeNS,
                    ResizeGripType.MiddleLeft or ResizeGripType.MiddleRight => Cursors.SizeWE,
                    _ => Cursors.Arrow
                };
                return;
            }
        }

        // F) Update cursor when hovering over active selection
        if (_selectedRect.Width > 15 && _selectedRect.Height > 15 && _selectedRect.Contains(current) && !_isSelecting)
        {
            if (IsToolbarHit(current))
            {
                Cursor = System.Windows.Input.Cursors.Arrow;
            }
            else if (string.IsNullOrEmpty(_activeTool))
            {
                Cursor = System.Windows.Input.Cursors.SizeAll;
            }
            else if (_activeTool == "Text")
            {
                Cursor = System.Windows.Input.Cursors.IBeam;
            }
            else
            {
                Cursor = System.Windows.Input.Cursors.Cross;
            }
        }
        else if (!_isSelecting)
        {
            Cursor = System.Windows.Input.Cursors.Arrow;
        }

        // 1. Update Fullscreen Split Crosshairs & Loupe
        UpdateCrosshairs(current);

        if (_selectedRect.Width <= 0 || _isSelecting)
        {
            // Update circular pixel magnifier
            MagnifierLoupe.Visibility = Visibility.Visible;
            UpdateLoupe(current);
        }
        else
        {
            MagnifierLoupe.Visibility = Visibility.Collapsed;
        }

        if (_isSelecting)
        {
            CursorGuideBadge.Visibility = Visibility.Collapsed;
            double x = Math.Min(_startPoint.X, current.X);
            double y = Math.Min(_startPoint.Y, current.Y);
            double w = Math.Abs(_startPoint.X - current.X);
            double h = Math.Abs(_startPoint.Y - current.Y);

            _selectedRect = new Rect(x, y, w, h);
            UpdateSelectionVisuals();
        }
        else if (_selectedRect.Width <= 0)
        {
            // Position follow-cursor guide badge only if magnifier is turned off in settings
            if (!_settings.ShowMagnifierLoupe)
            {
                double guideX = current.X + 16;
                double guideY = current.Y + 16;
                if (guideX + 140 > Width) guideX = current.X - 140;
                if (guideY + 30 > Height) guideY = current.Y - 30;

                Canvas.SetLeft(CursorGuideBadge, guideX);
                Canvas.SetTop(CursorGuideBadge, guideY);
                CursorGuideBadge.Visibility = Visibility.Visible;
            }
            else
            {
                CursorGuideBadge.Visibility = Visibility.Collapsed;
            }

            // Window detection highlight only if in window mode
            if (_isWindowMode && _settings.InteractiveWindowCapture)
            {
                var winRect = ScreenCaptureEngine.DetectWindowUnderCursor(
                    new System.Drawing.Point((int)(_screenBounds.X + current.X), (int)(_screenBounds.Y + current.Y)));

                if (winRect.HasValue)
                {
                    var r = winRect.Value;
                    var localRect = new Rect(r.X - _screenBounds.X, r.Y - _screenBounds.Y, r.Width, r.Height);
                    _hoveredWindowRect = localRect;
                    UpdateDimming(localRect);
                }
                else
                {
                    _hoveredWindowRect = null;
                    UpdateDimming(new Rect(0, 0, 0, 0));
                }
            }
            else
            {
                _hoveredWindowRect = null;
                UpdateDimming(new Rect(0, 0, 0, 0));
            }
        }
    }

    private void Window_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingRadialWheel)
        {
            _isDraggingRadialWheel = false;
            RadialCenterHub.ReleaseMouseCapture();
            return;
        }

        if (_isResizingSelection)
        {
            _isResizingSelection = false;
            _activeResizeGrip = ResizeGripType.None;
            UpdateSelectionVisuals();
            PositionToolbars();
            return;
        }

        if (_isMovingSelection)
        {
            _isMovingSelection = false;
            PositionToolbars();
            return;
        }

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        if (_isDrawing)
        {
            _isDrawing = false;
            if (_currentDrawingElement != null)
            {
                // Blur tool (Mosaic sub-selection as shown in 2nd photo)
                if (_activeTool == "Blur" && _currentDrawingElement is Rectangle preview)
                {
                    double left = Canvas.GetLeft(preview);
                    double top = Canvas.GetTop(preview);
                    double w = double.IsNaN(preview.Width) ? 0 : preview.Width;
                    double h = double.IsNaN(preview.Height) ? 0 : preview.Height;
                    OverlayCanvas.Children.Remove(preview);

                    if (w > 4 && h > 4)
                    {
                        var blurPatch = CreateMosaicPatch(new Rect(left, top, w, h));
                        if (blurPatch != null)
                        {
                            OverlayCanvas.Children.Add(blurPatch);
                            _undoStack.Push(blurPatch);
                        }
                    }
                }
                else
                {
                    _currentDrawingElement.IsHitTestVisible = true;
                    _undoStack.Push(_currentDrawingElement);
                }
                _currentDrawingElement = null;
            }
            return;
        }

        if (_isSelecting)
        {
            _isSelecting = false;
            SetCrosshairsVisibility(Visibility.Collapsed);
            MagnifierLoupe.Visibility = Visibility.Collapsed;
            CursorGuideBadge.Visibility = Visibility.Collapsed;

            if (_selectedRect.Width > 20 && _selectedRect.Height > 20)
            {
                UpdateSelectionVisuals();
                PositionToolbars();
                RememberSelectedRegion();
                CompleteFollowUpAction();
            }
            else if (e.ClickCount >= 2 && _selectionCompletion == FollowUpAction.None)
            {
                SelectCurrentMonitor();
            }
            else
            {
                CursorGuideBadge.Visibility = Visibility.Visible;
                TxtCursorGuide.Text = _selectionCompletion == FollowUpAction.None
                    ? "Sürükleyerek alan seçin · çift tık monitör"
                    : "Kayıt veya sabitleme için alanı sürükleyerek seçin";
            }
        }
    }

    private void UpdateSelectionVisuals()
    {
        UpdateDimming(_selectedRect);

        if (_selectedRect.Width > 0 && _selectedRect.Height > 0)
        {
            CursorGuideBadge.Visibility = Visibility.Collapsed;
            SelectionRectangle.Visibility = Visibility.Visible;
            SelectionRectangle.Width = _selectedRect.Width;
            SelectionRectangle.Height = _selectedRect.Height;
            Canvas.SetLeft(SelectionRectangle, _selectedRect.Left);
            Canvas.SetTop(SelectionRectangle, _selectedRect.Top);

            DimensionBadge.Visibility = Visibility.Visible;
            DimensionText.Text = $"{(int)_selectedRect.Width} × {(int)_selectedRect.Height}";
            if (TxtHubDimension != null) TxtHubDimension.Text = $"{(int)_selectedRect.Width} × {(int)_selectedRect.Height}";
            Canvas.SetLeft(DimensionBadge, _selectedRect.Left);
            Canvas.SetTop(DimensionBadge, Math.Max(4, _selectedRect.Top - 24));

            if (!_isSelecting)
            {
                PositionGrips();
            }
            else
            {
                GripsCanvas.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            SelectionRectangle.Visibility = Visibility.Collapsed;
            DimensionBadge.Visibility = Visibility.Collapsed;
            GripsCanvas.Visibility = Visibility.Collapsed;
            HideToolbars();
        }
    }

    private void PositionGrips()
    {
        if (!_settings.ShowResizeGrips)
        {
            GripsCanvas.Visibility = Visibility.Collapsed;
            return;
        }

        double l = _selectedRect.Left;
        double t = _selectedRect.Top;
        double r = _selectedRect.Right;
        double b = _selectedRect.Bottom;
        double cx = l + _selectedRect.Width / 2;
        double cy = t + _selectedRect.Height / 2;

        Canvas.SetLeft(GripTL, l - 4); Canvas.SetTop(GripTL, t - 4);
        Canvas.SetLeft(GripTC, cx - 4); Canvas.SetTop(GripTC, t - 4);
        Canvas.SetLeft(GripTR, r - 4); Canvas.SetTop(GripTR, t - 4);

        Canvas.SetLeft(GripML, l - 4); Canvas.SetTop(GripML, cy - 4);
        Canvas.SetLeft(GripMR, r - 4); Canvas.SetTop(GripMR, cy - 4);

        Canvas.SetLeft(GripBL, l - 4); Canvas.SetTop(GripBL, b - 4);
        Canvas.SetLeft(GripBC, cx - 4); Canvas.SetTop(GripBC, b - 4);
        Canvas.SetLeft(GripBR, r - 4); Canvas.SetTop(GripBR, b - 4);

        GripsCanvas.Visibility = Visibility.Visible;
    }

    private void HideToolbars()
    {
        RadialWheelContainer.Visibility = Visibility.Collapsed;
        FloatingDockContainer.Visibility = Visibility.Collapsed;
    }

    private void UpdateDimming(Rect hole)
    {
        // Değişiklik yoksa gereksiz WPF geometri tahsisatını (GC çöpünü) engelle
        if (hole == _lastDimmingHole) return;
        _lastDimmingHole = hole;

        _cachedFullRectGeo ??= new RectangleGeometry(new Rect(0, 0, Width, Height));
        if (_cachedFullRectGeo.Rect.Width != Width || _cachedFullRectGeo.Rect.Height != Height)
        {
            _cachedFullRectGeo = new RectangleGeometry(new Rect(0, 0, Width, Height));
        }

        if (hole.Width <= 0 || hole.Height <= 0)
        {
            DimmingPath.Data = _cachedFullRectGeo;
            return;
        }

        var holeGeo = new RectangleGeometry(hole);
        var combined = new CombinedGeometry(GeometryCombineMode.Exclude, _cachedFullRectGeo, holeGeo);
        DimmingPath.Data = combined;
    }

    /// <summary>
    /// Pencere açılışında kılavuz çizgisi fırça, stil ve kontrast katmanlarını bir kez oluşturup önbelleğe alır (sıfır GC tahsisatı).
    /// </summary>
    private void ApplyCrosshairSettings()
    {
        _crosshairMainLines = new[] { CrosshairHLeft, CrosshairHRight, CrosshairVTop, CrosshairVBottom };
        _crosshairShadowLines = new[] { CrosshairHLeftShadow, CrosshairHRightShadow, CrosshairVTopShadow, CrosshairVBottomShadow };

        Color mainColor;
        try
        {
            mainColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(_settings.CrosshairColor);
        }
        catch
        {
            mainColor = Color.FromRgb(0xE4, 0xE4, 0xE7);
        }

        var mainBrush = new SolidColorBrush(mainColor);
        mainBrush.Freeze();

        double luma = (0.299 * mainColor.R + 0.587 * mainColor.G + 0.114 * mainColor.B) / 255.0;
        var shadowBrush = new SolidColorBrush(luma > 0.45 ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(140, 255, 255, 255));
        shadowBrush.Freeze();

        DoubleCollection? dashArray = _settings.CrosshairStyle switch
        {
            "dashed" => new DoubleCollection { 6, 4 },
            "dotted" => new DoubleCollection { 1.5, 3 },
            "dashdot" => new DoubleCollection { 8, 3, 2, 3 },
            _ => null
        };
        dashArray?.Freeze();

        double thickness = Math.Clamp(_settings.CrosshairThickness, 0.5, 4.0);
        double opacity = Math.Clamp(_settings.CrosshairOpacity, 0.1, 1.0);

        System.Windows.Media.Brush? fadeH = null;
        System.Windows.Media.Brush? fadeV = null;
        if (_settings.CrosshairEdgeFade)
        {
            var stops = new GradientStopCollection
            {
                new GradientStop(Colors.Transparent, 0.0),
                new GradientStop(Colors.Black, 0.08),
                new GradientStop(Colors.Black, 0.92),
                new GradientStop(Colors.Transparent, 1.0)
            };
            var hMask = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0));
            hMask.Freeze();
            var vMask = new LinearGradientBrush(stops, new Point(0, 0), new Point(0, 1));
            vMask.Freeze();
            fadeH = hMask;
            fadeV = vMask;
        }

        for (int i = 0; i < 4; i++)
        {
            var line = _crosshairMainLines[i];
            line.Stroke = mainBrush;
            line.StrokeThickness = thickness;
            line.StrokeDashArray = dashArray;
            line.Opacity = opacity;
            line.OpacityMask = i < 2 ? fadeH : fadeV;

            var shadow = _crosshairShadowLines[i];
            shadow.Stroke = shadowBrush;
            shadow.StrokeThickness = thickness + 1.5;
            shadow.StrokeDashArray = dashArray;
            shadow.Opacity = opacity;
            shadow.OpacityMask = i < 2 ? fadeH : fadeV;
        }

        if (_settings.CrosshairSyncLoupe)
        {
            var loupeLines = new[] { LoupeCrossHLeft, LoupeCrossHRight, LoupeCrossVTop, LoupeCrossVBottom };
            foreach (var l in loupeLines)
            {
                l.Stroke = mainBrush;
                l.Opacity = Math.Max(0.55, opacity);
                l.StrokeDashArray = dashArray;
            }
        }

        SetCrosshairsVisibility(Visibility.Collapsed);
    }

    private void SetCrosshairsVisibility(Visibility vis)
    {
        bool show = vis == Visibility.Visible;
        if (_crosshairsVisible == show) return;
        _crosshairsVisible = show;

        foreach (var line in _crosshairMainLines) line.Visibility = vis;
        var shadowVis = (show && _settings.CrosshairContrastOutline) ? Visibility.Visible : Visibility.Collapsed;
        foreach (var shadow in _crosshairShadowLines) shadow.Visibility = shadowVis;
    }

    private void UpdateCrosshairs(Point current)
    {
        if (!_settings.ShowCrosshairLines)
        {
            SetCrosshairsVisibility(Visibility.Collapsed);
            return;
        }

        bool shouldShow = _settings.CrosshairDisplayMode switch
        {
            "before_drag" => !_isSelecting && _selectedRect.Width <= 0,
            "during_drag" => _isSelecting,
            _ => _selectedRect.Width <= 0 || _isSelecting
        };

        if (!shouldShow)
        {
            SetCrosshairsVisibility(Visibility.Collapsed);
            return;
        }

        double gap = Math.Clamp(_settings.CrosshairCenterGap, 0, 48);
        double leftEnd = Math.Max(0, current.X - gap);
        double rightStart = Math.Min(Width, current.X + gap);
        double topEnd = Math.Max(0, current.Y - gap);
        double bottomStart = Math.Min(Height, current.Y + gap);

        CrosshairHLeft.X1 = 0; CrosshairHLeft.Y1 = current.Y; CrosshairHLeft.X2 = leftEnd; CrosshairHLeft.Y2 = current.Y;
        CrosshairHRight.X1 = rightStart; CrosshairHRight.Y1 = current.Y; CrosshairHRight.X2 = Width; CrosshairHRight.Y2 = current.Y;
        CrosshairVTop.X1 = current.X; CrosshairVTop.Y1 = 0; CrosshairVTop.X2 = current.X; CrosshairVTop.Y2 = topEnd;
        CrosshairVBottom.X1 = current.X; CrosshairVBottom.Y1 = bottomStart; CrosshairVBottom.X2 = current.X; CrosshairVBottom.Y2 = Height;

        if (_settings.CrosshairContrastOutline)
        {
            CrosshairHLeftShadow.X1 = 0; CrosshairHLeftShadow.Y1 = current.Y; CrosshairHLeftShadow.X2 = leftEnd; CrosshairHLeftShadow.Y2 = current.Y;
            CrosshairHRightShadow.X1 = rightStart; CrosshairHRightShadow.Y1 = current.Y; CrosshairHRightShadow.X2 = Width; CrosshairHRightShadow.Y2 = current.Y;
            CrosshairVTopShadow.X1 = current.X; CrosshairVTopShadow.Y1 = 0; CrosshairVTopShadow.X2 = current.X; CrosshairVTopShadow.Y2 = topEnd;
            CrosshairVBottomShadow.X1 = current.X; CrosshairVBottomShadow.Y1 = bottomStart; CrosshairVBottomShadow.X2 = current.X; CrosshairVBottomShadow.Y2 = Height;
        }

        SetCrosshairsVisibility(Visibility.Visible);
    }

    private void UpdateLoupe(Point pos)
    {
        if (!_settings.ShowMagnifierLoupe)
        {
            MagnifierLoupe.Visibility = Visibility.Collapsed;
            return;
        }

        double loupeX = pos.X + 24;
        double loupeY = pos.Y + 24;

        if (loupeX + 155 > Width) loupeX = pos.X - 165;
        if (loupeY + 195 > Height) loupeY = pos.Y - 200;
        if (loupeX < 8) loupeX = 8;
        if (loupeY < 8) loupeY = 8;

        Canvas.SetLeft(MagnifierLoupe, loupeX);
        Canvas.SetTop(MagnifierLoupe, loupeY);

        int px = (int)Math.Clamp(pos.X, 0, _fullScreenBitmap.Width - 1);
        int py = (int)Math.Clamp(pos.Y, 0, _fullScreenBitmap.Height - 1);
        var color = _fullScreenBitmap.GetPixel(px, py);

        string hex = $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
        LoupeColorText.Text = hex;
        LoupeColorText.Visibility = _settings.LoupeShowHex ? Visibility.Visible : Visibility.Collapsed;
        LoupeCoordText.Text = $"({px}, {py})";
        LoupeCoordText.Visibility = _settings.LoupeShowCoord ? Visibility.Visible : Visibility.Collapsed;
        LoupeColorDot.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.Red, color.Green, color.Blue));

        try
        {
            int cropSize = 21;
            int srcX = Math.Clamp(px - cropSize / 2, 0, Math.Max(0, (int)_screenBounds.Width - cropSize));
            int srcY = Math.Clamp(py - cropSize / 2, 0, Math.Max(0, (int)_screenBounds.Height - cropSize));
            
            // Sıfır tahsisat: Piksel değişmedikçe her farenin 1px hareketinde yeni CroppedBitmap nesnesi üretme
            if (srcX != _lastLoupeCropX || srcY != _lastLoupeCropY)
            {
                _lastLoupeCropX = srcX;
                _lastLoupeCropY = srcY;
                var cropped = new CroppedBitmap(_fullScreenWpf, new Int32Rect(srcX, srcY, cropSize, cropSize));
                cropped.Freeze();
                LoupeImage.Source = cropped;
            }
        }
        catch { }
    }

    private void PositionToolbars()
    {
        _settings = AppSettings.Current;

        if (_settings.MenuStyle == "dock")
        {
            RadialWheelContainer.Visibility = Visibility.Collapsed;
            PositionFloatingDock();
        }
        else
        {
            FloatingDockContainer.Visibility = Visibility.Collapsed;
            if (_settings.RadialAutoShow)
            {
                PositionRadialWheel();
            }
            else
            {
                RadialWheelContainer.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void PositionFloatingDock()
    {
        RadialWheelContainer.Visibility = Visibility.Collapsed;

        if (_settings.MenuStyle != "dock" || _selectedRect.Width <= 20 || _selectedRect.Height <= 20)
        {
            FloatingDockContainer.Visibility = Visibility.Collapsed;
            return;
        }

        FloatingDockContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double dockWidth = FloatingDockContainer.DesiredSize.Width > 0 ? FloatingDockContainer.DesiredSize.Width : 380;
        double dockHeight = FloatingDockContainer.DesiredSize.Height > 0 ? FloatingDockContainer.DesiredSize.Height : 40;
        const double gap = 12;

        // Seçimin ait olduğu monitörün sınırlarını bul (Dock asla diğer ekrana fırlamasın)
        double selCenterX = _selectedRect.Left + _selectedRect.Width / 2.0;
        double selCenterY = _selectedRect.Top + _selectedRect.Height / 2.0;
        int virtualPtX = (int)(_screenBounds.X + selCenterX);
        int virtualPtY = (int)(_screenBounds.Y + selCenterY);

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(virtualPtX, virtualPtY));
        var bounds = screen.Bounds;

        double monLeft = bounds.Left - _screenBounds.X;
        double monTop = bounds.Top - _screenBounds.Y;
        double monRight = bounds.Right - _screenBounds.X;
        double monBottom = bounds.Bottom - _screenBounds.Y;

        // Center dock horizontally relative to the selection
        double dockX = _selectedRect.Left + (_selectedRect.Width - dockWidth) / 2.0;
        double dockY;

        bool isFullOrLarge = _selectedRect.Width >= 1000 && _selectedRect.Height >= 600;
        if (isFullOrLarge)
        {
            dockY = _selectedRect.Bottom - dockHeight - 24;
        }
        else
        {
            double spaceBottom = monBottom - _selectedRect.Bottom;
            double spaceTop = _selectedRect.Top - monTop;

            if (spaceBottom >= dockHeight + gap)
            {
                dockY = _selectedRect.Bottom + gap;
            }
            else if (spaceTop >= dockHeight + gap)
            {
                dockY = _selectedRect.Top - dockHeight - gap;
            }
            else
            {
                dockY = _selectedRect.Bottom - dockHeight - 8;
            }
        }

        dockX = Math.Clamp(dockX, monLeft + 10, monRight - dockWidth - 10);
        dockY = Math.Clamp(dockY, monTop + 10, monBottom - dockHeight - 10);

        Canvas.SetLeft(FloatingDockContainer, dockX);
        Canvas.SetTop(FloatingDockContainer, dockY);
        FloatingDockContainer.Visibility = Visibility.Visible;
    }

    private bool IsToolbarHit(Point p)
    {
        if (RadialWheelContainer.Visibility == Visibility.Visible)
        {
            double rwLeft = Canvas.GetLeft(RadialWheelContainer);
            double rwTop = Canvas.GetTop(RadialWheelContainer);
            var rwRect = new Rect(rwLeft, rwTop, 280, 280);
            if (rwRect.Contains(p)) return true;
        }

        if (FloatingDockContainer.Visibility == Visibility.Visible)
        {
            double dockLeft = Canvas.GetLeft(FloatingDockContainer);
            double dockTop = Canvas.GetTop(FloatingDockContainer);
            double dockW = FloatingDockContainer.ActualWidth > 0 ? FloatingDockContainer.ActualWidth : 380;
            double dockH = FloatingDockContainer.ActualHeight > 0 ? FloatingDockContainer.ActualHeight : 40;
            var dockRect = new Rect(dockLeft, dockTop, dockW, dockH);
            if (dockRect.Contains(p)) return true;
        }

        return false;
    }

    private void PositionRadialWheel()
    {
        FloatingDockContainer.Visibility = Visibility.Collapsed;

        if (_settings.MenuStyle == "dock" || !_settings.RadialAutoShow || _selectedRect.Width <= 20 || _selectedRect.Height <= 20)
        {
            RadialWheelContainer.Visibility = Visibility.Collapsed;
            return;
        }

        const double wheelSize = 280;
        const double gap = 16;

        // Determine which monitor contains the user's selection
        double selCenterX = _selectedRect.Left + _selectedRect.Width / 2.0;
        double selCenterY = _selectedRect.Top + _selectedRect.Height / 2.0;
        int virtualPtX = (int)(_screenBounds.X + selCenterX);
        int virtualPtY = (int)(_screenBounds.Y + selCenterY);

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(virtualPtX, virtualPtY));
        var bounds = screen.Bounds;

        double monLeft = bounds.Left - _screenBounds.X;
        double monTop = bounds.Top - _screenBounds.Y;
        double monRight = bounds.Right - _screenBounds.X;
        double monBottom = bounds.Bottom - _screenBounds.Y;

        // Center inside the selection rectangle if large / fullscreen monitor
        bool isFullOrLarge = _selectedRect.Width >= 1000 && _selectedRect.Height >= 600;
        if (isFullOrLarge)
        {
            double rwXFull = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
            double rwYFull = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
            Canvas.SetLeft(RadialWheelContainer, Math.Clamp(rwXFull, monLeft + 10, monRight - wheelSize - 10));
            Canvas.SetTop(RadialWheelContainer, Math.Clamp(rwYFull, monTop + 10, monBottom - wheelSize - 10));
            RadialWheelContainer.Visibility = Visibility.Visible;
            return;
        }

        // Calculate available space around selection strictly inside this monitor
        double spaceRight = monRight - _selectedRect.Right;
        double spaceLeft = _selectedRect.Left - monLeft;
        double spaceBottom = monBottom - _selectedRect.Bottom;
        double spaceTop = _selectedRect.Top - monTop;

        double rwX;
        double rwY;

        bool preferVertical = _selectedRect.Width >= _selectedRect.Height * 1.35;

        // Direction candidates (Right, Left, Bottom, Top based on selection shape & available space)
        if (preferVertical)
        {
            // Wide horizontal selection: prioritize Bottom, Top, Right, Left
            if (spaceBottom >= wheelSize + gap)
            {
                rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
                rwY = _selectedRect.Bottom + gap;
            }
            else if (spaceTop >= wheelSize + gap)
            {
                rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
                rwY = _selectedRect.Top - wheelSize - gap;
            }
            else if (spaceRight >= wheelSize + gap)
            {
                rwX = _selectedRect.Right + gap;
                rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
            }
            else if (spaceLeft >= wheelSize + gap)
            {
                rwX = _selectedRect.Left - wheelSize - gap;
                rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
            }
            else
            {
                GetBestPositionFallback(spaceRight, spaceLeft, spaceBottom, spaceTop, wheelSize, gap, out rwX, out rwY);
            }
        }
        else
        {
            // Normal or tall selection: prioritize Right, Left, Bottom, Top
            if (spaceRight >= wheelSize + gap)
            {
                rwX = _selectedRect.Right + gap;
                rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
            }
            else if (spaceLeft >= wheelSize + gap)
            {
                rwX = _selectedRect.Left - wheelSize - gap;
                rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
            }
            else if (spaceBottom >= wheelSize + gap)
            {
                rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
                rwY = _selectedRect.Bottom + gap;
            }
            else if (spaceTop >= wheelSize + gap)
            {
                rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
                rwY = _selectedRect.Top - wheelSize - gap;
            }
            else
            {
                GetBestPositionFallback(spaceRight, spaceLeft, spaceBottom, spaceTop, wheelSize, gap, out rwX, out rwY);
            }
        }

        // 2. Strict clamp within current monitor boundaries (never overflow to second monitor)
        const double pad = 8;
        double minX = monLeft + pad;
        double maxX = monRight - wheelSize - pad;
        double minY = monTop + pad;
        double maxY = monBottom - wheelSize - pad;

        if (maxX < minX) maxX = minX;
        if (maxY < minY) maxY = minY;

        rwX = Math.Clamp(rwX, minX, maxX);
        rwY = Math.Clamp(rwY, minY, maxY);

        Canvas.SetLeft(RadialWheelContainer, rwX);
        Canvas.SetTop(RadialWheelContainer, rwY);
        RadialWheelContainer.Visibility = Visibility.Visible;
    }

    private void GetBestPositionFallback(double spaceRight, double spaceLeft, double spaceBottom, double spaceTop, double wheelSize, double gap, out double rwX, out double rwY)
    {
        double maxSpace = Math.Max(Math.Max(spaceRight, spaceLeft), Math.Max(spaceBottom, spaceTop));
        if (maxSpace == spaceRight)
        {
            rwX = _selectedRect.Right + gap;
            rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
        }
        else if (maxSpace == spaceLeft)
        {
            rwX = _selectedRect.Left - wheelSize - gap;
            rwY = _selectedRect.Top + (_selectedRect.Height - wheelSize) / 2.0;
        }
        else if (maxSpace == spaceBottom)
        {
            rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
            rwY = _selectedRect.Bottom + gap;
        }
        else
        {
            rwX = _selectedRect.Left + (_selectedRect.Width - wheelSize) / 2.0;
            rwY = _selectedRect.Top - wheelSize - gap;
        }
    }

    private void BtnHubModeToggle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var nextMode = (_radialMode == RadialWheelMode.Actions) ? RadialWheelMode.Annotations : RadialWheelMode.Actions;
        SetRadialWheelMode(nextMode);
    }

    public void SetRadialWheelMode(RadialWheelMode mode)
    {
        _radialMode = mode;
        TxtHubMode.Text = mode switch
        {
            RadialWheelMode.Annotations => "🎨 Çizim",
            RadialWheelMode.MoreActions => "➕ Diğer",
            _ => "⚡ Eylemler"
        };
        TxtHubMode.Foreground = (mode == RadialWheelMode.Actions) 
            ? new SolidColorBrush(Color.FromRgb(165, 180, 252)) 
            : new SolidColorBrush(Color.FromRgb(244, 114, 182));

        InitializeRadialMenuItems();
        BuildRadialWheel();
        UpdateHubDefault();
    }

    private void SetActiveTool(string tool)
    {
        if (_activeTool == tool)
        {
            _activeTool = null;
            Cursor = Cursors.SizeAll;
        }
        else
        {
            _activeTool = tool;
            Cursor = (tool == "Text") ? Cursors.IBeam : Cursors.Cross;
        }

        BuildRadialWheel();
        UpdateHubDefault();
    }

    private void CycleColor()
    {
        // Red -> Blue -> Green -> Orange -> Purple -> Yellow
        if (_activeBrush.Color == Color.FromRgb(239, 68, 68))
            _activeBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        else if (_activeBrush.Color == Color.FromRgb(59, 130, 246))
            _activeBrush = new SolidColorBrush(Color.FromRgb(34, 197, 94));
        else if (_activeBrush.Color == Color.FromRgb(34, 197, 94))
            _activeBrush = new SolidColorBrush(Color.FromRgb(249, 115, 22));
        else if (_activeBrush.Color == Color.FromRgb(249, 115, 22))
            _activeBrush = new SolidColorBrush(Color.FromRgb(168, 85, 247));
        else if (_activeBrush.Color == Color.FromRgb(168, 85, 247))
            _activeBrush = new SolidColorBrush(Color.FromRgb(250, 204, 21));
        else
            _activeBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));

        InitializeRadialMenuItems();
        BuildRadialWheel();
        UpdateHubDefault();
    }

    private void UpdateHubDefault()
    {
        if (TxtHubDimension != null)
        {
            TxtHubDimension.Text = $"{(int)_selectedRect.Width} × {(int)_selectedRect.Height}";
        }
        if (TxtHubActionHint != null)
        {
            TxtHubActionHint.Text = string.IsNullOrEmpty(_activeTool) ? "piksel" : GetToolDisplayName(_activeTool);
            TxtHubActionHint.Foreground = new SolidColorBrush(Color.FromRgb(142, 142, 147));
        }
    }

    private static string GetToolDisplayName(string? tool) => tool switch
    {
        "Pen" => "Kalem",
        "Line" => "Çizgi",
        "Arrow" => "Ok",
        "Rect" => "Kutu",
        "Highlight" => "Vurgu",
        "Text" => "Metin",
        "Blur" => "Mozaik",
        "Pin" => "Adım",
        _ => "Seçim"
    };

    private void RadialCenterHub_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isDraggingRadialWheel = true;
            _radialDragStart = e.GetPosition(this);
            RadialCenterHub.CaptureMouse();
            e.Handled = true;
        }
    }

    private void ShowRadialHubFocus(RadialMenuItem item)
    {
        RadialHubDefault.Visibility = Visibility.Collapsed;
        RadialHubHover.Visibility = Visibility.Visible;
        TxtHubTitle.Text = item.Title;
        TxtHubSubtitle.Text = item.Subtitle;
    }

    private void HideRadialHubFocus()
    {
        RadialHubHover.Visibility = Visibility.Collapsed;
        RadialHubDefault.Visibility = Visibility.Visible;
        UpdateHubDefault();
    }

    private void InitializeRadialMenuItems()
    {
        _radialItems.Clear();

        bool isClassic = _settings.MenuStyle == "classic";

        if (isClassic)
        {
            if (_radialMode == RadialWheelMode.Actions)
            {
                _radialItems.Add(new RadialMenuItem { Title = "KOPYALA", Subtitle = "Pano (Ctrl+C)", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnCopy_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KAYDET", Subtitle = "Diske Kaydet", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnSave_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "ÇİZİM", Subtitle = "Çizim Modu", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetRadialWheelMode(RadialWheelMode.Annotations) });
                _radialItems.Add(new RadialMenuItem { Title = "DÜZENLE", Subtitle = "Görsel Editör", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnImageEditor_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "AI AÇIKLA", Subtitle = "Görsel Analiz", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnAiVision_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "OCR", Subtitle = "Metin Tanıma", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnOcr_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KAYIT", Subtitle = "Ekran Kaydı", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnRecord_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "İĞNELE", Subtitle = "Ekrana Sabitle", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnPinScreen_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "GÖLGE", Subtitle = "Doğal Gölge", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnShadow_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "YAZDIR", Subtitle = "Yazdır (Ctrl+P)", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnPrint_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "ARA", Subtitle = "Görsel Ara", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnSearch_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KAPAT", Subtitle = "Vazgeç (Esc)", AccentColor = Color.FromRgb(239, 68, 68), Action = () => BtnClose_Click(null!, null!) });
            }
            else
            {
                _radialItems.Add(new RadialMenuItem { Title = "KALEM", Subtitle = "Serbest", ToolTag = "Pen", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Pen") });
                _radialItems.Add(new RadialMenuItem { Title = "ÇİZGİ", Subtitle = "Düz Çizgi", ToolTag = "Line", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Line") });
                _radialItems.Add(new RadialMenuItem { Title = "OK", Subtitle = "Yön Oku", ToolTag = "Arrow", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Arrow") });
                _radialItems.Add(new RadialMenuItem { Title = "KUTU", Subtitle = "Dikdörtgen", ToolTag = "Rect", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Rect") });
                _radialItems.Add(new RadialMenuItem { Title = "VURGU", Subtitle = "Vurgulayıcı", ToolTag = "Highlight", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Highlight") });
                _radialItems.Add(new RadialMenuItem { Title = "METİN", Subtitle = "Yazı Ekle", ToolTag = "Text", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Text") });
                _radialItems.Add(new RadialMenuItem { Title = "MOZAİK", Subtitle = "Sansürle", ToolTag = "Blur", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Blur") });
                _radialItems.Add(new RadialMenuItem { Title = "ADIM", Subtitle = "Numara", ToolTag = "Pin", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Pin") });
                _radialItems.Add(new RadialMenuItem { Title = "RENK", Subtitle = "Renk Değiş", AccentColor = _activeBrush.Color, Action = CycleColor });
                _radialItems.Add(new RadialMenuItem { Title = "GERİ AL", Subtitle = "Geri Al", AccentColor = Color.FromRgb(142, 142, 147), Action = () => BtnUndo_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KOPYALA", Subtitle = "Pano (Ctrl+C)", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnCopy_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "EYLEMLER", Subtitle = "Ana Menü", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetRadialWheelMode(RadialWheelMode.Actions) });
            }
        }
        else // Zen Mode (6 Dilimli Sade Model)
        {
            if (_radialMode == RadialWheelMode.Actions)
            {
                _radialItems.Add(new RadialMenuItem { Title = "KOPYALA", Subtitle = "Pano (Ctrl+C)", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnCopy_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KAYDET", Subtitle = "Farklı Kaydet", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnSave_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "ÇİZİM", Subtitle = "Çizim Modu", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetRadialWheelMode(RadialWheelMode.Annotations) });
                _radialItems.Add(new RadialMenuItem { Title = "AI AÇIKLA", Subtitle = "Görsel Analiz", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnAiVision_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "İĞNELE", Subtitle = "Ekrana Sabitle", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnPinScreen_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "DİĞER...", Subtitle = "Ek Seçenekler", AccentColor = Color.FromRgb(142, 142, 147), Action = () => SetRadialWheelMode(RadialWheelMode.MoreActions) });
            }
            else if (_radialMode == RadialWheelMode.MoreActions)
            {
                _radialItems.Add(new RadialMenuItem { Title = "OCR", Subtitle = "Metin Tanıma", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnOcr_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "DÜZENLE", Subtitle = "Görsel Düzenleyici", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnImageEditor_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "KAYIT", Subtitle = "Ekran Kaydı", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnRecord_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "GÖLGE", Subtitle = "Doğal Gölge", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnShadow_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "YAZDIR", Subtitle = "Yazdır (Ctrl+P)", AccentColor = Color.FromRgb(59, 130, 246), Action = () => BtnPrint_Click(null!, null!) });
                _radialItems.Add(new RadialMenuItem { Title = "ANA MENÜ", Subtitle = "Geri Dön", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetRadialWheelMode(RadialWheelMode.Actions) });
            }
            else // Annotations (Drawing Tools - 6 Essential Tools)
            {
                _radialItems.Add(new RadialMenuItem { Title = "KALEM", Subtitle = "Serbest Çizim", ToolTag = "Pen", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Pen") });
                _radialItems.Add(new RadialMenuItem { Title = "OK", Subtitle = "Yön Oku", ToolTag = "Arrow", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Arrow") });
                _radialItems.Add(new RadialMenuItem { Title = "KUTU", Subtitle = "Dikdörtgen", ToolTag = "Rect", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Rect") });
                _radialItems.Add(new RadialMenuItem { Title = "VURGU", Subtitle = "Vurgulayıcı", ToolTag = "Highlight", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Highlight") });
                _radialItems.Add(new RadialMenuItem { Title = "MOZAİK", Subtitle = "Sansürle", ToolTag = "Blur", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Blur") });
                _radialItems.Add(new RadialMenuItem { Title = "METİN", Subtitle = "Metin Ekle", ToolTag = "Text", AccentColor = Color.FromRgb(59, 130, 246), Action = () => SetActiveTool("Text") });
            }
        }
    }

    private void BuildRadialWheel()
    {
        RadialWheelSlices.Children.Clear();

        double cx = 140;
        double cy = 140;
        double rInner = 48;
        double rOuter = 136;

        int count = _radialItems.Count;
        double angleStep = 360.0 / count;

        var idleBrush = new SolidColorBrush(Color.FromRgb(21, 21, 24)); // #151518
        var strokeBrush = new SolidColorBrush(Color.FromRgb(39, 39, 46)); // #27272E
        var hoverBrush = new SolidColorBrush(Color.FromRgb(34, 34, 39)); // #222227
        var hoverStroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)); // #3B82F6
        var activeBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59)); // #1E293B
        var activeStroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)); // #3B82F6

        for (int i = 0; i < count; i++)
        {
            var item = _radialItems[i];
            double startAngle = i * angleStep - 90;
            double endAngle = (i + 1) * angleStep - 90;

            bool isActiveTool = item.ToolTag != null && _activeTool == item.ToolTag;

            var geom = CreateSectorGeometry(new Point(cx, cy), rInner, rOuter, startAngle, endAngle);
            var path = new System.Windows.Shapes.Path
            {
                Data = geom,
                Fill = isActiveTool ? activeBrush : idleBrush,
                Stroke = isActiveTool ? activeStroke : strokeBrush,
                StrokeThickness = 1.0,
                Cursor = Cursors.Hand,
                Tag = item
            };

            double midAngleRad = (startAngle + endAngle) / 2.0 * Math.PI / 180.0;
            double midR = (rInner + rOuter) / 2.0;
            double lx = cx + midR * Math.Cos(midAngleRad);
            double ly = cy + midR * Math.Sin(midAngleRad);

            double lblSize = (count <= 6) ? 10.5 : 9.0;
            var lbl = new TextBlock
            {
                Text = item.Title,
                FontSize = lblSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = isActiveTool ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : new SolidColorBrush(Color.FromRgb(250, 250, 250)),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            lbl.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(lbl, lx - lbl.DesiredSize.Width / 2);
            Canvas.SetTop(lbl, ly - lbl.DesiredSize.Height / 2);

            path.MouseEnter += (s, e) =>
            {
                path.Fill = hoverBrush;
                path.Stroke = hoverStroke;
                lbl.Foreground = Brushes.White;
                ShowRadialHubFocus(item);
            };
            path.MouseLeave += (s, e) =>
            {
                path.Fill = isActiveTool ? activeBrush : idleBrush;
                path.Stroke = isActiveTool ? activeStroke : strokeBrush;
                lbl.Foreground = isActiveTool ? new SolidColorBrush(Color.FromRgb(96, 165, 250)) : new SolidColorBrush(Color.FromRgb(250, 250, 250));
                HideRadialHubFocus();
            };

            path.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                item.Action();
            };

            RadialWheelSlices.Children.Add(path);
            RadialWheelSlices.Children.Add(lbl);
        }
    }

    private static PathGeometry CreateSectorGeometry(Point center, double innerRadius, double outerRadius, double startAngleDeg, double endAngleDeg)
    {
        double startRad = startAngleDeg * Math.PI / 180.0;
        double endRad = endAngleDeg * Math.PI / 180.0;

        Point p1In = new Point(center.X + innerRadius * Math.Cos(startRad), center.Y + innerRadius * Math.Sin(startRad));
        Point p1Out = new Point(center.X + outerRadius * Math.Cos(startRad), center.Y + outerRadius * Math.Sin(startRad));
        Point p2Out = new Point(center.X + outerRadius * Math.Cos(endRad), center.Y + outerRadius * Math.Sin(endRad));
        Point p2In = new Point(center.X + innerRadius * Math.Cos(endRad), center.Y + innerRadius * Math.Sin(endRad));

        bool isLargeArc = Math.Abs(endAngleDeg - startAngleDeg) > 180.0;

        var figure = new PathFigure { StartPoint = p1In, IsClosed = true, IsFilled = true };
        figure.Segments.Add(new LineSegment(p1Out, true));
        figure.Segments.Add(new ArcSegment(p2Out, new Size(outerRadius, outerRadius), 0, isLargeArc, SweepDirection.Clockwise, true));
        figure.Segments.Add(new LineSegment(p2In, true));
        figure.Segments.Add(new ArcSegment(p1In, new Size(innerRadius, innerRadius), 0, isLargeArc, SweepDirection.Counterclockwise, true));

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private ResizeGripType GetHitResizeGrip(Point pos, double hitRadius = 14)
    {
        if (_selectedRect.Width <= 10 || _selectedRect.Height <= 10) return ResizeGripType.None;

        double l = _selectedRect.Left;
        double t = _selectedRect.Top;
        double r = _selectedRect.Right;
        double b = _selectedRect.Bottom;
        double cx = l + _selectedRect.Width / 2;
        double cy = t + _selectedRect.Height / 2;

        if (Distance(pos, new Point(l, t)) <= hitRadius) return ResizeGripType.TopLeft;
        if (Distance(pos, new Point(cx, t)) <= hitRadius) return ResizeGripType.TopCenter;
        if (Distance(pos, new Point(r, t)) <= hitRadius) return ResizeGripType.TopRight;
        if (Distance(pos, new Point(l, cy)) <= hitRadius) return ResizeGripType.MiddleLeft;
        if (Distance(pos, new Point(r, cy)) <= hitRadius) return ResizeGripType.MiddleRight;
        if (Distance(pos, new Point(l, b)) <= hitRadius) return ResizeGripType.BottomLeft;
        if (Distance(pos, new Point(cx, b)) <= hitRadius) return ResizeGripType.BottomCenter;
        if (Distance(pos, new Point(r, b)) <= hitRadius) return ResizeGripType.BottomRight;

        return ResizeGripType.None;
    }

    private static double Distance(Point p1, Point p2)
    {
        double dx = p1.X - p2.X;
        double dy = p1.Y - p2.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void PlaceStepPin(Point p)
    {
        var pin = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = _activeBrush,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5),
            Child = new TextBlock
            {
                Text = _stepPinCounter.ToString(),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        Canvas.SetLeft(pin, p.X - 12);
        Canvas.SetTop(pin, p.Y - 12);
        OverlayCanvas.Children.Add(pin);
        _undoStack.Push(pin);
        _stepPinCounter++;
    }

    private void PlaceTextBox(Point pos)
    {
        var tb = new TextBox
        {
            Background = new SolidColorBrush(Color.FromArgb(140, 15, 23, 42)),
            Foreground = _activeBrush,
            CaretBrush = Brushes.White,
            BorderBrush = _activeBrush,
            BorderThickness = new Thickness(1),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            MinWidth = 80,
            Padding = new Thickness(4, 2, 4, 2)
        };

        Canvas.SetLeft(tb, pos.X);
        Canvas.SetTop(tb, pos.Y);
        OverlayCanvas.Children.Add(tb);
        _undoStack.Push(tb);

        tb.Focus();
        tb.KeyDown += (s, ev) =>
        {
            if (ev.Key == Key.Enter && (Keyboard.Modifiers == ModifierKeys.None))
            {
                tb.BorderThickness = new Thickness(0);
                tb.Background = Brushes.Transparent;
                Keyboard.ClearFocus();
            }
        };
    }

    private void StartDrawingShape(Point pos)
    {
        switch (_activeTool)
        {
            case "Pen":
                var polyline = new Polyline
                {
                    Stroke = _activeBrush,
                    StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                polyline.Points.Add(pos);
                _currentDrawingElement = polyline;
                OverlayCanvas.Children.Add(polyline);
                break;

            case "Line":
                var line = new Line
                {
                    X1 = pos.X,
                    Y1 = pos.Y,
                    X2 = pos.X,
                    Y2 = pos.Y,
                    Stroke = _activeBrush,
                    StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _currentDrawingElement = line;
                OverlayCanvas.Children.Add(line);
                break;

            case "Arrow":
                var arrowPath = new System.Windows.Shapes.Path
                {
                    Stroke = _activeBrush,
                    Fill = _activeBrush,
                    StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _currentDrawingElement = arrowPath;
                OverlayCanvas.Children.Add(arrowPath);
                UpdateArrowPath(arrowPath, pos, pos);
                break;

            case "Rect":
                var rect = new Rectangle
                {
                    Stroke = _activeBrush,
                    StrokeThickness = 2.5,
                    RadiusX = 2,
                    RadiusY = 2,
                    Fill = Brushes.Transparent
                };
                Canvas.SetLeft(rect, pos.X);
                Canvas.SetTop(rect, pos.Y);
                _currentDrawingElement = rect;
                OverlayCanvas.Children.Add(rect);
                break;

            case "Highlight":
                var highlight = new Rectangle
                {
                    Fill = new SolidColorBrush(Color.FromArgb(100, _activeBrush.Color.R, _activeBrush.Color.G, _activeBrush.Color.B)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(highlight, pos.X);
                Canvas.SetTop(highlight, pos.Y);
                _currentDrawingElement = highlight;
                OverlayCanvas.Children.Add(highlight);
                break;

            case "Blur":
                var blurPreview = new Rectangle
                {
                    Stroke = Brushes.DeepPink,
                    StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 3, 2 },
                    Fill = new SolidColorBrush(Color.FromArgb(60, 244, 114, 182)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(blurPreview, pos.X);
                Canvas.SetTop(blurPreview, pos.Y);
                _currentDrawingElement = blurPreview;
                OverlayCanvas.Children.Add(blurPreview);
                break;
        }
    }

    private void UpdateDrawingShape(Point current)
    {
        double cx = Math.Clamp(current.X, _selectedRect.Left, _selectedRect.Right);
        double cy = Math.Clamp(current.Y, _selectedRect.Top, _selectedRect.Bottom);
        var clampedPoint = new Point(cx, cy);

        switch (_activeTool)
        {
            case "Pen":
                if (_currentDrawingElement is Polyline poly)
                {
                    poly.Points.Add(clampedPoint);
                }
                break;

            case "Line":
                if (_currentDrawingElement is Line line)
                {
                    line.X2 = clampedPoint.X;
                    line.Y2 = clampedPoint.Y;
                }
                break;

            case "Arrow":
                if (_currentDrawingElement is System.Windows.Shapes.Path arrow)
                {
                    UpdateArrowPath(arrow, _drawStartPoint, clampedPoint);
                }
                break;

            case "Rect":
            case "Highlight":
            case "Blur":
                if (_currentDrawingElement is FrameworkElement shape)
                {
                    double x = Math.Min(_drawStartPoint.X, clampedPoint.X);
                    double y = Math.Min(_drawStartPoint.Y, clampedPoint.Y);
                    double w = Math.Abs(_drawStartPoint.X - clampedPoint.X);
                    double h = Math.Abs(_drawStartPoint.Y - clampedPoint.Y);
                    shape.Width = Math.Max(1, w);
                    shape.Height = Math.Max(1, h);
                    Canvas.SetLeft(shape, x);
                    Canvas.SetTop(shape, y);
                }
                break;
        }
    }

    private static void UpdateArrowPath(System.Windows.Shapes.Path path, Point p1, Point p2)
    {
        var geometry = new PathGeometry();
        var figure = new PathFigure { StartPoint = p1, IsClosed = false };
        figure.Segments.Add(new LineSegment(p2, true));

        double theta = Math.Atan2(p1.Y - p2.Y, p1.X - p2.X);
        double headLength = 14;
        double headAngle = Math.PI / 6;

        var arrowP1 = new Point(
            p2.X + headLength * Math.Cos(theta - headAngle),
            p2.Y + headLength * Math.Sin(theta - headAngle));

        var arrowP2 = new Point(
            p2.X + headLength * Math.Cos(theta + headAngle),
            p2.Y + headLength * Math.Sin(theta + headAngle));

        var headFigure = new PathFigure { StartPoint = arrowP1, IsClosed = true, IsFilled = true };
        headFigure.Segments.Add(new LineSegment(p2, true));
        headFigure.Segments.Add(new LineSegment(arrowP2, true));

        geometry.Figures.Add(figure);
        geometry.Figures.Add(headFigure);
        path.Data = geometry;
    }

    private System.Windows.Controls.Image? CreateMosaicPatch(Rect r)
    {
        try
        {
            int rx = Math.Max(0, (int)r.Left);
            int ry = Math.Max(0, (int)r.Top);
            int rw = Math.Min((int)r.Width, _fullScreenBitmap.Width - rx);
            int rh = Math.Min((int)r.Height, _fullScreenBitmap.Height - ry);

            if (rw <= 4 || rh <= 4)
                return null;

            using var sub = new SKBitmap(rw, rh, _fullScreenBitmap.ColorType, _fullScreenBitmap.AlphaType);
            using (var canvas = new SKCanvas(sub))
            {
                var srcRect = new SKRect(rx, ry, rx + rw, ry + rh);
                var destRect = new SKRect(0, 0, rw, rh);
                canvas.DrawBitmap(_fullScreenBitmap, srcRect, destRect);
            }

            using var mosaic = ImagePipeline.ApplyMosaic(sub, new SKRect(0, 0, rw, rh), blockSize: 10);
            var src = ToBitmapSource(mosaic);

            var img = new System.Windows.Controls.Image
            {
                Source = src,
                Width = rw,
                Height = rh,
                Stretch = Stretch.Fill
            };
            Canvas.SetLeft(img, rx);
            Canvas.SetTop(img, ry);
            return img;
        }
        catch
        {
            return null;
        }
    }

    private void HighlightActiveToolButton(Button? activeBtn)
    {
        BuildRadialWheel();
    }

    private void ResetToolButtonHighlights()
    {
        _activeTool = null;
        BuildRadialWheel();
        UpdateDockToolButtons();
    }

    private SKBitmap GetProcessedBitmap()
    {
        // Temporarily hide UI overlays (wheel, grips, dashed rect, loupe)
        var oldRectVis = SelectionRectangle.Visibility;
        var oldGripVis = GripsCanvas.Visibility;
        var oldRadialVis = RadialWheelContainer.Visibility;
        var oldDockVis = FloatingDockContainer.Visibility;
        var oldDimVis = DimensionBadge.Visibility;
        var oldLoupeVis = MagnifierLoupe.Visibility;
        var oldGuideVis = CursorGuideBadge.Visibility;
        var hadCrosshairs = _crosshairsVisible;

        SelectionRectangle.Visibility = Visibility.Collapsed;
        GripsCanvas.Visibility = Visibility.Collapsed;
        RadialWheelContainer.Visibility = Visibility.Collapsed;
        FloatingDockContainer.Visibility = Visibility.Collapsed;
        DimensionBadge.Visibility = Visibility.Collapsed;
        MagnifierLoupe.Visibility = Visibility.Collapsed;
        CursorGuideBadge.Visibility = Visibility.Collapsed;
        SetCrosshairsVisibility(Visibility.Collapsed);

        int w = Math.Max(1, (int)_selectedRect.Width);
        int h = Math.Max(1, (int)_selectedRect.Height);

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new VisualBrush(RootGrid)
            {
                Viewbox = new Rect(_selectedRect.Left, _selectedRect.Top, w, h),
                ViewboxUnits = BrushMappingMode.Absolute
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);

        // Restore UI overlays
        SelectionRectangle.Visibility = oldRectVis;
        GripsCanvas.Visibility = oldGripVis;
        RadialWheelContainer.Visibility = oldRadialVis;
        FloatingDockContainer.Visibility = oldDockVis;
        DimensionBadge.Visibility = oldDimVis;
        MagnifierLoupe.Visibility = oldLoupeVis;
        CursorGuideBadge.Visibility = oldGuideVis;
        if (hadCrosshairs) SetCrosshairsVisibility(Visibility.Visible);

        var skBitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        rtb.CopyPixels(new Int32Rect(0, 0, w, h), skBitmap.GetPixels(), w * h * 4, w * 4);

        if (_applyShadow)
        {
            return ImagePipeline.AddDropShadow(skBitmap, blurRadius: 28f, cornerRadius: 16f);
        }

        return skBitmap;
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = GetProcessedBitmap();
        var wpfSrc = ToBitmapSource(bmp);
        Clipboard.SetImage(wpfSrc);

        // Yalnızca kullanıcı ayarlardan "Doğrudan Klasöre Kaydet"i açtıysa diske dosya yaz
        if (_settings.DestSaveDirect)
        {
            string dir = string.IsNullOrWhiteSpace(_settings.SaveDir)
                ? IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "WhoShot")
                : _settings.SaveDir;
            Directory.CreateDirectory(dir);
            string fullPath = IOPath.Combine(dir, $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            SaveToVault(bmp, fullPath);
        }

        // Floating Thumbnail card for instant Drag & Drop
        if (_settings.ShowFloatingThumbnail)
        {
            var thumb = new FloatingThumbnailWindow(bmp);
            thumb.Show();
        }

        Close();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = GetProcessedBitmap();

        var dlg = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png|JPEG Image (*.jpg)|*.jpg",
            FileName = $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}.png"
        };

        if (dlg.ShowDialog() == true)
        {
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(dlg.FileName, data.ToArray());

            SaveToVault(bmp, dlg.FileName);
            Close();
        }
    }

    private void MenuDirectSave_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = GetProcessedBitmap();
        string dir = _settings.SaveDir;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        string ext = _settings.FileFormat.ToLower() switch
        {
            "jpg" or "jpeg" => "jpg",
            "webp" => "webp",
            _ => "png"
        };

        string filename;
        string fullPath;

        if (_settings.EnableImageOptimizer)
        {
            var opt = WhoShot.Core.Storage.ImageOptimizerService.Optimize(
                bmp, 
                true, 
                _settings.OptimizerFormatMode, 
                _settings.OptimizerMaxDimension, 
                _settings.OptimizerQuality);

            string optExt = opt.Extension.TrimStart('.');
            filename = $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}.{optExt}";
            fullPath = System.IO.Path.Combine(dir, filename);
            File.WriteAllBytes(fullPath, opt.Data);
        }
        else
        {
            filename = $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";
            fullPath = System.IO.Path.Combine(dir, filename);

            using var img = SKImage.FromBitmap(bmp);
            var skFormat = ext switch
            {
                "jpg" => SKEncodedImageFormat.Jpeg,
                "webp" => SKEncodedImageFormat.Webp,
                _ => SKEncodedImageFormat.Png
            };
            using var data = img.Encode(skFormat, _settings.JpegQuality);
            File.WriteAllBytes(fullPath, data.ToArray());
        }

        SaveToVault(bmp, fullPath);

        if (_settings.DestClipboard)
        {
            Clipboard.SetImage(ToBitmapSource(bmp));
        }

        if (_settings.ShowFloatingThumbnail)
        {
            var thumb = new FloatingThumbnailWindow(bmp);
            thumb.Show();
        }

        Close();
    }

    private void BtnRecord_Click(object sender, RoutedEventArgs e)
    {
        var cropRect = new System.Drawing.Rectangle(
            (int)(_screenBounds.X + _selectedRect.Left),
            (int)(_screenBounds.Y + _selectedRect.Top),
            (int)_selectedRect.Width,
            (int)_selectedRect.Height);

        Close();

        var controlBar = new RecordingControlBar(cropRect);
        controlBar.Show();
        controlBar.Activate();
    }

    private void BtnPinScreen_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = GetProcessedBitmap();
        var wpfSrc = ToBitmapSource(bmp);
        Close();

        var pinWin = new PinnedWindow(wpfSrc);
        pinWin.Left = _screenBounds.X + _selectedRect.Left;
        pinWin.Top = _screenBounds.Y + _selectedRect.Top;
        pinWin.Show();
    }

    private async void BtnOcr_Click(object sender, RoutedEventArgs e)
    {
        TxtHubSubtitle.Text = "⏳ Metin okunuyor...";
        Cursor = System.Windows.Input.Cursors.Wait;
        using var bmp = GetProcessedBitmap();
        string text = await WindowsOcrService.RecognizeTextAsync(bmp);
        Cursor = System.Windows.Input.Cursors.Arrow;

        if (string.IsNullOrWhiteSpace(text))
        {
            MessageBox.Show("Görselde okunabilir metin bulunamadı.", "WhoShot OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else if (text.StartsWith("OCR Hatası:", StringComparison.OrdinalIgnoreCase) || 
                 text.StartsWith("OCR Error:", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(text, "WhoShot OCR Hatası", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            Clipboard.SetText(text);
            MessageBox.Show($"Metin panoya kopyalandı:\n\n{text}", "WhoShot OCR", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        Close();
    }

    private void MenuMacMockup_Click(object sender, RoutedEventArgs e)
    {
        using var rawBmp = GetProcessedBitmap();
        using var mockupBmp = ImagePipeline.AddMacWindowMockup(rawBmp, "WhoShot");
        using var shadowed = ImagePipeline.AddDropShadow(mockupBmp, blurRadius: 28f, cornerRadius: 14f);

        var wpfSrc = ToBitmapSource(shadowed);
        Clipboard.SetImage(wpfSrc);

        string dir = _settings.SaveDir;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, $"WhoShot_Mockup_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        using var img = SKImage.FromBitmap(shadowed);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        SaveToVault(shadowed, path);

        MessageBox.Show($"macOS Pencere Mockup görseli oluşturuldu ve panoya kopyalandı!\n\nDosya: {path}", "WhoShot Mockup Stüdyosu", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }

    private void MenuMeshCanvas_Click(object sender, RoutedEventArgs e)
    {
        using var rawBmp = GetProcessedBitmap();
        using var meshBmp = ImagePipeline.AddSocialMockupCanvas(rawBmp, theme: "purple_mesh", padding: 50, includeWindowFrame: true);

        var wpfSrc = ToBitmapSource(meshBmp);
        Clipboard.SetImage(wpfSrc);

        string dir = _settings.SaveDir;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, $"WhoShot_SocialCanvas_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        using var img = SKImage.FromBitmap(meshBmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        SaveToVault(meshBmp, path);

        MessageBox.Show($"Genişletilmiş tuval oluşturuldu ve panoya kopyalandı!\n\nDosya: {path}", "WhoShot Tuval", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }

    private async void MenuAutoPiiRedact_Click(object sender, RoutedEventArgs e)
    {
        using var rawBmp = GetProcessedBitmap();
        var (_, wordBoxes, lineBoxes) = await WindowsOcrService.RecognizeDetailedAsync(rawBmp);

        var (redactedBmp, count) = ImagePipeline.RedactSensitiveData(rawBmp, wordBoxes, lineBoxes, aggressiveMode: false);
        if (count == 0)
        {
            redactedBmp.Dispose();
            var aggResult = ImagePipeline.RedactSensitiveData(rawBmp, wordBoxes, lineBoxes, aggressiveMode: true);
            redactedBmp = aggResult.ResultBitmap;
            count = aggResult.RedactedCount;
        }

        using (redactedBmp)
        {
            var wpfSrc = ToBitmapSource(redactedBmp);
            Clipboard.SetImage(wpfSrc);

            string dir = _settings.SaveDir;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, $"WhoShot_Redacted_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            using var img = SKImage.FromBitmap(redactedBmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, data.ToArray());
            SaveToVault(redactedBmp, path);

            if (count > 0)
            {
                MessageBox.Show($"Güvenlik Sansürü Tamamlandı!\n\nTespit edilen ve sansürlenen hassas alan sayısı: {count}\nGörsel panoya kopyalandı ve kaydedildi.", "WhoShot PII Sansür Motoru", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("Görselde tespit edilecek metin veya hassas alan bulunamadı. Görsel panoya kopyalandı.", "WhoShot PII Sansür Motoru", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        Close();
    }

    private void MenuColorPalette_Click(object sender, RoutedEventArgs e)
    {
        using var rawBmp = GetProcessedBitmap();
        var palette = ImagePipeline.ExtractColorPalette(rawBmp, count: 6);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("/* WhoShot Canlı Renk Paleti */");
        for (int i = 0; i < palette.Count; i++)
        {
            sb.AppendLine($"--color-{i + 1}: {palette[i]};");
        }
        sb.AppendLine();
        sb.AppendLine("Renkler (HEX): " + string.Join(", ", palette));

        string text = sb.ToString();
        Clipboard.SetText(text);

        MessageBox.Show($"Renk Paleti Çıkarıldı ve Panoya Kopyalandı:\n\n{string.Join("  |  ", palette)}", "WhoShot Renk Paleti", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }

    private void MenuAiCode_Click(object sender, RoutedEventArgs e)
    {
        var bmp = GetProcessedBitmap();
        Close();

        var aiWin = new AiResultWindow();
        aiWin.StartAnalysis(bmp, b => GroqVisionService.ExtractCodeFromScreenAsync(b), "WhoShot AI Kod & Syntax Çıkarıcı");
        aiWin.Show();
    }

    private bool ConfirmExternalAiTransfer()
    {
        if (string.IsNullOrWhiteSpace(_settings.AIApiKey))
        {
            MessageBox.Show(
                "Harici Görsel Analiz (AI) için API anahtarı tanımlanmamış. Hiçbir veri cihazınızdan gönderilmedi.\n\nAyarlar > AI & Analiz sekmesinden anahtar tanımlayabilir veya cihaz içi 'OCR' özelliğini kullanabilirsiniz.",
                "Gizlilik & Bağlantı Durumu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        if (_settings.AiRequireConfirmation)
        {
            var res = MessageBox.Show(
                "Bu ekran görüntüsü cihazınızdan çıkarak harici Görsel Analiz servisine gönderilecektir.\n(Tamamen cihazda işlem yapmak için 'OCR' butonunu kullanabilirsiniz.)\n\nGörsel gönderilsin mi?",
                "Veri Gönderim Onayı",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return false;
        }
        return true;
    }

    private void BtnAiVision_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmExternalAiTransfer()) return;
        var bmp = GetProcessedBitmap();
        Close();

        var aiWin = new AiResultWindow();
        aiWin.StartAnalysis(bmp, b => GroqVisionService.ExplainScreenAsync(b), "Görsel Analiz");
        aiWin.Show();
    }

    private void MenuAiTranslate_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmExternalAiTransfer()) return;
        var bmp = GetProcessedBitmap();
        Close();

        var aiWin = new AiResultWindow();
        aiWin.StartAnalysis(bmp, b => GroqVisionService.TranslateScreenTextAsync(b, "Türkçe"), "Metin Çevirisi (Türkçe)");
        aiWin.Show();
    }

    private void MenuAiTable_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmExternalAiTransfer()) return;
        var bmp = GetProcessedBitmap();
        Close();

        var aiWin = new AiResultWindow();
        aiWin.StartAnalysis(bmp, b => GroqVisionService.ExtractTableAsync(b), "Tablo Verisi Çıkarıcı");
        aiWin.Show();
    }

    private void MenuPresetBugReport_Click(object sender, RoutedEventArgs e)
    {
        _applyShadow = false;
        MenuAutoPiiRedact_Click(sender, e);
        BtnCopy_Click(sender, e);
    }

    private void MenuPresetShareable_Click(object sender, RoutedEventArgs e)
    {
        _applyShadow = true;
        BtnCopy_Click(sender, e);
    }

    private async void MenuPresetDocument_Click(object sender, RoutedEventArgs e)
    {
        _applyShadow = false;
        using var bmp = GetProcessedBitmap();
        string? ocrText = null;
        try
        {
            string text = await WindowsOcrService.RecognizeTextAsync(bmp);
            if (!string.IsNullOrWhiteSpace(text) &&
                !text.StartsWith("OCR Hatası:", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("OCR Error:", StringComparison.OrdinalIgnoreCase))
            {
                ocrText = text;
                Clipboard.SetText(ocrText);
            }
        }
        catch { }

        string saveDir = string.IsNullOrWhiteSpace(_settings.SaveDir)
            ? IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "WhoShot")
            : _settings.SaveDir;
        Directory.CreateDirectory(saveDir);
        string filePath = IOPath.Combine(saveDir, $"WhoShot_Doc_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100))
        using (var fs = File.OpenWrite(filePath))
        {
            data.SaveTo(fs);
        }
        try { new WhoShot.Core.Storage.LocalVault().AddEntry(filePath, bmp.Width, bmp.Height, ocrText); } catch { }
        Close();
    }

    private void BtnShadow_Click(object sender, RoutedEventArgs e)
    {
        _applyShadow = !_applyShadow;
        BuildRadialWheel();
    }

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tool)
        {
            if (_activeTool == tool)
            {
                // Clicking active tool again toggles it off -> returns to selection moving mode!
                _activeTool = null;
                ResetToolButtonHighlights();
                Cursor = System.Windows.Input.Cursors.SizeAll;
                return;
            }

            _activeTool = tool;
            HighlightActiveToolButton(btn);
            Cursor = (tool == "Text") ? System.Windows.Input.Cursors.IBeam : System.Windows.Input.Cursors.Cross;
        }
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://www.google.com/searchbyimage") { UseShellExecute = true });
        }
        catch { }
    }

    private void BtnPrint_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() == true)
        {
            using var bmp = GetProcessedBitmap();
            var img = new System.Windows.Controls.Image { Source = ToBitmapSource(bmp) };
            dlg.PrintVisual(img, "WhoShot Screenshot");
        }
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_undoStack.Count > 0)
        {
            var elem = _undoStack.Pop();
            OverlayCanvas.Children.Remove(elem);
            if (elem is Border && _stepPinCounter > 1)
            {
                _stepPinCounter--;
            }
        }
    }

    private void BtnColor_Click(object sender, RoutedEventArgs e)
    {
        CycleColor();
    }

    private void SaveToVault(SKBitmap bmp, string? savePath)
    {
        // Kullanıcı dosyayı kaydetmeyi açıkça seçmediyse (örn. sadece panoya kopyaladıysa) diske asla dosya yazma
        if (string.IsNullOrEmpty(savePath)) return;

        try
        {
            var copy = bmp.Copy();
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    string? dir = IOPath.GetDirectoryName(savePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    if (!File.Exists(savePath))
                    {
                        using var img = SKImage.FromBitmap(copy);
                        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(savePath, data.ToArray());
                    }

                    Vault.AddEntry(savePath, copy.Width, copy.Height);
                }
                catch { }
                finally
                {
                    copy.Dispose();
                }
            });
        }
        catch { }
    }

    private void BtnImageEditor_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = GetProcessedBitmap();
        var studio = new ImageEditorWindow(bmp);
        studio.Show();
        Close();
    }

    private void ExecuteDoubleClickAction()
    {
        switch (_settings.DoubleClickAction?.ToLowerInvariant())
        {
            case "save":
                BtnSave_Click(this, new RoutedEventArgs());
                break;
            case "editor":
                BtnImageEditor_Click(this, new RoutedEventArgs());
                break;
            case "close":
                Close();
                break;
            case "copy":
            default:
                BtnCopy_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Space || e.Key == Key.F || (e.Key == Key.Enter && _selectedRect.Width <= 0))
        {
            // Fullscreen capture on Space, F or Enter (Current Active Monitor)
            SelectCurrentMonitor();
        }
        else if (e.Key == Key.W)
        {
            _isWindowMode = !_isWindowMode;
            if (!_isWindowMode)
            {
                _hoveredWindowRect = null;
                UpdateDimming(new Rect(0, 0, 0, 0));
            }
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) BtnCopy_Click(this, new RoutedEventArgs());
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) BtnSave_Click(this, new RoutedEventArgs());
        else if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control) BtnImageEditor_Click(this, new RoutedEventArgs());
        else if (e.Key == Key.T && Keyboard.Modifiers == ModifierKeys.Control) BtnOcr_Click(this, new RoutedEventArgs());
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) BtnUndo_Click(this, new RoutedEventArgs());
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        try
        {
            _fullScreenBitmap?.Dispose();
            BackgroundImage.Source = null;
            _fullScreenWpf = null!;
        }
        catch { }

        MemoryOptimizer.TrimMemoryDebounced(600);
    }

    private static BitmapSource ToBitmapSource(SKBitmap bitmap) => WpfImageExtensions.ToBitmapSource(bitmap);

    // ==========================================
    // FLOATING DOCK HANDLERS
    // ==========================================
    private void FloatingDockContainer_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && e.OriginalSource == FloatingDockContainer)
        {
            _isDraggingDock = true;
            _dockDragStart = e.GetPosition(this);
            FloatingDockContainer.CaptureMouse();
            e.Handled = true;
        }
    }

    private void DockBtnDraw_Click(object sender, RoutedEventArgs e)
    {
        DockActionsPanel.Visibility = Visibility.Collapsed;
        DockDrawPanel.Visibility = Visibility.Visible;
        SetActiveTool("Pen");
        UpdateDockToolButtons();
    }

    private void DockDrawDone_Click(object sender, RoutedEventArgs e)
    {
        _activeTool = null;
        Cursor = Cursors.SizeAll;
        DockDrawPanel.Visibility = Visibility.Collapsed;
        DockActionsPanel.Visibility = Visibility.Visible;
        UpdateDockToolButtons();
    }

    private void DockTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tool)
        {
            SetActiveTool(tool);
            UpdateDockToolButtons();
        }
    }

    private void UpdateDockToolButtons()
    {
        var toolButtons = new[] { DockDrawPen, DockDrawArrow, DockDrawRect, DockDrawHighlight, DockDrawBlur, DockDrawText };
        foreach (var b in toolButtons)
        {
            if (b != null)
            {
                bool isSel = (string)b.Tag == _activeTool;
                b.Background = isSel ? new SolidColorBrush(Color.FromArgb(200, 79, 70, 229)) : Brushes.Transparent;
            }
        }
    }

    private void DockColor_Click(object sender, RoutedEventArgs e)
    {
        CycleColor();
        DockColorDot.Fill = _activeBrush;
    }

    private void DockBtnMore_Click(object sender, RoutedEventArgs e)
    {
        SelectionRectangle.ContextMenu = (ContextMenu)Resources["SelectionContextMenuKey"];
        SelectionRectangle.ContextMenu.PlacementTarget = DockBtnMore;
        SelectionRectangle.ContextMenu.IsOpen = true;
    }

    private void DockBtnSwitchStyle_Click(object sender, RoutedEventArgs e)
    {
        _settings.MenuStyle = "zen";
        _settings.Save();
        FloatingDockContainer.Visibility = Visibility.Collapsed;
        if (_radialItems.Count == 0)
        {
            InitializeRadialMenuItems();
            BuildRadialWheel();
        }
        PositionToolbars();
    }

    private void BtnHubSwitchToDock_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _settings.MenuStyle = "dock";
        _settings.Save();
        RadialWheelContainer.Visibility = Visibility.Collapsed;
        PositionToolbars();
    }
}
