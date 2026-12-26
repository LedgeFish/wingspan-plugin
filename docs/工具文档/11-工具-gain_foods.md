# 11 · gain_foods（森林取食）

> **硬性要求**：禁止保留旧方式；只保留最新稳定做法与对应代码/解释；本工具代码改动时，本文件同轮更新（并同步 `03-通用操作实现` 里对应条目）。

## 参数

| 参数 | 说明 |
|---|---|
| `picks` | 逐个骰子：`"鼠"` 单面；`"麦\|蜜:麦"` 双面指定面；`"rd"` 不适用 |
| `use_card` | 先弃 1 手牌换 +1 额度 |
| `discard_card` | 弃哪张手牌（卡 id），不填=第一张 |
| `reroll` | 先刷新投食器（按钮要高亮） |
| `count`/`foods`/`face` | 兼容参数，`picks` 优先 |

## 流程（FoodPick.Tick）

```text
Phase 0  当前决策含 GainFood？→ Phase 1；否则 ChooseAction → 调 GainFood() 开面板 → Phase 9
Phase 9  面板没开（还在 ChooseAction）→ UiClickGo("ButtonForest") 一次 → Phase 10
Phase 10 再调 GainFood() → Phase 1
Phase 1  主循环
  ├ 非 GainFood 面板：Discard/Choose 子窗且 use_card 未完成 → NEXT 一次 → Phase 1
  │                    其它 → 重试计数 >6 次 → Finish 报「停在窗口 X」
  ├ 读 amountToChoose = 额度
  ├ use_card 未做 → Phase 4；reroll 未做 → Phase 2；picks 空 → 只读返回面板
  └ Phase 3 逐个取骰
Phase 2  RerollButton（先看 m_Interactable）→ Phase 1
Phase 3  单面骰直接点；双面骰点开后等选面面板（Phase 31 补选/校验）
Phase 4  DiscardCardToGainFoodButton → Phase 41
Phase 41 弃牌：discard_card 或第一张 → 第1次点击(选中) → 第2次点击(确认) → Phase 42
Phase 42 UiClickGo("NEXT") 一次 → CardDone → Phase 1（重读额度，通常 +1）
Phase 5  收尾：取到<额度 → 不点继续、报「额度未满 x/y」；取满 → NEXT 一次
Phase 6  校验食物增量/投食器减少 → 输出「取食完成 取了=n/N 手牌 a→b」
```

## 面板输出格式（只读）

```text
【取食面板】可以取 2 个食物（已选 5）
  [当前食物]:1虫 1鼠 1鼠 1麦|蜜          ← 逐骰、按界面顺序；取走的骰子不再显示
  骰子（按界面从左到右）：
    #1 虫 [Dice1]  #2 鼠 [Dice2]  …
  可交换：
    · 弃 1 张手牌换 1 个额外食物：可用
    · 重置投食器：可用/无此按钮/已使用
```

## 点击方式

- 开面板：`dec:GainFood()`（不是点行按钮）；行没开时才 `UiClickGo("ButtonForest")` 一次；
- 骰子：`ClickDieObj(die)` → 双面骰再点选面面板；
- 弃牌换额度：`PressFieldOn(DiscardCardToGainFoodButton)` → 手牌点两次 → `NEXT` 一次；
- 刷新：`PressFieldOn(RerollButton)`（未高亮不按）。

## 已知坑

- 面板 `Dice` 数组读出条目可能包含非 DiceUI 对象 → 现已校验类名 + 同指针去重，非 DiceUI 写 trace；
- `FeederCounts()` 只数单面骰（双面单独列），不要拿它当“投食器全部骰子”；面板输出已改逐骰；
- 弃牌换额度必须两次点击，第 3 次会把牌点回手里。

## 只读输出尾部提示（2026-12-13）

只读输出末尾附：`[填参格式] picks=["虫","麦"] | refresh=yes` + 示例

> 与 `pick_draft` 一致：只读/教程信息末尾统一给「填参格式 + 示例」；过程日志只写日志文件，卡住时返回 `[xx_err]`。
