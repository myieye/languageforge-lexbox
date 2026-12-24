using System.Reflection;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.LcmUtils;

/// <summary>
/// liblcm adds each class name it meets to a static dictionary, without a lock. When two projects do that at once,
/// the dictionary can break, and then no project loads until a restart. Once every name is in, it is only read.
/// </summary>
internal static class LcmClassNames
{
    // Null once liblcm fixes this. LcmClassNamesTests fails then, and this class can go.
    internal static Dictionary<string, string>? Known { get; } = typeof(LcmCache).Assembly
        .GetType("SIL.LCModel.Infrastructure.Impl.CmObjectSurrogate")
        ?.GetField("s_canonicalClassNames", BindingFlags.Static | BindingFlags.NonPublic)
        ?.GetValue(null) as Dictionary<string, string>;

    /// <summary>Must run before the first project is loaded or created</summary>
    internal static void AddAll()
    {
        if (Known is null) return;
        foreach (var type in typeof(LcmCache).Assembly.GetTypes())
        {
            if (type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(ICmObject)))
                Known.TryAdd(type.Name, type.Name);
        }
    }
}
