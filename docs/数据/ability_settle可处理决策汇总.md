# ability_settle 可处理决策汇总（v3 · 2026-12-21 修订）

> **v3 处理类（顶层分组）**：**自动继续**（免参，直接点继续就过）/ **先自动操作再自动继续**（免参，先自动点按钮或操作，再继续）/ **玩家决策**（填参数或二选一，原「参数 189 + 需决策 1」合并）/ **只报告**（交 play_bird）/ **会停·存疑**（放最后）。

> **代码快照**：`wingspan-plugin/src/DoorstopProbe/Entrypoint.AbilitySettle.cs`（4090 行，2026-12-14 00:56，178594 B，本轮未改；出牌折扣在 `Entrypoint.PlayBird.cs`）。派发主循环 `Settle.Tick()` 389–1218，`ReadWindow()` 3701，`Commit()` 1404。
> **名单来源**：`04c-决策窗口名总表.md` 的 400 个 `*_Decision`（该表 409 行，另 9 个 `*_Panel` / `*_Popup` 不在能力链，已排除）。
> **复合决策口径（沿用）**：`And` / `To` / `Then` 只按**第一段**归类；第二段游戏会另开新窗口（新决策名），交给下一轮 settle。
> **标记说明**：**处理函数**＝settle 里具体哪个函数负责；**⚠**＝影响其他玩家（`⚠他人·AllPlayers` 自己也做 / `⚠他人·AllOtherPlayers` 只别人做 / `⚠他人·临时回合` 会让对方动 / `⚠他人·资源` 只动资源不切回合），详见 §7；**后半段猜**＝复合决策第二段最可能出现的独立决策名（`实测` / `同名` / `猜`）。

## 0. 版本修订

### v3 · 本轮（2 条口径 + 2 条批注）

| # | 口径 / 批注 | 落到文档的修改 |
|---|---|---|
| 1 | 「参数 189 + 需决策 1」合并成一类：除了自动的，其他都是填参数让玩家决策的 | 原「参数通道」189 + 「需要玩家决策的 Or 窗」1 → 合并为 **玩家决策（填参数 / 二选一）** 190 个（§4） |
| 2 | 处理类按「自动继续 / 先自动操作再自动继续 / 玩家决策」分 | 原「自动（免参）140」拆两类：**自动继续** 21 个（不用选，直接点继续就过 → §2）；**先自动操作再自动继续** 119 个（先自动点按钮 / 操作，再继续 → §3） |
| 3 | 批注：批量下蛋「后续单独测，现在统一标注为：先自动点击按钮再自动点击继续」 | `batch_egg` 24 个 → 归「先自动操作再自动继续」；删除 §10 原缺口 1；备注写「后续单独测」 |
| 4 | 批注：供应堆是无限的，不用担心 | 删除 §10 原缺口 2（`HandleSupplyFood` 空 foods 越界）；`supply_fixed` 备注改为「供应堆无限，固定取食不用考虑数量」 |

### v2 · 上一轮（7 条口径，保留备查）

| # | 你给的口径 | 本次落到文档的修改 |
|---|---|---|
| 1 | 从供应堆获得 xx 是 `GainFoodFromSupply_Decision`；不是指明自己挑 = 固定自动，直接点继续 | 新增自动通道 **`supply_fixed` 供应堆固定取食**（12 类：`GainFoodFromSupply_Decision`、`Base…`、`Gain1FoodFromSupply_Decision`、`AllPlayersGainFoodFromSupply_Decision` 等）；自选（任选/交换）仍留 `food_supply` |
| 2 | `PlaySecondBirdInHabitatDiscountOr_Decision` 是少付两种食物之一（或 1 蛋）的 or 窗，要玩家决策，多一步，settle 应该有对应的 | 从 `play_second` 拆出 → 新增 **§4 需要玩家决策的 Or 窗**：`HandleSecondBirdInHabitat`(2899) 报候选 → `play_bird(discount=麦｜蛋)` → `PlayBird.ApplyDiscount`（Phase 95/94/1052/1277） |
| 3 | 弃食物 + 这张鸟产 1 蛋：前半段弃食物要决策，后半段目标单一 = `LayEggOnCurrentBird_Decision` 直接继续；批量下蛋（平台巢/列/行）点按钮 → 系统全下完 → 继续，也是自动 | 新增自动通道 **`batch_egg` 批量下蛋**（24 类，含 `LayEggOnEachBirdWithNestType_Decision`）；`egg_current_next` 保留 `LayEggOnCurrentBird_Decision`；复合表新增「后半段猜」列 |
| 4 | 结合 settle 代码再筛一遍：同类类比（同巢批量 ≈ 列/行批量；指定鸟下一蛋 = 直接继续） | `tuck`(46→47)、`yes_no`(3→5)、`toggle_one`(1) 从「参数」改判**自动**；`CountEggsAndGainFoodFromSupplyMayCache` 归 `food_supply`；`PlayersWithFewest*` 2 类归 `yes_no`；`TuckACardFromHandToLayEggOnCurrentBird` 按第一段归 `tuck`；`Discard*ToPlayBirdInHabitat` 4 类按第一段归 弃牌/弃蛋/弃食物 |
| 5 | `GainFoodFromSupply` 可以类比 `AllPlayersGainFoodFromSupply`，但影响其他玩家的要额外调一次 `wait_turn` | 两者都在 `supply_fixed`；`AllPlayers*` / `AllOtherPlayers*` 等在表里带 ⚠ 标，并进 §7 专表 |
| 6 | 所有标记的决策要写 settle 具体处理函数；And/To 复合决策猜后一步的独立决策名 | 每个通道加「**处理函数**」一行；§8 复合表新增「**后半段猜**」列；§9 处理函数索引 |
| 7 | 所有影响到其他玩家的决策（偷食物、所有人抽牌…）都要标记 | 新增 **§7 影响其他玩家的决策**：7.1 会让对方做动作（→ 多调一次 wait_turn）/ 7.2 只动资源或只读 / 7.3 AllPlayers 与 AllOtherPlayers 对比例子 |

## 1. 统计（v3 处理类）

| 处理类 | 类数 | 含义 |
|---|---|---|
| 自动继续 | 21 | 不用选，**直接点继续就过**（NEXT / Commit NEXT / 收尾） |
| 先自动操作再自动继续 | 119 | 不用选，但 settle 要**先自动点按钮 / 做动作**（批量下蛋、一键塞、掷骰、重置、补托盘、翻牌、YesNo、单 Toggle…），再继续 |
| 玩家决策（填参数 / 二选一） | 190 | 要模型给参数：picks / eggs / foods / branch / player / toward / discount（含 1 个折扣 Or 窗） |
| 只报告（交 play_bird） | 6 | 出牌族，settle 报完就停，执行交 play_bird |
| 会停（存疑，放最后） | 64 | 只列字段、无已知点法、或代码没分支 |
| 合计 | 400 | = 04c 的 400 个类 |

> 结论：**settle 现在能推进的 = 自动继续 21 + 先自动操作再自动继续 119 + 玩家决策 190 = 330 / 400（82.5%）**；只报告 6；会停 64。

## 2. 处理类 · 自动继续（免参：直接点继续就过）

### AUTO_NEXT.1 供应堆固定取食（从供应堆获得 xx，非自选 → 直接继续）（12 个）

- **怎么点**：直接点继续（NEXT）；YesNo 形态 → 按 `toggleYes` → NEXT
- **处理函数**：HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- **参数 / 原语**：—　|　UiClickGo(NEXT) / toggleYes
- **⚠ 他人**：5 个　**备注**：口径①：`GainFoodFromSupply_Decision` 固定食物时归这里；自选（任意/选择）仍走 `food_supply`。⚠ 类见 §7。供应堆无限，固定取食不用考虑数量。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersGain1FoodFromSupply1Egg1CardFromDeckYouGainTwice_Decision` | YesNo | 取食 | ⚠他人·AllPlayers | — |
| `AllPlayersGainFoodFromSupply_Decision` | YesNo | 取食 | ⚠他人·AllPlayers | — |
| `AllPlayersGainFoodFromSupplyPlayerGainAdditionalFood_Decision` | YesNo | 取食 | ⚠他人·AllPlayers | — |
| `AllPlayersGainFoodFromSupplyPlayerLaysEggs_Decision` | YesNo | 取食 | ⚠他人·AllPlayers | — |
| `BaseGain1FoodFromSupply_Decision` | YesNo | 取食 | — | — |
| `BaseGainFoodFromSupply_Decision` | PickN | 取食 | — | — |
| `Gain1FoodFromSupply_Decision` | YesNo | 取食 | — | — |
| `GainFoodFromSupply_Decision` | PickN | 取食 | — | — |
| `GainFoodFromSupplyForEachBirdInHabitatWithWingspanLessThan_Decision` | 选项 | 取食 | — | — |
| `GainFoodFromSupplyIfPlayerHasFood_Decision` | YesNo | 取食 | — | — |
| `GainFoodFromSupplyIfTopDiscardHasFoodInCost_Decision` | YesNo | 取食 | — | — |
| `GainFoodFromSupplyOtherPlayersDiscardEggToDoTheSame_Decision` | YesNo | 取食 | ⚠他人·临时回合 | — |

### AUTO_NEXT.2 死流程白名单：储食 1 个（Cache1FoodFromSupply / CacheFoodFromSupply*）→ 直接继续（5 个）

- **怎么点**：排队 NEXT（无选择）
- **处理函数**：IsDeadFlowWindow 行 1730 → Commit 行 1404
- **参数 / 原语**：—　|　Commit → NEXT
- **备注**：子串匹配；会抢 `RepeatAllPredatorsBrownPowersCacheFoodFromSupplyForEverySuccess`（见 §12 风险 2）。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `Cache1FoodFromSupply_Decision` | Confirm | 储食 | — | — |
| `CacheFoodFromSupply_Decision` | — | — | — | — |
| `CacheFoodFromSupplyAndTuckCardFromDeckIfSmallerOrLarger_Decision` | 纯等待 | 储食/塞牌 | — | — |
| `CacheFoodFromSupplyIfPlayerHasFood_Decision` | Confirm | 储食 | — | — |
| `RepeatAllPredatorsBrownPowersCacheFoodFromSupplyForEverySuccess_Decision` | 选项 | 重复能力 | — | — |

### AUTO_NEXT.3 ChooseAction（回到选行动主界面）（1 个）

- **怎么点**：不点，直接收尾
- **处理函数**：Tick ① 行 412（内联）
- **参数 / 原语**：—　|　FinishOk
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `ChooseAction_Decision` | 非能力 | 选 | — | — |

### AUTO_NEXT.4 LayEggOnCurrentBird（目标唯一的下蛋确认 → 直接继续）（1 个）

- **怎么点**：排队 NEXT
- **处理函数**：Tick ⑦ 行 957-965（内联）
- **参数 / 原语**：—　|　Commit → NEXT
- **备注**：口径③：复合决策后半段「在这张鸟上产 1 蛋」目标单一 → 走这里。带 bird+numberOfEggs 的同类（`LayEggsOnCurrentBird` 等）会先被 ⑥ 截走 → 归 batch_egg。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `LayEggOnCurrentBird_Decision` | Confirm | 产蛋 | — | — |

### AUTO_NEXT.5 RequirementNotFulfilled（收益不满足 → 直接继续）（1 个）

- **怎么点**：点一次 NEXT 关闭（没有任何可选项）
- **处理函数**：Tick ① 行 653（内联）
- **参数 / 原语**：—　|　UiClickGo(NEXT)
- **备注**：白名单精确匹配。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `RequirementNotFulfilled_Decision` | NEXT | — | — | — |

### AUTO_NEXT.6 WaitForOtherPlayer（等对手临时回合）（1 个）

- **怎么点**：有弹窗时最多发一次 C，然后收尾
- **处理函数**：Tick ① 行 413-428（内联）
- **参数 / 原语**：—　|　UiAcceptFast
- **备注**：回合横幅的消耗归 wait_turn 工具，不归 settle。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `WaitForOtherPlayer_Decision` | 非能力 | — | — | — |

## 3. 处理类 · 先自动操作再自动继续（免参：先自动点按钮/操作，再继续）

### AUTO_ACT.1 塞牌（Tuck*，`tuckAllButton` 一键全塞）（47 个）

- **怎么点**：优先按 `tuckAllButton` 一键塞并校验 `tuckedCardsAmount` 增长；没有该按钮 → 停（不逐张点）
- **处理函数**：HandleTuck 行 1864
- **参数 / 原语**：—（无按钮时需手点）　|　tuckAllButton
- **⚠ 他人**：5 个　**备注**：v2 由「参数」改判「自动（先自动操作再自动继续）」：有按钮就免参。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersTuckCardFromHandAndCacheFoodFromPersonalSupplyOnBirdInHabitat_Decision` | Confirm | 塞牌/储食 | ⚠他人·AllPlayers | `CacheFoodOnAnyBirdInHabitat_Decision`（猜） |
| `AllPlayersTuckCardFromHandBehindBirdInHabitatIfYouDoTuckCardFromDeck_Decision` | Confirm | 塞牌 | ⚠他人·AllPlayers | — |
| `BaseTuckCardsBehindBirds_Decision` | PickN | 塞牌 | — | — |
| `BaseTuckCardsFromDeckBehindBirdOneByOne_Decision` | 无选项 | 塞牌 | — | — |
| `BaseTuckCardsFromDeckUpToTimesIf_Decision` | 选项 | 塞牌 | — | — |
| `TuckACardFromDeckIfPreviousPlayerHasFood_Decision` | Confirm | 塞牌 | — | — |
| `TuckACardFromHandCacheFoodTypeFromItsCost_Decision` | PickN | 塞牌 | — | — |
| `TuckACardFromHandToDrawACard_Decision` | PickN | 塞牌/抽卡 | — | — |
| `TuckACardFromHandToGainFoodFromSupply_Decision` | PickN | 塞牌/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `TuckACardFromHandToGainFoodFromSupplyOr_Decision` | PickN | 塞牌/取食 | — | `GainFoodFromSupplyOr_Decision`（同名） |
| `TuckACardFromHandToLayEggOnAnyBird_Decision` | PickN | 塞牌/产蛋 | — | `LayEggs_Decision`（猜） |
| `TuckACardFromHandToLayEggOnCurrentBird_Decision` | PickN | 塞牌/产蛋 | — | `LayEggOnCurrentBird_Decision`（同名·口径③） |
| `TuckACardIfYouLaidEggThisTurn_Decision` | Confirm | 塞牌 | — | — |
| `TuckASmallestCardFromTray_Decision` | 掠食 | 塞牌 | — | — |
| `TuckBirdWithCertainFoodCostFromTray_Decision` | PickN | 塞牌 | — | — |
| `TuckBrownCardFromHandCopyIt_Decision` | PickN | 塞牌 | — | — |
| `TuckCardBehindBirdAllPlayersGainFoodIfYouDo_Decision` | PickN | 塞牌 | ⚠他人·AllPlayers | — |
| `TuckCardFromDeckBehindEveryBirdInHabitat_Decision` | 选项 | 塞牌 | — | — |
| `TuckCardFromDeckIfConditionMet_Decision` | 纯等待 | 塞牌 | — | — |
| `TuckCardFromHandAndCacheFoodFromPersonalSupplyOnBirdInHabitat_Decision` | PickN | 塞牌/储食 | — | `CacheFoodOnAnyBirdInHabitat_Decision`（猜） |
| `TuckCardFromHandBehindBirdAllPlayersGainFoodFromBirdfeederIfYouDo_Decision` | PickN | 塞牌 | ⚠他人·AllPlayers | — |
| `TuckCardFromHandBehindBirdInHabitatThanTuckCardFromDeckBehindBird_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsBehindBird_Decision` | 选项 | 塞牌 | — | — |
| `TuckCardsBehindBirdsDrawCardIfYouDo_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsBehindBirdsInColumn_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsBehindBirdsInColumnDrawCardsIfYouDo_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsBehindBirdsInHabitat_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeck_Decision` | Confirm | 塞牌 | — | — |
| `TuckCardsFromDeckBehindBirdForEachBirdWithNestType_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeckBehindBirdForEachFlockingBird_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeckBehindBirdForEachOtherBirdInHabitat_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeckBehindBirdForEachOtherBirdInRowAndColumn_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeckBehindBirdOneByOne_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromDeckUpToTimesIfVictoryPointsSmaller_Decision` | 选项 | 塞牌 | — | — |
| `TuckCardsFromDeckUpToTimesIfWingspanSmaller_Decision` | 掠食 | 塞牌 | — | — |
| `TuckCardsFromHand_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromTray_Decision` | PickN | 塞牌 | — | — |
| `TuckCardsFromTrayWithWingspanLessThanOrCacheFoodTypeFromBirdfeeder_Decision` | Toggle | 塞牌,储食 | — | — |
| `TuckFromDeckAndLayEggs_Decision` | Toggle | 塞牌/产蛋 | — | `LayEggs_Decision`（实测） |
| `TuckFromHandLayEggsOnThisBirdAllOtherPlayersLayEggs_Decision` | PickN | 塞牌 | ⚠他人·AllOtherPlayers | — |
| `TuckMultipleCardsFromTrayIfWingspanSmaller_Decision` | 掠食 | 塞牌 | — | — |
| `TuckSpecificAmountOfCardsFromHand_Decision` | PickN | 塞牌 | — | — |
| `TuckUpToCardsFromHand_Decision` | PickN | 塞牌 | — | — |
| `TuckUpToCardsFromHandToDrawCardFromDiscardPile_Decision` | PickN | 塞牌/抽卡 | — | `DrawBirdFromDiscardPile_Decision`（猜） |
| `TuckUpToCardsFromHandToGainFoodFromBirdFeeder_Decision` | PickN | 塞牌/取食 | — | `GainFoodFromBirdFeeder_Decision`（同名） |
| `TuckUpToCardsFromHandToGainFoodFromSupply_Decision` | PickN | 塞牌/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `TuckUpToCardsFromHandToLayEggOnBird_Decision` | PickN | 塞牌/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜） |

