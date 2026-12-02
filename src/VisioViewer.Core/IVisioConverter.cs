namespace VisioViewer.Core;

public interface IVisioConverter
{
    /// <summary>Display name of the engine.</summary>
    string Name { get; }

    /// <summary>True if the engine is installed on this machine.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Converts a .vsd/.vsdx/.vsdm file to PDF. Every foreground page (tab) of the drawing
    /// becomes a separate PDF page.
    /// </summary>
    Task<ConversionResult> ConvertToPdfAsync(string inputPath, string outputPdfPath, CancellationToken cancellationToken = default);
}
