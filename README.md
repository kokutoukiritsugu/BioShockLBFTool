# BioShock LBF Tool & Viewer

《生化奇兵》全系列 **4 个版本通用** 的 `.lbf` 本地化归档 **命令行打包/解包 + 可视化编辑 + Excel CSV 导出导入一体化单文件工具 (`lbf_tool.exe`, .NET Framework 4.8)**。

### 可视化界面 (GUI) 预览

![GUI Preview](docs/gui_preview.png)

### 命令行 (CLI) 预览

![CLI Preview](docs/cli_preview.png)

## 支持的游戏版本（全部 4 个版本自动识别）

工具通过扫描完整归档流自动区分两代二进制结构，读取、解包、编辑保存与重新打包均 **100% 字节级无损兼容**：

| 游戏版本 | 示例文件 | 内部归档格式 |
| :--- | :--- | :--- |
| **BioShock 1**（生化奇兵 1 原版） | `bs1\Localizedint.lbf` | **BS1 / BS1R 格式**：`uint8` 文件名长度 + UTF-16LE 文件名 + `uint32` 字节长度 + 原始文件字节流 |
| **BioShock 1 Remastered**（生化奇兵 1 重制版） | `bs1r\Localizedjpn.lbf` | **BS1 / BS1R 格式**：同上（文本带 `FF FE` UTF-16LE BOM） |
| **BioShock 2**（生化奇兵 2 原版） | `bs2\Localizedint.lbf` | **BS2 / BS2R 格式**：Unreal `FString` 双字段（变长 `FCompactIndex` 字符数 + UTF-16LE，无 BOM，末尾 `\0`） |
| **BioShock 2 Remastered**（生化奇兵 2 重制版） | `bs2r\Localizedjpn.lbf` | **BS2 / BS2R 格式**：同上 |

## 目录结构

```text
BioShockLBFTool/
├── lbf_tool.exe             # CLI + GUI 二合一单文件可执行程序 (内嵌程序图标与 LBF 文件关联图标)
├── lbf_tool_build.bat       # 一键编译脚本（使用系统自带 .NET 4.x csc.exe 输出 lbf_tool.exe）
├── lbf_tool_src/            # 统一源码目录
│   ├── Program.cs           # CLI / GUI 自动分流入口与命令行子命令实现
│   ├── LbfArchive.cs        # BS1/BS1R 与 BS2/BS2R 自动识别、无损读写、目录解包与打包引擎
│   ├── MainForm.cs          # 可视化编辑器窗口（支持表格编辑、目录解包/打包、文件关联、CSV 导入导出）
│   ├── FileAssociation.cs   # Windows .lbf 文件图标关联与取消关联（免管理员权限，写入当前用户 HKCU）
│   ├── JpnParser.cs         # Unreal 本地化键值与结构体数组无损解析器
│   ├── CsvHelper.cs         # UTF-8 BOM Excel CSV 导出与导入
│   ├── TagValidator.cs      # 对照英文 LBF 与标签/占位符/快捷键校验
│   ├── icons/               # 像素风格灯塔程序图标 (app.ico) 与 LBF 文档关联图标 (lbf_file.ico)
│   ├── app.rc / app.res     # Win32 双图标 + Per-Monitor V2 高分屏清单资源
│   └── LbfTool.csproj       # 项目文件
├── docs/                    # README 界面与命令行预览截图
└── README.md
```

## 智能启动逻辑（CLI 与 GUI 合一）

- **资源管理器双击 `lbf_tool.exe`**：直接打开 **可视化编辑器窗口 (GUI)**。
- **将 `.lbf` 文件拖到 `lbf_tool.exe` 图标上**：直接在 **可视化编辑器窗口 (GUI)** 中打开该归档。
- **在 CMD / PowerShell 命令行中无参数运行 `lbf_tool.exe`**：自动在终端输出 **命令行帮助说明**（不会弹出窗口）。
- **在命令行中打开界面**：运行 `lbf_tool.exe gui [input.lbf]`。

## 1. 可视化编辑器模式 (GUI)

