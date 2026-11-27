using CampusIstu.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages(options =>
    options.Conventions.AddPageRoute("/Support/Requests", "requests/new"));
builder.Services.AddDbContext<CampusDb>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Campus") ?? (builder.Environment.IsDevelopment() ? "Data Source=campus-demo.db" : "Data Source=campus.db")));
builder.Services.AddIdentity<IdentityUser, IdentityRole>()
    .AddEntityFrameworkStores<CampusDb>();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account";
    options.AccessDeniedPath = "/account";
});

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var services = scope.ServiceProvider;
    await services.GetRequiredService<CampusDb>().Database.MigrateAsync();
    await DemoAccounts.InitializeAsync(services, app.Environment.IsDevelopment());
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();