### AUTO_ACT.2 批量下蛋（layAllEggsButton 一键下蛋 → 继续）（24 个）

- **怎么点**：**先自动点 `layAllEggsButton`（`OnLayAllEggsButtonClicked`）→ 系统自己全部下蛋 → 再自动点继续（NEXT）**
- **处理函数**：HandleEggBirds 行 3609 / HandleBirds 行 1525（行 1546 `PressMethodOn(d,"OnLayAllEggsButtonClicked")` 兜底）
- **参数 / 原语**：—　|　`layAllEggsButton` / `OnLayAllEggsButtonClicked`
- **备注**：处理类 = **先自动操作再自动继续**（口径：后续单独测，现在统一标「先自动点击按钮再自动点击继续」）。口径③④：同巢型 / 同栖息地 / 列 / 行 / 相邻 / 条件翼展… 目标集合由文本定死 → 自动。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseLayEggOnEachBird_Decision` | PickN | 产蛋 | — | — |
| `BaseLayMultipleEggsOnEachBird_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdForEveryBirdOnTheLeft_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdForEveryOtherBirdInColumnWithEggs_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdForEveryOtherBirdInHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdForEveryTwoEggsInHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdInEveryFilledColumn_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdWithWingspanLessThan_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdWithWingspanLessThanOverrideLimit_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnCurrentBirdForEachBirdWithNestType_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnEachBirdFromList_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnEachBirdInHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnEachBirdWithFoodTypeInItsCost_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnEachBirdWithNestType_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnAdjacentBirdsInRow_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnAdjacentBirdsWithNestType_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnBirdAndGainFoodFromSupply_Decision` | PickN | 产蛋/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `LayEggsOnBirdIfBirdWithEggsInEachHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnBirdIfPredatorInSameHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnBirdWithSameNestType_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnCurrentBird_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnEachBirdInThisColumnAndRow_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnEachBirdWithWingspanLargerOrSmallerThan_Decision` | PickN | 产蛋 | — | — |
| `UniversalLayEggsOnCurrentBird_Decision` | PickN | 产蛋 | — | — |

### AUTO_ACT.3 掷骰（Roll* / ChooseDice*）（19 个）

- **怎么点**：`_isRolling` 就等；`_triedRollsCount < _maxRollsCount` → 按 `_rollButton`；次数用完 → 排队 NEXT
- **处理函数**：Tick ⑦.8 行 924-953（内联）
- **参数 / 原语**：—　|　`_rollButton`
- **⚠ 他人**：2 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseChooseAnyDice_Decision` | 选项 | 掷骰 | — | — |
| `BaseRollDice_Decision` | PickN | 掷骰 | — | — |
| `ChooseAnyDiceRollUpToTimesAndCache_Decision` | 选项 | 掷骰/储食 | — | — |
| `ChooseDiceForEachBirdWithEggInHabitatRollAndGainFood_Decision` | 选项 | 掷骰/取食 | — | `GainFoodFromBirdFeeder_Decision`（猜） |
| `ChooseDiceRollAndCacheFoodIfAtLeastOneMatches_Decision` | 选项 | 掷骰/储食 | — | `CacheRolledFood_Decision`（猜） |
| `ChooseDiceRollAndGainFood_Decision` | PickN | 掷骰/取食 | — | `GainFoodFromBirdFeeder_Decision`（猜） |
| `ChooseDiceRollAndGainFoodFromRolledOrOppositeFace_Decision` | PickN | 掷骰/取食 | — | `GainFoodFromBirdFeeder_Decision`（猜） |
| `ChooseDiceRollUpToCountOfBirdsInHabitatAndCacheOrGainFoodIfAtLeastOneMatches_Decision` | 选项 | 掷骰/储食,取食 | — | — |
| `EachPlayerChooseDiceRollAndGainFood_Decision` | Confirm | 掷骰/取食 | ⚠他人·临时回合 | `GainFoodFromBirdFeeder_Decision`（猜） |
| `RollDiceAndCache_Decision` | PickN | 掷骰/储食 | — | — |
| `RollDiceAndCacheAllPlayersMayDiscardCardToGainFoodFromSupply_Decision` | Confirm | 掷骰/储食/取食 | ⚠他人·AllPlayers | `GainFoodFromSupply_Decision`（同名） |
| `RollDiceAndGainFoodFromRolledOrOppositeFace_Decision` | PickN | 掷骰/取食 | — | `GainFoodFromBirdFeeder_Decision`（猜） |
| `RollDiceAndGainFoodFromSupply_Decision` | PickN | 掷骰/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `RollDiceAndGainOrCache_Decision` | PickN | 掷骰/取食,储食 | — | — |
| `RollDiceAndLayEgg_Decision` | PickN | 掷骰/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜） |
| `RollDiceOutsideBirdfeederAndCache_Decision` | PickN | 掷骰/储食 | — | — |
| `RollDiceOutsideBirdfeederAndLayEgg_Decision` | PickN | 掷骰/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜） |
| `RollDiceUpToTimesAndCache_Decision` | 选项 | 掷骰/储食 | — | — |
| `RollUpToTimesAndDrawBonusCard_Decision` | PickN | 掷骰/抽奖励卡 | — | `DrawBonusCards_Decision`（猜） |

### AUTO_ACT.4 重置投食器（ResetBirdfeeder*）（12 个）

- **怎么点**：依次试 `_resetButton`/`resetButton`/`_rerollButton`/`_resetDiceButton`，都没有 → NEXT
- **处理函数**：HandleFeederReroll 行 1664
- **参数 / 原语**：—　|　PressFieldOn
- **⚠ 他人**：3 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseResetBirdfeederGetAllOfType_Decision` | PickN | 重置投食器 | — | — |
| `MayResetBirdfeederGainFoodTypesAllOtherPlayersGainFoodFromSupplyIfYouDo_Decision` | PickN | 重置投食器 | ⚠他人·AllOtherPlayers | — |
| `ResetBirdfeederAndGetOneOfEachFoodType_Decision` | 选项 | 重置投食器/获取 | — | — |
| `ResetBirdfeederCacheFoodTypes_Decision` | PickN | 重置投食器 | — | — |
| `ResetBirdfeederCountFoodTypeDrawCardsAndTuckSome_Decision` | 选项 | 重置投食器/塞牌 | — | — |
| `ResetBirdfeederEachPlayerGainsFood_Decision` | PickN | 重置投食器 | ⚠他人·临时回合 | — |
| `ResetBirdfeederGetAllOfTypeAndDiscardAnyToCache_Decision` | PickN | 重置投食器/弃/储食 | — | — |
| `ResetBirdfeederGetAllOfTypeAndDiscardAnyToTuckCard_Decision` | PickN | 重置投食器/弃/塞牌 | — | — |
| `ResetBirdfeederGetAllOfTypeAndTuckCardForEachRemainingDie_Decision` | 选项 | 重置投食器/塞牌 | — | — |
| `ResetBirdfeederGetOneOfTypeCanGiveToOtherPlayer_Decision` | PickN | 重置投食器 | ⚠他人·资源 | — |
| `ResetBirdfeederRemoveAllDiceOfOneTypeAndLayEggsForEach_Decision` | 选项 | 重置投食器/产蛋 | — | `LayEggs_Decision`（猜） |
| `RollBirdfeederDiceCacheFoodTypesAndResetBirdfeeder_Decision` | PickN | 掷骰/重置投食器 | — | — |

### AUTO_ACT.5 重复能力（Repeat*）（5 个）

- **怎么点**：从右往左挑一只可激活鸟 → 点它 → 跑它的窗；没有则 NEXT
- **处理函数**：Tick ④ 行 735-747（内联）
- **参数 / 原语**：—　|　ClickBird(id)
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseRepeatPower_Decision` | 纯等待 | 重复能力 | — | — |
| `RepeatABrownPowerFromAdjacentBird_Decision` | 纯等待 | 重复能力 | — | — |
| `RepeatABrownPowerFromHabitat_Decision` | 纯等待 | 重复能力 | — | — |
| `RepeatAllPredatorsBrownPowers_Decision` | 选项 | 重复能力 | — | — |
| `RepeatAPredatorPowerFromHabitat_Decision` | 纯等待 | 重复能力 | — | — |

### AUTO_ACT.6 是/否确认（ToggleYes，默认按 Yes）（5 个）

