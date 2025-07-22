using Microsoft.AspNetCore.Authorization;

namespace PRPO.Service
{
    public static class AuthorizationPolicies
    {
        public static void AddPolicies(AuthorizationOptions options)
        {
            options.AddPolicy("RequireAdminRole", policy => policy.RequireRole("Admin"));
            options.AddPolicy("RequireSuperAdminRole", policy => policy.RequireRole("SuperAdmin"));
        }
    }
}