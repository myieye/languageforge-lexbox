using System.Data.Common;
using System.Linq.Expressions;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.DataProvider;

namespace LcmCrdt.Data;

/// <summary>
/// SQLite only knows the type of a computed column from its value, so Microsoft.Data.Sqlite calls a null a BLOB. Linq2db then chose a reader for byte[], and kept it for the rows after it:
/// either it logged "Mapper has switched to slow mode", or each later read failed with an InvalidCastException, as long as the project was open.
/// Here the type that the query asks for decides instead. Each reader is the one that linq2db takes for a row with a value.
/// </summary>
internal static class ComputedColumnReaders
{
    private static readonly Lazy<bool> Registration = new(() =>
    {
        var provider = (DataProviderBase)SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft);
        Expression<Func<DbDataReader, int, string>> text = (r, i) => r.GetString(i);
        Expression<Func<DbDataReader, int, long>> integer = (r, i) => r.GetInt64(i);
        Expression<Func<DbDataReader, int, double>> real = (r, i) => r.GetDouble(i);
        foreach (var type in (Type[])[typeof(string), typeof(DateTime), typeof(DateTimeOffset)]) Register(type, text);
        foreach (var type in (Type[])[typeof(int), typeof(long), typeof(bool)]) Register(type, integer);
        Register(typeof(double), real);
        return true;

        void Register(Type type, Expression reader)
        {
            // byte[] if all rows before it were null too, otherwise the type of the last value
            foreach (var fieldType in (Type[])[typeof(byte[]), typeof(string), typeof(long), typeof(double)])
                provider.ReaderExpressions[new ReaderInfo { ToType = type, FieldType = fieldType, DataTypeName = "BLOB" }] = reader;
        }
    });

    /// <summary>Linq2db has one SQLite provider for the whole process, so once is enough</summary>
    public static void Register() => _ = Registration.Value;
}
