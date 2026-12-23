switch (args[0])
{
    case "gen": Gen.Run(args[1], int.Parse(args[2]), int.Parse(args[3])); break;
    case "open": Measure.Open(args[1]); break;
    case "rebuild": Measure.Rebuild(args[1], args.Length > 2 ? args[2] : "deep"); break;
    case "import-day": Measure.ImportDay(args[1], args[2]); break;
    case "checkout": Measure.Checkout(args[1], args[2]); break;
    case "shallow2": Measure.Shallow2(args[1], args[2], args[3]); break;
    case "import-fresh": Measure.ImportFresh(args[1], int.Parse(args[2]), int.Parse(args[3])); break;
    case "hard": Hard.Run(int.Parse(args[1])); break;
    case "relay": Relay.Run(int.Parse(args[1])); break;
}
