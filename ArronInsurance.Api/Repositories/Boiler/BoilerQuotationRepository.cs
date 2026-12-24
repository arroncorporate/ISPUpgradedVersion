using System.Data;
using ArronInsurance.Api.DTOs.Boiler;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.Boiler;

/// <summary>
/// Boiler quotation list — same SPs as the old Boiler/View_Boiler_Risk_Calc.aspx.cs.
/// Mirrors MbdQuotationRepository / CpmQuotationRepository; LocationID is always 0 (All Locations) as on CPM.
/// </summary>
public sealed class BoilerQuotationRepository : IBoilerQuotationRepository
{
    private const string Schema = "C358413_imguru";
    private readonly string _connectionString;

    public BoilerQuotationRepository(IConfiguration configuration)
        => _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection NewConn() => new(_connectionString);

    // ── SP_Get_Boiler_Risk_Desc_Header_Master ────────────────────────────
    // @PK_Loginid, @LoginType, @Status, @StartRow, @EndRow, @LocationID
    public async Task<List<BoilerQuotationHeaderDto>> GetAllAsync(
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default)
    {
        var p = new DynamicParameters();
        p.Add("@PK_Loginid", loginId);
        p.Add("@LoginType", loginType);
        p.Add("@Status", status);
        p.Add("@StartRow", startRow);
        p.Add("@EndRow", endRow);
        p.Add("@LocationID", 0);

        await using var conn = NewConn();
        var rows = await conn.QueryAsync<HeaderRaw>(new CommandDefinition(
            $"{Schema}.SP_Get_Boiler_Risk_Desc_Header_Master", p,
            commandType: CommandType.StoredProcedure, commandTimeout: 60, cancellationToken: ct));

        return await WithQuoteNumbersAsync(conn, rows.Select(Map).ToList(), ct);
    }

    // ── sp_get_Filtered_Boiler ───────────────────────────────────────────
    // @flag, @Month, @Year, @name, @FromDate, @ToDate, @loginId, @LoginType,
    // @Status, @StartRow, @EndRow, @LocationID
    public async Task<List<BoilerQuotationHeaderDto>> GetFilteredAsync(
        int flag, int month, int year, string name, DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status, int startRow, int endRow, CancellationToken ct = default)
    {
        var p = new DynamicParameters();
        p.Add("@flag", flag);
        p.Add("@Month", month);
        p.Add("@Year", year);
        p.Add("@name", name);
        p.Add("@FromDate", fromDate);
        p.Add("@ToDate", toDate);
        p.Add("@loginId", loginId);
        p.Add("@LoginType", loginType);
        p.Add("@Status", status);
        p.Add("@StartRow", startRow);
        p.Add("@EndRow", endRow);
        p.Add("@LocationID", 0);

        await using var conn = NewConn();
        var rows = await conn.QueryAsync<HeaderRaw>(new CommandDefinition(
            $"{Schema}.sp_get_Filtered_Boiler", p,
            commandType: CommandType.StoredProcedure, commandTimeout: 60, cancellationToken: ct));

        return await WithQuoteNumbersAsync(conn, rows.Select(Map).ToList(), ct);
    }

    // ── Detail grid (old FillClientDetail → SP_Get_Boiler_Risk_Desc_Detail_ByQouteID) ──
    // The SP returns "SELECT *" over header + calc, so both tables' Boiler_Cdate / Boiler_CDate
    // come back under the same name. The same join and company-name CASE are run here with
    // explicit columns so the quotation's own date is used.
    public async Task<List<BoilerQuotationDetailRowDto>> GetDetailByQuoteIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        var rows = await conn.QueryAsync<DetailRaw>(new CommandDefinition(
            $@"SELECT Descr.PK_QuotationID,
                      Descr.Boiler_CDate          AS CalcDate,
                      Head.Boiler_Cdate           AS HeaderDate,
                      Head.Boiler_InsuredName,
                      Descr.Boiler_Discount,
                      Descr.Boiler_Payable_Premium,
                      Descr.Generate_Slip_Status,
                      CASE WHEN Head.ProductID = 0
                           THEN (SELECT Ins_companyName FROM {Schema}.Insurance_company_master (NOLOCK) c
                                 WHERE c.Ins_companyId_pk = Descr.FK_InsuranceCompID)
                           ELSE (SELECT CompanyName FROM {Schema}.Insurance_company_master_New (NOLOCK) c
                                 WHERE c.PK_CompanyID = Descr.FK_InsuranceCompID)
                      END AS Ins_companyName
               FROM   {Schema}.Boiler_Risk_Desc_Header_Master (NOLOCK) AS Head
               INNER  JOIN {Schema}.Boiler_Risk_Desc_Calc_Master (NOLOCK) AS Descr ON Descr.FK_QuoteID = Head.PK_QuoteID
               WHERE  Head.PK_QuoteID = @QuoteId AND Descr.Boiler_Status = @Status",
            new { QuoteId = quoteId, Status = status },
            commandTimeout: 30, cancellationToken: ct));

