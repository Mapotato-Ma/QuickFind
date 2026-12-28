# QuickFind Rust 架构

## 设计目标

1. **原生、可离线**：Rust + egui/eframe + Win32，无 .NET、WebView 或常驻浏览器进程。
2. **核心与平台分离**：`qf-core` 不引用 Win32 或 egui，可以单测，也可以将来复用到其他前端。
3. **为功能扩展留入口**：翻译不是特例焊死在搜索里，而是和计算器、命令、应用、文件一样，成为结果提供者。
4. **保留用户数据**：继续使用原版 `config.xml`；新实现的数据文件单独命名，方便回退。

## Crate 职责

### `qf-core`

| 模块 | 职责 |
| --- | --- |
| `model.rs` | `Entry`、`EntryKind`、展示副标题、管理员启动资格 |
| `config.rs` | XML 配置读写、最近使用去重/清除、`QUICKFIND_DATA_DIR`、日志 |
| `calculator.rs` | 递归下降表达式解析与结果格式化 |
| `search.rs` | `QueryProvider` 扩展点、`SearchEngine`、命令与计算器内置提供者、打分排序 |
| `index.rs` | 后台文件扫描、缓存、取消旧任务、进度事件 |

`SearchEngine` 持有三类结果来源：

```text
apps[] ─┐
files[] ─┼─> 统一打分/排序 ─> Vec<Entry> ─> Launcher UI
providers: dyn QueryProvider ─┘
```

内置提供者：

- `CommandProvider`：`>` 命令模式。
- `CalculatorProvider`：不联网、即时返回。

未来提供者（均在 `qf-core` 之外）：

- `qf-translate`：划词/输入翻译、剪贴板翻译、多引擎切换。
- `qf-ai`：本地/远程模型问答、改写。
- `qf-clipboard`：剪贴板搜索。
- `qf-window`：窗口切换。

### `qf-platform`

- `hotkey.rs`：独立消息线程调用 `RegisterHotKey`，通过 channel 发 `HotkeyEvent::Pressed` 给 UI。
- `catalog.rs`：扫描用户/公共开始菜单、真实桌面/公共桌面快捷方式、App Paths、内置工具；通过 `User Shell Folders` 尊重重定向桌面。
- `instance.rs`：命名互斥体 + 事件，单实例并唤醒已有窗口。
- `autostart.rs`：当前用户 Run 项；测试隔离目录、`target/` 或 `dist/` 预览副本自动跳过注册表，只有已安装到当前用户 Programs 下或显式设置 `QUICKFIND_MANAGE_AUTOSTART=1` 才接管启动项，避免预览版悄悄改写原版设置。
- `native.rs`：`ShellExecuteW`、管理员 `runas`、定位文件、原生目录选择框、本地时间。清理历史和错误提示均不使用 `MessageBox`。

### `qf-app`

- `main.rs`：参数、窗口创建、内嵌图标。
- `app.rs`：控制器/状态机、事件轮询、历史、搜索、打开条目、设置保存及回滚。
- `ui.rs`：启动台与设置页绘制、键盘/鼠标交互。
- `theme.rs`：颜色、字体（Microsoft YaHei UI + Segoe MDL2 Assets）、圆角卡片。

“清除搜索历史”是 egui 设置卡片中的普通按钮，点击后立即清空并写盘，没有二次确认或任何原生弹窗。失败信息显示在设置页底部的一行内联状态文本；启动台错误显示在底部状态栏。只有“添加文件夹”需要系统目录选择器，而且它从下一次事件循环帧打开，避免鼠标松开事件被吞掉。

### 托盘隐藏与后台事件唤醒

eframe/winit 在窗口被 `ViewportCommand::Visible(false)` 真正隐藏后会停止调用 `App::update`。仅靠 `request_repaint_after` 无法恢复轮询，因此热键、托盘菜单或二次启动的事件虽已到达后台线程，UI 也不会处理。Rust 版采用两层机制避免这个问题：

