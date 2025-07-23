using Microsoft.AspNetCore.Http;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System.Security.Claims;

public class PermissionService : IPermissionService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly AppDbContext _dbContext;

    public PermissionService(IHttpContextAccessor httpContextAccessor, AppDbContext dbContext)
    {
        _httpContextAccessor = httpContextAccessor;
        _dbContext = dbContext;
    }

    public bool HasButtonAccess(string buttonId)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user == null || !user.Identity.IsAuthenticated)
            return false;

        var roleClaim = user.FindFirst(ClaimTypes.Role)?.Value;
        if (string.IsNullOrEmpty(roleClaim))
            return false;

        return _dbContext.UtilGroupButtonPermissions
            .Any(p => p.GroupID == roleClaim && p.ButtonID == buttonId && p.IsAllowed);
    }
}