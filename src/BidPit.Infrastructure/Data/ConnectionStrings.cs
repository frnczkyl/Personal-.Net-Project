namespace BidPit.Infrastructure.Data;

public static class ConnectionStrings
{
    /// <summary>
    /// Hosting platforms - Railway, Render, Heroku, Fly - hand you a database URL as a
    /// URI: <c>postgresql://user:pass@host:5432/dbname</c>. Npgsql does not accept that
    /// form; it wants <c>Host=...;Username=...</c> key/value pairs. Converting here means
    /// the platform's variable can be used verbatim with no manual retyping of
    /// credentials into config, which is both a chore and a way to leak them.
    ///
    /// Anything that is not a URI is passed through untouched, so ordinary connection
    /// strings and the local SQLite path are unaffected.
    /// </summary>
    public static string Normalize(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var isPostgresUri =
            connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);

        if (!isPostgresUri)
        {
            return connectionString;
        }

        var uri = new Uri(connectionString);
        var credentials = uri.UserInfo.Split(':', 2);

        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,

            // Managed Postgres presents a certificate signed by the provider's own
            // authority, which is not in the container's trust store. Prefer encrypts
            // where the server offers it without demanding a chain we cannot verify,
            // and still connects over a provider's private network where it does not.
            SslMode = Npgsql.SslMode.Prefer,
        };

        return builder.ConnectionString;
    }
}
