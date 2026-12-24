# AE2 for Terraria

一个为 Terraria 增加 ME 网络存储与自动合成的 tModLoader 模组。用物品浏览器查配方、用途和掉落，再把材料存入网络，由终端管理制作队列、库存目标和访问权限。

| 我想做什么 | 从哪里开始 |
| --- | --- |
| 装进游戏 | [下载预览包并安装](#安装与预览) |
| 下一场 Boss 战能做哪些武器和饰品 | [按进度挑装备](AE2ForTerraria/README.md#准备下一场战斗) |
| 查材料缺口、替代品和本世界图鉴 | [从缺料查到工作站](AE2ForTerraria/README.md#从缺料查到工作站) |
| 搭第一套 ME 网络，做出第一把木剑 | [从装盘到取出成品](docs/quickstart.md) |
| 存不进物品，或找不到想做的配方 | [按现象排查](docs/quickstart.md#卡住时从这里查) |
| 编译源码 | [构建步骤](#从源码构建)和[构建清单](AE2ForTerraria/build.txt) |

源码版本以 [build.txt](AE2ForTerraria/build.txt) 为准，已发布的预览包可能早于源码。原创代码采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE)。本项目是独立社区模组。

## 界面

![合成终端与库存目录](docs/images/terminal-0.27.11.png)

![可折叠的获取阶段分组](docs/images/progression-0.27.11.png)

截图来自 0.27.11 的实际 UI 回归，展示终端和获取阶段；不表示当前版本所有内容均在截图中展示。截图中的游戏与其他模组素材归各自权利方，本项目的 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE) 许可仅覆盖原创代码。

## 安装与预览

从 [Releases](https://github.com/S4kuzy0/AE2ForTerraria/releases) 下载已发布的预览包 `.tmod` 与校验值（可能早于当前源码版本）；在 tModLoader 菜单打开实际使用的 `Mods` 文件夹，放入安装包，启用 **AE2 for Terraria** 后重新加载。默认按 **Tab** 打开物品浏览器。

先在模组列表核对已安装版本。公开预览包 **0.27.12** 可以跟随下方的存取和制作练习；游戏内行动指南从 **0.28.0** 提供，聊天命令 `/meguide` 从 **0.28.1** 提供。体验当前源码功能可按本页步骤构建。[入门演示](docs/quickstart.md) · [从源码构建](#从源码构建)

## 主要功能

| 模块 | 功能 |
| --- | --- |
| 物品与怪物查询 | 名称、拼音、模组分类，配方、用途、掉落、套装说明、历史与收藏材料树 |
| ME 存储 | 驱动器、磁盘、存储单元、分区过滤，保留词缀和自定义物品身份 |
| 合成终端 | 同窗存取、制作任务、工作站、缺料分析与保持库存 |
| 网络管理 | 线缆、无线桥接、命名、权限、物品锁定、审计和网络转移 |
| 自动收集 | 掉落收集器、随身磁铁、原版箱子导入和导出 |
| 游戏内行动指南 | 来源操作说明、收藏目标下一步、汇总缺料、制作与存取排查、终端入门 |
| 获取阶段 | 结合已建模的采集、掉落、商店与配方路线分组，可调整个人 Boss 顺序 |

存储总线目前只支持原版箱子系统。未知第三方条件保留未知；特殊合成回调可能仍需手动制作。查询功能尚未完成与 Recipe Browser 的全功能对等验收。旧访问设备为兼容而保留，主要使用合成终端。

从「帮助 → Boss 备战」或 `/meguide boss` 选择对手。点「本阶段装备」按职业找武器或切换到饰品，打开「掉落」还能看已击败 Boss 的战利品。只想看新解锁的配方就切到「仅本阶段」。物品多时，鼠标停在装备列表上滚轮翻页，按住 Shift 每次翻 5 页。

把装备加入目标后，可以[选材料路线、合并缺料、让收集器按量入库](AE2ForTerraria/README.md#从目标到成品)。连接合成终端后点「只看能做」，按当前库存和工作站选装备并制作。

点收藏树上的「下一步」查缺料。需要灾厄的神秘电路、龙蒿矿或起源之簇时，可以直接在游戏里查[地点和门槛](AE2ForTerraria/README.md#灾厄材料怎么找)。打开来源先看常用入口，点「查看全部来源、步骤与限制」再读完整条件。配方组只占一行。打开怪物目录中的「筛选」，可以查看这个世界的图鉴记录。

网络概览会显示网络已用的类别位和空盘提示。选中网络后可以打开终端、改名、管理权限。帮助页显示实际按键，紧凑窗口可滚动阅读全文。

0.28.0 将查询与操作串联：从来源页追查工具和材料，收藏树点“下一步”，终端点制作状态或底部存储状态排查，帮助页点“终端入门”。配方、库存和已登记获取条件读取当前模组数据；无法自动判定的条件保留未知。

0.27.14 加固模组变动后的数据适配：过滤名单和库存目标保留稳定身份，重新加载时重建派生索引，阶段条件读取当前注册的布尔规则。复杂兼容来源按具体路线检查，只暂停无法确认的路线。Wiki、实现依据及边界见[获取来源](docs/acquisition-sources.md)。

## 环境与兼容性

当前源码在实际启用的模组环境做了中英文服务端回归。历史版本另有图形客户端验收，各版本的范围与限制见[维护手册](docs/maintenance.md)。普通更新和内容增减尽量由当前注册数据适配；任意第三方私有接口或复杂规则彻底变化仍可能需要维护，未知规则不会冒充已验证来源。

历史验证环境：Windows、Terraria 1.4.4.9、tModLoader 2026.08.3.0、.NET 8。源码使用 C# 12。Calamity、Fargo、BossChecklist 是可选兼容来源或测试环境组成，不是强制依赖。多人使用须保持模组版本一致；现有测试不能替代所有版本、模组组合与真实双客户端验收。

## 从源码构建

```powershell
git clone https://github.com/S4kuzy0/AE2ForTerraria.git
Set-Location AE2ForTerraria
$env:TML_INSTALL = Read-Host 'tModLoader installation directory'
pwsh -File tools/build.ps1
```

构建工具使用**新建的隔离存档目录**，将包和 SHA-256 清单输出至 `dist/`，不覆盖日常游戏的 Mods 或存档。输出已存在时拒绝覆盖，可指定新的 `-OutputDirectory`。开发者也可执行：

```powershell
dotnet build AE2ForTerraria/AE2ForTerraria.csproj -p:TmlInstall="$env:TML_INSTALL" -p:BuildMod=false
```

这条命令只编译，不安装或生成 `.tmod`。在标准 ModSources 布局下也支持父级 `tModLoader.targets`；无须修改源码写入个人路径。

## 验证与开发

- 本地构建、既有回归 harness 与实机历史边界见 [维护手册](docs/maintenance.md)。
- 开发诊断只在显式 `AE2_*` 开关下启用；输出根可用 `AE2_VALIDATION_ROOT` 指定，默认游戏存档目录下的 `AE2-Validation`。
- `tools/run_client_validation.ps1` 需要显式安装目录，旅程还需调用者自己的世界副本夹具；不会从源码仓库下载世界或承诺全新克隆可复现私人历史场景。
- 提交前运行 `python tools/check_git_upload.py`；它检查 Git 暂存内容，不能替代完整的秘密与历史审计。
- 日常存档、个人配置、提取的游戏资源、验证输出和恢复副本不入库。历史提交不因当前路径清理而自动消失；本轮不重写公共历史。

## 文档

| 文档 | 内容 |
| --- | --- |
| [玩家指南](AE2ForTerraria/README.md) | 设备、操作和容量规则 |
| [入门演示](docs/quickstart.md) | 最小网络与操作示例 |
| [需求与验收](docs/requirements.md) | 功能边界和应满足的行为 |
| [获取来源](docs/acquisition-sources.md) | 获取阶段推导的来源与限制 |
| [设计](docs/design.md) | 数据、网络与模块结构 |
| [维护](docs/maintenance.md) | 构建、测试、历史验证与排错 |
| [项目记忆](docs/project-memory.md) | 已确认决策与接续背景 |

## 许可与第三方

原创代码采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE)。参考图形的来源与版权通知见 [ThirdPartyNotices.txt](AE2ForTerraria/ThirdPartyNotices.txt)，分发时应一并保留。Terraria、tModLoader、其他模组及其素材不因本项目许可而获得额外授权。
