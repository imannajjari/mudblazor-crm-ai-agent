using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using MudBlazorCrmApp.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// The live 40-question run answered "not covered by the guide" for two topics the guide does cover
/// (email templates, CSV import), so the real guide is searched here with the questions people ask.
/// </summary>
public class HelpGuideCoverageTests
{
    private static AgentHelpService RealGuide()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp", "HelpDocs"))) dir = dir.Parent;
        return new AgentHelpService(new HostEnv(Path.Combine(dir!.FullName, "MudBlazorCrmApp")));
    }

    [Theory]
    [InlineData("email templates", "Email Templates")]
    [InlineData("configure email templates", "Email Templates")]
    [InlineData("How do I configure email templates?", "Email Templates")]
    [InlineData("import data from CSV", "Data Import")]
    [InlineData("How do I import data from CSV?", "Data Import")]
    [InlineData("Pipeline Board", "Pipeline Board")]
    [InlineData("add a new contact", "Contacts")]
    public void RealGuide_FindsTheSectionForTheQuestion(string query, string titlePart)
    {
        var hits = RealGuide().Search(query, 3);

        Assert.Contains(hits, h => h.Title.Contains(titlePart, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class HostEnv(string root) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string WebRootPath { get; set; } = root;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}