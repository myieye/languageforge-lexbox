-- 1. Changes that release 1 doesn't know, or that a newer build wrote. Read only. Empty result = fine.
SET default_transaction_read_only = on;
WITH known(type) AS (SELECT unnest(ARRAY[
    'AddComplexFormTypeChange', 'AddEntryComponentChange', 'AddPublicationChange', 'AddSemanticDomainChange',
    'AddTranslationChange', 'CreateCommentThreadChange', 'CreateComplexFormType', 'CreateCustomViewChange',
    'CreateEntryChange', 'CreateExampleSentenceChange', 'CreateMorphTypeChange', 'CreatePartOfSpeechChange',
    'CreatePluginChange', 'CreatePublicationChange', 'CreateSemanticDomainChange', 'CreateSenseChange',
    'CreateSensePictureChange', 'CreateUserCommentChange', 'CreateWritingSystemChange', 'EditCustomViewChange',
    'EditPluginChange', 'EditUserCommentChange', 'MoveExampleSentenceToSenseChange', 'MoveSenseToEntryChange',
    'RemoveComplexFormTypeChange', 'RemovePublicationChange', 'RemoveSemanticDomainChange',
    'RemoveSensePictureChange', 'RemoveTranslationChange', 'ReorderSensePictureChange', 'ReplacePublicationChange',
    'ReplaceSemanticDomainChange', 'SetCommentThreadStatusChange', 'SetFirstTranslationIdChange',
    'SetMainPublicationChange', 'SetOrderChange:ComplexFormComponent', 'SetOrderChange:ExampleSentence',
    'SetOrderChange:Sense', 'SetOrderChange:WritingSystem', 'SetPartOfSpeechChange', 'UpdateSensePictureChange',
    'UpdateTranslationChange', 'create:pendingUpload', 'create:remote-resource', 'delete:CommentThread',
    'delete:ComplexFormComponent', 'delete:ComplexFormType', 'delete:CustomView', 'delete:Entry',
    'delete:ExampleSentence', 'delete:PartOfSpeech', 'delete:Plugin', 'delete:Publication', 'delete:RemoteResource',
    'delete:SemanticDomain', 'delete:Sense', 'delete:UserComment', 'delete:WritingSystem',
    'jsonPatch:ComplexFormType', 'jsonPatch:Entry', 'jsonPatch:ExampleSentence', 'jsonPatch:MorphType',
    'jsonPatch:PartOfSpeech', 'jsonPatch:Publication', 'jsonPatch:SemanticDomain', 'jsonPatch:Sense',
    'jsonPatch:WritingSystem', 'set:remote-resource-metadata', 'uploaded:RemoteResource'])),
changes AS (
  SELECT c."ProjectId", c."HybridDateTime_DateTime" AS at,
         coalesce((e->>'AuthoredModelVersion')::int, 0) AS version,
         -- old rows have the change as a string with JSON in it
         CASE jsonb_typeof(e->'Change') WHEN 'string' THEN (e->>'Change')::jsonb ELSE e->'Change' END AS change
  FROM "CrdtCommits" c CROSS JOIN LATERAL jsonb_array_elements(CASE jsonb_typeof(c."ChangeEntities") WHEN 'array' THEN c."ChangeEntities" END) e
)
SELECT change->>'$type' AS type, version, p."Code", count(*), min(at)::date AS first, max(at)::date AS last
FROM changes JOIN "Projects" p ON p."Id" = "ProjectId"
WHERE version > 3 OR change->>'$type' IS NULL OR change->>'$type' NOT IN (SELECT type FROM known)
GROUP BY 1, 2, 3 ORDER BY 4 DESC;

-- 2. Projects with a writing system whose code ends in a digit (es-419, qaa-x-minority2, seh-x-audio2)
SELECT p."Code", string_agg(DISTINCT coalesce(ch->>'WsId', ch->>'wsId'), ', ') AS writing_systems
FROM "CrdtCommits" c
CROSS JOIN LATERAL jsonb_array_elements(CASE jsonb_typeof(c."ChangeEntities") WHEN 'array' THEN c."ChangeEntities" END) e
CROSS JOIN LATERAL (SELECT CASE jsonb_typeof(e->'Change') WHEN 'string' THEN (e->>'Change')::jsonb ELSE e->'Change' END AS ch) x
JOIN "Projects" p ON p."Id" = c."ProjectId"
WHERE ch->>'$type' = 'CreateWritingSystemChange' AND coalesce(ch->>'WsId', ch->>'wsId') ~ '[0-9]$'
GROUP BY 1 ORDER BY 1;

-- 3. Which app versions have written something in the last 30 days, in how many projects
SELECT split_part(c."Metadata"::jsonb->>'ClientVersion', '+', 1) AS app_version, count(DISTINCT c."ProjectId") AS projects,
       count(DISTINCT c."ClientId") AS devices, max(c."HybridDateTime_DateTime")::date AS last
FROM "CrdtCommits" c WHERE c."HybridDateTime_DateTime" > now() - interval '30 days'
GROUP BY 1 ORDER BY 1 DESC;
