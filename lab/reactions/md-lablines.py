"""md-lablines.py add|remove <worktree>: the env-sized random merge runs (LAB_FROM, LAB_COUNT, LAB_OUT). Never commit them."""
import sys,re
p=sys.argv[2]+'/backend/FwLite/LcmCrdt.Tests/Merging/RandomMergeTests.cs'; s=open(p).read()
s=re.sub(r'    //LAB\n.*?    //LAB\n','',s,flags=re.S); s=re.sub(r'\n[^\n]*LAB_OUT[^\n]*','',s)
if sys.argv[1]=='add':
    s=s.replace('''    private delegate IChange[] MergeChanges(''','''    //LAB
    [Theory]
    [MemberData(nameof(LabSeeds))]
    public async Task Lab(int seed, bool undo, bool deletes) => await Run(seed, 12, MergeWriter.Merge, undo, deletes);
    public static IEnumerable<object[]> LabSeeds() => Enumerable.Range(int.Parse(Environment.GetEnvironmentVariable("LAB_FROM") ?? "0"), int.Parse(Environment.GetEnvironmentVariable("LAB_COUNT") ?? "1"))
        .SelectMany(seed => new object[][] { [seed, false, false], [seed, true, false], [seed, true, true] });
    //LAB
    private delegate IChange[] MergeChanges(''',1)
    s=s.replace('        output.WriteLine($"{problems.Count} of {histories} histories lost something");','        output.WriteLine($"{problems.Count} of {histories} histories lost something");\n        if (Environment.GetEnvironmentVariable("LAB_OUT") is { } labOut) lock (typeof(History)) File.AppendAllText(labOut, $"{seed} {withUndo} {withDeletes} {problems.Count}/{histories}\\n" + string.Concat(problems.Select(p => "   " + p + "\\n")));',1)
open(p,'w').write(s)
