# 13 · lay_eggs（草原下蛋）

> **硬性要求**：禁止保留旧方式；只保留最新稳定做法与对应代码/解释；本工具代码改动时，本文件同轮更新（并同步 `03-通用操作实现` 里对应条目）。

## 参数

| 参数 | 说明 |
|---|---|
| `picks` | 鸟 id 列表，同一只可重复；蛋槽满/不在列表自动跳过 |
| `exchange` | 先用资源换额外蛋（1食或1卡，视槽位） |
| `discard` | 交换时弃什么：`food` / `card`；不填=有食弃食 |

## 流程（Eggs.Tick）

```text
Phase 0  ChooseAction → 调 LayEggs() 开面板
Phase 9  面板没开 → UiClickGo("ButtonGrass") 一次 + DismissHabTutorial() → Phase 10
Phase 10 再调 LayEggs() → Phase 1
Phase 1  读额度与有空槽的鸟；逐个点（picks 指定 > 自动挑）
          额度满 → NEXT 一次
          有余额弹窗 → 由模型决定（skip/继续），工具不替它点
Phase 5  校验蛋数增量 → 输出「下蛋完成 放了=n/N」
```

## 点击方式

- 鸟卡：`ClickBirdCardUi(鸟id)`（点卡即放蛋，一次一个）；
- 继续：`UiClickGo("NEXT")` 一次。

## 返回

只读：`额度 N；#序号 栖息地 鸟名_id 蛋容N 空蛋槽M`；执行：`下蛋完成 放了=n/N`。

## 只读输出尾部提示（2026-12-13）

只读输出末尾附：`[填参格式] picks=[<鸟id>,...]` + 示例

> 与 `pick_draft` 一致：只读/教程信息末尾统一给「填参格式 + 示例」；过程日志只写日志文件，卡住时返回 `[xx_err]`。
