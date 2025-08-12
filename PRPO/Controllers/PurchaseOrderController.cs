using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PRPO.Core.Entities;
using PRPO.Core.Entities.ViewModel;
using PRPO.Helpers;
using PRPO.Infrastructure.Data;
using PRPO.Services;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace PRPO.Controllers
{
    [Route("purchaseOrder")]
    public class PurchaseOrderController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
