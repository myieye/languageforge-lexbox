using System.Reflection;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>Passes every call on to an api, but calls back first. For stopping an update between two of its steps.</summary>
public class InterceptedApi : DispatchProxy
{
    private IMiniLcmApi _api = null!;
    private Action<string> _onCall = null!;

    public static IMiniLcmApi Create(IMiniLcmApi api, Action<string> onCall)
    {
        var proxy = Create<IMiniLcmApi, InterceptedApi>();
        ((InterceptedApi)proxy)._api = api;
        ((InterceptedApi)proxy)._onCall = onCall;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        _onCall(method!.Name);
        return method.Invoke(_api, BindingFlags.DoNotWrapExceptions, null, args, null);
    }
}
