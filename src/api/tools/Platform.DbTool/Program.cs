using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Platform.Persistence;

// Local database tool (no psql, no Docker needed).
//   migrate                                   apply the EF Core migrations as dsr_migrator
//   verify                                    table count, catalog, Arabic search function, append-only check as dsr_app
//   bootstrap-admin --email <e>               create the first admin (password: env DSR_BOOTSTRAP_ADMIN_PASSWORD or generated once)
//   dotnet run --project src/api/tools/Platform.DbTool -- setup [dbname]   create roles + database, store connection strings
//   dotnet run --project src/api/tools/Platform.DbTool -- info             version, encoding and collation (Migrator connection)
// Admin password: env PG_ADMIN_PASSWORD (never written or printed). Role passwords: env DSR_*_PASSWORD, else the existing
// user-secret, else random; they only ever go to the API's user-secrets (outside the repo).
// The SQL steps mirror src/api/db/00-roles-and-database.sql (the psql version, kept for documentation / DBAs).

const string AdminUser = "claudelocal_admin";
const string Host = "localhost";
const int Port = 5432;

var command = args.Length > 0 ? args[0] : "help";
var dbName = args.Length > 1 ? args[1] : "dsr_dev";

try
{
    switch (command)
    {
        case "setup":
            await SetupAsync(dbName);
            return 0;
        case "info":
            await InfoAsync();
            return 0;
        case "migrate":
            // "migrate --to <MigrationId>" moves to that migration (runs Down() when it is older): rollback drills only.
            await MigrateAsync(args.Length > 2 && args[1] == "--to" ? args[2] : null);
            return 0;
        case "verify":
            return await VerifyAsync();
        case "inspect":
            return await InspectAsync();
        case "bootstrap-admin":
            return await BootstrapAdminAsync(args);
        case "set-password":
            return await SetPasswordAsync(args);
        case "smoke":
            return await SmokeAsync(args);
        case "gen-jwt-key":
            return GenerateJwtKey(args);
        case "storage-copy":
            {
                var secrets = ReadSecrets();
                return await StorageCopyCommand.RunAsync(args, key =>
                    Environment.GetEnvironmentVariable(key.Replace(":", "__")) is { Length: > 0 } v ? v : secrets.GetValueOrDefault(key), RequireConnection("Default"));
            }
        case "reset-dev":
            return await ResetDevAsync();
        default:
            Console.WriteLine("Usage: setup [dbname] | info | migrate | verify | bootstrap-admin --email <email>");
            return 2;
    }
}
catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or IOException or Amazon.Runtime.AmazonServiceException)
{
    Console.Error.WriteLine("FAILED: " + ex.Message);
    return 1;
}

static string RepoApiRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Platform.slnx")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? throw new InvalidOperationException("Platform.slnx not found above " + AppContext.BaseDirectory);
}

static string ApiProject() => Path.Combine(RepoApiRoot(), "src", "Platform.Api", "Platform.Api.csproj");

static (int ExitCode, string Output) RunDotnet(params string[] arguments)
{
    var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var a in arguments)
    {
        psi.ArgumentList.Add(a);
    }

    using var process = Process.Start(psi) ?? throw new InvalidOperationException("Cannot start dotnet");
    var output = process.StandardOutput.ReadToEnd();
    process.StandardError.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, output);
}

// Environment selection (p2 M5): env DSR_SECRETS_ID picks another user-secrets store (e.g. dsr-platform-api-staging),
// so every command reads and writes that environment's connection strings. Unset = the API project's store (dev).
static string? SecretsId() => Environment.GetEnvironmentVariable("DSR_SECRETS_ID") is { Length: > 0 } id ? id : null;

static string[] SecretsTarget(bool defaultStore = false) =>
    !defaultStore && SecretsId() is { } id ? ["--id", id] : ["--project", ApiProject()];

static Dictionary<string, string> ReadSecrets(bool defaultStore = false)
{
    var map = new Dictionary<string, string>(StringComparer.Ordinal);
    if (Environment.GetEnvironmentVariable("DSR_SECRETS_FROM_ENV") == "1")
    {
        // Container mode (infra/vps, Dockerfile.migrate): no SDK and no user-secrets store; the connection strings come
        // from ConnectionStrings__Migrator / __Default / __Retention and the JWT key from Jwt__PrivateKey.
        foreach (var key in new[] { "ConnectionStrings:Migrator", "ConnectionStrings:Default", "ConnectionStrings:Retention", "Jwt:PrivateKey" })
        {
            if (Environment.GetEnvironmentVariable(key.Replace(":", "__", StringComparison.Ordinal)) is { Length: > 0 } value)
            {
                map[key] = value;
            }
        }

        return map;
    }

    var (_, output) = RunDotnet(["user-secrets", "list", .. SecretsTarget(defaultStore)]);
    foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
    {
        var i = line.IndexOf(" = ", StringComparison.Ordinal);
        if (i > 0)
        {
            map[line[..i]] = line[(i + 3)..];
        }
    }

    return map;
}

static string PasswordFromConnectionString(string cs) =>
    new NpgsqlConnectionStringBuilder(cs).Password ?? string.Empty;

static string NewPassword()
{
    var bytes = RandomNumberGenerator.GetBytes(24);
    return Convert.ToBase64String(bytes).Replace('+', 'A').Replace('/', 'b');
}

static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

static async Task ExecAsync(NpgsqlConnection connection, string sql)
{
    await using var cmd = new NpgsqlCommand(sql, connection);
    await cmd.ExecuteNonQueryAsync();
}

