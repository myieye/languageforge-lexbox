using System.Text.Json;
using SIL.Harmony.Core;

namespace LexBoxApi.GraphQL.CustomTypes;

[ObjectType]
public class HarmonyCommitGqlConfiguration : ObjectType<ServerCommit>
{
    protected override void Configure(IObjectTypeDescriptor<ServerCommit> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(h => h.Id);
        descriptor.Field(h => h.HybridDateTime);
        descriptor.Field(h => h.ProjectId);
        descriptor.Field(h => h.ClientId);
        descriptor.Field(h => h.Metadata).Type<JsonType>()
            .Resolve(context =>
            {
                var metadata = context.Parent<ServerCommit>().Metadata;
                // Anyone who can see the project page gets this, but only members may see its data, and ExtraMetadata can hold text of entries
                return JsonSerializer.SerializeToElement(new { metadata.AuthorName, metadata.AuthorId, metadata.ClientVersion });
            });
    }
}
