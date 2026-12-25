# VMware Workstation Localization — 源码与本地构建指南

<sub>
  <img alt="scope source only, local build" src="https://img.shields.io/badge/scope-source--only%20%C2%B7%20local%20build-6b7280?style=flat">
  <img alt="target VMware Workstation 26H2 Pro" src="https://img.shields.io/badge/target-VMware%20Workstation%2026H2%20Pro-ff7f0e?style=flat">
  <img alt="platform Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4?style=flat">
  <img alt="interface Simplified Chinese" src="https://img.shields.io/badge/%E7%95%8C%E9%9D%A2-%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-f97316?style=flat">
  <img alt="binaries not provided" src="https://img.shields.io/badge/binaries-not%20provided-dc2626?style=flat">
  <img alt="license custom, see NOTICE" src="https://img.shields.io/badge/License-Custom%20%C2%B7%20See%20NOTICE-6b7280?style=flat">
</sub>

> **重要：本 GitHub 仓库只提供源代码、修改思路和本地构建说明，不提供任何二进制。**
>
> **为了规避版权与商标风险，Release、安装包、EXE、DLL、官方图标、译文数据和补丁载荷均不在此仓库发布。需要使用的朋友必须合法持有 VMware Workstation 26H2，并在自己的电脑上自行构建。**

本项目是非官方、个人学习用途的本地化实验，与 Broadcom / VMware 及其关联公司没有隶属、授权、赞助或背书关系。VMware、Workstation 等名称是其各自权利人的商标。详见 [NOTICE.md](NOTICE.md)。

## 此仓库提供什么、不提供什么

| 提供 | 不提供 |
|---|---|
| 原创的原生安装器 C# 源码 | 任何 `.exe`、`.dll`、安装包或已编译产物 |
| 原创的安装、备份、回滚与构建脚本 | VMware 安装包、修改版 DLL、官方语言文件 |
| 本地资源生成/提取辅助代码 | 官方 Logo、图标、截图或品牌图片 |
| 各本地化模块的修改位置和步骤 | 补丁 JSON、完整译文目录、资源载荷 |

本仓库**没有 Release、没有 Actions Artifacts、没有 CI 自动发布**。GitHub 仅用于阅读代码与了解如何在自己机器上构建；不要把生成的二进制、提取出的官方资源或译文包上传到 Issues、PR、GitHub Release 或本仓库历史中。

## 已完成的本地化内容（修改思路）

以下说明对应 VMware Workstation **26.5.0 build-25993741（26H2）**。所有替换都先验证原版文件哈希，再对副本操作；正式使用必须保留原版备份和恢复路径。

| 模块 | 原始问题 | 修改方法 |
|---|---|---|
| 主界面/常规文本 | 26H2 缺少 `zh_CN` 目录 | 在本地用自己合法取得的语言资源与自行翻译的覆盖词条生成 `messages\zh_CN\vmware.vmsg`，安装到 `messages\zh_CN`，并把 `preferences.ini` 的 `pref.locale` 设为 `zh_CN` |
| 托盘菜单/提示 | `vmware-tray.exe` 文本不读 `vmware.vmsg` | 用 `tools` 中自有的资源重建逻辑，从本机原版托盘提取英文菜单/对话框/字符串表，替换为自有译文后写回为本地补丁；安装时 `UpdateResource`，卸载时恢复 |
| 虚拟网络编辑器 | `vmnetcfg.exe` 按 Windows 用户语言选资源，忽略 `pref.locale` | 在用户自己机器的原版 exe 副本上定位语言初始化调用，加入语言引导跳板使其选择 `zh_CN`；已有 `zh_CN` 目录即可显示自有译文。只保存原版/补丁后的固定哈希，不随仓库分发程序 |
| 首选项分类栏与按钮 | 文本位于 `vmapputil.dll` 的 `RT_STRING` 与 `RT_DIALOG` 资源，不在 vmsg | 用 Win32 `UpdateResource` 在本地重建 `RT_STRING` 资源块，把分类标题换为中文；另重建 `RT_DIALOG` 按钮文字为“确定/取消/帮助”。安装时备份替换，卸载时仅按哈希恢复原版 |

### 备份与回滚原则

