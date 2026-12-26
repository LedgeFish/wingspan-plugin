# 16 · wait_turn（等回合 / 处理回合外窗口）

> **硬性要求（每个 md 都必须遵守）**：禁止保留旧方式；只保留最新稳定做法 + 对应代码/解释；md 与代码同轮更新；不写“曾经/以前”。

## 职责（只做这三件事）

```text
1) 回合外的等待：每隔约 1.5s 轮询一次，直到轮到我
2) 期间出现的决策窗口（含其他玩家的能力/临时回合）→ 交给 ability_settle 处理，处理完回到轮询
3) 我的回合开始横幅 → 置顶 + 真空格关闭（一次调用最多 1 次）
```

> 选牌（开局）不归 wait_turn，交给 `pick_draft`。

## 回合判定（唯一稳定判据）

```csharp
// Entrypoint.WaitTurn.cs
IsMyTurnById() = MyPlayerObj().ID == GameState.CurrentPlayerID
```

| 数据 | 含义 | 处理 |
|---|---|---|
| `是我的回合=True` + ID 相等 | 常规回合 | 返回「轮到你了」+ L1 |
| `是我的回合=False` + ID 相等 | **临时回合**（被别人的能力影响） | 返回时标注 `[临时回合] 被其他玩家能力影响，需要我方响应` |
| ID 不等 | 别人的回合 | 继续等（不点任何东西） |

> **不可用**：`当前座位`、`我的颜色`、`控制器颜色`、`是我的回合` 单独使用 —— 轮转/插入回合下都会误导（实测：控制器颜色=c1 但 CurrentPlayerID=我）。

## 横幅（只处理属于自己的）

```csharp
BannerIsMine() = IsMyTurnById() || (MyPlayerId() == InterjectionTargetId())
// InterjectionTargetId() = GameState.InterjectionTurnData._rct（需要响应的玩家ID）
```

| 横幅 | 判定 | 动作 |
|---|---|---|
| 我的回合开始横幅 | `CurrentPlayerID == 我` | 置顶 + 1 次空格 |
| 其他玩家能力影响我 | `_rct == 我` | 置顶 + 1 次空格 |
| 别人的回合/与我无关 | 两者都不等于我 | **不点**，继续等 |

**所有横幅一律只用真实空格关闭**（开局/回合开始/他方能力），不用内部点击、不用后台鼠标；
**空格纪律**：一次调用最多 1 次；发过不再补发（补发会命中棋盘，触发栖息地动作）。`UiAcceptFast()` 内部先校验前台，抢不到焦点就返回失败原因而不是乱发键。

## 循环顺序（McpHost.WaitTurn）

```text
① ChooseAction 且 mine → 返回「轮到你了」（附本轮计分）
② 跳过弹窗 → 点它自己的 Skip
③-0 计分面板（文字判据 RoundGoalPanelUp）
       → 读 rscore（每轮一次）→ 点 NEXT（最多 2 次：跳动画 + 关面板，第二次点前重新确认面板还在）
③-1 决策窗口（DecisionClass 穿透 popup）
       → WaitForOtherPlayer 只等；其它窗口交 settle（切片按剩余时间，避免超时）
④ 横幅且 BannerIsMine() → 单次空格
⑤ 其它 → 等 1.5s
```

## 计分

- 回合结束：`rscore`（每轮目标分，含 `计数/名次/得分`，按玩家 ID 标注，轮转安全）；
- 终局：第 4 轮结束后的最终计分面板（待实测）。

## 返回给模型

```text
[本轮计分]
roundscore[4 轮]
  R1(本轮) 目标:鸟卡费用中的鼠和鱼
    1号c0 我方 计数2 第1名 4分
    2号c1 计数0 无进度 0分
[临时回合] 被其他玩家能力影响，需要我方响应
轮到你了
now: ChooseAction_Decision
```
