# 归档 · ability_settle 可处理决策（2026-12-14 快照）

> **历史归档，已被后续整理取代。** 请优先看 [ability_settle 可处理决策汇总 v3](../数据/ability_settle可处理决策汇总.md)；当前源码在 `wingspan-plugin/src/DoorstopProbe/Entrypoint.AbilitySettle.cs`。

> 依据：`Entrypoint.AbilitySettle.cs` 的 `Settle.Tick()`（389–1218）**实际分支顺序** + `ReadWindow()`（3701）字段形态 + `Commit()`（1404）+ `AbilTable`（Common.cs 10393）。
> 口径：**不按理论归族，只按代码真的会点哪里**。命中即“可处理”；命不中 → 停（见 §十三）。
> 用法：查某个类名时，**从上往下读，第一条命中的规则就是它的点击模型**（顺序 = 优先级，见 §一）。
> 标记：`需参` = 不给参数会返回「需要你决定」；`→` 下一步动作；`+` 同一步内的连续动作。

## 一、短路顺序（先命中先赢）

| # | 匹配条件 | 处理器 | 备注 |
|---|---|---|---|
| 0 | 决策为空 | `FinishOk` | 可能在横幅/动画层 |
| 1 | 类名含 `ChooseAction` | 结束 | 回到选行动，不点 |
| 2 | 类名含 `WaitForOtherPlayer` | 弹窗 1 次 C → 结束 | 空格只发一次 |
| 3 | `WaitNextCls == 当前类名` | `Commit()` | 排队提交（方法 → 按钮 → NEXT → AcceptButton）|
| 4 | `IsReadyForInput=false` | 等 2 拍 | 软门槛，第 3 次放行；`finished=True` 直接提交 |
| 5 | 指纹 3 次不变 | 停 | 报「卡在 X」 |
| 6 | `DrawBonusCardsKeepOneRevealOne*` | 点 `ReverseBonusCard` | 翻牌后才出现候选 |
| 7 | `DrawBonusCards*` | `HandleDrawBonusCards` | 需参 `picks` |
| 8 | `GenericChooseBonusCards*` | `HandleBonusChoose` | 需参 `picks` |
| 9 | `DiscardBirds*`（不含 `To`/`And`） | `HandleDiscardHand` | 手牌两次 |
| 10 | `DrawBirds*` | `HandleDrawBirds` | |
| 11 | 类名含 `PlaySecondBirdInHabitat` | `HandleSecondBirdInHabitat` | 只报告，交 play_bird |
| 12 | `keep=[…]` 且窗上有 keep 字段 | `HandlePicks`（保留模式） | |
| 13 | 类名含 `ChoosePlayer` / `ChooseOtherPlayer` | `HandleChoosePlayer` | |
| 14 | 类名含 `ChooseBonusCards` | `HandleBonusChoose` | |
| 15 | 额度未满 且 不是选择类 | 停 | 「额度未满 x/y」 |
| 16 | `RequirementNotFulfilled` | 点一次 NEXT | |
| 17 | `matchingBirds > 1` | 给 `birds` → `HandleBirds`；没给 → 停 | |
| 18 | 有蛋阶段位 `_isEggLayingInProgress` | `HandleEggBirds` | 先于 YesNo 分派 |
| 19 | `TuckACardFromDeckIfSmaller*` | `HandlePredatorTuck` | 抽牌堆顶 → 等 1.2s → NEXT |
| 20 | 死流程白名单 | 排队 NEXT | 只有 2 个类（§二） |
| 21 | 有 `ToggleYes`/`toggleYes` 且无唯一鸟、无进行中子步骤 | 按 Toggle → 排队 NEXT | |
| 22 | `canRepeatPower`/`powerRepeated` | 点一只可激活鸟 或 NEXT | |
| 23 | 有 `ToggleForest/Grassland/Wetland` | 按目的地 Toggle → NEXT | 需参 `toward` |
| 24 | 蛋字段 + 唯一目标 `_bird`/`bird` | 先放满蛋 → `AcceptButtonClicked()` | |
| 25 | 蛋字段（非唯一目标）/ 有 `Eggs`·`_pay` | `HandleEggBirds` | |
| 26 | 手牌选择类且无 `picks` | 列手牌 → 停 | |
| 27 | `GenericChooseBirds*` | `HandleChooseBirdsDiscard` | 点一次（切换选中） |
| 28 | 类名含 `BonusCards` 或 有 `_cardsToChooseFrom` | `HandleBonusChoose` | 很宽的兜底 |
| 29 | 给了 `picks` | `HandlePicks` | |
| 30 | 抽牌字段（`_cardsTakenFromTray` 等） | ≥2 候选且无 picks → 停；否则 `DrawPick.AutoOne()` | |
| 31 | `tuckedCardsAmount` + `cardsToTuckAmount` | `HandleTuck` | 需 `tuckAllButton` |
| 32 | `discardedFood` + `targetAmount` | `HandleDiscardFood` | |
| 33 | 同时有 `Give` + `Receive` | `HandleTrade` | |
| 34 | 有 `_rollButton` | 掷骰（内联） | `_triedRollsCount/_maxRollsCount` 守卫 |
| 35 | 类名含 `LayEggOnCurrentBird` | 排队 NEXT | 目标已定 |
| 36 | 有 `foodToCache`/`_cachedFoodOn`/`_foodType`/`_birdToCacheOn` | `HandleFieldsOnly`（储食） | 只报字段 |
| 37 | `chosenFoodButtons`/`availableFoodTypes`/`gainAllButton` | `HandleSupplyFood` | |
| 38 | `foodChosen`/`foodToChoose`/`gainedFoodIcons`/`Dice`/`_chosenDice` | `HandleFeederFood` | |
| 39 | 出牌窗（`PlayBird_*`/`WhenPlayed*`/`Discard*ToPlayBird*`） | `HandlePlayFlow` | 只报告 |
| 40 | `DiscardBonusCardToCacheFood*` | `HandleBonusDiscard` | 需 `bonus=` |
| 41 | `DrawBonusMayDiscardBonusToCacheFood*` | `HandleBonusDraw` | 需 `picks` |
| 42 | 类名含 `Copy` 且含 `Power`/`BonusCard` | `HandleCopy` | 需 `birds=` |
| 43 | 有 `layegg` 类 Toggle + `gainfood`/`feeder` 类 Toggle | `HandleEitherBranch` | 需 `branch=` |
| 44 | 无候选列表、有单个非 Yes Toggle | 按该 Toggle → NEXT | ≥2 个 Toggle → 停 |
| 45 | 类名含 `ResetBirdfeeder` | `HandleFeederReroll` | |
| 46 | 类名含 `RefillTray` | `HandleRefreshTray` | |
| 47 | 类名含 `Resolve` | `HandleFieldsOnly`（结算/计分） | |
| 48 | `TradeCardFromHandWithTrayCard` | `HandleSwap` | 需 `picks` |
| 49 | 类名含 `Steal` | `HandleFieldsOnly`（偷取） | |
| 50 | `PlaceToken*`/`PlaceAction*` | `HandleFieldsOnly`（放置） | |
| 51 | `ChooseResourceToPay*`/`SelectEggsToGiveAndPay*` | `HandleFieldsOnly`（支付） | |
| 52 | `And`/`To` 两段式（切得出已知动词） | 两段式处理（§十二） | |
| 53 | `canActivate == 0` | 停 | 点什么都不动，会死锁 |
| 54 | 其它 | 停 + trace | 「遇到未登记窗口」 |

