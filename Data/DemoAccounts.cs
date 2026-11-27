using Microsoft.AspNetCore.Identity;

namespace CampusIstu.Data;

public static class DemoAccounts
{
    public const string Student = "Student";
    public const string Staff = "Staff";

    public static async Task InitializeAsync(IServiceProvider services, bool development)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Student, Staff })
        {
            if (!await roles.RoleExistsAsync(role))
                EnsureSuccess(await roles.CreateAsync(new IdentityRole(role)));
        }

        if (!development)
            return;

        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var accounts = new[] { ("student", Student), ("student2", Student), ("support", Staff), ("support2", Staff) };
        foreach (var (name, role) in accounts)
        {
            var user = await users.FindByNameAsync(name);
            if (user is null)
            {
                user = new IdentityUser(name);
                EnsureSuccess(await users.CreateAsync(user, "CampusDemo!2026"));
            }

            if (!await users.IsInRoleAsync(user, role))
                EnsureSuccess(await users.AddToRoleAsync(user, role));
        }
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
    }
}
