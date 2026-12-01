using System.Text.Json;
using CopilotPlusDemoHub.Core;
using Xunit;

namespace DemoHub.Tests;

public class MxcSandboxTests
{
    [Fact]
    public void MxcSandboxService_ExposesSdkVersionAndHostStatus()
    {
        var service = MxcSandboxService.Instance;
        Assert.False(string.IsNullOrWhiteSpace(service.SdkVersion));

        var status = service.GetHostStatus(forceRefresh: true);
        Assert.NotNull(status);
        Assert.Equal(service.SdkVersion, status.SdkVersion);
        Assert.NotNull(status.AvailableBackends);
    }

    [Fact]
    public void FleetTelemetryRecord_ParsesMxcMetadataAccurately()
    {
        var meta = MxcSandboxService.BuildTelemetryMetadata(
            mxcUsed: true,
            sdkVersion: "1.1.0",
            backend: "ProcessContainer",
            tier: "AppContainerDacl",
            policyName: "strict-zero-net",
            exitCode: 0,
            networkBlocked: true);

        var record = new FleetTelemetryRecord
        {
            DemoName = "MXC Sandbox",
            MetadataJson = JsonSerializer.Serialize(meta)
        };

        Assert.True(record.IsMxcIsolated);
        Assert.Equal("1.1.0", record.MxcVersion);
        Assert.Equal("ProcessContainer", record.MxcBackend);
        Assert.Equal("strict-zero-net", record.MxcPolicy);
        Assert.Contains("MXC", record.MxcBadge);
        Assert.Contains("ProcessContainer", record.MxcBadge);
        Assert.Equal("#312E81", record.MxcBadgeColor);
    }

    [Fact]
    public void FleetTelemetryRecord_NonMxcRecord_IsNotMarkedIsolated()
    {
        var record = new FleetTelemetryRecord
        {
            DemoName = "Opérations Industrielles",
            MetadataJson = "{\"model\":\"phi-4-mini\"}"
        };

        Assert.False(record.IsMxcIsolated);
        Assert.Equal("—", record.MxcBadge);
        Assert.Equal("Transparent", record.MxcBadgeColor);
    }

    [Theory]
    [InlineData("1.1.0", "v1.1.0", true)]
    [InlineData("1.1.0", "v1.0.0", true)]
    [InlineData("1.1.0", "v0.9.0", true)]
    [InlineData("1.1.0", "v1.2.0", false)]
    [InlineData("1.1.0", "v2.0.0-alpha.1", false)]
    [InlineData("1.1.0", "v1.1.0-alpha", true)]
    public void MxcSandboxService_CompareSemVerIsUpToDate_Works(string installed, string latestTag, bool expected)
    {
        Assert.Equal(expected, MxcSandboxService.CompareSemVerIsUpToDate(installed, latestTag));
    }
}
