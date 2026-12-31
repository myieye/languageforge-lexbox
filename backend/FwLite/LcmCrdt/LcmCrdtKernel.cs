using System.Globalization;
using LcmCrdt.LocalSync;
using System.Linq.Expressions;
using System.Text.Json;
using MiniLcm.Media;
using MiniLcm.Models.Lcm;
using CustomFieldType = MiniLcm.Models.CustomFieldType;
using ReversalIndex = MiniLcm.Models.Lcm.ReversalIndex;
using Allomorph = MiniLcm.Models.Lcm.Allomorph;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Linq2db;
using SIL.Harmony.Core;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Data;
using LcmCrdt.Objects;
using LcmCrdt.RemoteSync;
using LinqToDB;
using LinqToDB.Data;
using LinqToDB.EntityFrameworkCore;
using LinqToDB.Extensions.Logging;
using LinqToDB.Mapping;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm.Filtering;
using MiniLcm.Import;
using MiniLcm.Project;
using MiniLcm.Validators;
using Refit;
using MiniLcm.Culture;
using LcmCrdt.Culture;
using LcmCrdt.FullTextSearch;
using LcmCrdt.MediaServer;
using LcmCrdt.Project;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json.Serialization.Metadata;
using LcmCrdt.Harmony;
using LcmCrdt.MiniLcmImp;

namespace LcmCrdt;

public static class LcmCrdtKernel
{
    /// <summary>
    /// Links authored before this version keep the rules they were added with. It has to be the number of the version
    /// that these rules are released in, and changes with it if the versions are renumbered.
    /// </summary>
    public const int LinksModelVersion = 4;

    /// <summary>Apps before this version gave a new entry its homograph number themselves, and changed no others</summary>
    public const int HomographsModelVersion = LinksModelVersion;
    public const int CustomFieldsModelVersion = 5;
    public const int ReversalEntriesModelVersion = 6;
    public const int ReviewedMarkModelVersion = 7;
    public const int SubsensesModelVersion = 8;
    public const int ViewAssignmentsModelVersion = 9;
    public const int ReadOnlyViewFieldsModelVersion = 10;
    public const int LcmLayerModelVersion = 11;

    public static IServiceCollection AddLcmCrdtClient(this IServiceCollection services)
    {
        services.AddLcmCrdtClientCore();
        services.AddScoped<UpdateEntrySearchTableInterceptor>();
        // Also expose it as a Harmony projected-entity interceptor so CRDT projection writes (which use
        // raw SQL and bypass EF change tracking) keep the FTS search table in sync. Same scoped instance.
        services.AddScoped<IProjectedEntityInterceptor>(sp => sp.GetRequiredService<UpdateEntrySearchTableInterceptor>());
        services.AddScoped<EntrySearchServiceFactory>();
        return services;
    }

