using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OData;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OData.ModelBuilder;
using Scalar.AspNetCore;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using MudBlazorCrmApp.Data;
using MudBlazorCrmApp.Filters;
using MudBlazorCrmApp.Models;
using MudBlazorCrmApp.Services;
using MudBlazorCrmApp.Services.Agent;
using MudBlazorCrmApp.Shared.Models;
using Microsoft.Extensions.Options;
using Serilog;

Environment.CurrentDirectory = AppContext.BaseDirectory;

var webRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot");

if (!Directory.Exists(webRootPath))
{
    Directory.CreateDirectory(webRootPath);
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RouteOptions>(options =>
{
    options.LowercaseUrls = true;
    options.LowercaseQueryStrings = true;
});

// Add services to the container.
ODataConventionModelBuilder modelBuilder = new();
modelBuilder.EntitySet<Address>("Address");
modelBuilder.EntitySet<Vendor>("Vendor");
modelBuilder.EntitySet<Customer>("Customer");
modelBuilder.EntitySet<Contact>("Contact");
modelBuilder.EntitySet<Reward>("Reward");
modelBuilder.EntitySet<ProductCategory>("ProductCategory");
modelBuilder.EntitySet<ServiceCategory>("ServiceCategory");
modelBuilder.EntitySet<Opportunity>("Opportunity");
modelBuilder.EntitySet<Lead>("Lead");
modelBuilder.EntitySet<Product>("Product");
modelBuilder.EntitySet<Service>("Service");
modelBuilder.EntitySet<Sale>("Sale");
modelBuilder.EntitySet<SupportCase>("SupportCase");
modelBuilder.EntitySet<TodoTask>("TodoTask");
modelBuilder.EntitySet<Activity>("Activity");
modelBuilder.EntitySet<Tag>("Tag");
modelBuilder.EntitySet<EntityTag>("EntityTag");
modelBuilder.EntitySet<ApplicationUserDto>("User");
modelBuilder.EntitySet<ActivityLog>("ActivityLog");
modelBuilder.EntitySet<AuditLog>("AuditLog");
modelBuilder.EntitySet<Communication>("Communication");
modelBuilder.EntitySet<Notification>("Notification");
modelBuilder.EntitySet<Attachment>("Attachment");
modelBuilder.EntitySet<EmailTemplate>("EmailTemplate");


builder.Services.AddControllers(options => options.Filters.Add<ApiExceptionFilter>())
    .AddOData(options => options.EnableQueryFeatures().AddRouteComponents("odata", modelBuilder.GetEdmModel()))
    .AddJsonOptions(options => options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);

builder.Services.AddScoped<DeleteGuard>();

builder.Services.AddOpenApi();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddAuthorization();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlite(builder.Configuration.GetConnectionString("ApplicationDbContext"));
});

builder.Services.AddRazorPages();

builder.Services.AddSingleton<EmailService>();

builder.Services.AddIdentityApiEndpoints<ApplicationUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddRateLimiter(options =>
{
    // Window Rate Limiter
    options.AddFixedWindowLimiter("Fixed", opt =>
    {
        opt.Window = TimeSpan.FromMinutes(1);
        opt.PermitLimit = 100;
        opt.QueueLimit = 0;
        opt.AutoReplenishment = true;
    });

    // Sliding Window Rate Limiter
    options.AddSlidingWindowLimiter("Sliding", opt =>
    {
        opt.Window = TimeSpan.FromSeconds(10);
        opt.PermitLimit = 4;
        opt.QueueLimit = 2;
        opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        opt.SegmentsPerWindow = 2;

    });

    // Token Bucket Rate Limiter
    options.AddTokenBucketLimiter("Token", opt =>
    {
        opt.TokenLimit = 4;
        opt.QueueLimit = 2;
        opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        opt.ReplenishmentPeriod = TimeSpan.FromSeconds(10);
        opt.TokensPerPeriod = 4;
        opt.AutoReplenishment = true;

    });

    //Concurrency Limiter
    options.AddConcurrencyLimiter("Concurrency", opt =>
    {
        opt.PermitLimit = 10;
        opt.QueueLimit = 2;
        opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;

    });

    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int) retryAfter.TotalSeconds).ToString(NumberFormatInfo.InvariantInfo);

            await context.HttpContext.Response.WriteAsync(
                $"Too many requests. Please try again after {retryAfter.TotalMinutes} minute(s). " +
                $"Read more about our rate limits at https://www.radendpoint.com/faq/.", cancellationToken: token);
        }
        else
        {
            await context.HttpContext.Response.WriteAsync(
                "Too many requests. Please try again later. " +
                "Read more about our rate limits at https://www.radendpoint.com/faq/.", cancellationToken: token);
        }
    };
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.All;
});

builder.Services.AddScoped<ImageService>();

builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection(AgentOptions.SectionName));
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("Loopback")
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        // The target is always loopback (AgentDataService.ResolveLoopbackBase enforces it), so the
        // self-signed Kestrel dev cert cannot come from a public CA. Traffic never leaves the machine,
        // so accept any cert presented on a loopback URL; without this the agent's https self-call
        // dies with HttpRequestException (dev cert not in the machine trust store).
        ServerCertificateCustomValidationCallback = (request, cert, _, _) =>
            AgentLoopbackPolicy.AcceptLoopbackCertificate(request, cert)
    });
