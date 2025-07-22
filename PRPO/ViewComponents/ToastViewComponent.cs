using Microsoft.AspNetCore.Mvc;

public class ToastViewComponent : ViewComponent
{
    public IViewComponentResult Invoke()
    {
        return View();
    }
}
