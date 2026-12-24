using System.Reflection;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.LcmUtils;

/// <summary>
/// liblcm adds to these static dictionaries as it meets each class, without a lock. When two projects do that at once,
/// a load or a new project can fail, or the dictionary can break, and then no project loads until a restart.
/// Once everything is in, they are only read.
/// </summary>
internal static class LcmStaticCaches
{
    // Null once liblcm fixes this. LcmStaticCachesTests fails then, and this can go.
    internal static Dictionary<string, string>? ClassNames { get; } =
        Find<Dictionary<string, string>>("SIL.LCModel.Infrastructure.Impl.CmObjectSurrogate", "s_canonicalClassNames");

    /// <summary>By class id. Used when a project is created.</summary>
    internal static Dictionary<int, Type>? FactoryTypes { get; } =
        Find<Dictionary<int, Type>>("SIL.LCModel.DomainServices.GetServicesFromFWClass", "s_classIdToFactType");

    /// <summary>Must run before the first project is loaded or created</summary>
    internal static void Fill()
    {
        var lcm = typeof(LcmCache).Assembly;
        foreach (var type in lcm.GetTypes())
        {
            if (type is not { IsClass: true, IsAbstract: false } || !type.IsAssignableTo(typeof(ICmObject))) continue;
            ClassNames?.TryAdd(type.Name, type.Name);
            if (lcm.GetType($"SIL.LCModel.{type.Name}Tags")?.GetField("kClassId")?.GetRawConstantValue() is int classId
                && lcm.GetType($"SIL.LCModel.I{type.Name}Factory") is { } factory)
                FactoryTypes?.TryAdd(classId, factory);
        }
    }

    private static T? Find<T>(string type, string field) where T : class => typeof(LcmCache).Assembly
        .GetType(type)?.GetField(field, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as T;
}
