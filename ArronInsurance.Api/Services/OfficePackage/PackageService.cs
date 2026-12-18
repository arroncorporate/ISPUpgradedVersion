using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ArronInsurance.Api.DTOs.OfficePackage;
using ArronInsurance.Api.Repositories.OfficePackage;

namespace ArronInsurance.Api.Services.OfficePackage;

/// <summary>Business rules shared by Office Package and Household.</summary>
public sealed partial class PackageService : IPackageService
{
    private const decimal GstRate = 18m;
    public const long MaxFileBytes = 10 * 1024 * 1024;
    private static readonly string[] FileTypes = [".xlsx", ".xls", ".docx", ".doc", ".pdf"];

    private readonly IPackageRepository _repo;
    private readonly IConfiguration _configuration;
    private readonly string _fileFolder;

    public PackageService(IPackageRepository repo,
        IConfiguration configuration, IWebHostEnvironment env)
    {
        _repo = repo;
        _configuration = configuration;
        // Outside wwwroot: client files are only served through the authorised API
        _fileFolder = Path.Combine(env.ContentRootPath, "App_Data", "OfficePackageFiles");
    }

    public async Task<PackageMastersDto> GetMastersAsync(CancellationToken ct)
    {
        var masters = await _repo.GetMastersAsync(ct);
        masters.GstRate = GstRate;
        return masters;
    }

    public Task<int> AddRiskAsync(PackageNewRiskRequest req, CancellationToken ct)
    {
        req.Name = Regex.Replace(req.Name ?? "", @"\s+", " ").Trim();
        Require(req.Name.Length is > 0 and <= 250, "Enter the Risk Section Name (up to 250 characters).");
        Require(req.Rate >= 0 && req.StfiRate >= 0, "A rate cannot be negative.");
        Require(!req.Eq || req.EqSource is "FIRE" or "ENGINEERING", "Choose the EQ Rate Master.");
        return _repo.InsertRiskAsync(req, ct);
    }

    public async Task<PackageLocationRateDto?> GetLocationRatesAsync(
        int riskId, int stateId, int districtId, DateTime asOn, CancellationToken ct)
    {
        var risk = (await _repo.GetMastersAsync(ct)).Risks.FirstOrDefault(r => r.Id == riskId);
        if (risk is null) return null;

        var zone = await _repo.GetZoneAsync(stateId, districtId, ct);
        var eq = risk.Eq ? await _repo.GetEarthquakeRateAsync(risk.EqSource ?? "FIRE", zone, asOn, ct) : 0m;
        var stfi = risk.Stfi ? await _repo.GetStfiRateAsync(riskId, stateId, districtId, asOn, ct) : 0m;
        return new PackageLocationRateDto(zone, eq, stfi);
    }

    public Task<PackageSaveResult> SaveAsync(PackageSaveRequest req, long loginId, int locationId, CancellationToken ct)
    {
        Validate(req);
        return _repo.SaveAsync(req, loginId, locationId, GstRate, ct);
    }

