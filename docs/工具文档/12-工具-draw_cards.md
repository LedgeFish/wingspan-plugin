# 12 · draw_cards（湿地抽牌）

> **硬性要求**：禁止保留旧方式；只保留最新稳定做法与对应代码/解释；本工具代码改动时，本文件同轮更新（并同步 `03-通用操作实现` 里对应条目）。

## 参数

| 参数 | 说明 |
|---|---|
| `picks` | `"rd"`=牌堆随机；数字=托盘卡 id；按顺序执行，几个抽几个 |
| `exchange` | 先用 1 蛋/1 蜜换几次额外额度 |
| `refresh` | 先弃食物刷新托盘（字段存在，**未实测**） |

## 流程（DrawPick.Tick）

```text
Phase 0  ChooseAction → 调 DrawBirds() 开面板；已在 DrawBirds → Phase 1
Phase 9  面板没开 → UiClickGo("ButtonWetland") 一次 + DismissHabTutorial() → Phase 10
Phase 10 再调 DrawBirds() → Phase 1
Phase 1  读 _amountToChoose、托盘候选；按 picks 逐个：
          数字 → DrawPick.ClickById(id)（OnCardSelected 索引）
          rd   → 决策方法 OnDeckSelected()
          额度满 → NEXT 一次
Phase 5  校验手牌增量 → 输出「抽牌完成 抽了=n/N 手牌 a→b」
```

## 点击方式

- 托盘卡：`OnCardSelected(index)`（点一次即选中）；
- 牌堆：`OnDeckSelected()`；
- 继续：`UiClickGo("NEXT")` 一次。

## 返回

`【抽牌面板】额度 N，托盘候选…` / `抽牌完成 抽了=n/N`。

## 只读输出尾部提示（2026-12-13）

只读输出末尾附：`[填参格式] picks=["rd", <托盘卡id>]` + 示例

> 与 `pick_draft` 一致：只读/教程信息末尾统一给「填参格式 + 示例」；过程日志只写日志文件，卡住时返回 `[xx_err]`。
