using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace VisioViewer.App;

/// <summary>Renders PDF pages to WPF bitmaps using the PDF engine built into Windows 10/11.</summary>
internal sealed class PdfRenderer
{
    // Upper bounds for a single rendered bitmap (Visio pages can be huge, e.g. A0 plans).
    private const double MaxSidePixels = 12000;
    private const double MaxTotalPixels = 40_000_000;

    private readonly PdfDocument _document;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private PdfRenderer(PdfDocument document) => _document = document;

    public static async Task<PdfRenderer> LoadAsync(string pdfPath)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(pdfPath));
        var document = await PdfDocument.LoadFromFileAsync(file);
        return new PdfRenderer(document);
    }

    public int PageCount => (int)_document.PageCount;

    /// <summary>Page size in WPF device independent units (1/96 inch).</summary>
    public Size GetPageSize(int index)
    {
        using var page = _document.GetPage((uint)index);
        return new Size(page.Size.Width, page.Size.Height);
    }

    /// <summary>Largest scale factor that still fits the pixel limits for the given page.</summary>
    public static double MaxScaleFor(Size pageSize)
    {
        var bySide = MaxSidePixels / Math.Max(pageSize.Width, pageSize.Height);
        var byArea = Math.Sqrt(MaxTotalPixels / (pageSize.Width * pageSize.Height));
        return Math.Min(bySide, byArea);
    }

    /// <summary>Renders a page. <paramref name="scale"/> = output pixels per DIP.</summary>
    public async Task<BitmapSource> RenderAsync(int index, double scale)
    {
        await _gate.WaitAsync();
        try
        {
            using var page = _document.GetPage((uint)index);
            var size = new Size(page.Size.Width, page.Size.Height);
            scale = Math.Min(scale, MaxScaleFor(size));

            var options = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, Math.Round(size.Width * scale)),
                DestinationHeight = (uint)Math.Max(1, Math.Round(size.Height * scale)),
                BackgroundColor = new Windows.UI.Color { A = 255, R = 255, G = 255, B = 255 },
                BitmapEncoderId = Windows.Graphics.Imaging.BitmapEncoder.BmpEncoderId, // much faster than the default PNG
            };

            var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, options);
            stream.Seek(0);

            // Decode off the UI thread; the frozen bitmap can then be used anywhere.
            return await Task.Run(() =>
            {
                using (stream)
                using (var netStream = stream.AsStreamForRead())
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = netStream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return (BitmapSource)bitmap;
                }
            });
        }
        finally
        {
            _gate.Release();
        }
    }
}
