using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LcmCrdt.Tests.Data;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// What every stored change type does with JSON that isn't exactly what this version writes: a member that a later app added,
/// and a member that an earlier or later app left out.
/// </summary>
public partial class StoredFormatAuditTests : BaseSerializationTest
{
    private const string LaterMember = "AddedByALaterApp";

    public static IEnumerable<object[]> Changes() =>
        LcmCrdtKernel.AllChangeTypes().Select(type => new object[] { (IChange)Faker.Generate(type) });

    /// <summary>
    /// A later app can add a member to a change that exists. This one applies what it knows, and has to send the rest on as it came:
    /// other devices get the change from it, over a folder or a nearby device.
    /// </summary>
    [Theory]
    [MemberData(nameof(Changes))]
    public void AMemberThatALaterAppAdded_IsKeptAndSentOn(IChange change)
    {
        var fromLaterApp = JsonSerializer.SerializeToNode(change, HarmonyJsonOptions)!.AsObject();
        fromLaterApp[LaterMember] = new JsonObject { ["Text"] = "something new", ["Ids"] = new JsonArray(1, 2) };

        var read = JsonSerializer.Deserialize<IChange>(fromLaterApp.ToJsonString(), HarmonyJsonOptions);

        read.Should().BeOfType(change.GetType()).And.BeEquivalentTo(change);
        foreach (var options in new[] { HarmonyJsonOptions, TestJsonOptions.Sync() })
        {
            var sentOn = JsonSerializer.SerializeToNode(read, options)!.AsObject();
            sentOn.ContainsKey(LaterMember).Should().BeTrue("the member isn't ours to drop");
            sentOn[LaterMember]!.ToJsonString().Should().Be(fromLaterApp[LaterMember]!.ToJsonString());
            JsonSerializer.Deserialize<IChange>(sentOn.ToJsonString(), options).Should().BeEquivalentTo(change);
        }
    }

    /// <summary>
    /// What reading gives when a member is missing. "needed" means the change can't be read without it, so no app may ever leave it out.
    /// "left out again" means that this app knows that it is missing. Anything else is what the member counts as then:
    /// a member that gets this value on purpose can't be told from one that is missing.
    /// A member may go from "needed" to a default, never the other way round, and a default may never change:
    /// the changes that lack the member are stored for good.
    /// </summary>
    [Fact]
    [Trait("Category", "Verified")]
    public async Task WhatAMissingMemberCountsAs()
    {
        var result = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var registered in LcmCrdtKernel.AllRegisteredChanges())
        {
            var change = (IChange)Faker.Generate(registered.Type);
            var members = new Dictionary<string, string>();
            foreach (var property in HarmonyJsonOptions.GetTypeInfo(registered.Type).Properties.Where(p => p.Get is not null && !p.IsExtensionData))
            {
                var stored = JsonSerializer.SerializeToNode(change, HarmonyJsonOptions)!.AsObject();
                stored.Remove(property.Name);
                members[property.Name] = WithoutMember(stored, property.Name);
            }
            result[registered.Discriminator] = members;
        }

        await Verify(result);
    }

    private static string WithoutMember(JsonObject stored, string member)
    {
        IChange? read;
        try
        {
            read = JsonSerializer.Deserialize<IChange>(stored.ToJsonString(), HarmonyJsonOptions);
        }
        catch (Exception e)
        {
            return $"needed ({e.GetType().Name})";
        }
        if (read is null or OpaqueChange) return "needed (unreadable)";
        if (!JsonSerializer.SerializeToNode(read, HarmonyJsonOptions)!.AsObject().TryGetPropertyValue(member, out var value)) return "left out again";
        if (value is null) return "null";
        // An id that is made up while reading would differ on every device
        return NewId().Replace(value.ToJsonString(), "<an id made up while reading>");
    }

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-(?!000000000000)[0-9a-f]{12}")]
    private static partial Regex NewId();
}