1. **离屏驻留**：隐藏到托盘时不再把 viewport 标记为不可见，而是移到 `(-32000, -32000)` 的屏幕外位置；呼出时移回鼠标所在显示器并聚焦。窗口始终保留 `WS_EX_TOOLWINDOW`（不占任务栏/Alt+Tab）。
2. **事件驱动唤醒**：`QuickFind.UIWake` 线程阻塞等待内部 channel，收到信号才调用 `egui::Context::request_repaint()`。全局热键线程、托盘菜单事件处理器、托盘左键处理器、第二实例的 Win32 事件等待线程都会先投递事件再唤醒该线程。隐藏空闲时不会持续忙轮询（实测约 1–3% 单核）。
3. **托盘退出不绕 UI**：`muda::MenuEvent` 处理器收到 `quit` 后先写日志并直接调用 `std::process::exit(0)`，不等待离屏窗口的下一帧，也不依赖 `ViewportCommand::Close` 是否送达。配置与索引都在变更时即时持久化，因此不会丢失设置。

对应验证：在隔离数据目录中真实发送 `Alt + Space` 完成“隐藏 → 呼出 → 再隐藏”，二次启动能唤醒已隐藏实例，`>退出` 能让事件循环结束时进程以 0 退出。

## 翻译功能怎样接入

建议新增 `crates/qf-translate`，只依赖 `qf-core` 和网络/缓存库：

```rust
use qf_core::search::{ProviderContext, QueryProvider, ScoredEntry};
use qf_core::{Entry, EntryKind};

pub struct TranslateProvider {
    cache: /* 自己的异步结果缓存，例如 DashMap<RwLock<...>> */,
}

impl QueryProvider for TranslateProvider {
    fn id(&self) -> &'static str { "translate" }

    fn query(&self, query: &str, _command: bool, _ctx: &ProviderContext<'_>) -> Vec<ScoredEntry> {
        let Some((source, text)) = parse_translate_command(query) else { return Vec::new() };
        // 只读缓存；未命中时把请求交给 provider 自己拥有的后台 worker。
        // 后续帧命中缓存后返回普通 Entry，即可复用选中/回车/复制/历史。
        self.cache.lookup(source, text).into_iter().map(|row| {
            let mut entry = Entry::new(row.translated, "translate://result", EntryKind::Web)
                .with_keywords("翻译 translate")
                .with_provider(self.id());
            entry.result_text = row.translated;
            ScoredEntry::new(entry, 1_500_000)
        }).collect()
    }
}

fn parse_translate_command(_query: &str) -> Option<(Option<&'static str>, &str)> {
    // 示例占位：真实语法由翻译功能定义，如 "tr: hello"。
    None
}
```

注册位置在 `crates/qf-app/src/app.rs` 创建 `SearchEngine` 之后：

```rust
engine.register_provider(Box::new(qf_translate::TranslateProvider::new(/* config, runtime */)));
```

### 异步功能的约束

- `QueryProvider::query` 必须快速、非阻塞；网络请求在 provider 自己的后台运行时执行，结果写入线程安全缓存。
- provider 准备好新结果后应通知 UI 重绘；当前 `QuickFindApp` 每 33ms 在可见时轮询事件，隐藏时 100ms；后续可为 provider 增加 `EventSender`/waker 让刷新即时化。
- API key 等秘密不要写进 `config.xml`；应使用 Windows Credential Manager / DPAPI 或专门的秘密存储。
- 翻译结果若需要“复制译文”动作，可扩展 `EntryKind` 或在 `Entry` 增加通用 `action`；不要绕开 `Entry` 直接操作 UI。
- 设置页可以按新卡片添加翻译引擎、源语言/目标语言；底部保存事务式应用思路同样适用，保存失败时回滚。

## 数据流：一次打开应用

1. egui 文本变化 → `QuickFindApp::refresh_results`。
2. `SearchEngine::query` 合并应用、文件、内置提供者、注册的扩展提供者。
3. 结果行只依赖 `Entry`；选中后 `execute_entry`。
4. `EntryKind::Application` 等 → `config.add_recent` → 保存 XML → 隐藏窗口 → `ShellExecuteW`。
5. 下次空搜索框读取最近记录；若用户清空历史，则配置 `Recent` 为空，界面回到 QuickFind 空白引导页。

## 测试策略

- `qf-core` 单元测试：计算器全语法、XML 往返与转义、历史去重/清除、搜索排序、第三方 provider 注入、文件索引缓存往返。
- `QuickFind.exe --selftest <log>`：打包后二进制冒烟测试。
- 隔离 UI 测试：`QUICKFIND_DATA_DIR=target\ui-v2`，使用合成历史；验证最近列表、搜索/计算、设置、单次点击清空历史且不产生第二个弹窗。
- `tools/capture-window.ps1`：对原生窗口截图做视觉检查。
