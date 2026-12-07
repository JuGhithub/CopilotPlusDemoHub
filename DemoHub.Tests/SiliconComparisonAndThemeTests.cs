using System.Linq;
using CopilotPlusDemoHub.Core;
using Xunit;

namespace DemoHub.Tests;

public class SiliconComparisonAndThemeTests
{
    [Fact]
    public void SiliconComparisonData_ContainsAll14Demos_WithBothFrenchAndEnglishContent()
    {
        Assert.Equal(14, SiliconComparisonData.Entries.Count);

        foreach (var entry in SiliconComparisonData.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.NameFr));
            Assert.False(string.IsNullOrWhiteSpace(entry.NameEn));
            Assert.False(string.IsNullOrWhiteSpace(entry.CpuFr));
            Assert.False(string.IsNullOrWhiteSpace(entry.CpuEn));
            Assert.False(string.IsNullOrWhiteSpace(entry.GpuFr));
            Assert.False(string.IsNullOrWhiteSpace(entry.GpuEn));
            Assert.False(string.IsNullOrWhiteSpace(entry.NpuFr));
            Assert.False(string.IsNullOrWhiteSpace(entry.NpuEn));
            Assert.False(string.IsNullOrWhiteSpace(entry.PitchFr));
            Assert.False(string.IsNullOrWhiteSpace(entry.PitchEn));
        }

        string mdFr = SiliconComparisonData.ToMarkdown(isEn: false);
        Assert.Contains("Tableau Comparatif CPU / GPU / NPU", mdFr);
        Assert.Contains("Julien Assurances", mdFr);

        string mdEn = SiliconComparisonData.ToMarkdown(isEn: true);
        Assert.Contains("CPU / GPU / NPU Comparison Matrix", mdEn);
        Assert.Contains("Julien Assurances", mdEn);
    }

    [Fact]
    public void ThemeManager_TogglesBetweenDarkAndLightCleanly()
    {
        ThemeManager.ApplyTheme(AppThemeMode.Dark);
        Assert.Equal(AppThemeMode.Dark, ThemeManager.CurrentTheme);

        ThemeManager.ToggleTheme();
        Assert.Equal(AppThemeMode.Light, ThemeManager.CurrentTheme);

        ThemeManager.ToggleTheme();
        Assert.Equal(AppThemeMode.Dark, ThemeManager.CurrentTheme);
    }
}
