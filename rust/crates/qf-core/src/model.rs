use std::path::Path;

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum EntryKind {
    Application,
    File,
    Folder,
    Command,
    Web,
    Calculator,
}

impl EntryKind {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::Application => "Application",
            Self::File => "File",
            Self::Folder => "Folder",
            Self::Command => "Command",
            Self::Web => "Web",
            Self::Calculator => "Calculator",
        }
    }

    pub fn parse(value: &str) -> Self {
        match value.to_ascii_lowercase().as_str() {
            "application" => Self::Application,
            "folder" => Self::Folder,
            "command" => Self::Command,
            "web" => Self::Web,
            "calculator" => Self::Calculator,
            _ => Self::File,
        }
    }

    /// Display label for the pill on the right of a result row.
    pub fn type_label(self) -> &'static str {
        match self {
            Self::Application => "应用",
            Self::File => "文件",
            Self::Folder => "文件夹",
            Self::Command => "命令",
            Self::Web => "链接",
            Self::Calculator => "计算",
        }
    }
}

/// One searchable item. Built-in apps/files and extensible query providers all
/// produce this same value, so adding a translation provider does not require
/// touching the ranking engine or the renderer.
#[derive(Clone, Debug)]
pub struct Entry {
    pub name: String,
    pub path: String,
    pub kind: EntryKind,
    pub keywords: String,
    pub target: String,
    pub launch_path: String,
    pub command_id: String,
    pub is_uwp: bool,
    pub origin: String,
    pub expression: String,
    pub result_text: String,
    /// Stable id of the provider that produced this entry. Empty for built-ins.
    pub provider: String,
}

impl Entry {
    pub fn new(name: impl Into<String>, path: impl Into<String>, kind: EntryKind) -> Self {
        let path = path.into();
        Self {
            name: name.into(),
            launch_path: path.clone(),
            path,
            kind,
            keywords: String::new(),
            target: String::new(),
            command_id: String::new(),
            is_uwp: false,
            origin: String::new(),
            expression: String::new(),
            result_text: String::new(),
            provider: String::new(),
        }
    }

    pub fn with_keywords(mut self, keywords: impl Into<String>) -> Self {
        self.keywords = keywords.into();
        self
    }

    pub fn with_origin(mut self, origin: impl Into<String>) -> Self {
        self.origin = origin.into();
        self
    }

    pub fn with_provider(mut self, provider: impl Into<String>) -> Self {
        self.provider = provider.into();
        self
    }

    pub fn can_run_as_admin(&self) -> bool {
        if self.is_uwp {
            return false;
        }
        match self.kind {
            EntryKind::Application => !self.launch_path.is_empty() || !self.path.is_empty(),
            EntryKind::File => {
                let ext = Path::new(&self.path)
                    .extension()
                    .and_then(|x| x.to_str())
                    .unwrap_or("")
                    .to_ascii_lowercase();
                matches!(ext.as_str(), "exe" | "bat" | "cmd" | "msi" | "com")
            }
            _ => false,
        }
    }

    pub fn has_location(&self) -> bool {
        !matches!(
            self.kind,
            EntryKind::Command | EntryKind::Calculator | EntryKind::Web
        ) && !self.is_uwp
            && !self.path.is_empty()
    }

    pub fn subtitle(&self) -> String {
        match self.kind {
            EntryKind::Application => {
                if self.is_uwp {
                    "Windows 应用".to_string()
                } else if !self.target.is_empty() {
                    self.target.clone()
                } else {
                    "应用程序".to_string()
                }
            }
            EntryKind::Command => command_description(&self.command_id).to_string(),
            EntryKind::Calculator => {
                format!("{}   ·   Enter 复制结果", self.expression)
            }
            EntryKind::Web => "在默认浏览器中打开".to_string(),
            EntryKind::Folder => self.path.clone(),
            EntryKind::File => Path::new(&self.path)
                .parent()
                .and_then(|p| p.to_str())
                .map(|s| s.to_string())
                .unwrap_or_else(|| self.path.clone()),
        }
    }
}

fn command_description(id: &str) -> &'static str {
    match id {
        "settings" => "打开 QuickFind 设置",
        "rebuild" => "重新扫描文件索引并刷新应用列表",
        "data" => "打开配置与索引所在文件夹",
        "hide" => "隐藏 QuickFind 搜索窗口",
        "quit" => "退出 QuickFind",
        _ => "QuickFind 命令",
    }
}
