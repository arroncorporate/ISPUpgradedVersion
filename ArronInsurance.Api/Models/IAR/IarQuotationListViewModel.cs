using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Models.IAR;

public sealed class IarQuotationListViewModel
{
    public string HeadingName { get; set; } = "View IAR";
    public int ProductId { get; set; }
    public int LoginType { get; set; }
    public bool Status { get; set; }

    public int LocationId { get; set; }
    public bool ShowLocation { get; set; }
    public List<SelectListItem> Locations { get; set; } = [];

    public List<IarQuotationListRow> Quotations { get; set; } = [];
    public List<IarQuotationDetailRow> Details { get; set; } = [];

    public bool ShowDetail { get; set; }
    public long SelectedQuoteId { get; set; }
    public long SelectedQuotationId { get; set; }
    public string SelectedInsuredName { get; set; } = "";

    public int PageSize { get; set; } = 50;
    public int StartRow { get; set; } = 1;
    public int EndRow { get; set; } = 50;
    public int TotalRows { get; set; }
    public bool ShowPaging => TotalRows > PageSize;
    public List<SelectListItem> Pages { get; set; } = [];
    public string SelectedPage { get; set; } = "1-50";

    public string ErrorMessage { get; set; } = "";

    public bool ByMonth { get; set; }
    public bool ByName { get; set; }
    public bool ByDate { get; set; }
    public bool CombineFilters { get; set; }
    public int Month { get; set; }
    public int Year { get; set; } = DateTime.Today.Year;
    public string Name { get; set; } = "";
    public string GenerateDate { get; set; } = "";

    public bool CanEdit { get; set; } = true;
    public bool CanDelete { get; set; } = true;
    public bool CanPlacementSlip { get; set; } = true;

    public static DateTime ParseLegacyDate(string value)
    {
        return DateTime.TryParseExact(
            value,
            "dd/MM/yyyy",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var result)
            ? result
            : new DateTime(1800, 1, 1);
    }
}

public sealed class IarQuotationListRow
{
    public int Row { get; set; }
    public long IAR_QuoteId { get; set; }

    public string? UniqueNumber { get; set; }

    // Detail quotation ID used by the static HTML edit/generate-slip pages.
    // The legacy header SP does not always return this value, so the API enriches it.
    public long IAR_QuotationID { get; set; }
    public DateTime? IAR_Cdate { get; set; }
    public DateTime? ps_Cdate { get; set; }
    public string IAR_InsuredName { get; set; } = "";
    public string IAR_Occupancy { get; set; } = "";
    public decimal IAR_PayablePremium { get; set; }
    public string login_FirstName { get; set; } = "";
    public bool ps_isPrint { get; set; }
    public bool ps_isTransfer { get; set; }
    public int ProductID { get; set; }
    public int TotalRow { get; set; }
}

public sealed class IarQuotationDetailRow
{
    public long IAR_QuotationID { get; set; }
    public long IAR_QuoteId { get; set; }
    public DateTime? IAR_CDate { get; set; }
    public string IAR_InsuredName { get; set; } = "";
    public string Ins_companyName { get; set; } = "";
    public decimal IAR_PayablePremium { get; set; }
    public int ProductID { get; set; }
}
