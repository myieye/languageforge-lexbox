using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using FwLiteShared.Services;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using MiniLcm;
using SIL.Harmony.Config;

namespace LcmCrdt.Tests;

/// <summary>Only a stored link leaves out the main entry. The viewer and the web API add Harmony's options to their own, and need it</summary>
public class VariantJsonTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private sealed class ViewerRuntime : JSRuntime
    {
        public JsonSerializerOptions Options => JsonSerializerOptions;
        protected override void BeginInvokeJS(long taskId, string identifier, string? argsJson, JSCallResultType resultType, long targetInstanceId) => throw new NotSupportedException();
        protected override void EndInvokeDotNet(DotNetInvocationInfo invocationInfo, in DotNetInvocationResult invocationResult) => throw new NotSupportedException();
    }

    private JsonSerializerOptions Options(string reader)
    {
        var harmonyConfig = fixture.GetService<IOptions<HarmonyConfig>>().Value;
        if (reader == "viewer")
        {
            var runtime = new ViewerRuntime();
            runtime.ConfigureJsonSerializerOptions(harmonyConfig);
            return runtime.Options;
        }
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver().AddMiniLcmApiModifiers()
        };
        harmonyConfig.ConfigureExternalJsonOptions(options);
        return options;
    }

    [Theory]
    [InlineData("viewer", true)]
    [InlineData("viewer", false)]
    [InlineData("web api", true)]
    [InlineData("web api", false)]
    public async Task AnEntryGoesOutAndBackWithTheMainEntryOfItsVariantLink(string reader, bool toSense)
    {
        var main = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "main" } }, Senses = [new Sense { Gloss = { { "en", "sense" } } }] });
        var variant = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        await fixture.Api.CreateVariant(MiniLcm.Models.Variant.FromEntries(variant, main, toSense ? main.Senses.Single().Id : null));
        var options = Options(reader);

        var json = JsonSerializer.Serialize(await fixture.Api.GetEntry(variant.Id), options);

        JsonDocument.Parse(json).RootElement.GetProperty("variantOf")[0].GetProperty("mainEntryId").GetGuid().Should().Be(main.Id);
        JsonSerializer.Deserialize<Entry>(json, options)!.VariantOf.Should().ContainSingle().Which.MainEntryId.Should().Be(main.Id);
    }
}
