using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Middlewares;

namespace PRPO.Controllers
{
    public class MsJadwalController : Controller
    {

        public MsJadwalController()
        {
           

        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
           
            return View();
        }


        [HttpGet]
        public async Task<IActionResult> Edit()
        {

            return View();
        }


        [HttpGet]
        public async Task<IActionResult> ViewJadwal ()
        {

            return View();
        }

    }
}
