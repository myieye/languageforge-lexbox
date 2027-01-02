using FwHeadless;
using FwLiteProjectSync;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Testing.FwHeadless;

public class FwLiteProjectSyncConfigTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void RepeatFieldWorksMergesInCrdt_IsReadFromTheConfiguration(string? value, bool expected)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection([new("FwLiteProjectSync:RepeatFieldWorksMergesInCrdt", value)]);
        builder.Services.AddFwHeadless();
        using var services = builder.Services.BuildServiceProvider();

        services.GetRequiredService<IOptions<FwLiteProjectSyncConfig>>().Value.RepeatFieldWorksMergesInCrdt.Should().Be(expected);
    }
}