builder.Services.AddSingleton<IAgentRateLimiter, MemoryCacheRateLimiter>();
builder.Services.AddSingleton<AgentTaskBudgetTracker>();
builder.Services.AddSingleton<IAgentHelpCatalog, AgentHelpService>();
builder.Services.AddSingleton<HelpSessionStore>();
builder.Services.AddSingleton<SideCallCircuitBreaker>();
builder.Services.AddSingleton<AgentAttachmentPolicy>();
builder.Services.AddScoped<AgentUsageCounter>();
builder.Services.AddScoped<AgentHelpLlmAdvisor>();
builder.Services.AddScoped<IAgentDataReader, AgentDataService>();
builder.Services.AddScoped<IServerToolHandler, ReadDataToolHandler>();
builder.Services.AddScoped<IServerToolHandler, AskHelpToolHandler>();
builder.Services.AddScoped<IServerToolHandler, SearchHelpServerTool>();
builder.Services.AddScoped<IServerToolHandler, GetHelpPageToolHandler>();
builder.Services.AddScoped<IServerToolHandler, AgentChartServerTool>();
builder.Services.AddScoped<AgentKnowledgeService>();
builder.Services.AddScoped<IServerToolHandler, RememberFactTool>();
builder.Services.AddScoped<IServerToolHandler, AskKnowledgeTool>();
builder.Services.AddScoped<IServerToolHandler, CorrectFactTool>();
builder.Services.AddScoped<IServerToolHandler, DeleteFactTool>();
builder.Services.AddScoped<IServerToolHandler, FactDidNotHelpTool>();
builder.Services.AddSingleton<AgentAttachmentService>();
builder.Services.AddScoped<IServerToolHandler, ListAttachmentsTool>();
builder.Services.AddScoped<IServerToolHandler, ReadAttachmentTool>();
builder.Services.AddScoped<IServerToolHandler, AskAttachmentTool>();

static void ConfigureAgentLlmClient(IServiceProvider sp, HttpClient client)
{
    var opts = sp.GetRequiredService<IOptions<AgentOptions>>().Value;
    opts.Normalize();
    var baseUrl = string.Equals(opts.Provider, "Anthropic", StringComparison.OrdinalIgnoreCase)
                  && string.Equals(opts.BaseUrl.TrimEnd('/'), "https://generativelanguage.googleapis.com/v1beta/openai", StringComparison.OrdinalIgnoreCase)
        ? "https://api.anthropic.com/v1/"
        : opts.BaseUrl;
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
}

builder.Services.AddHttpClient<OpenAiCompatibleAgentProvider>(ConfigureAgentLlmClient);
builder.Services.AddHttpClient<AnthropicAgentLlmProvider>(ConfigureAgentLlmClient);
builder.Services.AddScoped<IAgentLlmProvider>(sp =>
{
    var opts = sp.GetRequiredService<IOptions<AgentOptions>>().Value;
    return string.Equals(opts.Provider, "Anthropic", StringComparison.OrdinalIgnoreCase)
        ? sp.GetRequiredService<AnthropicAgentLlmProvider>()
        : sp.GetRequiredService<OpenAiCompatibleAgentProvider>();
});
builder.Services.AddScoped<AgentService>();

// Configure Serilog
Log.Logger = new LoggerConfiguration()
    .WriteTo.File(
        path: "logs/log-.txt",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30 // Keep logs for 30 days
    )
    .CreateLogger();

builder.Logging.ClearProviders();
builder.Logging.AddSerilog();

var app = builder.Build();

if (app.Services.GetRequiredService<IOptions<AgentOptions>>().Value.Enabled
    && app.Services.GetRequiredService<IAgentHelpCatalog>() is AgentHelpService { IsHealthy: false } help)
{
    app.Logger.LogWarning("Agent help is unavailable ({Error}); how-to answers will not be grounded in the guide.", help.HealthError);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// ForwardedHeaders must run before anything that reads Request.Scheme (redirect, agent self-call),
// so an operator-configured proxy's X-Forwarded-Proto is honored consistently.
app.UseForwardedHeaders();
// Loopback self-calls (agent read_data) are exempt: they reach Kestrel on the exact scheme/port the
// originating agent request used, and following a redirect off-loopback is blocked anyway
// (AllowAutoRedirect=false), so an https->http redirect bounce would only break the tool.
app.UseWhen(
    ctx => !(ctx.Connection.RemoteIpAddress is { } ip && System.Net.IPAddress.IsLoopback(ip)),
    b => b.UseHttpsRedirection());

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();

app.UseCors();

app.UseAuthorization();

app.MapRazorPages();

app.MapGroup("/identity").MapIdentityApi<ApplicationUser>().WithTags("Identity");

app.MapControllers();

app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var ctx = services.GetRequiredService<ApplicationDbContext>();

    try
    {
        ctx.Database.Migrate();
    }
    catch (Exception ex)
    {
        Log.Fatal(ex, "Database migration failed; the app will continue but data access may be broken.");
    }

    // First-start seeding: role + bootstrap admin on any fresh DB, demo data in Development only
    // (see SeedData). Wrapped so a seeding failure (bad seed data, missing image, policy mismatch)
    // can never take the whole app down on startup.
    try
    {
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        await SeedData.RunAsync(ctx, services, userManager, builder.Configuration, app.Environment.IsDevelopment());
    }
    catch (Exception ex)
    {
        Log.Fatal(ex, "Database seeding failed; the app will continue but demo data may be incomplete.");
    }
}
app.UseRateLimiter();
app.Run();