static async Task<bool> ExistsAsync(NpgsqlConnection connection, string sql, string name)
{
    await using var cmd = new NpgsqlCommand(sql, connection);
    cmd.Parameters.AddWithValue("n", name);
    return await cmd.ExecuteScalarAsync() is not null;
}

static NpgsqlConnection AdminConnection(string database)
{
    var password = Environment.GetEnvironmentVariable("PG_ADMIN_PASSWORD");
    var builder = new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = database,
        Username = AdminUser,
        Pooling = false,
    };
    if (!string.IsNullOrEmpty(password))
    {
        builder.Password = password; // else Npgsql falls back to pgpass.conf
    }

    return new NpgsqlConnection(builder.ConnectionString);
}

static async Task SetupAsync(string db)
{
    var secrets = ReadSecrets();
    // The roles are cluster-wide and shared by every local database: another environment reuses the dev store's
    // passwords so that setting it up never changes (and breaks) the dev connection strings.
    var fallback = SecretsId() is null ? secrets : ReadSecrets(defaultStore: true);
    var roles = new[]
    {
        (Role: "dsr_migrator", Env: "DSR_MIGRATOR_PASSWORD", Key: "ConnectionStrings:Migrator"),
        (Role: "dsr_app", Env: "DSR_APP_PASSWORD", Key: "ConnectionStrings:Default"),
        (Role: "dsr_retention", Env: "DSR_RETENTION_PASSWORD", Key: "ConnectionStrings:Retention"),
    };
    var passwords = new Dictionary<string, string>();
    foreach (var r in roles)
    {
        var pw = Environment.GetEnvironmentVariable(r.Env);
        if (string.IsNullOrEmpty(pw) && (secrets.TryGetValue(r.Key, out var cs) || fallback.TryGetValue(r.Key, out cs)))
        {
            pw = PasswordFromConnectionString(cs);
        }

        passwords[r.Role] = string.IsNullOrEmpty(pw) ? NewPassword() : pw;
    }

    await using (var admin = AdminConnection("postgres"))
    {
        await admin.OpenAsync();

        const string roleExists = "select 1 from pg_roles where rolname = @n";
        if (!await ExistsAsync(admin, roleExists, "dsr_owner"))
        {
            await ExecAsync(admin, "CREATE ROLE dsr_owner NOLOGIN");
        }

        foreach (var r in roles)
        {
            if (!await ExistsAsync(admin, roleExists, r.Role))
            {
                var inRole = r.Role == "dsr_migrator" ? " IN ROLE dsr_owner" : string.Empty;
                await ExecAsync(admin, "CREATE ROLE " + r.Role + " LOGIN" + inRole);
            }

            await ExecAsync(admin, "ALTER ROLE " + r.Role + " PASSWORD " + Literal(passwords[r.Role]));
        }

        // Objects created by the migrator belong to dsr_owner (DBA-2). Limits: ERD part 08 (DBA-16).
        foreach (var sql in new[]
        {
            "ALTER ROLE dsr_migrator SET role = 'dsr_owner'",
            "ALTER ROLE dsr_app SET statement_timeout = '15s'",
            "ALTER ROLE dsr_app SET idle_in_transaction_session_timeout = '30s'",
            "ALTER ROLE dsr_app SET lock_timeout = '5s'",
            "ALTER ROLE dsr_migrator SET lock_timeout = '5s'",
            "ALTER ROLE dsr_retention SET statement_timeout = '5min'",
            "ALTER ROLE dsr_retention SET lock_timeout = '10s'",
            "ALTER ROLE dsr_retention SET idle_in_transaction_session_timeout = '2min'",
            "ALTER ROLE dsr_app CONNECTION LIMIT 120",
            // The admin needs SET on dsr_owner to create a database owned by it (it holds ADMIN OPTION as creator).
            "GRANT dsr_owner TO CURRENT_USER WITH SET TRUE, INHERIT FALSE",
        })
        {
            await ExecAsync(admin, sql);
        }

        if (!await ExistsAsync(admin, "select 1 from pg_database where datname = @n", db))
        {
            await ExecAsync(admin, "CREATE DATABASE \"" + db + "\" OWNER dsr_owner ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'und' TEMPLATE template0");
        }
    }

    await using (var inDb = AdminConnection(db))
    {
        await inDb.OpenAsync();
        await ExecAsync(inDb, "SET ROLE dsr_owner");
        await ExecAsync(inDb, "CREATE EXTENSION IF NOT EXISTS pg_trgm");
        await ExecAsync(inDb, "CREATE SCHEMA IF NOT EXISTS app AUTHORIZATION dsr_owner");
        await ExecAsync(inDb, "CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION dsr_owner");
        await ExecAsync(inDb, "REVOKE CREATE ON SCHEMA public FROM PUBLIC");
        await ExecAsync(inDb, "REVOKE ALL ON DATABASE \"" + db + "\" FROM PUBLIC");
        await ExecAsync(inDb, "GRANT CONNECT ON DATABASE \"" + db + "\" TO dsr_app, dsr_retention, dsr_migrator, " + AdminUser);
    }

    if (SecretsId() is null)
    {
        RunDotnet("user-secrets", "init", "--project", ApiProject());
    }

    foreach (var r in roles)
    {
        var cs = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = db,
            Username = r.Role,
            Password = passwords[r.Role],
        }.ConnectionString;
        var (code, _) = RunDotnet(["user-secrets", "set", r.Key, cs, .. SecretsTarget()]);
        if (code != 0)
        {
            throw new InvalidOperationException("user-secrets set failed for " + r.Key);
        }
    }

    Console.WriteLine("Database '" + db + "' and roles dsr_owner, dsr_migrator, dsr_app, dsr_retention are ready.");
    Console.WriteLine("Connection strings stored (values hidden) in the user-secrets store " + (SecretsId() ?? "of src/api/src/Platform.Api") + ":");
    foreach (var r in roles)
    {
        Console.WriteLine("  " + r.Key + "  (login " + r.Role + ")");
    }
}

