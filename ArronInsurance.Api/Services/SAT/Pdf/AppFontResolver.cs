using PdfSharp.Fonts;

namespace ArronInsurance.Api.Services.Pdf;

/// <summary>
/// Resolves fonts for MigraDoc/PdfSharp by reading the .ttf files directly from
/// the OS's installed fonts (C:\Windows\Fonts), the same way CGL's PDF export
/// already works — no embedded resources, no bundled Fonts folder in the project.
///
/// PDFsharp 6.x removed automatic GDI-based font lookup (see the breaking-change
/// note at https://docs.pdfsharp.net/link/migradoc-font-resolving-6.2.html), so
/// SOME resolver must be registered or even a plain Arial paragraph throws —
/// this is the minimal version of that, matching CGL's zero-asset footprint.
/// </summary>
public sealed class AppFontResolver : IFontResolver
{
    private static readonly string FontsDirectory =
        Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

    // Every family name SatDocumentService or MigraDoc's internal fixed/error-font
    // lookup might ask for, mapped onto the standard Windows font files.
    private static readonly Dictionary<string, string> FaceFiles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Arial#Regular"] = "arial.ttf",
            ["Arial#Bold"] = "arialbd.ttf",
            ["Courier New#Regular"] = "cour.ttf",
            ["Courier New#Bold"] = "courbd.ttf"
        };

    public string DefaultFontName => "Arial";

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var isMonospace = familyName.Contains("Courier", StringComparison.OrdinalIgnoreCase)
            || familyName.Contains("Mono", StringComparison.OrdinalIgnoreCase)
            || familyName.Contains("Consolas", StringComparison.OrdinalIgnoreCase);

        var face = (isMonospace, isBold) switch
        {
            (true, true) => "Courier New#Bold",
            (true, false) => "Courier New#Regular",
            (false, true) => "Arial#Bold",
            (false, false) => "Arial#Regular"
        };

        return new FontResolverInfo(face);
    }

    public byte[] GetFont(string faceName)
    {
        if (!FaceFiles.TryGetValue(faceName, out var fileName))
            fileName = FaceFiles["Arial#Regular"];

        var path = Path.Combine(FontsDirectory, fileName);
        if (!File.Exists(path))
            throw new InvalidOperationException(
                $"Font file '{fileName}' was not found at '{path}'. This machine needs the " +
                "standard Windows fonts (Arial, Courier New) installed — the same implicit " +
                "requirement CGL's PDF export already has.");

        return File.ReadAllBytes(path);
    }
}