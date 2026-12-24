using Microsoft.AspNetCore.Mvc.Rendering;
using System.Globalization;

namespace IAR.MVC10.Models.CAR;

/// <summary>One page of the quotation grid (same shape as the CPM listing).</summary>
public sealed class CarAboveRiskQuotationPagedDto
{
    public const int DefaultPageSize = 50;

    public IReadOnlyList<CarAboveRiskQuotationRow> Rows { get; init; } = [];
    public int TotalRows { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }

    public static CarAboveRiskQuotationPagedDto From(IReadOnlyList<CarAboveRiskQuotationRow> all, int page)
    {
        var lastPage = Math.Max(1, (int)Math.Ceiling(all.Count / (double)DefaultPageSize));
        page = Math.Clamp(page, 1, lastPage);
        return new()
        {
            Rows = all.Skip((page - 1) * DefaultPageSize).Take(DefaultPageSize).ToList(),
            TotalRows = all.Count,
            Page = page,
            PageSize = DefaultPageSize
        };
    }
}

public sealed class CarAboveRiskQuotationListViewModel
{
    public int Page { get; set; } = 1;
    public int ProductId { get; set; } = 9;
    public int LoginType { get; set; }
    public bool Status { get; set; }

    public string HeadingName { get; set; } = "View CAR Above Quotations";
    public string Subtitle { get; set; } = "Search, review and manage saved CAR (Above) quotations";

    public string SearchMode { get; set; } = "";
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } = DateTime.Today.Year;
    public string Name { get; set; } = "";
    public string GenerateDate { get; set; } = "";

    public List<SelectListItem> Months { get; set; } = new();
    public List<SelectListItem> Years { get; set; } = new();

    public List<CarAboveRiskQuotationRow> Quotations { get; set; } = new();
    public int TotalRows => Quotations.Count;

    // Same paging defaults as the legacy ASPX (1..100000, no server paging on the
    // list page — all filtering is done in-memory after a full SP pull, matching EAR).
    public int PageSize { get; set; } = 100000;
    public int StartRow { get; set; } = 1;
    public int EndRow { get; set; } = 100000;

    public bool CanAdd { get; set; } = true;
    public bool CanEdit { get; set; } = true;
    public bool CanDelete { get; set; } = true;
    public bool CanPlacementSlip { get; set; } = true;

    public string ErrorMessage { get; set; } = "";
    public string SuccessMessage { get; set; } = "";

    /// <summary>Parses a dd/MM/yyyy string into a DateTime (returns null on failure).</summary>
    public static DateTime? ParseLegacyDate(string value)
    {
        if (DateTime.TryParseExact(
                (value ?? string.Empty).Trim(),
                "dd/MM/yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var result))
        {
            return result;
        }
        return null;
    }
}

/// <summary>
/// Mirrors the columns returned by SP_Get_CAR_Above_Risk_Desc_Header_Master.
/// Column names follow the CAR schema (Car_ prefix, not Ear_).
/// </summary>
public sealed class CarAboveRiskQuotationRow
{
    // ── Header / Quote identity ──────────────────────────────────────────────
    public long PK_Above_QuoteID { get; set; }

    /// <summary>
    /// The generated CAR quote number (e.g. 2026CAR5400ABOVE1234).
    /// The legacy SP may not always return this; the repository resolves it
    /// from the CAR header table via a metadata lookup (same pattern as EAR).
    /// </summary>
    public string UniqueNumber { get; set; } = "";

    // ── CAR-specific columns ─────────────────────────────────────────────────
    /// <summary>Record creation / generated date (legacy column Car_Cdate).</summary>
    public DateTime? Car_Cdate { get; set; }

    /// <summary>Name of the insured party (legacy column CAR_NameofInsured).</summary>
    public string CAR_NameofInsured { get; set; } = "";

    /// <summary>Project description (from CAR_Above_Risk_Desc_Master.CAR_Project_Description).</summary>
    public string CAR_Project_Description { get; set; } = "";

    /// <summary>Policy start date (from CAR_Above_Risk_Desc_Master.CAR_Policy_SDate).</summary>
    public DateTime? CAR_Policy_SDate { get; set; }

    /// <summary>Policy end date (from CAR_Above_Risk_Desc_Master.CAR_Policy_EDate).</summary>
    public DateTime? CAR_Policy_EDate { get; set; }

    /// <summary>
    /// Computed display string: "dd/MM/yyyy - dd/MM/yyyy".
    /// Falls back to the raw CAR_PolicyPeriod string if the date columns are null
    /// (defensive — in case the SP starts returning them in future).
    /// </summary>
    public string CAR_PolicyPeriod
    {
        get
        {
            if (CAR_Policy_SDate.HasValue && CAR_Policy_EDate.HasValue)
                return $"{CAR_Policy_SDate.Value:dd/MM/yyyy} - {CAR_Policy_EDate.Value:dd/MM/yyyy}";
            return _rawPolicyPeriod;
        }
        set => _rawPolicyPeriod = value ?? "";
    }
    private string _rawPolicyPeriod = "";

    /// <summary>Final calculated premium (legacy column CAR_Final_Premium).</summary>
    public decimal? CAR_Final_Premium { get; set; }

    // ── User / audit ─────────────────────────────────────────────────────────
    public string login_FirstName { get; set; } = "";

    // ── Slip / transfer status ───────────────────────────────────────────────
    /// <summary>"Yes"/"No" string indicating whether the placement slip has been generated.</summary>
    public string Generate_Slip_Status { get; set; } = "";

    /// <summary>True when the record has been transferred (placement status).</summary>
    public bool? ps_isTransfer { get; set; }
}

/// <summary>
/// Minimal projection returned by SP_Get_CAR_Above_Risk_Desc_Detail_ByQouteID.
/// Used only to find the latest QuotationID for a given QuoteID.
/// </summary>
public sealed class CarAboveRiskQuotationDetailRow
{
    public long PK_Above_QuotationID { get; set; }
}