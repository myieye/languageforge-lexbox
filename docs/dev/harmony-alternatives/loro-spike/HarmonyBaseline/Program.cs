switch (args[0])
{
    case "gen": await Gen.Run(args[1], int.Parse(args[2]), int.Parse(args[3])); break;
    case "size": Measure.Size(args[1]); break;
    case "open": await Measure.OpenAndPage(args[1]); break;
    case "import": await Measure.Import(args[1], args[2], args.Length > 3 ? args[3] : "none"); break;
    case "rebuild": await Measure.Rebuild(args[1]); break;
    case "compact": await Measure.Compact(args[1]); break;
    case "export-all": await Measure.ExportAll(args[1], args[2]); break;
    case "fresh": await Measure.Fresh(args[1], args[2]); break;
    case "api-sample": await Measure.ApiSample(args[1], int.Parse(args[2])); break;
    default: throw new ArgumentException(args[0]);
}
