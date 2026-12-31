using LcmCrdt.Data;
using SIL.Harmony.Config;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;
using SIL.Harmony;

namespace LcmCrdt;

public static class Json
{
    sealed class JsonValuePathBuilder : Sql.IExtensionCallBuilder
    {
        public void Build(Sql.ISqlExtensionBuilder builder)
        {
            var propExpression = builder.GetExpression(0);

            if (propExpression == null)
                throw new InvalidOperationException("Invalid property.");

            var pathLambda = builder.Arguments[1] switch
            {
                LambdaExpression lambda => lambda,
                UnaryExpression unary => (LambdaExpression)unary.Operand,
                { } exp => throw new InvalidOperationException($"invalid property {exp}.")
            };

            var pathBody = pathLambda.Body;

            var parameters = new List<ISqlExpression>();

            BuildParameterPath(pathBody, parameters, builder);

            if (parameters.Count == 0)
                throw new InvalidOperationException("invalid property path.");

            var expressionStr = "{0}->>" +
                                string.Join("->>", Enumerable.Range(1, parameters.Count).Select(x => "{" + x + "}"));

            parameters.Insert(0, propExpression);

            var valueExpression = (ISqlExpression)new SqlExpression(new DbDataType(typeof(string)),
                expressionStr,
                Precedence.Primary,
                parameters.ToArray());

            var returnType = ((MethodInfo)builder.Member).ReturnType;

            if (returnType != typeof(string) && returnType != typeof(RichString))//bypass rich string so it can be used with .GetPlainText()
            {
                valueExpression = new SqlFunction(
                    new DbDataType(returnType),
                    PseudoFunctions.TRY_CONVERT,
                    canBeNull: true,
                    new SqlDataType(new DbDataType(returnType)),
                    new SqlDataType(new DbDataType(typeof(string), DataType.Text)),
                    valueExpression);
            }

            builder.ResultExpression = valueExpression;
        }

        private static void BuildParameterPath(Expression? pathBody,
            List<ISqlExpression> parameters,
            Sql.ISqlExtensionBuilder builder)
        {
            while (pathBody is MemberExpression or MethodCallExpression or UnaryExpression)
            {
                switch (pathBody)
                {
                    case UnaryExpression ue when ue.NodeType == ExpressionType.Convert:
                        pathBody = ue.Operand;
                        continue;
                    case MemberExpression me:
                        parameters.Insert(0, new SqlValue(me.Member.Name));
                        pathBody = me.Expression;
                        break;
                    case MethodCallExpression mce:
                        if (IsIndexerPropertyMethod(mce.Method))
                        {
                            var sql = builder.ConvertExpressionToSql(mce.Arguments[0]);
                            ArgumentNullException.ThrowIfNull(sql);
                            parameters.Insert(0, sql);
                            pathBody = mce.Object;
                        }
                        else if (mce.Method.Name == nameof(ToString) && (mce.Arguments.Count == 0 || mce.Object is null))
                        {
                            pathBody = mce.Object ?? mce.Arguments[0];
                        }
                        else if (mce.Method.DeclaringType == typeof(Sql) && mce.Method.Name == "Alias")
                        {
                            //linq2db 6.x's ExposeExpressionVisitor wraps every [ExpressionMethod] substitution in
                            //Sql.Alias(real, attr.Alias ?? member.Name) as a column-alias hint; peel it so the path
                            //walker sees the underlying expression. linq2db 5 did not have this wrap.
                            pathBody = mce.Arguments[0];
                        }
                        else
                        {
                            throw new InvalidOperationException($"Invalid property path for expression {mce}.");
                        }

                        break;
                    default:
                        throw new InvalidOperationException("Invalid property path.");
                }
            }

        }

