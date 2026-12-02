using CHS.BLL.Common;
using CHS.DAL.Entites.Identity;
using Microsoft.AspNetCore.Identity;

namespace Credit_Hours_System.Api.Infrastructure
{
    /// <summary>
    /// Creates the Admin, Student and Instructor roles, and the first admin account when the
    /// "SeedAdmin" config section has a UserName, Email and Password (keep that password in user secrets).
    /// </summary>
    public static class IdentitySeeder
    {
        public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
        {
            using var scope = services.CreateScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

            foreach (var role in AppRoles.All)
            {
                if (!await roleManager.RoleExistsAsync(role))
                    await roleManager.CreateAsync(new IdentityRole(role));
            }

            var userName = configuration["SeedAdmin:UserName"];
            var email = configuration["SeedAdmin:Email"];
            var password = configuration["SeedAdmin:Password"];
            if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                return;

            var admin = await userManager.FindByNameAsync(userName);
            if (admin == null)
            {
                admin = new AppUser { UserName = userName, Email = email, DisplayName = "Administrator" };
                var created = await userManager.CreateAsync(admin, password);
                if (!created.Succeeded)
                {
                    logger.LogWarning("Could not create seed admin: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                    return;
                }
            }

            if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
                await userManager.AddToRoleAsync(admin, AppRoles.Admin);
        }
    }
}
