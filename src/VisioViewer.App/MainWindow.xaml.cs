using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using VisioViewer.Core;

namespace VisioViewer.App;

public partial class MainWindow : Window
{
    private const double MinZoom = 0.02;
    private const double MaxZoom = 32;
    private const double ZoomStep = 1.2;
    private const int MaxCachedBitmaps = 4;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "VisioViewer", "view-" + Environment.ProcessId);
    private readonly List<PageView> _pages = [];
    private readonly LinkedList<PageView> _renderedLru = new();
    private readonly DispatcherTimer _renderTimer;
    private readonly string? _initialFile;

    private PdfRenderer? _pdf;
    private ConversionResult? _result;
    private string? _sourcePath;
    private int _documentVersion;
    private bool _busy;
    private bool _syncingSelection;

    public MainWindow(string? initialFile)
    {
        InitializeComponent();
        _initialFile = initialFile;

        // Re-render (sharper) shortly after the user stops zooming.
        _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _renderTimer.Tick += (_, _) =>
        {
            _renderTimer.Stop();
            if (CurrentPage is { } page) _ = EnsureResolutionAsync(page);
        };

        Loaded += async (_, _) =>
        {
            CleanupStaleTempDirs();
            if (!string.IsNullOrEmpty(_initialFile))
                await OpenFileAsync(_initialFile);
        };
        Closed += (_, _) =>
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { /* still locked; cleaned next start */ }
        };
    }

    private PageView? CurrentPage => (PagesTab.SelectedItem as TabItem)?.Tag as PageView;

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    // ------------------------------------------------------------------ opening

    private async Task OpenFileAsync(string path)
    {
        if (_busy) return;
        if (!File.Exists(path))
        {
            MessageBox.Show(this, $"A fájl nem található:\n{path}", "Hiba", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        SetBusy(true, $"Konvertálás folyamatban: {Path.GetFileName(path)}…");
        try
        {
            var converter = ConverterFactory.Create(SelectedEngine);
            BusyText.Text = $"Konvertálás ({converter.Name}): {Path.GetFileName(path)}…";

            Directory.CreateDirectory(_tempDir);
            var pdfPath = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".pdf");

            var sw = Stopwatch.StartNew();
            var result = await converter.ConvertToPdfAsync(path, pdfPath);
            var pdf = await PdfRenderer.LoadAsync(result.PdfPath);
            sw.Stop();

            if (pdf.PageCount == 0)
                throw new InvalidOperationException("A rajz nem tartalmaz megjeleníthető oldalt.");

            ShowDocument(path, result, pdf);
            StatusText.Text = $"{Path.GetFileName(path)} – {pdf.PageCount} oldal – konvertálta: {result.ConverterName} ({sw.Elapsed.TotalSeconds:0.0} mp)";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Hiba a megnyitás során.";
            MessageBox.Show(this, ex.Message, "Nem sikerült megnyitni a fájlt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowDocument(string sourcePath, ConversionResult result, PdfRenderer pdf)
    {
        _documentVersion++;
        _renderedLru.Clear();
        _pages.Clear();
        PagesTab.Items.Clear();
        PageCombo.Items.Clear();

        var oldPdf = _result?.PdfPath;
        _pdf = pdf;
        _result = result;
        _sourcePath = sourcePath;
        if (oldPdf is not null) { try { File.Delete(oldPdf); } catch { /* may still be open */ } }

        var names = result.PageNames is { } n && n.Count == pdf.PageCount ? n : null;
        for (var i = 0; i < pdf.PageCount; i++)
        {
            var name = string.IsNullOrWhiteSpace(names?[i]) ? $"{i + 1}. oldal" : names![i];
            var view = new PageView(i, name, pdf.GetPageSize(i));
            HookPageEvents(view);
            _pages.Add(view);
            PagesTab.Items.Add(view.Tab);
            PageCombo.Items.Add(view);
        }

        Title = $"{Path.GetFileName(sourcePath)} – Visio Viewer";
        HintText.Visibility = Visibility.Collapsed;
        PagesTab.Visibility = Visibility.Visible;
        ExportButton.IsEnabled = true;
        PageCombo.IsEnabled = true;
        PagesTab.SelectedIndex = 0;
        UpdateNavigation();
    }

    // ------------------------------------------------------------------ page display & rendering

    private void HookPageEvents(PageView view)
    {
        view.Scroller.SizeChanged += (_, _) =>
        {
            if (view == CurrentPage && view.Mode != ZoomMode.Custom) ApplyZoomMode(view);
        };
        view.Scroller.PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            var factor = e.Delta > 0 ? ZoomStep : 1 / ZoomStep;
            ZoomAt(view, view.Zoom * factor, e.GetPosition(view.Scroller));
            e.Handled = true;
        };

        // Drag with the left mouse button to pan.
        view.Paper.MouseLeftButtonDown += (_, e) =>
        {
            view.IsPanning = true;
            view.PanStart = e.GetPosition(view.Scroller);
            view.PanStartOffset = new Point(view.Scroller.HorizontalOffset, view.Scroller.VerticalOffset);
            view.Paper.CaptureMouse();
            view.Paper.Cursor = Cursors.SizeAll;
            e.Handled = true;
        };
        view.Paper.MouseMove += (_, e) =>
        {
            if (!view.IsPanning) return;
            var p = e.GetPosition(view.Scroller);
            view.Scroller.ScrollToHorizontalOffset(view.PanStartOffset.X - (p.X - view.PanStart.X));
            view.Scroller.ScrollToVerticalOffset(view.PanStartOffset.Y - (p.Y - view.PanStart.Y));
        };
        view.Paper.MouseLeftButtonUp += (_, _) =>
        {
            view.IsPanning = false;
            view.Paper.ReleaseMouseCapture();
            view.Paper.Cursor = Cursors.Hand;
        };
    }

    private void PagesTab_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, PagesTab)) return;
        if (CurrentPage is not { } page) return;

        if (!_syncingSelection)
        {
            _syncingSelection = true;
            PageCombo.SelectedIndex = page.Index;
            _syncingSelection = false;
        }

        UpdateNavigation();
        // Wait until the tab content is laid out so the viewport size is known.
        Dispatcher.InvokeAsync(() =>
        {
            if (page != CurrentPage) return;
            if (page.Mode != ZoomMode.Custom) ApplyZoomMode(page);
            else UpdateZoomText(page);
            _ = EnsureResolutionAsync(page);
            page.Scroller.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void PageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || PageCombo.SelectedIndex < 0) return;
        _syncingSelection = true;
        PagesTab.SelectedIndex = PageCombo.SelectedIndex;
        _syncingSelection = false;
    }

    private void UpdateNavigation()
    {
        var page = CurrentPage;
        PrevButton.IsEnabled = page is not null && page.Index > 0;
        NextButton.IsEnabled = page is not null && page.Index < _pages.Count - 1;
        PageInfoText.Text = page is null
            ? ""
            : $"{page.Index + 1} / {_pages.Count} oldal  |  {page.PageSize.Width / 96 * 25.4:0} × {page.PageSize.Height / 96 * 25.4:0} mm";
    }

    private async Task EnsureResolutionAsync(PageView page)
    {
        if (_pdf is null) return;

        var needed = page.Zoom * PixelsPerDip;
        var maxScale = PdfRenderer.MaxScaleFor(page.PageSize);
        var target = Math.Min(needed * 1.5, maxScale);

        // Current bitmap good enough (or already at the limit)?
        if (page.RenderedScale > 0 && (page.RenderedScale >= needed * 0.95 || page.RenderedScale >= maxScale * 0.98))
        {
            TouchLru(page);
            return;
        }
        if (page.PendingScale >= target * 0.98) return;

        var version = _documentVersion;
        page.PendingScale = target;
        if (page.RenderedScale == 0) StatusText.Text = $"Oldal renderelése: {page.Name}…";
        try
        {
            var bitmap = await _pdf.RenderAsync(page.Index, target);
            if (version != _documentVersion) return; // another document was opened meanwhile
            page.Image.Source = bitmap;
            page.RenderedScale = (double)bitmap.PixelWidth / page.PageSize.Width;
            TouchLru(page);
            if (StatusText.Text.StartsWith("Oldal renderelése", StringComparison.Ordinal))
                StatusText.Text = $"{Path.GetFileName(_sourcePath)} – {_pages.Count} oldal – konvertálta: {_result?.ConverterName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Az oldal megjelenítése nem sikerült: {ex.Message}";
        }
        finally
        {
            if (Math.Abs(page.PendingScale - target) < 1e-9) page.PendingScale = 0;
        }

        // Zoom may have changed while rendering.
        if (page == CurrentPage && version == _documentVersion && page.RenderedScale < page.Zoom * PixelsPerDip * 0.95)
            _renderTimer.Start();
    }

    /// <summary>Keeps only the most recently viewed bitmaps in memory (Visio pages can be large).</summary>
    private void TouchLru(PageView page)
    {
        _renderedLru.Remove(page);
        _renderedLru.AddFirst(page);
        while (_renderedLru.Count > MaxCachedBitmaps)
        {
            var old = _renderedLru.Last!.Value;
            _renderedLru.RemoveLast();
            if (old == CurrentPage) continue;
            old.Image.Source = null;
            old.RenderedScale = 0;
        }
    }

    // ------------------------------------------------------------------ zoom

    private void ApplyZoomMode(PageView page)
    {
        var sv = page.Scroller;
        if (sv.ActualWidth <= 0 || sv.ActualHeight <= 0) return;

        const double margin = 2 * 16 + 4; // paper margin + a little air
        double zoom = page.Mode switch
        {
            ZoomMode.FitPage => Math.Min((sv.ActualWidth - margin) / page.PageSize.Width,
                                         (sv.ActualHeight - margin) / page.PageSize.Height),
            ZoomMode.FitWidth => (sv.ActualWidth - margin - SystemParameters.VerticalScrollBarWidth) / page.PageSize.Width,
            _ => page.Zoom,
        };
        SetZoomCore(page, zoom);
    }

    private void SetZoomCore(PageView page, double zoom)
    {
        page.Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        page.Image.Width = page.PageSize.Width * page.Zoom;
        page.Image.Height = page.PageSize.Height * page.Zoom;
        UpdateZoomText(page);
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    private void UpdateZoomText(PageView page) => ZoomText.Text = $"{page.Zoom * 100:0}%";

    /// <summary>Zooms so that the point under <paramref name="viewportPoint"/> stays in place.</summary>
    private void ZoomAt(PageView page, double newZoom, Point viewportPoint)
    {
        var sv = page.Scroller;
        var before = sv.TranslatePoint(viewportPoint, page.Image);
        var rx = before.X / Math.Max(1, page.Image.Width);
        var ry = before.Y / Math.Max(1, page.Image.Height);

        page.Mode = ZoomMode.Custom;
        SetZoomCore(page, newZoom);
        sv.UpdateLayout();

        var origin = page.Image.TranslatePoint(new Point(0, 0), sv);
        sv.ScrollToHorizontalOffset(sv.HorizontalOffset + origin.X + rx * page.Image.Width - viewportPoint.X);
        sv.ScrollToVerticalOffset(sv.VerticalOffset + origin.Y + ry * page.Image.Height - viewportPoint.Y);
    }

    private void ZoomCentered(double factor)
    {
        if (CurrentPage is not { } page) return;
        var sv = page.Scroller;
        ZoomAt(page, page.Zoom * factor, new Point(sv.ViewportWidth / 2, sv.ViewportHeight / 2));
    }

    private void SetMode(ZoomMode mode, double? zoom = null)
    {
        if (CurrentPage is not { } page) return;
        page.Mode = mode;
        if (zoom is { } z) SetZoomCore(page, z);
        else ApplyZoomMode(page);
    }

    // ------------------------------------------------------------------ commands

    private async void Open_Click(object sender, RoutedEventArgs e) => await ShowOpenDialogAsync();

    private async Task ShowOpenDialogAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Visio rajz megnyitása",
            Filter = "Visio rajzok (*.vsd;*.vsdx;*.vsdm;*.vdx)|*.vsd;*.vsdx;*.vsdm;*.vdx|" +
                     "Visio sablonok/rajzsablonok (*.vss;*.vssx;*.vst;*.vstx)|*.vss;*.vssx;*.vst;*.vstx|" +
                     "Minden fájl (*.*)|*.*",
        };
        if (_sourcePath is not null) dlg.InitialDirectory = Path.GetDirectoryName(_sourcePath);
        if (dlg.ShowDialog(this) == true)
            await OpenFileAsync(dlg.FileName);
    }

    private void Export_Click(object sender, RoutedEventArgs e) => ExportPdf();

    private void ExportPdf()
    {
        if (_result is null || _sourcePath is null || _busy) return;

        var dlg = new SaveFileDialog
        {
            Title = "Exportálás PDF-be (minden oldal)",
            Filter = "PDF dokumentum (*.pdf)|*.pdf",
            FileName = Path.GetFileNameWithoutExtension(_sourcePath) + ".pdf",
            InitialDirectory = Path.GetDirectoryName(_sourcePath),
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            // The document was already converted for viewing; the export is the same PDF.
            File.Copy(_result.PdfPath, dlg.FileName, overwrite: true);
            StatusText.Text = $"Exportálva ({_pages.Count} oldal): {dlg.FileName}";
            if (MessageBox.Show(this, $"A PDF elkészült ({_pages.Count} oldal):\n{dlg.FileName}\n\nMegnyitod?",
                    "Exportálás kész", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Az exportálás nem sikerült", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Prev_Click(object sender, RoutedEventArgs e) => GoToPage(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => GoToPage(+1);

    private void GoToPage(int delta)
    {
        if (_pages.Count == 0) return;
        PagesTab.SelectedIndex = Math.Clamp(PagesTab.SelectedIndex + delta, 0, _pages.Count - 1);
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ZoomCentered(ZoomStep);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ZoomCentered(1 / ZoomStep);
    private void Fit_Click(object sender, RoutedEventArgs e) => SetMode(ZoomMode.FitPage);
    private void FitWidth_Click(object sender, RoutedEventArgs e) => SetMode(ZoomMode.FitWidth);
    private void ActualSize_Click(object sender, RoutedEventArgs e) => SetMode(ZoomMode.Custom, 1.0);

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        switch (e.Key)
        {
            case Key.O: e.Handled = true; await ShowOpenDialogAsync(); break;
            case Key.S: e.Handled = true; ExportPdf(); break;
            case Key.OemPlus or Key.Add: e.Handled = true; ZoomCentered(ZoomStep); break;
            case Key.OemMinus or Key.Subtract: e.Handled = true; ZoomCentered(1 / ZoomStep); break;
            case Key.D0 or Key.NumPad0: e.Handled = true; SetMode(ZoomMode.FitPage); break;
            case Key.D1 or Key.NumPad1: e.Handled = true; SetMode(ZoomMode.Custom, 1.0); break;
            case Key.PageUp: e.Handled = true; GoToPage(-1); break;
            case Key.PageDown: e.Handled = true; GoToPage(+1); break;
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && ConverterFactory.IsSupported(files[0])
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            await OpenFileAsync(files[0]);
    }

    // ------------------------------------------------------------------ helpers

    private ConverterEngine SelectedEngine =>
        (EngineCombo.SelectedItem as ComboBoxItem)?.Tag is string tag ? Enum.Parse<ConverterEngine>(tag) : ConverterEngine.Auto;

    private void SetBusy(bool busy, string? text = null)
    {
        _busy = busy;
        BusyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (text is not null) BusyText.Text = text;
        ExportButton.IsEnabled = !busy && _result is not null;
        EngineCombo.IsEnabled = !busy;
        Cursor = busy ? Cursors.Wait : null;
    }

    private void CleanupStaleTempDirs()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "VisioViewer");
            if (!Directory.Exists(root)) return;
            foreach (var dir in Directory.EnumerateDirectories(root, "view-*"))
            {
                if (string.Equals(dir, _tempDir, StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(dir, recursive: true); } catch { /* in use by another instance */ }
            }
        }
        catch { /* ignore */ }
    }
}