    public static IServiceCollection AddLcmCrdtClientCore(this IServiceCollection services)
    {
        AvoidTrimming();
        LinqToDBForEFTools.Initialize();


        services.AddMemoryCache();
        services.AddSingleton<IMiniLcmCultureProvider, LcmCrdtCultureProvider>();
        services.AddSingleton<IWritingSystemCollatorProvider, WritingSystemCollatorProvider>();
        services.AddSingleton<ProjectImporter>();
        services.AddScoped<SnapshotAtCommitService>();
        services.AddSingleton<SetupCollationInterceptor>();
        // Expose it as a Harmony projected-entity interceptor so CRDT writing-system changes (raw-SQL
        // projection, no EF change tracking) invalidate the cached writing-system lists used for collations.
        services.AddSingleton<IProjectedEntityInterceptor>(sp => sp.GetRequiredService<SetupCollationInterceptor>());
        services.AddDbContextFactory<LcmCrdtDbContext, LcmCrdtDbContextFactory>(ConfigureDbOptions, ServiceLifetime.Scoped);
        services.AddScoped(sp => (LcmCrdtDbContextFactory)sp.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>());
        services.RemoveAll<LcmCrdtDbContext>();//we don't want to be able to inject these directly as they will leak.
        services.AddOptions<LcmCrdtConfig>().BindConfiguration("LcmCrdt");

        services.AddCrdtDataDbFactory<LcmCrdtDbContext>(
            config => ConfigureCrdt(config, false)//don't add remote resources because they are added in AddCrdtRemoteResources
        );
        services.AddCrdtRemoteResources<LcmFileMetadata>();
        services.AddOptions<HarmonyConfig>().PostConfigure((HarmonyConfig harmonyConfig, IOptions<LcmCrdtConfig> lcmConfig) =>
        {
            harmonyConfig.LocalResourceCachePath = lcmConfig.Value.LocalResourceCachePath();
            // iOS reassigns the app container path on every update or reinstall, so an absolute LocalPath goes stale
            // while the cached file moves with the app (#2693). Harmony resolves relative rows against the cache path.
            harmonyConfig.StoreLocalResourcePathsRelativeToCache = true;
        });
        services.AddScoped<IMiniLcmApi, CrdtMiniLcmApi>();
        services.AddScoped<HarmonyChangeWriter>();

        services.AddScoped<CrdtWritingSystemApi>();
        services.AddScoped<CrdtSemanticDomainsApi>();
        services.AddScoped<CrdtPublicationApi>();
        services.AddScoped<CrdtComplexFormComponentApi>();
        services.AddScoped<CrdtMorphTypeApi>();
        services.AddScoped<CrdtPartsOfSpeechApi>();
        services.AddScoped<CrdtComplexFormTypesApi>();
        services.AddScoped<CrdtVariantTypesApi>();
        services.AddScoped<CrdtVariantApi>();
        services.AddScoped<CrdtEntryApi>();
        services.AddScoped<CrdtMergeApi>();
        services.AddScoped<CrdtSenseApi>();
        services.AddScoped<CrdtExampleSentenceApi>();
        services.AddScoped<CrdtPictureApi>();
        services.AddScoped<CrdtMediaApi>();
        services.AddScoped<CrdtCustomViewApi>();
        services.AddScoped<CrdtCommentApi>();
        services.AddScoped<CrdtPluginApi>();
        services.AddScoped<CrdtCustomFieldApi>();
        services.AddScoped<CrdtReversalEntryApi>();
        services.AddScoped<CrdtReviewApi>();
        services.AddScoped<ReviewQueries>();

        services.AddScoped<CommitMetadataInterceptor>();
        services.AddScoped<MiniLcmRepositoryFactory>();
        services.AddMiniLcmValidators();
        services.AddSingleton<ProjectDataCache>();
        services.AddScoped<CurrentProjectService>();
        services.AddScoped<HistoryService>();
        services.AddScoped<EntryRestoreService>();
        services.AddScoped<VersionRestoreService>();
        services.AddScoped<LocalCommentReadStatusService>();
        services.AddScoped<LcmMediaService>();
        services.AddScoped<SyncRepository>();
        services.AddScoped<ProjectIdentityService>();
        services.AddScoped<CurrentAuthorService>();
        services.TryAddSingleton<ILocalAuthorProvider, NoLocalAuthorProvider>();
        services.AddSingleton<CrdtProjectsService>();
        services.AddSingleton<IProjectProvider>(s => s.GetRequiredService<CrdtProjectsService>());

        services.AddHttpClient();
        services.AddSingleton(provider => new RefitSettings
        {
            ContentSerializer = new SystemTextJsonContentSerializer(
                provider.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions())
        });
        services.AddSingleton<CrdtHttpSyncService>();
        services.AddSingleton<IRefitHttpServiceFactory, RefitHttpServiceFactory>();
        return services;
    }

    // DynamicDependency prevents the trimmer from removing ClearAllPools (used by LinqToDB via reflection)
    // without actually calling it — ClearAllPools() clears ALL pools globally and breaks parallel tests.
    [System.Diagnostics.CodeAnalysis.DynamicDependency(nameof(SqliteConnection.ClearAllPools), typeof(SqliteConnection))]
    private static void AvoidTrimming()
    {
    }

