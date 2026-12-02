using System.Diagnostics;
using System.Text;
using VisioViewer.Core;

Console.OutputEncoding = Encoding.UTF8;

const string Usage = """
    vsd2pdf – Visio rajzok (.vsd, .vsdx, ...) exportálása PDF-be, MINDEN oldallal/füllel.

    Használat:
      vsd2pdf <fájl.vsd>   [-o <kimenet.pdf>]  [--engine auto|visio|libreoffice]
      vsd2pdf <mappa>      [-o <kimeneti mappa>] [-r] [--engine ...]

    Kapcsolók:
      -o, --output   Kimeneti PDF (fájl esetén) vagy kimeneti mappa (mappa esetén).
                     Alapértelmezés: a bemenet mellé, azonos néven .pdf kiterjesztéssel.
      -r, --recursive Mappa esetén az almappákat is feldolgozza.
      -e, --engine   auto (alapértelmezett: Visio, ha telepítve van, különben LibreOffice),
                     visio vagy libreoffice.
      -h, --help     Súgó.
    """;

string? input = null, output = null;
var recursive = false;
var engine = ConverterEngine.Auto;

try
{
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "-h" or "--help" or "/?":
                Console.WriteLine(Usage);
                return 0;
            case "-o" or "--output":
                output = NextArg(ref i);
                break;
            case "-r" or "--recursive":
                recursive = true;
                break;
            case "-e" or "--engine":
                engine = ConverterFactory.Parse(NextArg(ref i));
                break;
            default:
                if (args[i].StartsWith('-')) throw new ArgumentException($"Ismeretlen kapcsoló: {args[i]}");
                if (input is not null) throw new ArgumentException("Csak egy bemenet adható meg.");
                input = args[i];
                break;
        }
    }
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine();
    Console.Error.WriteLine(Usage);
    return 2;
}

if (input is null)
{
    Console.WriteLine(Usage);
    return 2;
}

IVisioConverter converter;
try
{
    converter = ConverterFactory.Create(engine);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}

Console.WriteLine($"Konverziós motor: {converter.Name}");

// Build the list of (input, output) jobs.
var jobs = new List<(string In, string Out)>();
if (Directory.Exists(input))
{
    var outDir = output ?? input;
    var files = Directory.EnumerateFiles(input, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
        .Where(ConverterFactory.IsSupported)
        .Where(f => !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal)) // Office lock files
        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
    foreach (var f in files)
    {
        var rel = Path.GetRelativePath(input, f);
        jobs.Add((f, Path.Combine(outDir, Path.ChangeExtension(rel, ".pdf"))));
    }
    if (jobs.Count == 0)
    {
        Console.Error.WriteLine("A mappában nincs Visio fájl.");
        return 1;
    }
}
else if (File.Exists(input))
{
    var outPath = output switch
    {
        null => Path.ChangeExtension(input, ".pdf"),
        _ when Directory.Exists(output) => Path.Combine(output, Path.GetFileNameWithoutExtension(input) + ".pdf"),
        _ => output,
    };
    jobs.Add((input, outPath));
}
else
{
    Console.Error.WriteLine($"Nem található: {input}");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var failed = 0;
for (var i = 0; i < jobs.Count; i++)
{
    var (inFile, outFile) = jobs[i];
    Console.Write($"[{i + 1}/{jobs.Count}] {inFile} → {outFile} ... ");
    var sw = Stopwatch.StartNew();
    try
    {
        var result = await converter.ConvertToPdfAsync(inFile, outFile, cts.Token);
        var pages = result.PageNames is { Count: > 0 } names
            ? $"{names.Count} oldal: {string.Join(", ", names)}"
            : "kész";
        Console.WriteLine($"OK ({sw.Elapsed.TotalSeconds:0.0} mp) – {pages}");
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("megszakítva.");
        return 130;
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine("HIBA");
        Console.Error.WriteLine($"    {ex.Message}");
    }
}

if (jobs.Count > 1)
    Console.WriteLine($"Összesen: {jobs.Count - failed} sikeres, {failed} sikertelen.");
return failed == 0 ? 0 : 1;

string NextArg(ref int i)
{
    if (i + 1 >= args.Length) throw new ArgumentException($"Hiányzó érték: {args[i]}");
    return args[++i];
}