- **怎么点**：读 m_IsOn：已选 → NEXT；未选 → 按 `toggleYes`/`ToggleYes` → NEXT
- **处理函数**：Tick ② 行 718-734（内联）
- **参数 / 原语**：—　|　toggleYes
- **⚠ 他人**：2 个　**备注**：v2 由「参数」改判「自动（先自动操作再自动继续）」；⚠ 类见 §7（`AllPlayersGainFoodFromSupply_Decision` 等 YesNo 都在这里）。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseYesNo_Decision` | YesNo | — | — | — |
| `GenericYesNo_Decision` | YesNo | — | — | — |
| `PlayersWithFewestHabitatBirdsDrawACard_Decision` | YesNo | 抽卡 | ⚠他人·临时回合 | — |
| `PlayersWithFewestHabitatBirdsGainFoodFromBirdfeeder_Decision` | YesNo | 取食 | ⚠他人·临时回合 | — |
| `StartCardDraftInterjection_Decision` | YesNo | 抽卡 | — | — |

### AUTO_ACT.7 补托盘（RefillTray*）（4 个）

- **怎么点**：依次试 `_refreshTrayButton`/`_refreshButton`/`RefreshButton`，都没有 → NEXT
- **处理函数**：HandleRefreshTray 行 1681
- **参数 / 原语**：—　|　PressFieldOn
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `RefillTray_Decision` | YesNo | 刷新托盘 | — | — |
| `ResetOrRefillTrayDiscardBrownCardCopyIt_Decision` | 选项 | 重置投食器,刷新托盘 | — | — |
| `ResetOrRefillTrayDrawBirdWithFoodCost_Decision` | PickN | 重置投食器,刷新托盘 | — | — |
| `ResetOrRefillTrayDrawBirdWithNestType_Decision` | PickN | 重置投食器,刷新托盘 | — | — |

### AUTO_ACT.8 抽奖励卡 · 先翻牌（DrawBonusCardsKeepOneRevealOne）（1 个）

- **怎么点**：点 ReverseBonusCard 翻牌，下一窗才出候选
- **处理函数**：Tick ① 行 548（内联）
- **参数 / 原语**：—　|　UiClickGo(ReverseBonusCard)
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `DrawBonusCardsKeepOneRevealOne_Decision` | Confirm | 抽奖励卡 | — | — |

### AUTO_ACT.9 单开关窗（只有 1 个非 Yes Toggle）（1 个）

- **怎么点**：按它 → NEXT；≥2 个 → 停（要 branch）
- **处理函数**：Tick ⑦.9 行 1039-1082（内联）
- **参数 / 原语**：branch（≥2 个时）　|　Toggle set_isOn / OnPointerClick
- **备注**：v2 由「参数」改判「自动（先自动操作再自动继续）」：1 个开关无需选择。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `GainBenefitDiscardedByAnotherPlayerUpgradingHabitat_Decision` | Toggle | 取食 | — | — |

### AUTO_ACT.10 掠食塞牌（TuckACardFromDeckIfSmaller）（1 个）

- **怎么点**：OnDeckSelected() 抽牌堆顶 → 等 1.2s → NEXT
- **处理函数**：HandlePredatorTuck 行 2597
- **参数 / 原语**：—　|　OnDeckSelected()
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `TuckACardFromDeckIfSmaller_Decision` | 掠食 | 塞牌 | — | — |

## 4. 处理类 · 玩家决策（填参数 / 二选一）

### DECIDE.1 抽牌（DrawBirds* 及抽卡族）（44 个）

- **怎么点**：picks≤0 或单候选 → OnDeckSelected 抽牌堆；否则点托盘卡一次；满 → NEXT；两次没涨 → 停
- **处理函数**：HandleDrawBirds 行 2643
- **参数 / 原语**：picks（0=牌堆）　|　OnDeckSelected() / DrawPick.ClickById
- **⚠ 他人**：8 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersDrawABirdFromDeck_Decision` | YesNo | 抽卡 | ⚠他人·AllPlayers | — |
| `AllPlayersDrawABirdFromDeckAndGainFromSupplyYouDrawTwo_Decision` | YesNo | 抽卡/取食 | ⚠他人·AllPlayers | — |
| `AllPlayersDrawCardsFromDeckYouDrawAdditional_Decision` | YesNo | 抽卡 | ⚠他人·AllPlayers | — |
| `BaseConditionDraftCardFromDeck_Decision` | 纯等待 | 抽卡 | — | — |
| `ConditionDrawBirdsFromDeck_Decision` | 纯等待 | 抽卡 | — | — |
| `DraftBirdDraw_Decision` | PickN | 抽卡 | — | — |
| `DraftMultipleBirdsFromDeckUntilConditionNotMet_Decision` | 选项 | 抽卡 | — | — |
| `Draw2CardsFromDeckKeepOneTuckOther_Decision` | Confirm | 抽卡 | — | — |
| `DrawABirdFromDeckTradeCardWithTrayAllOtherPlayersDraw_Decision` | YesNo | 抽卡 | ⚠他人·AllOtherPlayers | — |
| `DrawAllBirdsFromTray_Decision` | YesNo | 抽卡 | — | — |
| `DrawAndDiscardCardFromTheDeckGainFoodAndCacheIfConditionMet_Decision` | Toggle | 抽卡/弃/储食 | — | — |
| `DrawAndDiscardCardFromTheDeckGainFoodIfConditionMet_Decision` | Toggle | 抽卡/弃 | — | — |
| `DrawBirdFromDiscardPile_Decision` | PickN | 抽卡 | — | — |
| `DrawBirds_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsDiscardAtEndOfTurnIfYouDo_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsFromDeck_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsFromDeckAndGainFromSupply_Decision` | PickN | 抽卡/取食 | — | — |
| `DrawBirdsFromDeckThanDrawAdditionalFromDeckOrTray_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsFromTray_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsFromTrayMayRefillFirst_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsKeepOne_Decision` | PickN | 抽卡 | — | — |
| `DrawBirdsThenOthersConditionDrawBirds_Decision` | YesNo | 抽卡/抽卡 | — | — |
| `DrawCardForEveryBirdWithEggInColumnKeepOneDiscardRest_Decision` | PickN | 抽卡 | — | — |
| `DrawCardForEveryBirdWithEggInHabitatKeepOneDiscardRest_Decision` | PickN | 抽卡 | — | — |
| `DrawCardFromDeckThenTuckCardFromHand_Decision` | PickN | 抽卡/塞牌 | — | — |
| `DrawCardsAllOtherPlayersDrawABirdFromDeck_Decision` | PickN | 抽卡 | ⚠他人·AllOtherPlayers | — |
| `DrawCardsAndTuckAnyNumberBehindBird_Decision` | PickN | 抽卡/塞牌 | — | — |
| `DrawCardsChooseOneKeepOrTuck_Decision` | PickN | 抽卡,塞牌 | — | — |
| `DrawCardsEachPlayerSelectsOneYouKeepExtra_Decision` | PickN | 抽卡 | ⚠他人·临时回合 | — |
| `DrawCardsForEmptySlotsInRowDiscardTurnEnd_Decision` | PickN | 抽卡 | — | — |
| `DrawCardsForEveryXEggsInHabitatThenTuckCardsFromHand_Decision` | Confirm | 抽卡/塞牌 | — | — |
| `DrawCardsFromDeckForEachActionTypeKeepOrTuckOne_Decision` | Confirm | 抽卡,塞牌 | — | — |
| `DrawCardsFromDeckKeepAndPutTheOthersOnTopOfDeck_Decision` | YesNo | 抽卡 | — | — |
| `DrawCardsFromDeckKeepOrTuckOneIfHabitatMatches_Decision` | Confirm | 抽卡,塞牌 | — | — |
| `DrawCardsFromDeckKeepTuckAndDiscardRest_Decision` | Confirm | 抽卡/弃 | — | — |
| `DrawCardsFromDeckKeepTuckGiveToOtherPlayerAndDiscardRest_Decision` | Confirm | 抽卡/弃 | ⚠他人·资源 | — |
| `DrawCardsFromDeckTuckCardsFromHand_Decision` | Confirm | 抽卡 | — | — |
| `DrawCardsTuckPartKeepWhatsLeft_Decision` | PickN | 抽卡 | — | — |
| `DrawFaceUpCardFromTrayTuckBehindBirdIfWingspanLessThan_Decision` | PickN | 抽卡 | — | — |
| `DrawFaceupCardsThatLiveInHabitat_Decision` | PickN | 抽卡 | — | — |
| `DrawMiddleBirdFromTray_Decision` | PickN | 抽卡 | — | — |
| `DrawTwoCardsFromDeckKeepOneGiveOtherToAnotherPlayer_Decision` | YesNo | 抽卡 | ⚠他人·资源 | — |
| `DrawUntilNonHabitatBirdAndCacheFoodForEach_Decision` | 选项 | 抽卡/储食 | — | `CacheFoodOnBird_Decision`（猜） |
| `ShuffleDiscardDrawCardsChooseOneKeepOrTuck_Decision` | Confirm | 抽卡,塞牌 | — | — |

### DECIDE.2 产蛋 / 弃蛋 / 移蛋（蛋族，要选目标鸟）（34 个）

- **怎么点**：给 eggs 就逐个点鸟卡；额度满 → NEXT；一只可点的鸟都没有 → 自动提交；唯一目标窗先放满再 AcceptButtonClicked
- **处理函数**：HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- **参数 / 原语**：eggs=[鸟id…]　|　SelectBirdViaDecision(id)
- **⚠ 他人**：7 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersDiscardEggFromHabitatToGainFoodFromSupply_Decision` | YesNo | 弃/取食 | ⚠他人·AllPlayers | `GainFoodFromSupply_Decision`（同名） |
| `AllPlayersDiscardEggsToDrawCardsFromDeck_Decision` | YesNo | 弃/抽卡 | ⚠他人·AllPlayers | `DrawBirdsFromDeck_Decision`（猜） |
| `AllPlayersLayEggOnAnyBirdWithNestType_Decision` | YesNo | 产蛋 | ⚠他人·AllPlayers | — |
| `AllPlayersLayEggOnEachBirdWithNestType_Decision` | YesNo | 产蛋 | ⚠他人·AllPlayers | — |
| `AllPlayersLayEggsYouLayAdditional_Decision` | YesNo | 产蛋 | ⚠他人·AllPlayers | — |
| `BaseLayEggs_Decision` | PickN | 产蛋 | — | — |
| `DiscardAllEggsFromBirdWithNestTypeToTuckTwiceAsManyCards_Decision` | 纯等待 | 弃/塞牌 | — | — |
| `DiscardEggFromHabitatToGainFoodFromSupply_Decision` | PickN | 弃/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `DiscardEggOtherBirdsGainFoodFromSupply_Decision` | PickN | 弃 | — | — |
| `DiscardEggs_Decision` | PickN | 弃 | — | — |
| `DiscardEggsFromColumnAndRowToCacheFood_Decision` | Confirm | 弃/储食 | — | `CacheFoodOnBird_Decision`（猜） |
| `DiscardEggsFromHabitatToPlayBirdInHabitat_Decision` | 选项 | 弃/出牌 | — | `PlayBird_Decision`（交 play_bird） |
| `DiscardEggsToDrawCardsFromTheDeck_Decision` | PickN | 弃/抽卡 | — | `DrawBirdsFromDeck_Decision`（猜） |
| `DiscardEggToDrawTwoCards_Decision` | PickN | 弃/抽卡 | — | — |
| `DiscardEggToGainFoodFromSupply_Decision` | PickN | 弃/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `DiscardEggToPlayBirdInHabitat_Decision` | PickN | 弃/出牌 | — | `PlayBird_Decision`（交 play_bird） |
| `GiveOrKeepEgg_Decision` | YesNo | 给,保留 | ⚠他人·资源 | — |
| `LayEggOnAnAdjacentBird_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnAnotherBird_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnAnotherBirdInColumn_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnAnotherBirdOverrideLimit_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdIfBirdHasEggsAmount_Decision` | Confirm | 产蛋 | — | — |
| `LayEggOnBirdIfFoodConditionMet_Decision` | Confirm | 产蛋 | — | — |
| `LayEggOnBirdIfTotalEggCountConditionMet_Decision` | Confirm | 产蛋 | — | — |
| `LayEggOnBirdInHabitat_Decision` | PickN | 产蛋 | — | — |
| `LayEggOnBirdsInColumn_Decision` | YesNo | 产蛋 | — | — |
| `LayEggs_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnAnyBird_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnBirdOrGainFoodFromBirdFeeder_Decision` | Toggle | 产蛋,取食 | — | — |
| `LayEggsOnBirds_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnContiguousGroupOfBirdsWithSameNestType_Decision` | 选项 | 产蛋 | — | — |
| `LayEggsOnMats_Decision` | PickN | 产蛋 | — | — |
| `LayEggsOnThisBirdAllOtherPlayersLayEggOnBirdWithNestType_Decision` | Confirm | 产蛋 | ⚠他人·AllOtherPlayers | — |
| `MoveEggToAdjacentBirdToDrawCard_Decision` | PickN | 移动/抽卡 | — | `DrawBirds_Decision`（猜） |

### DECIDE.3 弃食物（DiscardFood* / 弃 N 个任意食物）（22 个）

- **怎么点**：按 foods 顺序按六种食物按钮（虫/麦/果/鱼/鼠/蜜），每按一个记一次；满 → NEXT；没给 foods → 停
- **处理函数**：HandleDiscardFood 行 1940
- **参数 / 原语**：foods=[…]　|　PressButtonField
- **⚠ 他人**：1 个　**备注**：口径③：前半段弃食物 → 要模型决策（弃几个、弃什么影响随机性）。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersDiscard1FoodToLayEggs_Decision` | YesNo | 弃/产蛋 | ⚠他人·AllPlayers | `LayEggs_Decision`（实测） |
| `BaseDiscardAnyNumberOfAnyFood_Decision` | 选项 | 弃 | — | — |
| `Discard1FoodToGain1FoodFromSupply_Decision` | YesNo | 弃/取食 | — | — |
| `Discard1FoodToLayEggs_Decision` | YesNo | 弃/产蛋 | — | `LayEggs_Decision`（实测） |
| `Discard1FoodToLayEggsOnBird_Decision` | Confirm | 弃/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜·口径③） |
| `DiscardAllFoodToTuckCardsFromDeckBehindBird_Decision` | Confirm | 弃/塞牌 | — | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） |
| `DiscardAnyNumberOfAnyFoodToDrawThatManyCards_Decision` | 选项 | 弃/抽卡 | — | — |
| `DiscardFood_Decision` | Toggle | 弃 | — | — |
| `DiscardFoodOrCardToGainEgg_Decision` | Toggle | 弃/取食 | — | — |
| `DiscardFoodToGainFoodFromBirdFeeder_Decision` | YesNo | 弃/取食 | — | `GainFoodFromBirdFeeder_Decision`（同名） |
| `DiscardFoodToGainFoodFromSupply_Decision` | PickN | 弃/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `DiscardFoodToLay2Eggs_Decision` | Confirm | 弃/产蛋 | — | — |
| `DiscardFoodToLayEggsOnBird_Decision` | 选项 | 弃/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜·口径③） |
| `DiscardFoodToPlayBirdInHabitat_Decision` | Toggle | 弃/出牌 | — | `PlayBird_Decision`（交 play_bird） |
| `DiscardFoodToTuck2CardsFromDeck_Decision` | Confirm | 弃/塞牌 | — | — |
| `DiscardFoodToTuckCardFromTray_Decision` | Confirm | 弃/塞牌 | — | — |
| `DiscardFoodToTuckCardsFromDeck_Decision` | 选项 | 弃/塞牌 | — | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） |
| `DiscardFoodToTuckCardsFromDeckGainFoodFromBirdfeederIfYouDo_Decision` | 选项 | 弃/塞牌 | — | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（猜） |
| `DiscardFoodType_Decision` | YesNo | 弃 | — | — |
| `DiscardSpecificAmountOfAnyFood_Decision` | 选项 | 弃 | — | — |
| `DiscardSpecifiedFoodToLayEggsOnBird_Decision` | 无选项 | 弃/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜·口径③） |
| `UniversalDiscardFood_Decision` | 选项 | 弃 | — | — |

