using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MiniRag.Core.Features.Security;

namespace MiniRag.Infrastructure.Persistence;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(Permissions.AdminRole))
        {
            await roleManager.CreateAsync(new IdentityRole(Permissions.AdminRole));
        }

        var username = configuration["Admin:Username"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var admin = await userManager.FindByNameAsync(username);
        if (admin is null)
        {
            admin = new IdentityUser { UserName = username };
            var created = await userManager.CreateAsync(admin, password);
            if (!created.Succeeded)
            {
                return;
            }
        }

        if (!await userManager.IsInRoleAsync(admin, Permissions.AdminRole))
        {
            await userManager.AddToRoleAsync(admin, Permissions.AdminRole);
        }
    }
}
