using Microsoft.AspNetCore.Mvc.Rendering;
using System.Globalization;

namespace IAR.MVC10.Models.Engineering;

public sealed class EngineeringAboveRiskQuotationListViewModel
{
    public int ProductId { get; set; }
    public int LoginType { get; set; }
    public bool Status { get; set; }

    public string HeadingName { get; set; } = "View Engineering Above Quotations";
    public string Subtitle { get; set; } = "Search, review and manage saved Engineering (Above) quotations";

    public string SearchMode { get; set; } = "";
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } = DateTime.Today.Year;
    public string Name { get; set; } = "";
    public string GenerateDate { get; set; } = "";

    public List<SelectListItem> Months { get; set; } = new List<SelectListItem>();
    public List<SelectListItem> Years { get; set; } = new List<SelectListItem>();

    public List<EngineeringAboveRiskQuotationRow> Quotations { get; set; } = new List<EngineeringAboveRiskQuotationRow>();
    public int TotalRows => Quotations.Count;

    // Mirrors the IAR MVC list model so the Razor UI can be reused consistently.
    // The legacy EAR page does not do server paging; it requests 1..100000 from the EAR SP.
    public int PageSize { get; set; } = 100000;
    public int StartRow { get; set; } = 1;
    public int EndRow { get; set; } = 100000;

    // Legacy permission values were populated through common.GetPermission().
    // The uploaded source does not include that method, so the MVC migration keeps the
    // same action flags and defaults them to true, matching the uploaded IAR MVC pattern.
    public bool CanAdd { get; set; } = true;
    public bool CanEdit { get; set; } = true;
    public bool CanDelete { get; set; } = true;
    public bool CanPlacementSlip { get; set; } = true;

    public string ErrorMessage { get; set; } = "";
    public string SuccessMessage { get; set; } = "";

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

public sealed class EngineeringAboveRiskQuotationRow
{
    public long PK_Above_QuoteID { get; set; }
    public string UniqueNumber { get; set; } = "";
    public DateTime? Ear_Cdate { get; set; }
    public DateTime? ps_Cdate { get; set; }
    public string Ear_NameOfInsured { get; set; } = "";
    public decimal? Ear_Final_Premium { get; set; }
    public string login_FirstName { get; set; } = "";
    public string Generate_Slip_Status { get; set; } = "";
    public bool? ps_isTransfer { get; set; }
}
