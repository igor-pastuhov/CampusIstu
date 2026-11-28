using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CampusIstu.Pages.Support;

public class AccountModel(SignInManager<IdentityUser> signIn, IWebHostEnvironment environment, IConfiguration configuration) : PageModel
{
    public bool IsDemo => environment.IsDevelopment() || configuration.GetValue<bool>("Campus:Demo");

    [BindProperty, Required, StringLength(100)]
    public string Login { get; set; } = "";

    [BindProperty, Required, StringLength(128)]
    public string Password { get; set; } = "";

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!ModelState.IsValid)
            return Page();

        var result = await signIn.PasswordSignInAsync(Login.Trim(), Password, false, lockoutOnFailure: true);
        if (result.Succeeded)
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/requests");

        ModelState.AddModelError("", "Войти не удалось. Проверьте данные или повторите попытку позже.");
        return Page();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/");
    }
}
