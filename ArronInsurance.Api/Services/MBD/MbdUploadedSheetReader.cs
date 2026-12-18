using System.Globalization;
using ArronInsurance.Api.DTOs.MBD;
using ExcelDataReader;

namespace ArronInsurance.Api.Services.MBD;

/// <summary>
/// Reads the Excel file uploaded on the MBD premium calculator, as text, so the Generate Slip page
/// can preview it and the Excel / Word / PDF exports can include it.
/// </summary>
public static class MbdUploadedSheetReader
{
    private const int MaxRows = 3000;
    private const int MaxColumns = 40;

    public static void Load(MbdGenerateSlipDTO model, string webRootPath)
    {
        if (string.IsNullOrWhiteSpace(model.DescriptionFilePath)) return;

        // Only the file name is used, so a stored path can never leave the upload folder.
        var file = Path.Combine(webRootPath, "Uploads", "MBD", "Description",
            Path.GetFileName(model.DescriptionFilePath.Replace('\\', '/')));
        if (!File.Exists(file))
        {
            model.DescriptionFileNote = "The uploaded file was not found on the server.";
            return;
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = ExcelReaderFactory.CreateReader(stream);
            do
            {
                var rows = new List<List<string>>();
                bool truncated = false;
                int width = 0, lastFilled = 0;
                while (reader.Read())
                {
                    if (rows.Count == MaxRows) { truncated = true; break; }
                    var row = new List<string>();
                    for (int c = 0; c < Math.Min(reader.FieldCount, MaxColumns); c++)
                        row.Add(Text(reader.GetValue(c)));
                    rows.Add(row);
                    int used = row.FindLastIndex(v => v.Length > 0) + 1;
                    width = Math.Max(width, used);
                    if (used > 0) lastFilled = rows.Count;
                }
                if (width == 0) continue;

                // Drop the empty tail and give every row the same number of columns.
                rows.RemoveRange(lastFilled, rows.Count - lastFilled);
                foreach (var row in rows)
                {
                    if (row.Count > width) row.RemoveRange(width, row.Count - width);
                    while (row.Count < width) row.Add("");
                }
                model.DescriptionSheets.Add(new MbdUploadedSheetDTO { Name = reader.Name, Rows = rows, Truncated = truncated });
            } while (reader.NextResult());

            if (model.DescriptionSheets.Count == 0) model.DescriptionFileNote = "The uploaded file has no data.";
        }
        catch (Exception)
        {
            model.DescriptionSheets.Clear();
            model.DescriptionFileNote = "The uploaded file could not be read. Open the file to view it.";
        }
    }

    private static string Text(object? value) => value switch
    {
        null => "",
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
        double n => n.ToString("0.####", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? ""
    };
}
