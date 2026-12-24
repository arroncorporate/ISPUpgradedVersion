// Repositories/CPM/CpmQuotationRepository.cs
using System.Data;
using Dapper;
using IAR.MVC10.DTOs.CPM;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace IAR.MVC10.Repositories.CPM;

/// <inheritdoc />
public sealed class CpmQuotationRepository : ICpmQuotationRepository
{
    private readonly string _connectionString;
    public CpmQuotationRepository(IConfiguration configuration)
    => _connectionString =
        configuration.GetConnectionString("InsuranceDb")
        ?? configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("No DB connection string configured.");

    private SqlConnection NewConn() => new(_connectionString);

    // ─────────────────────────────────────────────────────────────────────────
    // sp_getAll_CPM_QuotationHeader
    // SP parameters (exact names from the procedure definition):
    //   @PK_Loginid, @LoginType, @Status, @StartRow, @EndRow, @LocationID
    // LocationID is always 0 (All Locations) – filter removed per requirements.
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<List<CpmQuotationHeaderDto>> GetAllAsync(
        long loginId, int loginType, bool status,
        int startRow, int endRow,
        CancellationToken ct = default)
    {
        const string sp = "C358413_imguru.sp_getAll_CPM_QuotationHeader";
        var p = new DynamicParameters();
        p.Add("@PK_Loginid", loginId);
        p.Add("@LoginType", loginType);
        p.Add("@Status", status);
        p.Add("@StartRow", startRow);
        p.Add("@EndRow", endRow);
        p.Add("@LocationID", 0);           // always All Locations

        await using var conn = NewConn();
        var rows = await conn.QueryAsync<CpmQuotationHeaderRaw>(
            sp, p, commandType: CommandType.StoredProcedure, commandTimeout: 60);

        return rows.Select(Map).ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // sp_get_Filtered_CPM
    // SP parameters (exact case from the procedure definition):
    //   @flag, @Month, @Year, @name, @FromDate, @ToDate,
    //   @loginId, @LoginType, @Status, @StartRow, @EndRow, @LocationID
    //
    // IMPORTANT: The SP uses @loginId (lowercase l) — NOT @PK_Loginid.
    //            Passing @PK_Loginid causes "parameter not supplied" error.
    // LocationID is always 0 (All Locations) – filter removed per requirements.
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<List<CpmQuotationHeaderDto>> GetFilteredAsync(
        int flag, int month, int year, string name,
        DateTime fromDate, DateTime toDate,
        long loginId, int loginType, bool status,
        int startRow, int endRow,
        CancellationToken ct = default)
    {
        const string sp = "C358413_imguru.sp_get_Filtered_CPM";
        var p = new DynamicParameters();
        p.Add("@flag", flag);
        p.Add("@Month", month);
        p.Add("@Year", year);
        p.Add("@name", name);
        p.Add("@FromDate", fromDate);
        p.Add("@ToDate", toDate);
        p.Add("@loginId", loginId);    // ← exact SP param name (lowercase l)
        p.Add("@LoginType", loginType);
        p.Add("@Status", status);
        p.Add("@StartRow", startRow);
        p.Add("@EndRow", endRow);
        p.Add("@LocationID", 0);          // always All Locations

        await using var conn = NewConn();
        var rows = await conn.QueryAsync<CpmQuotationHeaderRaw>(
            sp, p, commandType: CommandType.StoredProcedure, commandTimeout: 60);

        return rows.Select(Map).ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // sp_get_CPM_Quotation_master_byQuoteId
    // SP parameters (exact names from the procedure definition):
    //   @quoteid bigint, @Status bit
    // IMPORTANT: parameter is @quoteid (all lowercase) — NOT @CPM_QuoteId.
    //            Mismatch causes "parameter not supplied" error.
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<List<CpmQuotationDetailDto>> GetDetailByQuoteIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
    {
        const string sp = "C358413_imguru.sp_get_CPM_Quotation_master_byQuoteId";
        var p = new DynamicParameters();
        p.Add("@quoteid", quoteId);    // ← exact SP param name (all lowercase)
        p.Add("@Status", status);

        await using var conn = NewConn();
        var rows = await conn.QueryAsync<CpmQuotationDetailRaw>(
            sp, p, commandType: CommandType.StoredProcedure, commandTimeout: 30);

        return rows.Select(r => new CpmQuotationDetailDto
        {
            CpmQuotationId = r.CPM_QuotationID,
            CpmCdate = r.CPM_CDate,
            CpmInsuredName = r.CPM_InsuredName ?? string.Empty,
            InsCompanyName = r.Ins_companyName ?? string.Empty,
            CpmPayablePremium = r.CPM_PayablePremium,
            GenerateSlipStatus = r.Generate_Slip_Status,
            PsIsTransfer = r.ps_isTransfer,
            PsIsPrint = r.ps_isPrint
        }).ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Latest quotation id — reuses detail SP, picks most recent row
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<long?> GetLatestQuotationIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
    {
        var details = await GetDetailByQuoteIdAsync(quoteId, status, ct);
        if (details.Count == 0) return null;
        return details.OrderByDescending(d => d.CpmCdate).First().CpmQuotationId;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // SP_Delete_CPM_QuotationHeader_Master
    // ─────────────────────────────────────────────────────────────────────────
    public async Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default)
    {
        const string sp = "C358413_imguru.SP_Delete_CPM_QuotationHeader_Master";
        var p = new DynamicParameters();
        p.Add("@CPM_QuoteId", quoteId);
        p.Add("@CPM_Status", false);

        await using var conn = NewConn();
        await conn.ExecuteAsync(sp, p, commandType: CommandType.StoredProcedure);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // SP_Delete_CPM_Quotation_Master
    // ─────────────────────────────────────────────────────────────────────────
    public async Task DeleteDetailAsync(long quotationId, CancellationToken ct = default)
    {
        const string sp = "C358413_imguru.SP_Delete_CPM_Quotation_Master";
        var p = new DynamicParameters();
        p.Add("@CPM_QuotationId", quotationId);
        p.Add("@CPM_Status", false);

        await using var conn = NewConn();
        await conn.ExecuteAsync(sp, p, commandType: CommandType.StoredProcedure);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Private raw Dapper POCOs — column names match SP SELECT list exactly
    // ─────────────────────────────────────────────────────────────────────────
    private sealed class CpmQuotationHeaderRaw
    {
        public long CPM_QuoteId { get; set; }
        // sp_getAll_CPM_QuotationHeader and sp_get_Filtered_CPM now explicitly
        // SELECT pm.QuoteNumber, so this maps directly with no alias needed.
        public string? QuoteNumber { get; set; }
        public DateTime CPM_Cdate { get; set; }
        public string? CPM_InsuredName { get; set; }
        public int? ProductID { get; set; }
        public long Pk_loginid { get; set; }
        public string? login_FirstName { get; set; }
        public decimal CPM_PayablePremium { get; set; }
        public string? Generate_Slip_Status { get; set; }
        public DateTime? ps_Cdate { get; set; }
        public bool ps_isTransfer { get; set; }
        public bool ps_isPrint { get; set; }
        // Pagination window functions from both SPs
        public long Row { get; set; }
        public long TotalRow { get; set; }
    }

    private sealed class CpmQuotationDetailRaw
    {
        public long CPM_QuotationID { get; set; }
        public DateTime CPM_CDate { get; set; }
        public string? CPM_InsuredName { get; set; }
        public string? Ins_companyName { get; set; }
        public decimal CPM_PayablePremium { get; set; }
        public string? Generate_Slip_Status { get; set; }
        public bool ps_isTransfer { get; set; }
        public bool ps_isPrint { get; set; }
    }

    private static CpmQuotationHeaderDto Map(CpmQuotationHeaderRaw r) => new()
    {
        CpmQuoteId = r.CPM_QuoteId,
        QuoteNumber = r.QuoteNumber ?? string.Empty,
        CpmCdate = r.CPM_Cdate,
        CpmInsuredName = r.CPM_InsuredName ?? string.Empty,
        ProductId = r.ProductID,
        PkLoginId = r.Pk_loginid,
        LoginFirstName = r.login_FirstName ?? string.Empty,
        CpmPayablePremium = r.CPM_PayablePremium,
        GenerateSlipStatus = r.Generate_Slip_Status,
        PsDate = r.ps_Cdate,
        PsIsTransfer = r.ps_isTransfer,
        PsIsPrint = r.ps_isPrint,
        TotalRow = r.TotalRow            // ← drives pagination
    };
}