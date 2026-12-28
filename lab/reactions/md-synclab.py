"""md-synclab.py add|remove <worktree>: RandomMergeSyncTests over LAB_FROM/LAB_COUNT seeds, noting every loss in LAB_OUT instead of stopping. Never commit."""
import sys,re
p=sys.argv[2]+'/backend/FwLite/FwLiteProjectSync.Tests/RandomMergeSyncTests.cs'; s=open(p).read()
s=re.sub(r'    //LAB\n.*?    //LAB\n','',s,flags=re.S); s=re.sub(r'\n[^\n]*//LAB1','',s).replace('catch (Exception e)\n            {\n                output','catch (Exception)\n            {\n                output')
if sys.argv[1]=='add':
    s=s.replace('''    private async Task Run(int seed,''','''    //LAB
    [Theory]
    [MemberData(nameof(LabSeeds))]
    public Task Lab(int seed, bool kills, bool deletes) => Run(seed, kills, deletes);
    public static IEnumerable<object[]> LabSeeds() => Enumerable.Range(int.Parse(Environment.GetEnvironmentVariable("LAB_FROM") ?? "0"), int.Parse(Environment.GetEnvironmentVariable("LAB_COUNT") ?? "1"))
        .SelectMany(seed => new object[][] { [seed * 10, false, false], [seed * 10 + 1, true, false], [seed * 10 + 2, true, true] });
    //LAB
    private async Task Run(int seed,''',1)
    s=s.replace('''            catch (Exception)
            {
''','''            catch (Exception e)
            {
                if (Environment.GetEnvironmentVariable("LAB_OUT") is { } labOut) { File.AppendAllText(labOut, $"LOST {seed} {i} {withKills} {withDeletes}: {e.Message.ReplaceLineEndings(" ")}\\n" + string.Concat(_log.Select(l => "   " + l + "\\n"))); try { await DisposeAsync(); } catch { } continue; } //LAB1
''',1)
    s=s.replace('''            await DisposeAsync();
        }
''','''            await DisposeAsync();
            if (Environment.GetEnvironmentVariable("LAB_OUT") is { } labOut2) File.AppendAllText(labOut2, $"ok {seed} {i} {withKills} {withDeletes}\\n" + string.Concat(_log.Select(l => "   " + l + "\\n"))); //LAB1
        }
''',1)
open(p,'w').write(s)