## 二、零决策：只点继续 / 只点按钮

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `RequirementNotFulfilled_Decision` | 无收益 | 点一次 NEXT 关闭（不看额度）|
| `Cache1FoodFromSupply_Decision` | 储食 | 排队 NEXT（无选择）|
| `CacheFoodFromSupply_Decision` | 储食 | 排队 NEXT（无选择）|
| `LayEggOnCurrentBird_*`（含 `ForEachBirdWithNestType` 变种） | 产蛋 | 排队 NEXT（目标已定）|
| `DrawBonusCardsKeepOneRevealOne_*` | 抽奖励卡 | 点 `ReverseBonusCard` 一次 → 等 900ms → 下一窗 |
| `WaitForOtherPlayer_Decision` | 等 | 有弹窗时发 1 次空格（C），然后结束 |
| `ChooseAction_Decision` | 选行动 | 不点，直接结束结算 |

> 死流程白名单只有 **2 个**（`Cache1FoodFromSupply` / `CacheFoodFromSupply`）。文档里那张“自动继续类”白名单（`LayEggOnEachBird*`、`Resolve*`、`Score*`、`PlaceActionCube*` …）在代码里**没有机械化白名单**，靠下面各条分支碰巧命中或直接停。

## 三、是/否 确认（ToggleYes）

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| 任意窗上有 `ToggleYes`/`toggleYes`，且**没有**唯一鸟 `_bird`、**没有**进行中子步骤 | 各 | 读 `m_IsOn`：已选 → 排队 NEXT；未选 → 按 `ToggleYes` → 排队 NEXT |
| `AllPlayersGainFoodFromBirdfeeder_Decision` | 取食 | 同上（该窗实测带 `ToggleYes/No`）|
| `Gain1FoodFromSupply_Decision` | 取食 | 同上 |
| `GainFoodFromSupply_Decision` / `…IfPlayerHasFood` / `…IfTopDiscardHasFoodInCost` | 取食 | 同上 |
| `AllPlayersGainFoodFromSupply*`（YesNo 形态） | 取食 | 同上 |

