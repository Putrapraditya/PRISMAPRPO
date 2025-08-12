using Microsoft.AspNetCore.Mvc;
using PRPO.Core.Entities.ViewModel;
using System.Threading.Tasks;

namespace PRPO.ViewComponents
{
    public class PinModalViewComponent : ViewComponent
    {
        public IViewComponentResult Invoke(PinModalViewModel model)
        {
            return View("~/Views/Shared/_PinModal.cshtml", model);
        }
    }
}
