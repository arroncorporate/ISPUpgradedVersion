using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ArronInsurance.Api.DTOs.OfficePackage;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.OfficePackage;

/// <summary>
/// DB calls for Office Package / Household (Data/SQL/OfficePackage).
/// Zone and earthquake rates come from the existing shared procedures, as in IAR.
/// </summary>
public sealed class PackageRepository : IPackageRepository
{
    private const string Schema = "[C358413_imguru]";
    private readonly string _connectionString;

    public PackageRepository(IConfiguration configuration)
        => _connectionString = configuration.GetConnectionString("InsuranceDb")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection Open() => new(_connectionString);

    private static CommandDefinition Sp(string name, object? args, CancellationToken ct)
        => new($"{Schema}.{name}", args, commandType: CommandType.StoredProcedure, cancellationToken: ct);

    // ── Masters ─────────────────────────────────────────────────────────────
    public async Task<PackageMastersDto> GetMastersAsync(CancellationToken ct)
    {
        await using var cn = Open();
        using var grid = await cn.QueryMultipleAsync(Sp("SP_Pkg_Get_Masters", null, ct));
        return new PackageMastersDto
        {
            Risks = (await grid.ReadAsync()).Select(r => new PackageRiskDto
            {
                Id = (int)r.RiskSectionId,
                Name = (string)r.RiskName,
                Rate = (decimal)r.DefaultRate,
                Item = (string)r.DefaultItemDetail,
                Eq = (bool)r.HasEQ,
                Stfi = (bool)r.HasSTFI,
                EqSource = (string?)r.EqRateSource
            }).ToList(),
            Addons = (await grid.ReadAsync())
                .Select(a => new PackageAddonMasterDto((int)a.AddonId, (string)a.AddonName, (string)a.DefaultLimit)).ToList(),
            Clauses = (await grid.ReadAsync())
                .Select(c => new PackageClauseDto((int)c.ClauseId, (string)c.ClauseName)).ToList()
        };
    }

    public async Task<int> InsertRiskAsync(PackageNewRiskRequest req, CancellationToken ct)
    {
        await using var cn = Open();
        return await cn.QuerySingleAsync<int>(Sp("SP_Pkg_Insert_RiskSection", new
        {
            RiskName = req.Name,
            DefaultRate = req.Rate,
            DefaultItemDetail = req.Item ?? "",
            HasEQ = req.Eq,
            HasSTFI = req.Stfi,
            EqRateSource = req.Eq ? req.EqSource : null,
            req.StfiRate
        }, ct));
    }

    // ── Location rates ──────────────────────────────────────────────────────
    public async Task<string> GetZoneAsync(int stateId, int districtId, CancellationToken ct)
    {
        await using var cn = Open();
        var row = (await cn.QueryAsync<dynamic>(Sp("sp_get_fireZone",
            new { fk_countryId = 1, fk_statesId = stateId, fk_districtid = districtId }, ct))).FirstOrDefault();
        return row is null ? "" : (Convert.ToString(row.fire_zoneName) ?? "").Trim();
    }

    public async Task<decimal> GetEarthquakeRateAsync(string source, string zone, DateTime asOn, CancellationToken ct)
    {
        var engineering = source == "ENGINEERING";
        var prefix = engineering ? "Ear" : "Fire";
        var column = zone switch { "I" => "Zone1Rate", "II" => "Zone2Rate", "III" => "Zone3Rate", "IV" => "Zone4Rate", _ => null };
        if (column is null) return 0m;

        await using var cn = Open();
        var rows = await cn.QueryAsync<dynamic>(Sp(
            engineering ? "SP_Get_Ear_Engineering_EarthQuakeRate_Master" : "SP_Get_Fire_EarthQuakeRate_Master", null, ct));

        var current = rows.Cast<IDictionary<string, object>>()
            .Select(r => new { Row = r, From = ToDate(r[$"{prefix}_ApplicableDate"]) })
            .Where(x => x.From <= asOn)
            .OrderByDescending(x => x.From)
            .FirstOrDefault();

        return current is null ? 0m : ToDecimal(current.Row[$"{prefix}_{column}"]);
    }

    public async Task<decimal> GetStfiRateAsync(int riskId, int stateId, int districtId, DateTime asOn, CancellationToken ct)
    {
        await using var cn = Open();
        return await cn.QueryFirstOrDefaultAsync<decimal?>(Sp("SP_Pkg_Get_STFI_Rate",
            new { RiskSectionId = riskId, StateId = stateId, DistrictId = districtId, AsOnDate = asOn.Date }, ct)) ?? 0m;
    }

    private static DateTime? ToDate(object? value)
        => value is DateTime d ? d
            : DateTime.TryParse(Convert.ToString(value), CultureInfo.InvariantCulture, DateTimeStyles.None, out var p) ? p : null;