### DECIDE.4 选玩家（*ChoosePlayer*）（17 个）

- **怎么点**：窗上已预选 → NEXT；否则 player=<id> 调 PlayerSelected(PlayerButton) → NEXT（不点头像）
- **处理函数**：HandleChoosePlayer 行 2519
- **参数 / 原语**：player=<玩家id>　|　PlayerSelected(PlayerButton)
- **⚠ 他人**：16 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseChooseOtherPlayer_Decision` | Toggle | 选 | ⚠他人·资源 | — |
| `BaseChooseOtherPlayerActions_Decision` | Toggle | 选 | ⚠他人·资源 | — |
| `BaseChooseOtherPlayerStats_Decision` | Toggle | 选 | ⚠他人·资源 | — |
| `ChooseOtherPlayerActionsAndCacheFood_Decision` | Toggle | 选/储食 | ⚠他人·资源 | `CacheFoodOnBird_Decision`（猜） |
| `ChooseOtherPlayerActionsAndLayEggs_Decision` | Toggle | 选/产蛋 | ⚠他人·资源 | `LayEggs_Decision`（实测） |
| `ChooseOtherPlayerActionsAndTuckCardsFromDeck_Decision` | Toggle | 选/塞牌 | ⚠他人·资源 | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） |
| `ChooseOtherPlayerActionsAndTuckDrawCards_Decision` | Toggle | 选/塞牌 | ⚠他人·资源 | — |
| `ChooseOtherPlayerAskForEgg_Decision` | Toggle | 选 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerBothDrawCardsFromDeck_Decision` | Toggle | 选 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerBothGainFoodFromSupply_Decision` | Toggle | 选 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerGiveBirdCardAndPay_Decision` | Toggle | 选/支付 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerGiveFood_Decision` | Toggle | 选 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerToBothLayEggs_Decision` | Toggle | 选/产蛋 | ⚠他人·临时回合 | — |
| `ChooseOtherPlayerToGainFoodFromBirdFeederTuckCardsFromDeckIfYouDo_Decision` | PickN | 选/取食 | ⚠他人·临时回合 | `GainFoodFromBirdFeeder_Decision`（猜） |
| `ChooseOtherPlayerToLayEggsDrawCardsIfYouDo_Decision` | Toggle | 选/产蛋 | ⚠他人·临时回合 | `LayEggs_Decision`（猜） |
| `ChoosePlayerPredatorsAndCacheFood_Decision` | Toggle | 选/储食 | — | `CacheFoodOnBird_Decision`（猜） |
| `GenericChooseOtherPlayer_Decision` | Toggle | 选 | ⚠他人·资源 | — |

### DECIDE.5 抽奖励卡（DrawBonusCards*）（15 个）

- **怎么点**：点奖励卡一次 → 排队 NEXT；多张时用 picks 指定
- **处理函数**：HandleDrawBonusCards 行 2811
- **参数 / 原语**：picks=[奖励卡id]　|　ClickBonusById
- **⚠ 他人**：2 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseDrawBonusCardFromDeck_Decision` | PickN | 抽奖励卡 | — | — |
| `DrawBonusAndDiscardUpToXTimesToDrawNewOne_Decision` | 选项 | 抽奖励卡/弃/抽卡 | — | — |
| `DrawBonusCardFromDeck_Decision` | PickN | 抽奖励卡 | — | — |
| `DrawBonusCards_Decision` | PickN | 抽奖励卡 | — | — |
| `DrawBonusCardsFromDeckToCopyFromAutoma_Decision` | 选项 | 抽奖励卡/复制能力 | — | — |
| `DrawBonusCardsKeepGiveToOtherPlayer_Decision` | YesNo | 抽奖励卡 | ⚠他人·资源 | — |
| `DrawBonusCardsKeepOneScoreOneByLayingEggs_Decision` | Confirm | 抽奖励卡 | — | — |
| `DrawBonusCardsOthersMayDiscardResourcesToDoTheSame_Decision` | YesNo | 抽奖励卡 | ⚠他人·临时回合 | — |
| `DrawBonusCardsThenDiscardFromAll_Decision` | 选项 | 抽奖励卡/弃 | — | — |
| `DrawBonusCardThanDiscardFoodToDrawMoreKeepOne_Decision` | PickN | 抽奖励卡/抽卡 | — | — |
| `DrawBonusCardThenDrawBirdsKeepOne_Decision` | PickN | 抽奖励卡/抽卡 | — | — |
| `DrawBonusCardThenDrawCardOrLayEgg_Decision` | PickN | 抽奖励卡/抽卡,产蛋 | — | — |
| `DrawBonusCardThenGainFoodBirdfeeder_Decision` | PickN | 抽奖励卡/取食 | — | — |
| `DrawBonusCardThenGainFoodLayEggOrDrawCard_Decision` | PickN | 抽奖励卡/取食,抽卡 | — | — |
| `DrawBonusKeepOneDiscardFoodToKeepBoth_Decision` | 选项 | 抽奖励卡/保留 | — | — |

### DECIDE.6 供应堆取食 · 自选（GainFood*FromSupply 任选 / 交换 / 两段式）（11 个）

- **怎么点**：按 foods 顺序按 chosenFoodButtons/availableFoodTypes；校验已选数；满 → NEXT；没给 foods → 停
- **处理函数**：HandleSupplyFood 行 2021
- **参数 / 原语**：foods=[…]　|　PressButtonField
- **⚠ 他人**：2 个　**备注**：固定食物（非自选）不在这里 → 见 supply_fixed。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersGainChosenFoodFromSupply_Decision` | PickN | 取食 | ⚠他人·AllPlayers | — |
| `CountEggsAndGainFoodFromSupplyMayCache_Decision` | PickN | 取食 | — | `GainFoodFromSupply_Decision`（猜） |
| `Gain1FoodFromSupplyGainedThisTurn_Decision` | PickN | 取食 | — | — |
| `GainFoodFromSupplyForEachFoodTypeOtherPlayerHas_Decision` | 选项 | 取食 | ⚠他人·资源 | — |
| `GainFoodFromSupplyLayEggAndDrawCardFromDeck_Decision` | 纯等待 | 取食/抽卡 | — | `DrawBirdsFromDeck_Decision`（猜） |
| `GainFoodFromSupplyLayEggAndDrawCardFromDeckIfAllActionsUsed_Decision` | 纯等待 | 取食/抽卡 | — | `DrawBirdsFromDeck_Decision`（猜） |
| `GainFoodFromSupplyOneByOne_Decision` | 选项 | 取食 | — | — |
| `GainFoodFromSupplyOr_Decision` | PickN | 取食 | — | — |
| `GainFoodFromSupplyOrExchange_Decision` | Toggle | 取食 | — | — |
| `GainFoodFromSupplyOrTuckCardFromDeckBehindThisBird_Decision` | Toggle | 取食,塞牌 | — | — |
| `TakeFoodFromSupplyAndCache_Decision` | PickN | 取食/储食 | — | — |

### DECIDE.7 投食器取食（GainFood*FromFeeder）（9 个）

- **怎么点**：点骰取食（PickDieForFood），双面骰再补选面；骰面不够且 RerollButton 可用 → 先刷新
- **处理函数**：HandleFeederFood 行 3374
- **参数 / 原语**：foods=[…]　|　PickDieForFood
- **⚠ 他人**：3 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersGainFoodFromBirdfeeder_Decision` | YesNo | 取食 | ⚠他人·AllPlayers | — |
| `BaseGainFoodFromBirdFeeder_Decision` | PickN | 取食 | — | — |
| `Gain1FoodFromBirdFeederMayCache_Decision` | Toggle | 取食 | — | — |
| `GainDiceFromBirdFeederCacheOneOfThem_Decision` | PickN | 取食 | — | — |
| `GainFoodFromBirdFeeder_Decision` | PickN | 取食 | — | — |
| `GainFoodFromBirdFeederIfMoreFoodThanNeighbors_Decision` | PickN | 取食 | ⚠他人·资源 | — |
| `GainFoodFromBirdFeederIfPairOfSameFace_Decision` | PickN | 取食 | — | — |
| `GainFoodFromBirdfeederKeepHalfDistributeRest_Decision` | Confirm | 取食 | ⚠他人·资源 | — |
| `GainFoodNotPresentInBirdfeeder_Decision` | PickN | 取食 | — | — |

### DECIDE.8 选奖励卡（*BonusCards*）（8 个）

- **怎么点**：点奖励卡一次 → 排队 NEXT；没给 picks → 列候选（含卡面文本）→ 停
- **处理函数**：HandleBonusChoose 行 2980
- **参数 / 原语**：picks=[奖励卡id]　|　BonusCardView.OnPointerClick
- **⚠ 他人**：1 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseDrawBonusCardsFromDeck_Decision` | 选项 | 抽奖励卡 | — | — |
| `ChooseBonusCards_Decision` | PickN | 选 | — | — |
| `ChooseOtherPlayersBonusBirdsAndDrawBonusCards_Decision` | Toggle | 选/抽奖励卡 | ⚠他人·资源 | `DrawBonusCards_Decision`（同名） |
| `DiscardAnyNumberOfAnyFoodToDrawMoreBonusCards_Decision` | 选项 | 弃/抽奖励卡 | — | — |
| `DiscardBonusCards_Decision` | 选项 | 弃 | — | — |
| `DiscardResourcesToDrawBonusCards_Decision` | Toggle | 弃/抽奖励卡 | — | `DrawBonusCards_Decision`（同名） |
| `DrawAndDiscardBonusCardsScore1ByCachingFood_Decision` | Confirm | 抽卡/弃 | — | — |
| `GenericChooseBonusCards_Decision` | PickN | 选 | — | — |

### DECIDE.9 弃手牌（DiscardBirds* / DiscardCardTo*）（7 个）

- **怎么点**：点一次选中 → 再点一次确认 → 排队 NEXT（第 3 次会点回手里）
- **处理函数**：HandleDiscardHand 行 2924
- **参数 / 原语**：picks=[卡id]　|　ClickHandCard(id) ×2
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `DiscardBirds_Decision` | PickN | 弃 | — | — |
| `DiscardBirdsKeepOne_Decision` | PickN | 弃 | — | — |
| `DiscardBirdsTurnEndKeepOne_Decision` | PickN | 弃 | — | — |
| `DiscardCardToGainFoodFromSupply_Decision` | PickN | 弃/取食 | — | `GainFoodFromSupply_Decision`（同名） |
| `DiscardCardToLayEggsOnBird_Decision` | PickN | 弃/产蛋 | — | `LayEggOnCurrentBird_Decision`（猜·口径③） |
| `DiscardCardToLayEggsOnBirdWithSameNestType_Decision` | PickN | 弃/产蛋 | — | `LayEggsOnBirdWithSameNestType_Decision`（同名） |
| `DiscardCardToPlayBirdInHabitat_Decision` | PickN | 弃/出牌 | — | `PlayBird_Decision`（交 play_bird） |

### DECIDE.10 复制能力（Copy*Power*）（5 个）

- **怎么点**：列 otherPlayerBirdsAvailable → birds=[id] → 点该鸟 → 等 powerCopied → NEXT
- **处理函数**：HandleCopy 行 3241
- **参数 / 原语**：birds=[鸟id]　|　BirdCardView.OnCardSelected(view)
- **⚠ 他人**：3 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `CopyBonusCardFromAnotherPlayer_Decision` | 选项 | 复制能力 | — | — |
| `CopyBrownPowerFromOtherPlayerHabitat_Decision` | 选项 | 复制能力 | ⚠他人·资源 | — |
| `CopyWhitePowerFromNeighbors_Decision` | 纯等待 | 复制能力 | ⚠他人·资源 | — |
| `CopyYellowPowerFromSelfOrNeighbors_Decision` | 选项 | 复制能力 | ⚠他人·资源 | — |
| `DrawAndDiscardCardFromTheDeckCopyItsPowerIfConditionMet_Decision` | Toggle | 抽卡/弃 | — | — |

### DECIDE.11 手牌选择（弃卡 / 塞手牌通用）（3 个）

- **怎么点**：手牌点两次；额度满 → NEXT
- **处理函数**：HandlePicks 行 1737
- **参数 / 原语**：picks=[卡id]　|　ClickHandCard(id)
- **⚠ 他人**：1 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `ChooseCardsToTuckKeepWhatsLeft_Decision` | PickN | 选/塞牌 | — | — |
| `ChooseCardToGiveToOtherPlayer_Decision` | Toggle | 选/给 | ⚠他人·资源 | — |
| `DiscardAnyNumberOfCardsFromHandToDrawThatManyPlusExtraCards_Decision` | 选项 | 弃/抽卡 | — | — |

### DECIDE.12 弃奖励卡换食（DiscardBonusCardToCacheFood*）（3 个）