static async Task InfoAsync()
{
    var cs = RequireConnection("Migrator"); // honours DSR_TARGET_DATABASE, like migrate

    await using var connection = new NpgsqlConnection(cs);
    await connection.OpenAsync();
    await using var cmd = new NpgsqlCommand(
        "select version(), current_user, d.datname, pg_encoding_to_char(d.encoding), d.datcollate, d.datctype, " +
        "d.datlocprovider::text, d.datlocale, (select string_agg(extname, ',') from pg_extension) " +
        "from pg_database d where d.datname = current_database()", connection);
    await using var reader = await cmd.ExecuteReaderAsync();
    await reader.ReadAsync();
    Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "version      : {0}", reader.GetString(0)));
    Console.WriteLine("login        : " + reader.GetString(1));
    Console.WriteLine("database     : " + reader.GetString(2));
    Console.WriteLine("encoding     : " + reader.GetString(3));
    Console.WriteLine("datcollate   : " + reader.GetString(4) + "  datctype: " + reader.GetString(5));
    Console.WriteLine("provider     : " + reader.GetString(6) + "  icu_locale: " + (reader.IsDBNull(7) ? "-" : reader.GetString(7)));
    Console.WriteLine("extensions   : " + reader.GetString(8));
}

static string RequireConnection(string key)
{
    var secrets = ReadSecrets();
    if (!secrets.TryGetValue("ConnectionStrings:" + key, out var cs))
    {
        throw new InvalidOperationException("ConnectionStrings:" + key + " not set; run 'setup' first.");
    }

    // DSR_TARGET_DATABASE always wins over the database inside the stored connection string (scratch drills).
    if (Environment.GetEnvironmentVariable("DSR_TARGET_DATABASE") is { Length: > 0 } target)
    {
        cs = new NpgsqlConnectionStringBuilder(cs) { Database = target }.ConnectionString;
    }

    return cs;
}

// Prints only the database name and login the connection reaches (never the connection string).
static async Task<string> ConnectedDatabaseAsync(string cs)
{
    await using var connection = new NpgsqlConnection(cs);
    await connection.OpenAsync();
    await using var cmd = new NpgsqlCommand("select current_database(), current_user", connection);
    await using var reader = await cmd.ExecuteReaderAsync();
    await reader.ReadAsync();
    var db = reader.GetString(0);
    Console.WriteLine("Connected database: " + db + " (login " + reader.GetString(1) + ")");
    return db;
}

static async Task MigrateAsync(string? target = null)
{
    var cs = RequireConnection("Migrator");
    var connected = await ConnectedDatabaseAsync(cs);
    if (Environment.GetEnvironmentVariable("DSR_TARGET_DATABASE") is { Length: > 0 } expected && connected != expected)
    {
        throw new InvalidOperationException("Connected to '" + connected + "', expected '" + expected + "'; nothing migrated.");
    }

    if (target is not null && Environment.GetEnvironmentVariable("DSR_TARGET_DATABASE") is not { Length: > 0 })
    {
        throw new InvalidOperationException("migrate --to needs DSR_TARGET_DATABASE (rollback drills on a scratch database only).");
    }

    await using var context = MigratorContextFactory.Create(cs);
    var pending = (await context.Database.GetPendingMigrationsAsync()).ToList();
    Console.WriteLine("Pending migrations: " + (pending.Count == 0 ? "none" : string.Join(", ", pending)));
    if (target is not null)
    {
        Console.WriteLine("Target migration: " + target);
        await context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(target);
    }
    else
    {
        await context.Database.MigrateAsync();
    }
    var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();
    Console.WriteLine("Applied migrations: " + string.Join(", ", applied));
}

static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql)
{
    await using var cmd = new NpgsqlCommand(sql, connection);
    return await cmd.ExecuteScalarAsync();
}

static async Task<object?> ScalarWithAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql, (string Name, object Value) parameter)
{
    await using var cmd = new NpgsqlCommand(sql, connection, tx);
    cmd.Parameters.AddWithValue(parameter.Name, parameter.Value);
    return await cmd.ExecuteScalarAsync();
}

