using System.Xml.Linq;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Program.cs sets the working directory (and so the content root) to the output folder, and the help service
/// reads HelpDocs from there. A live run found the folder missing from the output: every help search returned
/// nothing, and the agent answered how-to questions from guesswork.
/// </summary>
public class HelpDocsDeploymentTests
{
    [Fact]
    public void TheAppProject_CopiesTheHelpGuideToTheOutputAndPublishFolders()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp", "MudBlazorCrmApp.csproj"))) dir = dir.Parent;
        var project = XDocument.Load(Path.Combine(dir!.FullName, "MudBlazorCrmApp", "MudBlazorCrmApp.csproj"));

        var rule = project.Descendants()
            .Where(e => e.Name.LocalName is "None" or "Content")
            .FirstOrDefault(e => ((string?)e.Attribute("Update") ?? (string?)e.Attribute("Include") ?? "").StartsWith("HelpDocs", StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(rule);
        Assert.Equal("PreserveNewest", (string?)rule!.Attribute("CopyToOutputDirectory"));
        Assert.Equal("PreserveNewest", (string?)rule.Attribute("CopyToPublishDirectory"));
    }
}