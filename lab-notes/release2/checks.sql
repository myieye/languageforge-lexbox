-- 1. Changes that release 2 doesn't know, or that a newer build wrote. Read only. Empty result = fine.
SET default_transaction_read_only = on;
WITH known(type) AS (SELECT unnest(ARRAY[
    'AddComplexFormTypeChange', 'AddEntryComponentChange', 'AddPublicationChange', 'AddReversalSenseChange',
    'AddSemanticDomainChange', 'AddTranslationChange', 'AddVariantChange', 'AddVariantTypeChange',
    'CreateCommentThreadChange', 'CreateComplexFormType', 'CreateCustomFieldDefinitionChange',
    'CreateCustomViewChange', 'CreateEntryChange', 'CreateExampleSentenceChange', 'CreateMorphTypeChange',
    'CreatePartOfSpeechChange', 'CreatePluginChange', 'CreatePublicationChange', 'CreateReversalEntryChange',
    'CreateSemanticDomainChange', 'CreateSenseChange', 'CreateSensePictureChange', 'CreateUserCommentChange',
    'CreateVariantTypeChange', 'CreateWritingSystemChange', 'DeleteWithMerged:Entry', 'DeleteWithMerged:Sense',
    'EditCustomFieldDefinitionChange', 'EditCustomViewChange', 'EditPluginChange', 'EditUserCommentChange',
    'Merge:Entry', 'Merge:Sense', 'MoveExampleSentenceToSenseChange', 'MoveSenseToEntryChange',
    'RemoveComplexFormTypeChange', 'RemovePublicationChange', 'RemoveReversalSenseChange',
    'RemoveSemanticDomainChange', 'RemoveSensePictureChange', 'RemoveTranslationChange', 'RemoveVariantTypeChange',
    'ReorderSensePictureChange', 'ReplacePublicationChange', 'ReplaceSemanticDomainChange',
    'SetCommentThreadStatusChange', 'SetCustomFieldText:Entry', 'SetCustomFieldText:ExampleSentence',
    'SetCustomFieldText:Sense', 'SetFirstTranslationIdChange', 'SetMainPublicationChange',
    'SetOrderChange:ComplexFormComponent', 'SetOrderChange:ExampleSentence', 'SetOrderChange:ReversalEntry',
    'SetOrderChange:Sense', 'SetOrderChange:WritingSystem', 'SetParentChange:ReversalEntry',
    'SetPartOfSpeechChange', 'UndoMerge:Entry', 'UndoMerge:Sense', 'UpdateSensePictureChange',
    'UpdateTranslationChange', 'create:pendingUpload', 'create:remote-resource', 'delete:CommentThread',
    'delete:ComplexFormComponent', 'delete:ComplexFormType', 'delete:CustomFieldDefinition', 'delete:CustomView',
    'delete:Entry', 'delete:ExampleSentence', 'delete:PartOfSpeech', 'delete:Plugin', 'delete:Publication',
    'delete:RemoteResource', 'delete:ReversalEntry', 'delete:SemanticDomain', 'delete:Sense', 'delete:UserComment',
    'delete:Variant', 'delete:VariantType', 'delete:WritingSystem', 'jsonPatch:ComplexFormType', 'jsonPatch:Entry',
    'jsonPatch:ExampleSentence', 'jsonPatch:MorphType', 'jsonPatch:PartOfSpeech', 'jsonPatch:Publication',
    'jsonPatch:ReversalEntry', 'jsonPatch:SemanticDomain', 'jsonPatch:Sense', 'jsonPatch:Variant',
    'jsonPatch:VariantType', 'jsonPatch:WritingSystem', 'set:remote-resource-metadata', 'uploaded:RemoteResource'])),
changes AS (
  SELECT c."ProjectId", c."HybridDateTime_DateTime" AS at,
         coalesce((e->>'AuthoredModelVersion')::int, 0) AS version,
         -- old rows have the change as a string with JSON in it
         CASE jsonb_typeof(e->'Change') WHEN 'string' THEN (e->>'Change')::jsonb ELSE e->'Change' END AS change
  FROM "CrdtCommits" c CROSS JOIN LATERAL jsonb_array_elements(CASE jsonb_typeof(c."ChangeEntities") WHEN 'array' THEN c."ChangeEntities" END) e
)
SELECT change->>'$type' AS type, version, p."Code", count(*), min(at)::date AS first, max(at)::date AS last
FROM changes JOIN "Projects" p ON p."Id" = "ProjectId"
WHERE version > 6 OR change->>'$type' IS NULL OR change->>'$type' NOT IN (SELECT type FROM known)
GROUP BY 1, 2, 3 ORDER BY 4 DESC;

-- 2. Projects with changes that only release 2 knows. Release 1's server refuses to sync them with FieldWorks.
--    Empty before the update, unless somebody has a newer app. Afterwards every project that was synced.
WITH changes AS (
  SELECT c."ProjectId", c."HybridDateTime_DateTime" AS at,
         CASE jsonb_typeof(e->'Change') WHEN 'string' THEN (e->>'Change')::jsonb ELSE e->'Change' END AS change
  FROM "CrdtCommits" c CROSS JOIN LATERAL jsonb_array_elements(CASE jsonb_typeof(c."ChangeEntities") WHEN 'array' THEN c."ChangeEntities" END) e
)
SELECT p."Code", count(*), min(at)::date AS first, max(at)::date AS last
FROM changes JOIN "Projects" p ON p."Id" = "ProjectId"
WHERE change->>'$type' = ANY (ARRAY[
    'AddReversalSenseChange', 'AddVariantChange', 'AddVariantTypeChange', 'CreateCustomFieldDefinitionChange',
    'CreateReversalEntryChange', 'CreateVariantTypeChange', 'DeleteWithMerged:Entry', 'DeleteWithMerged:Sense',
    'EditCustomFieldDefinitionChange', 'Merge:Entry', 'Merge:Sense', 'RemoveReversalSenseChange',
    'RemoveVariantTypeChange', 'SetCustomFieldText:Entry', 'SetCustomFieldText:ExampleSentence',
    'SetCustomFieldText:Sense', 'SetOrderChange:ReversalEntry', 'SetParentChange:ReversalEntry', 'UndoMerge:Entry',
    'UndoMerge:Sense', 'delete:CustomFieldDefinition', 'delete:ReversalEntry', 'delete:Variant',
    'delete:VariantType', 'jsonPatch:ReversalEntry', 'jsonPatch:Variant', 'jsonPatch:VariantType'])
GROUP BY 1 ORDER BY 1;

-- 3. Which app versions have written something in the last 30 days, in how many projects
SELECT split_part(c."Metadata"::jsonb->>'ClientVersion', '+', 1) AS app_version, count(DISTINCT c."ProjectId") AS projects,
       count(DISTINCT c."ClientId") AS devices, max(c."HybridDateTime_DateTime")::date AS last
FROM "CrdtCommits" c WHERE c."HybridDateTime_DateTime" > now() - interval '30 days'
GROUP BY 1 ORDER BY 1 DESC;
