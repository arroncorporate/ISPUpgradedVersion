using System.Globalization;

namespace IAR.MVC10.Models.Utilities;

public sealed class UtilitiesIndustrialQuotationListViewModel
{
    public string SearchMode { get; set; } = "";
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } = DateTime.Today.Year;
    public string Name { get; set; } = "";
    public string GenerateDate { get; set; } = "";
    public int LocationId { get; set; }
}

public sealed class UtilitiesIndustrialQuotationRow
{
    public long util_QuoteId { get; set; }
    public long QuoteId { get => util_QuoteId; set => util_QuoteId = value; }
    public DateTime? util_Cdate { get; set; }
    public DateTime? ps_Cdate { get; set; }
    public string UniqueNumber { get; set; } = "";
    public string util_InsuredName { get; set; } = "";
    public string util_Occupancy { get; set; } = "";
    public decimal? util_PayablePremium { get; set; }
    public string login_FirstName { get; set; } = "";
    public bool? ps_isPrint { get; set; }
    public bool? ps_isTransfer { get; set; }
    public int TotalRow { get; set; }
}

public sealed class UtilitiesIndustrialQuotationDetailRow
{
    public long util_QuotationID { get; set; }
    public string util_InsuredName { get; set; } = "";
    public DateTime? util_CDate { get; set; }
    public string Ins_companyName { get; set; } = "";
    public decimal? util_PayablePremium { get; set; }
}
