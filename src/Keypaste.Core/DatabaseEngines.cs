namespace Keypaste.Core;

/// <summary>A database engine a Database item can name, with how its connection URL is written.</summary>
/// <param name="Name">The name the item's <c>Engine</c> field holds, such as <c>PostgreSQL</c>.</param>
/// <param name="Scheme">The scheme its URL starts with.</param>
/// <param name="DefaultPort">The port it listens on unless told otherwise, or empty where it has none, as for an SRV record.</param>
/// <param name="SslOption">The URL option its SSL mode is set by, or null where its URL takes none.</param>
/// <param name="DatabaseInQuery">Whether its URL names the database as an option rather than as the path.</param>
public sealed record DatabaseEngine(string Name, string Scheme, string DefaultPort, string? SslOption, bool DatabaseInQuery = false)
{
    /// <summary>The name, as a menu shows it.</summary>
    /// <returns><see cref="Name"/>.</returns>
    public override string ToString() => Name;
}

/// <summary>
/// The engines a Database item can name, and the <c>DATABASE_URL</c> it starts with: a value of KeePass placeholders that
/// fills in from the item's own fields wherever it leaves keypaste, so it never goes stale and holds no secret itself.
/// </summary>
/// <remarks>
/// A placeholder fills in as written, unencoded, so a password holding <c>@</c>, <c>/</c> or <c>:</c> breaks the URL; a Database
/// item's generated password uses letters and digits alone for that reason.
/// </remarks>
public static class DatabaseEngines
{
    /// <summary>The custom field a Database item names its engine in.</summary>
    public const string EngineField = "Engine";

    /// <summary>The custom field a database's or a server's port is kept in.</summary>
    public const string PortField = "Port";

    /// <summary>The custom field a database's name is kept in.</summary>
    public const string DatabaseField = "Database";

    /// <summary>The custom field a database's SSL mode is kept in.</summary>
    public const string SslModeField = "SSL mode";

    /// <summary>The variable a Database item's connection URL is kept in, as projects read it.</summary>
    public const string UrlField = "DATABASE_URL";

    /// <summary>Every engine, the commonest first, as the Engine menu lists them.</summary>
    public static IReadOnlyList<DatabaseEngine> All { get; } =
    [
        new("PostgreSQL", "postgresql", "5432", "sslmode"),
        new("MySQL", "mysql", "3306", "ssl-mode"),
        new("MariaDB", "mariadb", "3306", "ssl-mode"),
        new("SQL Server", "sqlserver", "1433", "encrypt", DatabaseInQuery: true),
        new("MongoDB", "mongodb", "27017", "tls"),
        new("MongoDB SRV", "mongodb+srv", string.Empty, "tls"),
        new("Redis", "redis", "6379", null),
    ];

    private static readonly Dictionary<string, string> _schemes = new(StringComparer.Ordinal)
    {
        ["postgres"] = "PostgreSQL",
        ["postgresql"] = "PostgreSQL",
        ["mysql"] = "MySQL",
        ["mariadb"] = "MariaDB",
        ["sqlserver"] = "SQL Server",
        ["mssql"] = "SQL Server",
        ["mongodb"] = "MongoDB",
        ["mongodb+srv"] = "MongoDB SRV",
        ["redis"] = "Redis",
        ["rediss"] = "Redis",
    };

    private static readonly string[] _sslOptions = ["sslmode", "ssl-mode"];

    /// <summary>The engine an <c>Engine</c> field names, matched in any case.</summary>
    /// <param name="name">What the field holds.</param>
    /// <returns>The engine, or null for one keypaste does not know.</returns>
    public static DatabaseEngine? Named(string? name) =>
        All.FirstOrDefault(engine => string.Equals(engine.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The engine a connection string's scheme names.</summary>
    /// <param name="scheme">The scheme in lower case, as <see cref="DatabaseConnection.Scheme"/> gives it.</param>
    /// <returns>The engine, or null when the scheme names none.</returns>
    public static DatabaseEngine? ForScheme(string scheme) =>
        _schemes.TryGetValue(scheme, out var name) ? Named(name) : null;

    /// <summary>Takes a URL's SSL mode out of its other options, as <c>sslmode=require</c> or <c>ssl-mode=REQUIRED</c> sets it.</summary>
    /// <param name="options">A URL's query, as <see cref="DatabaseConnection.Options"/> gives it.</param>
    /// <returns>The SSL mode, or empty, and the other options as written.</returns>
    public static (string SslMode, string Others) TakeSslMode(string options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var mode = string.Empty;
        List<string> others = [];

        foreach (var pair in options.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);

            if (equals > 0 && _sslOptions.Contains(pair[..equals], StringComparer.OrdinalIgnoreCase))
            {
                mode = Uri.UnescapeDataString(pair[(equals + 1)..]);
            }
            else
            {
                others.Add(pair);
            }
        }

        return (mode, string.Join('&', others));
    }

    /// <summary>
    /// The <c>DATABASE_URL</c> a Database item starts with: KeePass placeholders for each part the item has, so the URL fills in
    /// from <c>{USERNAME}</c>, <c>{PASSWORD}</c> and its Host, Port, Database and SSL mode fields when it leaves keypaste.
    /// </summary>
    /// <param name="engine">The item's engine, which gives the URL its scheme and shape.</param>
    /// <param name="parts">Which of the item's parts hold a value; a part without one is left out of the URL.</param>
    /// <returns>The value, such as <c>postgresql://{USERNAME}:{PASSWORD}@{S:Host}:{S:Port}/{S:Database}</c>.</returns>
    public static string UrlTemplate(DatabaseEngine engine, DatabaseUrlParts parts)
    {
        ArgumentNullException.ThrowIfNull(engine);

        var user = parts.HasUsername ? parts.HasPassword ? "{USERNAME}:{PASSWORD}@" : "{USERNAME}@" : parts.HasPassword ? ":{PASSWORD}@" : string.Empty;
        var port = parts.HasPort ? $":{{S:{PortField}}}" : string.Empty;
        List<string> options = [];

        if (parts.HasDatabase && engine.DatabaseInQuery)
        {
            options.Add($"database={{S:{DatabaseField}}}");
        }

        if (parts.HasSslMode && engine.SslOption is { } ssl)
        {
            options.Add($"{ssl}={{S:{SslModeField}}}");
        }

        var path = parts.HasDatabase && !engine.DatabaseInQuery ? $"/{{S:{DatabaseField}}}" : string.Empty;
        var query = options.Count > 0 ? (path.Length > 0 || engine.DatabaseInQuery ? "?" : "/?") + string.Join('&', options) : string.Empty;

        return $"{engine.Scheme}://{user}{{S:{IndexedEntry.HostField}}}{port}{path}{query}";
    }
}

/// <summary>Which parts of a Database item hold a value, for <see cref="DatabaseEngines.UrlTemplate"/>.</summary>
/// <param name="HasUsername">Whether it has a user.</param>
/// <param name="HasPassword">Whether it has a password.</param>
/// <param name="HasPort">Whether it names a port.</param>
/// <param name="HasDatabase">Whether it names a database.</param>
/// <param name="HasSslMode">Whether it names an SSL mode.</param>
public readonly record struct DatabaseUrlParts(bool HasUsername, bool HasPassword, bool HasPort, bool HasDatabase, bool HasSslMode);
