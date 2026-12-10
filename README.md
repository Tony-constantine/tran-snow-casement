# TranSnow Casement・雪窗译

**推窗见雪，读得懂**

TranSnow Casement 是基于 TranSnow v3.0.9 改造的 Windows 桌面翻译器。原文与译文并排或上下显示，支持托盘、全局快捷键、布局预设、本地 Ollama 及 OpenAI 兼容服务。

TranSnow v3.0.9 位于 `Q:\Graduate_Project\TranSnow`，目标框架是 .NET 8。TranSnow Casement 的代码、解决方案和构建产物均位于 `Q:\TranSnowCasement`，目标框架是 .NET 10。

## 使用

Windows x64 自包含程序位于 `dist\v1.0.0\win-x64\TranSnow Casement.exe`。首次启动会在当前 Windows 用户的 `%LOCALAPPDATA%\TranSnowCasement` 中准备本地 SQLite。历史记录可以从主窗右侧打开。连接地址、模型和 API Key 在「设置 → 服务商」配置，偏好在通用和快捷键页配置。

本地存储页支持查看实际数据库路径、打开文件夹、重试、备份和还原。原有 MySQL 历史可由独立迁移工具导出为 SQLite 备份，再从此页还原。历史是本机数据。备份包含可读取的原文与译文。

### 从 TranSnow 迁移

- 在「设置 → 本地存储」选择旧 `.env`。检查服务商和快捷键后保存；需要带入密钥时勾选相应选项。日常设置保存为当前 Windows 用户可解密的配置。
- 若两套程序使用同一个全局热键，从旧版托盘菜单退出后再注册新版热键。
- 迁移自定义布局时，退出 Casement，将 `%LOCALAPPDATA%\TranSnow\layouts.json` 复制到 `%LOCALAPPDATA%\TranSnowCasement\layouts.json`。已有新布局时先另存。启动时会校验布局文件并按当前工作区调整位置。跨机器复用历史时使用 SQLite 备份，跨用户配置凭据请重新导入。
- 可选的旧历史迁移程序位于 `dist\v1.0.0\旧历史迁移工具\win-x64\TranSnowCasement.LegacyImport.exe`。工具用只读账号连接旧库，需给出源时区，输出一个可在 Casement 还原的新 SQLite 文件。源码位于 `tools\TranSnowCasement.LegacyImport`。详见 [SQLite 与数据迁移](docs/SQLite与数据迁移.md)。

## 构建

需要 .NET 10 SDK。在 `Q:\TranSnowCasement` 执行。

```powershell
. .\scripts\build-local-environment.ps1
dotnet build .\TranSnowCasement.sln -c Release
dotnet (Join-Path $env:ArtifactsPath 'bin/TranSnowCasement.Tests/release/TranSnowCasement.Tests.dll')
.\scripts\package.ps1 -Version v1.0.0 -Runtime win-x64
```

编译中间文件和依赖位于 `构建临时文件`。自包含包使用 `.NET 10.0.15`，打包脚本的 `-RuntimeVersion` 可用于后续运行时安全补丁。打包会拒绝覆盖已有版本目录。

本地构建和发行包实测见 [实施与验收记录](docs/实施与验收记录.md)。

| 目录 | 内容 |
| --- | --- |
| `src/TranSnowCasement` | WPF 主程序 |
| `tests/TranSnowCasement.Tests` | 单进程回归测试 |
| `tools/TranSnowCasement.LegacyImport` | 单独的旧 MySQL 历史导入工具 |
| `prototype` | 定稿交互原型快照 |
| `docs` | 设计、迁移、发布与验收记录 |

产品定位为独立的 TranSnow 系列桌面工具。仓库许可待定，公开前确认。
