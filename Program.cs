using CampusIstu.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var isDemo = builder.Configuration.GetValue<bool>("Campus:Demo");
var dataDirectory = Path.GetFullPath(builder.Configuration["Campus:DataDirectory"] ?? builder.Environment.ContentRootPath);
Directory.CreateDirectory(dataDirectory);

var demoDatabase = Path.Combine(dataDirectory, "campus-demo.db");
var productionDatabase = Path.Combine(dataDirectory, "campus.db");
var connection = isDemo
    ? new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(dataDirectory, "campus-public-demo.db") }.ToString()
    : builder.Configuration.GetConnectionString("Campus") ??
        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = builder.Environment.IsDevelopment() ? demoDatabase : productionDatabase
        }.ToString();

if (builder.Configuration["Campus:DataDirectory"] is not null)
{
    var keys = Directory.CreateDirectory(Path.Combine(dataDirectory, "keys"));
    builder.Services.AddDataProtection().PersistKeysToFileSystem(keys).SetApplicationName("CampusIstu");
}

builder.Services.AddRazorPages(options =>
    options.Conventions.AddPageRoute("/Support/Requests", "requests/new"));
switch (builder.Configuration["Campus:Provider"]?.ToLowerInvariant())
{
    case null:
    case "sqlite":
        builder.Services.AddDbContext<CampusDb>(options => options.UseSqlite(connection));
        break;
    case "postgresql":
        var key = isDemo ? "CampusDemoPostgres" : "CampusPostgres";
        var postgres = builder.Configuration.GetConnectionString(key);
        if (string.IsNullOrWhiteSpace(postgres))
            throw new InvalidOperationException($"Configure ConnectionStrings:{key} to use PostgreSQL.");
        builder.Services.AddDbContext<CampusDb, PostgresCampusDb>(options => options.UseNpgsql(postgres));
        break;
    default:
        throw new InvalidOperationException("Campus:Provider must be SQLite or PostgreSQL.");
}
builder.Services.AddIdentity<IdentityUser, IdentityRole>()
    .AddEntityFrameworkStores<CampusDb>();
var secureCookies = builder.Configuration.GetValue<bool>("Campus:SecureCookies");
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account";
    options.AccessDeniedPath = "/account";
    if (secureCookies)
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
if (isDemo)
    builder.Services.AddHostedService<DemoResetService>();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var services = scope.ServiceProvider;
    await services.GetRequiredService<CampusDb>().Database.MigrateAsync();
    await DemoAccounts.InitializeAsync(services, isDemo || app.Environment.IsDevelopment());
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/healthz", async (CampusDb db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok("healthy")
        : Results.StatusCode(503));
app.MapRazorPages();
app.Run();
