using FluentAssertions;
using LcmCrdt;
using LexBoxApi.Services;
using LexCore.Sync;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.Harmony.Changes;
using SIL.Harmony.Resource;

namespace Testing.LexCore;

public class PluginChangeTypesTests
{
    [Fact]
    public void ListsEveryRegisteredPluginChange()
    {
        LcmCrdtKernel.AllRegisteredChanges()
            .Where(c => c.Type.IsAssignableTo(typeof(Change<Plugin>)))
            .Select(c => c.Discriminator)
            .Should().BeEquivalentTo(PluginChangeTypes.All);
    }

    [Fact]
    public void FilterNamesHarmonysResourceChanges()
    {
        PluginChangeFilter.ResourceUploaded.Should().Be(RemoteResourceUploadedChange<LcmFileMetadata>.TypeName);
        PluginChangeFilter.ResourceCreated.Should().Be(CreateRemoteResourceChange<LcmFileMetadata>.TypeName);
        PluginChangeFilter.ResourceDeleted.Should().Be(DeleteRemoteResourceChange<LcmFileMetadata>.TypeName);
    }
}
