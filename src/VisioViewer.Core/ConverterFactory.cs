namespace VisioViewer.Core;

public enum ConverterEngine
{
    /// <summary>Visio if installed, otherwise LibreOffice.</summary>
    Auto,
    Visio,
    LibreOffice,
}

public static class ConverterFactory
{
    public static readonly string[] SupportedExtensions = [".vsd", ".vsdx", ".vsdm", ".vdx", ".vss", ".vssx", ".vst", ".vstx"];

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static IVisioConverter Create(ConverterEngine engine = ConverterEngine.Auto)
    {
        switch (engine)
        {
            case ConverterEngine.Visio:
            {
                var visio = new VisioComConverter();
                return visio.IsAvailable ? visio : throw new InvalidOperationException("A Microsoft Visio nincs telepítve ezen a gépen.");
            }
            case ConverterEngine.LibreOffice:
            {
                var lo = new LibreOfficeConverter();
                return lo.IsAvailable ? lo : throw new InvalidOperationException(
                    "A LibreOffice nem található. Telepítsd innen: https://www.libreoffice.org/download/");
            }
            default:
            {
                var visio = new VisioComConverter();
                if (visio.IsAvailable) return visio;
                var lo = new LibreOfficeConverter();
                if (lo.IsAvailable) return lo;
                throw new InvalidOperationException(
                    "Nincs elérhető konverziós motor. Telepítsd az ingyenes LibreOffice-t " +
                    "(https://www.libreoffice.org/download/) vagy a Microsoft Visiót.");
            }
        }
    }

    public static ConverterEngine Parse(string value) => value.ToLowerInvariant() switch
    {
        "auto" => ConverterEngine.Auto,
        "visio" => ConverterEngine.Visio,
        "libreoffice" or "lo" or "soffice" => ConverterEngine.LibreOffice,
        _ => throw new ArgumentException($"Ismeretlen motor: {value} (auto | visio | libreoffice)"),
    };
}
