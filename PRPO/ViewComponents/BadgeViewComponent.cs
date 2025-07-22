// ViewComponents/BadgeViewComponent.cs
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace YourNamespace.ViewComponents
{
    public class BadgeViewComponent : ViewComponent
    {
        public async Task<IViewComponentResult> InvokeAsync(string value, string type)
        {
            var model = new BadgeModel
            {
                Value = value,
                Type = type ?? "secondary",
                CssClass = GetBadgeCssClass(type)
            };

            return View(model);
        }

        private string GetBadgeCssClass(string type)
        {
            // Di sini kita bisa tambah logic fleksibel
            // Contoh untuk Bootstrap 5+
            return type?.ToLower() switch
            {
                "primary" => "bg-blue-100 text-blue-800 text-sm font-semibold me-2 px-3 py-1 rounded-full",
                "success" => "bg-green-100 text-green-800 text-sm font-semibold me-2 px-3 py-1 rounded-full",
                "danger" => "bg-red-100 text-red-800 text-sm font-semibold me-2 px-3 py-1 rounded-full  whitespace-nowrap",
                "warning" => "bg-yellow-100 text-yellow-800 text-sm font-semibold me-2 px-3 py-1 rounded-full",
                "dark" => "bg-gray-100 text-gray-800 text-sm font-semibold me-2 px-3 py-1 rounded-full",
                _ => "bg-secondary text-white" 
            };
        }
    }

    public class BadgeModel
    {
        public string Value { get; set; }
        public string Type { get; set; }
        public string CssClass { get; set; }
    }
}