static async Task<int> VerifyAsync()
{
    var failures = 0;
    await using (var migrator = new NpgsqlConnection(RequireConnection("Migrator")))
    {
        await migrator.OpenAsync();
        var tables = Convert.ToInt32(await ScalarAsync(migrator,
            "select count(*) from information_schema.tables where table_schema = 'app' and table_type = 'BASE TABLE' and table_name <> '__ef_migrations_history'"), CultureInfo.InvariantCulture);
        var services = Convert.ToInt32(await ScalarAsync(migrator, "select count(*) from app.catalog_services where is_active and code ~ '^[DI]-0[1-8]$'"), CultureInfo.InvariantCulture); // the 16 seeded codes; services added by admins/tests don't count
        var policies = Convert.ToInt32(await ScalarAsync(migrator, "select count(*) from app.retention_policies where confirmed"), CultureInfo.InvariantCulture);
        var trgm = (bool)(await ScalarAsync(migrator, "select show_trgm(app.normalize_search('مجلس رجال')) <> '{}'::text[]"))!;
        var notOwned = Convert.ToInt32(await ScalarAsync(migrator,
            "select count(*) from pg_class c join pg_namespace n on n.oid = c.relnamespace where n.nspname in ('app','hangfire') and pg_get_userbyid(c.relowner) <> 'dsr_owner'"), CultureInfo.InvariantCulture);
        Console.WriteLine("tables (app, without history) : " + tables);
        Console.WriteLine("active seeded catalog services: " + services);
        Console.WriteLine("confirmed retention policies  : " + policies);
        Console.WriteLine("show_trgm(normalize_search('مجلس رجال')) <> '{}' : " + trgm);
        Console.WriteLine("objects not owned by dsr_owner: " + notOwned);
        failures += tables == 55 ? 0 : 1;   // + platform_settings (p11 M1); 49 from InitialSchema + idempotency_keys (B2 M1) + freelancer_rating_summary (B4 M2) + service_status_counts, client_wait_services, freelancer_workload (B4 M3)
        failures += services == 16 ? 0 : 1;
        failures += trgm ? 0 : 1;
        failures += notOwned == 0 ? 0 : 1;

        // P5M2-8: the append-only triggers must exist and be enabled ('O'); works on an empty database too.
        var triggers = Convert.ToInt32(await ScalarAsync(migrator,
            "select count(*) from pg_trigger where tgname in ('trg_service_status_history_append_only','trg_assignment_history_append_only') and tgenabled = 'O'"), CultureInfo.InvariantCulture);
        Console.WriteLine("append-only triggers enabled  : " + triggers + " of 2");
        failures += triggers == 2 ? 0 : 1;
    }

    await using (var app = new NpgsqlConnection(RequireConnection("Default")))
    {
        await app.OpenAsync();
        await using var tx = await app.BeginTransactionAsync();
        string outcome;
        try
        {
            await using var cmd = new NpgsqlCommand("update app.service_status_history set reason = 'tamper'", app, tx);
            var rows = await cmd.ExecuteNonQueryAsync();
            outcome = "NOT REJECTED (" + rows + " rows)";
            failures++;
        }
        catch (PostgresException ex) when (ex.SqlState is "42501" or "P0001" or "55000")
        {
            // 42501 = REVOKE (permission denied), P0001/55000 = append-only trigger: both mean the table is protected
            outcome = "rejected, SQLSTATE " + ex.SqlState + ": " + ex.MessageText;
        }
        catch (PostgresException ex)
        {
            outcome = "unexpected SQLSTATE " + ex.SqlState + ": " + ex.MessageText;
            failures++;
        }

        Console.WriteLine("UPDATE service_status_history as dsr_app: " + outcome);
    }

    Console.WriteLine(failures == 0 ? "VERIFY OK" : "VERIFY FAILED (" + failures + " checks)");
    return failures == 0 ? 0 : 1;
}

