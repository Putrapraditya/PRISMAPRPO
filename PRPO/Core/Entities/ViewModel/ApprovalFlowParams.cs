// Models/ApprovalFlowParams.cs
using Microsoft.AspNetCore.Mvc;

public class ApprovalFlowParams
{
    public string ActionUrl { get; set; } = default!;
    public string ItemId { get; set; } = default!;
    public string NewStatus { get; set; } = default!;
    public string? Title { get; set; } = "Silakan Masukkan PIN Anda";
    public int PinLength { get; set; } = 6;
}

// ViewComponents/ApprovalFlowViewComponent.cs

public class ApprovalFlowViewComponent : ViewComponent
{
    public IViewComponentResult Invoke(ApprovalFlowParams vm)
        => View("ApprovalFlow", vm); // Views/Shared/Components/ApprovalFlow/ApprovalFlow.cshtml
}
