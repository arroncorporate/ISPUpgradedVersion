using IAR.MVC10.Models.IAR;

namespace IAR.MVC10.Services.IAR;

public interface IIARPremiumService
{
    void Recalculate(IarPremiumCalcViewModel model);
    void RecalculateLocation(IarPremiumCalcViewModel model, IarLocationViewModel location);
}
