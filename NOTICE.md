# 来源、商标与使用边界

本项目为非官方个人学习、技术研究与存档项目，与 Broadcom、VMware 及其关联公司没有隶属、授权、赞助或背书关系。VMware、Workstation 等名称、软件、界面内容、图标及官方语言资源归各权利人所有。

## 仓库内容与来源

- 仓库内置的 17.6.4 简体中文基底 `catalogs/zh_CN/base/` 来自社区归档 [Kuroba-Sayuki/VMware-Workstation-Chinese-Localization](https://github.com/Kuroba-Sayuki/VMware-Workstation-Chinese-Localization)。上游 README 声明无开源许可证、禁止二次分发、仅供学习与存档。本项目遵照上游的“学习与存档”目的保存和使用，不主张对基底的权利，也不代表上游权利人授权任何商业使用或公开再分发。
- 26H2 的修正、增量译文、资源生成器、安装/升级/恢复脚本为本项目在原基底上的整理与开发；部分增量译文参考了社区翻译记忆后重新校对。
- `tools/tray_patch.py`、`tools/vnetcfg_patch.py`、`tools/vmapputil_patch.py` 及其文本映射用于在构建者本机从已安装的 VMware 原程序生成补丁；仓库不提供 VMware Workstation 完整程序或安装器。
- `installer/languages/ChineseSimplified.isl` 来自 Inno Setup 项目社区简体中文译本（维护者 Zhenghan Yang / Kira），按其许可使用并保留来源说明。
- GitHub Release 保留一个完整 `Setup.exe`，其内包含通过资源提取、翻译和重建得到的界面文字、图标及相关素材，版权归原权利人；安装包为未签名非官方构建。

## 使用目的与声明

本项目仅供个人学习、技术研究及非商业性存档使用，不用于商业销售、付费分发或冒充官方发布。请在拥有合法授权的本地 VMware Workstation 上使用。资源提取或改编自 VMware Workstation，相关版权归 VMware 及其权利人所有。

上述声明说明项目目的，不构成权利人的再分发授权或任何担保，也不能免除使用者应自行承担的合规责任。若权利人认为本仓库或 Release 内容不妥，请通过仓库 Issue 联系，我们会及时核查、停止传播并下架相关内容。

本项目按“现状”提供，不附带明示或默示担保；也未声明采用 Apache 2.0 或其它标准开源许可证。使用者应自行确认当地法律、软件许可及素材使用范围。
