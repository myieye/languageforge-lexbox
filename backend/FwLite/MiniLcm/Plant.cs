namespace MiniLcm;
public static class Plant { public static bool On(string bug) => Environment.GetEnvironmentVariable("PLANT") == bug; }