> 例外：带唯一目标鸟的 YesNo 型 → 走「唯一目标蛋」分支（先放蛋再 `AcceptButtonClicked`），不走 Toggle。

## 四、选卡（手牌 / 托盘）

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| 任意窗 + `picks=[卡id…]` | 各 | 手牌：`ClickHandCard` **两次**（选中→确认）；托盘：`DrawPick.ClickById`（内部 `OnCardSelected(索引)`）**一次**；额度满 → 排队 NEXT |
| `DiscardBirds_Decision` / `DiscardBirdsKeepOne_Decision` / `DiscardBirdsTurnEndKeepOne_Decision` | 弃 | 手牌点**两次** → 排队 NEXT（第 3 次会把牌点回手里）|
| `GenericChooseBirds_Decision` | 选鸟/弃 | 点 `_cardsToChooseFrom` 里的卡**一次**（再点=取消选中）→ 额度满 NEXT |
| `cardsFromHandToTuck` / `cardsDiscarded` / `_selectedCards` / `cardsToTuck` 存在且**没给 picks** | 塞牌/弃 | **不点**，列出整手牌 → 停（需参 `picks`）|
| `TradeCardFromHandWithTrayCard_Decision` | 交换 | 给了 `picks` → 按 picks 点（同上的手牌/托盘规则）；没给 → 停 |
| `keep=[…]` + `keepToggle`/`_keepOneToggle`/`_cardsToKeep`/`_amountToKeep` | 保留 | 先按 picks 点满 → 按 keep 开关 → 排队 NEXT |

