# Wingspan 插件（展翅翱翔 AI 对局助手）

> 🚧 **未开发完成 · Work in Progress**
>
> 本项目目前只用于**作品展示与开发留档**，不是稳定发布版。功能、工具接口、数据结构和文档仍在变化；部分能力链会停住等待人工参数，也存在未定位的崩溃问题。**请勿把它用于正式对局或无人看管的自动操作。**

一个面向《Wingspan（展翅翱翔）》的自动化对局助手原型。它通过 Doorstop 将 .NET 程序注入游戏，在游戏进程内读取状态并执行 UI 点击，再以 MCP 工具的形式提供给 AI Agent。

```text
DSH Agent / 其他 MCP 客户端
        │  MCP over HTTP · 127.0.0.1:18081
        ▼
Doorstop.dll（C# / .NET 10 x86）──── 读取游戏状态 / 点击界面
        ▼
Wingspan（Unity / il2cpp）
```

## 当前进度

- 已有 `get_state`、`setup_match`、`pick_draft`、`wait_turn`、`gain_foods`、`lay_eggs`、`play_bird`、`draw_cards`、`ability_settle`、`command` 等工具的实现与工具文档。
- 按 [06-测试验收清单.md](docs/06-测试验收清单.md)：14 项中 **7 项 ✅、7 项待测**。✅ 包括森林觅食、草原下蛋、简单出牌、出牌付蛋、能力内再打一张、横幅安全、切行纪律。
- 最大的一块是 `ability_settle`。按 [ability_settle 可处理决策汇总 v3](docs/数据/ability_settle可处理决策汇总.md) 的文档统计：400 个决策类中 **330 个（82.5%）有处理路径**（自动继续 21 / 先自动操作再继续 119 / 玩家决策 190），6 个只报告给 `play_bird`，64 个会停或存疑。**这是按代码快照归类，不是实盘验收结果。**
- 最后已知部署的构建：**2026-12-15 11:41**，`Doorstop.dll` 595,456 字节，SHA-256 `FCBBFDDAD2FBCDAA3FF67438A4C870CDFB418BDEE72A016ED3FEAAF31A798AB7`。之后没有新的部署日志。
- 当前最明确的阻塞：[00-待做与待优化.md](docs/00-待做与待优化.md) 记录 `pick_draft` 的等待逻辑改动曾触发 `Mono GC fatal: Collecting from unknown thread`，已回退到 3s × 最多 6 分钟版本，仍需重新验收；批量下蛋按钮 GO 名、若干窗口字段、归族重构也还没收口。

更完整的现状与待办：

- [00 · 待做与待优化](docs/00-待做与待优化.md)
- [05 · 变更与部署日志](docs/05-变更与部署日志.md)
- [06 · 测试验收清单](docs/06-测试验收清单.md)
- [14 · 工具 ability_settle](docs/工具文档/14-工具-ability_settle.md)

## 目录

```text
.
├── README.md
├── .gitignore
├── wingspan-plugin/
│   ├── src/DoorstopProbe/     C# 源码：Doorstop 注入 + MCP 服务
│   ├── dist/                  已编译注入文件（Doorstop.dll、winhttp.dll 等）
│   ├── dist/lionfish/         鸟卡、能力、奖励卡等本地数据
│   ├── dsh-wingspan/          DSH 启动/重连插件（wingspan_launch）
│   ├── install.ps1            作者环境用的安装脚本
│   └── uninstall.ps1
└── docs/                      开发文档、工具文档、数据汇总
    ├── archive/               历史快照（仅追溯）
    ├── 工具文档/
    └── 数据/
```

- **要读代码**：从 `wingspan-plugin/src/DoorstopProbe/Entrypoint.Common.cs`、`McpHost.cs` 和各工具对应的 `Entrypoint.*.cs` 入手。
- **要读项目**：先看 `docs/00`、`docs/04`、`docs/05`。
- **要读工具**：`docs/工具文档/10`–`19`。
- **`docs/archive/` 是旧快照**，仅用于追溯；当前口径以 `docs/` 正文为准。

## 构建与安装（尚未在干净环境验证）

- C# 源码已完整收进仓库：`wingspan-plugin/src/DoorstopProbe/`（12 个 `.cs` + 1 个 `.csproj`）。工程为 .NET 10 / x86，项目文件：`wingspan-plugin/src/DoorstopProbe/DoorstopProbe.csproj`。
- 仓库保留了 2026-12-15 的构建产物 `wingspan-plugin/dist/Doorstop.dll`。
- `install.ps1`、`uninstall.ps1` 和 `dsh-wingspan/index.js` 内含作者本机默认路径（如 `E:\Steam\steamapps\common\Wingspan`、`%USERPROFILE%\.dsh\profiles\desktop`），并依赖 DSH 的 `mcp-manager` 配置。换机器或换 profile 后需要自行修改，**不要当作开箱即用的一键安装器**。
- 本次整理没有验证游戏启动、注入或 MCP 连接；仓库里也没有可直接套用的 DSH profile 注册，部署前请检查。

## 许可与素材

- 仓库暂未声明开源许可证；公开或再分发前请由作者决定许可方式。
- 《Wingspan》游戏名称、卡牌文本、图片等素材权利归原权利人所有；本仓库仅为技术作品展示。
