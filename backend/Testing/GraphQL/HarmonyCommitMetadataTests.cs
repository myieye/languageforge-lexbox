using HotChocolate;
using HotChocolate.Execution;
using LexBoxApi.GraphQL.CustomTypes;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Core;

namespace Testing.GraphQL;

public class HarmonyCommitMetadataTests
{
    [Fact]
    public async Task ExtraMetadata_IsNotShown()
    {
        var commit = new ServerCommit(Guid.NewGuid())
        {
            ClientId = Guid.NewGuid(),
            HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0),
            ProjectId = Guid.NewGuid(),
            Metadata = new CommitMetadata { AuthorName = "Someone", ClientVersion = "v1", ExtraMetadata = { ["LexemeFormEdit"] = "a word" } },
        };
        var executor = await new ServiceCollection()
            .AddGraphQL()
            .AddQueryType(d => d.Name("Query").Field("commit").Type<HarmonyCommitGqlConfiguration>().Resolve(_ => new ValueTask<object?>(commit)))
            .BuildRequestExecutorAsync();

        var json = (await executor.ExecuteAsync("{ commit { metadata } }")).ToJson();

        json.Should().Contain("\"AuthorName\": \"Someone\"").And.Contain("\"ClientVersion\": \"v1\"");
        json.Should().NotContain("a word");
    }
}