        return rows.Select(r => new BoilerQuotationDetailRowDto
        {
            BoilerQuotationId = r.PK_QuotationID,
            BoilerCdate = r.CalcDate is { Year: > 1900 } d ? d : r.HeaderDate,
            BoilerInsuredName = r.Boiler_InsuredName ?? string.Empty,
            InsCompanyName = r.Ins_companyName ?? string.Empty,
            BoilerDiscount = r.Boiler_Discount ?? 0,
            BoilerPayablePremium = r.Boiler_Payable_Premium ?? 0,
            GenerateSlipStatus = r.Generate_Slip_Status
        }).ToList();
    }

    public async Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default)
    {
        var details = await GetDetailByQuoteIdAsync(quoteId, status, ct);
        if (details.Count == 0) return null;
        return details.OrderByDescending(d => d.BoilerCdate).ThenByDescending(d => d.BoilerQuotationId).First().BoilerQuotationId;
    }

    // ── SP_Delete_Boiler_Risk_Desc_Header_Master (@PK_QuoteId, @Boiler_Status) ─
    public async Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        await conn.ExecuteAsync(new CommandDefinition(
            $"{Schema}.SP_Delete_Boiler_Risk_Desc_Header_Master",
            new { PK_QuoteId = quoteId, Boiler_Status = false },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    // ── SP_Delete_Boiler_Risk_Desc_Calc_Master (@PK_QuotationID, @Boiler_Status) ─
    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        await conn.ExecuteAsync(new CommandDefinition(
            $"{Schema}.SP_Delete_Boiler_Risk_Desc_Calc_Master",
            new { PK_QuotationID = quotationId, Boiler_Status = false },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    // ── Quote numbers + placement status ─────────────────────────────────
    // QuoteNumber is a new column the old list SPs don't return.
    // As on MBD, the placement status is re-read from PlacementSlip_master rows saved for
    // Boiler (ps_productInfo = 'Boiler', as in Boiler_Risk_Calc_Master.aspx.cs btnGenereatePS_Click).
    private static async Task<List<BoilerQuotationHeaderDto>> WithQuoteNumbersAsync(
        SqlConnection conn, List<BoilerQuotationHeaderDto> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return rows;
        var ids = rows.Select(r => r.BoilerQuoteId).Distinct().ToList();
        var map = (await conn.QueryAsync<HeaderExtraRaw>(new CommandDefinition(
                $@"SELECT h.PK_QuoteId AS Id, h.QuoteNumber, ps.ps_Cdate, ps.ps_isTransfer, ps.ps_isPrint
                   FROM   {Schema}.Boiler_Risk_Desc_Header_Master h WITH (NOLOCK)
                   OUTER APPLY (
                       SELECT TOP 1 p.ps_Cdate, p.ps_isTransfer, p.ps_isPrint
                       FROM   {Schema}.PlacementSlip_master p WITH (NOLOCK)
                       JOIN   {Schema}.Boiler_Risk_Desc_Calc_Master q WITH (NOLOCK)
                              ON q.PK_QuotationID = p.fk_quotationId
                       WHERE  q.FK_QuoteId = h.PK_QuoteId
                         AND  p.ps_productInfo = N'Boiler'
                         AND  p.ps_status = 1
                       ORDER BY p.ps_Cdate DESC, p.psId DESC
                   ) ps
                   WHERE  h.PK_QuoteId IN @ids",
                new { ids }, cancellationToken: ct)))
            .ToDictionary(x => x.Id);

        foreach (var r in rows)
        {
            map.TryGetValue(r.BoilerQuoteId, out var x);
            r.QuoteNumber = x?.QuoteNumber ?? string.Empty;
            r.PsDate = x?.ps_Cdate is { Year: > 1900 } d ? d : null;
            r.PsIsTransfer = x?.ps_isTransfer ?? false;
            r.PsIsPrint = x?.ps_isPrint ?? false;
        }
        return rows;
    }

    private sealed class HeaderExtraRaw
    {
        public long Id { get; set; }
        public string? QuoteNumber { get; set; }
        public DateTime? ps_Cdate { get; set; }
        public bool? ps_isTransfer { get; set; }
        public bool? ps_isPrint { get; set; }
    }

    // ── Raw Dapper POCOs (column names of the old SPs) ────────────────────
    private sealed class HeaderRaw
    {
        public long PK_QuoteID { get; set; }
        public DateTime Boiler_Cdate { get; set; }
        public string? Boiler_InsuredName { get; set; }
        public int? ProductID { get; set; }
        public DateTime? ps_Cdate { get; set; }
        public bool? ps_isTransfer { get; set; }
        public bool? ps_isPrint { get; set; }
        public decimal? Boiler_Payable_Premium { get; set; }
        public string? Generate_Slip_Status { get; set; }
        public long? Pk_loginid { get; set; }
        public string? login_FirstName { get; set; }
        public long Row { get; set; }
        public long TotalRow { get; set; }
    }

    private sealed class DetailRaw
    {
        public long PK_QuotationID { get; set; }
        public DateTime? CalcDate { get; set; }
        public DateTime HeaderDate { get; set; }
        public string? Boiler_InsuredName { get; set; }
        public decimal? Boiler_Discount { get; set; }
        public decimal? Boiler_Payable_Premium { get; set; }
        public string? Generate_Slip_Status { get; set; }
        public string? Ins_companyName { get; set; }
    }

    private static BoilerQuotationHeaderDto Map(HeaderRaw r) => new()
    {
        BoilerQuoteId = r.PK_QuoteID,
        BoilerCdate = r.Boiler_Cdate,
        BoilerInsuredName = r.Boiler_InsuredName ?? string.Empty,
        ProductId = r.ProductID,
        PkLoginId = r.Pk_loginid ?? 0,
        LoginFirstName = r.login_FirstName ?? string.Empty,
        BoilerPayablePremium = r.Boiler_Payable_Premium ?? 0,
        GenerateSlipStatus = r.Generate_Slip_Status,
        PsDate = r.ps_Cdate is { Year: > 1900 } d ? d : null,
        PsIsTransfer = r.ps_isTransfer ?? false,
        PsIsPrint = r.ps_isPrint ?? false,
        TotalRow = r.TotalRow
    };
}
