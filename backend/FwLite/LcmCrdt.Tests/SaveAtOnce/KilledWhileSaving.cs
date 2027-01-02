using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>
/// The test project as a program: opens a project file, saves something, and kills itself halfway, like a phone or a user does.
/// </summary>
public static class KilledWhileSaving
{
    public const string Update = "update";
    public const string Create = "create";
    public const int CreatedSenses = 150;

    public static async Task<int> Main(string[] args)
    {
        if (args is [var other, var path, var otherPath, var name, var seed]) return await OtherProcess.Main(other, path, otherPath, name, int.Parse(seed));
        var (action, dbPath, id) = (args[0], args[1], Guid.Parse(args[2]));
        await using var window = await SecondWindow.Open(dbPath,
            services => services.AddScoped<IProjectedEntityInterceptor>(_ => new KillAfterWrite(action == Create)));
        if (action == Create)
        {
            await window.Api.CreateEntry(EntryWithManySenses(id));
        }
        else
        {
            var before = (await window.Api.GetEntry(id))!;
            await window.Api.UpdateEntry(before, SaveAtOnceTests.Edited(before), InterceptedApi.Create(window.Api, method =>
            {
                if (method == SaveAtOnceTests.LastStep) Kill();
            }));
        }
        return 1;
    }

    public static async Task Run(string action, string dbPath, Guid id)
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet", [typeof(KilledWhileSaving).Assembly.Location, action, dbPath, id.ToString()])
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        })!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        (await output).Should().Contain(Killed, "it must have come that far, but it said: {0}", error);
    }

    // more than fit in one commit
    private static Entry EntryWithManySenses(Guid id) => new()
    {
        Id = id,
        LexemeForm = { ["en"] = "many" },
        Senses = [.. Enumerable.Range(0, CreatedSenses).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"meaning {i}" } })],
    };

    private const string Killed = "killed";

    private static void Kill()
    {
        Console.Out.WriteLine(Killed);
        Console.Out.Flush();
        Process.GetCurrentProcess().Kill();
        Thread.Sleep(Timeout.Infinite);
    }

    private class KillAfterWrite(bool enabled) : IProjectedEntityInterceptor
    {
        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch)
        {
            if (enabled && batch.Changes.Any(c => c.Entity is Sense)) Kill();
            return ValueTask.CompletedTask;
        }
    }
}
