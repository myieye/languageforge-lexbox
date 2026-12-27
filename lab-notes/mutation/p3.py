[(n,'MiniLcm/SyncHelpers/'+f,a,b,*c) for n,f,a,b,*c in [
('one remove','DiffCollection.cs','(toRemove ??= [])','(toRemove = [])'),
('ws mv prev','WritingSystemSync.cs','between.Previous is null ? new WritingSystemId?() : between.Previous.WsId','new WritingSystemId?()',2),
('ws mv next','WritingSystemSync.cs','between.Next is null ? new WritingSystemId?() : between.Next.WsId','new WritingSystemId?()',2),
('ws analysis','WritingSystemSync.cs','await Sync(beforeWritingSystems.Analysis, afterWritingSystems.Analysis, api)','0'),
('ws order','WritingSystemSync.cs','afterWritingSystems.OrderBy(','afterWritingSystems.OrderByDescending('),
('ex count','ExampleSentenceSync.cs','return 1 + await Sync','return 1 - await Sync'),
('pic count','PictureSync.cs','return 1 + await Sync','return 1 - await Sync'),
('sense count','EntrySync.cs','return 1 + await SenseSync.Sync(entryId, payload','return 1 - await SenseSync.Sync(entryId, payload'),
]]
