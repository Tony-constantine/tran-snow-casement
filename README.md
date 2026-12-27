# TranSnow Casement・雪窗译

**推窗见雪，读得懂**

TranSnow Casement 是基于 TranSnow v3.0.9 改造的 Windows 桌面翻译器。原文与译文并排或上下显示，支持托盘、全局快捷键、布局预设、本地 Ollama 及 OpenAI 兼容服务。

TranSnow v3.0.9 是 Casement 的上游原型，目标框架是 .NET 8。Casement 的代码、解决方案和构建产物都在本仓库内，目标框架是 .NET 10。

[目录与发布约定](docs/目录与发布约定.md) · [v1.0.4 更新与验收](docs/版本记录/v1.0.4.md) · [v1.0.3 工作台更新](docs/版本记录/v1.0.3.md)

## 使用

v1.0.4 的 OpenAI 兼容服务使用模型默认采样参数。测试连接和翻译共用接口地址规则，支持服务商预设地址和完整的 `/chat/completions` 地址。

从布局栏的「＋」进入快捷操作。翻译完成后按 Ctrl + Shift + D 逐段核对原文和译文，按 Esc 返回。按住分隔条可调整比例，双击均分。

日常启动请使用 [雪窗译](artifacts/publish/雪窗译.lnk) 或桌面的「雪窗译」。Windows x64 自包含程序位于 「artifacts\publish\v1.0.4\TranSnow Casement.exe」。请先通过托盘退出旧版。程序将 SQLite 历史库默认放在 Q:\TranSnowEmber\data\history.sqlite3。若新库不存在，首次启动会校验并复制当前用户旧版 AppData 历史，保留旧库。新库已经存在时直接使用，不合并或覆盖。用户配置、受保护的密钥和布局仍保留在 %LOCALAPPDATA%\TranSnowCasement。历史库是可读的本地文件，拥有该目录访问权限的其他账户可能读到历史。Q 盘不可用时可继续翻译，但无法读写历史。历史记录可以从主窗右侧打开。连接地址、模型和 API Key 在「设置 → 服务商」配置，偏好在通用和快捷键页配置。

本地存储页支持查看实际数据库路径、打开文件夹、重试、备份和还原。原有 MySQL 历史可由独立迁移工具导出为 SQLite 备份，再从此页还原。历史是本机数据。备份包含可读取的原文与译文。

### Prism 界面

- 进入「设置 → 阴影」即可预览和保存多层阴影。默认强度为 100%，接触影、方向影和环境影全开。点击 L0 至 L4 查看相应参数并复制 CSS。关闭多层阴影可对比原版，点取消或关闭窗口放弃预览。阴影与棱镜外观中的鼠标高光分别控制。

- 在「设置 → 服务商」按住图标，拖到另一个图标上释放，点保存后顺序同步到模型列表。单击切换编辑对象，Esc 取消拖动，也可用方向按钮排序。
- 工作台可切换双栏、上下、专注输入。窄窗口自动改用上下排列。标题栏三角图标打开棱镜外观，支持八种配色、山景、字号和减少动效。图钉有浅底时表示已置顶，再次点击取消。默认使用柔光，可打开「按钮高光跟随鼠标」。减少动态效果优先。历史栏按日期分组，点「管理」可删除选中项或清空历史。
- 模型返回的思考内容会在显示与保存前过滤。服务商未区分思考与译文时，等完整响应到达再显示。通用设置可以关闭流式翻译以兼容仅支持完整 JSON 的服务。点击翻译或按 Alt+Enter 开始，请求期间可停止。
- v1.0.0 及更早的实现记录描述的是当时的默认数据位置、布局及界面。v1.0.4 以本说明为准。

### 从 TranSnow 迁移

- 在「设置 → 本地存储」选择旧 `.env`。检查服务商和快捷键后保存；需要带入密钥时勾选相应选项。日常设置保存为当前 Windows 用户可解密的配置。
- 若两套程序使用同一个全局热键，从旧版托盘菜单退出后再注册新版热键。
- 迁移自定义布局时，退出 Casement，将 `%LOCALAPPDATA%\TranSnow\layouts.json` 复制到 `%LOCALAPPDATA%\TranSnowCasement\layouts.json`。已有新布局时先另存。启动时会校验布局文件并按当前工作区调整位置。跨机器复用历史时使用 SQLite 备份，跨用户配置凭据请重新导入。
- 可选的旧历史迁移程序位于 `artifacts\publish\v1.0.0\旧历史迁移工具\win-x64\TranSnowCasement.LegacyImport.exe`。工具用只读账号连接旧库，需给出源时区，输出一个可在 Casement 还原的新 SQLite 文件。源码位于 `tools\TranSnowCasement.LegacyImport`。详见 [SQLite 与数据迁移](docs/SQLite与数据迁移.md)。

## 构建

需要 .NET 10 SDK。在仓库根目录执行。

```powershell
. .\scripts\build-local-environment.ps1
dotnet build .\TranSnowCasement.sln -c Release
dotnet (Join-Path $env:ArtifactsPath 'bin/TranSnowCasement.Tests/release/TranSnowCasement.Tests.dll')
.\scripts\publish-windows.ps1 -Version v1.0.4 -Runtime win-x64
```

编译中间文件和依赖位于 `artifacts/.work/`。自包含包使用 `.NET 10.0.15`，打包脚本的 `-RuntimeVersion` 可用于后续运行时安全补丁。打包会拒绝覆盖已有版本目录。

本地构建和发行包实测见 [实施与验收记录](docs/实施与验收记录.md)。

| 目录 | 内容 |
| --- | --- |
| `src/TranSnowCasement` | WPF 主程序 |
| `tests/TranSnowCasement.Tests` | 单进程回归测试 |
| `tools/TranSnowCasement.LegacyImport` | 单独的旧 MySQL 历史导入工具 |
| `原型` | 定稿交互原型快照 |
| `docs` | 设计、迁移、发布与验收记录 |

产品定位为独立的 TranSnow 系列桌面工具。许可协议待定，补齐前默认保留全部权利。

## 快捷方式

发布成功后自动同步[固定入口](artifacts/publish/雪窗译.lnk)、当前用户桌面和已有快捷方式。需要单独修复时运行 `./scripts/update-shortcuts.ps1`。详见[目录与发布约定](docs/目录与发布约定.md)。
