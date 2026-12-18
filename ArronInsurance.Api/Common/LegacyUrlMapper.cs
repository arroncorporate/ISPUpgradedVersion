//using System;
//using System.Collections.Generic;

//namespace ArronInsurance.Api.Common
//{
//    public static class LegacyUrlMapper
//    {
//        private static readonly Dictionary<string, string> UrlMappings =
//            new(StringComparer.OrdinalIgnoreCase)
//            {
//                // User Master
//                ["/User_Master/User_Master.aspx"] =
//                    "/Master/UserMaster.html",

//                // Menu Master
//                ["/User_Master/Menu_Master.aspx"] =
//                    "/Master/MenuMaster.html",

//                // User Permission Master
//                ["/User_Master/User_Permission_Master.aspx"] =
//                    "/Master/UserPermission.html",

//                ["/Money/All_Risk_Calc_Master.aspx"] = "/CGL/premium-calc.html",
//                // CGL quotation list
//                ["/CGL/View_CGL_Detail.aspx"] =
//                    "/CGL/view-cgl-quotation.html",

//                ["/Fire Risk Quote/IAR_PremiumCalc.aspx?Info=6"] = "/IAR/PremiumCalc.html"
//            };

//        public static string? GetNewUrl(string? url)
//        {
//            if (string.IsNullOrWhiteSpace(url))
//                return null;

//            var cleanUrl = url.Trim();

//            // IMPORTANT:
//            // Remove ?Rqst=new / any query string before matching
//            var queryIndex = cleanUrl.IndexOf('?');

//            if (queryIndex >= 0)
//            {
//                cleanUrl = cleanUrl.Substring(0, queryIndex);
//            }

//            if (!cleanUrl.StartsWith("/"))
//            {
//                cleanUrl = "/" + cleanUrl;
//            }

//            return UrlMappings.TryGetValue(cleanUrl, out var newUrl)
//                ? newUrl
//                : null;
//        }

//        public static string Map(string? url)
//        {
//            if (string.IsNullOrWhiteSpace(url))
//                return "#";

//            var cleanUrl = url.Trim();

//            return GetNewUrl(cleanUrl) ?? cleanUrl;
//        }
//    }
//}



//using System;
//using System.Collections.Generic;

//namespace ArronInsurance.Api.Common
//{
//    public static class LegacyUrlMapper
//    {
//        private static readonly Dictionary<string, string> UrlMappings =
//            new(StringComparer.OrdinalIgnoreCase)
//            {
//                ["/User_Master/User_Master.aspx"] =
//                    "/Master/UserMaster.html",

//                ["/User_Master/Menu_Master.aspx"] =
//                    "/Master/MenuMaster.html",

//                ["/User_Master/User_Permission_Master.aspx"] =
//                    "/Master/UserPermission.html",

//                ["/Money/All_Risk_Calc_Master.aspx"] =
//                    "/CGL/premium-calc.html",

//                ["/CGL/View_CGL_Detail.aspx"] =
//                    "/CGL/view-cgl-quotation.html",

//                // IAR Premium Calculation
//                ["/Fire Risk Quote/IAR_PremiumCalc.aspx"] =
//                    "/IAR/PremiumCalc.html",

//                ["/Fire Risk Quote/View_IAR_Industrial_Detail.aspx"] = "/IARQuotation/Index.html",

//                ["/EEI/PEEI_Risk_Calc_Master.aspx"] = "/EEI/PEEI_Risk_Calc_Master.html",

//                // PEEI Premium Calculation Details
//                ["/EEI/View_PEEI_PremiumCalc_Detail.aspx"] =
//                    "/EEI/View_PEEI_PremiumCalc_Detail.html"
//            };

//        public static string? GetNewUrl(string? url)
//        {
//            if (string.IsNullOrWhiteSpace(url))
//                return null;

//            var cleanUrl = url.Trim();

//            // Remove query string before matching the path.
//            var queryIndex = cleanUrl.IndexOf('?');

//            if (queryIndex >= 0)
//                cleanUrl = cleanUrl.Substring(0, queryIndex);

//            // Decode spaces such as %20.
//            cleanUrl = Uri.UnescapeDataString(cleanUrl);

