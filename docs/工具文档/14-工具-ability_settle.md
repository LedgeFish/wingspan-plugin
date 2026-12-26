# 14 · ability_settle（能力结算 · 体量最大）

> **硬性要求**：禁止保留旧方式；只保留最新稳定做法与对应代码/解释；本工具代码改动时，本文件同轮更新（并同步 `03-通用操作实现` 里对应条目）。

## 参数

| 参数 | 说明 |
|---|---|
| 无 action | 只读：窗口类名/关键字段/可点鸟/手牌/栖息地概览/建议调用 |
| `action=settle` | 自动推进能力链，最多 `budget` 个窗口 |
| `action=skip/next/accept/submit` | 手动单步 |
| `action=bird:<id>` / `hand:<id>` / `card:<序号>` | 点某只鸟 / 某张手牌 / 选第 N 张 |
| `picks=[卡id]` | 选卡（托盘一次、手牌两次） |
| `birds=[鸟id]` / `eggs=[鸟id]` / `foods=[…]` | 选鸟 / 蛋操作 / 供应堆取食 |
| `branch=<Toggle 字段>` | Or 窗选支 |
| `field=<字段名>` | 直接按字段（`_rollButton`、`RerollButton`…） |
| `player` / `toward` / `bonus` / `give` / `receive` / `keep` / `stage` | 对应族的专用参数 |

## 主循环（Settle.Tick）

```text
每次 Tick：
  ① 终止：无决策 / ChooseAction / WaitForOtherPlayer（横幅最多 1 次 C）→ 收尾输出结果行
  ② 棕色链：读本栖息地可激活的棕色鸟（从右往左）
  ③ WaitNextCls 命中 → Commit()（面板方法 → AcceptButton → NEXT）
  ④ 就绪门禁：IsReadyForInput=false 等 2 拍；finished=True 放行；>32 停
  ⑤ 指纹停滞：同窗同类 + 指纹 3 次不变 → 停并转储
  ⑥ 类名短路（优先于字段链）：
       DrawBonusCards* / GenericChooseBonusCards / DrawBirds* / DiscardBirds*（无 To/And）/ PlaySecondBirdInHabitat*
  ⑦ 字段链分派（族内判断）：选玩家 → 保留类 → 额度门槛 → 无收益窗 → 选鸟 → 移鸟 → 蛋族 →
       选牌原语 → 奖励卡 → 抽牌 → 塞牌 → 弃食物 → 交易 → 掷骰缓存 → 目标已定确认 → 储食 → 取食 →
       出牌流程 → 抽牌族 → 弃牌族 → 兼容/复制 → 分支(branch) → 死流程 → …
  ⑧ 结果记账：Res(line) 收进 ResLog；链尾 ResBlock() 统一输出
```

## 自动继续类（无选择，直接继续）

`RequirementNotFulfilled`、`LayEggOnCurrentBird`、`Cache1FoodFromSupply`、`Gain1FoodFromSupply`、
`Resolve*`、`Score*`、`PlaceActionCube*`、批量下蛋（`LayEggOnEachBird*`，待抓按钮名）。

## 特殊自动（先固定动作再继续）

牌堆抽 1（`OnDeckSelected`）、牌堆掠食（抽完游戏判翼展）、掷骰缓存（`_rollButton` 投满）、重置投食器/补托盘。

## 参数化族（必须由模型决定）

| 族 | 参数 | 候选输出 |
|---|---|---|
| 抽牌 | `picks`（0=牌堆） | 托盘卡 `名_id` |
| 弃手牌 | `picks=[卡id]` | 手牌清单 |
| 奖励卡 | `picks=[奖励卡id]` | 名字+规则+档位 |
| 蛋 | `eggs=[鸟id]` | 有空槽的鸟 + 额度 |
| 取食 | `foods=[虫/麦/果/鱼/鼠/蜜]` | 可选类型/骰面 |
| 塞牌 | `picks=[卡id]` | 手牌/托盘 |
| 交易 | `give`/`receive` | 现有食物 |
| 选玩家 | `player` | `PlayerButtons` |
| 移鸟 | `toward` | 出发地 + 可选目的地 |
| 分支(Or) | `branch=<字段>` | 两支 + 当前默认（`m_IsOn`） |
| 出牌 | 交 `play_bird` | 能力限定行的可打手牌 |

