# BioShock LBF Tool & Viewer

BioShock `.lbf` 本地化归档文件的 **打包 / 解包命令行工具 (`lbf_tool.exe`)** 与 **可视化编辑 / Excel CSV 导出导入工具 (`lbf_viewer.exe`, .NET Framework 4.8)**。

## 目录结构

```text
BioShockLBFTool/
├── lbf_tool.exe          # C11 命令行打包/解包/列表工具
├── lbf_viewer.exe        # .NET Framework 4.8 可视化查看编辑 & CSV 导入导出工具
├── Localizedjpn.lbf      # 示例归档文件
├── lbf_tool_src/         # lbf_tool 源码 + build.bat + CMakeLists.txt
└── lbf_viewer_src/       # lbf_viewer 源码 + build.bat + LbfViewer.csproj
```

## 1. `lbf_viewer.exe`（可视化编辑器 + Excel CSV）

- **直接拖入打开**：可将 `Localizedjpn.lbf` 直接拖到 `lbf_viewer.exe` 图标上或窗口内打开。
- **结构体数组自动展开（推荐，默认开启）**：
  - `.jpn` 中包含大量 UnrealScript 结构体数组（例如 `shockgame.jpn` 中的 `subtitles` 单行长达 71,419 字符，超出 Excel 单元格 32,767 字符上限）。
  - 工具会自动将 `((text="...",speaker="..."),...)` 展开为 `subtitles[0].text`、`subtitles[0].speaker` 等独立行，最大单元格长度降至 ~353 字符，且保存回 `.lbf` 时 **100% 无损保留原始语法、BOM 与换行符**。
- **Excel 友好 CSV 导出 / 导入**：
  - 导出为 **UTF-8 BOM** 编码的 `.csv`（列：`File,Section,Key,DupIndex,SubPath,Value`），Excel 双击打开无乱码。
  - 在 Excel 中直接修改 `Value` 列并保存后，拖入 `lbf_viewer.exe` 窗口或点击「导入 CSV」即可批量回写，再点击「保存 LBF」生成新的 `.lbf`。
- **可选命令行批量模式**：
  ```bat
  lbf_viewer.exe --export-csv Localizedjpn.lbf export.csv
  lbf_viewer.exe --import-csv Localizedjpn.lbf export.csv Localizedjpn_new.lbf
  ```
- **重新编译**：运行 `lbf_viewer_src\build.bat`（使用 Windows 自带 .NET 4.x `csc.exe`，输出到根目录 `lbf_viewer.exe`）。

## 2. `lbf_tool.exe`（命令行打包 / 解包器）

```bat
lbf_tool.exe list   Localizedjpn.lbf
lbf_tool.exe unpack Localizedjpn.lbf [output_dir]
lbf_tool.exe pack   <input_dir> [output.lbf]

:: 单参数自动模式（拖入 .lbf 自动解包，拖入文件夹自动打包）
lbf_tool.exe Localizedjpn.lbf
lbf_tool.exe Localizedjpn
```

- **重新编译**：运行 `lbf_tool_src\build.bat`（输出到根目录 `lbf_tool.exe`）。
