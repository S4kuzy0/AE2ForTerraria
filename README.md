# AE2 for Terraria

**简体中文** · [English](README.en.md)

在 Terraria 里按 **Tab** 查一把武器的配方、掉落和用途。搭好 ME 网络后，可以把材料存进同一份库存，交给合成终端排队制作，还能让收集器只收缺少的材料。

**[下载 0.27.12 预览包](https://github.com/S4kuzy0/AE2ForTerraria/releases/tag/v0.27.12)** · [搭第一套网络](docs/quickstart.md) · [玩家指南](AE2ForTerraria/README.md) · [构建当前源码](#从源码构建)

![ME 合成终端的库存目录与制作界面](docs/images/terminal-0.27.11.png)

## 安装与预览

这是一个独立的 tModLoader 社区模组。公开预览包与开发中的源码有版本差异，安装后请先在模组列表里确认版本。

| 版本 | 可以从哪里开始 |
| --- | --- |
| [公开预览包 0.27.12](https://github.com/S4kuzy0/AE2ForTerraria/releases/download/v0.27.12/AE2ForTerraria-0.27.12.tmod) | 查配方、装盘、存取物品、用合成终端做木剑 |
| [当前源码 0.29.7](AE2ForTerraria/build.txt) | 从源码构建后可使用 Boss 备战、合并采集清单和游戏内行动指南。指南从 0.28.0 提供，聊天命令 `/meguide` 从 0.28.1 提供 |

下载 `.tmod` 后对照 [SHA-256 清单](https://github.com/S4kuzy0/AE2ForTerraria/releases/download/v0.27.12/SHA256SUMS.txt)核验文件。在 tModLoader 菜单打开当前使用的 `Mods` 文件夹，把包放进去，启用 **AE2 for Terraria** 并重新加载。多人游戏请保持模组版本一致。

## 先做一把木剑

1. 进世界按 **Tab**，依次查「ME 磁盘驱动器」「ME 存储磁盘（32 类）」和「ME 合成终端」。按游戏里显示的配方做好三件设备，再备一张工作台和一叠木材。
2. 将驱动器与终端贴边放置，或用连续的 ME 网络线缆连接。右键驱动器插入磁盘。**物品保存在驱动器里，磁盘提供容量。**
3. 右键打开终端，按住 **Shift** 左键点背包里的木材。看到目录显示数量后，把工作台放进目录底部的工作站槽。
4. 选择「已储存/可合成」，搜「木剑」，指向图标按 **R**。将数量设为 1，点合成。任务完成后回到目录，左键取出木剑。

搜不到木剑时，先看工作台是否已经装进槽位。存不进材料时，用 **O** 查看网络连接、类别位和权限。更多情况见[按现象排查](docs/quickstart.md#卡住时从这里查)和[磁盘容量规则](AE2ForTerraria/README.md#当前磁盘容量)。

## 准备下一场 Boss 战

以下操作对应当前源码。输入 `/meguide boss` 或打开「帮助 → Boss 备战」，选择对手，再按职业或饰品查看「本阶段装备」。要找新解锁的配方，切到「仅本阶段」。要查已击败 Boss 的战利品，打开「掉落」。

![物品浏览器按获取阶段分组，可折叠查看各阶段物品](docs/images/progression-0.27.11.png)

两张截图均来自 0.27.11 的客户端，展示终端与阶段分组，后续版本的控件可能不同。

| 眼下要解决的问题 | 游戏内操作 |
| --- | --- |
| 哪件装备现在就能做 | 打开已连接的合成终端，在[备战页](AE2ForTerraria/README.md#准备下一场战斗)选「只看能做」，按库存、工作站和配方条件筛选 |
| 缺一件材料，去哪找 | **Alt + 左键** 收藏目标，点收藏树的「下一步」追到[工具、替代材料和工作站](AE2ForTerraria/README.md#从缺料查到工作站)。可直接查看[灾厄材料示例](AE2ForTerraria/README.md#灾厄材料怎么找) |
| 几件装备需要相同材料 | 在「材料路线」选好配方，[合并采集清单](AE2ForTerraria/README.md#从目标到成品)会扣除可读取的库存。管理者可让掉落收集器按缺口入库，收齐后设备待命 |
| 制作后还要持续补货 | 在[合成终端](AE2ForTerraria/README.md#开始自动合成)查看任务队列、设置库存目标。批量存入时会保护收藏物品 |
| 需要跨区域共享库存 | 用线缆或无线桥接连接设备，在[网络概览](AE2ForTerraria/README.md#查看网络状态)选中网络后可改名、查看权限或在网络间转移物品 |

物品可按名称、拼音或模组查询。怪物目录的「筛选」可查本世界的图鉴记录。获取阶段依据已登记的采集、掉落、商店与配方路线推导，支持调整个人 Boss 顺序。未能判断的第三方条件会保留为未知，具体范围见[获取来源](docs/acquisition-sources.md)。

存储总线目前只接入原版箱子系统。含特殊回调的合成可能需要手工完成。旧 ME 访问终端保留兼容，新网络用合成终端。与 Recipe Browser 的[功能对照](ui-preview/recipe-browser/FEATURE-PARITY.md)仍有待验收项目。

## 从源码构建

模组使用 .NET 8 和 C# 12。准备好 tModLoader 安装目录，在 PowerShell 中执行以下命令。历史验证环境为 Windows、Terraria 1.4.4.9 和 tModLoader 2026.08.3.0。Calamity、Fargo、BossChecklist 均为可选项。

```powershell
git clone https://github.com/S4kuzy0/AE2ForTerraria.git
Set-Location AE2ForTerraria
$env:TML_INSTALL = Read-Host 'tModLoader installation directory'
pwsh -File tools/build.ps1
```

[构建脚本](tools/build.ps1)使用新的隔离存档目录，将 `.tmod` 和 `SHA256SUMS.txt` 写到 `dist/`，日常游戏存档和 Mods 目录保持原样。包已存在时请用 `-OutputDirectory` 指定新位置。

只做编译检查可用下面的命令。它不会打包或安装模组。标准 ModSources 布局也可使用父目录的 `tModLoader.targets`。

```powershell
dotnet build AE2ForTerraria/AE2ForTerraria.csproj -p:TmlInstall="$env:TML_INSTALL" -p:BuildMod=false
```

### 验证范围

[维护手册](docs/maintenance.md)记录了 0.29.7 的中英文服务端和静态检查，最近一次客户端渲染与隔离世界测试对应 0.28.4。其他模组组合和真实双客户端仍需另行验证。另见 [2026-12-31 研发归档与未完成验收](docs/rd-status-2026-12-31.md)：隔离候选 0.29.12 尚未发布或安装，不代表当前源码。

- 有 .NET 10 SDK 时，可用 `dotnet run --project validation/stage2/PlannerHarness/PlannerHarness.csproj` 独立检查规划器。
- 客户端验证脚本 `tools/run_client_validation.ps1` 需要显式指定安装目录，相关场景还需自备世界副本。开发诊断需开启对应 `AE2_*` 选项，输出默认在存档下的 `AE2-Validation`，可用 `AE2_VALIDATION_ROOT` 修改。
- 提交前运行 `python tools/check_git_upload.py` 检查暂存内容。个人存档、配置、提取的游戏素材、验证输出与恢复副本请留在本机。

## 文件与文档

| 需要查什么 | 入口 |
| --- | --- |
| 游戏功能与源码 | [模组目录](AE2ForTerraria/) · [玩家指南](AE2ForTerraria/README.md) · [构建清单](AE2ForTerraria/build.txt) |
| 当前规则与兼容范围 | [需求与验收](docs/requirements.md) · [网络与数据设计](docs/design.md) · [获取条件](docs/acquisition-sources.md) |
| 构建与回归 | [维护脚本](tools/) · [规划器测试](validation/stage2/PlannerHarness/) · [自动检查](.github/workflows/check.yml) |
| 追溯旧版行为 | [0.22 与 0.23 的架构、界面及验收记录](docs/history/) · [后续项目记录](docs/project-memory.md) |

## 许可与第三方

原创代码采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE)。参考图形的来源和版权通知见 [ThirdPartyNotices.txt](AE2ForTerraria/ThirdPartyNotices.txt)，分发时请一并保留。Terraria、tModLoader、其他模组和截图中的第三方素材归相应权利人所有。
