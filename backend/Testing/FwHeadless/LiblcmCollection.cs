namespace Testing.FwHeadless;

/// <summary>
/// For tests that create FieldWorks projects in this process, so that they don't run side by side.
/// liblcm fills static dictionaries without a lock: when two projects do that at once, one can break the dictionary,
/// and then every project fails until the process ends.
/// </summary>
[CollectionDefinition(Name)]
public class LiblcmCollection
{
    public const string Name = "liblcm";
}
