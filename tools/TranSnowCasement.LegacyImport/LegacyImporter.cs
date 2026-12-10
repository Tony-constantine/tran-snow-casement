using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;
using TranSnowCasement.Services;

namespace TranSnowCasement.LegacyImport;

internal sealed class ImportException(string message) : Exception(message);

internal static class LegacyImporter
{
    private static readonly string[] TranslationColumns =
    [
        "id", "source_text", "source_hash", "source_language", "target_language",
        "translated_text", "translation_model", "provider", "create_time", "update_time"
    ];
    private static readonly string[] OperationColumns = ["id", "operation_time", "operation_type", "sql_text", "status"];

    public static (long Translations, long Operations) Run(string connectionString, TimeZoneInfo zone, string output)
    {
        var outputPath = Path.GetFullPath(output);
        if (File.Exists(outputPath) || Directory.Exists(outputPath))
            throw new ImportException("备份路径已存在。请选择一个新的文件名。");

        var outputDirectory = Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!).FullName;
        var stagePath = Path.Combine(outputDirectory, $".casement-import-{Guid.NewGuid():N}.sqlite3");
        var store = new SqliteCacheService(stagePath, initialize: false);
        try
        {
            if (!store.TryInitializeDatabase(out _))
                throw new ImportException("无法在目标目录创建临时 SQLite 数据库。");

            (long Translations, long Operations) counts;
            using (var remote = new MySqlConnection(connectionString))
            {
                remote.Open();
                Execute(remote, "SET TRANSACTION ISOLATION LEVEL REPEATABLE READ");
                Execute(remote, "START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY");
                RequireInnoDb(remote);
                counts = TransferAndVerify(remote, stagePath, zone);
                Execute(remote, "COMMIT");
            }

            if (!store.TryCheckIntegrity(out _))
                throw new ImportException("SQLite 验证失败。备份未发布。");
            if (!store.TryBackup(outputPath, out _))
                throw new ImportException("无法发布 SQLite 备份。请检查目标路径权限或文件名冲突。");
            return counts;
        }
        finally
        {
            RemoveStagingFile(stagePath);
            RemoveStagingFile(stagePath + "-wal");
            RemoveStagingFile(stagePath + "-shm");
            RemoveStagingFile(stagePath + "-journal");
        }
    }

    private static (long Translations, long Operations) TransferAndVerify(
        MySqlConnection source, string stagePath, TimeZoneInfo zone)
    {
        var localSettings = new SqliteConnectionStringBuilder
        {
            DataSource = stagePath,
            Pooling = false,
            Mode = SqliteOpenMode.ReadWrite,
            DefaultTimeout = 3
        };
        using var destination = new SqliteConnection(localSettings.ToString());
        destination.Open();
        using var transaction = destination.BeginTransaction();
        var translations = CopyTable(source, transaction, zone, "translation_history", TranslationColumns);
        var operations = CopyTable(source, transaction, zone, "operation_history", OperationColumns);
        transaction.Commit();
        return (translations, operations);
    }

    private static long CopyTable(MySqlConnection source, SqliteTransaction destination, TimeZoneInfo zone,
        string table, string[] columns)
    {
        using var count = source.CreateCommand();
        count.CommandText = $"SELECT COUNT(*) FROM {table}";
        var expectedRows = Convert.ToInt64(count.ExecuteScalar());
        var selectSql = $"SELECT {string.Join(", ", columns)} FROM {table} ORDER BY id";
        using var expectedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long copied = 0;
        using (var select = source.CreateCommand())
        using (var insert = destination.Connection!.CreateCommand())
        {
            select.CommandText = selectSql;
            using var reader = select.ExecuteReader(CommandBehavior.SequentialAccess);
            var names = columns.Select((_, index) => $"@p{index}").ToArray();
            insert.Transaction = destination;
            insert.CommandText = $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", names)})";
            var parameters = names.Select((name, index) =>
                insert.Parameters.Add(name, index == 0 ? SqliteType.Integer : SqliteType.Text)).ToArray();
            insert.Prepare();
            while (reader.Read())
            {
                var values = ReadRow(reader, columns, zone, table);
                if (table == "translation_history" &&
                    !string.Equals(values[2] as string, SqliteCacheService.ComputeHash((string)values[1]!), StringComparison.Ordinal))
                    throw new ImportException($"翻译记录 ID {values[0]} 的原文校验值无效。请先核对旧库中的记录。");

                for (var i = 0; i < values.Length; i++)
                    parameters[i].Value = values[i] ?? DBNull.Value;
                expectedHash.AppendData(JsonSerializer.SerializeToUtf8Bytes(values));
                insert.ExecuteNonQuery();
                copied++;
            }
        }

        using var actualHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long verified = 0;
        using (var verify = destination.Connection!.CreateCommand())
        {
            verify.Transaction = destination;
            verify.CommandText = selectSql;
            using var reader = verify.ExecuteReader();
            while (reader.Read())
            {
                actualHash.AppendData(JsonSerializer.SerializeToUtf8Bytes(ReadRow(reader, columns, null, table)));
                verified++;
            }
        }
        if (copied != expectedRows || verified != expectedRows ||
            !CryptographicOperations.FixedTimeEquals(expectedHash.GetHashAndReset(), actualHash.GetHashAndReset()))
            throw new ImportException($"{table} 的行数或字段校验失败。备份未发布。");
        return verified;
    }

    private static object?[] ReadRow(DbDataReader reader, string[] columns, TimeZoneInfo? zone, string table)
    {
        var id = reader.GetInt64(0);
        var values = new object?[columns.Length];
        values[0] = id;
        for (var i = 1; i < columns.Length; i++)
        {
            if (reader.IsDBNull(i))
                continue;
            values[i] = zone is not null && columns[i] is "create_time" or "update_time" or "operation_time"
                ? ToTimestamp(reader.GetDateTime(i), zone, table, id, columns[i])
                : reader.GetString(i);
        }
        return values;
    }

    private static string ToTimestamp(DateTime value, TimeZoneInfo zone, string table, long id, string column)
    {
        var wallTime = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        if (zone.IsAmbiguousTime(wallTime) || zone.IsInvalidTime(wallTime))
            throw new ImportException($"{table} 的 ID {id} 在 {column} 列存在无法唯一解释的本地时间。请确认旧库时区与该记录。");
        return SqliteCacheService.EncodeTimestamp(TimeZoneInfo.ConvertTimeToUtc(wallTime, zone));
    }

    private static void RequireInnoDb(MySqlConnection source)
    {
        using var command = source.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = DATABASE()
              AND table_name IN ('translation_history', 'operation_history')
              AND engine = 'InnoDB';
            """;
        if (Convert.ToInt32(command.ExecuteScalar()) != 2)
            throw new ImportException("旧库必须具有 TranSnow 的两张 InnoDB 历史表。请先核对表结构。");
    }

    private static void Execute(MySqlConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void RemoveStagingFile(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A failed cleanup must not conceal the original migration error.
            Console.Error.WriteLine($"未能清理临时文件：{Path.GetFileName(file)}");
        }
    }
}
