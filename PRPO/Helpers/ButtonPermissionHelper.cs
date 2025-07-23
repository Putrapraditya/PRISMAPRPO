using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System.Security.Claims;

public static class ButtonPermissionHelper
{
    public static bool HasButtonAccess(this IHtmlHelper html, string buttonId)
    {
        var httpContext = html.ViewContext.HttpContext;
        var user = httpContext.User;
        
        // Make sure role claim type matches what's stored in the database
        var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value;
        if (string.IsNullOrEmpty(roleClaim)) 
        {
            // Add debug logging
            System.Diagnostics.Debug.WriteLine($"No role claim found for user {user.Identity?.Name}");
            return false;
        }
        
        // Check if permission exists in database
        var dbContext = html.ViewContext.HttpContext.RequestServices.GetService(typeof(AppDbContext)) as AppDbContext;
        if (dbContext == null)
        {
            System.Diagnostics.Debug.WriteLine("AppDbContext is null");
            return false;
        }
        
        var hasAccess = dbContext.UtilGroupButtonPermissions
            .Any(p => p.GroupID == roleClaim && p.ButtonID == buttonId && p.IsAllowed);
            
        System.Diagnostics.Debug.WriteLine($"Permission check - Role: {roleClaim}, Button: {buttonId}, HasAccess: {hasAccess}");
        
        return hasAccess;
    }
}