## 五、蛋

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| 字段命中 `numberOfEggs`/`laidEggs`/`matchingBirds`/`eggSlotsAvailable`/`_eggsToLay`/`_amountOfEggsToLay`/`_eggsPerEachBird`（或 `BirdsLeftToChoose` 且无 `_cardsDiscarded`/`_amountToChoose`） | 产蛋 | `SelectBirdViaDecision(鸟id)` 点**鸟卡一次** → 校验已选数 +1 → 满则 NEXT；点不到鸟卡时改 `OnLayAllEggsButtonClicked()` |
| 同上 + 唯一目标 `_bird`/`bird` | 产蛋 | 先逐只点满 → `AcceptButtonClicked()`（此窗先点 Accept 会弹跳过窗把能力作废）|
| `Eggs` / `_pay`（蛋槽数组 / 蛋支付） | 蛋槽 | 仍走 `HandleEggBirds` 点鸟卡，不点蛋槽；要精确点槽用 `action=eggslot:<i>` |
| `LayEggs_Decision` / `LayEggsOnAnyBird_Decision` / `LayEggsOnBirds_Decision` | 下蛋 | 同上（`eggs=[鸟id…]` 指定，可重复，额度循环复用）|
| `LayEggsOnMats_Decision` | 下蛋 | 同上（点鸟卡，不点版图蛋槽）|
| `DiscardEggs_Decision` / `DiscardEggToGainFoodFromSupply_Decision` | 弃蛋 | 同上（点带蛋的鸟一次）|
| `matchingBirds > 1` 且**没给** `birds` | 选鸟 | 列出候选鸟 → 停（需参 `birds`）|

> 额度还有余但已无可用鸟（空槽/候选用尽）→ 自动排队提交（`NeedSkipPopup`），不停住。

## 六、取食

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `chosenFoodButtons`/`availableFoodTypes`/`gainAllButton` 存在 | 取食（供应堆）| 按 `foods` 顺序按对应食物按钮（`PressButtonField`）→ 校验已选数 +1 → 满则 NEXT；没给 `foods` → 停 |
| `foodChosen`/`foodToChoose`/`gainedFoodIcons`/`Dice`/`_chosenDice` 存在 | 取食（投食器）| `PickDieForFood(食物)` 点骰 → 双面骰再补选面（`ResumeFace`）→ 额度满 NEXT；骰子为空且 `RerollButton` 可用 → 先刷新 |
| `GainFoodFromBirdFeeder_Decision` / `Gain1FoodFromBirdFeederMayCache_Decision` | 取食 | 同上 |
| `GainFoodNotPresentInBirdfeeder_Decision` | 取食 | 供应堆分支（该窗没有 `Dice`）|
| `TakeFoodFromSupplyAndCache_Decision` | 取食 | 供应堆点食物 → 满了若出现储食窗 → 走 §十三 的储食字段（会停）|

## 七、弃食物 / 塞牌

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `discardedFood` + `targetAmount` 存在 | 弃食物 | 按 `foods` 依次按 `Invertebrate/Seed/Fruit/Fish/Rodent/Nectar` 按钮 → `exc=0` 记一次 → 满则 NEXT；没给 `foods` → 停 |
| `DiscardFood_Decision` / `DiscardFoodType_Decision` / `DiscardSpecificAmountOfAnyFood_Decision` | 弃食物 | 同上 |
| `tuckedCardsAmount` + `cardsToTuckAmount` 存在 | 塞牌 | 有 `tuckAllButton` → 按一次 → 校验 `tuckedCardsAmount` 增长；**没有该按钮 → 停**（不逐张点）|
| `TuckCardsFromDeckBehindBirdOneByOne_Decision` / `TuckCardsBehindBirds_Decision` | 塞牌 | 同上（依赖 `tuckAllButton`）|

## 八、抽牌

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `DrawBirds*` | 抽牌 | `picks[i] <= 0` → `OnDeckSelected()`；否则 `ClickBirdCardUi(id)` 点托盘卡 → 额度满排队 NEXT |
| `DrawBirdsFromDeck*` / `DrawABirdFromDeck*` / `ConditionDrawBirdsFromDeck*` | 抽牌 | `OnDeckSelected()` → 校验手牌/`_cardsDrawnFromDeck`/`cardsTakenCount` 涨 → NEXT；两次没涨 → **停**（不再无限点继续）|
| `DrawBirdsDiscardAtEndOfTurnIfYouDo_Decision` | 抽+弃 | **只抽**（`OnDeckSelected`），抽满 → NEXT；**绝不点手牌**（弃牌在回合结束的独立窗口）|
| 有 `_cardsTakenFromTray`/`_cardsDrawnFromDeck`/`cardsTakenCount`/`cardsLeftIcons` 等 | 抽牌 | 没给 `picks` 且候选 ≥2 → 列候选 → 停；候选 <2 → `DrawPick.AutoOne()` 自动抽 |
| `DrawAllBirdsFromTray_Decision` / `DrawMiddleBirdFromTray_Decision` | 抽牌 | 走 AutoOne / picks 路径 |