- 所有修改只作用于**本机已安装的合法副本**，原版文件先复制到 `%LOCALAPPDATA%\vmware-workstation-localization\backups\`。
- 安装前检查运行中的虚拟机；有虚拟机运行时不强杀进程。
- 写入前验证原版或已补丁版本的 SHA-256；未知版本、第三方修改版应中止，不能套用固定偏移或固定载荷。
- 任一模块失败时恢复之前已改动的模块；卸载时按备份恢复并删除备份。
- 修改后的文件不再具有厂商数字签名，不要将其当作官方发布物。

## 如何在自己的电脑上本地构建

### 1. 环境

- Windows x64，已合法安装并授权 **VMware Workstation Pro 26H2（26.5.0 build-25993741）**
- Windows PowerShell 5.1+；原生界面由系统自带 .NET Framework 4.x `csc.exe` 编译
- Python 3.10+（仅构建期使用）
- Inno Setup 6.7.3（可选，仅构建 Setup 安装包）
- 若使用自有资源生成脚本，按脚本顶部说明自行安装其构建期依赖（如 `pefile`、Pillow）

### 2. 准备仅属于你本地的输入

**这些文件被有意排除在 GitHub 之外，README 不提供下载，也不提供生成后的数据。** 你需要自行准备或从你合法控制的私有副本带入本地工作目录；它们应被 `.gitignore` 忽略，绝不能提交或上传：

| 路径（本地） | 内容与来源 |
|---|---|
| `catalogs\zh_CN\base.json`、`catalogs\zh_CN\26H2\manifest.json` | 本地词条清单与合并校验信息；由你根据自有合法资源建立 |
| `catalogs\zh_CN\26H2\overrides.vmsg`、`increment.vmsg`、`keys.txt` | 你自行翻译/校对的覆盖词条和键顺序 |
| 本机 `messages\zh_CN` 的基底语言文件 | 只从你合法持有的资源准备，不随仓库提供 |
| `patches\...` 下的补丁 JSON / 载荷 | 从你自己的原版程序于本地生成、只供本机使用 |
| `.work\icons\*` | 本地图标/侧栏；可运行下面的本地提取脚本从自己的安装生成，或换用你有权使用的原创素材 |
| `installer\languages\ChineseSimplified.isl` | 从你本地已安装的 Inno Setup 或你有权使用的来源取得；不随本仓库提供 |

目录结构以 [build.ps1](build.ps1)、[build-wizard.ps1](build-wizard.ps1)、[build-inno.ps1](build-inno.ps1) 和 [installer/VMwareWorkstation26H2-zhCN.iss](installer/VMwareWorkstation26H2-zhCN.iss) 为准。这个公开快照缺少上述私有输入和数据生成器（如托盘/编辑器补丁生成器），**因此单独克隆它不能直接产出完整安装器**；它是源码参考，完整本地工作副本应仅保存在你自己的受控环境。

### 3. 本地构建命令

在你自己的私有工作副本中补齐本地输入后，从仓库根目录运行：

```powershell
# 仅从本机安装提取图标素材到 .work\icons（需要本机已安装合法的 Workstation）
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\extract_vmware_icon.ps1 -OutDir .work\icons
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\make_setup_sidebar.ps1

# 原生一键版与向导版（输出到被忽略的 dist\）
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-wizard.ps1

# Inno Setup 离线安装包
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-inno.ps1 -KeysFile .\catalogs\zh_CN\26H2\keys.txt
```

构建成功后在本地 `dist\` 生成 EXE 与 `.sha256`。它们仅限你本机测试，不应上传到 GitHub。本仓库不提供任何预编译文件，也不保证不同时间、机器、依赖版本构建出的哈希相同。

### 4. 在自己机器上测试

1. 关闭并挂起所有虚拟机，退出 Workstation 和托盘；不要在虚拟机运行时强制结束进程。
2. 备份你本机的原版文件与 `preferences.ini`，仅使用自己构建的产物进行安装。
3. 验收：主界面/首选项应为简体中文；帮助菜单中的虚拟网络编辑器应为简体中文；托盘菜单为中文；卸载后原版哈希恢复。
4. 若你的版本不是 26.5.0 build-25993741，或本机文件已被第三方修改过哈希，应停止使用固定补丁，重新分析你自己的版本。
5. 不要把生成的修改版 VMware 文件、提取出的译文/图标或整包安装器分享给他人。

## 仓库源码结构

| 路径 | 用途 |
|---|---|
| `src/InstallerApp/` | 原生安装器 UI 与备份/回滚引擎源码 |
| `src/InstallerWizard/` | 原生向导界面源码 |
| `build.ps1` / `build-wizard.ps1` / `build-inno.ps1` | 本地构建入口，仅生成到你自己的 `dist\` |
| `installer/prefs-locale.ps1` | 只修改本机 `preferences.ini` 的 `pref.locale` |
| `installer/patch-*.ps1` | 固定哈希校验、临时文件、备份恢复的本地辅助脚本 |
| `installer/VMwareWorkstation26H2-zhCN.iss` | Inno Setup 安装/卸载框架（引用的私有载荷不在本仓库） |
| `tools/extract_vmware_icon.ps1`、`tools/make_setup_sidebar.ps1` | 本地素材准备工具，输出到被忽略的 `.work\icons\` |
| `tools/check_catalog.py` | 词条格式与合并校验参考实现，不含任何译文 |
| `NOTICE.md` | 来源、商标、版权与使用边界 |

## 版权、商标与使用边界

- VMware 的软件、界面文本、图标、商标及官方语言资源归其权利人所有。本仓库只包含项目作者原创的代码与说明，不包含、不授权、不提供任何厂商素材。
- 不得将本仓库用于再分发 VMware 软件或其衍生资源；是否允许修改或公开任何本地化成果取决于你所在地法律及你与权利人的协议。
- 本项目不提供绕过许可、激活、数字签名、访问控制或技术保护措施的方法，也不提供任何软件下载。
- 本仓库源码按“现状”提供，不附带明示或默示担保，未声明采用 Apache 2.0 或其它标准开源许可证。详见 [NOTICE.md](NOTICE.md)。
