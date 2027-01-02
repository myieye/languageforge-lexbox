namespace FwDataMiniLcmBridge.Tests.Fixtures;

/// <summary>One at a time, because creating two projects at once can fail in liblcm's static dictionaries.</summary>
[CollectionDefinition(Name)]
public class ProjectOnDiskCollection
{
    public const string Name = "ProjectOnDiskCollection";
}