- **怎么点**：bonus=keep → NEXT；bonus=discard → OnBonusChosenFromHandToDiscard → CacheFood()
- **处理函数**：HandleBonusDiscard 行 3070
- **参数 / 原语**：bonus=keep|discard　|　OnBonusChosenFromHandToDiscard
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `DiscardBonusCardThenDrawKeepAndDiscardOthers_Decision` | 选项 | 弃/抽卡/弃 | — | — |
| `DiscardBonusCardThenDrawKeepAndDiscardOthersThanDrawCards_Decision` | 选项 | 弃/抽卡/弃 | — | — |
| `DiscardBonusCardToCacheFoodFromSupplyOnBird_Decision` | 选项 | 弃/储食 | — | `CacheFoodOnBird_Decision`（猜） |

### DECIDE.13 保留（keep 字段）（3 个）

- **怎么点**：先按 picks 点满 → 按 keepToggle/_keepOneToggle/_cardsToKeep → NEXT
- **处理函数**：HandlePicks 行 1737
- **参数 / 原语**：keep=[卡id]　|　HandlePicks + keepToggle
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `KeepOneBonusOrDiscardFoodToKeepBoth_Decision` | Toggle | 保留,弃/保留 | — | — |
| `KeepOrTuckOneBird_Decision` | Toggle | 保留,塞牌 | — | — |
| `KeepOrTuckOneIfHabitatMatches_Decision` | Toggle | 保留,塞牌 | — | — |

### DECIDE.14 移鸟（MoveBird*）（2 个）

- **怎么点**：排除出发地后按 toward 按对应栖息地 Toggle；无可用目的地 → 停
- **处理函数**：Tick ⑤ 行 748-810（内联）
- **参数 / 原语**：toward=森林|草原|湿地　|　ToggleForest/Grassland/Wetland
- **⚠ 他人**：1 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `MoveBirdToOtherHabitat_Decision` | Toggle | 移动 | — | — |
| `MoveBirdToOtherPlayerHabitatDrawCards_Decision` | Toggle | 移动/抽卡 | ⚠他人·资源 | — |

### DECIDE.15 交易（TradeFoodFromSupply）（2 个）

- **怎么点**：give → 按 Give 面板食物按钮；receive → 按 Receive 面板；→ NEXT
- **处理函数**：HandleTrade 行 1600
- **参数 / 原语**：give / receive　|　ClickPanelFood
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `ReceiveFoodAndTuckCardsFromDeckIfNotReceivedEnough_Decision` | PickN | 塞牌 | — | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（猜） |
| `TradeFoodFromSupply_Decision` | Toggle | 交换 | — | — |

### DECIDE.16 选栖息地（ChooseHabitat*）（1 个）

- **怎么点**：按栖息地 Toggle（森林/草原/湿地）
- **处理函数**：Tick ⑦.9 行 1039-1082（Toggle 分支）
- **参数 / 原语**：branch/toward　|　Toggle*
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `ChooseHabitatWithNoEggsAndLayEggOnEachBird_Decision` | Toggle | 选/产蛋 | — | `LayEggOnEachBirdInHabitat_Decision`（猜） |

### DECIDE.17 抽奖励卡可弃换食（1 个）

- **怎么点**：读奖励卡抽牌列表 → picks 指定；收下则 NEXT
- **处理函数**：HandleBonusDraw 行 3159
- **参数 / 原语**：picks　|　ClickBonusById
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `DrawBonusMayDiscardBonusToCacheFoodFromSupplyOnBird_Decision` | PickN | 抽奖励卡/储食 | — | `CacheFoodOnBird_Decision`（猜） |

### DECIDE.18 选鸟卡（GenericChooseBirds）（1 个）

- **怎么点**：点卡一次（切换选中）；额度满 → NEXT
- **处理函数**：HandleChooseBirdsDiscard 行 2748
- **参数 / 原语**：picks　|　OnCardSelected(view)
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `GenericChooseBirds_Decision` | PickN | 选 | — | — |

### DECIDE.19 折扣 Or 窗（PlaySecondBirdInHabitatDiscountOr）（1 个）

- **怎么点**：少付 1 食物 or 少付 1 蛋 二选一（会出现 or 选择按钮 / 弃食物的 or 窗）→ 需要模型决策，不是直接继续
- **处理函数**：settle：HandleSecondBirdInHabitat 行 2899（只报候选）；执行：`play_bird(discount=麦｜蛋)` → `Entrypoint.PlayBird.cs` 的 `ApplyDiscount`（Phase 95 / 94 / 1052 / 1277）
- **参数 / 原语**：discount=麦｜蛋（传给 play_bird）　|　`_useFoodDiscountToggle` / `_useEggDiscountToggle` → `ApplyDiscount`
- **备注**：口径②：实测过，是「少付两种食物之一」的 Or 窗，多一步。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `PlaySecondBirdInHabitatDiscountOr_Decision` | Toggle | 出牌 | — | — |

### DECIDE.20 手牌换托盘卡（1 个）

- **怎么点**：picks 指定手牌（两次）+ 托盘（一次）
- **处理函数**：HandleSwap 行 1697
- **参数 / 原语**：picks　|　ClickHandCard / DrawPick
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `TradeCardFromHandWithTrayCard_Decision` | PickN | 交换 | — | — |

## 5. 只报告不代按（执行交 play_bird）

### REPORT.1 第二只鸟（PlaySecondBirdInHabitat / PlaySecondBirdInHabitatOr）（4 个）

- **怎么点**：列该行可打出的手牌后停；执行交 play_bird
- **处理函数**：HandleSecondBirdInHabitat 行 2899
- **参数 / 原语**：—　|　—
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `PlaySecondBirdInHabitat_Decision` | 纯等待 | 出牌 | — | — |
| `PlaySecondBirdInHabitatActivateBrownPower_Decision` | 纯等待 | 出牌 | — | — |
| `PlaySecondBirdInHabitatOr_Decision` | 纯等待 | 出牌 | — | — |
| `PlaySecondBirdInHabitatOrAndLayEggs_Decision` | 纯等待 | 出牌/产蛋 | — | `LayEggs_Decision`（实测） |

### REPORT.2 出牌流程 / 打出时能力（2 个）

- **怎么点**：只报告子状态与可放位置，不代按；执行交 play_bird
- **处理函数**：HandlePlayFlow 行 3204
- **参数 / 原语**：—　|　—
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `PlaceActionCubeUsedToPlayBirdInHabitatAndActivateIt_Decision` | Confirm | 放置/出牌 | — | `PlayBird_Decision`（交 play_bird） |
| `PlayerResourcesSetup_Decision` | Toggle | — | — | — |

## 6. 当前会停（存疑，放最后）

### STOP.1 储食（Cache*）（20 个）

- **怎么点**：只列 foodToCache/_cachedFoodOn/_foodType/_birdToCacheOn 等字段，不点
- **处理函数**：HandleFieldsOnly 行 1704（"储食"）
- **参数 / 原语**：—　|　—
- **⚠ 他人**：1 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `AllPlayersCacheFromPersonalSupplyOnBirdInHabitat_Decision` | YesNo | 储食 | ⚠他人·AllPlayers | — |
| `Cache1FoodFromPersonalSupplyAndDrawBirdFromDeck_Decision` | Confirm | 储食/抽卡 | — | — |
| `CacheFoodFromPersonalSupplyThenGainFoodFromBirdfeeder_Decision` | 选项 | 储食/取食 | — | — |
| `CacheFoodFromPersonalSupplyToLayEggOnBirdInHabitat_Decision` | 选项 | 储食/产蛋 | — | `LayEggOnEachBirdInHabitat_Decision`（猜） |
| `CacheFoodOnAnyBirdInHabitat_Decision` | Toggle | 储食 | — | — |
| `CacheFoodOnAnyBirdTuckCardFromHandIfYouDo_Decision` | Toggle | 储食 | — | — |
| `CacheFoodOnBird_Decision` | 选项 | 储食 | — | — |
| `CacheFoodOnBirdBasedOnCardsFromTrayCost_Decision` | 选项 | 储食 | — | — |
| `CacheFoodOnBirdOrTuckCardsFromHandThenTuckCardsFromDeck_Decision` | Toggle | 储食,塞牌/塞牌 | — | — |
| `CacheFoodOnBirds_Decision` | Toggle | 储食 | — | — |
| `CacheFoodOnBirdsExceptOne_Decision` | Toggle | 储食 | — | — |
| `CacheFoodOnBirdsInHabitat_Decision` | Toggle | 储食 | — | — |
| `CacheFoodTypeFromBirdfeeder_Decision` | PickN | 储食 | — | — |
| `CacheRolledFood_Decision` | 选项 | 储食 | — | — |
| `CacheThisRoundGoalOnBird_Decision` | Confirm | 储食 | — | — |
| `CacheUpToAmountOfDeclaredFoodOnBird_Decision` | 选项 | 储食 | — | — |
| `CacheUpToAmountOfFoodFromSupplyOnBird_Decision` | 选项 | 储食 | — | — |
| `CacheUpToAmountOfFoodOnBird_Decision` | 选项 | 储食 | — | — |
| `CacheUpToAmountOfFoodOnBirdFromSupplyIfDifferentFoodInPersonalSupply_Decision` | 选项 | 储食 | — | — |
| `CacheUpToAmountOfFoodOnBirdGainFoodFromBirdfeederForEach_Decision` | 选项 | 储食/取食 | — | — |

### STOP.2 其它选择窗（无已知点法）（12 个）

- **怎么点**：只报类名 + 字段，停
- **处理函数**：Tick ⑨ 未登记窗口（内联）
- **参数 / 原语**：—　|　—
- **⚠ 他人**：1 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseChooseFoodAmount_Decision` | PickN | 选 | — | — |
| `ChooseFoodAmountToGain_Decision` | PickN | 选/取食 | — | — |
| `ChooseFoodToCacheGainOther_Decision` | 选项 | 选/储食 | — | — |
| `ChooseFoodToGainFromAutoma_Decision` | 纯等待 | 选/取食 | — | — |
| `DiscardCardsFromTrayThenRefillLayEggIfConditionMet_Decision` | PickN | 弃/刷新托盘 | — | — |
| `DiscardCardsTrayAndDraw_Decision` | YesNo | 弃/抽卡 | — | — |
| `DiscardGainedFoodType_Decision` | PickN | 弃 | — | — |
| `DiscardNectarOrEggToGainCard_Decision` | Toggle | 弃/取食 | — | — |
| `DiscardResourceToGainDiceFromBirdFeederCacheOneOfThem_Decision` | Toggle | 弃/取食 | — | — |
| `EachPlayerMayGiveYouFoodToLayEggsYouTuckCardsFromDeck_Decision` | Confirm | 给/产蛋 | ⚠他人·临时回合 | `LayEggs_Decision`（猜） |
| `MayMoveFoodFromCachedToSupplyThenRollDiceAndCache_Decision` | Confirm | 移动/掷骰/储食 | — | — |
| `RemoveFoodBirdfeederGainFoodSupply_Decision` | PickN | 移除 | — | — |

### STOP.3 偷取 / 放置 / 支付 / 结算计分（12 个）

- **怎么点**：只列字段，不点（Steal / PlaceToken / ChooseResourceToPay / Resolve / Score）
- **处理函数**：HandleFieldsOnly 行 1704
- **参数 / 原语**：—　|　—
- **⚠ 他人**：4 个　**备注**：⚠ 偷取类见 §7。

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseResolveSpecialPowers_Decision` | 选项 | 结算 | — | — |
| `ChooseResourceToPay_Decision` | Toggle | 选/支付 | — | — |
| `PlaceTokenOnDuetMap_Decision` | 选项 | 放置 | — | — |
| `ResolveGameEndPowers_Decision` | 选项 | 结算 | — | — |
| `ResolveRoundEndPowers_Decision` | 选项 | 结算 | — | — |
| `ScoreBirdDoubleOnBonus_Decision` | Confirm | 计分 | — | — |
| `ScoreBonusCardFromDeckWithCachedFoodAndDiscard_Decision` | 选项 | 计分/弃 | — | — |
| `ScoreBonusCardWithCachedFood_Decision` | 选项 | 计分 | — | — |
| `SelectEggsToGiveAndPay_Decision` | PickN | 选/给/支付 | ⚠他人·资源 | — |
| `StealFoodFromNeighborsTheyGainFoodFromSupply_Decision` | 选项 | 偷取 | ⚠他人·临时回合 | — |
| `StealFoodFromPlayer_Decision` | 选项 | 偷取 | ⚠他人·临时回合 | — |
| `StealFoodFromPlayerAndCache_Decision` | Toggle | 偷取/储食 | ⚠他人·临时回合 | — |

### STOP.4 给食/给卡（只有 Give 面板）（7 个）

