# VMware Workstation 26H2 简体中文补丁 — BYO 本地构建

非官方个人学习项目，与 Broadcom / VMware 无关联。详见 [NOTICE.md](NOTICE.md) 与 [完整更新记录 CHANGELOG.md](CHANGELOG.md)。

> **仓库不提供 VMware 原始二进制、安装包、官方语言资源或官方图标。** 想自己构建的人必须合法安装 VMware Workstation 26H2（26.5.0 build-25993741），并自备有权使用的 17.6.4 `zh_CN` 三个基底文件。构建产物留在自己电脑，不要上传到 GitHub。

## 自己本地构建（Bring Your Own Resources）

公平、可复现的流程是从**你自己已安装的原版文件**生成补丁，不需要从本仓库下载任何 VMware 文件。

### 环境

- Windows x64，已合法安装 VMware Workstation Pro 26H2 build-25993741
- Windows PowerShell 5.1+
- Python 3.10+，生成托盘补丁需 `py -m pip install pefile`
- Inno Setup 6.7.3（构建 Setup.exe）

### 准备自有语言基底

把你有权使用的 17.6.4 简体中文基底放入一个本地目录 `D:\my-legal-zh_CN`：

```text
vmware.vmsg
vmui-zh_CN.dll
vmappsdk-zh_CN.dll
```

本仓库不提供这三个文件。它们只复制到被 `.gitignore` 忽略的本地构建路径，切勿提交。

### 一条命令准备并构建

```powershell
git clone https://github.com/zhengzongwei/vmware-workstation-localization.git
cd vmware-workstation-localization
.\tools\prepare_local_build.ps1 `
  -WorkstationDir "C:\Program Files\VMware\VMware Workstation" `
  -BaseDir "D:\my-legal-zh_CN"
```

脚本会：

1. 校验本机安装文件，并把用户自己的原版托盘、`vmnetcfg.exe`、`vmapputil.dll` 备份副本复制到本地构建输入目录；
2. 用 `tools/tray_patch.py` 从用户本机原版托盘生成补丁数据；
3. 用 `tools/vnetcfg_patch.py` 从用户本机原版 `vmnetcfg.exe` 生成语言引导补丁；
4. 用 `tools/vmapputil_patch.py` 从用户本机原版 `vmapputil.dll` 按仓库中的纯文本翻译资源重建汉化 DLL（生成结果哈希应与已验证版本一致）；
5. 复制用户自备基底文件后运行 `build.ps1`、`build-wizard.ps1`、`build-inno.ps1`，在本机 `dist\` 生成 Patch、Wizard、Setup 三个 EXE。

只想准备输入不立即编译：加 `-PrepareOnly`。任何输入缺失或哈希不匹配都会停止，不访问网络下载。

### 仓库提供什么

- 原创 C# 安装器界面与资源更新/备份/恢复引擎
- 原创 PowerShell 安装、升级、回滚、本地构建脚本
- 从本机原版生成三个补丁的 Python 工具
- 本地化资源映射/译文元数据（文本；不含原版二进制）
- 合并后的翻译覆盖层与校验清单（文本）
- Inno Setup 安装框架与中文安装界面消息（附带上游许可说明）

不包含：`vmware.vmsg` 官方基底、VMware DLL/EXE、修改后的 vmapputil.dll 下载、原版恢复副本、打包好的 EXE、官方图标文件、带官方标识的预览图。发布物只有下面一个可用的完整安装包。

## 直接下载（保留一个备用完整包）

若只想使用、不想自行构建，GitHub Release **只保留一个完整 `Setup.exe`**：

[下载 VMwareWorkstation26H2-zhCN-Setup.exe](https://github.com/zhengzongwei/vmware-workstation-localization/releases/download/26H2/VMwareWorkstation26H2-zhCN-Setup.exe)

- 版本：`26H2.3.0` / FileVersion `2.3.0.0`
- 大小：6,634,995 字节
- SHA-256：`452adac604561f65b533dd365e2bd1550e00e081ee993a5edee279021a8069f1`
- Windows x64；仅适用于已安装正版 VMware Workstation 26H2 build 25993741
- 未做 Authenticode 签名

安装包包含主界面、托盘、虚拟网络编辑器、首选项与新建虚拟机向导全部页面的汉化，并支持自动升级旧汉化及卸载恢复原版。构建产物包含第三方界面文字/资源；仅供合法授权用户个人使用，不附带任何明示或默示担保。

## 许可边界

本仓库原创代码与文档未声明采用 Apache 2.0 或其它标准开源许可证。VMware 名称、软件、界面文字、图标及官方资源版权归原权利人；本仓库不授予该等素材的许可。生成的二进制度不得上传到 GitHub、Issues、PR 或任何公共服务。详见 [NOTICE.md](NOTICE.md)。

## 免责声明

本项目仅供个人学习、技术研究与非商业性存档之用。界面文本、语言资源及相关素材提取或改编自 VMware Workstation 安装程序，版权归 VMware 及其权利人所有；请在拥有合法授权的本地 VMware Workstation 上使用。本项目为独立非官方项目，与 Broadcom、VMware 及其关联公司无关，未获其授权、认可或背书，也不提供任何商业用途授权或担保。若权利人认为相关内容不妥，请通过仓库 Issue 联系，我们会及时核查并处理。
