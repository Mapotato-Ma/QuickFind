# QuickFind Rust 版

QuickFind（迅启）的原生 Rust 移植。界面使用 egui/eframe，Windows 集成通过 Win32 API 完成，不依赖 .NET / WebView。

这是与 C# 原版并存的独立工程；C# 原版没有被覆盖。

![Rust 版启动台](docs/rust-launcher.png)

## 已移植功能

- 全局热键：`Alt + Space` / `Ctrl + Alt + Space` / `Ctrl + Shift + Space`，用原生 `RegisterHotKey` 注册；冲突时自动尝试备用组合并写日志。
- 启动台：最近使用列表、应用搜索、文件名/路径搜索、模糊子序列匹配、多关键词。
- 计算器：完整移植原版语法与行为，包括百分比、取余、隐式乘法、全角符号、幂和常用数学函数。
- 键盘操作：`↑/↓` 选择，`Enter` 打开，`Ctrl+Enter` 定位，`Ctrl+Shift+Enter` 管理员启动，`Esc` 隐藏。
- 命令模式：`>设置`、`>重建索引`、`>打开数据目录`、`>隐藏窗口`、`>退出`。
- 设置页：
  - 开机自启动（`HKCU\...\Run`，当前用户，无需管理员）；
  - 呼出快捷键三选一，注册失败自动回滚；
  - **搜索历史**：显示条数，点击“清除搜索历史”立即清空“最近使用”，不使用二次确认框或原生弹窗；
  - 文件搜索范围：添加文件夹（原生目录选择框）、移除、恢复默认，支持本机真实桌面 `F:\桌面` 等重定向目录；
  - 后台重建索引。
- 系统托盘：显示、设置、重建索引、隐藏、退出；左键托盘图标切换显示，右键菜单“退出 QuickFind”直接在托盘事件处理器中结束进程，不依赖窗口是否可见。
- 单实例：重复启动会唤醒已有实例，不会开第二个进程。
- 原生配置兼容：直接读写原版 `%LOCALAPPDATA%\QuickFind\config.xml`，保留已有设置和最近使用记录。

![Rust 版搜索](docs/rust-search.png)

![Rust 版设置](docs/rust-settings.png)

## 与 C# 原版共存

- 配置共用：`%LOCALAPPDATA%\QuickFind\config.xml`
- Rust 索引缓存单独存放：`%LOCALAPPDATA%\QuickFind\index-rust.tsv`，不会破坏原版 `index.tsv`
- 日志：`%LOCALAPPDATA%\QuickFind\quickfind.log`
- 两个版本不要同时常驻：它们会争用同一个全局热键。试用 Rust 版前请先从 C# 版托盘菜单退出。
- 设置环境变量 `QUICKFIND_DATA_DIR` 可把配置、索引、日志切到隔离目录；此模式下不会改注册表开机启动项，适合测试。
- `dist\QuickFind-Rust.exe` 是独立预览版：直接运行不会改写已安装 C# 版的开机启动项。把它安装到 `%LOCALAPPDATA%\Programs\QuickFind-Rust`（或 `...\Programs\QuickFind`），或显式设置 `QUICKFIND_MANAGE_AUTOSTART=1` 后，才由 Rust 版管理开机自启动。

## 构建

需要稳定版 Rust（本机用 Rust 1.101，`x86_64-pc-windows-gnu` 验证）。在工程根目录：

```powershell
cargo build --release -p qf-app
```

产物：

```text
target\release\QuickFind.exe
```

可选：运行 `tools\package.ps1` 执行测试、release 构建并拷贝为 `dist\QuickFind-Rust.exe`。

### GNU 工具链说明

`vendor/windows-link` 和 `vendor/webbrowser` 是两处很小的兼容补丁：本机 GNU 工具链没有可用的 `dlltool` / `libshlwapi.a`，补丁改为链接 Rust 自带的 `libkernel32.a`，并移除了 QuickFind 不使用的 webbrowser `shlwapi` 后端。QuickFind 自己打开 URL 使用的是 `ShellExecuteW`。用 MSVC 工具链时可以按需移除 `Cargo.toml` 里的 `[patch.crates-io]`。

## 架构：为翻译等后续功能预留

```text
QuickFind-Rust/
├─ crates/
│  ├─ qf-core/       纯逻辑：模型、配置、计算器、搜索管线、索引、提供者接口
│  ├─ qf-platform/   Windows 适配：热键、托盘依赖、自启动、Shell、目录、应用目录、单实例
│  └─ qf-app/        原生界面、控制器、事件循环、设置页
├─ vendor/           仅 GNU 构建需要的两处兼容补丁
├─ assets/           内嵌到可执行文件的 logo / 图标
├─ docs/             截图与架构说明
└─ tools/            截图、打包脚本
```

扩展功能（例如翻译）不需要改搜索排序、界面行模型、剪贴板或历史存储：

1. 新建独立 crate，例如 `crates/qf-translate`，依赖 `qf-core`。
2. 实现 `qf_core::QueryProvider`，返回普通的 `Entry` / `ScoredEntry`；需要网络时把 tokio/reqwest、密钥、缓存都封装在 provider 内，`query()` 只读缓存、不阻塞 UI。
3. 在 `QuickFindApp::new` 里把 provider 用 `engine.register_provider(...)` 注册。
4. 翻译设置可以加到设置页，复用 `Config` 和现有卡片/按钮样式；需要新动作时可以扩展 `EntryKind` 或引入动作枚举。
5. `qf-core` 的 `custom_provider_can_plug_into_the_same_pipeline` 测试已经验证第三方提供者能进入同一管线。

详细设计见 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

## 当前边界

- 仅支持 Windows 10/11。
- 应用图标目前用彩色首字母/类型图标，而不是从每个 exe 提取原生图标。
- UWP/Store 应用目录未完全枚举；传统开始菜单、真实桌面/公共桌面快捷方式、App Paths 和系统内置工具已支持，原版历史里的 UWP 最近记录仍可显示。
- 搜索本身不保存输入过的关键字；“搜索历史”沿用原版语义，是空搜索框显示的“最近使用”条目。
- 未自动替换系统里已安装的 C# 版、开始菜单快捷方式与开机启动项。