//            if (!cleanUrl.StartsWith("/"))
//                cleanUrl = "/" + cleanUrl;

//            return UrlMappings.TryGetValue(cleanUrl, out var newUrl)
//                ? newUrl
//                : null;
//        }

//        public static string Map(string? url)
//        {
//            if (string.IsNullOrWhiteSpace(url))
//                return "#";

//            var cleanUrl = url.Trim();
//            var mappedUrl = GetNewUrl(cleanUrl);

//            if (mappedUrl == null)
//                return cleanUrl;

//            // Preserve query parameters such as Info=6.
//            var queryIndex = cleanUrl.IndexOf('?');

//            if (queryIndex >= 0)
//                mappedUrl += cleanUrl.Substring(queryIndex);

//            return mappedUrl;
//        }
//    }
//} hhh


using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.WebUtilities;

namespace ArronInsurance.Api.Common
{
    public static class LegacyUrlMapper
    {
        private static readonly Dictionary<string, string> UrlMappings =
            new(StringComparer.OrdinalIgnoreCase)
            {
                // Fire Non-Industrial
                ["/Fire Risk Quote/NonIndustrial_Fire_PremiumCalc.aspx"] =
                    "/Fire_NonIndustrial/PremiumCalc.html",

                ["/Fire Risk Quote/View_NonIndustrial_Detail.aspx"] =
                    "/Fire_NonIndustrial/View_Fire_NonIndustrial_Detail.html",

                // Fire Industrial
                ["/Fire Risk Quote/Industrial_Fire_PremiumCalc.aspx"] =
                    "/Fire_Industrial/PremiumCalc.html",

                ["/Fire Risk Quote/View_Industrial_Detail.aspx"] =
                    "/Fire_Industrial/View_Fire_Industrial_Detail.html",

                // Utilities Industrial
                ["/Fire Risk Quote/Utilities_Industrial_PremiumCalc.aspx"] =
                    "/Utilities/PremiumCalc.html",

                ["/Fire Risk Quote/View_Utilities_Industrial_Detail.aspx"] =
                    "/Utilities/View_Utilities_Industrial_Detail.html",

                // Fire Storage
                ["/Fire Risk Quote/Storage_Fire_PremiumCalc.aspx"] =
                    "/Storage_Fire/PremiumCalc.html",

                ["/Fire Risk Quote/View_Storage_Industrial_Detail.aspx"] =
                    "/Storage_Fire/View_Storage_Fire_Detail.html",

                // Tanks
                ["/Fire Risk Quote/Tanks_Industrial_PremiumCalc.aspx"] =
                     "/Tanks_Industrial/PremiumCalc.html",

                ["/Fire Risk Quote/View_Tanks_Industrial_Detail.aspx"] =
                 "/Tanks_Industrial/View_Tanks_Industrial_Detail.html",

                // BSUS / BLUS
                ["/Fire Risk Quote/Fire_SME_PremiumCalc.aspx"] =
                 "/BSUS_BLUS/PremiumCalc.html",

                ["/Fire Risk Quote/View_SME_Details.aspx"] =
                 "/BSUS_BLUS/View_Details.html",

                ["/Fire Risk Quote/Fire_SME_print_policy.aspx"] =
                 "/BSUS_BLUS/GenerateSlip.html",

                ["/Fire_Industrial/Fire_SME_print_policy.aspx"] =
                 "/BSUS_BLUS/GenerateSlip.html",

                ["/BSUS_BLUS/Fire_SME_print_policy.aspx"] =
                 "/BSUS_BLUS/GenerateSlip.html",


                ["/User_Master/User_Master.aspx"] =
                    "/Master/UserMaster.html",

                ["/User_Master/Menu_Master.aspx"] =
                    "/Master/MenuMaster.html",

                ["/User_Master/User_Permission_Master.aspx"] =
                    "/Master/UserPermission.html",

                ["/Money/All_Risk_Calc_Master.aspx"] =
                    "/CGL/premium-calc.html",

                ["/CGL/CGL_PremiumCalc.aspx"] =
                    "/CGL/premium-calc.html",

                ["/CGL/View_CGL_Detail.aspx"] =
                    "/CGL/view-cgl-quotation.html",

                // IAR Premium Calculation
                ["/Fire Risk Quote/IAR_PremiumCalc.aspx"] =
                    "/IAR/PremiumCalc.html",

                ["/Fire Risk Quote/View_IAR_Industrial_Detail.aspx"] =
                    "/IAR/Index.html",

                ["/EEI/PEEI_Risk_Calc_Master.aspx"] =
                    "/EEI/PEEI_Risk_Calc_Master.html",

                ["/Fire Risk Quote/SAT_PremiumCalc.aspx"] = "SAT/sat-premium-calc.html",

                ["/Fire Risk Quote/View_SAT_PremiumCalc_Detail.aspx"] = "SAT/view-sat-quotation.html",

                ["/EntityMigration.aspx"] = "Master/EntityMigration.html",

                // PEEI Premium Calculation Details
                ["/EEI/View_PEEI_PremiumCalc_Detail.aspx"] =
                    "/EEI/View_PEEI_PremiumCalc_Detail.html",

                ["/Money/Burglary_Risk_Calc_Master.aspx"] =
                    "/Burglary/burglary-calc.html",

                ["/Money/View_Burglary_Risk_Calc.aspx"] =
                    "/Burglary/view-quotation.html",

                ["/Engineering Risk/Engineering_Above_Risk_Calc_Master.aspx"] = "Engineering/premium-calc.html",
                ["/Engineering Risk/View_Engineering_Above_Risk_Calc.aspx"] = "Engineering/engineering-above-quotation.html",

                // Marine premium calculator
                ["/Marine Insurance/Marine_Import.aspx"] = "/Marine/premium-calc.html",

                // Marine quotation list
                ["/Marine Insurance/View_Industrial_Detail.aspx"] = "/Marine/view-quotation.html",

                // Marine slip generation
                ["/Marine Insurance/Marine_GenerateSlip.aspx"] = "/Marine/generate-slip.html"
,
                ["/Default.aspx"] = "/Default.html"

            };


