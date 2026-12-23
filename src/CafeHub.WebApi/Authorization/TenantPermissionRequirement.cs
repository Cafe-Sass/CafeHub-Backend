using CafeHub.Application.Identity;
using Microsoft.AspNetCore.Authorization;

namespace CafeHub.WebApi.Authorization
{
    public sealed record TenantPermissionRequirement(string Code, TenantPermissionScope Scope) : IAuthorizationRequirement;
}
