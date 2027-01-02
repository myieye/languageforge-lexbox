using System.Reflection;
using System.Runtime.ExceptionServices;
using MiniLcm;

namespace SyncChecks.FlexJudge;

/// <summary>Passes every call on to an API, and tells which writes a test makes itself.</summary>
public class WriteRecorder : DispatchProxy
{
    private IMiniLcmApi _api = null!;
    private Action<string> _onCall = null!;

    public static IMiniLcmApi Wrap(IMiniLcmApi api, Action<string> onCall)
    {
        var proxy = Create<IMiniLcmApi, WriteRecorder>();
        ((WriteRecorder)(object)proxy)._api = api;
        ((WriteRecorder)(object)proxy)._onCall = onCall;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        _onCall(method!.Name);
        try
        {
            return method.Invoke(_api, args);
        }
        catch (TargetInvocationException e)
        {
            ExceptionDispatchInfo.Throw(e.InnerException!);
            throw;
        }
    }
}