- **怎么点**：HandleTrade 需要 Give+Receive 同时存在；只有一侧 → 停
- **处理函数**：Tick ⑨ 未登记窗口（内联）
- **参数 / 原语**：—　|　—
- **⚠ 他人**：7 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseGiveFoodToOtherPlayer_Decision` | 纯等待 | 给 | ⚠他人·资源 | — |
| `GiveCardToAnotherPlayerTakeResources_Decision` | Toggle | 给/取食 | ⚠他人·资源 | — |
| `GiveChosenFoodToOtherPlayerToLayEggsOnBird_Decision` | 按钮 | 给/产蛋 | ⚠他人·临时回合 | `LayEggOnCurrentBird_Decision`（猜·口径③） |
| `GiveFoodToLayEggsOnAnyBird_Decision` | 按钮 | 给/产蛋 | ⚠他人·临时回合 | `LayEggs_Decision`（实测） |
| `GiveFoodToOtherPlayerToLayEggsOnBirdOrGainFoodFromBirdFeeder_Decision` | Toggle | 给/产蛋,取食 | ⚠他人·临时回合 | `LayEggsOnBirdOrGainFoodFromBirdFeeder_Decision`（同名） |
| `GiveFoodToOtherPlayerToLayEggsOnThisBird_Decision` | Toggle | 给/产蛋 | ⚠他人·临时回合 | `LayEggOnCurrentBird_Decision`（猜） |
| `GiveFoodToOtherPlayerToTuckFromDeckAndLayEggsOnBird_Decision` | PickN | 给/塞牌/产蛋 | ⚠他人·临时回合 | `LayEggOnCurrentBird_Decision`（猜·口径③） |

### STOP.5 无字段形态（按指纹该能自动，但代码没分支）（7 个）

- **怎么点**：停（纯等待 / Confirm / PickN / 选项 且名字没命中任何分支）
- **处理函数**：Tick ⑨ 未登记窗口（内联）
- **参数 / 原语**：—　|　—
- **⚠ 他人**：3 个

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BaseSelectBird_Decision` | PickN | 选 | — | — |
| `DistributeFoodBetweenPlayers_Decision` | 选项 | — | ⚠他人·临时回合 | — |
| `GainOneIfYouGainedOtherThisTurn_NotYetActivated_Decision` | 无选项 | 取食 | — | — |
| `GetBonusCardFromDiscardedDeck_Decision` | 选项 | 获取 | — | — |
| `PickBonusCard_Decision` | 选项 | — | — | — |
| `SelectBirdToGiveToAPlayer_Decision` | PickN | 选/给 | ⚠他人·资源 | — |
| `SelectFoodToGiveToAPlayer_Decision` | 选项 | 选/给 | ⚠他人·资源 | — |

### STOP.6 额外打一只鸟（PlayAnotherBird*）（4 个）

- **怎么点**：文档写「报告候选」，代码里没有分支 → 实际停在「未登记窗口」
- **处理函数**：Tick ⑨ 未登记窗口（内联）
- **参数 / 原语**：—　|　—
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `BasePlayAnotherBird_Decision` | 纯等待 | 出牌 | — | — |
| `PlayAnotherBird_Decision` | 纯等待 | 出牌 | — | — |
| `PlayAnotherBirdIfAllActionsUsed_Decision` | 纯等待 | 出牌 | — | — |
| `PlayAnotherBirdInHabitat_Decision` | 纯等待 | 出牌 | — | — |

### STOP.7 未登记（1 个）

- **怎么点**：停 + trace
- **处理函数**：Tick ⑨ 未登记窗口（内联）
- **参数 / 原语**：—　|　—
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `Or_Decision` | — | — | — | — |

### STOP.8 非能力窗（1 个）

- **怎么点**：不属于能力链，settle 不管
- **处理函数**：—
- **参数 / 原语**：—　|　—
- 备注：—

| 决策类 | 形态 | 步骤 | ⚠ | 后半段猜（→ 新窗） |
|---|---|---|---|---|
| `PlayBird_Decision` | 非能力 | 出牌 | — | — |

## 7. 影响其他玩家的决策（⚠ 标记）

> 口径：**影响到其他玩家** = 会让其他玩家在自己的临时回合里做动作（拿食 / 抽牌 / 下蛋 / 弃牌 / 掷骰 / 给东西…）。这种窗结算完回到自己回合时，会**再弹一次 `IncomingInterjectionTurnAnnouncement_Popup` 回合横幅**，所以要**额外调用一次 `wait_turn`** 来处理横幅（settle 自己只在 `WaitForOtherPlayer` 里发一次 C，横幅归 wait_turn）。

### 7.1 会让其他玩家做动作（临时回合 → 需额外一次 wait_turn）

**AllPlayers* —— 所有玩家都做（自己也做）**（21 个）：

- `AllPlayersCacheFromPersonalSupplyOnBirdInHabitat_Decision` ｜ 储食 ｜ HandleFieldsOnly 行 1704（"储食"）
- `AllPlayersDiscard1FoodToLayEggs_Decision` ｜ 弃食物 ｜ HandleDiscardFood 行 1940
- `AllPlayersDiscardEggFromHabitatToGainFoodFromSupply_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `AllPlayersDiscardEggsToDrawCardsFromDeck_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `AllPlayersDrawABirdFromDeckAndGainFromSupplyYouDrawTwo_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `AllPlayersDrawABirdFromDeck_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `AllPlayersDrawCardsFromDeckYouDrawAdditional_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `AllPlayersGain1FoodFromSupply1Egg1CardFromDeckYouGainTwice_Decision` ｜ 供应堆固定取食 ｜ HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- `AllPlayersGainChosenFoodFromSupply_Decision` ｜ 供应堆取食 · 自选 ｜ HandleSupplyFood 行 2021
- `AllPlayersGainFoodFromBirdfeeder_Decision` ｜ 投食器取食 ｜ HandleFeederFood 行 3374
- `AllPlayersGainFoodFromSupplyPlayerGainAdditionalFood_Decision` ｜ 供应堆固定取食 ｜ HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- `AllPlayersGainFoodFromSupplyPlayerLaysEggs_Decision` ｜ 供应堆固定取食 ｜ HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- `AllPlayersGainFoodFromSupply_Decision` ｜ 供应堆固定取食 ｜ HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- `AllPlayersLayEggOnAnyBirdWithNestType_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `AllPlayersLayEggOnEachBirdWithNestType_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `AllPlayersLayEggsYouLayAdditional_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `AllPlayersTuckCardFromHandAndCacheFoodFromPersonalSupplyOnBirdInHabitat_Decision` ｜ 塞牌 ｜ HandleTuck 行 1864
- `AllPlayersTuckCardFromHandBehindBirdInHabitatIfYouDoTuckCardFromDeck_Decision` ｜ 塞牌 ｜ HandleTuck 行 1864
- `RollDiceAndCacheAllPlayersMayDiscardCardToGainFoodFromSupply_Decision` ｜ 掷骰 ｜ Tick ⑦.8 行 924-953（内联）
- `TuckCardBehindBirdAllPlayersGainFoodIfYouDo_Decision` ｜ 塞牌 ｜ HandleTuck 行 1864
- `TuckCardFromHandBehindBirdAllPlayersGainFoodFromBirdfeederIfYouDo_Decision` ｜ 塞牌 ｜ HandleTuck 行 1864

**AllOtherPlayers* —— 只其他玩家做（自己不动）**（5 个）：

- `DrawABirdFromDeckTradeCardWithTrayAllOtherPlayersDraw_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `DrawCardsAllOtherPlayersDrawABirdFromDeck_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `LayEggsOnThisBirdAllOtherPlayersLayEggOnBirdWithNestType_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `MayResetBirdfeederGainFoodTypesAllOtherPlayersGainFoodFromSupplyIfYouDo_Decision` ｜ 重置投食器 ｜ HandleFeederReroll 行 1664
- `TuckFromHandLayEggsOnThisBirdAllOtherPlayersLayEggs_Decision` ｜ 塞牌 ｜ HandleTuck 行 1864

**其它会让其他玩家做动作的窗（偷 / 给 / EachPlayer / PlayersWithFewest / 双方…）**（25 个）：

- `ChooseOtherPlayerAskForEgg_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerBothDrawCardsFromDeck_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerBothGainFoodFromSupply_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerGiveBirdCardAndPay_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerGiveFood_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerToBothLayEggs_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerToGainFoodFromBirdFeederTuckCardsFromDeckIfYouDo_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerToLayEggsDrawCardsIfYouDo_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `DistributeFoodBetweenPlayers_Decision` ｜ 无字段形态 ｜ Tick ⑨ 未登记窗口（内联）
- `DrawBonusCardsOthersMayDiscardResourcesToDoTheSame_Decision` ｜ 抽奖励卡 ｜ HandleDrawBonusCards 行 2811
- `DrawCardsEachPlayerSelectsOneYouKeepExtra_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `EachPlayerChooseDiceRollAndGainFood_Decision` ｜ 掷骰 ｜ Tick ⑦.8 行 924-953（内联）
- `EachPlayerMayGiveYouFoodToLayEggsYouTuckCardsFromDeck_Decision` ｜ 其它选择窗 ｜ Tick ⑨ 未登记窗口（内联）
- `GainFoodFromSupplyOtherPlayersDiscardEggToDoTheSame_Decision` ｜ 供应堆固定取食 ｜ HandleSupplyFood 行 2021（PickN 形态）/ Tick ② 行 718（YesNo 形态）
- `GiveChosenFoodToOtherPlayerToLayEggsOnBird_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `GiveFoodToLayEggsOnAnyBird_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `GiveFoodToOtherPlayerToLayEggsOnBirdOrGainFoodFromBirdFeeder_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `GiveFoodToOtherPlayerToLayEggsOnThisBird_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `GiveFoodToOtherPlayerToTuckFromDeckAndLayEggsOnBird_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `PlayersWithFewestHabitatBirdsDrawACard_Decision` ｜ 是/否确认 ｜ Tick ② 行 718-734（内联）
- `PlayersWithFewestHabitatBirdsGainFoodFromBirdfeeder_Decision` ｜ 是/否确认 ｜ Tick ② 行 718-734（内联）
- `ResetBirdfeederEachPlayerGainsFood_Decision` ｜ 重置投食器 ｜ HandleFeederReroll 行 1664
- `StealFoodFromNeighborsTheyGainFoodFromSupply_Decision` ｜ 偷取 / 放置 / 支付 / 结算计分 ｜ HandleFieldsOnly 行 1704
- `StealFoodFromPlayerAndCache_Decision` ｜ 偷取 / 放置 / 支付 / 结算计分 ｜ HandleFieldsOnly 行 1704
- `StealFoodFromPlayer_Decision` ｜ 偷取 / 放置 / 支付 / 结算计分 ｜ HandleFieldsOnly 行 1704

### 7.2 只涉及其他玩家资源 / 只读（对方不做动作，不切回合，一般不弹横幅）

- `BaseChooseOtherPlayerActions_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `BaseChooseOtherPlayerStats_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `BaseChooseOtherPlayer_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `BaseGiveFoodToOtherPlayer_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `ChooseCardToGiveToOtherPlayer_Decision` ｜ 手牌选择 ｜ HandlePicks 行 1737
- `ChooseOtherPlayerActionsAndCacheFood_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerActionsAndLayEggs_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerActionsAndTuckCardsFromDeck_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayerActionsAndTuckDrawCards_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `ChooseOtherPlayersBonusBirdsAndDrawBonusCards_Decision` ｜ 选奖励卡 ｜ HandleBonusChoose 行 2980
- `CopyBrownPowerFromOtherPlayerHabitat_Decision` ｜ 复制能力 ｜ HandleCopy 行 3241
- `CopyWhitePowerFromNeighbors_Decision` ｜ 复制能力 ｜ HandleCopy 行 3241
- `CopyYellowPowerFromSelfOrNeighbors_Decision` ｜ 复制能力 ｜ HandleCopy 行 3241
- `DrawBonusCardsKeepGiveToOtherPlayer_Decision` ｜ 抽奖励卡 ｜ HandleDrawBonusCards 行 2811
- `DrawCardsFromDeckKeepTuckGiveToOtherPlayerAndDiscardRest_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `DrawTwoCardsFromDeckKeepOneGiveOtherToAnotherPlayer_Decision` ｜ 抽牌 ｜ HandleDrawBirds 行 2643
- `GainFoodFromBirdFeederIfMoreFoodThanNeighbors_Decision` ｜ 投食器取食 ｜ HandleFeederFood 行 3374
- `GainFoodFromBirdfeederKeepHalfDistributeRest_Decision` ｜ 投食器取食 ｜ HandleFeederFood 行 3374
- `GainFoodFromSupplyForEachFoodTypeOtherPlayerHas_Decision` ｜ 供应堆取食 · 自选 ｜ HandleSupplyFood 行 2021
- `GenericChooseOtherPlayer_Decision` ｜ 选玩家 ｜ HandleChoosePlayer 行 2519
- `GiveCardToAnotherPlayerTakeResources_Decision` ｜ 给食/给卡 ｜ Tick ⑨ 未登记窗口（内联）
- `GiveOrKeepEgg_Decision` ｜ 产蛋 / 弃蛋 / 移蛋 ｜ HandleEggBirds 行 3609 / Tick ⑥ 行 812-838（内联）/ HandleBirds 行 1525
- `MoveBirdToOtherPlayerHabitatDrawCards_Decision` ｜ 移鸟 ｜ Tick ⑤ 行 748-810（内联）
- `ResetBirdfeederGetOneOfTypeCanGiveToOtherPlayer_Decision` ｜ 重置投食器 ｜ HandleFeederReroll 行 1664
- `SelectBirdToGiveToAPlayer_Decision` ｜ 无字段形态 ｜ Tick ⑨ 未登记窗口（内联）
- `SelectEggsToGiveAndPay_Decision` ｜ 偷取 / 放置 / 支付 / 结算计分 ｜ HandleFieldsOnly 行 1704
- `SelectFoodToGiveToAPlayer_Decision` ｜ 无字段形态 ｜ Tick ⑨ 未登记窗口（内联）

### 7.3 AllPlayers 与 AllOtherPlayers 对比（请核对）

| | `AllPlayers*`（自己也做） | `AllOtherPlayers*`（只别人做，自己不动） |
|---|---|---|
| 例子 | `AllPlayersGainFoodFromSupply_Decision`：**所有玩家**从供应堆获得 1 个固定食物 | `DrawCardsAllOtherPlayersDrawABirdFromDeck_Decision`：**其他所有玩家**各从牌库抽 1 张鸟，你自己不抽 |
| 你做不做 | 做。你自己也拿 1 个，窗口里也点自己的那份 | 不做。按钮只是「让别人抽」，你只看着 |
| 临时回合 | 你 → 其他玩家逐个临时回合 → 回你 → **弹横幅 → 多一次 wait_turn** | 其他玩家逐个临时回合（你不动）→ 回你 → **弹横幅 → 多一次 wait_turn** |
| 同族类比 | `GainFoodFromSupply_Decision`（只有你拿，无 ⚠）↔ `AllPlayersGainFoodFromSupply_Decision`（大家拿，⚠） | `DrawCardsFromDeck...`（只你抽）↔ `DrawCardsAllOtherPlayersDrawABirdFromDeck_Decision`（只别人抽，⚠） |
| 另一个 | `AllPlayersLayEggOnEachBirdWithNestType_Decision`：所有玩家在各自每张[巢型]鸟上产 1 蛋 | `LayEggsOnThisBirdAllOtherPlayersLayEggOnBirdWithNestType_Decision`：你在这只鸟产 1 蛋，其他玩家各在[巢型]鸟上产 1 蛋 |

