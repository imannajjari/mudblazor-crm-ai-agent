using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using MudBlazorCrmApp.Shared.Models;
using MudBlazor;

namespace MudBlazorCrmApp.Shared.Blazor.Components.Themes;

public partial class ThemesMenu
{
    //MudOverlay not working!
    
    private readonly List<string> _primaryColors = new()
    {
        "#594AE2", // Indigo
        "#2563EB", // Royal Blue
        "#0284C7", // Sky Blue
        "#0D9488", // Teal
        "#059669", // Emerald
        "#7C3AED", // Violet
        "#C026D3", // Fuchsia
        "#E11D48", // Rose
        "#EA580C", // Orange
        "#D97706", // Amber
        "#4F46E5", // Electric Indigo
        "#334155", // Slate
    };

    [EditorRequired] [Parameter] public bool ThemingDrawerOpen { get; set; }
    [EditorRequired] [Parameter] public EventCallback<bool> ThemingDrawerOpenChanged { get; set; }
    [EditorRequired] [Parameter] public ThemeManagerModel ThemeManager { get; set; }
    [EditorRequired] [Parameter] public EventCallback<ThemeManagerModel> ThemeManagerChanged { get; set; }

    private async Task UpdateThemePrimaryColor(string color)
    {
        ThemeManager.PrimaryColor = color;
        await ThemeManagerChanged.InvokeAsync(ThemeManager);
    }

    private async Task ToggleDarkLightMode(bool isDarkMode)
    {
        ThemeManager.IsDarkMode = isDarkMode;
        await ThemeManagerChanged.InvokeAsync(ThemeManager);
    }
}