// inspect: read-only catalog queries for the DBA review, in a READ ONLY transaction on the Migrator connection.
static async Task<int> InspectAsync()
{
    const string appOid = "(select oid from pg_roles where rolname='dsr_app')";
    const string retOid = "(select oid from pg_roles where rolname='dsr_retention')";
    const string fkPrefix = "(select array_agg(x order by x) from unnest((string_to_array(i.indkey::text,' ')::int2[])[1:array_length(c.conkey,1)]) x)=(select array_agg(x order by x) from unnest(c.conkey) x)";
    var queries = new (string Label, string Sql)[]
    {
        ("Q1 owners: database, schemas", "select 'database' k, datname n, pg_get_userbyid(datdba) o from pg_database where datname = current_database() union all select 'schema', nspname, pg_get_userbyid(nspowner) from pg_namespace where nspname in ('app','hangfire','public')"),
        ("Q2 objects not owned by dsr_owner", "select 'rel' k, c.relname n, pg_get_userbyid(c.relowner) o from pg_class c join pg_namespace s on s.oid=c.relnamespace where s.nspname in ('app','hangfire') and c.relkind in ('r','p','v','m','S','f') and pg_get_userbyid(c.relowner)<>'dsr_owner' union all select 'func', p.proname, pg_get_userbyid(p.proowner) from pg_proc p join pg_namespace s on s.oid=p.pronamespace where s.nspname in ('app','hangfire') and pg_get_userbyid(p.proowner)<>'dsr_owner'"),
        ("Q3 roles", "select rolname, rolcanlogin, rolsuper, rolcreatedb, rolcreaterole, rolbypassrls, rolconnlimit, rolconfig::text from pg_roles where rolname like 'dsr\\_%' order by 1"),
        ("Q4 role memberships", "select pg_get_userbyid(roleid) role, pg_get_userbyid(member) member, admin_option, inherit_option, set_option from pg_auth_members where pg_get_userbyid(roleid) like 'dsr\\_%' or pg_get_userbyid(member) like 'dsr\\_%' order by 1,2"),
        ("Q5 history/guarded tables: privileges of dsr_app, dsr_retention, PUBLIC", "select c.relname, " +
            "(select string_agg(distinct (a).privilege_type, ',') from (select aclexplode(c.relacl) a) x where (a).grantee=" + appOid + ") dsr_app, " +
            "(select string_agg(distinct (a).privilege_type, ',') from (select aclexplode(c.relacl) a) x where (a).grantee=" + retOid + ") dsr_retention, " +
            "(select string_agg(distinct (a).privilege_type, ',') from (select aclexplode(c.relacl) a) x where (a).grantee=0) public_ " +
            "from pg_class c where c.relnamespace='app'::regnamespace and c.relname in ('service_status_history','assignment_history','audit_log','security_events','retention_policies','chat_messages','ratings') order by 1"),
        ("Q6 app tables where dsr_app privileges differ from DELETE,INSERT,SELECT,UPDATE", "select c.relname, string_agg(distinct (a).privilege_type, ',') privs from pg_class c, lateral aclexplode(c.relacl) a where c.relnamespace='app'::regnamespace and c.relkind='r' and (a).grantee=" + appOid + " group by 1 having string_agg(distinct (a).privilege_type, ',') <> 'DELETE,INSERT,SELECT,UPDATE' order by 1"),
        ("Q6b app tables where dsr_app has no privilege at all", "select c.relname from pg_class c where c.relnamespace='app'::regnamespace and c.relkind='r' and not has_table_privilege('dsr_app', c.oid, 'SELECT')"),
        ("Q7 other grantees on app tables/sequences/schemas/functions", "select 'table' k, c.relname n, (a).grantee::regrole::text g, (a).privilege_type p from pg_class c, lateral aclexplode(c.relacl) a where c.relnamespace='app'::regnamespace and c.relkind in ('r','S') and (a).grantee not in (select oid from pg_roles where rolname in ('dsr_app','dsr_retention','dsr_owner')) union all select 'schema', nspname, (a).grantee::regrole::text, (a).privilege_type from pg_namespace n, lateral aclexplode(n.nspacl) a where nspname in ('app','public','hangfire') union all select 'function', p.proname, (a).grantee::regrole::text, (a).privilege_type from pg_proc p, lateral aclexplode(p.proacl) a where p.pronamespace='app'::regnamespace and (a).grantee not in (select oid from pg_roles where rolname in ('dsr_app','dsr_retention','dsr_owner')) order by 1,2"),
        ("Q8 dsr_retention: non-SELECT table grants and column grants", "select 'table' k, c.relname n, string_agg(distinct (a).privilege_type, ',') p from pg_class c, lateral aclexplode(c.relacl) a where c.relnamespace='app'::regnamespace and c.relkind='r' and (a).grantee=" + retOid + " and (a).privilege_type<>'SELECT' group by c.relname union all select 'column', c.relname||'.'||att.attname, (a).privilege_type from pg_attribute att join pg_class c on c.oid=att.attrelid, lateral aclexplode(att.attacl) a where c.relnamespace='app'::regnamespace and (a).grantee=" + retOid + " order by 1,2"),
        ("Q9 tables where dsr_retention lacks SELECT (expect none)", "select c.relname from pg_class c where c.relnamespace='app'::regnamespace and c.relkind='r' and not has_table_privilege('dsr_retention', c.oid, 'SELECT')"),
        ("Q10 default privileges", "select pg_get_userbyid(defaclrole) owner, defaclnamespace::regnamespace::text sch, defaclobjtype::text, defaclacl::text from pg_default_acl order by 1,2,3"),
        ("Q11 triggers: table, name, enabled, tgtype, function, deferrable, initially deferred", "select c.relname, t.tgname, t.tgenabled::text, t.tgtype::int, p.proname, t.tgdeferrable, t.tginitdeferred from pg_trigger t join pg_class c on c.oid=t.tgrelid join pg_proc p on p.oid=t.tgfoid where c.relnamespace='app'::regnamespace and not t.tgisinternal order by 1,2"),
        ("Q12 functions: name, volatility, security definer, config", "select proname, provolatile::text, prosecdef, proconfig::text from pg_proc where pronamespace='app'::regnamespace order by 1"),
        ("Q13 normalize_search definition", "select pg_get_functiondef('app.normalize_search(text)'::regprocedure)"),
        ("Q14 normalize_search samples", "select app.normalize_search(U&'\\0625\\0633\\0644\\0627\\0645\\0640\\064A') a, app.normalize_search(U&'\\0645\\062F\\0631\\0633\\0629') b, app.normalize_search(U&'\\0645\\064F\\062D\\064E\\0645\\0651\\062F') c, app.normalize_search(U&'\\0662\\0660 Abc  X') d, app.normalize_search(null) e"),
        ("Q15 trigram / normalize_search indexes", "select tablename, indexname, indexdef from pg_indexes where schemaname='app' and (indexdef ilike '%gin_trgm_ops%' or indexdef ilike '%normalize_search%') order by 1,2"),
        ("Q16 generated columns", "select c.relname, a.attname, pg_get_expr(d.adbin, d.adrelid) expr from pg_attribute a join pg_class c on c.oid=a.attrelid join pg_attrdef d on d.adrelid=a.attrelid and d.adnum=a.attnum where c.relnamespace='app'::regnamespace and a.attgenerated<>'' order by 1,2"),
        ("Q17 FKs not covered by a full index starting with the FK columns (DBA-3)", "select c.conrelid::regclass::text tbl, c.conname, (select string_agg(attname, ',') from pg_attribute where attrelid=c.conrelid and attnum=any(c.conkey)) cols, (select string_agg(ci.relname, ';') from pg_index i join pg_class ci on ci.oid=i.indexrelid where i.indrelid=c.conrelid and i.indpred is not null and " + fkPrefix + ") covered_by_partial from pg_constraint c where c.contype='f' and c.connamespace='app'::regnamespace and not exists (select 1 from pg_index i where i.indrelid=c.conrelid and i.indisvalid and i.indpred is null and " + fkPrefix + ") order by 1,2"),
        ("Q18 FK count, composite FK count", "select count(*) fks, count(*) filter (where array_length(conkey,1)>1) composite from pg_constraint where contype='f' and connamespace='app'::regnamespace"),
        ("Q19 composite FKs (DBA-6)", "select conrelid::regclass::text tbl, conname, pg_get_constraintdef(oid) def from pg_constraint where contype='f' and connamespace='app'::regnamespace and array_length(conkey,1)>1 order by 1,2"),
        ("Q20 ER-4 index; outbox and dispatch indexes", "select indexname, indexdef from pg_indexes where schemaname='app' and (indexname like 'uq_project_services__project_catalog%' or tablename in ('outbox_messages','notification_dispatches')) order by 1"),
        ("Q21 outbox / dispatch columns", "select table_name, column_name, data_type, is_nullable, column_default from information_schema.columns where table_schema='app' and table_name in ('outbox_messages','notification_dispatches') order by table_name, ordinal_position"),
        ("Q22 database locale", "select datname, pg_encoding_to_char(encoding) enc, datlocprovider::text prov, datcollate, datctype, datlocale, daticurules from pg_database where datname=current_database()"),
        ("Q23 columns with explicit collation in app", "select table_name, column_name, collation_name from information_schema.columns where table_schema='app' and collation_name is not null and collation_name <> 'default' order by 1,2"),
        ("Q24 no PK / timestamp without tz / float columns", "select 'no_pk' k, c.relname n from pg_class c where c.relnamespace='app'::regnamespace and c.relkind='r' and not exists (select 1 from pg_constraint k where k.conrelid=c.oid and k.contype='p') union all select 'ts_without_tz', table_name||'.'||column_name from information_schema.columns where table_schema='app' and data_type='timestamp without time zone' union all select 'float', table_name||'.'||column_name from information_schema.columns where table_schema='app' and data_type in ('real','double precision')"),
        ("Q25 invalid indexes / unvalidated constraints", "select 'index' k, indexrelid::regclass::text n from pg_index where not indisvalid and indrelid in (select oid from pg_class where relnamespace='app'::regnamespace) union all select 'constraint', conrelid::regclass::text||'.'||conname from pg_constraint where not convalidated and connamespace='app'::regnamespace"),
        ("Q26 duplicate indexes (same table, columns, predicate)", "select indrelid::regclass::text tbl, string_agg(indexrelid::regclass::text, ', ') idx from pg_index where indrelid in (select oid from pg_class where relnamespace='app'::regnamespace) group by indrelid, indkey::text, indpred::text, indexprs::text having count(*)>1"),
        ("Q27 dsr_app sequence privileges", "select c.relname, string_agg(distinct (a).privilege_type, ',') from pg_class c, lateral aclexplode(c.relacl) a where c.relnamespace='app'::regnamespace and c.relkind='S' and (a).grantee=" + appOid + " group by 1 order by 1"),
        ("Q28 migrations and extensions", "select 'migration' k, migration_id n from app.__ef_migrations_history union all select 'extension', extname||' '||extversion from pg_extension"),
        ("Q29 counts and retention policies", "select (select count(*) from information_schema.tables where table_schema='app' and table_type='BASE TABLE') tables, (select count(*) from app.retention_policies) policies, (select string_agg(policy_key||'='||retain_for::text, '; ' order by policy_key) from app.retention_policies) pol"),
        ("Q30 hangfire / public tables", "select table_schema, count(*) from information_schema.tables where table_schema in ('hangfire','public') group by 1"),
    };

    await using var connection = new NpgsqlConnection(RequireConnection("Migrator"));
    await connection.OpenAsync();
    await using var tx = await connection.BeginTransactionAsync();
    await ExecAsync(connection, "SET TRANSACTION READ ONLY");
    foreach (var (label, sql) in queries)
    {
        Console.WriteLine();
        Console.WriteLine("== " + label);
        try
        {
            await using var cmd = new NpgsqlCommand(sql, connection, tx);
            await using var reader = await cmd.ExecuteReaderAsync();
            var rows = 0;
            while (await reader.ReadAsync())
            {
                var cells = new string[reader.FieldCount];
                for (var i = 0; i < cells.Length; i++)
                {
                    cells[i] = reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? string.Empty;
                }

                Console.WriteLine(string.Join(" | ", cells));
                rows++;
            }

            Console.WriteLine("(" + rows + " rows)");
        }
        catch (PostgresException ex)
        {
            Console.WriteLine("ERROR " + ex.SqlState + ": " + ex.MessageText);
            return 1;
        }
    }

    return 0;
}

