using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MudBlazorCrmApp.Data;
using MudBlazorCrmApp.Models;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// A first start that created the Administrator role and then failed (weak bootstrap password) must
/// not leave the database permanently half-seeded: the next start has to finish the job.
/// </summary>
public class SeedDataResumeTests
{
    private static IConfiguration Config(string email, string password) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:AdminEmail"] = email,
            ["Seed:AdminPassword"] = password,
        }).Build();

    [Fact]
    public async Task FailedBootstrap_DoesNotBlockTheNextStart()
    {
        // One shared open connection keeps the in-memory database alive across scopes.
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        await using var provider = services.BuildServiceProvider();

        using (var setup = provider.CreateScope())
            await setup.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreatedAsync();

        // Each RunAsync gets its own scope, like two separate application starts.
        await RunSeedAsync(provider, Config("admin@example.test", "a"));
        using (var check = provider.CreateScope())
        {
            var sp = check.ServiceProvider;
            Assert.Empty(sp.GetRequiredService<UserManager<ApplicationUser>>().Users.ToList());
            Assert.True(await sp.GetRequiredService<RoleManager<IdentityRole>>().RoleExistsAsync("Administrator"));
        }

        await RunSeedAsync(provider, Config("admin@example.test", "Str0ng!Passw0rd#1"));
        using var verify = provider.CreateScope();
        var users = verify.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = Assert.Single(users.Users.ToList());
        Assert.True(await users.IsInRoleAsync(admin, "Administrator"));
    }

    private static async Task RunSeedAsync(IServiceProvider provider, IConfiguration config)
    {
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;
        await SeedData.RunAsync(
            sp.GetRequiredService<ApplicationDbContext>(), sp,
            sp.GetRequiredService<UserManager<ApplicationUser>>(), config, isDevelopment: false);
    }
}