- **自动识别版本**：标题栏和底部状态栏实时显示当前归档格式（`[BS1/BS1R]` 或 `[BS2/BS2R]`），保存时自动按原格式无损写回。
- **表头排序与自适应列宽**：点击任意表头可按升序 / 降序 / 原始顺序切换排序（键名与文件名支持自然数字序，如 `[2]` 排在 `[10]` 前；点击「状态」优先置顶异常与已修改项），列宽根据当前内容与窗口宽度自动适配。
- **目录解包 / 从目录打包**：工具栏内置「解包到目录」与「从目录打包」按钮，也可直接把解包后的文件夹拖入窗口打包。
- **结构体数组自动展开（默认开启）**：自动将 UnrealScript 结构体数组 `((text="...",speaker="..."),...)` 展开为 `subtitles[0].text` 等独立行，避免超出 Excel 单元格 32,767 字符上限。
- **统一单行转义显示（避免换行混乱）**：GUI 表格、底部编辑框与命令行 CSV 导入/导出统一采用字面转义符（如换行统一显示为 `\n`、回车为 `\r`），导出 CSV 严格单行一条，在编辑框按回车或粘贴多行文本时也会自动转义为 `\n`。
- **英文对照与标签校验**：支持加载任意版本的 `Localizedint.lbf` 作为对照原文列，并一键校验 `<Mapping=...>`、`<img>`、`%s`/`%d`、`(&Key)` 是否遗漏或多余。
- **Excel CSV 导出 / 导入**：导出为 **UTF-8 BOM** 编码的 `.csv`（Excel 双击无乱码），修改 `Value` 列后可直接拖入窗口或点击「导入 CSV」回写。
- **一键 `.lbf` 文件关联 / 取消关联**：工具栏内置「关联 .lbf」与「取消关联」按钮（免管理员权限），关联后所有 `.lbf` 文件会显示专属像素风格 `LBF` 文档图标（内嵌于单文件 `lbf_tool.exe` 中，无需外挂 `.ico` 文件），双击任意 `.lbf` 即可直接在可视化编辑器中打开。

## 2. 命令行模式 (CLI)

```bat
:: 查看帮助（命令行无参数运行也会自动显示）
lbf_tool.exe --help

:: 列出归档文件清单与自动识别的版本格式
lbf_tool.exe list   bs1\Localizedint.lbf
lbf_tool.exe list   bs1r\Localizedjpn.lbf
lbf_tool.exe list   bs2\Localizedint.lbf
lbf_tool.exe list   bs2r\Localizedjpn.lbf

:: 解包 .lbf 到目录（BS2/BS2R 解包时自动输出带 UTF-16LE BOM 的标准文本文件，方便任意编辑器编辑）
lbf_tool.exe unpack bs2r\Localizedjpn.lbf [output_dir]

:: 将目录打包回 .lbf（自动根据目录内特征文件或目标文件识别 1代/2代 格式；也可加 --bs1 或 --bs2 强制指定）
lbf_tool.exe pack   <input_dir> [output.lbf]
lbf_tool.exe pack   <input_dir> [output.lbf] --bs1
lbf_tool.exe pack   <input_dir> [output.lbf] --bs2

:: 批量导出 / 导入 Excel 友好的 UTF-8 BOM CSV（可选传入英文 ref.lbf 生成对照列）
lbf_tool.exe export-csv bs2r\Localizedjpn.lbf export.csv [bs2\Localizedint.lbf]
lbf_tool.exe import-csv bs2r\Localizedjpn.lbf export.csv Localizedjpn_new.lbf

:: 从命令行打开可视化窗口
lbf_tool.exe gui [bs2r\Localizedjpn.lbf]

:: 关联 / 取消关联系统的 .lbf 文件图标与双击打开
lbf_tool.exe associate
lbf_tool.exe unassociate

:: 单路径快捷模式（传入文件自动解包，传入目录自动打包）
lbf_tool.exe bs2r\Localizedjpn.lbf
lbf_tool.exe bs2r\Localizedjpn
```

## 重新编译

运行根目录下的 `lbf_tool_build.bat`（使用 Windows 系统自带 `.NET Framework 4.x` `csc.exe`，无需额外安装编译环境，直接输出到根目录 `lbf_tool.exe`）。