static async Task<int> BootstrapAdminAsync(string[] arguments)
{
    var i = Array.IndexOf(arguments, "--email");
    if (i < 0 || i + 1 >= arguments.Length || !arguments[i + 1].Contains('@', StringComparison.Ordinal))
    {
        Console.Error.WriteLine("Usage: bootstrap-admin --email <email>");
        return 2;
    }

    var email = arguments[i + 1].Trim();
    var normalizedEmail = email.ToUpperInvariant();
    var password = Environment.GetEnvironmentVariable("DSR_BOOTSTRAP_ADMIN_PASSWORD");
    var generated = string.IsNullOrEmpty(password);
    if (generated)
    {
        password = NewPassword() + "aA1!";
    }

    await using var connection = new NpgsqlConnection(RequireConnection("Migrator"));
    await connection.OpenAsync();
    await using var tx = await connection.BeginTransactionAsync();

    Guid userId;
    var existing = await ScalarWithAsync(connection, tx, "select id from app.users where normalized_email = @e", ("e", normalizedEmail));
    var created = existing is null;
    if (created)
    {
        userId = Guid.CreateVersion7();
        var hash = new PasswordHasher<BootstrapUser>().HashPassword(new BootstrapUser(), password!);
        await using var insert = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, password_hash, security_stamp, concurrency_stamp, preferred_language) " +
            "values (@id, @un, @nun, 'Platform Admin', @e, @ne, true, @ph, @ss, @cs, 'EN')", connection, tx);
        insert.Parameters.AddWithValue("id", userId);
        insert.Parameters.AddWithValue("un", userId.ToString());
        insert.Parameters.AddWithValue("nun", userId.ToString().ToUpperInvariant());
        insert.Parameters.AddWithValue("e", email);
        insert.Parameters.AddWithValue("ne", normalizedEmail);
        insert.Parameters.AddWithValue("ph", hash);
        insert.Parameters.AddWithValue("ss", Guid.NewGuid().ToString("N"));
        insert.Parameters.AddWithValue("cs", Guid.NewGuid().ToString());
        await insert.ExecuteNonQueryAsync();
    }
    else
    {
        userId = (Guid)existing!;
    }

    var hasGrant = await ScalarWithAsync(connection, tx,
        "select 1 from app.role_grants where user_id = @u and role = 'ADMIN' and revoked_at is null", ("u", userId)) is not null;
    if (!hasGrant)
    {
        await using var grant = new NpgsqlCommand("insert into app.role_grants (id, user_id, role) values (@id, @u, 'ADMIN')", connection, tx);
        grant.Parameters.AddWithValue("id", Guid.CreateVersion7());
        grant.Parameters.AddWithValue("u", userId);
        await grant.ExecuteNonQueryAsync();
        await using var audit = new NpgsqlCommand(
            "insert into app.audit_log (id, actor_type, action, entity_type, entity_id, new_values) values (@id, 'SYSTEM', 'ADMIN_CREATED', 'USER', @u, '{\"source\":\"bootstrap-admin\"}'::jsonb)", connection, tx);
        audit.Parameters.AddWithValue("id", Guid.CreateVersion7());
        audit.Parameters.AddWithValue("u", userId);
        await audit.ExecuteNonQueryAsync();
    }

    await tx.CommitAsync();
    Console.WriteLine(created ? "Admin user created: " + email + " (id " + userId + ")" : "Admin user already exists: " + email + " (password unchanged)");
    Console.WriteLine(hasGrant ? "ADMIN role grant: already active" : "ADMIN role grant: added");
    if (created && generated)
    {
        Console.WriteLine("Generated password (shown once, store it now): " + password);
    }

    return 0;
}

