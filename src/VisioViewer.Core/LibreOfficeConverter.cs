using System.Diagnostics;
using System.Text;
using System.Xml;
using Microsoft.Win32;

namespace VisioViewer.Core;

/// <summary>
/// Converts using LibreOffice in headless mode (free, no Visio needed). LibreOffice imports
/// every Visio page as a separate Draw page, so the PDF contains all pages/tabs.
/// </summary>
public sealed class LibreOfficeConverter : IVisioConverter
{
    private const string DrawingNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";

    // One LibreOffice profile can only be used by one process at a time.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly string? _sofficePath;

    public LibreOfficeConverter(string? sofficePath = null)
    {
        _sofficePath = sofficePath ?? FindSoffice();
    }

    public string Name => IsPortable ? "LibreOffice (hordozható)" : "LibreOffice";

    public bool IsAvailable => _sofficePath is not null;

    /// <summary>Path of soffice.exe that will be used (null if not found).</summary>
    public string? SofficePath => _sofficePath;

    /// <summary>Maximum time a single LibreOffice run may take.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// If true, a second LibreOffice pass reads the names of the Visio pages so the
    /// viewer can show the real tab names.
    /// </summary>
    public bool ExtractPageNames { get; init; } = true;

    public async Task<ConversionResult> ConvertToPdfAsync(string inputPath, string outputPdfPath, CancellationToken cancellationToken = default)
    {
        if (_sofficePath is null)
            throw new InvalidOperationException(
                "A LibreOffice nem található. Telepítsd innen: https://www.libreoffice.org/download/ " +
                "vagy add meg a soffice.exe útvonalát a VISIOVIEWER_SOFFICE környezeti változóban.");

        inputPath = Path.GetFullPath(inputPath);
        outputPdfPath = Path.GetFullPath(outputPdfPath);
        if (!File.Exists(inputPath))
            throw new FileNotFoundException("A bemeneti fájl nem található.", inputPath);

        var workDir = Path.Combine(Path.GetTempPath(), "VisioViewer", "lo-" + Guid.NewGuid().ToString("N"));
        var pdfDir = Path.Combine(workDir, "pdf");
        var odgDir = Path.Combine(workDir, "fodg");

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await RunSofficeAsync("pdf:draw_pdf_Export", inputPath, pdfDir, cancellationToken).ConfigureAwait(false);
            var produced = Directory.EnumerateFiles(pdfDir, "*.pdf").FirstOrDefault()
                           ?? throw new InvalidOperationException(
                               "A LibreOffice nem tudta PDF-be konvertálni a fájlt (lehet, hogy sérült vagy nem támogatott formátum).");

            Directory.CreateDirectory(Path.GetDirectoryName(outputPdfPath)!);
            File.Copy(produced, outputPdfPath, overwrite: true);

            IReadOnlyList<string>? names = null;
            if (ExtractPageNames)
            {
                try
                {
                    await RunSofficeAsync("fodg", inputPath, odgDir, cancellationToken).ConfigureAwait(false);
                    var fodg = Directory.EnumerateFiles(odgDir, "*.fodg").FirstOrDefault();
                    if (fodg is not null)
                        names = ReadPageNames(fodg);
                }
                catch (OperationCanceledException) { throw; }
                catch { /* page names are optional */ }
            }

            return new ConversionResult(outputPdfPath, names, Name);
        }
        finally
        {
            Gate.Release();
            try { Directory.Delete(workDir, recursive: true); } catch { /* ignore */ }
        }
    }

    private async Task RunSofficeAsync(string convertTo, string inputPath, string outDir, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outDir);

        var psi = new ProcessStartInfo(_sofficePath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Own profile: works even if the user has LibreOffice open, and avoids first-run dialogs.
        psi.ArgumentList.Add("-env:UserInstallation=" + GetProfileUrl());
        psi.ArgumentList.Add("--headless");
        psi.ArgumentList.Add("--norestore");
        psi.ArgumentList.Add("--nolockcheck");
        psi.ArgumentList.Add("--nologo");
        psi.ArgumentList.Add("--nodefault");
        psi.ArgumentList.Add("--convert-to");
        psi.ArgumentList.Add(convertTo);
        psi.ArgumentList.Add("--outdir");
        psi.ArgumentList.Add(outDir);
        psi.ArgumentList.Add(inputPath);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Nem sikerült elindítani a LibreOffice-t.");
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(Timeout);
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException($"A LibreOffice konverzió túllépte az időkorlátot ({Timeout.TotalMinutes:0} perc).");
        }

        if (process.ExitCode != 0)
        {
            var err = (await stderr.ConfigureAwait(false)).Trim();
            if (err.Length == 0) err = (await stdout.ConfigureAwait(false)).Trim();
            throw new InvalidOperationException($"A LibreOffice hibával állt le (kód: {process.ExitCode}). {err}");
        }
    }

    private static string GetProfileUrl()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VisioViewer", "lo-profile");
        Directory.CreateDirectory(dir);
        return new Uri(dir).AbsoluteUri;
    }

    /// <summary>Reads draw:page/@draw:name values from a flat ODF drawing.</summary>
    private static IReadOnlyList<string> ReadPageNames(string fodgPath)
    {
        var names = new List<string>();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(fodgPath, settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "page" && reader.NamespaceURI == DrawingNs)
                names.Add(reader.GetAttribute("name", DrawingNs) ?? $"{names.Count + 1}. oldal");
        }
        return names;
    }

    /// <summary>
    /// Locates soffice.exe. Order: VISIOVIEWER_SOFFICE env var, portable copy shipped next to
    /// the application, installed LibreOffice (registry, Program Files), PATH.
    /// </summary>
    public static string? FindSoffice()
    {
        var candidates = new List<string>();

        var env = Environment.GetEnvironmentVariable("VISIOVIEWER_SOFFICE");
        if (!string.IsNullOrWhiteSpace(env))
            candidates.Add(Directory.Exists(env) ? Path.Combine(env, "soffice.exe") : env);

        candidates.AddRange(FindPortableCandidates());

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var key in new[] { @"SOFTWARE\LibreOffice\UNO\InstallPath", @"SOFTWARE\WOW6432Node\LibreOffice\UNO\InstallPath" })
        {
            try
            {
                using var k = hive.OpenSubKey(key);
                if (k?.GetValue(null) is string dir && dir.Length > 0)
                    candidates.Add(Path.Combine(dir, "soffice.exe"));
            }
            catch { /* ignore */ }
        }

        foreach (var pf in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                 })
        {
            if (!string.IsNullOrEmpty(pf))
                candidates.Add(Path.Combine(pf, "LibreOffice", "program", "soffice.exe"));
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { candidates.Add(Path.Combine(dir.Trim('"'), "soffice.exe")); } catch { /* invalid path entry */ }
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Portable LibreOffice next to the program: "libreoffice\program\soffice.exe", or any
    /// "LibreOffice*" folder (e.g. LibreOfficePortable\App\libreoffice\program\soffice.exe).
    /// Parent folders are searched too, so a copy in the repository root is found while
    /// running from bin\Debug|Release during development.
    /// </summary>
    private static IEnumerable<string> FindPortableCandidates()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var level = 0; dir is not null && level < 6; level++, dir = dir.Parent)
        {
            DirectoryInfo[] subDirs;
            try { subDirs = dir.GetDirectories("LibreOffice*"); }
            catch { continue; }

            foreach (var sub in subDirs.OrderBy(d => d.Name.Length)) // "libreoffice" before "LibreOfficePortable"
            {
                yield return Path.Combine(sub.FullName, "program", "soffice.exe");
                yield return Path.Combine(sub.FullName, "App", "libreoffice", "program", "soffice.exe");
            }
        }
    }

    /// <summary>True if <see cref="SofficePath"/> is a portable copy next to the program.</summary>
    public bool IsPortable =>
        _sofficePath is not null && FindPortableCandidates().Any(c => string.Equals(c, _sofficePath, StringComparison.OrdinalIgnoreCase));
}
