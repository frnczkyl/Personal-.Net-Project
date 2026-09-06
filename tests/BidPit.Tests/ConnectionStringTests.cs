using BidPit.Infrastructure.Data;

namespace BidPit.Tests;

public class ConnectionStringTests
{
    [Fact]
    public void Platform_database_url_becomes_an_npgsql_connection_string()
    {
        var result = ConnectionStrings.Normalize(
            "postgresql://bidpit:s3cret@monorail.proxy.rlwy.net:41055/railway");

        Assert.Contains("Host=monorail.proxy.rlwy.net", result, StringComparison.Ordinal);
        Assert.Contains("Port=41055", result, StringComparison.Ordinal);
        Assert.Contains("Database=railway", result, StringComparison.Ordinal);
        Assert.Contains("Username=bidpit", result, StringComparison.Ordinal);
        Assert.Contains("Password=s3cret", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Percent_encoded_credentials_are_decoded()
    {
        // Managed providers generate passwords containing characters that must be escaped
        // in a URI. Passing them through still escaped means an authentication failure
        // that looks like a wrong password.
        var result = ConnectionStrings.Normalize(
            "postgres://user:p%40ss%3Aword@localhost:5432/db");

        Assert.Contains("p@ss:word", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Postgres_scheme_is_accepted_as_well_as_postgresql()
    {
        var result = ConnectionStrings.Normalize("postgres://u:p@host:5432/db");

        Assert.Contains("Host=host", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Data Source=bidpit.db")]
    [InlineData("Host=db;Database=bidpit;Username=bidpit;Password=bidpit")]
    public void Ordinary_connection_strings_are_left_alone(string original)
    {
        Assert.Equal(original, ConnectionStrings.Normalize(original));
    }
}