    private void Validate(PackageSaveRequest q)
    {
        Require(q.ProductId > 0, "Product ID is missing.");
        Require(q.QuotePrefix is "OPK" or "HHP", "Unknown product.");
        Require(q.EntityId > 0, "Please select an Entity.");
        Require(q.CompanyIds.Count > 0, "Please select at least one Company Code.");
        Require(!string.IsNullOrWhiteSpace(q.Address), "Insured Address is required.");
        Require(MobileRegex().IsMatch(q.Mobile ?? ""), "Enter a valid 10-digit mobile number.");
        Require(EmailRegex().IsMatch(q.Email ?? ""), "Enter a valid email address.");
        Require(q.InceptionDate is not null && q.ExpiryDate >= q.InceptionDate, "Inception Date is required.");
        Require(q.InsurerId > 0, "Please select an Insurance Company.");
        Require(q.Sections.Count is > 0 and <= 100, "Add at least one Risk Section.");
        foreach (var s in q.Sections)
        {
            Require(s.RiskId > 0, $"Section {s.SectionNo}: select a Risk Section.");
            Require(s.Items.Any(i => i.Si > 0), $"Section {s.SectionNo}: enter a Sum Insured.");
            Require(s.Items.All(i => i.Si is >= 0 and <= 1_000_000_000_000m && i.Rate is >= 0 and <= 1000 && i.Disc is >= 0 and <= 100),
                $"Section {s.SectionNo}: check the Sum Insured, Rate and Discount.");
            Require(s.Items.All(i => string.IsNullOrEmpty(i.FilePath) || StoredNameRegex().IsMatch(i.FilePath)),
                "Upload the risk file again.");
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new ArgumentException(message);
    }

    public Task<PackageQuotationDto?> GetQuotationAsync(long quoteId, long? quotationId, CancellationToken ct)
        => _repo.GetQuotationAsync(quoteId, quotationId, ct);

    public Task<List<PackageListDto>> GetListAsync(PackageListFilter filter, CancellationToken ct)
    {
        Require(filter.ProductId > 0, "Product ID is missing.");
        return _repo.GetListAsync(filter, ct);
    }

    public Task DeleteQuoteAsync(long quoteId, CancellationToken ct) => _repo.DeleteHeaderAsync(quoteId, ct);

    public async Task DeleteQuotationAsync(long quoteId, long quotationId, CancellationToken ct)
    {
        var current = await _repo.GetQuotationAsync(quoteId, quotationId, ct);
        Require(current is not null, "Quotation not found.");
        await _repo.DeleteDetailAsync(quotationId, ct);
        // A quote with no versions left leaves the listing
        if (await _repo.GetQuotationAsync(quoteId, null, ct) is null)
            await _repo.DeleteHeaderAsync(quoteId, ct);
    }

    public Task MarkAsync(long quoteId, long quotationId, string kind, CancellationToken ct)
    {
        kind = (kind ?? "").ToUpperInvariant();
        Require(kind is "SLIP" or "PLACEMENT", "Unknown slip type.");
        return _repo.MarkAsync(quoteId, quotationId, kind, ct);
    }

    // ── Uploaded risk files ─────────────────────────────────────────────────
    public async Task<PackageFileDto> SaveFileAsync(IFormFile file, CancellationToken ct)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        Require(file.Length is > 0 and <= MaxFileBytes && FileTypes.Contains(extension),
            "Choose an Excel, Word or PDF file up to 10 MB.");

        Directory.CreateDirectory(_fileFolder);
        var stored = Guid.NewGuid().ToString("N") + extension;
        await using (var stream = File.Create(Path.Combine(_fileFolder, stored)))
            await file.CopyToAsync(stream, ct);

        var name = Path.GetFileName(file.FileName);
        return new PackageFileDto(name.Length > 260 ? name[^260..] : name, stored);
    }

    public string? FindFile(string storedName)
    {
        if (!StoredNameRegex().IsMatch(storedName ?? "")) return null;
        var path = Path.Combine(_fileFolder, storedName!);
        return File.Exists(path) ? path : null;
    }

    // ── Download links written into exported slips ──────────────────────────
    // A link opened from Excel, Word or PDF carries no login token, so it is
    // signed with the server key and stops working after LinkDays.
    private const int LinkDays = 30;

    public string SignFileLink(string storedName, string fileName)
    {
        var expires = DateTimeOffset.UtcNow.AddDays(LinkDays).ToUnixTimeSeconds();
        return $"name={Uri.EscapeDataString(fileName)}&exp={expires}&sig={Signature(storedName, fileName, expires)}";
    }

    public bool IsValidFileLink(string storedName, string fileName, long expires, string signature)
        => expires >= DateTimeOffset.UtcNow.ToUnixTimeSeconds()
           && CryptographicOperations.FixedTimeEquals(
               Encoding.ASCII.GetBytes(signature ?? ""),
               Encoding.ASCII.GetBytes(Signature(storedName, fileName, expires)));

    private string Signature(string storedName, string fileName, long expires)
    {
        var key = _configuration["Jwt:Key"];
        if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("Jwt:Key is not configured.");
        var data = string.Create(CultureInfo.InvariantCulture, $"package-file\n{storedName}\n{fileName}\n{expires}");
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(data)));
    }
    [GeneratedRegex(@"^[6-9]\d{9}$")] private static partial Regex MobileRegex();
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")] private static partial Regex EmailRegex();
    [GeneratedRegex(@"^[0-9a-f]{32}\.(xlsx|xls|docx|doc|pdf)$")] private static partial Regex StoredNameRegex();
}
