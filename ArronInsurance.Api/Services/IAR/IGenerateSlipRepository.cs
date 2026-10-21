using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using IAR.MVC10.Models.IAR;

namespace IAR.MVC10.Services.IAR;

public interface IGenerateSlipRepository
{
    Task<GenerateSlipViewModel?> GetAsync(
        long quoteId,
        long quotationId,
        int productId,
        CancellationToken ct);

    Task<IReadOnlyList<ArronInsurance.Api.Models.Common.EmailRecipientViewModel>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken ct);
}