static async Task<int> SetPasswordAsync(string[] arguments)
{
    var i = Array.IndexOf(arguments, "--email");
    var password = Environment.GetEnvironmentVariable("DSR_NEW_PASSWORD");
    var generate = string.IsNullOrEmpty(password) && arguments.Contains("--generate");
    if (generate)
    {
        password = NewPassword() + "aA1!";
    }

    if (i < 0 || i + 1 >= arguments.Length || string.IsNullOrEmpty(password))
    {
        Console.Error.WriteLine("Usage: set-password --email <email> [--generate]   (new password in env DSR_NEW_PASSWORD, or --generate prints a random one once)");
        return 2;
    }

    var normalizedEmail = arguments[i + 1].Trim().ToUpperInvariant();
    await using var connection = new NpgsqlConnection(RequireConnection("Migrator"));
    await connection.OpenAsync();
    await using var cmd = new NpgsqlCommand(
        "update app.users set password_hash = @h, security_stamp = @s, access_failed_count = 0, lockout_end = null where normalized_email = @e", connection);
    cmd.Parameters.AddWithValue("h", new PasswordHasher<BootstrapUser>().HashPassword(new BootstrapUser(), password));
    cmd.Parameters.AddWithValue("s", Guid.NewGuid().ToString("N"));
    cmd.Parameters.AddWithValue("e", normalizedEmail);
    var rows = await cmd.ExecuteNonQueryAsync();
    Console.WriteLine(rows == 1 ? "Password updated." : "No user with that email.");
    if (rows == 1 && generate)
    {
        Console.WriteLine("Generated password (shown once): " + password);
    }

    return rows == 1 ? 0 : 1;
}

// Refuses unless the connection points at localhost and a database whose name ends with _dev or _test (review M2-6).
static void EnsureLocalDevDatabase(string connectionString, bool devOnly = false)
{
    var b = new NpgsqlConnectionStringBuilder(connectionString);
    var host = b.Host ?? string.Empty;
    var database = b.Database ?? string.Empty;
    var localhost = host is "localhost" or "127.0.0.1" or "::1";
    // *_staging = the local staging database on this server (p2 M5); a cloud staging host is never localhost.
    var nameOk = devOnly ? database == "dsr_dev" : database.EndsWith("_dev", StringComparison.Ordinal) || database.EndsWith("_test", StringComparison.Ordinal) || database.EndsWith("_staging", StringComparison.Ordinal);
    if (!localhost || !nameOk)
    {
        throw new InvalidOperationException("Refused: this command only runs on localhost against " + (devOnly ? "dsr_dev" : "a *_dev, *_test or *_staging database") + " (got " + host + "/" + database + ").");
    }
}