## 8. 复合决策（And / To）第一段 + 后半段猜测

> 73 个类名带 `And`/`To` 且后半段紧跟已知动词。**只做第一段**；后半段游戏另开新窗，名字往往不等于原文后半段——下表「后半段猜」是按 04c 类名 / 实测记录 / 相似族给出的猜测（`猜` 待实测）。

| 完整类名 | 第一段 | 第二段（原文） | 后半段猜（独立决策名） | 第一段进哪个通道 |
|---|---|---|---|---|
| `AllPlayersDiscard1FoodToLayEggs_Decision` | `AllPlayersDiscard1Food` | LayEggs | `LayEggs_Decision`（实测） | 弃食物 |
| `AllPlayersDiscardEggFromHabitatToGainFoodFromSupply_Decision` | `AllPlayersDiscardEggFromHabitat` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 产蛋 / 弃蛋 / 移蛋 |
| `AllPlayersDiscardEggsToDrawCardsFromDeck_Decision` | `AllPlayersDiscardEggs` | DrawCardsFromDeck | `DrawBirdsFromDeck_Decision`（猜） | 产蛋 / 弃蛋 / 移蛋 |
| `AllPlayersTuckCardFromHandAndCacheFoodFromPersonalSupplyOnBirdInHabitat_Decision` | `AllPlayersTuckCardFromHand` | CacheFoodFromPersonalSupplyOnBirdInHabitat | `CacheFoodOnAnyBirdInHabitat_Decision`（猜） | 塞牌 |
| `CacheFoodFromPersonalSupplyToLayEggOnBirdInHabitat_Decision` | `CacheFoodFromPersonalSupply` | LayEggOnBirdInHabitat | `LayEggOnEachBirdInHabitat_Decision`（猜） | 储食 |
| `ChooseDiceForEachBirdWithEggInHabitatRollAndGainFood_Decision` | `ChooseDiceForEachBirdWithEggInHabitatRoll` | GainFood | `GainFoodFromBirdFeeder_Decision`（猜） | 掷骰 |
| `ChooseDiceRollAndCacheFoodIfAtLeastOneMatches_Decision` | `ChooseDiceRoll` | CacheFoodIfAtLeastOneMatches | `CacheRolledFood_Decision`（猜） | 掷骰 |
| `ChooseDiceRollAndGainFood_Decision` | `ChooseDiceRoll` | GainFood | `GainFoodFromBirdFeeder_Decision`（猜） | 掷骰 |
| `ChooseDiceRollAndGainFoodFromRolledOrOppositeFace_Decision` | `ChooseDiceRoll` | GainFoodFromRolledOrOppositeFace | `GainFoodFromBirdFeeder_Decision`（猜） | 掷骰 |
| `ChooseHabitatWithNoEggsAndLayEggOnEachBird_Decision` | `ChooseHabitatWithNoEggs` | LayEggOnEachBird | `LayEggOnEachBirdInHabitat_Decision`（猜） | 选栖息地 |
| `ChooseOtherPlayerActionsAndCacheFood_Decision` | `ChooseOtherPlayerActions` | CacheFood | `CacheFoodOnBird_Decision`（猜） | 选玩家 |
| `ChooseOtherPlayerActionsAndLayEggs_Decision` | `ChooseOtherPlayerActions` | LayEggs | `LayEggs_Decision`（实测） | 选玩家 |
| `ChooseOtherPlayerActionsAndTuckCardsFromDeck_Decision` | `ChooseOtherPlayerActions` | TuckCardsFromDeck | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） | 选玩家 |
| `ChooseOtherPlayersBonusBirdsAndDrawBonusCards_Decision` | `ChooseOtherPlayersBonusBirds` | DrawBonusCards | `DrawBonusCards_Decision`（同名） | 选奖励卡 |
| `ChooseOtherPlayerToGainFoodFromBirdFeederTuckCardsFromDeckIfYouDo_Decision` | `ChooseOtherPlayer` | GainFoodFromBirdFeederTuckCardsFromDeckIfYouDo | `GainFoodFromBirdFeeder_Decision`（猜） | 选玩家 |
| `ChooseOtherPlayerToLayEggsDrawCardsIfYouDo_Decision` | `ChooseOtherPlayer` | LayEggsDrawCardsIfYouDo | `LayEggs_Decision`（猜） | 选玩家 |
| `ChoosePlayerPredatorsAndCacheFood_Decision` | `ChoosePlayerPredators` | CacheFood | `CacheFoodOnBird_Decision`（猜） | 选玩家 |
| `CountEggsAndGainFoodFromSupplyMayCache_Decision` | `CountEggs` | GainFoodFromSupplyMayCache | `GainFoodFromSupply_Decision`（猜） | 供应堆取食 · 自选 |
| `Discard1FoodToLayEggs_Decision` | `Discard1Food` | LayEggs | `LayEggs_Decision`（实测） | 弃食物 |
| `Discard1FoodToLayEggsOnBird_Decision` | `Discard1Food` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 弃食物 |
| `DiscardAllFoodToTuckCardsFromDeckBehindBird_Decision` | `DiscardAllFood` | TuckCardsFromDeckBehindBird | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） | 弃食物 |
| `DiscardBonusCardToCacheFoodFromSupplyOnBird_Decision` | `DiscardBonusCard` | CacheFoodFromSupplyOnBird | `CacheFoodOnBird_Decision`（猜） | 弃奖励卡换食 |
| `DiscardCardToGainFoodFromSupply_Decision` | `DiscardCard` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 弃手牌 |
| `DiscardCardToLayEggsOnBird_Decision` | `DiscardCard` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 弃手牌 |
| `DiscardCardToLayEggsOnBirdWithSameNestType_Decision` | `DiscardCard` | LayEggsOnBirdWithSameNestType | `LayEggsOnBirdWithSameNestType_Decision`（同名） | 弃手牌 |
| `DiscardCardToPlayBirdInHabitat_Decision` | `DiscardCard` | PlayBirdInHabitat | `PlayBird_Decision`（交 play_bird） | 弃手牌 |
| `DiscardEggFromHabitatToGainFoodFromSupply_Decision` | `DiscardEggFromHabitat` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardEggsFromColumnAndRowToCacheFood_Decision` | `DiscardEggsFromColumnAndRow` | CacheFood | `CacheFoodOnBird_Decision`（猜） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardEggsFromHabitatToPlayBirdInHabitat_Decision` | `DiscardEggsFromHabitat` | PlayBirdInHabitat | `PlayBird_Decision`（交 play_bird） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardEggsToDrawCardsFromTheDeck_Decision` | `DiscardEggs` | DrawCardsFromTheDeck | `DrawBirdsFromDeck_Decision`（猜） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardEggToGainFoodFromSupply_Decision` | `DiscardEgg` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardEggToPlayBirdInHabitat_Decision` | `DiscardEgg` | PlayBirdInHabitat | `PlayBird_Decision`（交 play_bird） | 产蛋 / 弃蛋 / 移蛋 |
| `DiscardFoodToGainFoodFromBirdFeeder_Decision` | `DiscardFood` | GainFoodFromBirdFeeder | `GainFoodFromBirdFeeder_Decision`（同名） | 弃食物 |
| `DiscardFoodToGainFoodFromSupply_Decision` | `DiscardFood` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 弃食物 |
| `DiscardFoodToLayEggsOnBird_Decision` | `DiscardFood` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 弃食物 |
| `DiscardFoodToPlayBirdInHabitat_Decision` | `DiscardFood` | PlayBirdInHabitat | `PlayBird_Decision`（交 play_bird） | 弃食物 |
| `DiscardFoodToTuckCardsFromDeck_Decision` | `DiscardFood` | TuckCardsFromDeck | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（注释实测同型） | 弃食物 |
| `DiscardFoodToTuckCardsFromDeckGainFoodFromBirdfeederIfYouDo_Decision` | `DiscardFood` | TuckCardsFromDeckGainFoodFromBirdfeederIfYouDo | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（猜） | 弃食物 |
| `DiscardResourcesToDrawBonusCards_Decision` | `DiscardResources` | DrawBonusCards | `DrawBonusCards_Decision`（同名） | 选奖励卡 |
| `DiscardSpecifiedFoodToLayEggsOnBird_Decision` | `DiscardSpecifiedFood` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 弃食物 |
| `DrawBonusMayDiscardBonusToCacheFoodFromSupplyOnBird_Decision` | `DrawBonusMayDiscardBonus` | CacheFoodFromSupplyOnBird | `CacheFoodOnBird_Decision`（猜） | 抽奖励卡可弃换食 |
| `DrawUntilNonHabitatBirdAndCacheFoodForEach_Decision` | `DrawUntilNonHabitatBird` | CacheFoodForEach | `CacheFoodOnBird_Decision`（猜） | 抽牌 |
| `EachPlayerChooseDiceRollAndGainFood_Decision` | `EachPlayerChooseDiceRoll` | GainFood | `GainFoodFromBirdFeeder_Decision`（猜） | 掷骰 |
| `EachPlayerMayGiveYouFoodToLayEggsYouTuckCardsFromDeck_Decision` | `EachPlayerMayGiveYouFood` | LayEggsYouTuckCardsFromDeck | `LayEggs_Decision`（猜） | 其它选择窗 |
| `GainFoodFromSupplyLayEggAndDrawCardFromDeck_Decision` | `GainFoodFromSupplyLayEgg` | DrawCardFromDeck | `DrawBirdsFromDeck_Decision`（猜） | 供应堆取食 · 自选 |
| `GainFoodFromSupplyLayEggAndDrawCardFromDeckIfAllActionsUsed_Decision` | `GainFoodFromSupplyLayEgg` | DrawCardFromDeckIfAllActionsUsed | `DrawBirdsFromDeck_Decision`（猜） | 供应堆取食 · 自选 |
| `GiveChosenFoodToOtherPlayerToLayEggsOnBird_Decision` | `GiveChosenFoodToOtherPlayer` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 给食/给卡 |
| `GiveFoodToLayEggsOnAnyBird_Decision` | `GiveFood` | LayEggsOnAnyBird | `LayEggs_Decision`（实测） | 给食/给卡 |
| `GiveFoodToOtherPlayerToLayEggsOnBirdOrGainFoodFromBirdFeeder_Decision` | `GiveFoodToOtherPlayer` | LayEggsOnBirdOrGainFoodFromBirdFeeder | `LayEggsOnBirdOrGainFoodFromBirdFeeder_Decision`（同名） | 给食/给卡 |
| `GiveFoodToOtherPlayerToLayEggsOnThisBird_Decision` | `GiveFoodToOtherPlayer` | LayEggsOnThisBird | `LayEggOnCurrentBird_Decision`（猜） | 给食/给卡 |
| `GiveFoodToOtherPlayerToTuckFromDeckAndLayEggsOnBird_Decision` | `GiveFoodToOtherPlayerToTuckFromDeck` | LayEggsOnBird | `LayEggOnCurrentBird_Decision`（猜·口径③） | 给食/给卡 |
| `LayEggsOnBirdAndGainFoodFromSupply_Decision` | `LayEggsOnBird` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 批量下蛋 |
| `MoveEggToAdjacentBirdToDrawCard_Decision` | `MoveEggToAdjacentBird` | DrawCard | `DrawBirds_Decision`（猜） | 产蛋 / 弃蛋 / 移蛋 |
| `PlaceActionCubeUsedToPlayBirdInHabitatAndActivateIt_Decision` | `PlaceActionCubeUsed` | PlayBirdInHabitatAndActivateIt | `PlayBird_Decision`（交 play_bird） | 出牌流程 / 打出时能力 |
| `PlaySecondBirdInHabitatOrAndLayEggs_Decision` | `PlaySecondBirdInHabitatOr` | LayEggs | `LayEggs_Decision`（实测） | 第二只鸟 |
| `ReceiveFoodAndTuckCardsFromDeckIfNotReceivedEnough_Decision` | `ReceiveFood` | TuckCardsFromDeckIfNotReceivedEnough | `TuckCardsFromDeckBehindBirdOneByOne_Decision`（猜） | 交易 |
| `ResetBirdfeederRemoveAllDiceOfOneTypeAndLayEggsForEach_Decision` | `ResetBirdfeederRemoveAllDiceOfOneType` | LayEggsForEach | `LayEggs_Decision`（猜） | 重置投食器 |
| `RollDiceAndCacheAllPlayersMayDiscardCardToGainFoodFromSupply_Decision` | `RollDiceAndCacheAllPlayersMayDiscardCard` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 掷骰 |
| `RollDiceAndGainFoodFromRolledOrOppositeFace_Decision` | `RollDice` | GainFoodFromRolledOrOppositeFace | `GainFoodFromBirdFeeder_Decision`（猜） | 掷骰 |
| `RollDiceAndGainFoodFromSupply_Decision` | `RollDice` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 掷骰 |
| `RollDiceAndLayEgg_Decision` | `RollDice` | LayEgg | `LayEggOnCurrentBird_Decision`（猜） | 掷骰 |
| `RollDiceOutsideBirdfeederAndLayEgg_Decision` | `RollDiceOutsideBirdfeeder` | LayEgg | `LayEggOnCurrentBird_Decision`（猜） | 掷骰 |
| `RollUpToTimesAndDrawBonusCard_Decision` | `RollUpToTimes` | DrawBonusCard | `DrawBonusCards_Decision`（猜） | 掷骰 |
| `TuckACardFromHandToGainFoodFromSupply_Decision` | `TuckACardFromHand` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 塞牌 |
| `TuckACardFromHandToGainFoodFromSupplyOr_Decision` | `TuckACardFromHand` | GainFoodFromSupplyOr | `GainFoodFromSupplyOr_Decision`（同名） | 塞牌 |
| `TuckACardFromHandToLayEggOnAnyBird_Decision` | `TuckACardFromHand` | LayEggOnAnyBird | `LayEggs_Decision`（猜） | 塞牌 |
| `TuckACardFromHandToLayEggOnCurrentBird_Decision` | `TuckACardFromHand` | LayEggOnCurrentBird | `LayEggOnCurrentBird_Decision`（同名·口径③） | 塞牌 |
| `TuckCardFromHandAndCacheFoodFromPersonalSupplyOnBirdInHabitat_Decision` | `TuckCardFromHand` | CacheFoodFromPersonalSupplyOnBirdInHabitat | `CacheFoodOnAnyBirdInHabitat_Decision`（猜） | 塞牌 |
| `TuckFromDeckAndLayEggs_Decision` | `TuckFromDeck` | LayEggs | `LayEggs_Decision`（实测） | 塞牌 |
| `TuckUpToCardsFromHandToDrawCardFromDiscardPile_Decision` | `TuckUpToCardsFromHand` | DrawCardFromDiscardPile | `DrawBirdFromDiscardPile_Decision`（猜） | 塞牌 |
| `TuckUpToCardsFromHandToGainFoodFromBirdFeeder_Decision` | `TuckUpToCardsFromHand` | GainFoodFromBirdFeeder | `GainFoodFromBirdFeeder_Decision`（同名） | 塞牌 |
| `TuckUpToCardsFromHandToGainFoodFromSupply_Decision` | `TuckUpToCardsFromHand` | GainFoodFromSupply | `GainFoodFromSupply_Decision`（同名） | 塞牌 |
| `TuckUpToCardsFromHandToLayEggOnBird_Decision` | `TuckUpToCardsFromHand` | LayEggOnBird | `LayEggOnCurrentBird_Decision`（猜） | 塞牌 |

## 9. settle 处理函数索引

| 处理函数 | 行号 | 负责的通道 / 决策族 |
|---|---|---|
| Tick() | 389–1218 | 总派发（内联分支：RequirementNotFulfilled 653、YesNo 718、重复能力 735、移鸟 748、掷骰 924、LayEggOnCurrentBird 957、单 Toggle 1039、ChooseAction 412、WaitForOtherPlayer 413、翻牌 548） |
| Commit() | 1404 | 提交点击（排队 NEXT / AcceptButton / 等） |
| HandleBirds | 1525 | ①.2 多候选鸟：点鸟卡；点不到 → 行 1546 `OnLayAllEggsButtonClicked` 一键下蛋兜底（批量下蛋：先自动点按钮再自动点继续，后续单独测） |
| HandleEggBirds | 3609 | eggs（蛋族，要给 eggs）/ batch_egg（批量下蛋：先自动点 `layAllEggsButton` 再继续；后续单独测） |
| HandleDiscardHand | 2924 | discard_hand（弃手牌，点两次） |
| HandlePicks | 1737 | pick_hand / keep / 手牌选择类 picks |
| HandleDrawBirds | 2643 | draw_birds（picks=0 抽牌堆 / 点托盘） |
| HandleTuck | 1864 | tuck（`tuckAllButton` 一键塞） |
| HandleDiscardFood | 1940 | discard_food（foods 按食物按钮） |
| HandleSupplyFood | 2021 | food_supply（自选取食 foods）/ supply_fixed（固定取食：直接点继续 / toggleYes；供应堆无限） |
| HandleFeederFood | 3374 | food_feeder（PickDieForFood 点骰） |
| HandleDrawBonusCards | 2811 | bonus_draw |
| HandleBonusChoose | 2980 | bonus_choose |
| HandleBonusDiscard | 3070 | bonus_discard |
| HandleBonusDraw | 3159 | bonus_drawable |
| HandleChoosePlayer | 2519 | choose_player |
| HandleChooseBirdsDiscard | 2748 | choose_birds |
| HandleCopy | 3241 | copy |
| HandleTrade | 1600 | trade（give+receive） |
| HandleSecondBirdInHabitat | 2899 | play_second（只报候选）/ discount_or（报候选 + 提示 discount） |
| HandlePlayFlow | 3204 | play_flow（出牌流程，只报告） |
| HandleFeederReroll | 1664 | reroll_feeder |
| HandleRefreshTray | 1681 | refill_tray |
| HandleSwap | 1697 | swap |
| HandleFieldsOnly | 1704 | cache_stop（储食）/ stop_fields（偷取·放置·支付·结算计分）——只列字段，停 |
| HandlePredatorTuck | 2597 | predator_tuck |
| HandleEitherBranch | 2110 | 二选一（layegg ↔ gainfood 两个 Toggle 同时存在时；v3 表里没有该类，备用） |
| ReadWindow / SplitTwoStage | 3701 / 3740 | 窗口字段指纹；`And`/`To` 拆两段（第一段归类用） |
| PlayBird.cs: `ApplyDiscount` / `DiscountChoice` / `Run(..., discount)` | Entrypoint.PlayBird.cs Phase 95/94/1052/1277 | discount_or：`play_bird(discount=麦｜蛋)` 选折扣（`_useFoodDiscountToggle` / `_useEggDiscountToggle`） |

## 10. 还差的代码分支（settle 现状缺口）

> v3 已按批注删掉两条：批量下蛋（后续单独测，统一标「先自动点击按钮再自动点击继续」）、供应堆固定取食（供应堆无限，不用担心）。

| # | 口径 | 代码现状 | 建议补法 |
|---|---|---|---|
| 1 | `PlaySecondBirdInHabitatDiscountOr_Decision` 的 or 选择 | settle 的 `HandleSecondBirdInHabitat` 只看候选、不提折扣；折扣逻辑在 `PlayBird.cs`（`ApplyDiscount`），需 `play_bird(discount=麦｜蛋)` 才走 | settle 报候选时带上「折扣 Or：用 play_bird(discount=麦｜蛋) 选少付哪种」的提示（提示文案见 §4 的「备注」） |
| 2 | 复合决策按第一段归类 | `IsPlayBirdWindow` 含 `DiscardCardToPlayBird` / `DiscardEggToPlayBird` / `DiscardEggsFromHabitatToPlayBird` / `DiscardFoodToPlayBird` → 这 4 个 `Discard*ToPlayBirdInHabitat_Decision` 在代码里会先被 `HandlePlayFlow` 截走（只报告），与「按第一段进弃牌/弃蛋/弃食物」的归类口径不一致 | 若要按第一段执行：从 `IsPlayBirdWindow` 去掉这 4 个，让它们落回各自的 discard 通道 |
| 3 | `PlayAnotherBird*` 4 类（文档写「报告候选」） | 代码里没有分支（`IsPlayBirdWindow` 不含 `PlayAnotherBird`）→ 落 ⑨ 未登记窗口 | 类比 `PlaySecondBirdInHabitat` 加类名短路（`IsSecondBirdDecision` 只认 `PlaySecondBirdInHabitat`） |

## 11. 按点击动作反查

| 点击动作 | 代码原语 | 涉及通道 | 类数 |
|---|---|---|---|
| 点鸟卡一次（放蛋 / 弃蛋 / 移蛋） | `SelectBirdViaDecision(id)` | 产蛋 / 弃蛋 / 移蛋 / 批量下蛋 | 58 |
| 一键下蛋（批量产蛋） | `layAllEggsButton / OnLayAllEggsButtonClicked` | 批量下蛋 | 24 |
| 点手牌两次（弃手牌） | `Eggs.ClickHandCard(id) ×2` | 弃手牌 | 7 |
| 点手牌（选牌原语，一次或两次） | `Eggs.ClickHandCard(id) / DrawPick.ClickById` | 手牌选择 / 手牌换托盘卡 / 保留 | 7 |
| 抽牌堆顶 | `OnDeckSelected()` | 抽牌 / 掠食塞牌 | 45 |
| 一键全塞 | `tuckAllButton` | 塞牌 | 47 |
| 按食物按钮（供应堆 / 弃食） | `PressButtonField / 六种食物按钮` | 供应堆取食 · 自选 / 弃食物 / 供应堆固定取食 | 45 |
| 点骰取食 | `PickDieForFood + ResumeFace` | 投食器取食 | 9 |
| 掷骰 / 重置投食器 / 补托盘 | `_rollButton / reset·reroll / refresh` | 掷骰 / 重置投食器 / 补托盘 | 35 |
| 点奖励卡 | `ClickBonusById / BonusCardView.OnPointerClick` | 抽奖励卡 / 选奖励卡 / 弃奖励卡换食 / 抽奖励卡可弃换食 | 27 |
| 翻牌 | `UiClickGo(ReverseBonusCard)` | 抽奖励卡 · 先翻牌 | 1 |
| 选玩家 | `PlayerSelected(PlayerButton)` | 选玩家 | 17 |
| 选鸟（复制） | `BirdCardView.OnCardSelected(view)` | 复制能力 | 5 |
| 按栖息地 Toggle | `ToggleForest/Grassland/Wetland` | 移鸟 / 选栖息地 | 3 |
| 按分支 Toggle | `set_isOn → 校验 → OnPointerClick 回退` | 单开关窗 | 1 |
| 点继续 / 按 Yes | `UiClickGo(NEXT) → AcceptButton / toggleYes` | RequirementNotFulfilled / 死流程白名单：储食 1 个 / LayEggOnCurrentBird / 供应堆固定取食 / 是/否确认 | 24 |
| 折扣 Or 按钮 | `_useFoodDiscountToggle / _useEggDiscountToggle` | 折扣 Or 窗 | 1 |

## 12. 已知风险（按名字判完还要看这几条）

1. **`BonusCards` 是个很宽的早期分支**：类名里只要带 `BonusCards` 就会先进选奖励卡处理器（Tick ⑦，行 868），比弃食物、抽牌、塞牌都早。带别的动作名的奖励卡复合类（如 `DiscardAnyNumberOfAnyFoodToDrawMoreBonusCards`）实际会先被它拦下。
2. **死流程白名单会抢重复能力**：`CacheFoodFromSupply` 是子串匹配，`RepeatAllPredatorsBrownPowersCacheFoodFromSupplyForEverySuccess` 会先命中死流程 → 只点 NEXT，不点鸟。
3. **`DiscardBirds` 带 `To`/`And` 时不再走弃手牌**：会掉到两段式分支（第一段弃牌 → 点第一张手牌），与 `DiscardBirds_*` 的「点两次」不同。
4. **`Cache*` 会抢取食**：`Gain1FoodFromBirdFeederMayCache`、`TakeFoodFromSupplyAndCache` 这类名字里带 Cache 的先命中储食字段 → 只列字段会停，虽然它第一段其实是取食。
5. **`PlayAnotherBird*` 没有分支**：会落到 ⑨「未登记窗口」（见 §10 缺口 3）。
6. **批量下蛋（`layAllEggsButton`）后续单独测**：`HandleEggBirds` 现在没接这个按钮（`OnLayAllEggsButtonClicked` 只在 `HandleBirds` 1546 兜底）；v3 统一标为「先自动操作再自动继续：先自动点按钮再自动点继续」，不再当缺口。
7. **塞牌没有 `tuckAllButton` 就停**：`TuckCardsFromDeck*OneByOne` 这类若窗口没给按钮，直接报「需要逐张点」。
8. **`matchingBirds>1` 会先截走蛋族**：Tick ①.2（行 672 前后）比 ⑥ 蛋族早，凡是带 `matchingBirds` 的批量下蛋窗，没给 `birds` 就先停在「有多只候选鸟」，不会进蛋族（批量下蛋后续单独测时一并看）。
9. **影响其他玩家要配 wait_turn**：`AllPlayers*` / `AllOtherPlayers*` 等结算完会临时切视角，回到自己回合弹 `IncomingInterjectionTurnAnnouncement_Popup` 横幅；settle 只在 `WaitForOtherPlayer` 里发一次 C，横幅本身归 `wait_turn`（见 §7）。
10. **`CountEggsAndGainFoodFromSupplyMayCache` 实测口径未定**：字段是 `chosenFoodButtons`/`availableFoodTypes`/`gainAllButton`（→ `HandleSupplyFood`，需 `foods`），不是纯「计数后 NEXT」。

## 13. 和四个基础动作工具的分工

| 工具 | 负责的决策 | settle 在这里做什么 |
|---|---|---|
| `play_bird` | `PlayBird_Decision`、`PlaySecondBirdInHabitat*`（含 `DiscountOr` 折扣用 `discount=麦｜蛋`）、`Discard*ToPlayBird*` | 只报告（`play_flow` / `play_second` / `discount_or`），不代按 |
| `gain_foods` | 主动作的 `GainFoods*`（含 FromFeeder，允许 0 个） | 能力窗里的取食走自己的 `food_supply` / `food_feeder` / `supply_fixed` |
| `lay_eggs` | 主动作 `LayEggsOnAnyBird` | 能力窗里的产蛋走 `eggs`（点鸟卡，不是蛋槽）/ `batch_egg`（一键下蛋） |
| `draw_cards` | 主动作 `DrawCards*`（带槽位升级换资源） | 能力窗抽牌**没有**换资源那一步，settle 自己抽 |

> 其他工具：`wait_turn` 负责回合横幅（影响其他玩家后回来要多调一次，见 §7）；`ability_settle` 自身不消耗横幅。
