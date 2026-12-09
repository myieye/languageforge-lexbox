using FluentAssertions;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.Harmony.Changes;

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
}
