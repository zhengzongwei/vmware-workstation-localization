# VMware Workstation 26H2 简体中文补丁

非官方个人学习、技术研究与存档项目，与 Broadcom / VMware 无关联。详见 [NOTICE.md](NOTICE.md) 与 [完整更新记录 CHANGELOG.md](CHANGELOG.md)。

> 仅供个人学习、研究和非商业存档使用；界面文本、语言资源及相关素材提取或改编自 VMware Workstation，版权归 VMware 及其权利人。请在拥有合法授权的本地 VMware Workstation 上使用。

## 本地构建：只需自己已安装的 VMware，不需要另找语言包

仓库已内置 17.6.4 `zh_CN` 三份基底，以及本项目在原基底上校对的 26H2 译文覆盖和增量。克隆本仓库后，不需要下载第三方语言包，也不需要 `-BaseDir`；只需在本机合法安装 VMware Workstation 26H2（26.5.0 build-25993741）。

### 环境

- Windows x64，本机已安装 VMware Workstation 26H2 build-25993741
- Windows PowerShell 5.1+
- Python 3.10+，托盘补丁生成需 `py -m pip install pefile`
- Inno Setup 6.7.3（构建 Setup.exe）
- .NET Framework 4.x 自带 `csc.exe`（构建原生 Patch/Wizard）

### 一条命令生成本地包

```powershell
git clone https://github.com/zhengzongwei/vmware-workstation-localization.git
cd vmware-workstation-localization
.\tools\prepare_local_build.ps1 -WorkstationDir "C:\Program Files\VMware\VMware Workstation"
```

脚本全部在本机执行，不下载语言资源，并会：

1. 校验本机安装文件，备份原版托盘、`vmnetcfg.exe`、`vmapputil.dll` 到本地构建输入目录；
2. 用 `tools/tray_patch.py` 从用户本机原版托盘生成补丁数据；
3. 用 `tools/vnetcfg_patch.py` 从用户本机原版 `vmnetcfg.exe` 生成补丁数据；
4. 用 `tools/vmapputil_patch.py` 从用户本机原版 `vmapputil.dll` 按仓库文本资源重建汉化 DLL；
5. 使用仓库内置的 `catalogs/zh_CN/base/` 与覆盖层，运行 `build.ps1`、`build-wizard.ps1`、`build-inno.ps1`，在本地 `dist\` 生成 Patch、Wizard、Setup 三个 EXE。

只需准备输入不编译：加 `-PrepareOnly`。如果本机版本不是 26H2 build 25993741 或原版文件哈希不匹配，脚本会停止。构建输出仅留本机，不要上传 GitHub。也可用 `-BaseDir <dir>` 改用自己准备的另一份基底文件。

### 仓库包含什么

- 三份 17.6.4 `zh_CN` 基底：`catalogs/zh_CN/base/vmware.vmsg`、`vmui-zh_CN.dll`、`vmappsdk-zh_CN.dll`
- 26H2 翻译覆盖、增量、键清单与校验元数据（纯文本）
- 原创 C# 安装器界面与资源更新/备份/恢复引擎
- 原创 PowerShell 安装、升级、回滚、本地构建脚本
- 从本机原版生成补丁的 Python 工具及 `tools/data/vmapputil-resources.json` 翻译映射
- Inno Setup 安装框架与中文安装界面消息

不包含 VMware Workstation 原程序安装器、`vmware.exe` 等完整程序或已打包原生二进制载荷；“生成补丁所需的原始文件”来自构建者自己已安装的合法 Workstation。

## 直接使用：一个完整安装包

如果不想本地构建，Release 只保留一个完整 `Setup.exe`：

[下载 VMwareWorkstation26H2-zhCN-Setup.exe](https://github.com/zhengzongwei/vmware-workstation-localization/releases/download/26H2/VMwareWorkstation26H2-zhCN-Setup.exe)

- 版本：`26H2.3.0` / FileVersion `2.3.0.0`
- 大小：6,634,995 字节
- SHA-256：`452adac604561f65b533dd365e2bd1550e00e081ee993a5edee279021a8069f1`
- Windows x64；仅适用于已安装的 VMware Workstation 26H2 build 25993741
- 未做 Authenticode 签名，SmartScreen 可能提示未知发布者

安装包包含主界面、托盘、虚拟网络编辑器、首选项与新建虚拟机向导全部页面的汉化，并支持旧汉化自动升级、缺失备份恢复、失败回滚及卸载恢复原版。

## 许可与免责声明

本仓库原创代码与文档未声明采用 Apache 2.0 或其它标准开源许可证。第三方界面文本、语言资源和商标归其权利人，仓库中的基底与译文仅供学习、研究和存档使用，不构成权利人的再分发授权。请自行确认当地法律与许可范围；如权利人提出异议，请通过 Issue 联系并及时下架相关内容。详见 [NOTICE.md](NOTICE.md)。
