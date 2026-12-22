using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public sealed class SqliteCacheService
    {
        private const int SchemaVersion = 1;
        private const int ApplicationId = 0x54534331;
        private const int CommandTimeoutSeconds = 3;
        private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss.fffffff";
        private const string HistoryColumns =
            "id, source_text, source_language, translated_text, target_language, translation_model, provider, create_time";
        private const long RankStride = (long)int.MaxValue + 1;
        private const long NoMatch = 3 * RankStride;
        private readonly object _gate = new();

        public const string DefaultDatabasePath = @"Q:\TranSnowEmber\data\history.sqlite3";
        private readonly string? _legacyPath;
        public string DatabasePath { get; }

        public SqliteCacheService(string? databasePath = null, bool initialize = true)
        {
            DatabasePath = Path.GetFullPath(databasePath ?? DefaultDatabasePath);
            if (databasePath == null)
                _legacyPath = Path.Combine(ConfigService.DefaultDataDirectory, "data", "history.sqlite3");
            if (initialize)
            {
                TryInitializeDatabase(out _);
            }
        }

        internal static void ImportPreviousHistory(string? source, string destination)
        {
            if (source == null || File.Exists(destination)) return;
            try { File.GetAttributes(source); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            // Validate the snapshot, including committed WAL pages, before the atomic rename.
            CopyDatabaseToNewFile(source, destination);
        }

        public bool TryInitializeDatabase(out string error) => TryStorageAction(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
            ImportPreviousHistory(_legacyPath, DatabasePath);
            using var connection = Open(DatabasePath, SqliteOpenMode.ReadWriteCreate);
            using (var transaction = connection.BeginTransaction())
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "PRAGMA user_version";
                var version = (long)command.ExecuteScalar()!;
                command.CommandText = "PRAGMA application_id";
                var applicationId = (long)command.ExecuteScalar()!;
                if (version == 0 && applicationId == 0)
                {
                    command.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE name NOT LIKE 'sqlite_%'";
                    if ((long)command.ExecuteScalar()! != 0)
                    {
                        throw new InvalidDataException("所选文件已有其他应用的数据。请选择新的数据库位置或恢复雪窗译备份。");
                    }

                    command.CommandText = $"""
                        CREATE TABLE translation_history (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            source_text TEXT NOT NULL,
                            source_hash TEXT NOT NULL,
                            source_language TEXT COLLATE NOCASE NOT NULL,
                            target_language TEXT COLLATE NOCASE NOT NULL,
                            translated_text TEXT,
                            translation_model TEXT,
                            provider TEXT,
                            create_time TEXT NOT NULL,
                            update_time TEXT NOT NULL,
                            UNIQUE(source_hash, source_language, target_language)
                        );
                        CREATE INDEX idx_translation_create ON translation_history(create_time DESC, id DESC);
                        CREATE INDEX idx_translation_provider_model ON translation_history(provider, translation_model);
                        CREATE TABLE operation_history (
                            id INTEGER PRIMARY KEY AUTOINCREMENT,
                            operation_time TEXT NOT NULL,
                            operation_type TEXT NOT NULL,
                            sql_text TEXT,
                            status TEXT NOT NULL
                        );
                        CREATE INDEX idx_operation_time ON operation_history(operation_time DESC, id DESC);
                        PRAGMA application_id = {ApplicationId};
                        PRAGMA user_version = {SchemaVersion};
                        """;
                    command.ExecuteNonQuery();
                }
                else if (version != SchemaVersion || applicationId != ApplicationId)
                {
                    throw new InvalidDataException("这个文件不是支持的雪窗译数据库版本。");
                }

                transaction.Commit();
            }
            ValidateSchema(connection);
            using var journal = connection.CreateCommand();
            journal.CommandText = "PRAGMA journal_mode = WAL";
            if (!string.Equals(journal.ExecuteScalar() as string, "wal", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("无法启用本地数据库的 WAL 模式。请使用当前账户可写的本地磁盘。");
            }
        }, out error);

        public bool TryCheckIntegrity(out string error) => TryStorageAction(() =>
        {
            using var connection = Open(DatabasePath, SqliteOpenMode.ReadOnly);
            ValidateDatabase(connection);
        }, out error);

        public bool TryBackup(string destinationPath, out string error) => TryStorageAction(() =>
        {
            var destination = Path.GetFullPath(destinationPath);
            RejectSameDatabase(destination);
            CopyDatabaseToNewFile(DatabasePath, destination);
        }, out error);

        public bool TryRestore(string sourcePath, out string error) => TryStorageAction(() =>
        {
            var source = Path.GetFullPath(sourcePath);
            RejectSameDatabase(source);
            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
            var staged = DatabasePath + ".restore-" + Guid.NewGuid().ToString("N");
            var rollback = DatabasePath + ".before-restore-" + Guid.NewGuid().ToString("N") + ".sqlite3";
            CopyDatabaseToNewFile(source, staged);
            try
            {
                if (!File.Exists(DatabasePath))
                {
                    File.Move(staged, DatabasePath);
                    return;
                }

                try
                {
                    CopyDatabaseToNewFile(DatabasePath, rollback);
                }
                catch (Exception ex) when (IsInvalidDatabase(ex))
                {
                    // Keep the original file available for diagnosis. Existing journals may contain
                    // uncheckpointed data, so only replace a damaged file without companions.
                    if (File.Exists(DatabasePath + "-wal") || File.Exists(DatabasePath + "-shm")
                        || File.Exists(DatabasePath + "-journal"))
                    {
                        throw new InvalidDataException("当前数据库的日志文件仍在使用。请关闭其他访问该文件的程序后再还原。", ex);
                    }
                    File.Replace(staged, DatabasePath, rollback);
                    return;
                }

                using var snapshot = Open(staged, SqliteOpenMode.ReadOnly);
                using var current = Open(DatabasePath, SqliteOpenMode.ReadWrite);
                snapshot.BackupDatabase(current);
            }
            finally
            {
                DeleteTemporary(staged);
            }
        }, out error);

        public string? GetCachedTranslation(string source, string targetLang, string model, string? provider = null)
        {
            if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(provider))
            {
                return null;
            }

            const string sql = """
                SELECT translated_text FROM translation_history
                WHERE source_hash = @hash AND source_text = @source AND source_language = 'auto'
                    AND target_language = @target AND provider = @provider AND translation_model = @model
                LIMIT 1;
                """;
            try
            {
                return WithOperation("TranslationCacheQuery", sql, connection =>
                {
                    using var command = CreateCommand(connection, sql);
                    command.Parameters.AddWithValue("@hash", ComputeHash(source));
                    command.Parameters.AddWithValue("@source", source);
                    command.Parameters.AddWithValue("@target", targetLang);
                    command.Parameters.AddWithValue("@provider", provider);
                    command.Parameters.AddWithValue("@model", model);
                    return command.ExecuteScalar() as string;
                });
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                return null;
            }
        }

        public void AddHistory(HistoryItem item)
        {
            const string sql = """
                INSERT INTO translation_history
                    (source_text, source_hash, source_language, target_language, translated_text,
                     translation_model, provider, create_time, update_time)
                VALUES (@source, @hash, @sourceLang, @targetLang, @translated, @model, @provider, @created, @updated)
                ON CONFLICT(source_hash, source_language, target_language) DO UPDATE SET
                    translated_text = excluded.translated_text,
                    translation_model = excluded.translation_model,
                    provider = excluded.provider,
                    update_time = excluded.update_time;
                """;
            WithOperation("TranslationHistoryAdd", sql, connection =>
            {
                using var command = CreateCommand(connection, sql);
                command.Parameters.AddWithValue("@source", item.SourceText);
                command.Parameters.AddWithValue("@hash", ComputeHash(item.SourceText));
                command.Parameters.AddWithValue("@sourceLang", item.SourceLanguage);
                command.Parameters.AddWithValue("@targetLang", item.TargetLanguage);
                command.Parameters.AddWithValue("@translated", item.TranslatedText);
                command.Parameters.AddWithValue("@model", item.Model);
                command.Parameters.AddWithValue("@provider", item.Provider);
                command.Parameters.AddWithValue("@created", EncodeTimestamp(item.CreatedAt));
                command.Parameters.AddWithValue("@updated", EncodeTimestamp(DateTime.UtcNow));
                return command.ExecuteNonQuery();
            });
        }

        public List<HistoryItem> GetHistory(int page, int pageSize, string? keyword, DateTime? date, bool todayOnly,
            string? provider = null, string? model = null)
        {
            return ReadHistory(page, pageSize, keyword, date, todayOnly, provider, model, includeTotal: false).Items;
        }

        public (List<HistoryItem> Items, int Total) GetHistoryPage(int page, int pageSize, string? keyword, DateTime? date,
            bool todayOnly, string? provider = null, string? model = null)
        {
            return ReadHistory(page, pageSize, keyword, date, todayOnly, provider, model, includeTotal: true);
        }

        private (List<HistoryItem> Items, int Total) ReadHistory(int page, int pageSize, string? keyword, DateTime? date,
            bool todayOnly, string? provider, string? model, bool includeTotal)
        {
            var filters = new HistoryFilters(keyword, todayOnly ? DateTime.Today : date?.Date, provider, model);
            var hasKeyword = !string.IsNullOrWhiteSpace(keyword);
            var order = hasKeyword
                ? "min(history_score(source_text), history_score(translated_text)), create_time DESC, id DESC"
                : "create_time DESC, id DESC";
            var sql = $"SELECT {HistoryColumns} FROM translation_history {filters.Where} ORDER BY {order} LIMIT @limit OFFSET @offset";
            return WithOperation("TranslationHistoryQuery", sql, connection =>
            {
                filters.RegisterMatching(connection);
                using var transaction = connection.BeginTransaction(deferred: true);
                using var command = CreateCommand(connection, sql);
                command.Transaction = transaction;
                filters.Bind(command);
                BindPage(command, page, pageSize);
                var result = new List<HistoryItem>();
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        result.Add(new HistoryItem
                        {
                            Id = reader.GetInt64(0),
                            SourceText = reader.GetString(1),
                            SourceLanguage = reader.GetString(2),
                            TranslatedText = ReadText(reader, 3),
                            TargetLanguage = reader.GetString(4),
                            Model = ReadText(reader, 5),
                            Provider = ReadText(reader, 6),
                            CreatedAt = DecodeTimestamp(reader.GetString(7))
                        });
                    }
                }

                var total = includeTotal ? CountHistory(connection, filters, transaction) : 0;
                transaction.Commit();
                return (result, total);
            });
        }

        public int GetHistoryCount(string? keyword, DateTime? date, bool todayOnly, string? provider = null, string? model = null)
        {
            var filters = new HistoryFilters(keyword, todayOnly ? DateTime.Today : date?.Date, provider, model);
            return WithConnection(connection =>
            {
                filters.RegisterMatching(connection);
                return CountHistory(connection, filters);
            });
        }

        private static int CountHistory(SqliteConnection connection, HistoryFilters filters, SqliteTransaction? transaction = null)
        {
            using var command = CreateCommand(connection, $"SELECT COUNT(*) FROM translation_history {filters.Where}");
            command.Transaction = transaction;
            filters.Bind(command);
            return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        public void ClearHistory()
        {
            const string sql = "DELETE FROM translation_history";
            WithOperation("TranslationHistoryClear", sql, connection =>
            {
                using var command = CreateCommand(connection, sql);
                return command.ExecuteNonQuery();
            });
        }

        public bool DeleteHistory(long id) => DeleteRows(new[] { id }, "TranslationHistoryDelete", requireMatch: true);

        public bool DeleteHistoryBatch(IReadOnlyCollection<long> ids) =>
            DeleteRows(ids, "TranslationHistoryBatchDelete", requireMatch: false);

        private bool DeleteRows(IReadOnlyCollection<long> ids, string operationType, bool requireMatch)
        {
            if (ids.Count == 0)
            {
                return true;
            }
            const string sql = "DELETE FROM translation_history WHERE id = @id";
            try
            {
                var affected = WithOperation(operationType, sql, connection =>
                {
                    using var transaction = connection.BeginTransaction();
                    using var command = CreateCommand(connection, sql);
                    command.Transaction = transaction;
                    var idParameter = command.Parameters.Add("@id", SqliteType.Integer);
                    var affectedRows = 0;
                    foreach (var id in ids)
                    {
                        idParameter.Value = id;
                        affectedRows += command.ExecuteNonQuery();
                    }
                    transaction.Commit();
                    return affectedRows;
                });
                return affected > 0 || !requireMatch;
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                return false;
            }
        }

        public List<string> GetHistoryProviders() => GetDistinctValues("provider");

        public List<string> GetHistoryModels(string? provider = null) => GetDistinctValues("translation_model", provider);

        private List<string> GetDistinctValues(string column, string? provider = null)
        {
            return WithConnection(connection =>
            {
                var sql = $"SELECT DISTINCT {column} FROM translation_history WHERE {column} <> ''";
                if (!string.IsNullOrWhiteSpace(provider))
                {
                    sql += " AND provider = @provider COLLATE APP_CI";
                }
                using var command = CreateCommand(connection, sql + $" ORDER BY {column} COLLATE APP_CI, {column}");
                if (!string.IsNullOrWhiteSpace(provider))
                {
                    command.Parameters.AddWithValue("@provider", provider);
                }
                var result = new List<string>();
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    result.Add(reader.GetString(0));
                }
                return result;
            });
        }

        public List<OperationHistoryItem> GetOperationHistory(int page, int pageSize)
        {
            return WithConnection(connection =>
            {
                using var command = CreateCommand(connection, """
                    SELECT id, operation_time, operation_type, sql_text, status
                    FROM operation_history ORDER BY operation_time DESC, id DESC LIMIT @limit OFFSET @offset
                    """);
                BindPage(command, page, pageSize);
                var result = new List<OperationHistoryItem>();
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    result.Add(new OperationHistoryItem
                    {
                        Id = reader.GetInt64(0),
                        OperationTime = DecodeTimestamp(reader.GetString(1)),
                        OperationType = reader.GetString(2),
                        SqlText = ReadText(reader, 3),
                        Status = reader.GetString(4)
                    });
                }
                return result;
            });
        }

        public int GetOperationHistoryCount()
        {
            return WithConnection(connection =>
            {
                using var command = CreateCommand(connection, "SELECT COUNT(*) FROM operation_history");
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            });
        }

        private T WithConnection<T>(Func<SqliteConnection, T> execute)
        {
            lock (_gate)
            {
                using var connection = Open(DatabasePath, SqliteOpenMode.ReadWrite);
                return execute(connection);
            }
        }

        private T WithOperation<T>(string operationType, string sql, Func<SqliteConnection, T> execute) =>
            WithConnection(connection =>
            {
                try
                {
                    var value = execute(connection);
                    TryLogOperation(connection, operationType, sql, succeeded: true);
                    return value;
                }
                catch (Exception ex) when (IsStorageError(ex))
                {
                    TryLogOperation(connection, operationType, sql, succeeded: false);
                    throw;
                }
            });

        private static void TryLogOperation(SqliteConnection connection, string operationType, string sql, bool succeeded)
        {
            try
            {
                using var command = CreateCommand(connection, """
                    INSERT INTO operation_history (operation_time, operation_type, sql_text, status)
                    VALUES (@time, @type, @sql, @status)
                    """);
                command.CommandTimeout = 1;
                command.Parameters.AddWithValue("@time", EncodeTimestamp(DateTime.UtcNow));
                command.Parameters.AddWithValue("@type", operationType);
                command.Parameters.AddWithValue("@sql", sql);
                command.Parameters.AddWithValue("@status", succeeded ? "Success" : "Failed");
                command.ExecuteNonQuery();
            }
            catch (SqliteException ex)
            {
                Debug.WriteLine($"SQLite operation log could not be written (code {ex.SqliteErrorCode}).");
            }
        }

        private bool TryStorageAction(Action action, out string error)
        {
            lock (_gate)
            {
                try
                {
                    action();
                    error = string.Empty;
                    return true;
                }
                catch (Exception ex) when (IsStorageError(ex))
                {
                    error = ex.Message;
                    return false;
                }
            }
        }

        private static void CopyDatabaseToNewFile(string source, string destination)
        {
            if (File.Exists(destination))
            {
                throw new IOException("目标备份文件已存在。请选择其他名称。");
            }
            var temporary = destination + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var current = Open(source, SqliteOpenMode.ReadOnly))
                using (var copy = Open(temporary, SqliteOpenMode.ReadWriteCreate))
                {
                    ValidateDatabase(current);
                    current.BackupDatabase(copy);
                    ValidateDatabase(copy);
                }
                File.Move(temporary, destination);
            }
            finally
            {
                DeleteTemporary(temporary);
            }
        }

        private static void ValidateSchema(SqliteConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA application_id";
            var applicationId = (long)command.ExecuteScalar()!;
            command.CommandText = "PRAGMA user_version";
            if (applicationId != ApplicationId || (long)command.ExecuteScalar()! != SchemaVersion)
            {
                throw new InvalidDataException("这个文件不是支持的雪窗译数据库版本。");
            }
            command.CommandText = $"""
                SELECT source_hash, update_time, {HistoryColumns} FROM translation_history LIMIT 0;
                SELECT id, operation_time, operation_type, sql_text, status FROM operation_history LIMIT 0;
                """;
            command.ExecuteNonQuery();
        }

        private static void ValidateDatabase(SqliteConnection connection)
        {
            ValidateSchema(connection);
            using var command = CreateCommand(connection, "PRAGMA integrity_check(1)");
            if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
            {
                throw new DatabaseIntegrityException();
            }
        }

        private void RejectSameDatabase(string path)
        {
            if (string.Equals(path, DatabasePath, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("请选择与当前雪窗译数据库不同的文件。");
            }
        }

        private static SqliteConnection Open(string path, SqliteOpenMode mode)
        {
            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = mode,
                Pooling = false,
                DefaultTimeout = CommandTimeoutSeconds
            };
            var connection = new SqliteConnection(builder.ToString());
            try
            {
                connection.Open();
                connection.CreateCollation("APP_CI", StringComparer.OrdinalIgnoreCase.Compare);
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }

        private static SqliteCommand CreateCommand(SqliteConnection connection, string sql)
        {
            var command = connection.CreateCommand();
            command.CommandText = sql;
            return command;
        }

        private static void BindPage(SqliteCommand command, int page, int pageSize)
        {
            var count = pageSize > 0 ? pageSize : 20;
            command.Parameters.AddWithValue("@limit", count);
            command.Parameters.AddWithValue("@offset", (long)(Math.Max(page, 1) - 1) * count);
        }

        private static string ReadText(SqliteDataReader reader, int ordinal) =>
            reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);

        public static string EncodeTimestamp(DateTime value) =>
            value.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);

        private static DateTime DecodeTimestamp(string value) =>
            DateTime.ParseExact(value, TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).ToLocalTime();

        public static string ComputeHash(string input) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

        private static bool IsStorageError(Exception ex) => ex is SqliteException or IOException
            or UnauthorizedAccessException or InvalidDataException or ArgumentException;

        private static bool IsInvalidDatabase(Exception ex) =>
            ex is DatabaseIntegrityException or SqliteException { SqliteErrorCode: 11 or 26 };

        private sealed class DatabaseIntegrityException()
            : IOException("SQLite 完整性检查失败。请选用可用的备份。");

        private static void DeleteTemporary(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                Debug.WriteLine("SQLite temporary file could not be removed.");
            }
            catch (UnauthorizedAccessException)
            {
                Debug.WriteLine("SQLite temporary file could not be removed.");
            }
        }

        private static long MatchScore(string? text, string term)
        {
            if (text is null)
            {
                return NoMatch;
            }
            if (string.Equals(text, term, StringComparison.OrdinalIgnoreCase))
            {
                return CodePointLength(text);
            }
            var index = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return NoMatch;
            }

            do
            {
                var after = index + term.Length;
                if (!EndsWithWordCharacter(text.AsSpan(0, index)) && !StartsWithWordCharacter(text.AsSpan(after)))
                {
                    return RankStride + CodePointLength(text);
                }
                index = text.IndexOf(term, index + 1, StringComparison.OrdinalIgnoreCase);
            } while (index >= 0);

            return 2 * RankStride + CodePointLength(text);
        }

        private static int CodePointLength(string text)
        {
            var count = 0;
            foreach (var _ in text.EnumerateRunes())
            {
                count++;
            }
            return count;
        }

        private static bool StartsWithWordCharacter(ReadOnlySpan<char> text) =>
            Rune.DecodeFromUtf16(text, out var rune, out _) == System.Buffers.OperationStatus.Done && IsWordCharacter(rune);

        private static bool EndsWithWordCharacter(ReadOnlySpan<char> text) =>
            Rune.DecodeLastFromUtf16(text, out var rune, out _) == System.Buffers.OperationStatus.Done && IsWordCharacter(rune);

        private static bool IsWordCharacter(Rune rune) => rune.Value == '_' || Rune.IsLetter(rune) ||
            Rune.GetUnicodeCategory(rune) is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

        private sealed class HistoryFilters
        {
            private readonly string? _keyword;
            private readonly DateTime? _date;
            private readonly string? _provider;
            private readonly string? _model;

            public string Where { get; }

            public HistoryFilters(string? keyword, DateTime? date, string? provider, string? model)
            {
                _keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword;
                _date = date;
                _provider = string.IsNullOrWhiteSpace(provider) ? null : provider;
                _model = string.IsNullOrWhiteSpace(model) ? null : model;
                var conditions = new List<string>();
                if (_date.HasValue)
                {
                    conditions.Add(_date.Value == DateTime.MaxValue.Date
                        ? "create_time >= @start"
                        : "create_time >= @start AND create_time < @end");
                }
                if (_provider is not null) conditions.Add("provider = @provider COLLATE APP_CI");
                if (_model is not null) conditions.Add("translation_model = @model COLLATE APP_CI");
                if (_keyword is not null)
                {
                    conditions.Add($"min(history_score(source_text), history_score(translated_text)) < {NoMatch}");
                }
                Where = conditions.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", conditions);
            }

            public void RegisterMatching(SqliteConnection connection)
            {
                if (_keyword is not null)
                {
                    connection.CreateFunction<string?, long>("history_score", text => MatchScore(text, _keyword), isDeterministic: true);
                }
            }

            public void Bind(SqliteCommand command)
            {
                if (_date is { } date)
                {
                    var localDay = DateTime.SpecifyKind(date.Date, DateTimeKind.Local);
                    command.Parameters.AddWithValue("@start", EncodeTimestamp(localDay));
                    if (localDay != DateTime.MaxValue.Date)
                    {
                        command.Parameters.AddWithValue("@end", EncodeTimestamp(localDay.AddDays(1)));
                    }
                }
                if (_provider is not null) command.Parameters.AddWithValue("@provider", _provider);
                if (_model is not null) command.Parameters.AddWithValue("@model", _model);
            }
        }
    }
}