> 已删：不再用手牌数当进度（`DrawBirdsDiscardAtEndOfTurnIfYouDo` 会误判）。

## 九、奖励卡

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `DrawBonusCards_Decision` | 抽奖励卡 | 点奖励卡**一次** → 下一拍排队 NEXT（只一次点击）|
| `ChooseBonusCards_Decision` / `GenericChooseBonusCards_Decision` / 任意含 `BonusCards` 的窗 / 有 `_cardsToChooseFrom` | 选奖励卡 | `BonusCardView.OnPointerClick` **一次** → 排队 NEXT；没给 `picks` → 列候选（含卡面文本）→ 停 |
| `DiscardBonusCardToCacheFood*` | 弃奖励卡 | `bonus=keep` → NEXT；`bonus=discard` → `OnBonusChosenFromHandToDiscard(view)` → `CacheFood()` → NEXT |
| `DrawBonusMayDiscardBonusToCacheFood*` | 抽奖励卡 | 读 `bonusCardDraw` 列候选 → 需参 `picks` |
| `DrawBonusCardsKeepOneRevealOne_*` | 抽奖励卡 | 先点 `ReverseBonusCard` 翻牌 → 转 `ChooseBonusCards` |

## 十、人 / 交易 / 移鸟 / 复制 / 投食器 / 托盘 / 分支

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `ChoosePlayer*` / `ChooseOtherPlayer*` | 选玩家 | 窗上已预选 → 排队 NEXT；否则 `player=<id>` → `PlayerSelected(PlayerButton)` → NEXT（不点头像）|
| `Give` + `Receive` 两个面板（`TradeFoodFromSupply_Decision`）| 交易 | `give` → 按 `Give` 面板 `Invertebrate/Seed/…`；`receive` → `Receive` 面板；→ NEXT |
| 有 `ToggleForest`/`ToggleGrassland`/`ToggleWetland`（`MoveBirdToOtherHabitat_Decision` 等）| 移鸟 | 排除出发地后列目的地；`toward=森林/草原/湿地` → 按对应 Toggle → NEXT；无可用目的地 → 停 |
| `canRepeatPower` / `powerRepeated`（`Repeat*` 族）| 重复 | 从右往左找可激活鸟 → `ClickBird` 点一只 → 等被复制能力跑完；没有目标 → NEXT |
| `CopyBrownPowerFromOtherPlayerHabitat` / `CopyWhitePowerFromNeighbors` / `CopyYellowPowerFromSelfOrNeighbors` / `CopyBonusCardFromAnotherPlayer` | 复制 | 列 `otherPlayerBirdsAvailable` → `birds=[id]` → 点该鸟 → 等 `powerCopied`/`isBirdCopyingInProgress` → NEXT |
| `ResetBirdfeeder*` | 重置投食器 | 依次试 `_resetButton`/`resetButton`/`_rerollButton`/`rerollButton`/`_resetDiceButton`/`_rerollDiceButton` → 都没有 → NEXT |
| `RefillTray*` / `ResetOrRefillTray*` | 刷新托盘 | 依次试 `_refreshTrayButton`/`refreshTrayButton`/`_refreshButton`/`RefreshButton` → 都没有 → NEXT |
| 有 `_rollButton`（`RollDice*` / `RollBirdfeederDice*` / `RollDiceOutsideBirdfeederAndCache*`）| 掷骰 | `_isRolling` → 等；`_triedRollsCount < _maxRollsCount` → 按 `_rollButton` → 再按一次 → NEXT；次数用尽 → NEXT |
| `LayEggsOnBirdOrGainFoodFromBirdFeeder_Decision`（两族 Toggle 同时在）| 分支 | 预检取食可行性：`branch=` 指定；取食不可行 → 自动按下蛋支；两支都不可行 → 停 |
| 无候选列表 + 单个非 Yes Toggle | 分支 | 已选中 → NEXT；未选中 → 按它 → NEXT；≥2 个 Toggle → 列出来停（需参 `branch`）|

