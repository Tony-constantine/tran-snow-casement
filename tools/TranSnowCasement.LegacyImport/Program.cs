using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;
using TranSnowCasement.LegacyImport;

Console.OutputEncoding = new UTF8Encoding(false);
if (args.Length != 0)
{
    Console.WriteLine("TranSnow Casement · 旧历史迁移");
    Console.WriteLine("直接运行工具，按提示输入旧 MySQL 连接和时区。工具用只读连接导出 SQLite 备份。");
    return args is ["--help"] or ["-h"] ? 0 : 2;
}

var phase = "读取迁移选项";
try
{
    Console.WriteLine("TranSnow Casement · 旧历史迁移");
    Console.WriteLine("请输入具有 SELECT 权限的旧库账号。迁移完成后在「本地存储」还原生成的 SQLite 备份。");
    var output = Path.GetFullPath(ReadRequired("SQLite 备份路径（新文件）").Trim('"'));
    if (File.Exists(output) || Directory.Exists(output))
        throw new ImportException("备份路径已存在。请选择一个新的文件名。");

    var zoneId = ReadRequired("旧 MySQL 记录所在时区（如 China Standard Time、UTC）");
    TimeZoneInfo zone;
    try
    {
        zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
    }
    catch (TimeZoneNotFoundException)
    {
        throw new ImportException("找不到指定时区。请输入 Windows 时区 ID，例如 China Standard Time。");
    }

    var server = ReadRequired("MySQL 服务器");
    Console.Write("MySQL 端口（回车使用 3306）: ");
    var portText = Console.ReadLine()?.Trim();
    if (portText is null)
        throw new ImportException("输入已结束，未执行迁移。");
    if (!ushort.TryParse(portText.Length == 0 ? "3306" : portText,
            NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port == 0)
        throw new ImportException("端口必须介于 1 和 65535 之间。");
    var database = ReadRequired("MySQL 数据库");
    var user = ReadRequired("只读用户名");
    Console.Write("TLS 模式（回车使用 VerifyFull；可选 Required、VerifyCA、Preferred、Disabled）: ");
    var sslText = Console.ReadLine()?.Trim();
    if (sslText is null)
        throw new ImportException("输入已结束，未执行迁移。");
    var sslMode = MySqlSslMode.VerifyFull;
    var modes = new[] { MySqlSslMode.VerifyFull, MySqlSslMode.VerifyCA, MySqlSslMode.Required, MySqlSslMode.Preferred, MySqlSslMode.Disabled };
    if (sslText.Length > 0 && (!Enum.TryParse(sslText, true, out sslMode) || !modes.Contains(sslMode)))
        throw new ImportException("TLS 模式不受支持，请输入提示中的选项。");

    Console.WriteLine($"源时区为 {zone.Id}，备份目标为 {output}");
    Console.Write("输入 YES 开始读取旧库: ");
    if (Console.ReadLine() != "YES")
    {
        Console.WriteLine("迁移已取消。");
        return 0;
    }

    Console.Write("MySQL 密码（输入不显示）: ");
    var password = ReadPassword();
    phase = "迁移数据";
    var connection = new MySqlConnectionStringBuilder
    {
        Server = server,
        Port = port,
        Database = database,
        UserID = user,
        Password = password,
        SslMode = sslMode,
        CharacterSet = "utf8mb4",
        ConnectionTimeout = 15,
        DefaultCommandTimeout = 300,
        Pooling = false,
        PersistSecurityInfo = false
    };
    var counts = LegacyImporter.Run(connection.ConnectionString, zone, output);
    Console.WriteLine($"已验证并生成备份。翻译历史 {counts.Translations} 条，操作记录 {counts.Operations} 条。");
    return 0;
}
catch (ImportException error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
catch (MySqlException error)
{
    Console.Error.WriteLine($"{phase}失败（MySQL 错误 {error.Number}）。请检查连接、只读权限与旧版表结构。");
    return 1;
}
catch (SqliteException error)
{
    Console.Error.WriteLine($"{phase}失败（SQLite 错误 {error.SqliteErrorCode}）。请检查记录冲突及目标目录。");
    return 1;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                              ArgumentException or FormatException or InvalidCastException or InvalidTimeZoneException)
{
    Console.Error.WriteLine($"{phase}失败（{error.GetType().Name}）。请检查备份路径权限、数据格式与时区。");
    return 1;
}

static string ReadRequired(string prompt)
{
    Console.Write($"{prompt}: ");
    var value = Console.ReadLine()?.Trim();
    return string.IsNullOrWhiteSpace(value) ? throw new ImportException("缺少必填信息，未执行迁移。") : value;
}

static string ReadPassword()
{
    if (Console.IsInputRedirected)
        return Console.ReadLine() ?? throw new ImportException("输入已结束，未提供密码。");

    var input = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return input.ToString();
        }
        if (key.Key == ConsoleKey.Backspace && input.Length > 0)
            input.Length--;
        else if (!char.IsControl(key.KeyChar))
            input.Append(key.KeyChar);
    }
}