// reset-dev: drops and recreates the app and hangfire schemas of dsr_dev as the owner (no superuser needed).
static async Task<int> ResetDevAsync()
{
    var cs = RequireConnection("Migrator");
    EnsureLocalDevDatabase(cs, devOnly: true);
    await using var connection = new NpgsqlConnection(cs);
    await connection.OpenAsync();
    foreach (var sql in new[]
    {
        "DROP SCHEMA IF EXISTS app CASCADE",
        "DROP SCHEMA IF EXISTS hangfire CASCADE",
        "CREATE SCHEMA app AUTHORIZATION dsr_owner",
        "CREATE SCHEMA hangfire AUTHORIZATION dsr_owner",
    })
    {
        await ExecAsync(connection, sql);
    }

    Console.WriteLine("dsr_dev reset: schemas app and hangfire dropped and recreated (empty).");
    return 0;
}

// smoke --url http://localhost:5080 [--admin-email admin@dsr.local]   (admin password in env DSR_SMOKE_ADMIN_PASSWORD)
static async Task<int> SmokeAsync(string[] arguments)
{
    string Arg(string name, string fallback)
    {
        var at = Array.IndexOf(arguments, name);
        return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : fallback;
    }

    static string Short(string body) => System.Text.RegularExpressions.Regex.Replace(
        body, "\"(accessToken|refreshToken)\":\"([^\"]{8})[^\"]*\"", "\"$1\":\"$2...\"");

    EnsureLocalDevDatabase(RequireConnection("Migrator"));
    using var http = new HttpClient { BaseAddress = new Uri(Arg("--url", "http://localhost:5080")) };
    var email = "smoke-" + Guid.NewGuid().ToString("N")[..8] + "@dsr.local";
    const string password = "Smoke-Passw0rd1";
    string? clientToken = null;

    async Task<string> CallAsync(string label, HttpMethod method, string path, object? body = null, string? token = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = System.Net.Http.Json.JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Console.WriteLine($"{label}: {(int)response.StatusCode}  {Short(text)}");
        return text;
    }

    await CallAsync("register client       ", HttpMethod.Post, "/api/v1/auth/register/email", new
    {
        fullName = "Smoke Client",
        email,
        password,
        preferredLanguage = "EN",
        acceptTerms = true,
        acceptPrivacy = true,
        termsVersion = "2026-12",
        privacyVersion = "2026-12",
    });
    var login = await CallAsync("client sign-in       ", HttpMethod.Post, "/api/v1/auth/login/email", new { email, password });
    clientToken = System.Text.Json.JsonDocument.Parse(login).RootElement.GetProperty("accessToken").GetString();
    await CallAsync("client wrong password", HttpMethod.Post, "/api/v1/auth/login/email", new { email, password = "nope-Passw0rd" });
    await CallAsync("client GET /me        ", HttpMethod.Get, "/api/v1/me", token: clientToken);
    await CallAsync("client admin/clients  ", HttpMethod.Get, "/api/v1/admin/clients", token: clientToken);

    var adminPassword = Arg("--admin-password", Environment.GetEnvironmentVariable("DSR_SMOKE_ADMIN_PASSWORD") ?? string.Empty);
    if (!string.IsNullOrEmpty(adminPassword))
    {
        var adminLogin = await CallAsync("admin sign-in        ", HttpMethod.Post, "/api/v1/auth/login/email", new { email = Arg("--admin-email", "admin@dsr.local"), password = adminPassword });
        var adminToken = System.Text.Json.JsonDocument.Parse(adminLogin).RootElement.GetProperty("accessToken").GetString();
        await CallAsync("admin admin/clients   ", HttpMethod.Get, "/api/v1/admin/clients?pageSize=2", token: adminToken);
    }

    // clean-up: remove the smoke user (its security events need the append-only trigger disabled; dev only)
    await using var connection = new NpgsqlConnection(RequireConnection("Migrator"));
    await connection.OpenAsync();
    await using var tx = await connection.BeginTransactionAsync();
    await using var cleanup = new NpgsqlCommand(
        "create temp table smoke_u on commit drop as select id from app.users where normalized_email = @e; " +
        "alter table app.security_events disable trigger trg_security_events_append_only; " +
        "delete from app.security_events where user_id in (select id from smoke_u); " +
        "alter table app.security_events enable trigger trg_security_events_append_only; " +
        "delete from app.refresh_tokens where user_id in (select id from smoke_u); " +
        "delete from app.consents where user_id in (select id from smoke_u); " +
        "delete from app.role_grants where user_id in (select id from smoke_u); " +
        "delete from app.users where id in (select id from smoke_u)", connection, tx);
    cleanup.Parameters.AddWithValue("e", email.ToUpperInvariant());
    await cleanup.ExecuteNonQueryAsync();
    await tx.CommitAsync();
    Console.WriteLine("smoke user removed");
    return 0;
}

static int GenerateJwtKey(string[] arguments)
{
    var secrets = ReadSecrets();
    if (secrets.ContainsKey("Jwt:PrivateKey") && !arguments.Contains("--force"))
    {
        Console.WriteLine("Jwt:PrivateKey already exists in the user-secrets (use --force to replace it).");
        return 0;
    }

    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var value = Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    var (code, _) = RunDotnet(["user-secrets", "set", "Jwt:PrivateKey", value, .. SecretsTarget()]);
    Console.WriteLine(code == 0 ? "Jwt:PrivateKey (ES256) stored in the API user-secrets (value hidden)." : "FAILED to store the key.");
    return code;
}

internal sealed class BootstrapUser;