## 十一、出牌类（只报告，不代按）

| 类名 | 首段 | 实际点击模型 |
|---|---|---|
| `PlayBird_Decision` / `BasePlayAnotherBird_Decision` / `PlayAnotherBird*` | 出牌 | **不点**：报告子状态（`_currentState` 类名）、正在打出的鸟、该行可放情况 → 交 `play_bird(card=…)` |
| `DiscardCardToPlayBirdInHabitat_Decision` / `DiscardEggToPlayBirdInHabitat_Decision` / `DiscardFoodToPlayBirdInHabitat_Decision` | 出牌 | 同上（先弃后打，弃的那步要先手工做）|
| `PlaceActionCubeUsedToPlayBirdInHabitatAndActivateIt_Decision` | 出牌 | 同上 |
| `WhenPlayed*`（打出时能力）| 出牌 | 同上（标记为「打出时能力」）|
| `CannotPlayBirdWarnings_*` | 出牌 | 同上（提示「不能在该栖息地打出」）|
| `PlaySecondBirdInHabitat_Decision` / `…Or_Decision` / `…OrAndLayEggs_Decision` / `…ActivateBrownPower_Decision` | 出牌 | 列「该行可打出的手牌」→ **停**，交 `play_bird(card=…, habitat=…)`；`skip=true` 主动跳过 |
| `PlaySecondBirdInHabitatDiscountOr_Decision` | 出牌 | 同上 + 折扣先选：`play_bird(discount=麦|蛋)`（单独调用，不点继续）|

## 十二、两段式（`And` / `To`）

> 判定：类名按 CamelCase 切出 `And`/`To`，且后半段紧跟 `StageVerbs` 里的动词（`DrawCards/DrawCard/DrawBonus/TuckCards/TuckACard/LayEggs/LayEgg/GainFood/TakeFood/GiveFood/GiveCard/CacheFood/DiscardFood/DiscardCards/DiscardACard/PlayBird/ChoosePlayer/RollDice/MoveEgg/MoveBird/KeepCards`）。

| 阶段 | 判定 | 实际点击模型 |
|---|---|---|
| 第一段 | 阶段位 `_isXxxInProgress` 为假（或 `stage=` 指定第二段） | 第一段含 `Tuck`+`Hand` → 点第一张手牌；含 `Discard`+`Card` → 点第一张手牌；子步骤已完成（已选玩家/已定鸟/蛋已满/`trade`）→ 排队 NEXT；**否则停**（绝不先点继续）|
| 第二段 | 阶段位为真 | 含 `Draw` → `DrawCard()`；含 `LayEgg` 且是蛋窗 → `HandleEggBirds`；否则 → 排队 NEXT |

## 十三、会停下的（当前**不处理**）

