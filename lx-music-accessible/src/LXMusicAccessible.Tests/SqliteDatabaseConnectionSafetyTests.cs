using System.Reflection;
using LXMusicAccessible.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LXMusicAccessible.Tests;

public sealed class SqliteDatabaseConnectionSafetyTests
{
    [Fact]
    public async Task OpenAsync_creates_a_missing_data_directory_instead_of_failing()
    {
        var root = Path.Combine(Path.GetTempPath(), "LxSqliteOpen-" + Guid.NewGuid().ToString("N"));
        var databasePath = Path.Combine(root, "nested", "lxmusic.db");
        try
        {
            Assert.False(Directory.Exists(root));
            var connectionFactory = typeof(DataService).Assembly.GetType(
                "LXMusicAccessible.Data.SqliteDatabaseConnection");
            Assert.NotNull(connectionFactory);
            var openMethod = connectionFactory!.GetMethod(
                "OpenAsync", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(openMethod);

            var pending = Assert.IsType<Task<SqliteConnection>>(
                openMethod!.Invoke(null, [databasePath, CancellationToken.None]));
            using var connection = await pending;

            Assert.True(Directory.Exists(Path.GetDirectoryName(databasePath)));
            Assert.Equal("wal", await ScalarAsync(connection, "PRAGMA journal_mode"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<string> ScalarAsync(SqliteConnection connection, string text)
    {
        using var command = connection.CreateCommand();
        command.CommandText = text;
        var result = await command.ExecuteScalarAsync();
        return Assert.IsType<string>(result);
    }
}
