// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Migrations;

/// <summary>Raw SQL of the Initial migration that EF Core cannot express.</summary>
internal static class AuditLogSql
{
    /// <summary>
    /// Month-partitioned audit table with a default partition, plus the function that creates the monthly partitions
    /// (current month and the next 12). The function is SECURITY DEFINER so that the restricted application role can call it.
    /// </summary>
    public const string CreateAuditLog = """
        CREATE SEQUENCE IF NOT EXISTS platform.audit_log_seq AS bigint;

        CREATE TABLE platform.audit_log (
            id            uuid         NOT NULL,
            created_at    timestamptz  NOT NULL,
            seq           bigint       NOT NULL DEFAULT nextval('platform.audit_log_seq'),
            actor_id      uuid         NULL,
            authorized_by uuid         NULL,
            terminal_id   uuid         NULL,
            branch_id     uuid         NULL,
            ip            text         NULL,
            user_agent    text         NULL,
            action        varchar(200) NOT NULL,
            entity_type   varchar(100) NULL,
            entity_id     varchar(200) NULL,
            before        json         NULL,
            after         json         NULL,
            request_id    text         NULL,
            prev_hash     varchar(64)  NOT NULL,
            hash          varchar(64)  NOT NULL,
            CONSTRAINT pk_audit_log PRIMARY KEY (id, created_at)
        ) PARTITION BY RANGE (created_at);

        ALTER SEQUENCE platform.audit_log_seq OWNED BY platform.audit_log.seq;

        CREATE TABLE platform.audit_log_default PARTITION OF platform.audit_log DEFAULT;

        CREATE OR REPLACE FUNCTION platform.ensure_audit_partitions(months_ahead integer DEFAULT 12)
        RETURNS integer
        LANGUAGE plpgsql
        SECURITY DEFINER
        SET search_path = pg_catalog, platform
        AS $fn$
        DECLARE
            first_month date := date_trunc('month', now() AT TIME ZONE 'UTC')::date;
            month_start date;
            partition_name text;
            created integer := 0;
        BEGIN
            FOR i IN 0..months_ahead LOOP
                month_start := (first_month + make_interval(months => i))::date;
                partition_name := format('audit_log_%s', to_char(month_start, 'YYYY_MM'));
                IF to_regclass(format('platform.%I', partition_name)) IS NULL THEN
                    EXECUTE format(
                        'CREATE TABLE platform.%I PARTITION OF platform.audit_log FOR VALUES FROM (%L) TO (%L)',
                        partition_name,
                        (month_start::timestamp AT TIME ZONE 'UTC'),
                        ((month_start + interval '1 month')::timestamp AT TIME ZONE 'UTC'));
                    created := created + 1;
                END IF;
            END LOOP;
            RETURN created;
        END
        $fn$;

        SELECT platform.ensure_audit_partitions(12);
        """;

    /// <summary>
    /// Creates the restricted application role (idempotent) and grants it exactly what the app needs. On audit_log it only
    /// gets INSERT and SELECT: no UPDATE, DELETE or TRUNCATE (spec SEG-01 RN-3). The role has no login until an operator sets a
    /// password (see README, "Hardened database role").
    /// </summary>
    public const string CreateAppRoleAndGrants = """
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'openpos_app') THEN
                CREATE ROLE openpos_app NOLOGIN;
            END IF;
        END
        $$;

        GRANT USAGE ON SCHEMA platform TO openpos_app;
        GRANT SELECT ON platform.__ef_migrations_history TO openpos_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON platform.outbox, platform.inbox, platform.idempotency_keys, platform.system_state TO openpos_app;
        GRANT SELECT, INSERT ON platform.audit_log TO openpos_app;
        REVOKE UPDATE, DELETE, TRUNCATE ON platform.audit_log FROM openpos_app;
        GRANT USAGE, SELECT ON SEQUENCE platform.audit_log_seq TO openpos_app;
        REVOKE ALL ON FUNCTION platform.ensure_audit_partitions(integer) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION platform.ensure_audit_partitions(integer) TO openpos_app;
        """;

    /// <summary>
    /// Lets the application role read (never write) the monthly partitions: SELECT on the existing ones and default privileges so the
    /// ones created later by <c>ensure_audit_partitions</c> (same owner) inherit it. Needed because the archiver reads a partition by name.
    /// </summary>
    public const string GrantPartitionReads = """
        DO $$
        DECLARE
            partition_table regclass;
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'openpos_app') THEN
                FOR partition_table IN
                    SELECT i.inhrelid::regclass FROM pg_inherits i WHERE i.inhparent = 'platform.audit_log'::regclass
                LOOP
                    EXECUTE format('GRANT SELECT ON %s TO openpos_app', partition_table);
                END LOOP;

                ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT SELECT ON TABLES TO openpos_app;
            END IF;
        END
        $$;
        """;
}
