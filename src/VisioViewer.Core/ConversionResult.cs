namespace VisioViewer.Core;

/// <summary>Result of a Visio → PDF conversion.</summary>
/// <param name="PdfPath">Full path of the produced PDF (one PDF page per Visio page/tab).</param>
/// <param name="PageNames">Names of the Visio pages (tabs) in PDF page order, or null if unknown.</param>
/// <param name="ConverterName">Human readable name of the engine that did the conversion.</param>
public sealed record ConversionResult(string PdfPath, IReadOnlyList<string>? PageNames, string ConverterName);
