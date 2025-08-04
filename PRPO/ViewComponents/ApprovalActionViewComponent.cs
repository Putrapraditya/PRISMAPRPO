using Microsoft.AspNetCore.Mvc;
using PRPO.Core.Entities.ViewModel;

namespace PRPO.ViewComponents
{
    public class ApprovalActionViewComponent : ViewComponent
    {
        public IViewComponentResult Invoke(ApprovalActionViewModel model)
        {
            return View(model);
        }
    }
}
