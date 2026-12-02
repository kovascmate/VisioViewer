using System.Runtime.InteropServices;

namespace VisioViewer.Core;

/// <summary>
/// Converts using an installed Microsoft Visio through COM automation (late bound, so no
/// interop assembly is needed and the project builds without Visio).
/// </summary>
public sealed class VisioComConverter : IVisioConverter
{
    private const string ProgId = "Visio.InvisibleApp";

    // Visio constants
    private const short VisOpenRO = 0x2;
    private const short VisOpenDontList = 0x8;
    private const short VisOpenMacrosDisabled = 0x80;
    private const int VisFixedFormatPDF = 1;
    private const int VisDocExIntentPrint = 1;
    private const int VisPrintAll = 0;
    private const int VisTypeForeground = 1;

    public string Name => "Microsoft Visio";

    public bool IsAvailable => Type.GetTypeFromProgID(ProgId) is not null;

    public Task<ConversionResult> ConvertToPdfAsync(string inputPath, string outputPdfPath, CancellationToken cancellationToken = default)
    {
        inputPath = Path.GetFullPath(inputPath);
        outputPdfPath = Path.GetFullPath(outputPdfPath);
        if (!File.Exists(inputPath))
            throw new FileNotFoundException("A bemeneti fájl nem található.", inputPath);
        cancellationToken.ThrowIfCancellationRequested();

        return StaThread.Run(() => Convert(inputPath, outputPdfPath));
    }

    private ConversionResult Convert(string inputPath, string outputPdfPath)
    {
        var type = Type.GetTypeFromProgID(ProgId)
                   ?? throw new InvalidOperationException("A Microsoft Visio nincs telepítve.");

        dynamic app = Activator.CreateInstance(type)!;
        dynamic? doc = null;
        try
        {
            app.AlertResponse = 1; // answer any alert with OK instead of showing a dialog
            doc = app.Documents.OpenEx(inputPath, (short)(VisOpenRO | VisOpenDontList | VisOpenMacrosDisabled));

            var names = new List<string>();
            foreach (dynamic page in doc.Pages)
            {
                if ((int)page.Type == VisTypeForeground)
                    names.Add((string)page.Name);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputPdfPath)!);
            if (File.Exists(outputPdfPath))
                File.Delete(outputPdfPath);

            // Exports every foreground page; background pages are drawn behind the pages using them.
            doc.ExportAsFixedFormat(VisFixedFormatPDF, outputPdfPath, VisDocExIntentPrint, VisPrintAll);

            if (!File.Exists(outputPdfPath))
                throw new InvalidOperationException("A Visio nem hozta létre a PDF fájlt.");

            return new ConversionResult(outputPdfPath, names, Name);
        }
        finally
        {
            if (doc is not null)
            {
                try { doc.Saved = true; doc.Close(); } catch { /* ignore */ }
                try { Marshal.FinalReleaseComObject(doc); } catch { /* ignore */ }
            }
            try { app.Quit(); } catch { /* ignore */ }
            try { Marshal.FinalReleaseComObject(app); } catch { /* ignore */ }
        }
    }
}