        public static string? GetNewUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var cleanUrl = url.Trim();

            // Remove query string before matching the path
            var queryIndex = cleanUrl.IndexOf('?');

            var queryString = queryIndex >= 0 ? cleanUrl[queryIndex..] : "";
            if (queryIndex >= 0)
                cleanUrl = cleanUrl.Substring(0, queryIndex);

            // Support URLs containing encoded spaces
            cleanUrl = Uri.UnescapeDataString(cleanUrl);

            if (!cleanUrl.StartsWith("/"))
                cleanUrl = "/" + cleanUrl;

            if (cleanUrl.Equals("/Money/All_Risk_Calc_Master.aspx", StringComparison.OrdinalIgnoreCase) ||
                cleanUrl.Equals("/Money/View_All_Risk_Calc.aspx", StringComparison.OrdinalIgnoreCase))
            {
                var query = QueryHelpers.ParseQuery(queryString);
                if (query.TryGetValue("Info", out var productValues) &&
                    int.TryParse(productValues.ToString(), out var productId))
                {
                    if (productId == 44)
                    {
                        return cleanUrl.Equals("/Money/All_Risk_Calc_Master.aspx", StringComparison.OrdinalIgnoreCase)
                            ? "/CGL/premium-calc.html"
                            : "/CGL/view-cgl-quotation.html";
                    }

                    if (productId is 40 or 41 or 42 or 50)
                    {
                        return cleanUrl.Equals("/Money/All_Risk_Calc_Master.aspx", StringComparison.OrdinalIgnoreCase)
                            ? "/AllRisk/all-risk-calc.html"
                            : "/AllRisk/view-quotation.html";
                    }
                }
            }

            return UrlMappings.TryGetValue(cleanUrl, out var newUrl)
                ? newUrl
                : null;
        }

        public static string Map(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return "#";

            var cleanUrl = url.Trim();
            var mappedUrl = GetNewUrl(cleanUrl);

            if (mappedUrl == null)
                return cleanUrl;

            // Preserve query parameters such as Info=49
            var queryIndex = cleanUrl.IndexOf('?');

            if (queryIndex >= 0)
                mappedUrl += cleanUrl.Substring(queryIndex);

            return mappedUrl;
        }
    }
}