## 结果行（链尾只输出一次）

```text
林鹳_146 | 获得奖励卡:育种管理人 | 卡牌上至少有 4个鸟蛋的鸟类 | 每张1分
黑颏北蜂鸟_178 | 抽取鸟卡:王鵟_107
红头啄木鸟_27 | 储存1麦
林鹳_146 | 产下1颗鸟蛋
斯氏鹨_159 | 不处于栖息地最右侧，无法移动
红眼莺雀_164 | 额外打出一张 黑颏北蜂鸟_178，并支付1麦1蛋
[能力结果] 本次能力没有产生收益
```

## 硬护栏

| 护栏 | 实现 |
|---|---|
| 横幅真弹不点继续 | `BannerPopupUp()` = `NewTurnAnnouncement_Popup._hiding/_removeCounter` 为假 + 可见 |
| `UiClickGo` 中央拦截 | `NEXT/AcceptButton` + `BannerPopupUp()` → 拒绝并返回提示 |
| 额度未满不提交 | `Commit()` 里 `Quota.Read` 未满足直接返回 |
| 不点空转 | 投食器没有所需骰面 → `FinishText` 停下 |
| 未知族 | 停 + 字段转储 + 建议，不点继续 |
| 弃牌两次 | `HandleDiscardHand`：两次点击 + 一次继续，绝不第三次 |

## 与 play_bird 的分工

- `PlayBird_Decision` / `PlaySecondBirdInHabitat*`：settle 只报候选与行限制，执行交给 `play_bird`；
- 能力内第二只鸟：`play_bird` 完成时写 `ExtraMoveResult`，settle 链尾输出一行。

## 硬规则：禁止双击手牌（2026-12-13）

```text
除了 DiscardBirds* 弃手牌窗（HandleDiscardHand：两次点击 + 一次继续），
任何窗口都不能双击手牌 —— 双击 = 打出手牌，会越级进入 PlayBird 并弹
「食物不足 / 不能在该栖息地打出」。需要选手牌时只点一次（action=hand:<id>）。
```
## 跳过机制（2026-12-13 定）

| 情形 | 点继续/跳过之后 |
|---|---|
| 能力条件**不满足**（例：鸟已在最右侧，无法移动） | 直接跳过，**不弹窗** |
| 条件**满足但玩家选择不做**（例：GiveFood 有食物却选择不给） | **弹出确认窗（跳过 / 不跳过）**，需再点一次「跳过」 |

实现：`UiSkipAbility()` 点完 NEXT/ToggleNo 后立刻 `HandleSkipPopup(false)`（`SkipPower_Popup` 的 `Skip/0`）；无弹窗则说明是“不满足条件的自动跳过”。

## 抽牌族：进度只认决策字段（不要用手牌数）

```text
DrawBirds            → 常规抽牌（牌堆 OnDeckSelected 或托盘点卡）
DrawBirdsFromDeck    → 只能牌堆（OnDeckSelected）
DrawBirdsDiscardAtEndOfTurnIfYouDo → 两段：先抽 amountToChoose，再弃 amountDiscard 张手牌
```

- 进度来源：`cardsTakenCount` / `_cardsTakenFromTray` / `_cardsDrawnFromDeck` / `cardsTakenFromDeck`；
- **禁止**用「手牌数量增加」判断是否抽到（手牌里可能已含刚抽到的卡，`DrawBirdsDiscardAtEndOfTurnIfYouDo` 就是典型）；
- **弃牌段不在本窗口做**：`DrawBirdsDiscardAtEndOfTurnIfYouDo` 只抽牌、抽满点 NEXT；弃牌发生在回合结束的独立窗口；
- 两段式用类名里的 `DiscardAtEndOfTurn` 识别，先抽后弃，抽满才进入弃牌。
## 待优化

- 归族重构：现在是“类名短路 + 字段链”，目标纯类名 switch（见 04）；
- 批量下蛋按钮名、Or 窗 Toggle 字段名、`*InProgress` 阶段字段待实测。