        public static bool IsIndexerPropertyMethod(MethodInfo method)
        {
            var declaringType = method.DeclaringType;
            if (declaringType is null) return false;
            var indexerProperty = GetIndexerProperties(declaringType);
            foreach (var propertyInfo in indexerProperty)
            {
                if (propertyInfo.GetMethod == method || propertyInfo.SetMethod == method)
                    return true;
            }
            return false;
        }

        private static IEnumerable<PropertyInfo> GetIndexerProperties(Type type)
        {
            var defaultPropertyAttribute = type.GetCustomAttributes<DefaultMemberAttribute>()
                .FirstOrDefault();
            if (defaultPropertyAttribute is null) return [];
            return type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.Name == defaultPropertyAttribute.MemberName);
        }
    }

    [Sql.Extension(typeof(JsonValuePathBuilder),
        Precedence = Precedence.Primary,
        ServerSideOnly = true,
        CanBeNull = true)]
    public static TValue? Value<TProp, TValue>(TProp prop, Func<TProp, TValue> valueAccess)
    {
        return valueAccess(prop);
    }

    [Sql.Extension(typeof(JsonValuePathBuilder),
        Precedence = Precedence.Primary,
        ServerSideOnly = true,
        CanBeNull = true)]
    private static TValue? ValueInternal<TProp, TValue>(TProp prop, Expression<Func<TProp, TValue>> valueAccess)
    {
        return valueAccess.Compile()(prop);
    }

    //indicates that linq2db should rewrite Sense.SemanticDomains.Query()
    //into code in QueryExpression: Sense.SemanticDomains.QueryInternal().Select(v => v.Value)
    [ExpressionMethod(nameof(QueryExpression))]
    public static IQueryable<T> Query<T>(IEnumerable<T> value)
    {
        return value.AsQueryable();
    }

    private static Expression<Func<IEnumerable<T>, IQueryable<T>>> QueryExpression<T>()
    {
        return (values) => values.QueryInternal().Select(v => v.Value);
    }

    [ExpressionMethod(nameof(QueryExpressionMultiString))]
    public static IQueryable<string> QueryValues(MultiString values)
    {
        return values.Values.Values.AsQueryable();
    }

    private static Expression<Func<MultiString, IQueryable<string>>> QueryExpressionMultiString()
    {
        return (values) => values.QueryInternal().Select(v => v.Value);
    }

    [ExpressionMethod(nameof(QueryEntriesExpressionMultiString))]
    internal static IQueryable<JsonEach<string>> QueryEntries(MultiString values)
    {
        return values.Values.Select(kv => new JsonEach<string>(kv.Value, kv.Key.Code, "", 0, "", "")).AsQueryable();
    }

    private static Expression<Func<MultiString, IQueryable<JsonEach<string>>>> QueryEntriesExpressionMultiString() =>
        (values) => values.QueryInternal();

    //indicates that linq2db should rewrite Sense.SemanticDomains.Query(d => d.Code)
    //into code in QueryExpression: Sense.SemanticDomains.QueryInternal().Select(v => Sql.Value(v.Value, d => d.Code))
    [ExpressionMethod(nameof(QuerySelectExpression))]
    public static IQueryable<T_Value> Query<T, T_Value>(IEnumerable<T> value, Expression<Func<T, T_Value>> select)
    {
        return value.Select(select.Compile()).AsQueryable();
    }

    private static Expression<Func<IEnumerable<T>, Expression<Func<T, T_Value>>, IQueryable<T_Value>>> QuerySelectExpression<T, T_Value>()
    {
        return (values, select) => values.QueryInternal().Select(v => ValueInternal(v.Value, select)!);
    }

    //these 2 methods tell linq2db to treat the given property as a table where each row looks like a JsonEach
    //however we don't really care about any other columns and probably want to just use the value, that's what the QueryExpression does above
    [Sql.TableFunction("json_each", argIndices: [0])]
    private static IQueryable<JsonEach<T>> QueryInternal<T>(this IEnumerable<T> value)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.TableFunction("json_each", argIndices: [0])]
    private static IQueryable<JsonEach<string>> QueryInternal(this MultiString value)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.Expression("(select group_concat(s.value->>'Text', '') from json_each({0}->>'Spans') as s)", PreferServerSide = true)]
    public static string GetPlainText(RichString? richString)
    {
        return richString?.GetPlainText() ?? "";
    }

    [Sql.Expression("{0}", PreferServerSide = true)]
    public static string ToString(Guid? guid)
    {
        return guid?.ToString() ?? "";
    }

    //One writing system, or several with spaces between: see EntryFilterMapProvider.WritingSystems.
    //char(31) is EntryFilterMapProvider.TranslationSeparator
    private const string IsOneOf = "instr(' ' || {1} || ' ', ' ' || v.key || ' ') > 0";

    [Sql.Expression("(case when instr({1}, ' ') = 0 then {0}->>{1} else (select group_concat(nullif(v.value, ''), char(31)) from json_each({0}) as v where " + IsOneOf + ") end)", ServerSideOnly = true)]
    public static string PlainText(MultiString? texts, string writingSystems)
    {
        throw new NotImplementedException("only supported server side");
    }

    private const string PlainTextOfV = "(select group_concat(sp.value->>'Text', '') from json_each(v.value->'Spans') as sp)";

    [Sql.Expression("(case when instr({1}, ' ') = 0 then (select group_concat(sp.value->>'Text', '') from json_each({0}->{1}->'Spans') as sp) else (select group_concat(nullif(" + PlainTextOfV + ", ''), char(31)) from json_each({0}) as v where " + IsOneOf + ") end)", ServerSideOnly = true)]
    public static string PlainText(RichMultiString? texts, string writingSystems)
    {
        throw new NotImplementedException("only supported server side");
    }

    //what char.IsWhiteSpace knows (trim() alone only knows the space), and TranslationSeparator
    private const string WhiteSpace = "char(32,9,10,11,12,13,31,133,160,5760,8192,8193,8194,8195,8196,8197,8198,8199,8200,8201,8202,8232,8233,8239,8287,12288)";

    //any depth: json_tree reads the text once, json_each in json_each again for every level.
    //The atom of a translation's own "Text" is null, as that's an object
    private const string SpanWithText = "json_tree({0}) as node where node.key = 'Text' and trim(node.atom, " + WhiteSpace + ") <> ''";

    [Sql.Expression("trim({0}, " + WhiteSpace + ")", ServerSideOnly = true)]
    public static string Trim(string? text)
    {
        throw new NotImplementedException("only supported server side");
    }

    //null, not false: collections are compared with null
    [Sql.Expression("(select 1 from " + SpanWithText + " limit 1)", ServerSideOnly = true, CanBeNull = true)]
    public static int? HasTranslationOrNull(IEnumerable<Translation>? translations)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.Expression("coalesce((select group_concat(nullif(" + PlainTextOfV + ", ''), char(31)) from json_each({0}) as tr, json_each(tr.value->'Text') as v where " + IsOneOf + "), '')", ServerSideOnly = true)]
    public static string TranslationsPlainText(IEnumerable<Translation>? translations, string writingSystems)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.Expression("exists (select 1 from " + SpanWithText + ")", ServerSideOnly = true, IsPredicate = true)]
    public static bool HasPlainText(RichMultiString value)
    {
        throw new NotImplementedException("only supported server side");
    }

    private const string TextEntryContains = "not (t.key like '%-zxxx-%' and (t.key like '%-audio' or t.key like '%-audio-%')) and "
        + CustomSqliteFunctionInterceptor.ContainsFunction + "((select group_concat(s.value->>'Text', '') from json_each(t.value->'Spans') as s), {1}, {2})";

    //any writing system but audio, see SqlHelpers.IsAudioWs
    [Sql.Expression("exists (select 1 from json_each({0}) as t where " + TextEntryContains + ")", ServerSideOnly = true, IsPredicate = true)]
    internal static bool AnyTextContains(RichMultiString? text, string search, bool matchDiacritics)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.Expression("exists (select 1 from json_each({0}->'Texts') as cf, json_each(cf.value) as t where " + TextEntryContains + ")", ServerSideOnly = true, IsPredicate = true)]
    internal static bool AnyCustomTextContains(CustomFieldValues? values, string search, bool matchDiacritics)
    {
        throw new NotImplementedException("only supported server side");
    }

    [Sql.Expression("exists (select 1 from json_each({0}) as tr, json_each(tr.value->'Text') as t where " + TextEntryContains + ")", ServerSideOnly = true, IsPredicate = true)]
    internal static bool AnyTranslationContains(IEnumerable<Translation>? translations, string search, bool matchDiacritics)
    {
        throw new NotImplementedException("only supported server side");
    }

    //see EntryFilterMapProvider.EntryCustomFields. A writing system with audio (WritingSystemId.IsAudio) gives only the separator
    [Sql.Expression("coalesce((select group_concat(t, char(31)) from (select case when cf.key like '%-zxxx%-audio%' then char(31) else (select group_concat(cfs.value->>'Text', '') from json_each(cf.value->'Spans') as cfs) end as t from json_each({0}->'Texts'->{1}) as cf) where t <> ''), '')", ServerSideOnly = true)]
    public static string CustomFieldPlainText(CustomFieldValues? values, string fieldId)
    {
        throw new NotImplementedException("only supported server side");
    }

    //Json.Value's path walker can't handle a key captured from an outer json_each row; use At for that.
    [Sql.Expression("{0}->>{1}", ServerSideOnly = true)]
    public static string? At(MultiString value, string key)
    {
        throw new NotImplementedException("server-side only");
    }

    //maps to a row from json_each
    internal record JsonEach<T>(
        [property: Column("value")] T Value,
        [property: Column("key")] string Key,
        [property: Column("type")] string Type,
        [property: Column("id")] int Id,
        [property: Column("fullkey")] string FullKey,
        [property: Column("path")] string Path);

    /// <summary>
    /// Web-cased <see cref="JsonSerializerOptions"/> for talking to the sync server (camelCase wire format).
    /// Harmony's <see cref="HarmonyConfig.ConfigureExternalJsonOptions"/> adds its <see cref="SIL.Harmony.Changes.IChange"/>/<c>IObject</c>
    /// polymorphism (type-info modifier plus the change converter) so that <c>ChangeEntity&lt;IChange&gt;</c> fields in sync payloads round-trip.
    /// No MiniLcm modifiers: the server stores these changes as-is and other clients replay them, so a hidden
    /// [MiniLcmInternal] member embedded in a change (e.g. <see cref="Picture.Order"/> in <see cref="Changes.CreateSenseChange"/>) would be lost.
    /// </summary>
    public static JsonSerializerOptions MakeLcmCrdtSyncJsonOptions(this HarmonyConfig config)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };
        config.ConfigureExternalJsonOptions(options);
        return options;
    }

    internal static void ExampleSentenceTranslationModifier(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(ExampleSentence))
        {
            //legacy property
            var propertyInfo = typeInfo.CreateJsonPropertyInfo(typeof(RichMultiString), "Translation");
            propertyInfo.Set = (obj, value) =>
            {
                var exampleSentence = (ExampleSentence)obj;
                if (exampleSentence.Translations.Any()) throw new InvalidOperationException("Cannot set translations when they already exist.");
                var richString = (RichMultiString?)value;
                if (richString is null or { Count: 0 }) return;
#pragma warning disable CS0618 // Type or member is obsolete
                exampleSentence.Translations = [Translation.FromMultiString(richString)];
#pragma warning restore CS0618 // Type or member is obsolete
            };
            typeInfo.Properties.Add(propertyInfo);
        }
    }
}
