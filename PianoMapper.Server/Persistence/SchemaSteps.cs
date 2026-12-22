namespace PianoMapper.Server.Persistence;

internal static class SchemaSteps
{
    internal static IReadOnlyList<SchemaStep> All { get; } =
    [
        new SchemaStep(1, "scores", """
            CREATE TABLE IF NOT EXISTS scores (
                id uuid PRIMARY KEY,
                title text NOT NULL CONSTRAINT scores_title_ck CHECK (btrim(title) <> ''),
                measure_count integer NOT NULL CONSTRAINT scores_measure_count_ck CHECK (measure_count >= 0),
                score_document jsonb NOT NULL,
                document_version integer NOT NULL CONSTRAINT scores_document_version_ck CHECK (document_version > 0),
                created_at timestamptz NOT NULL DEFAULT now(),
                updated_at timestamptz NOT NULL DEFAULT now()
            );

            CREATE INDEX IF NOT EXISTS scores_updated_at_idx ON scores (updated_at DESC, id);
            """),
        new SchemaStep(2, "progress_sessions", """
            CREATE TABLE IF NOT EXISTS progress_sessions (
                session_id uuid PRIMARY KEY,
                learner_id uuid NOT NULL,
                completed_at timestamptz NOT NULL,
                document_version integer NOT NULL CONSTRAINT progress_sessions_document_version_ck CHECK (document_version > 0),
                session_document jsonb NOT NULL,
                created_at timestamptz NOT NULL DEFAULT now()
            );

            CREATE INDEX IF NOT EXISTS progress_sessions_learner_completed_idx
                ON progress_sessions (learner_id, completed_at DESC);
            """),
        new SchemaStep(3, "score_artifacts", """
            CREATE TABLE IF NOT EXISTS score_artifacts (
                score_id uuid PRIMARY KEY REFERENCES scores(id) ON DELETE CASCADE,
                content bytea NOT NULL
                    CONSTRAINT score_artifacts_content_size_ck CHECK (octet_length(content) BETWEEN 1 AND 10485760)
            );

            -- Keep the import identity after either score is deleted, so retrying an
            -- old request never silently recreates a deleted version. The status names
            -- are ScoreImageAiStatus members; only an Improved or PartiallyImproved import
            -- has a second version. Manual fixes are the changes a review could not make:
            -- a partial improvement has some, a failed one may, other outcomes none.
            CREATE TABLE IF NOT EXISTS score_imports (
                import_id uuid PRIMARY KEY,
                original_score_id uuid NOT NULL,
                improved_score_id uuid,
                request_hash bytea NOT NULL CONSTRAINT score_imports_request_hash_ck CHECK (octet_length(request_hash) = 32),
                status text NOT NULL CONSTRAINT score_imports_status_ck CHECK (status IN (
                    'Improved', 'PartiallyImproved', 'NoChanges', 'Unavailable', 'ImprovementFailed', 'ValidationFailed',
                    'TimedOut')),
                summary text NOT NULL CONSTRAINT score_imports_summary_ck CHECK (char_length(summary) <= 512),
                manual_fixes text[] NOT NULL DEFAULT '{}' CONSTRAINT score_imports_manual_fixes_ck
                    CHECK (cardinality(manual_fixes) <= 32 AND array_position(manual_fixes, NULL) IS NULL),
                created_at timestamptz NOT NULL DEFAULT now(),
                CONSTRAINT score_imports_distinct_versions_ck
                    CHECK (improved_score_id IS NULL OR original_score_id <> improved_score_id),
                CONSTRAINT score_imports_improved_version_ck
                    CHECK ((status IN ('Improved', 'PartiallyImproved')) = (improved_score_id IS NOT NULL)),
                CONSTRAINT score_imports_manual_fixes_status_ck CHECK (CASE status
                    WHEN 'PartiallyImproved' THEN cardinality(manual_fixes) > 0
                    WHEN 'ImprovementFailed' THEN true
                    ELSE cardinality(manual_fixes) = 0 END)
            );
            """),
        // Version 4 created backup_snapshots for server backups, since removed. Databases that ran it keep the
        // table and the version.
        new SchemaStep(5, "remembered_openrouter_keys", """
            CREATE TABLE remembered_openrouter_keys (
                device_hash text PRIMARY KEY CHECK (char_length(device_hash) = 64),
                protected_key text NOT NULL CHECK (char_length(protected_key) BETWEEN 1 AND 2048),
                expires_at timestamptz NOT NULL,
                absolute_expiry timestamptz NOT NULL CHECK (expires_at <= absolute_expiry)
            );
            CREATE INDEX remembered_openrouter_keys_expiry_idx ON remembered_openrouter_keys (expires_at);
            """),
    ];
}
