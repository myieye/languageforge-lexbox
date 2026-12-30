import re
def sub(p,a,b):
    s=open(p).read(); assert s.count(a)==1,(p,a,s.count(a)); open(p,'w').write(s.replace(a,b))
P='System.Environment.GetEnvironmentVariable("PLANT")=='
sub('LcmCrdt/Json.cs',"(select group_concat(cfs.value->>'Text', '') from json_each(cf.value->'Spans') as cfs)","(cf.value->'Spans'->0->>'Text')")
sub('LcmCrdt/FullTextSearch/UpdateEntrySearchTableInterceptor.cs',"fullEntry.CustomFields = entry.CustomFields;",'if (!('+P+'"B")) fullEntry.CustomFields = entry.CustomFields;')
f='LcmCrdt/FullTextSearch/EntrySearchService.cs'
sub(f,'return await EntrySearchRecordsTable.AnyAsync(r => Sql.Expr<bool>($"{r.CustomFields} IS NULL"));','if ('+P+'"C") return await EntrySearchRecordsTable.AnyAsync(r => Sql.Expr<bool>($"{r.Example} IS NULL"));\n return await EntrySearchRecordsTable.AnyAsync(r => Sql.Expr<bool>($"{r.CustomFields} IS NULL"));')
sub(f,'objects.SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>())\n                .SelectMany(texts => texts.Where(kv => !kv.Key.IsAudio).Select(kv => kv.Value.GetPlainText()))','objects.SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>())\n                .SelectMany(texts => texts.Where(kv => !kv.Key.IsAudio).Select(kv => '+P+'"F" ? kv.Value.Spans[0].Text : kv.Value.GetPlainText()))')
sub('FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.CustomFields.cs','|| entry.AllSenses.Any(','|| ('+P+'"D" ? entry.SensesOS : entry.AllSenses).Any(')
sub('FwDataMiniLcmBridge/Api/CustomFieldTexts.cs','for (var i = 0; i < texts.StringCount; i++)','for (var i = 0; i < ('+P+'"E" ? System.Math.Min(1, texts.StringCount) : texts.StringCount); i++)')