    private static decimal ToDecimal(object? value)
        => decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any,
            CultureInfo.InvariantCulture, out var d) ? d : 0m;

    // ── Save ────────────────────────────────────────────────────────────────
    public async Task<PackageSaveResult> SaveAsync(PackageSaveRequest req, long loginId, int locationId, decimal gstRate, CancellationToken ct)
    {
        var args = new DynamicParameters();
        args.Add("ProductId", req.ProductId);
        args.Add("QuotePrefix", req.QuotePrefix);
        args.Add("LoginId", loginId);
        args.Add("LocationId", locationId);
        args.Add("QuoteId", req.QuoteId);
        args.Add("QuotationId", req.QuotationId);
        args.Add("GstRate", gstRate);
        args.Add("Xml", BuildXml(req).ToString(SaveOptions.DisableFormatting), DbType.Xml);

        await using var cn = Open();
        return await cn.QuerySingleAsync<PackageSaveResult>(Sp("SP_Pkg_Save_Quotation", args, ct));
    }

    /// <summary>The XML layout is documented above SP_Pkg_Save_Quotation.</summary>
    private static XElement BuildXml(PackageSaveRequest q)
    {
        static XElement El(string name, object? value)
            => new(name, value is string s ? Clean(s) : value);
        // '|' is the separator, so it cannot be part of a name
        static string Join(IEnumerable<string> values)
            => string.Join('|', values.Select(v => (v ?? "").Replace('|', '/').Trim()).Where(v => v.Length > 0));

        return new XElement("q",
            El("entityId", q.EntityId),
            El("entityName", q.EntityName),
            El("entityCode", string.Join(',', q.CompanyIds)),
            El("insuredName", q.InsuredName),
            El("address", q.Address),
            El("mobile", q.Mobile),
            El("email", q.Email),
            El("additionalInsured", Join(q.AdditionalInsured)),
            El("hypothication", Join(q.Hypothication)),
            El("inceptionDate", q.InceptionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            El("expiryDate", q.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            El("insurerId", q.InsurerId),
            El("insurerName", q.InsurerName),
            El("excess", q.Excess),
            q.Sections.Select(s => new XElement("section",
                El("sectionNo", s.SectionNo), El("riskId", s.RiskId), El("location", s.Location),
                El("stateId", s.StateId), El("stateName", s.StateName),
                El("districtId", s.DistrictId), El("districtName", s.DistrictName), El("zone", s.Zone),
                El("eqOn", s.EqOn), El("eqRate", s.EqRate), El("stfiOn", s.StfiOn), El("stfiRate", s.StfiRate),
                s.Items.Select(i => new XElement("item",
                    El("detail", i.Detail), El("si", i.Si), El("rate", i.Rate), El("disc", i.Disc),
                    El("fileName", i.FileName), El("filePath", i.FilePath))))),
            q.Addons.Select(a => new XElement("addon", El("id", a.Id), El("limit", a.Limit), El("remarks", a.Remarks))),
            q.ClauseIds.Select(id => El("clauseId", id)));
    }

    /// <summary>Drops characters that XML cannot carry (pasted control characters).</summary>
    private static string Clean(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (XmlConvert.IsXmlChar(value[i])) sb.Append(value[i]);
            else if (i + 1 < value.Length && char.IsSurrogatePair(value[i], value[i + 1])) sb.Append(value[i]).Append(value[++i]);
        }
        return sb.ToString();
    }

    // ── Read ────────────────────────────────────────────────────────────────
    public async Task<PackageQuotationDto?> GetQuotationAsync(long quoteId, long? quotationId, CancellationToken ct)
    {
        await using var cn = Open();
        using var grid = await cn.QueryMultipleAsync(Sp("SP_Pkg_Get_Quotation",
            new { QuoteId = quoteId, QuotationId = quotationId }, ct));

        var h = await grid.ReadFirstOrDefaultAsync();
        var sections = (await grid.ReadAsync()).ToList();
        var items = (await grid.ReadAsync()).ToList();
        var addons = (await grid.ReadAsync()).ToList();
        var clauses = (await grid.ReadAsync()).ToList();
        if (h is null) return null;

        static List<string> Split(string? text, char separator)
            => (text ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries).ToList();

        return new PackageQuotationDto
        {
            ProductId = (int)h.ProductID,
            QuoteId = (long)h.QuoteId,
            QuotationId = (long)h.QuotationId,
            QuoteNumber = (string)h.QuoteNumber,
            CreatedOn = (DateTime)h.pkg_Cdate,
            EntityId = (long)h.EntityId,
            EntityName = (string)h.Entity_Name,
            CompanyIds = Split((string)h.Entity_Code, ',').Select(long.Parse).ToList(),
            InsuredName = (string)h.pkg_InsuredName,
            Address = (string)h.pkg_Address,
            Mobile = (string)h.pkg_Mobile,
            Email = (string)h.pkg_EmailID,
            AdditionalInsured = Split((string)h.AdditionInssured, '|'),
            Hypothication = Split((string)h.pkg_Hypothication, '|'),
            InceptionDate = (DateTime)h.InceptionDate,
            ExpiryDate = (DateTime)h.ExpiryDate,
            InsurerId = (int)h.InsurerId,
            InsurerName = (string)h.InsurerName,
            Excess = (string)h.Excess,
            TotalSumInsured = (decimal)h.TotalSumInsured,
            BasePremium = (decimal)h.BasePremium,
            EqPremium = (decimal)h.EqPremium,
            StfiPremium = (decimal)h.StfiPremium,
            TotalPremium = (decimal)h.TotalPremium,
            GstRate = (decimal)h.GstRate,
            GstAmount = (decimal)h.GstAmount,
            PremiumPayable = (decimal)h.PremiumPayable,
            Sections = sections.Select(s => new PackageSectionDto
            {
                SectionNo = (int)s.SectionNo,
                RiskId = (int)s.RiskSectionId,
                RiskName = (string)s.RiskName,
                Location = (string)s.RiskLocation,
                StateId = (int?)s.StateId,
                StateName = (string?)s.StateName,
                DistrictId = (int?)s.DistrictId,
                DistrictName = (string?)s.DistrictName,
                Zone = (string?)s.Zone,
                EqOn = (bool)s.EqSelected,
                EqRate = (decimal)s.EqRate,
                EqPremium = (decimal)s.EqPremium,
                StfiOn = (bool)s.StfiSelected,
                StfiRate = (decimal)s.StfiRate,
                StfiPremium = (decimal)s.StfiPremium,
                Items = items.Where(i => (long)i.SectionId == (long)s.SectionId).Select(i => new PackageItemDto
                {
                    Detail = (string)i.Particulars,
                    Si = (decimal)i.SumInsured,
                    Rate = (decimal)i.Rate,
                    Disc = (decimal)i.DiscountPer,
                    Premium = (decimal)i.Premium,
                    FinalPremium = (decimal)i.FinalPremium,
                    FileName = (string?)i.FileName,
                    FilePath = (string?)i.FilePath
                }).ToList()
            }).ToList(),
            Addons = addons.Select(a => new PackageAddonDto
            {
                Id = (int)a.AddonId,
                Name = (string)a.AddonName,
                Limit = (string)a.LimitText,
                Remarks = (string)a.Remarks
            }).ToList(),
            ClauseIds = clauses.Select(c => (int)c.ClauseId).ToList(),
            Clauses = clauses.Select(c => (string)c.ClauseName).ToList()
        };
    }

    public async Task<List<PackageListDto>> GetListAsync(PackageListFilter f, CancellationToken ct)
    {
        await using var cn = Open();
        using var grid = await cn.QueryMultipleAsync(Sp("SP_Pkg_Get_Quotation_List", new
        {
            f.ProductId,
            f.Month,
            f.Year,
            f.InsuredName,
            GenerateDate = f.GenerateDate?.Date,
            f.MatchAll
        }, ct));

        var list = (await grid.ReadAsync()).Select(h => new PackageListDto
        {
            QuoteId = (long)h.QuoteId,
            QuoteNumber = (string)h.QuoteNumber,
            CreatedOn = (DateTime)h.pkg_Cdate,
            InsuredName = (string)h.pkg_InsuredName,
            CreatedBy = (string?)h.CreatedBy ?? "",
            LatestQuotationId = (long?)h.LatestQuotationId ?? 0,
            PremiumPayable = (decimal?)h.PremiumPayable ?? 0,
            SlipGenerated = (bool)h.SlipGenerated,
            PlacementGenerated = (bool)h.PlacementGenerated
        }).ToList();

        var details = (await grid.ReadAsync<PackageListDetailDto>()).ToLookup(d => d.QuoteId);
        list.ForEach(h => h.Details = details[h.QuoteId].ToList());
        return list;
    }

    // ── Delete (soft, pkg_status = 0) and slip flags ────────────────────────
    public async Task DeleteHeaderAsync(long quoteId, CancellationToken ct)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(Sp("SP_Pkg_Delete_QuotationHeader", new { QuoteId = quoteId, pkg_status = false }, ct));
    }

    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(Sp("SP_Pkg_Delete_Quotation", new { QuotationId = quotationId, pkg_status = false }, ct));
    }

    public async Task MarkAsync(long quoteId, long quotationId, string kind, CancellationToken ct)
    {
        await using var cn = Open();
        await cn.ExecuteAsync(Sp("SP_Pkg_Mark_Quotation",
            new { QuoteId = quoteId, QuotationId = quotationId, Kind = kind }, ct));
    }
}
