using System.Reflection;
using MiniLcm.Filtering;

namespace MiniLcm.Tests;

public class SenseRowFilterMapTests
{
    /// <summary>
    /// A converter that isn't passed on is no build error: the filter then finds nothing.
    /// </summary>
    [Fact]
    public void EveryMapAndConverterOfTheEntryFilter_IsPassedOn()
    {
        var rows = typeof(SenseRowFilterMapProvider<,>);
        var notPassedOn = typeof(EntryFilterMapProvider<>).GetProperties()
            .Where(p => rows.GetProperty(p.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) is null)
            .Select(p => p.Name);
        notPassedOn.Should().BeEmpty();
    }
}