    /// <summary>
    /// Pools are keyed by the exact connection string, so clearing a project's pool must use this string too:
    /// the builder quotes a path with a space, so a hand-built string would name a different (empty) pool.
    /// Never creates the file: a sync that is still queued or running when its project is deleted would otherwise leave
    /// an empty file, which counts as a local project and stops it from being downloaded again.
    /// </summary>
    public static string DbConnectionString(string dbPath) =>
        new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadWrite }.ConnectionString;

    /// <summary>
    /// Creates the empty file for a new project, which <see cref="DbConnectionString"/> can then open.
    /// </summary>
    internal static async Task CreateDbFile(string dbPath)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        // EF only sets this on files it creates itself
        command.CommandText = "PRAGMA journal_mode = 'wal'";
        await command.ExecuteNonQueryAsync();
    }

    public static void ConfigureDbOptions(IServiceProvider provider, DbContextOptionsBuilder builder)
    {
        var projectContext = provider.GetRequiredService<CurrentProjectService>();
        projectContext.ValidateProjectScope();
#if DEBUG
        builder.EnableSensitiveDataLogging();
#endif
        builder.EnableDetailedErrors();
        if (OperatingSystem.IsAndroid())
        {
            // Sometimes Android can throw a pending model changes warning, even though no changes are
            // detected on Windows/Desktop. Something to do with how it's compiled/what gets lost/trimmed when compiling.
            // When that happens it can be challenging to figure out what the reason is, but it can also be critical.
            // One strategy is to uncomment the lines below, so that the warning is reduced to a log
            // instead of a throw, so that the app will at least run.
            // Then exercise every aspect of the new model and look for root-cause exceptions.
            // E.g. property nullability might get lost/mishandeled.

            // Using a compiled model is potentially the correct long-term path to more explicitly prevent discrepencies like this. 🤷

            // builder.ConfigureWarnings(w =>
            //     w.Log(RelationalEventId.PendingModelChangesWarning));
        }
        builder.UseSqlite(DbConnectionString(projectContext.Project.DbPath))
            .UseLinqToDbCrdt(provider)
            .UseLinqToDB(optionsBuilder =>
            {
                // Extend the mapping schema UseLinqToDbCrdt (above) registered: it configures Harmony's
                // Commit.HybridDateTime.DateTime UTC conversion there, and a fresh schema would shadow it,
                // making linq2db read commit timestamps in local time (issue #2092). A null schema means
                // that invariant broke, so fail loudly rather than silently regressing.
                var mappingSchema = optionsBuilder.DbContextOptions.GetLinqToDBOptions()?.ConnectionOptions.MappingSchema
                    ?? throw new InvalidOperationException(
                        "linq2db mapping schema was not registered by UseLinqToDbCrdt; Harmony's Commit UTC conversion would be missing (issue #2092).");
                new FluentMappingBuilder(mappingSchema)
                    .HasAttribute(
                        ((Func<string?, string, TextComparison, CompareOptions, bool>)TextFilter.Matches).Method,
                        new Sql.ExpressionAttribute(CustomSqliteFunctionInterceptor.MatchesTextFunction + "({0}, {1}, {2}, {3})"))
                    .Entity<Sense>().Property(s => s.SemanticDomains).IsExpression(SenseSemanticDomainsExpression(), isColumn: false)
                    .Entity<Entry>().Property(e => e.PublishIn).IsExpression(EntryPublishInExpression(), isColumn: false)
                    .Entity<Entry>().Association(e => e.QueryMorphType(), e => e.MorphType, m => m!.Kind)
                    .Entity<Sense>().Association(s => EntryQueryHelpers.QueryOnlyThisSense(s), (s, same) => s.Id == same.Id)
                    .Entity<ComplexFormComponent>().Association(c => EntryQueryHelpers.QueryComponentEntry(c), c => c.ComponentEntryId, e => e!.Id)
                    .Entity<ComplexFormComponent>().Association(c => EntryQueryHelpers.QueryComponentSense(c), c => c.ComponentSenseId, s => s!.Id)
                    .Entity<ComplexFormComponent>().Association(c => EntryQueryHelpers.QueryComplexFormEntry(c), c => c.ComplexFormEntryId, e => e!.Id)
                    .Entity<ComplexFormComponent>().Property(c => c.ComponentHeadword).IsExpression(c => EntryQueryHelpers.QueryComponentEntry(c)!.QueryLinkName(), isColumn: true, alias: "componentHeadword")
                    .Entity<ComplexFormComponent>().Property(c => c.ComplexFormHeadword).IsExpression(c => EntryQueryHelpers.QueryComplexFormEntry(c)!.QueryLinkName(), isColumn: true, alias: "complexFormHeadword")
                    .Entity<Variant>().Association(v => EntryQueryHelpers.QueryVariantEntry(v), v => v.VariantEntryId, e => e!.Id)
                    .Entity<Variant>().Association(v => EntryQueryHelpers.QueryMainEntry(v), v => v.MainEntryId, e => e!.Id)
                    .Entity<Variant>().Property(v => v.VariantHeadword).IsExpression(v => EntryQueryHelpers.QueryVariantEntry(v)!.QueryLinkName(), isColumn: true, alias: "variantHeadword")
                    .Entity<Variant>().Property(v => v.MainHeadword).IsExpression(v => EntryQueryHelpers.QueryMainEntry(v)!.QueryLinkName(), isColumn: true, alias: "mainHeadword")
                    .Entity<RichString>().Member(r => r.GetPlainText()).IsExpression(r => Json.GetPlainText(r))
                    .Entity<Guid>().Member(g => g.ToString()).IsExpression(g => Json.ToString(g))
                    .Build();
                mappingSchema.SetConvertExpression((WritingSystemId id) =>
                    new DataParameter { Value = id.Code, DataType = DataType.Text });
                optionsBuilder.AddCustomOptions(options => options.UseSQLite());

                // Register read-relevant interceptors for LinqToDB
                var sqliteFunctionInterceptor = new CustomSqliteFunctionInterceptor();
                var collationInterceptor = provider.GetRequiredService<SetupCollationInterceptor>();
                optionsBuilder.AddInterceptor(sqliteFunctionInterceptor);
                optionsBuilder.AddInterceptor(collationInterceptor);

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory is not null)
                    optionsBuilder.AddCustomOptions(dataOptions => dataOptions.UseLoggerFactory(loggerFactory));
            });

        // Register interceptors for EF Core
        builder.AddInterceptors(new CustomSqliteFunctionInterceptor(), provider.GetRequiredService<SetupCollationInterceptor>());

        // UpdateEntrySearchTableInterceptor is write-only (updates FTS table), so only register with EF Core
        var updateSearchTableInterceptor = provider.GetService<UpdateEntrySearchTableInterceptor>();
        if (updateSearchTableInterceptor is not null)
            builder.AddInterceptors(updateSearchTableInterceptor);
    }

    private static Expression<Func<Sense, IQueryable<SemanticDomain>>> SenseSemanticDomainsExpression()
    {
        //using Sql.Property, otherwise if we used `s.SemanticDomains` again it would be recursively rewritten
        return s => Json.Query(Sql.Property<IList<SemanticDomain>>(s, nameof(Sense.SemanticDomains)));
    }

    private static Expression<Func<Entry, IQueryable<Publication>>> EntryPublishInExpression()
    {
        //using Sql.Property, otherwise if we used `e.PublishIn` again it would be recursively rewritten
        return e => Json.Query(Sql.Property<IList<Publication>>(e, nameof(Entry.PublishIn)));
    }

    public static void ConfigureCrdt(HarmonyConfig config, bool addRemoteResourceEntity = true)
    {
        config.EnableProjectedTables = true;
        // Foreign keys between projected tables must be NoAction. Harmony removes references itself (RemoveReference),
        // and a database cascade also takes rows that the same batch moves to another parent.
        config.ObjectTypeListBuilder
            .CustomAdapter<IObjectWithId, MiniLcmCrdtAdapter>()
            .Add<Entry>(builder =>
            {
                builder.Ignore(e => e.Merged).Ignore(e => e.FromMerged).Ignore(e => e.MergedHere); // only for replaying history, from the snapshots
                builder.HasMany(e => e.Components)
                    .WithOne()
                    .HasPrincipalKey(entry => entry.Id)
                    .HasForeignKey(c => c.ComplexFormEntryId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.HasMany(e => e.ComplexForms)
                    .WithOne()
                    .HasPrincipalKey(entry => entry.Id)
                    .HasForeignKey(c => c.ComponentEntryId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.HasMany(e => e.VariantOf)
                    .WithOne()
                    .HasForeignKey(v => v.VariantEntryId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.HasMany(e => e.Variants)
                    .WithOne()
                    .HasForeignKey(v => v.MainEntryId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder
                    .Property(e => e.ComplexFormTypes)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<List<ComplexFormType>>(json,
                            (JsonSerializerOptions?)null) ?? new());
                builder
                    .Property(e => e.PublishIn)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<List<Publication>>(json,
                                (JsonSerializerOptions?)null) ?? new());
            })
            .Add<Sense>(builder =>
            {
                builder.Ignore(s => s.Merged).Ignore(s => s.FromMerged).Ignore(s => s.MergedHere);
                // No key for ComplexFormComponent.ComponentSenseId: a newer app can create a sense in a way that this one can't
                // read and then link it, and a key would fail the whole sync. The other references are null or deleted then.
                builder.HasMany<Variant>()
                    .WithOne()
                    .HasForeignKey(v => v.MainSenseId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.HasOne<Entry>()
                    .WithMany(e => e.Senses)
                    .HasForeignKey(sense => sense.EntryId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.HasOne<PartOfSpeech>(sense => sense.PartOfSpeech)
                    .WithMany()
                    .HasForeignKey(sense => sense.PartOfSpeechId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.Property(s => s.SemanticDomains)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<List<SemanticDomain>>(json, (JsonSerializerOptions?)null) ?? new());
                builder.Property(s => s.Pictures)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => string.IsNullOrEmpty(json) ? new() : JsonSerializer.Deserialize<List<Picture>>(json, (JsonSerializerOptions?)null) ?? new());
            })
            .Add<ExampleSentence>(builder =>
            {
                builder.HasOne<Sense>()
                    .WithMany(s => s.ExampleSentences)
                    .HasForeignKey(e => e.SenseId)
                    .OnDelete(DeleteBehavior.NoAction);
                builder.Property(s => s.Translations)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => DeserializeTranslations(json));
            })
            .Add<WritingSystem>(builder =>
            {
                builder.HasIndex(ws => new { ws.WsId, ws.Type }).IsUnique();
                builder.Property(w => w.Exemplars)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<string[]>(json, (JsonSerializerOptions?)null) ??
                                Array.Empty<string>());
            })
            .Add<PartOfSpeech>()
            .Add<Publication>()
            .Add<SemanticDomain>()
            .Add<ComplexFormType>()
            .Add<CustomView>(builder =>
            {
                builder.Property(v => v.EntryFields)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<ViewField[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<ViewField>());
                builder.Property(v => v.SenseFields)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<ViewField[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<ViewField>());
                builder.Property(v => v.ExampleFields)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<ViewField[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<ViewField>());

                var writingSystemArrayConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<ViewWritingSystem[]?, string?>(
                    list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                    json => json == null ? null : JsonSerializer.Deserialize<ViewWritingSystem[]>(json, (JsonSerializerOptions?)null));
                builder.Property(v => v.Vernacular)
                    .IsRequired(false) // required on Android
                    .HasColumnType("jsonb")
                    .HasConversion(writingSystemArrayConverter);
                builder.Property(v => v.Analysis)
                    .IsRequired(false) // required on Android
                    .HasColumnType("jsonb")
                    .HasConversion(writingSystemArrayConverter);
            })
            .Add<ViewAssignment>()
            .Add<Plugin>(builder =>
            {
                builder.Property(p => p.MediaUri)
                    .HasConversion(uri => uri.ToString(), value => new MediaUri(value));
                var tokenArrayConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<string[], string>(
                    list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<string[]>(json, (JsonSerializerOptions?)null) ?? Array.Empty<string>());
                builder.Property(p => p.Permissions).HasColumnType("jsonb").HasConversion(tokenArrayConverter);
                builder.Property(p => p.Contexts).HasColumnType("jsonb").HasConversion(tokenArrayConverter);
                builder.Property(p => p.Requires).HasColumnType("jsonb").HasConversion(tokenArrayConverter);
            })
            .Add<ReversalEntry>(builder =>
            {
                // No foreign keys: the stored parent and senses may be deleted
                builder.Property(r => r.WritingSystem).UseCollation("NOCASE");
                builder.Property(r => r.SenseIds)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<List<Guid>>(json, (JsonSerializerOptions?)null) ?? new());
            })
            .Add<CommentThread>(builder =>
            {
                builder.HasIndex(t => new { t.SubjectType, t.SubjectId });
                builder.HasIndex(t => t.CreatedAt);
                builder.HasMany(t => t.Comments)
                    .WithOne()
                    .HasForeignKey(c => c.CommentThreadId)
                    .OnDelete(DeleteBehavior.NoAction);
            })
            .Add<UserComment>(builder =>
            {
                builder.HasIndex(c => c.CommentThreadId);
                builder.HasIndex(c => c.CreatedAt);
            })
            .Add<ReviewMark>(builder =>
            {
                builder.HasIndex(m => m.EntryId);
                builder.Property(m => m.Seen)
                    .IsRequired(false) // required on Android
                    .HasColumnType("jsonb")
                    .HasConversion(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Guid[]?, string?>(
                        list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => json == null ? null : JsonSerializer.Deserialize<Guid[]>(json, (JsonSerializerOptions?)null)));
            })
            .Add<MorphType>()
            .Add<ComplexFormComponent>(builder =>
            {
                const string componentSenseId = "ComponentSenseId";
                builder.ToTable("ComplexFormComponents");
                builder.Property(c => c.ComponentSenseId).HasColumnName(componentSenseId);
                //these indexes are used to ensure that we don't create duplicate complex form components
                //we need the filter otherwise 2 components which are the same and have a null sense id can be created because 2 rows with the same null are not considered duplicates
                builder.HasIndex(component => new
                {
                    component.ComplexFormEntryId,
                    component.ComponentEntryId,
                    component.ComponentSenseId
                }).IsUnique().HasFilter($"{componentSenseId} IS NOT NULL");
                builder.HasIndex(component => new
                {
                    component.ComplexFormEntryId,
                    component.ComponentEntryId
                }).IsUnique().HasFilter($"{componentSenseId} IS NULL");
            })
            .Add<VariantType>()
            .Add<Variant>(builder =>
            {
                builder.ToTable("Variants");
                builder.Property(v => v.Types)
                    .HasColumnType("jsonb")
                    .HasConversion(list => JsonSerializer.Serialize(list, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<List<VariantTypeRef>>(json, (JsonSerializerOptions?)null) ?? new());
            })
            .Add<CustomFieldDefinition>()
            .Add<EntryReference>(ConfigureLcmEntity<EntryReference, EntryReferenceDetails>)
            .Add<ReversalIndex>(ConfigureLcmEntity<ReversalIndex, ReversalIndexDetails>)
            .Add<Allomorph>(ConfigureLcmEntity<Allomorph, AllomorphDetails>);

        static void ConfigureLcmEntity<T, TDetails>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> builder)
            where T : LcmEntity<T, TDetails>, new() where TDetails : LcmDetails, new()
        {
            builder.HasIndex(e => e.OwnerId);
            builder.Property(e => e.Details).HasColumnType("jsonb").HasConversion(
                details => JsonSerializer.Serialize(details, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<TDetails>(json, (JsonSerializerOptions?)null) ?? new());
        }

        // A change type from a newer client is kept as an OpaqueChange and replayed after the upgrade
        // (see model versions below); the default Throw would stop every older client from syncing.
        config.UnknownChangeHandling = UnknownChangeHandling.Fallback;

        // Released model versions must never change: list a new or modified change type in a new version.
        // A new change type other than a Delete or JsonPatch change also needs an instance in UseChangesTests.GetAllChanges().
        config.ModelVersionBuilder
            .Add(0, "Before model versions", v => v
                .Change<JsonPatchChange<Entry>>()
                .Change<JsonPatchChange<Sense>>()
                .Change<JsonPatchChange<WritingSystem>>()
                .Change<JsonPatchChange<PartOfSpeech>>()
                .Change<JsonPatchChange<SemanticDomain>>()
                .Change<JsonPatchChange<ComplexFormType>>()
                .Change<JsonPatchChange<MorphType>>()
                .Change<JsonPatchChange<Publication>>()
                .Change<DeleteChange<Entry>>()
                .Change<DeleteChange<Sense>>()
                .Change<DeleteChange<WritingSystem>>()
                .Change<DeleteChange<PartOfSpeech>>()
                .Change<DeleteChange<SemanticDomain>>()
                .Change<DeleteChange<ComplexFormType>>()
                .Change<DeleteChange<ComplexFormComponent>>()
                .Change<DeleteChange<Publication>>()
                .Change<SetPartOfSpeechChange>()
                .Change<MoveSenseToEntryChange>()
                .Change<AddSemanticDomainChange>()
                .Change<RemoveSemanticDomainChange>()
                .Change<ReplaceSemanticDomainChange>()
                .Change<CreateEntryChange>()
                .Change<CreateSenseChange>()
                .Change<CreateExampleSentenceChange>()
                .Change<JsonPatchExampleSentenceChange>()
                .Change<Changes.SetOrderChange<ExampleSentence>>()
                .Change<MoveExampleSentenceToSenseChange>()
                .Change<DeleteChange<ExampleSentence>>()
                .Change<AddTranslationChange>()
                .Change<RemoveTranslationChange>()
                .Change<UpdateTranslationChange>()
                .Change<SetFirstTranslationIdChange>()
                .Change<CreateSensePictureChange>()
                .Change<UpdateSensePictureChange>()
                .Change<ReorderSensePictureChange>()
                .Change<RemoveSensePictureChange>()
                .Change<CreatePartOfSpeechChange>()
                .Change<CreateSemanticDomainChange>()
                .Change<CreateWritingSystemChange>()
                .Change<CreatePublicationChange>()
                .Change<SetMainPublicationChange>()
                .Change<AddComplexFormTypeChange>()
                .Change<AddEntryComponentChange>()
                .Change<RemoveComplexFormTypeChange>()
                .Change<AddPublicationChange>()
                .Change<RemovePublicationChange>()
                .Change<ReplacePublicationChange>()
                .Change<CreateComplexFormType>()
                .Change<CreateCustomViewChange>()
                .Change<EditCustomViewChange>()
                .Change<DeleteChange<CustomView>>()
                .Change<CreateCommentThreadChange>()
                .Change<CreateUserCommentChange>()
                .Change<EditUserCommentChange>()
                .Change<SetCommentThreadStatusChange>()
                .Change<DeleteChange<CommentThread>>()
                .Change<DeleteChange<UserComment>>()
                .Change<CreateMorphTypeChange>()
                .Change<Changes.SetOrderChange<Sense>>()
                .Change<Changes.SetOrderChange<ComplexFormComponent>>()
                .Change<Changes.SetOrderChange<WritingSystem>>()
                //registered by AddRemoteResourceEntity below, or AddCrdtRemoteResources in DI
                .RemoteResourceChanges<LcmFileMetadata>())
            .AddMajor(1, "Regenerate snapshots", v => v
                //legacy translation patches created the first translation with a random id
                .Change<JsonPatchExampleSentenceChange>(invalidateFrom: 0))
            .Add(2, "Plugins", v => v
                .Change<CreatePluginChange>()
                .Change<EditPluginChange>()
                .Change<DeleteChange<Plugin>>())
            // no new changes: repairs projects that lost edits an older app stored without being able to read them
            .AddMajor(3, "Rebuild")
            // Copies of other entities follow their source: the listed changes copy from current state instead of
            // their payload (a new link goes to where its sense is), entries reference what they copy, and CopiedDataReactions refresh stale copies.
            // The reactions and references affect the replay of every change type, so all snapshots are regenerated.
            // Links added from this version on also have other rules for loops, see AddEntryComponentChange. Variants are new in it.
            .AddMajor(LinksModelVersion, "Keep copied data in sync", v => v
                .Change<AddSemanticDomainChange>(invalidateFrom: 0)
                .Change<ReplaceSemanticDomainChange>(invalidateFrom: 0)
                .Change<SetPartOfSpeechChange>(invalidateFrom: 0)
                .Change<CreateSenseChange>(invalidateFrom: 0)
                .Change<AddPublicationChange>(invalidateFrom: 0)
                .Change<ReplacePublicationChange>(invalidateFrom: 0)
                .Change<AddComplexFormTypeChange>(invalidateFrom: 0)
                .Change<AddEntryComponentChange>(invalidateFrom: 0)
                .Change<CreateVariantTypeChange>()
                .Change<JsonPatchChange<VariantType>>()
                .Change<DeleteChange<VariantType>>()
                .Change<AddVariantChange>()
                .Change<JsonPatchChange<Variant>>()
                .Change<DeleteChange<Variant>>()
                .Change<AddVariantTypeChange>()
                .Change<RemoveVariantTypeChange>()
                .Change<MergeChange<Entry>>()
                .Change<MergeChange<Sense>>()
                .Change<UndoMergeChange<Entry>>()
                .Change<UndoMergeChange<Sense>>()
                .Change<DeleteWithMergedChange<Entry>>()
                .Change<DeleteWithMergedChange<Sense>>()
                //what these add to a merged entry or sense goes where it was merged, also when an older app wrote them
                .Change<MoveSenseToEntryChange>()
                .Change<CreateExampleSentenceChange>()
                .Change<MoveExampleSentenceToSenseChange>()
                .Change<CreateCommentThreadChange>()
                //a new entry can leave its homograph number to the replay
                .Change<CreateEntryChange>())
            .Add(CustomFieldsModelVersion, "Custom fields", v => v
                .Change<CreateCustomFieldDefinitionChange>()
                .Change<EditCustomFieldDefinitionChange>()
                .Change<DeleteChange<CustomFieldDefinition>>()
                .Change<SetCustomFieldTextChange<Entry>>()
                .Change<SetCustomFieldTextChange<Sense>>()
                .Change<SetCustomFieldTextChange<ExampleSentence>>())
            .Add(ReversalEntriesModelVersion, "Reversal entries", v => v
                .Change<CreateReversalEntryChange>()
                .Change<JsonPatchChange<ReversalEntry>>()
                .Change<DeleteChange<ReversalEntry>>()
                .Change<SetReversalEntryParentChange>()
                .Change<Changes.SetOrderChange<ReversalEntry>>()
                .Change<AddReversalSenseChange>()
                .Change<RemoveReversalSenseChange>())
            .Add(ReviewedMarkModelVersion, "Reviewed mark", v => v
                .Change<SetReviewMarkChange>())
            .Add(SubsensesModelVersion, "Subsenses", v => v
                .Change<SetSenseParentChange>())
            .Add(ViewAssignmentsModelVersion, "View assignments", v => v
                .Change<SetViewAssignmentChange>())
            // no new types: these got the read-only fields, which an older app keeps but doesn't apply
            .Add(ReadOnlyViewFieldsModelVersion, "Read-only fields in views", v => v
                .Change<CreateCustomViewChange>()
                .Change<EditCustomViewChange>())
            .Add(LcmLayerModelVersion, "Typed entities for liblcm", v => v
                .Change<CreateLcmEntityChange<EntryReference>>()
                .Change<EditFieldsChange<EntryReference>>()
                .Change<DeleteChange<EntryReference>>()
                .Change<CreateLcmEntityChange<ReversalIndex>>()
                .Change<EditFieldsChange<ReversalIndex>>()
                .Change<DeleteChange<ReversalIndex>>()
                .Change<CreateLcmEntityChange<Allomorph>>()
                .Change<EditFieldsChange<Allomorph>>()
                .Change<DeleteChange<Allomorph>>()
                .Change<EditFieldsChange<Entry>>()
                .Change<SetCustomFieldNumberChange<Sense>>()
                .Change<SetCustomFieldItemChange<Sense>>());

        // Dynamic changes, see backend/FwLite/AGENTS.md. Changing a reaction needs a new model version.
        CopiedDataReactions.Register(config.Reactions);
        HomographReactions.Register(config.Reactions);
        MergeReactions.Register(config.Reactions);

        // Attach the legacy ExampleSentence translation modifier via Harmony's deferred JSON hook.
        // Do NOT read config.JsonSerializerOptions directly here: SIL.Harmony freezes its type registration
        // the first time the options are built, which would happen before the AddRemoteResourceEntity call
        // below (and AddCrdtRemoteResources in DI) and throw. ConfigureJsonOptions defers the tweak until
        // options are built.
        config.ConfigureJsonOptions(options =>
        {
            // Append to Harmony's existing resolver rather than replacing it (see ConfigureJsonOptions docs).
            if (options.TypeInfoResolver is DefaultJsonTypeInfoResolver resolver)
                resolver.Modifiers.Add(Json.ExampleSentenceTranslationModifier);
            else
                options.TypeInfoResolver = (options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
                    .WithAddedModifier(Json.ExampleSentenceTranslationModifier);
        });

        if (addRemoteResourceEntity)
            config.AddRemoteResourceEntity<LcmFileMetadata>();
    }

    /// <summary>
    /// The registered CRDT change types together with their serialized <c>$type</c> discriminators, straight
    /// from Harmony's registration. Prefer this over <see cref="AllChangeTypes"/> when you need the
    /// discriminator, so it can't drift from what the serializer actually writes.
    /// </summary>
    public static IReadOnlyList<RegisteredChangeType> AllRegisteredChanges()
    {
        var harmonyConfig = new HarmonyConfig();
        ConfigureCrdt(harmonyConfig);
        return harmonyConfig.ChangeTypes;
    }

    public static IEnumerable<Type> AllChangeTypes()
    {
        return AllRegisteredChanges().Select(t => t.Type);
    }

    public static IEnumerable<Type> AllObjectTypes()
    {
        var harmonyConfig = new HarmonyConfig();
        ConfigureCrdt(harmonyConfig);
        return harmonyConfig.ObjectTypes;
    }

    private static IList<Translation> DeserializeTranslations(string json)
    {
        //in the db Translations may be a list, or they could be a json object, so we need to deserialize it differently
        var deserializationTarget = JsonSerializer.Deserialize<DbTranslationDeserializationTarget>(json);
        return deserializationTarget?.GetTranslations() ?? [];
    }

    public static async Task<IMiniLcmApi> OpenCrdtProject(this IServiceProvider services, CrdtProject project)
    {
        await services.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        return services.GetRequiredService<IMiniLcmApi>();
    }
}