| 情况 | 表现 |
|---|---|
| 额度未满 + 非选择类 | `[需要你决定] … 额度未满: x/y` |
| `matchingBirds>1` / 多候选抽牌 / 多候选奖励卡 / 多 Toggle / 移鸟多目的地 / 复制多目标 / 要弃哪种食物 —— **没给参数** | 列出候选，要求填 `picks`/`birds`/`foods`/`branch`/`toward`/`player` |
| `canActivate == False` | 报「NEXT/accept/skip 都无效，会死锁」 |
| 塞牌窗没有 `tuckAllButton` | 报「需要逐张点」 |
| 两段式第一段无已知处理 | 报「第一段没有已知处理方式」 |
| 指纹 3 次不变 | 报「卡在 X」 |
| 未登记的类名 | 报「遇到未登记窗口」+ trace |
| 通用储食字段（`foodToCache`/`_cachedFoodOn`/`_foodType`/`_birdToCacheOn`） | 只列字段，不点（`HandleFieldsOnly`）|
| `Resolve*` / `Steal*` / `PlaceToken*` / `PlaceAction*` / `ChooseResourceToPay*` / `SelectEggsToGiveAndPay*` | 只列字段，不点 |

### 已知硬伤（会卡住整局）

| 类名 | 问题 |
|---|---|
| `PlaySecondBirdInHabitatOr_Decision` | skip/accept/next 都关不掉，`_cardsToChooseFrom` 为空 → 只能靠 `play_bird` 真打出第二只 |
| `LayEggOnEachBird*` / `BaseLayEggOnEachBird` / `AllPlayersLayEggOnEachBird*`（批量下蛋）| 不知道「全部下蛋」按钮的 GO 名 → 走蛋字段分支会逐只点或直接停 |
| `*InProgress` 阶段位读不到的两段式 | 退化成 `stage=` 手工指定 |
| `AllPlayers*` 影响其他玩家 | 需要等对手操作 + `IncomingInterjectionTurnAnnouncement_Popup` 横幅（由 `wait_turn` 处理，不在 settle）|

## 十四、公共护栏（任何一条命中就**不点**）

| 护栏 | 实现 |
|---|---|
| 回合横幅真在弹 | `BannerPopupUp()` → `Commit()` 返回「横幅真的在弹」|
| 额度未满 | `Commit()` 里 `Quota.Read` 不满足 → 不提交 |
| 动画未结束 | `IsReadyForInput=false` 且 `finished≠True` → 不提交 |
| 面板方法优先 | `AcceptButtonClicked` → `OnAcceptButton` → `NextButtonClicked` → `OnNextButtonClicked` → `ConfirmButtonClicked` |
| 面板按钮次之 | `nextButton`/`confirmButton`/`okButton`/`submitButton`/`_nextButton`/`_confirmButton`/`acceptButton`/`_okButton`/`doneButton` |
| 全局兜底 | `UiClickGo(NEXT)`，找不到再点 `AcceptButton` |
| 跳过确认窗 | 提交后弹 `SkipPower_Popup` → 点「跳过」收尾（每个窗口最多一次）|

## 十五、手动单步入口（`ability_settle` 的 action）

| action | 实际点击 |
|---|---|
| `settle`（默认） | 走 §一 全流程，最多 `budget` 个窗口 / `timeout_ms` |
| `skip` | `UiSkipAbility()`：有跳过窗 → 点「跳过」；否则 `ToggleNo`/NEXT 触发跳过后再收确认窗 |
| `next` / `accept` | `UiClickGo(NEXT)`；找不到改 `AcceptButton`；再不行 `AcceptButtonClicked()` |
| `submit` | 调决策 `Submit` |
| `bird:<id>` | `SelectBirdViaDecision(id)`（失败不回退 UI 点击，防 AV）|
| `hand:<id>` | `ClickBirdByIdPub(id)`（手牌，**点一次**）|
| `card:<序号>` | `SelectCardByIndex(idx)` |
| `eggslot:<i>` | `ClickEggSlot(d, i)`（点蛋槽 Image，不是点鸟）|
| `field:<字段名>` | `PressFieldOn(d, 字段)`（Toggle 走 `set_isOn` 再校验，失败回退 `OnPointerClick`）|

---

> 本文只依据当前代码快照（`Entrypoint.AbilitySettle.cs`，2026-12-14 01:26 构建，部署 DLL 591,360 字节）。代码改动后此表必须同步。