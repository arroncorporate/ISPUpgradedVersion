using IAR.MVC10.Repositories.Engineering;
using IAR.MVC10.Services.Engineering;
using Microsoft.Extensions.DependencyInjection;

namespace IAR.MVC10.Configuration;

public static class EngineeringAboveRiskServiceCollectionExtensions
{
    public static IServiceCollection AddEngineeringAboveRiskQuotation(this IServiceCollection services)
    {
        services.AddScoped<IEngineeringAboveRiskQuotationRepository, EngineeringAboveRiskQuotationRepository>();
        services.AddScoped<IEngineeringAboveRiskQuotationService, EngineeringAboveRiskQuotationService>();
        return services;
    }
}
