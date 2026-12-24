using System.Data;
using ArronInsurance.Api.DTOs.MBD;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ArronInsurance.Api.Repositories.MBD;

/// <summary>
/// MBD quotation list — same SPs as the old View_MBD_Details.aspx.cs
/// (parameter names taken from App_Code/dbbridge.dbml).
/// Mirrors CpmQuotationRepository; LocationID is always 0 (All Locations) as on CPM.
/// </summary>
public sealed class MbdQuotationRepository : IMbdQuotationRepository
{
    private const string Schema = "C358413_imguru";
    private readonly string _connectionString;

    public MbdQuotationRepository(IConfiguration configuration)
        => _connectionString =
            configuration.GetConnectionString("InsuranceDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection NewConn() => new(_connectionString);

    // ── SP_Get_MBD_Quotaqtion_Header_Master ──────────────────────────────
    // @PK_Loginid, @LoginType, @Status, @StartRow, @EndRow, @LocationID
    public async Task<List<MbdQuotationHeaderDto>> GetAllAsync(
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
            $"{Schema}.SP_Get_MBD_Quotaqtion_Header_Master", p,
            commandType: CommandType.StoredProcedure, commandTimeout: 60, cancellationToken: ct));

        return await WithQuoteNumbersAsync(conn, rows.Select(Map).ToList(), ct);
    }

    // ── sp_get_Filtered_MBD ──────────────────────────────────────────────
    // @flag, @Month, @Year, @name, @FromDate, @ToDate, @loginId, @LoginType,
    // @Status, @StartRow, @EndRow, @LocationID
    public async Task<List<MbdQuotationHeaderDto>> GetFilteredAsync(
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
            $"{Schema}.sp_get_Filtered_MBD", p,
            commandType: CommandType.StoredProcedure, commandTimeout: 60, cancellationToken: ct));

        return await WithQuoteNumbersAsync(conn, rows.Select(Map).ToList(), ct);
    }

    // ── sp_get_MBD_Quotation_ForCompare (@quoteId, @Status) ──────────────
    public async Task<List<MbdQuotationDetailRowDto>> GetDetailByQuoteIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        var rows = await conn.QueryAsync<DetailRaw>(new CommandDefinition(
            $"{Schema}.sp_get_MBD_Quotation_ForCompare",
            new { quoteId, Status = status },
            commandType: CommandType.StoredProcedure, commandTimeout: 30, cancellationToken: ct));

        return rows.Select(r => new MbdQuotationDetailRowDto
        {
            MbdQuotationId = r.mbd_QuotationId,
            // mbd_Cdate1 = the quotation's own date; mbd_Cdate = header date (old grid fallback).
            MbdCdate = r.mbd_Cdate1 is { Year: > 1900 } d ? d : r.mbd_Cdate,
            MbdInsuredName = r.mbd_InsuredName ?? string.Empty,
            InsCompanyName = r.Ins_companySortName ?? string.Empty,
            MbdPayablePremium = r.mbd_PayablePremium
        }).ToList();
    }

    public async Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default)
    {
        var details = await GetDetailByQuoteIdAsync(quoteId, status, ct);
        if (details.Count == 0) return null;
        return details.OrderByDescending(d => d.MbdCdate).ThenByDescending(d => d.MbdQuotationId).First().MbdQuotationId;
    }

    // ── SP_Delete_MBD_QuotationHeader_Master (@MBD_QuoteId, @MBD_Status) ─
    public async Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        await conn.ExecuteAsync(new CommandDefinition(
            $"{Schema}.SP_Delete_MBD_QuotationHeader_Master",
            new { MBD_QuoteId = quoteId, MBD_Status = false },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    // ── SP_Delete_MBD_Quotation_master (@MBD_QuotationId, @MBD_Status) ───
    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct = default)
    {
        await using var conn = NewConn();
        await conn.ExecuteAsync(new CommandDefinition(
            $"{Schema}.SP_Delete_MBD_Quotation_master",
            new { MBD_QuotationId = quotationId, MBD_Status = false },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    // ── Quote numbers + placement status ─────────────────────────────────
    // QuoteNumber is a new column the old list SPs don't return.
    // The old SPs' ps_isTransfer / ps_Cdate are not limited to MBD placement slips
    // (another product's slip with the same quotation id showed "Transferred"), so the
    // placement status is re-read from PlacementSlip_master rows saved by
    // MBD_PlacementSlip.aspx (ps_productInfo = 'Machinery') for this header's quotations.
    private static async Task<List<MbdQuotationHeaderDto>> WithQuoteNumbersAsync(
        SqlConnection conn, List<MbdQuotationHeaderDto> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return rows;
        var ids = rows.Select(r => r.MbdQuoteId).Distinct().ToList();
        var map = (await conn.QueryAsync<HeaderExtraRaw>(new CommandDefinition(
                $@"SELECT h.mbd_QuoteId AS Id, h.QuoteNumber, ps.ps_Cdate, ps.ps_isTransfer, ps.ps_isPrint
                   FROM   {Schema}.MBD_QuotationHeader_Master h WITH (NOLOCK)
                   OUTER APPLY (
                       SELECT TOP 1 p.ps_Cdate, p.ps_isTransfer, p.ps_isPrint
                       FROM   {Schema}.PlacementSlip_master p WITH (NOLOCK)
                       JOIN   {Schema}.MBD_Quotation_master q WITH (NOLOCK)
                              ON q.mbd_QuotationId = p.fk_quotationId
                       WHERE  q.FK_QuoteId = h.mbd_QuoteId
                         AND  p.ps_productInfo = N'Machinery'
                         AND  p.ps_status = 1
                       ORDER BY p.ps_Cdate DESC, p.psId DESC
                   ) ps
                   WHERE  h.mbd_QuoteId IN @ids",
                new { ids }, cancellationToken: ct)))
            .ToDictionary(x => x.Id);

        foreach (var r in rows)
        {
            map.TryGetValue(r.MbdQuoteId, out var x);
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

    // ── Raw Dapper POCOs (column names from dbbridge.dbml) ────────────────
    private sealed class HeaderRaw
    {
        public long MBD_QuoteId { get; set; }
        public DateTime MBD_Cdate { get; set; }
        public string? MBD_InsuredName { get; set; }
        public int? ProductID { get; set; }
        public DateTime? ps_Cdate { get; set; }
        public bool? ps_isTransfer { get; set; }
        public bool? ps_isPrint { get; set; }
        public decimal? MBD_PayablePremium { get; set; }
        public string? Generate_Slip_Status { get; set; }
        public long? Pk_loginid { get; set; }
        public string? login_FirstName { get; set; }
        public long Row { get; set; }
        public long TotalRow { get; set; }
    }

    private sealed class DetailRaw
    {
        public long mbd_QuotationId { get; set; }
        public DateTime mbd_Cdate { get; set; }
        public DateTime? mbd_Cdate1 { get; set; }
        public string? mbd_InsuredName { get; set; }
        public string? Ins_companySortName { get; set; }
        public decimal mbd_PayablePremium { get; set; }
    }

    private static MbdQuotationHeaderDto Map(HeaderRaw r) => new()
    {
        MbdQuoteId = r.MBD_QuoteId,
        MbdCdate = r.MBD_Cdate,
        MbdInsuredName = r.MBD_InsuredName ?? string.Empty,
        ProductId = r.ProductID,
        PkLoginId = r.Pk_loginid ?? 0,
        LoginFirstName = r.login_FirstName ?? string.Empty,
        MbdPayablePremium = r.MBD_PayablePremium ?? 0,
        GenerateSlipStatus = r.Generate_Slip_Status,
        PsDate = r.ps_Cdate is { Year: > 1900 } d ? d : null,
        PsIsTransfer = r.ps_isTransfer ?? false,
        PsIsPrint = r.ps_isPrint ?? false,
        TotalRow = r.TotalRow
    };
}
