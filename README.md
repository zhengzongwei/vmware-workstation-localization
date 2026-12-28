# VMware Workstation 26H2 简体中文补丁

<sub>
  <img alt="release 26H2" src="https://img.shields.io/badge/release-26H2-2563eb?style=flat">
  <img alt="target VMware Workstation 26H2 Pro" src="https://img.shields.io/badge/target-VMware%20Workstation%2026H2%20Pro-ff7f0e?style=flat">
  <img alt="platform Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4?style=flat">
  <img alt="interface Simplified Chinese" src="https://img.shields.io/badge/%E7%95%8C%E9%9D%A2-%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-f97316?style=flat">
  <img alt="no code signature" src="https://img.shields.io/badge/signature-unsigned%20%C2%B7%20SmartScreen%20warning-6b7280?style=flat">
</sub>

非官方、个人学习用途的 VMware Workstation 26H2（26.5.0 build-25993741）简体中文本地化补丁，与 Broadcom / VMware 及其关联公司没有隶属、授权、赞助或背书关系。详见 [NOTICE.md](NOTICE.md)。

## 下载：只有一个完整安装包

GitHub Release **`26H2`** 仅提供一个文件，不需要另下语言包、补丁或校验附件：

### [下载 VMwareWorkstation26H2-zhCN-Setup.exe](https://github.com/zhengzongwei/vmware-workstation-localization/releases/download/26H2/VMwareWorkstation26H2-zhCN-Setup.exe)

| 项目 | 值 |
|---|---|
| 适用系统 | Windows x64 |
| 适用版本 | VMware Workstation Pro 26H2，26.5.0 build-25993741 |
| 版本 | 26H2.3.0（FileVersion 2.3.0.0） |
| 文件大小 | 6,634,995 字节 |
| SHA-256 | `452adac604561f65b533dd365e2bd1550e00e081ee993a5edee279021a8069f1` |
| 类型 | Inno Setup 6.7.3 标准离线安装包 |
| 签名 | 未做 Authenticode 签名，可能触发 SmartScreen 提示 |

此 Release 不提供 `Patch.exe`、`Wizard.exe` 或单独的 `.sha256` 附件；上述校验值仅用于确认下载的单个安装包。

## 本次更新（v2.3.0）

- **新建虚拟机向导完整汉化**：13 个向导页面模板 + 共享文件夹向导，共 15 个对话框、85 条静态文本，覆盖欢迎/配置类型、安装来源、命名、网络、内存、处理器、控制器、加密、Windows 简易安装、固件与摘要页。
- **自动升级旧汉化**：直接运行新版 Setup 即可覆盖升级，无需卸载旧版。原版备份缺失时自动从安装包内置的固定哈希恢复副本补建备份；修复了旧版升级时 `vmapputil` 缺少备份和 `vmnetcfg` 备份目录未创建导致的失败。
- **版本更新**：Setup 升至 `26H2.3.0`（FileVersion `2.3.0.0`）。
- **完整验证**：真实宿主旧版自动升级成功；沙箱验证三种旧汉化资源在备份全部缺失时仍能自动升级，并在卸载后全部还原。

当前版本与历史版本（v2.2.0 系列、更早期原型）的更新记录见 [CHANGELOG.md](CHANGELOG.md)。

## 安装包里有什么

`Setup.exe` 是完整离线包，包含：

- Workstation 主界面及常规文本的简体中文 `zh_CN` 语言资源（7,055 条）
- 托盘菜单、对话框与悬浮提示中文
- 虚拟网络编辑器中文：标题、菜单、选项、按钮及启动加载提示
- 首选项左侧分类栏中文：工作区、输入、快捷键、显示、USB、更新、反馈、内存、优先级、设备
- 首选项底部按钮中文：确定、取消、帮助
- 新建虚拟机向导全流程中文：欢迎与配置类型、安装来源、命名、网络连接、硬件兼容性、内存、处理器、I/O 控制器、加密范围、Windows 简易安装信息、固件类型、摘要页等 13 个页面模板，并补充共享文件夹向导

安装、卸载和失败回滚包含：

- 安装前检查运行中的虚拟机；存在虚拟机时不强杀进程
- 对原版文件和偏好做备份，再写入本地化资源
- 只设置 `preferences.ini` 的 `pref.locale = "zh_CN"`，保留其他偏好
- 安装异常时自动恢复已改动文件
- 在“已安装的应用”中卸载时恢复原版 `vmware.exe` 相关语言环境、托盘、虚拟网络编辑器 `vmnetcfg.exe` 及首选项资源 `vmapputil.dll`，并清理安装的 `zh_CN` 语言目录
- 支持在旧汉化上直接覆盖升级：自动识别旧汉化，原版备份缺失时从安装包内固定哈希的原版恢复副本补建备份，再更新到最新版资源；无需先卸载或手工恢复

## 使用方法

1. 先正常关闭或挂起所有虚拟机，退出 VMware Workstation 和托盘程序。
2. 下载上面的唯一附件 `VMwareWorkstation26H2-zhCN-Setup.exe`。
3. 核对 SHA-256：`452adac604561f65b533dd365e2bd1550e00e081ee993a5edee279021a8069f1`。
4. 以管理员身份运行安装包，按向导完成安装。
5. 重新打开 Workstation，检查主界面、托盘、**编辑 → 偏好设置/首选项**以及**编辑 → 虚拟网络编辑器**。
6. 如需恢复英文，在“设置 → 应用 → 已安装的应用”卸载“VMware Workstation 26H2 简体中文补丁（非官方）”。

本包仅适用于 VMware Workstation 26H2 build 25993741；其他版本或已被其他程序修改过的安装文件会因版本/哈希不匹配而停止或被拒绝处理。

## 仓库内容

为便于审计与后续维护，GitHub 公开仓库同时保留项目原创的安装器界面、构建脚本和本地修改说明源码。源码仅供阅读；如需下载可直接使用的成品，只需上面 Release 中的单个 `Setup.exe`。本仓库不再自动构建发布其他二进制。

## 免责声明

- 本项目是非官方个人学习作品，与 Broadcom / VMware 无关；VMware、Workstation 等名称和界面资源归其权利人所有。
- 请仅在你自己合法授权安装的 VMware Workstation 上使用；安装包修改本机文件后不再具有原厂签名。
- 本项目按“现状”提供，不附带任何明示或默示担保；是否使用及适用性请自行判断。
