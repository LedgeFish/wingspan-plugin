// ===== 命名规则（And / To / Or）=====
// AAndB  → 先 A，再 B：两个独立决策窗口，A 做完点继续进入 B
// AToB   → 先 A，再 B（时序）：同上，两个窗口
// AOrB   → A 或 B 二选一：单窗口，两个分支按钮（读 Toggle 的 m_IsOn 判断默认）
// 依据：ResetBirdfeederGetAllOfTypeAndTuckCardForEachRemainingDie_Decision 实测只做前半段(点 _resetButton→继续)，
//       随后出现独立窗口 TuckCardsFromDeckBehindBirdOneByOne_Decision 做后半段(tuckAllButton→继续)。
// 所以含 And/To 的类名一律按“多窗口串行”处理，不要在同一窗口里找第二段的按钮。
// ==================================
// 对应工具：ability_settle　md：docs/工具文档/14-工具-ability_settle.md
// ❌ 该工具尚未验收（归族重构未落地）。改动前再次确认。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Permissions;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Doorstop;

public static partial class Entrypoint
{
	internal static class Settle
	{
		internal static volatile bool Pending;
		private static readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
		private static readonly StringBuilder Trace = new StringBuilder();
		private static string Result = "";
		private static long Deadline, NextStep;
		private static string LastCls = "";
		private static int Stall;
		private static string WaitNextCls = "";
		private static int Handled, Budget = 8;
	private static int LastEggBird;   // 最近一次成功放蛋的鸟（用于结果行归属）
		private static string LastFp = "";   // 统一指纹（判断这一步有没有推进）
		private static int WaitPopupClicks;  // 等待窗按空格的次数
		private static int NotReadyCount;    // R54：连续未就绪次数
		private static int DiscardTry;       // 弃食物：试到第几个食物按钮
		private static string DiscardPending = null;  // 正在验证的食物字段
		private static int DiscardDone;               // 已确认成功的弃食物次数（不信 discardedFood 的 Count）
		private static bool DiscardExcOk;             // 上一次点击的 UnityEvent 是否无异常
		private static int DiscardIdx = -1;           // 上一次点的食物下标
		private static int DiscardBeforeCount = -1;
		private static bool TuckPending;             // 塞牌：正在验证按钮是否生效
		private static int TuckBefore;
		private static int TuckTries;
		private static string WantBranch = "";         // Or 分支: 模型指定的 Toggle 字段名
		private static string WantToward = "";         // 移鸟目标栖息地: 森林/草原/湿地
		private static bool NeedSkipPopup;          // 只有我们自己提交后需要点一次「跳过」时才为 true
		// 复制能力（CopyBrownPowerFromOtherPlayerHabitat）：
		// 选玩家（可能是自己 → 没这一步）→ 列鸟+能力 → 选一条 → 触发 → 回到本窗提交
        private static string WantPlayer = "";
        private static int[] WantKeep = new int[0];      // 保留哪些卡（keep 参数）
        private static string WantStage = "";            // 兜底阶段（stage 参数,动作名）
        private static bool KeepMode;                    // 当前在用 picks 机制做 keep
        private static bool KeepToggled;                 // keep 开关是否已按下
		// 抽奖励卡窗口：keep=收下 / discard=弃掉换食物
		private static string WantBonus = "";
		private static int BonusStep;      // 弃卡流程：0 未选 / 1 已选卡 / 2 已换食物
		private static bool CopyTriggered;
		private static int CopyStall;
		private static string CopyFp = "";

		// 【架构 v1 第1步】统一指纹：类名 + 额度/进度 + 各选项 List 的 Count + 关键状态位
		// q.Has=false 就每 tick 记一次失败，第 3 次必停 —— 那正是「连续 3 次无进度」的根源。
		internal static string Fingerprint(nint d)
		{
			var sb = new StringBuilder();
			try
			{
				sb.Append(SafeClassName(RP(d)) ?? "?");
				var q0 = Quota.Read(d);
				sb.Append("|q=").Append(q0.Need).Append(":").Append(q0.Done);
				string[] lists = { "Eggs", "matchingBirds", "chosenFoodButtons", "discardedFood",
					"laidEggs", "cardsFromHandToTuck", "cardsDiscarded",
					"_cardsTakenFromTray", "_cardsDrawnFromDeck", "Dice", "ChosenDice",
					"availableFoodTypes", "birdPayment" };
				foreach (string nm in lists)
				{
					int off;
					if (!FieldOffDeep(d, nm, out off)) continue;
					nint lst = P(d, off);
					int n = Ok(lst) ? I(lst, 12) : -1;
					sb.Append("|").Append(nm).Append("=").Append(n);
				}
				string[] ints = { "tuckedCardsAmount", "cardsToTuckAmount", "targetAmount",
					"_triedRollsCount", "_maxRollsCount", "_amountToChoose", "amountToChoose", "amount" };
				foreach (string nm in ints)
				{
					int off;
					if (!FieldOffDeep(d, nm, out off)) continue;
					sb.Append("|").Append(nm).Append("=").Append(I(d, off));
				}
				string[] bools = { "isYesChosen", "_isRolling", "_wasRollSuccessful",
					"_isEggLayingInProgress", "_take", "take", "topDiscardBirdIsValid" };
				foreach (string nm in bools)
				{
					int off;
					if (!FieldOffDeep(d, nm, out off)) continue;
					sb.Append("|").Append(nm).Append("=").Append(I(d, off) != 0 ? 1 : 0);
				}
			}
			catch { }
			return sb.ToString();
		}

		private static int RollExpect = -1;      // 掷骰后期望的 _triedRollsCount
		private static string RollCheckCls = "";  // 掷骰断言所属窗口
		private static readonly List<int> BrownIds = new List<int>();
		private static readonly Dictionary<int, bool> BrownCache = new Dictionary<int, bool>();
		private static bool BrownReady;
		private static int BrownIndex;
		private static int LastBrownBird;
		private static string[] WantFoods = new string[0];
		private static int FoodIndex;
		private static string FoodPendingField;
		private static int FoodBefore;
		private static bool FoodRetried;
		private static int[] WantEggs = new int[0];
		private static int EggIndex;
		private static int EggBefore = -1;
		private static int EggPendingId;
		private static bool EggRetried;
		// 【选卡原语】picks 只用数字 id：托盘卡走 OnCardSelected(idx)，手牌点两次
		private static int[] WantPicks = new int[0];
		private static int PickIndex;
		private static int PickPendingId;
		private static int PickBefore = -1;
		// 同一张卡要点几次由窗口语义决定：弃牌类「第一次是放大预览，第二次才选中」，塞牌类一次即生效。
		private static int PickNeedClicks = 1;   // 这个窗口一张卡需要点几次
		private static int PickClicks;           // 已经点了几次
		private static bool PickExcOk;       // 上一次选卡点击本身是否 exc=0
		private static bool PickRetried;     // 进度没涨时是否已经重试过一次
		// 【选鸟原语】只在多选（matchingBirds.Count > 1）时用
		private static int[] WantBirds = new int[0];
		private static int BirdIndex;
		private static int BirdPendingId;
		private static bool PickHandMode;   // 本次 picks 走的是手牌路径（需要点两次）
		private static int PickHandBefore = -1;
		// 【交易】give/receive 各一个食物名，面板是 FoodTogglePanel
		private static string WantGive = "";
		private static string WantReceive = "";
		private static int TradeStep;       // 0=待给 1=待收 2=完成

		internal static string Run(int budget, int timeoutMs, string[] foods = null, int[] eggs = null, int[] picks = null, int[] birds = null, string give = null, string receive = null, string branch = null, string toward = null, string player = null, string bonus = null, int[] keep = null, string stage = null)
		{
			Begin(budget, timeoutMs, foods, eggs, picks, birds, give, receive, branch, toward, player, bonus, keep, stage);
			if (!Done.Wait(timeoutMs > 0 ? timeoutMs : 25000)) { return "工具仍在执行（已等 " + ((timeoutMs > 0 ? timeoutMs : 25000) / 1000) + " 秒,流程未中断,稍后再查）。trace:" + Environment.NewLine + Trace; }
			return Result;
		}
	
		// 非阻塞启动：给「出牌工具」这类同样跑在主线程的工具内部嵌套用（不能在主线程 Wait，会锁死）
		internal static void Begin(int budget, int timeoutMs, string[] foods = null, int[] eggs = null, int[] picks = null, int[] birds = null, string give = null, string receive = null, string branch = null, string toward = null, string player = null, string bonus = null, int[] keep = null, string stage = null)
		{
			lock (typeof(Settle))
			{
				if (Pending) return;   // 已在进行中就返回（非阻塞 Begin）
				Trace.Clear(); Result = ""; Handled = 0; Stall = 0; LastCls = ""; WaitNextCls = ""; BrownReady = false; BrownIndex = 0; BrownIds.Clear(); WantFoods = foods ?? new string[0]; FoodIndex = 0; FoodPendingField = null; FoodBefore = -1; FoodRetried = false; WantEggs = eggs ?? new int[0]; EggIndex = 0; EggBefore = -1; EggPendingId = 0; EggRetried = false;
				WantPicks = picks ?? new int[0]; PickIndex = 0; PickPendingId = 0; PickBefore = -1; PickExcOk = false; PickRetried = false;
				WantBirds = birds ?? new int[0]; BirdIndex = 0; BirdPendingId = 0;
				WantGive = give ?? ""; WantReceive = receive ?? ""; TradeStep = 0; WaitPopupClicks = 0; NotReadyCount = 0;
				WantBranch = branch ?? ""; WantToward = toward ?? ""; NeedSkipPopup = false;
				WantPlayer = player ?? ""; WantBonus = bonus ?? ""; WantKeep = keep ?? new int[0]; WantStage = stage ?? ""; KeepMode = false; KeepToggled = false; CopyTriggered = false; CopyStall = 0; CopyFp = "";
				DrawDumpFp = ""; DrawTries = 0; DrawHandBefore = -1; DrawFp = "";   // 抽牌窗诊断状态每轮清零
				DbStage = 0; DbPick = 0; DbCands.Clear();   // 抽奖励卡窗的两步状态：每次工具调用从「还没点卡」开始
				ResLog.Clear();
				try { ResHandBaseline.Clear(); ResHandBaseline.AddRange(Eggs.MyHandIds()); ResHandBefore = ResHandBaseline.Count; }
				catch { ResHandBefore = -1; }
				Says.Clear();
				// 【结构】按当前栖息地的棕色能力数量从右往左排队，逐个窗口推进
				try { BuildBrownQueue(); } catch { }
				if (BrownIds.Count > 0) Trace.AppendLine("[棕色链] 当前栖息地共 " + BrownIds.Count + " 只棕色能力: " + string.Join(",", BrownIds.ConvertAll(x => BirdZh(x) + "_" + x).ToArray()));
				DiscardTry = 0; DiscardPending = null; DiscardDone = 0; DiscardExcOk = false; DiscardIdx = -1; DiscardBeforeCount = -1;
				Budget = budget > 0 ? budget : 8;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
		}

		private static string Cls() { nint d = CurrentDecision(); return Ok(d) ? (SafeClassName(RP(d)) ?? "") : ""; }

		private static bool Has(nint d, string field) { int o; return FieldOffDeep(d, field, out o); }

		// 【修正】重复能力的目标鸟：排除触发者（每行最右侧那只），取最左侧可选的
		// 说明: 卡牌数据里没有能力文本,无法区分"棕色/猛禽",返回时在 trace 里注明
		private static int PickOtherBird(bool predatorOnly, out string note)
		{
			note = "";
			nint me = MyPlayerObj();
			if (!Ok(me)) { note = "找不到自己"; return -1; }
			string[] tk = { "_hf", "_hg", "_hw" };
			foreach (string t0 in tk)
			{
				nint t = FieldObj(me, t0);
				if (!Ok(t)) continue;
				var ids = new List<int>();
				foreach (nint b in Objs(FP(t, "Birds")))
				{
					int id = BirdId(b);
					if (id > 0) ids.Add(id);
				}
				if (ids.Count < 2) continue;          // 至少两只才谈得上"另一只"
				// 触发者 = 最右侧（列表最后一个），排除它
				int trigger = ids[ids.Count - 1];
				ids.RemoveAt(ids.Count - 1);
				int pick = ids[0];
				note = "行=" + t0 + " 触发者(排除)=" + trigger + " 选中=" + pick
					+ (predatorOnly ? " [无法区分猛禽能力,需模型复核]" : "");
				return pick;
			}
			note = "同栖息地没有可选择的第二只鸟";
			return -1;
		}

		private static string ClickBird(int id)
		{
			if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
			string en;
			if (BirdEn.TryGetValue(id, out en) && !string.IsNullOrEmpty(en))
			{
				string r = UiClickGo(en + "(Clone)");
				if (r != null && r.IndexOf("没找到", StringComparison.Ordinal) < 0) return r.Replace(Environment.NewLine, " ");
			}
			return "没找到 id=" + id;
		}

		// ── 字段优先：先把当前窗口读成一个结构，再按结构匹配处理器 ──
		private sealed class WindowInfo
		{
			public bool HasYes, UniqueBird, HasList;
			public string Toggle;
			public string StageField;
			public bool StageOn;
			public bool IsDraw, IsEgg, IsEggSpot, IsGainFood, IsGainFoodSupply, IsTuck, IsCache, IsDiscard, IsMove, IsRepeat;
		public bool IsPickHand;   // 【选牌通用】手牌弃牌/塞牌类窗口
		}

		// 成功路径只回一句话：每个窗口处理完记一句，trace 落盘，不占模型上下文
		private static readonly List<string> Says = new List<string>();
		// 【统一结果行】一行一个能力窗：`鸟名_id | 结果[:对象] | 细节`（规范见 全局信息输出对照.md 零之二）
		private static readonly List<string> ResLog = new List<string>();
		private static int ResHandBefore = -1;   // 结算开始时的手牌数（结束时做差 → 抽取鸟卡:...）
		private static readonly List<int> ResHandBaseline = new List<int>();   // 结算开始时的手牌 id（用于算“新抽到哪些”）
		// 掠食（掷骰）结果判定：按骰前记食物总量，窗口变化时看差值
		private static bool RollPending;
		private static string RollClsSnapshot = "";
		private static int RollFoodBefore;

		
		private static void Say(string s)
		{
			if (string.IsNullOrEmpty(s)) return;
			if (Says.Contains(s)) return;
			Says.Add(s);
			Trace.AppendLine("    ★ " + s);
		}
		
		private static string BirdTag()
		{
			int bid = 0;
			try { bid = CurrentBirdId(); } catch { }
			return bid > 0 ? (BirdZh(bid) + "_" + bid) : "未知鸟";
		}

		// 记一条结果行（同一行不重复记）
		private static void Res(string line)
		{
			if (string.IsNullOrEmpty(line)) return;
			if (ResLog.Count > 0 && ResLog[ResLog.Count - 1] == line) return;
			ResLog.Add(line);
			Trace.AppendLine("    ▸ " + line);
		}

		// 结算结束统一输出：每个能力窗一行；一条都没有就明说没收益
		private static string ResBlock()
		{
			var sb = new StringBuilder();
			// 手牌变多 = 抽到了鸟卡：统一补一行（不区分牌堆/托盘/别人的能力给的）
			try
			{
				if (ResHandBefore >= 0)
				{
					var nowIds = new List<int>(Eggs.MyHandIds());
					if (nowIds.Count > ResHandBefore && !HasResKind("抽取鸟卡"))
					{
						var names = new List<string>();
						// 只报「比开始时多出来的」：按 id 去重后整包列出（数量差异不做严格对齐，宁可多列不错列）
						foreach (int id in nowIds) if (!ResHandBaseline.Contains(id)) names.Add(BirdZh(id) + "_" + id);
						if (names.Count > 0) sb.AppendLine(BirdTag() + " | 抽取鸟卡:" + string.Join(",", names.ToArray()));
					}
				}
			}
			catch { }
			if (!string.IsNullOrEmpty(ExtraMoveResult))
			{
				ResLog.Add(ExtraMoveResult);
				ExtraMoveResult = ""; ExtraMoveTrigger = 0;
			}
			if (ResLog.Count == 0 && sb.Length == 0) return Environment.NewLine + "[能力结果] 本次能力没有产生收益";
			var all = new StringBuilder(Environment.NewLine + "[能力结果]");
			foreach (string l in ResLog) all.AppendLine(l);
			all.Append(sb.ToString());
			return all.ToString();
		}

		// 奖励卡结果文本：`获得奖励卡:名 | 规则全文 | 档位`（不带 id）
		private static string BonusResText(int id)
		{
			string desc = "";
			try { desc = StdBonusDesc(id); } catch { }
			string tier = "";
			try { if (!BonusTier.TryGetValue(id, out tier) || string.IsNullOrEmpty(tier)) tier = ""; } catch { }
			return "获得奖励卡:" + BonusZh(id)
				+ (desc.Length > 0 ? " | " + desc : "")
				+ (tier.Length > 0 ? " | " + tier : "");
		}

		private static bool HasResKind(string kw)
		{
			foreach (string l in ResLog) if (l.IndexOf(kw, StringComparison.Ordinal) >= 0) return true;
			return false;
		}

		// 「XX鸟 的能力： 压了一张牌」这种一句话
		private static void SayPower(string act)
		{
			int bid = 0;
			try { bid = CurrentBirdId(); } catch { }
			string who = bid > 0 ? (BirdZh(bid) + "_" + bid) : "";
			Say((who.Length > 0 ? who + " 的能力" : "能力") + ": " + act);
			// 顺手记进统一结果行（详细分支会用 Res() 覆盖成更准的措辞）
			Res((who.Length > 0 ? who : "未知鸟") + " | " + act);
		}
		
	// And/To 连接词（CamelCase 边界）：xxxAndYyy / xxxToYyy → 两段式，需要多处理一个窗口
	private static bool IsMultiStep(string cls)
	{
		if (string.IsNullOrEmpty(cls)) return false;
		return System.Text.RegularExpressions.Regex.IsMatch(cls, "[a-z0-9](And|To)[A-Z]");
	}

		private static string BrownLine()
		{
			if (BrownIds.Count == 0) return "";
			return Environment.NewLine + "[棕色链] 本行共 " + BrownIds.Count + " 只,已处理到第 " + Math.Min(BrownIndex + 1, BrownIds.Count) + " 只";
		}
		
		private static string SayText()
		{
			if (Says.Count == 0) return "";
			var sb = new StringBuilder();
			foreach (string s in Says) sb.AppendLine("· " + s);
			return sb.ToString();
		}
		
		// trace 落盘：成功时不回给模型，只给路径
		private static string DumpTrace()
		{
			try
			{
				string p = Path.Combine(OutDir, "settle-trace.log");
				File.AppendAllText(p, "===== " + DateTime.Now.ToString("HH:mm:ss") + " =====" + Environment.NewLine + Trace.ToString() + Environment.NewLine);
				return p;
			}
			catch { return ""; }
		}
		
		// 成功结束：只回一句话摘要；细节看日志
		private static void FinishOk(string headline)
		{
			string p = DumpTrace();
			string body = SayText();
			Result = headline + ResBlock() + Environment.NewLine + (body.Length > 0 ? body : "（没有任何可执行的动作）")
				+ BrownLine() + (p.Length > 0 ? Environment.NewLine + "  细节日志: " + p : "") + AbilityHint();
			Pending = false; Done.Set();
		}
		
		private static void FinishText(string text)
		{
			string extra = BrownLine();
			Result = text + ResBlock() + extra + AbilityHint(); Pending = false; Done.Set();
		}

	internal static void Tick()
		{
			long now = NowMs();
			if (now < NextStep) return;
			// 【无超时】
			try
			{
				nint d = CurrentDecision();
				string cls = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
				// 【掠食结果】上一轮按了骰子按钮：窗口一变就结算成败（靠食物增量判定，不猜）
				if (RollPending && cls != RollClsSnapshot)
				{
					RollPending = false;
					int after = 0;
					after = MyFoodTotal();
					int dlt = after - RollFoodBefore;
					if (dlt > 0) Res(BirdTag() + " | 投食器外抓到 " + dlt + " 食物,已缓存食物,掠食成功");
					else Res(BirdTag() + " | 投食器外没有符合要求的食物,掠食失败");
				}


				// 终止条件
				if (cls.Length == 0) { FinishOk("结算完成: 当前无决策（可能在横幅/动画层）"); return; }
				if (cls.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0) { FinishOk("结算完成: 回到选行动（处理了 " + Handled + " 个窗口）"); return; }
				if (cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) >= 0)
				{
					// 【等待窗】影响其他玩家的能力结算后，会挂一个横幅/弹窗，需要按空格继续。
					// 复用 wait_turn 的思路：有弹窗就按一次，最多 6 次，全程 NextStep 不 Sleep。
					string mask = PopupMaskText();
					if (mask != null && WaitPopupClicks < 1)
					{
						WaitPopupClicks++;
						string ar = UiAcceptFast();
						Trace.AppendLine("    → 等待窗弹窗（" + mask + "）," + ar + "（" + WaitPopupClicks + "/1,横幅只发一次 C）");
						NextStep = now + Math.Max(900, 1000); return;
					}
					FinishOk("结算完成: 回合已交出（处理了 " + Handled + " 个窗口"
						+ (WaitPopupClicks > 0 ? ",点了 " + WaitPopupClicks + " 次 C" : "") + "）");
					return;
				}

				// 先读当前栖息地的棕色激活能力队列，再逐个窗口处理
				if (!BrownReady)
				{
					BrownReady = true;
					BuildBrownQueue();
					if (BrownIds.Count > 0)
					{
						var names = new List<string>();
						foreach (int id in BrownIds) names.Add(BirdZh(id) + "_" + id);
						Trace.AppendLine("[棕色链] 本栖息地 " + BrownIds.Count + " 只,从右向左: " + string.Join(" / ", names.ToArray()));
						if (Budget < BrownIds.Count * 3) Budget = BrownIds.Count * 3;
					}
					else Trace.AppendLine("[棕色链] 当前栖息地没有棕色激活能力,按普通窗口处理");
				}

				int curBird = CurrentBirdId();
				if (curBird > 0)
				{
					int bi = BrownIds.IndexOf(curBird);
					if (bi >= 0) BrownIndex = bi;
					if (curBird != LastBrownBird)
					{
						LastBrownBird = curBird;
						Trace.AppendLine("    → 当前鸟 " + BirdZh(curBird) + "_" + curBird + " 能力: " + (PowerLine(curBird) ?? ""));
					}
				}

				// 排队 NEXT：上一步按下 Toggle/选牌后，等一帧再提交，避免主线程 Sleep
				if (WaitNextCls.Length > 0 && WaitNextCls != cls) WaitNextCls = "";
				if (WaitNextCls == cls)
				{
					WaitNextCls = "";
					// 走统一提交：面板方法 → 面板按钮 → NEXT → AcceptButton
					string nr = Commit(d, cls);
					Trace.AppendLine("    → 提交: " + nr.Replace(Environment.NewLine, " "));
					NextStep = now + Math.Max(700, 1000); return;
				}

				// ①.0 动画/过渡期间不点，等它 ready。
				// 软门槛：连续 2 次 false 后不再干等，强行试一次——有些窗口 IsReadyForInput 一直是 false 但确实能操作。
				if (!ReadyForInput(d))
				{
					int finOff;
					bool isFinished = FieldOffDeep(d, "finished", out finOff) && I(d, finOff) != 0;
					if (isFinished)
					{
						// finished=True 表示这一窗的动作已经走完，只是 IsReadyForInput 还没翻回来 → 直接提交
						NotReadyCount = 0;
						Trace.AppendLine("    → finished=True 但未就绪,直接提交");
					}
					else
					{
						NotReadyCount++;
						if (NotReadyCount <= 2)
						{
							Trace.AppendLine("    …等待就绪（IsReadyForInput=false," + NotReadyCount + "/2）");
							NextStep = now + Math.Max(350, 1000); return;
						}
						if (NotReadyCount == 3)
							Trace.AppendLine("    ⚠ IsReadyForInput 连续 false,软门槛放行,尝试一次");
						if (NotReadyCount > 32)
						{
							FinishText("动画未结束: IsReadyForInput 连续 " + NotReadyCount + " 次为 false,已停止" + Environment.NewLine + Trace);
							return;
						}
					}
				}
				else NotReadyCount = 0;
				
				// 预算与停滞：Handled 只在“窗口类名变化”时 +1，避免一个多步窗口很快耗尽预算
				var q = Quota.Read(d);
				var w = ReadWindow(d);
				// 【架构 v1】停滞判定改用统一指纹，不再只看 q.Done。
				// 这就是过去「连续 3 次无进度」的根源（很多窗口压根没有额度字段）。
				string fp = Fingerprint(d);
				if (cls == LastCls)
				{
					if (fp != LastFp) { Stall = 0; LastFp = fp; }
					else
					{
						Stall++;
						if (Stall >= 3)
						{
							FinishText("卡在 " + cls + "（指纹连续 3 次未变,已停止）" + Environment.NewLine
								+ "  指纹: " + fp + Environment.NewLine + Trace);
							return;
						}
					}
				}
				else
				{
					string prevCls = LastCls;
					LastCls = cls; LastFp = fp; Stall = 0; Handled++;
					if (IsMultiStep(prevCls)) { Budget++; Trace.AppendLine("    → " + prevCls + " 是 And/To 两段式: 预算+1,继续处理下一段"); }
					try { FoodPick.ClearPendingFace(); } catch { }
					TogPendField = ""; TogRetried = false;   // 换窗口就丢掉上一窗的 Toggle 校验状态,别在新窗口上乱按
					if (Handled > Budget) { FinishText("达到预算 " + Budget + " 个窗口,可能还有剩余" + Environment.NewLine + Trace); return; }
					Trace.AppendLine("[" + Handled + "] " + cls + "  fp=" + fp);
				}
					if (CheckTogglePending(d, now)) return;
				// 每步开始前,若残留跳过窗则点"不跳过"回面板
				// 额度不满、但确实已经没得选了：这时残留的跳过窗要按「跳过」把已选交出去，
				// 按「不跳过」会被送回面板，永远出不去。
				// 不再在派发前清扫跳过弹窗。
				// 原因：能力刚激活时是等玩家操作的空窗口，我们不点继续就不会有弹窗；
				// 现在只在「我们自己刚提交过、确实需要点跳过」时处理一次（NeedSkipPopup）。
				if (NeedSkipPopup)
				{
					if (HandleSkipPopup(false))
					{
						NeedSkipPopup = false;
						Trace.AppendLine("    → 提交后弹跳过窗,点「跳过」收尾");
						NextStep = now + Math.Max(600, 1000); return;
					}
				}
				// 【类名短路】少数窗口靠字段特征会被前面的选牌/蛋分支抢走（实测：抽奖励卡窗
				// DrawBonusCards_Decision 被当成蛋窗，报「额度 -1/1 没有可操作的鸟」），这里先按类名精确派发。
				// 规则：只放已实测过的类名；顺序 = 优先级。
				if (cls.StartsWith("DrawBonusCardsKeepOneRevealOne", StringComparison.Ordinal))
				{
					string rev0 = UiClickGo("ReverseBonusCard");
					Trace.AppendLine("抽奖励卡窗 → 翻牌 ReverseBonusCard → " + (rev0 ?? "").Replace(Environment.NewLine, " "));
					NextStep = now + Math.Max(900, 1000);
					return;
				}
				if (cls.StartsWith("DrawBonusCards", StringComparison.Ordinal))
				{
					HandleDrawBonusCards(d, cls, now);
					return;
				}
				if (cls.StartsWith("GenericChooseBonusCards", StringComparison.Ordinal))
				{
					HandleBonusChoose(d, cls, now);
					return;
				}
				// 能力：在刚才那行再打一张鸟卡（照常付费）→ 不代按，交回模型用 play_bird 执行
				// 【2026-12-11】抽牌窗必须排在蛋分支之前：DrawBirds_Decision 同时带蛋类字段，
				// 被 HandleEggBirds 抢走后报「额度 -1/2，没有可操作的鸟了」→ 直接 NEXT+跳过，把能力作废。
				// 【弃手牌族】DiscardBirds_Decision 独立窗口：点一次即选中，额度满再继续。
				// 名字里没有 To/And，不拆；也绝不能让带 BirdsLeftToChoose 的字段把它拐进蛋分支。
				if (cls.StartsWith("DiscardBirds", StringComparison.Ordinal) && !cls.Contains("To") && !cls.Contains("And"))
				{
					HandleDiscardHand(d, cls, now);
					return;
				}
				if (cls.StartsWith("DrawBirds", StringComparison.Ordinal))
				{
					HandleDrawBirds(d, cls, now);
					return;
				}
				if (IsSecondBirdDecision(cls))
				{
					HandleSecondBirdInHabitat(d, cls, now);
					return;
				}
				// keep：保留类窗口（keepToggle/_keepOneToggle/_cardsToKeep）
				// 复用 picks 选卡机制，选满后按 keep 开关，再 NEXT
				if (WantKeep.Length > 0 && (Has(d, "keepToggle") || Has(d, "_keepOneToggle") || Has(d, "_cardsToKeep") || Has(d, "_amountToKeep")))
				{
					if (!KeepMode)
					{
						KeepMode = true; WantPicks = WantKeep; PickIndex = 0;
						Trace.AppendLine("[keep] 保留 " + WantKeep.Length + " 张,复用 picks 选卡");
					}
					HandlePicks(d, cls, now);
					return;
				}
				// 【约定】类名里 Or 的两侧是二选一分支（不是先后两段），交给 HandleEitherBranch / branch 参数
				
				// 选玩家窗：只有「除自己外」的玩家可选，模型用 player=<id> 指定
				if (cls.IndexOf("ChoosePlayer", StringComparison.Ordinal) >= 0 || cls.IndexOf("ChooseOtherPlayer", StringComparison.Ordinal) >= 0)
				{
					HandleChoosePlayer(d, cls, now);
					return;
				}
								// 抽 2 留 1 的「翻牌」阶段：DrawBonusCardsKeepOneRevealOne 的候选是背面牌，
				// 必须先点 ReverseBonusCard 翻开，才会变成 GenericChooseBonusCards_Decision 让模型选。
				if (cls.IndexOf("DrawBonusCardsKeepOneRevealOne", StringComparison.Ordinal) >= 0)
				{
					string rev = UiClickGo("ReverseBonusCard");
					Trace.AppendLine("抽奖励卡窗 → 翻牌 ReverseBonusCard → " + (rev ?? "").Replace(Environment.NewLine, " "));
					NextStep = now + Math.Max(900, 1000);
					return;
				}
				if (cls.IndexOf("ChooseBonusCards", StringComparison.Ordinal) >= 0)
				{
					HandleBonusChoose(d, cls, now);
					return;
				}
				// 【额度检查】额度未满就点 NEXT 会弹跳过窗；此时停下让模型决定补齐还是放弃
				// 选择类窗口（有候选列表）不能因为"额度未满"就停——那正是要先选的时候
				int pickOff;
				bool isPicker = FieldOffDeep(d, "cardsFromHandToTuck", out pickOff)
					|| FieldOffDeep(d, "cardsDiscarded", out pickOff)
					|| FieldOffDeep(d, "_cardsTakenFromTray", out pickOff)
					|| FieldOffDeep(d, "laidEggs", out pickOff)
					|| FieldOffDeep(d, "Tray", out pickOff)
					|| FieldOffDeep(d, "drawCardInProgress", out pickOff)      // 抽牌类（牌堆/托盘）
					|| FieldOffDeep(d, "_hasDrawnACardFromDeck", out pickOff)
					|| FieldOffDeep(d, "_cardsDrawnFromDeck", out pickOff)
					|| FieldOffDeep(d, "cardsTakenCount", out pickOff)
					|| FieldOffDeep(d, "isDrawingCardFromDeck", out pickOff)
					|| FieldOffDeep(d, "cardsTakenFromDeck", out pickOff)
					|| FieldOffDeep(d, "foodChosen", out pickOff)
					|| FieldOffDeep(d, "Dice", out pickOff)
					|| FieldOffDeep(d, "ChosenDice", out pickOff)
					|| FieldOffDeep(d, "Eggs", out pickOff)           // 蛋槽数组
					|| FieldOffDeep(d, "birdPayment", out pickOff)    // 蛋支付
					|| FieldOffDeep(d, "_pay", out pickOff)           // 蛋支付
					|| (HasArrayField(d) && (Has(d, "amountToChoose") || Has(d, "_amountToChoose")))  // 通用: 有数组 + 有额度
					|| w.HasList
					|| w.Toggle != null
					|| w.IsGainFoodSupply;
				if (q.Has && !q.Satisfied && !isPicker && cls.IndexOf("RequirementNotFulfilled", StringComparison.Ordinal) < 0)
				{
					FinishText("[需要你决定]" + cls + " 额度未满: " + q.Describe() + "。面板仍打开,我没有点继续。"
						+ Environment.NewLine + "  A) 补齐 → 用对应工具把额度选满"
						+ Environment.NewLine + "  B) 放弃剩余 → ability_settle(action=skip)"
						+ Environment.NewLine + "trace:" + Environment.NewLine + Trace);
					return;
				}

				// ① 无收益
				if (cls.IndexOf("RequirementNotFulfilled", StringComparison.Ordinal) >= 0)
				{
					UiClickGo("NEXT"); Trace.AppendLine("    → NEXT(关闭)");
					NextStep = now + Math.Max(500, 1000); return;
				}

				// ①.2 【选鸟原语】候选多于一只时：给了 birds 就按它点，没给就列出来让模型选
				{
					int mbOff;
					int mbCount = 0;
					if (FieldOffDeep(d, "matchingBirds", out mbOff))
					{
						nint mb = P(d, mbOff);
						if (Ok(mb)) mbCount = I(mb, 12);
					}
					if (mbCount > 1)
					{
						if (WantBirds.Length > 0)
						{
							HandleBirds(d, cls, now);
							return;
						}
						// 【信息输出】候选多于一只但没给 birds → 列出来让模型选，不替它挑
						var bl = new StringBuilder();
						foreach (int bmag in BirdCandidates(d))
						{
							var brec = GetCard(bmag);
							bl.AppendLine("    id=" + bmag + " " + BirdZh(bmag) + " | 栖息地:" + brec.Habitats + " | 巢:" + brec.Nest + " 蛋容" + brec.Eggs + " | " + brec.Points + "分");
						}
						FinishText("[需要你决定]" + cls + " 有多只候选鸟,我不替你挑。" + Environment.NewLine + bl
							+ Environment.NewLine + "  用 ability_settle(action=settle, birds=[鸟id...]) 指定" + Environment.NewLine + Trace);
						return;
					}
				}
				// ①.5 已经在「选鸟下蛋/弃蛋」子界面时，P8 的 isYesChosen=True 会误抢分派。
				// 此时 NEXT 是无效动作（弹跳过窗 → 不跳过 → 回原窗口 → 死循环），必须先做蛋操作。
				{
					int elpOff;

					if (IsEggStageField(d, out elpOff))
					{
						Trace.AppendLine("    → 已进入下蛋子界面（_isEggLayingInProgress=True）,跳过 YesNo 分派");
						HandleEggBirds(d, cls, now);
						return;
					}
				}

				// 掠食塞牌：先 dec:OnDeckSelected 抽牌堆顶，系统自动比较翼展，1s 后点继续
				if (cls.IndexOf("TuckACardFromDeckIfSmaller", StringComparison.Ordinal) >= 0)
				{
					HandlePredatorTuck(d, cls, now);
					return;
				}

				// ①.5 死流程窗口：没有任何真实选择，直接提交继续（牌库顶掠食塞牌 / 储食 1 个食物 …）
				if (IsDeadFlowWindow(cls))
				{
					WaitNextCls = cls;
					Trace.AppendLine("    → 死流程窗口（无真实选择）,排队 NEXT: " + cls);
					NextStep = now + Math.Max(300, 1000);
					return;
				}

				// ② 对错确认（大小写两种），默认触发；但带唯一目标鸟时是 Confirm，不是二选一；
				// 且有进行中的子步骤时也不许走 YesNo（B10 守卫）
				if (w.HasYes && !w.UniqueBird && !HasPendingProgress(d))
				{
					// Toggle 是切换语义：已经选中时再按会取消，直接 NEXT
					if (YesChosen(d))
					{
						WaitNextCls = cls;
						Trace.AppendLine("    → 对错开关已选中,直接排队 NEXT");
						NextStep = now + Math.Max(250, 1000); return;
					}
					string fld = Has(d, "toggleYes") ? "toggleYes" : "ToggleYes";
					PressFieldOn(d, fld);
					WaitNextCls = cls;
					Trace.AppendLine("    → " + fld + "（未选中,已按,排队 NEXT）");
					NextStep = now + Math.Max(250, 1000); return;
				}

// ④ 重复他人能力（嵌套）：先点另一只鸟，选完会进入它的窗口，由下一轮循环继续
				if (w.IsRepeat)
				{
					bool predator = cls.IndexOf("Predator", StringComparison.Ordinal) >= 0;
					string pnote;
					int bid = PickOtherBird(predator, out pnote);
					Trace.AppendLine("    → " + pnote);
					if (bid > 0) { Trace.AppendLine("    → " + ClickBird(bid)); NextStep = now + Math.Max(500, 1000); return; }
					Trace.AppendLine("    → 没有可激活的目标,跳过");
					UiClickGo("NEXT");
					NextStep = now + Math.Max(500, 1000); return;
				}

				// ⑤ 移鸟
				if (w.IsMove)
				{
					// 目的地必须带上下文：这只鸟现在在哪、还能去哪。
					int mvOff;
					int mvBird = 0;
					if (FieldOffDeep(d, "_bird", out mvOff)) { nint bv = P(d, mvOff); if (Ok(bv)) mvBird = BirdId(bv); }
					if (mvBird <= 0 && FieldOffDeep(d, "bird", out mvOff)) { nint bv2 = P(d, mvOff); if (Ok(bv2)) mvBird = BirdId(bv2); }
					string[] hz = { "森林", "草原", "湿地" };
					string[] hfld = { "ToggleForest", "ToggleGrassland", "ToggleWetland" };
					int fromTr = BirdTrackOf(mvBird);
					string fromZh = fromTr >= 0 ? hz[fromTr] : "";
					var opts = new List<string>();
					for (int hi = 0; hi < 3; hi++)
					{
						if (hi == fromTr) continue;                       // 排除出发地
						if (!Has(d, hfld[hi])) continue;
						if (!ToggleUsable(d, hfld[hi])) continue;
						opts.Add(hz[hi]);
					}
					string who = mvBird > 0 ? (BirdZh(mvBird) + "_" + mvBird) : "这只鸟";
					string fromTxt = fromZh.Length > 0 ? ("现在在[" + fromZh + "]") : "现在在哪个栖息地没读到";
					if (opts.Count == 0)
					{
						Res(BirdTag() + " | 不处于栖息地最右侧,无法移动");
						FinishText("移鸟: " + who + " " + fromTxt + ",但没有其他可移入的栖息地（其余行已满或不可选）。"
							+ Environment.NewLine + "  这个能力无法执行 → 用 ability_settle(action=skip) 跳过" + Environment.NewLine + Trace);
						return;
					}
					string want = (WantToward ?? "").Trim();
					if (want.Length == 0)
					{
						FinishText("[需要你决定]要把 " + who + " " + fromTxt + " 移到别处,目的地我不替你选。"
							+ Environment.NewLine + "  可选: " + string.Join(" / ", opts.ToArray()) + "（已排除出发地）"
							+ Environment.NewLine + "  用 ability_settle(action=settle, toward=" + opts[0] + ") 指定"
							+ Environment.NewLine + Trace);
						return;
					}
					if (fromZh.Length > 0 && want == fromZh)
					{
						FinishText("移鸟: toward=" + want + " 就是它的出发地（" + who + " 现在在[" + fromZh + "]）,挪了等于没挪。"
							+ Environment.NewLine + "  可选: " + string.Join(" / ", opts.ToArray())
							+ Environment.NewLine + "  用 ability_settle(action=settle, toward=" + opts[0] + ") 重来" + Environment.NewLine + Trace);
						return;
					}
					int tgt = want == "森林" ? 0 : (want == "草原" ? 1 : (want == "湿地" ? 2 : -1));
					if (tgt < 0)
					{
						FinishText("移鸟: toward 只能填 森林 / 草原 / 湿地,你填的是「" + want + "」" + Environment.NewLine + Trace);
						return;
					}
					if (!opts.Contains(want))
					{
						FinishText("移鸟: 目的地[" + want + "]当前不可用（没这个开关、被禁用、或就是出发地）。"
							+ Environment.NewLine + "  " + who + " " + fromTxt + ",可选: " + string.Join(" / ", opts.ToArray()) + Environment.NewLine + Trace);
						return;
					}
					PressFieldOn(d, hfld[tgt]);
					WaitNextCls = cls;
					SayPower("把 " + who + " 从" + (fromZh.Length > 0 ? fromZh : "原处") + "移到" + want);
					Trace.AppendLine("    → 移到" + want + " " + hfld[tgt] + "（" + who + (fromZh.Length > 0 ? " 从" + fromZh : "") + ",模型指定,排队 NEXT）");
					NextStep = now + Math.Max(250, 1000); return;
				}

				// ⑥ 当前鸟产蛋（目标唯一）—— 精确匹配：排除 Tuck...ToLayEgg 这类两段式
				if (w.IsEgg && w.UniqueBird)
				{
					// 唯一目标的产蛋窗也必须「先放蛋、再确认」。
					// AcceptButtonClicked 在这个窗口是空操作,先点它会弹"想要跳过"把能力作废。
					int eggNeed2 = EggAmount(d);
					int eggDone2 = EggDone(d);
					if (eggNeed2 > 0 && (eggDone2 < 0 || eggDone2 < eggNeed2))
					{
						Trace.AppendLine("    → 唯一目标产蛋: 还要放 " + (eggNeed2 - (eggDone2 < 0 ? 0 : eggDone2))
							+ " 个（" + (eggDone2 < 0 ? 0 : eggDone2) + "/" + eggNeed2 + "）,先放蛋再确认");
						HandleEggBirds(d, cls, now);
						return;
					}
					PressMethodOn(d, "AcceptButtonClicked");
					Trace.AppendLine("    → 已放满 " + eggDone2 + "/" + eggNeed2 + ",AcceptButtonClicked");
					NextStep = now + Math.Max(500, 1000); return;
				}

				// ⑥.5 通用蛋操作：LayEggs / DiscardEggs 等，点有蛋/有空槽的鸟
				if (w.IsEgg && !w.UniqueBird)
				{
					HandleEggBirds(d, cls, now);
					return;
				}
				if (w.IsEggSpot)
				{
					HandleEggBirds(d, cls, now);
					return;
				}

				// ⑦.0 【选牌通用】手牌类窗口（弃手牌/塞手牌）：没给 picks 就把手牌清单交回模型，不替它挑。
				if (w.IsPickHand && WantPicks.Length == 0 && !(q.Has && q.Satisfied))
				{
					var hq = Quota.Read(d);
					var hs = new StringBuilder();
					foreach (int hid in Eggs.MyHandIds())
					{
						var hrec = GetCard(hid);
						hs.AppendLine("    id=" + hid + " " + BirdZh(hid) + " | 栖息地:" + hrec.Habitats
							+ " | 费用:" + CostZh(hrec.Food)
							+ " | 巢:" + hrec.Nest + " 蛋容" + hrec.Eggs + " | " + hrec.Points + "分");
					}
					FinishText("[需要你决定]" + cls + " 要从手牌里选,我不替你挑。"
						+ (hq.Has ? "  额度 " + hq.Done + "/" + hq.Need : "")
						+ Environment.NewLine + "  手牌: " + Environment.NewLine + hs
						+ Environment.NewLine + "  用 ability_settle(action=settle, picks=[卡id...]) 指定"
						+ Environment.NewLine + Trace);
					return;
				}
				// 每次点击是「切换选中」，picks 原语会连点两次 → 选中又被取消。
				if (cls.IndexOf("GenericChooseBirds", StringComparison.Ordinal) >= 0)
				{
					HandleChooseBirdsDiscard(d, cls, now);
					return;
				}
				int bcpOffEarly;
				if (cls.IndexOf("BonusCards", StringComparison.Ordinal) >= 0 || FieldOffDeep(d, "_cardsToChooseFrom", out bcpOffEarly))
				{
					HandleBonusChoose(d, cls, now);
					return;
				}
				// ⑦.1 【选卡原语】picks 显式指定时优先（手牌弃牌/塞牌、托盘选卡都走它）
				if (WantPicks.Length > 0)
				{
					HandlePicks(d, cls, now);
					return;
				}

				// ⑦ 抽卡（托盘优先，其次牌堆；AutoOne 自带额度满 → NEXT）
				if (w.IsDraw)
				{
					// 有多个候选时不替模型挑：把候选交回去，由模型用 picks=[卡id...] 决定。
					if (WantPicks.Length == 0 && !(q.Has && q.Satisfied) && DrawPick.CandidateCount() >= 2)
					{
						FinishText("[需要你决定]" + cls + " 有多个候选,我不替你挑。"
						+ Environment.NewLine + DrawPick.CandidateReport()
						+ Environment.NewLine + "  用 ability_settle(action=settle, picks=[卡id...]) 指定"
						+ Environment.NewLine + Trace);
						return;
					}
					string dr = DrawPick.AutoOne();
					// 抽到的卡由结算结束的「抽取鸟卡:」统一补（带 id）
					Trace.AppendLine("    → 抽卡: " + dr);
					NextStep = now + Math.Max(1200, 1000); return;
				}

				// ⑦.2 塞牌：cardsToTuckAmount + tuckedCardsAmount（有 tuckAllButton 就一键全塞）
				if (FieldOffDeep(d, "tuckedCardsAmount", out pickOff) && FieldOffDeep(d, "cardsToTuckAmount", out pickOff))
				{
					HandleTuck(d, cls, now);
					return;
				}

				// ⑦.3 弃食物：targetAmount + discardedFood + 六个食物 Button
				// 类名像 DiscardFoodToTuckCardsFromDeck / DiscardFoodToGainX 这种都走这里
				if (FieldOffDeep(d, "discardedFood", out pickOff) && FieldOffDeep(d, "targetAmount", out pickOff))
				{
					HandleDiscardFood(d, cls, now);
					return;
				}

				// ⑦.35 【交易】TradeFoodFromSupply：Give / Receive 两个面板
				if (Has(d, "Give") && Has(d, "Receive"))
				{
					HandleTrade(d, cls, now);
					return;
				}

				// ⑦.8 先掷骰、再把结果存鸟上的窗口（RollDiceOutsideBirdfeederAndCache 等）：
				// 这类窗口同时带 _foodType/_birdToCacheOn（看着像“储食”），但流程是「先掷骰 → 结果存到鸟上」，
				// 必须排在储食分支之前，否则会被当成纯储食窗丢给模型，把整条能力链卡死。
				{
					int rbOff;
					if (FieldOffDeep(d, "_rollButton", out rbOff) && Ok(P(d, rbOff)))
					{
						int ro, to2, mo2;
						if (FieldOffDeep(d, "_isRolling", out ro) && I(d, ro) != 0)
						{
							Trace.AppendLine("    → 掷骰中,等待");
							NextStep = now + Math.Max(500, 1000); return;
						}
						bool hasTried = FieldOffDeep(d, "_triedRollsCount", out to2);
						bool hasMax = FieldOffDeep(d, "_maxRollsCount", out mo2);
						if (hasTried && hasMax && I(d, to2) < I(d, mo2))
						{
							RollFoodBefore = MyFoodTotal(); RollPending = true; RollClsSnapshot = cls;
							string rr = PressFieldOn(d, "_rollButton");
							RollExpect = I(d, to2) + 1;
							RollCheckCls = cls;
							SayPower("掷了 1 次骰子");
							Trace.AppendLine("    → 掷骰 " + rr + "（次数 " + I(d, to2) + "/" + I(d, mo2) + "）");
							NextStep = now + Math.Max(900, 1000); return;
						}
						// 没得重投（次数用尽）时，如果一次都没投过 = 场外根本没有骰子
						if (hasTried && I(d, to2) == 0 && hasMax && I(d, mo2) >= 1)
							Res(BirdTag() + " | 投食器外没有多余的骰子,无法掠食");
						// 掷完就无脑 NEXT：有没有掷出目标面由游戏自己判定（有就缓存、没有就提示“这次没有”并跳过）
						WaitNextCls = cls;
						Trace.AppendLine("    → 重投完成（有符合就自动缓存、没有自动跳过）,排队 NEXT");
						NextStep = now + Math.Max(300, 1000); return;
					}
				}

				// 目标已确定、无需玩家选择的确认窗：直接继续（不影响随机性，无脑过）
				// 例：LayEggOnCurrentBird_Decision = 在“当前这只鸟”上产 1 蛋，_take 恒为 True
				if (cls.IndexOf("LayEggOnCurrentBird", StringComparison.Ordinal) >= 0)
				{
					WaitNextCls = cls;
					Trace.AppendLine("    → 目标已确定的下蛋确认窗（" + cls + "）,排队 NEXT");
					NextStep = now + Math.Max(300, 1000); return;
				}

				// 【P1-1】Food(Cache)：储食窗（食物存到鸟上）。字段复杂、点法未实测，先交模型
				if (Has(d, "foodToCache") || Has(d, "_cachedFoodOn") || Has(d, "_foodType") || Has(d, "_birdToCacheOn"))
				{
					HandleFieldsOnly(d, cls, now, "储食");
					return;
				}

				// ⑦.4 从供应堆取食: amount + 食物按钮,模型给 foods=["果","麦"]
				if (w.IsGainFoodSupply)
				{
					HandleSupplyFood(d, cls, now);
					return;
				}

				// ⑦.5 从投食器取食（能力窗口里的“获得1麦/蜜”之类）
				if (w.IsGainFood)
				{
					HandleFeederFood(d, cls, now);
					return;
				}
				// 出牌流程 / 打出时能力：单独归类（以后 play_bird 用它嵌套 settle）
				if (IsPlayBirdWindow(cls))
				{
					HandlePlayFlow(d, cls, now);
					return;
				}
				// 只有确实是奖励卡窗口才走它。
// DrawBirds_Decision 在 settle 内部直接处理（不来回调 draw_cards）。
				// 注意：卡片能力触发的抽牌【没有】槽位升级换资源那一步，所以这里不询问 exchange。
				if (cls.IndexOf("DrawBirds", StringComparison.Ordinal) >= 0)
				{
					HandleDrawBirds(d, cls, now);
					return;
				
				}
				// GenericChooseBirds：从手牌弃任意数量（弃 k 抓 k+1）。每次点击是「切换选中」，
					// 同一张卡只能点一次，点两次会取消选中（上一轮连点导致全部取消就是这个）。
					if (cls.IndexOf("GenericChooseBirds", StringComparison.Ordinal) >= 0)
					{
						HandleChooseBirdsDiscard(d, cls, now);
						return;
					}
				// 弃奖励卡换食物 的决定窗（第二个窗口，才是 keep/discard 的真正选择）
				if (cls.IndexOf("DiscardBonusCardToCacheFood", StringComparison.Ordinal) >= 0)
				{
					HandleBonusDiscard(d, cls, now);
					return;
				}
				// 抽奖励卡窗：收下 / 弃掉换食物，交给模型选
				if (cls.IndexOf("DrawBonusMayDiscardBonusToCacheFood", StringComparison.Ordinal) >= 0)
				{
					HandleBonusDraw(d, cls, now);
					return;
				}
				// ④.5 复制能力窗：选玩家（可能没有这步）→ 列鸟+能力 → 选一条 → 触发 → 回本窗提交
				// 所有复制类能力都走同一个处理器（棕/白/黄/奖励卡），不只 CopyBrownPower
				if (cls.IndexOf("Copy", StringComparison.Ordinal) >= 0
					&& (cls.IndexOf("Power", StringComparison.Ordinal) >= 0 || cls.IndexOf("BonusCard", StringComparison.Ordinal) >= 0))
				{
					HandleCopy(d, cls, now);
					return;
				}
				// 【R64①】二选一分支窗（下蛋 / 从投食器取食）：先做可行性预检，不可行的那支不选
				{
					string eggF0 = FindToggleByKeyword(d, "layegg");
					string foodF0 = FindToggleByKeyword(d, "gainfood");
					if (foodF0 == null) foodF0 = FindToggleByKeyword(d, "feeder");
					if (eggF0 != null && foodF0 != null)
					{
						HandleEitherBranch(d, cls, now);
						return;
					}
				}

				// ⑦.9 通用 Toggle：没有候选列表时，点第一个非 YesNo 的 Toggle 再 NEXT
				if (!w.HasList)
				{
					// Or 窗口/单选组：默认已经选中一支时，直接 NEXT；再按 Toggle 会取消
					// 【B18 守卫】已经点了 Toggle 也要确认额度：额度没满就提交等于静默放弃收益
					if (AnyNonYesToggleOn(d) && !HasPendingProgress(d) && (!q.Has || q.Satisfied))
					{
						WaitNextCls = cls;
						Trace.AppendLine("    → 已有 Toggle 选中,直接排队 NEXT");
						NextStep = now + Math.Max(250, 1000); return;
					}
					// Or 分支：模型用 branch=<Toggle字段名> 指定走哪一支，不再默认取第一个。
					var toggles = new List<string>();
					CollectToggles(d, toggles);
					if (WantBranch.Length > 0)
					{
						if (!Has(d, WantBranch))
						{
							FinishText("[需要你决定]" + cls + " 上没有字段 " + WantBranch + "。可选的开关: "
							+ Environment.NewLine + ToggleReport(d, toggles)
							+ Environment.NewLine + "  用 ability_settle(action=settle, branch=<上面某个字段名>) 指定"
							+ Environment.NewLine + Trace);
							return;
						}
						PressFieldOn(d, WantBranch);
						WaitNextCls = cls;
						Trace.AppendLine("    → Or 分支 " + WantBranch + "（模型指定,排队 NEXT）");
						NextStep = now + Math.Max(250, 1000); return;
					}
					if (toggles.Count >= 2)
					{
						FinishText("[需要你决定]" + cls + " 有 " + toggles.Count + " 个分支开关,我不替你选。"
							+ Environment.NewLine + ToggleReport(d, toggles)
							+ Environment.NewLine + "  用 ability_settle(action=settle, branch=<上面某个字段名>) 指定"
							+ Environment.NewLine + Trace);
						return;
					}
					string tf = w.Toggle;
					if (tf != null)
					{
						PressFieldOn(d, tf);
						WaitNextCls = cls;
						Trace.AppendLine("    → Toggle " + tf + "（原本未选中,已按,排队 NEXT）");
						NextStep = now + Math.Max(250, 1000); return;
					}
				}

				// 这些类目前点法不明确或只需按钮/NEXT，绝不猜点
				if (cls.IndexOf("ResetBirdfeeder", StringComparison.Ordinal) >= 0)
				{
					HandleFeederReroll(d, cls, now);
					return;
				}
				if (cls.IndexOf("RefillTray", StringComparison.Ordinal) >= 0)
				{
					HandleRefreshTray(d, cls, now);
					return;
				}
				if (cls.IndexOf("Resolve", StringComparison.Ordinal) >= 0)
				{
					HandleFieldsOnly(d, cls, now, "结算/计分");
					return;
				}
				if (cls.IndexOf("TradeCardFromHandWithTrayCard", StringComparison.Ordinal) >= 0)
				{
					HandleSwap(d, cls, now);
					return;
				}
				if (cls.IndexOf("Steal", StringComparison.Ordinal) >= 0)
				{
					HandleFieldsOnly(d, cls, now, "偷取");
					return;
				}
				if (cls.IndexOf("PlaceToken", StringComparison.Ordinal) >= 0 || cls.IndexOf("PlaceAction", StringComparison.Ordinal) >= 0)
				{
					HandleFieldsOnly(d, cls, now, "放置");
					return;
				}
				if (cls.IndexOf("ChooseResourceToPay", StringComparison.Ordinal) >= 0 || cls.IndexOf("SelectEggsToGiveAndPay", StringComparison.Ordinal) >= 0)
				{
					HandleFieldsOnly(d, cls, now, "支付");
					return;
				}

				// ⑧ 两段式：先做第一步，NEXT 交出去（第二步由下一轮循环接手）
				string body = cls.EndsWith("_Decision") ? cls.Substring(0, cls.Length - 9) : cls;
				string a, bSecond;
				if (SplitTwoStage(body, out a, out bSecond))
				{
					// 【结构性修正】先判断当前处于第几段，避免重复执行第一步
					bool inSecond = w.StageOn;
					// stage 兜底：模型用动作名指定当前段（只在读不到阶段位时生效）
					if (!inSecond && WantStage.Length > 0)
					{
						string bs = bSecond ?? "";
						bool hit = (WantStage.IndexOf("产蛋", StringComparison.Ordinal) >= 0 && bs.IndexOf("LayEgg", StringComparison.Ordinal) >= 0)
							|| (WantStage.IndexOf("塞牌", StringComparison.Ordinal) >= 0 && bs.IndexOf("Tuck", StringComparison.Ordinal) >= 0)
							|| (WantStage.IndexOf("抽卡", StringComparison.Ordinal) >= 0 && bs.IndexOf("Draw", StringComparison.Ordinal) >= 0)
							|| (WantStage.IndexOf("储食", StringComparison.Ordinal) >= 0 && bs.IndexOf("Cache", StringComparison.Ordinal) >= 0)
							|| (WantStage.IndexOf("取食", StringComparison.Ordinal) >= 0 && (bs.IndexOf("GainFood", StringComparison.Ordinal) >= 0 || bs.IndexOf("TakeFood", StringComparison.Ordinal) >= 0))
							|| (WantStage.IndexOf("弃", StringComparison.Ordinal) >= 0 && bs.IndexOf("Discard", StringComparison.Ordinal) >= 0);
						if (hit) { inSecond = true; Trace.AppendLine("[stage] 模型指定走第二段: " + WantStage); }
					}
					if (inSecond)
					{
						Trace.AppendLine("    → 两段式第二段（第一步已完成）: " + bSecond);
						// 【R126/P0-5】第二段按动词分派，不再写死 DrawCard
						if (bSecond.IndexOf("Draw", StringComparison.Ordinal) >= 0)
						{
							PressMethodOn(d, "DrawCard");
							Trace.AppendLine("    → DrawCard（排队 NEXT）");
						}
						else if (bSecond.IndexOf("LayEgg", StringComparison.Ordinal) >= 0 && w.IsEgg)
						{
							HandleEggBirds(d, cls, now);
							return;
						}
						else
						{
							Trace.AppendLine("    → 第二段未识别,按 NEXT 收尾");
						}
						WaitNextCls = cls;
						NextStep = now + Math.Max(400, 1000); return;
					}
					Trace.AppendLine("    → 两段式第一段: " + a);
					if (a.IndexOf("Tuck", StringComparison.Ordinal) >= 0 && a.IndexOf("Hand", StringComparison.Ordinal) >= 0)
					{
						int hid = FirstHandCard();
						if (hid > 0) { Trace.AppendLine("    → 塞手牌 " + ClickBird(hid)); NextStep = now + Math.Max(500, 1000); return; }
					}
					if (a.IndexOf("Discard", StringComparison.Ordinal) >= 0 && a.IndexOf("Card", StringComparison.Ordinal) >= 0)
					{
						int hid = FirstHandCard();
						if (hid > 0) { Trace.AppendLine("    → 弃手牌 " + ClickBird(hid)); NextStep = now + Math.Max(500, 1000); return; }
					}
					// 子步骤已经完成时，NEXT 就是正确的提交方式，不该被 B18 拦下。
					// 判据：玩家已选 / 目标鸟已定 / 蛋已放满 / 交易两项已选。
					bool subDone = false;
					int so;
					if (FieldOffDeep(d, "_selectedPlayer", out so)) { nint pv = P(d, so); if (Ok(pv)) subDone = true; }
					if (!subDone && FieldOffDeep(d, "_bird", out so)) { nint bv = P(d, so); if (Ok(bv)) subDone = true; }
					if (!subDone && FieldOffDeep(d, "trade", out so) && I(d, so) != 0) subDone = true;
					if (!subDone && Has(d, "laidEggs"))
					{
						int need0 = EggAmount(d), done0 = EggDone(d);
						if (need0 > 0 && done0 >= need0) subDone = true;
					}
					if (subDone)
					{
						WaitNextCls = cls;
						Trace.AppendLine("    → 两段式第一段「" + a + "」已完成,排队提交");
						NextStep = now + Math.Max(300, 1000); return;
					}

					// 禁止「先点继续」——先点继续在游戏里等于静默放弃收益，
					// 而且窗口可能不关也可能直接跳过，两种都不报错，比卡住严重。
					FinishText("[需要你决定]两段式窗口 " + cls + ",第一段「" + a + "」没有已知处理方式。"
						+ Environment.NewLine + "  规则: 除了白名单（RequirementNotFulfilled / YesNo 已选中 / 选满即提交）,一律不许先点继续"
						+ Environment.NewLine + "  可用 field: 用 ability_settle(action=\"field:<字段名>\") 主动按"
						+ Environment.NewLine + q.Describe()
						+ Environment.NewLine + Trace);
					return;
				}

				// 【R64③】canActivate=False 时 NEXT/accept/skip 全都无效 → 直接判定不可用，别点继续
				{
					int caOff;
					if (FieldOffDeep(d, "canActivate", out caOff) && I(d, caOff) == 0)
					{
						FinishText("[需要你决定]" + cls + " 的 canActivate=False,当前选择无法提交。"
							+ Environment.NewLine + "  这种状态下 NEXT / accept / skip 都不会有反应（会死锁）,我没有点继续。"
							+ Environment.NewLine + "  可用 ability_settle(action=\"field:<字段名>\") 手工改选,或 action=skip 放弃"
							+ Environment.NewLine + Trace);
						return;
					}
				}
				// ⑨ 兜底：不猜，交回模型
				FinishText("遇到未登记窗口,停止并交回模型: " + cls + Environment.NewLine + Trace);
			}
			catch (Exception ex) { FinishText("能力结算异常: " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + Trace); }
		}

		// ── 当前栖息地的棕色激活能力队列 ──
		private static nint GameDriverObj()
		{
			nint cls = ClassAny("", "GameStateDriver");
			if (!Ok(cls)) return 0;
			foreach (nint o in FindAllOf(cls))
				if (Ok(o) && NativeAlive(o) && InHier(o)) return o;
			return 0;
		}

		private static nint CurrentController()
		{
			nint drv = GameDriverObj();
			if (!Ok(drv)) return 0;
			int off;
			if (!FieldOffDeep(drv, "_currentPlayerController", out off)) return 0;
			nint c = P(drv, off);
			return Ok(c) && NativeAlive(c) ? c : 0;
		}

		private static int CurrentBirdId()
		{
			nint c = CurrentController();
			if (!Ok(c)) return 0;
			int off;
			if (!FieldOffDeep(c, "<CurrentBird>k__BackingField", out off)) return 0;
			nint bird = P(c, off);
			return Ok(bird) ? BirdId(bird) : 0;
		}

		private static bool IsBrownPower(int id)
		{
			bool cached;
			if (BrownCache.TryGetValue(id, out cached)) return cached;
			bool brown = false;
			try
			{
				nint v = FindCardView(id);
				if (Ok(v))
				{
					nint ph = CompOfField(v, "BirdPowerHeader");
					if (Ok(ph))
					{
						string term = PropString(ph, "mTerm") ?? "";
						string color, timing;
						MapTiming(term, out color, out timing);
						brown = color == "棕色";
					}
				}
			}
			catch { }
			BrownCache[id] = brown;
			return brown;
		}

		private static void BuildBrownQueue()
		{
			BrownIds.Clear();
			nint c = CurrentController();
			if (!Ok(c)) return;
			int off;
			if (!FieldOffDeep(c, "<CurrentTrack>k__BackingField", out off)) return;
			nint track = P(c, off);
			if (!Ok(track) || !PlausibleObj(track)) return;
			foreach (nint b in Objs(FP(track, "Birds")))
			{
				if (!PlausibleObj(b)) continue;
				int id = BirdId(b);
				if (id <= 0 || !IsBrownPower(id)) continue;
				BrownIds.Add(id);
			}
			// 棕色能力从右向左结算
			BrownIds.Reverse();
		}

		private static int SupplyAmount(nint d)
		{
			int off;
			if (FieldOffDeep(d, "amount", out off)) return I(d, off);
			if (FieldOffDeep(d, "_amountToChoose", out off)) return I(d, off);
			return -1;
		}

		private static int SupplyChosen(nint d)
		{
			int off;
			// 不能用 chosenFoodButtons.Count（恒 6），要用 foodGain 六项之和
			if (!FieldOffDeep(d, "foodGain", out off)) return -1;
			return Quota.FoodSum(P(d, off));
		}

		private static string FoodTypeZh(int ft)
		{
			string[] n = { "?", "虫", "麦", "果", "鱼", "鼠", "虫|麦", "蜜", "蜜|果", "蜜|麦" };
			return ft >= 0 && ft < n.Length ? n[ft] : ("?" + ft);
		}

		private static string SupplyAvailable(nint d)
		{
			int off;
			if (!FieldOffDeep(d, "availableFoodTypes", out off)) return "—";
			nint arr = P(d, off);
			if (!Ok(arr)) return "—";
			int n = I(arr, 12);
			var list = new List<string>();
			for (int i = 0; i < n && i < 12; i++)
			{
				int ft = I(arr, 16 + i * 4);
				list.Add(FoodTypeZh(ft));
			}
			return list.Count == 0 ? "—" : string.Join("/", list.ToArray());
		}

		private static string SupplyFieldFor(string zh)
		{
			switch ((zh ?? "").Trim())
			{
				case "虫": return "invertebrateButton";
				case "麦": return "seedButton";
				case "果": return "fruitButton";
				case "鱼": return "fishButton";
				case "鼠": return "rodentButton";
				case "蜜": return "nectarButton";
			}
			return null;
		}

		private static string PressButtonField(nint d, string field)
		{
			int off;
			if (!FieldOffDeep(d, field, out off)) return "无字段 " + field;
			nint btn = P(d, off);
			if (!PlausibleObj(btn) || !NativeAlive(btn)) return "字段空/已销毁 " + field;
			int o2;
			nint onClick = FieldOff(RP(btn), "m_OnClick", out o2) ? P(btn, o2) : 0;
			if (Ok(onClick))
			{
				nint inv = il2cpp_class_get_method_from_name(RP(onClick), "Invoke", 0);
				if (inv != 0) { il2cpp_runtime_invoke(inv, onClick, null, out nint e0); return field + " m_OnClick exc=" + e0.ToString("X"); }
			}
			nint m = il2cpp_class_get_method_from_name(RP(btn), "OnPointerClick", 1);
			if (m != 0) { il2cpp_runtime_invoke(m, btn, new nint[1] { MakePointerEventData() }, out nint e1); return field + " OnPointerClick exc=" + e1.ToString("X"); }
			return "无法触发 " + field;
		}


		internal static string ClickEggSlot(nint d, int idx)
		{
			int off;
			if (!FieldOffDeep(d, "eggs", out off)) return "窗口没有 eggs 字段";
			nint arr = P(d, off);
			if (!Ok(arr)) return "eggs 为空";
			int n = I(arr, 12);
			if (idx < 0 || idx >= n) return "索引越界（共 " + n + " 个蛋槽）";
			nint img = (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + idx * 4));
			if (!PlausibleObj(img) || !NativeAlive(img)) return "第 " + idx + " 个蛋槽无效/已销毁";
			string tn = SafeClassName(RP(img)) ?? "?";
			nint m = il2cpp_class_get_method_from_name(RP(img), "OnPointerClick", 1);
			if (m != 0)
			{
				il2cpp_runtime_invoke(m, img, new nint[1] { MakePointerEventData() }, out nint e);
				return "eggslot[" + idx + "](" + tn + ") OnPointerClick exc=" + e.ToString("X");
			}
			return "蛋槽类型 " + tn + " 没有 OnPointerClick";
		}



		// 动画/过渡期间点击会被吞掉，状态机停在中间 → 软锁（只能手工恢复）。
		// 所有点击入口统一先过这一关：IsVisible / IsReadyForInput / finished / cancelled。
		internal static bool ReadyForInput(nint d)
		{
			if (!Ok(d)) return false;
			int off;
			if (FieldOffDeep(d, "<IsVisible>k__BackingField", out off) && I(d, off) == 0) return false;
			if (FieldOffDeep(d, "<IsReadyForInput>k__BackingField", out off) && I(d, off) == 0) return false;
			if (FieldOffDeep(d, "finished", out off) && I(d, off) != 0) return false;
			if (FieldOffDeep(d, "cancelled", out off) && I(d, off) != 0) return false;
			return true;
		}

		// 统一的「提交当前窗口」：不再各处硬点 NEXT。
		// 顺序：面板自己的确认方法 → 面板内确认按钮字段 → 全局 NEXT → AcceptButton。
		// 有些窗口（如抽卡）NEXT 和 AcceptButton 都是空操作，只认面板内那个按钮。
		internal static string Commit(nint d, string cls)
		{
			var log = new StringBuilder();
			// 【硬护栏 1】回合/轮次横幅在挡：此时任何“继续”都会点成横幅按钮（会把后面的能力全部跳过、直接进下一回合）
			if (BannerPopupUp()) return "回合开始横幅真的在弹,本次不提交（先 wait_turn 收横幅）";
			// 【硬护栏 2】额度没满就点继续 = 放弃这条能力（实测一下跳掉两个能力窗）
			try
			{
				var qc = Quota.Read(d);
				if (qc.Has && !qc.Satisfied) return "额度未满（" + qc.Done + "/" + qc.Need + "）,本次不提交";
			}
			catch { }
			// 动画没结束就别点，点了会被吞并且卡死状态机；
			// 但 finished=True 说明这一窗的动作已经走完，只是 IsReadyForInput 还没翻回来，
			// 这时提交是安全的——别处的就绪判定已经软放行，这里跟着统一。
			if (!ReadyForInput(d))
			{
				int finOff1;
				bool fin1 = FieldOffDeep(d, "finished", out finOff1) && I(d, finOff1) != 0;
				if (!fin1) return "动画未结束（IsReadyForInput=false）,本次不提交";
			}
			// ① 面板自己的确认方法
			foreach (string mn in new string[] { "AcceptButtonClicked", "OnAcceptButton", "NextButtonClicked", "OnNextButtonClicked", "ConfirmButtonClicked" })
			{
				nint m = il2cpp_class_get_method_from_name(RP(d), mn, 0);
				if (m == 0) continue;
				il2cpp_runtime_invoke(m, d, null, out nint e);
				log.Append(mn).Append("()=").Append(e.ToString("X")).Append(" ");
				break;
			}
			// ② 面板内确认按钮字段（抽卡这类窗口的入口在这里）
			foreach (string fn in new string[] { "nextButton", "confirmButton", "okButton", "submitButton",
				"_nextButton", "_confirmButton", "acceptButton", "_okButton", "doneButton" })
			{
				if (!Has(d, fn)) continue;
				log.Append(fn).Append(": ").Append(PressFieldOn(d, fn));
				return log.ToString();
			}
			// ③ 全局 NEXT → AcceptButton
			string nr = UiClickGo("NEXT") ?? "";
			log.Append("NEXT=").Append(nr.Replace(Environment.NewLine, " "));
			if (nr.IndexOf("没找到", StringComparison.Ordinal) >= 0)
			{
				string ar = UiClickGo("AcceptButton") ?? "";
				log.Append(" AcceptButton=").Append(ar.Replace(Environment.NewLine, " "));
			}
			return log.ToString();
		}

		// 【选鸟原语】birds=[id...]：只在候选多于一只时才需要模型指定。
		// 单一目标（matchingBirds.Count <= 1）由各处理器自动决定，不走这里。
		// 【信息输出】候选鸟列表（matchingBirds 里可能是 id，也可能是 BirdCardView/Bird 对象）
		// 这只鸟现在在哪一行（0森林 1草原 2湿地），-1 = 没找到
		private static int BirdTrackOf(int id)
		{
			if (id <= 0) return -1;
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			string[] tk = { "_hf", "_hg", "_hw" };
			for (int i = 0; i < 3; i++)
			{
				nint t = FieldObj(me, tk[i]);
				if (!Ok(t)) continue;
				foreach (nint b in Objs(FP(t, "Birds")))
				{
					if (BirdId(b) == id) return i;
				}
			}
			return -1;
		}

		// 这个 Toggle 现在能不能按（m_Interactable；读不到就当能用）
		private static bool ToggleUsable(nint d, string field)
		{
			int off;
			if (!FieldOffDeep(d, field, out off)) return false;
			nint tg = P(d, off);
			if (!Ok(tg)) return false;
			int o2;
			if (FieldOffDeep(tg, "m_Interactable", out o2)) return I(tg, o2) != 0;
			return true;
		}

		// 候选鸟：① matchingBirds 字段 → ② 决策上的 Get*Available* 方法 → ③ 真的没有
		private static List<int> BirdCandidates(nint d)
		{
			var ids = new List<int>();
			int off;
			if (FieldOffDeep(d, "matchingBirds", out off))
			{
				nint lst = P(d, off);
				if (Ok(lst))
				{
					int n = I(lst, 12);
					nint items = P(lst, 8);
					if (Ok(items))
					{
						for (int i = 0; i < n && i < 12; i++)
						{
							nint el = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
							if (el == 0) continue;
							if (el.ToInt64() < 100000)
							{
								int id0 = (int)el.ToInt64();
								if (id0 > 0 && !ids.Contains(id0)) ids.Add(id0);
								continue;
							}
							if (!PlausibleObj(el)) continue;
							int bid = BirdId(el);
							if (bid > 0 && !ids.Contains(bid)) ids.Add(bid);
						}
					}
				}
			}
			if (ids.Count == 0)
			{
				try { if (FillFromGetter(d)) foreach (int gid in GetterIds) if (!ids.Contains(gid)) ids.Add(gid); } catch { }
			}
			return ids;
		}

		private static void HandleBirds(nint d, string cls, long now)
		{
			if (BirdPendingId > 0)
			{
				Trace.AppendLine("    → 选鸟 " + BirdPendingId + " 已点,继续下一个");
				BirdPendingId = 0; BirdIndex++;
				NextStep = now + Math.Max(400, 1000); return;
			}
			if (BirdIndex >= WantBirds.Length)
			{
				WaitNextCls = cls;
				Trace.AppendLine("    → 选鸟列表已用完（" + WantBirds.Length + " 只）,排队 NEXT");
				NextStep = now + Math.Max(300, 1000); return;
			}
			int id = WantBirds[BirdIndex];
			BirdPendingId = id;
			string r = Ability.SelectBirdViaDecision(id);
			// 能力窗里的 LayEggs_Decision 不是草原那套鸟卡，按名字点不到（实测「没找到 id=77 的鸟卡」）；
			// 这种窗口自带 OnLayAllEggsButtonClicked/0（游戏自己的「一键下蛋」），用它把额度填满。
			if (r != null && r.IndexOf("没找到", StringComparison.Ordinal) >= 0)
			{
				string ar = PressMethodOn(d, "OnLayAllEggsButtonClicked");
				Trace.AppendLine("    → 点不到鸟卡,改调 OnLayAllEggsButtonClicked → " + ar);
				if (ar.IndexOf("exc=0", StringComparison.Ordinal) >= 0) SayPower("产下1颗鸟蛋");
			}
			Trace.AppendLine("    → 选鸟 " + BirdZh(id) + "_" + id + " → " + r + ",待校验");
			NextStep = now + Math.Max(500, 1000);
		}

		// 选玩家：调决策自己的 PlayerSelected(PlayerButton)，不点头像
		// PlayerButton 结构：PlayerToggle(Toggle) / <PlayerId>(String) / PlayerPortraitUI
		// PlayerPortraitUI 没有 Button 组件，靠 Clicked 事件，所以最稳的是 PlayerSelected。
		internal static string SelectPlayer(nint d, string wantId)
		{
			if (!Ok(d)) return "无决策";
			int off;
			if (!FieldOffDeep(d, "PlayerButtons", out off)) return "窗口没有 PlayerButtons";
			nint list = P(d, off);
			if (!Ok(list)) return "PlayerButtons 为空";
			int n = I(list, 12);
			if (n <= 0) return "PlayerButtons 里没有元素";
			nint items = P(list, 8);
			if (!Ok(items)) return "PlayerButtons items 为空";
			for (int i = 0; i < n && i < 10; i++)
			{
				nint pb = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
				if (!PlausibleObj(pb) || !NativeAlive(pb)) continue;
				string pid = "";
				int po;
				if (FieldOffDeep(pb, "<PlayerId>k__BackingField", out po)) pid = Str(P(pb, po)) ?? "";
				if (pid.Length == 0 && FieldOffDeep(pb, "PlayerId", out po)) pid = Str(P(pb, po)) ?? "";
				if (pid != wantId) continue;
				nint m = il2cpp_class_get_method_from_name(RP(d), "PlayerSelected", 1);
				if (m == 0) return "该窗口没有 PlayerSelected 方法";
				il2cpp_runtime_invoke(m, d, new nint[1] { pb }, out nint e);
				return "PlayerSelected(" + pid + ") exc=" + e.ToString("X");
			}
			return "PlayerButtons 里没有 PlayerId=" + wantId;
		}

		// 【交易】TradeFoodFromSupply：Give / Receive 两个 FoodTogglePanel，各点一个食物 Toggle
		private static readonly string[] TradeFoodZh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		private static readonly string[] TradeFoodFld = { "Invertebrate", "Seed", "Fruit", "Fish", "Rodent", "Nectar" };

		private static string ClickPanelFood(nint d, string panelField, string zh)
		{
			int idx = Array.IndexOf(TradeFoodZh, (zh ?? "").Trim());
			if (idx < 0) return "未知食物「" + zh + "」（可选 虫/麦/果/鱼/鼠/蜜）";
			int off;
			if (!FieldOffDeep(d, panelField, out off)) return "窗口没有 " + panelField;
			nint panel = P(d, off);
			if (!PlausibleObj(panel) || !NativeAlive(panel)) return panelField + " 面板为空/已销毁";
			return PressFieldOn(panel, TradeFoodFld[idx]);
		}

		private static void HandleTrade(nint d, string cls, long now)
		{
			if (WantGive.Length == 0 && WantReceive.Length == 0)
			{
				FinishText("[需要你决定]交易窗口 " + cls + Environment.NewLine
					+ "  用 ability_settle(action=\"settle\", give=\"麦\", receive=\"蜜\") 指定" + Environment.NewLine + Trace);
				return;
			}
			if (TradeStep == 0)
			{
				if (WantGive.Length == 0) { TradeStep = 1; NextStep = now + Math.Max(150, 1000); return; }
				string r = ClickPanelFood(d, "Give", WantGive);
				Trace.AppendLine("    → 交易 给出「" + WantGive + "」→ " + r + ",待校验");
				TradeStep = 1; NextStep = now + Math.Max(500, 1000); return;
			}
			if (TradeStep == 1)
			{
				if (WantReceive.Length == 0) { TradeStep = 2; NextStep = now + Math.Max(150, 1000); return; }
				string r = ClickPanelFood(d, "Receive", WantReceive);
				Trace.AppendLine("    → 交易 收取「" + WantReceive + "」→ " + r + ",待校验");
				TradeStep = 2; NextStep = now + Math.Max(500, 1000); return;
			}
			TradeStep = 0;
			WaitNextCls = cls;
			SayPower("交易:" + WantGive + " 换 " + WantReceive);
			Trace.AppendLine("    → 交易已选（给 " + WantGive + " / 收 " + WantReceive + "）,排队提交");
			NextStep = now + Math.Max(300, 1000);
		}

		// 【选卡原语】picks=[id...]：只做一件事——按 id 点卡。
		// 托盘卡走 DrawPick.ClickById（内部已用 OnCardSelected(索引)）；
		// 手牌卡点两次（第一次选中、第二次确认），这是弃牌/塞牌的固定交互。
		// 进度口径统一：先取额度自带的 Done（Quota 里每个窗口有专用映射），
		// 再和各进度 List 的 Count 取较大值。cardsToChooseFrom 类的进度字段是 chosenCardViews，
		private static int PickDoneNow(nint d)
		{
			int best = -1;
			try
			{
				var q0 = Quota.Read(d);
				if (q0.Has && q0.Done >= 0) best = q0.Done;
			}
			catch { }
			// cardsFromHandToTuck 是「手牌列表」（17 个 null），拿它当 done 会误判额度已满、直接跳过选择
			string[] names = { "chosenCardViews", "cardsDiscarded", "_cardsTakenFromTray", "_selectedCards", "cardsToTuck" };
			foreach (string nm in names)
			{
				int off;
				if (!FieldOffDeep(d, nm, out off)) continue;
				int n = ListLen(P(d, off));
				if (n > best) best = n;
			}
			return best;
		}

		// ===== 原子处理器层（action × source） =====
		// 约定：
		// 能吃透的类别（掷骰/重置投食器/计分/结算/刷新托盘/交换）按已知按钮或 NEXT 处理；
		// 点不明确的（储食/偷取/放置/移除/支付/重复）只输出字段与候选，返回 need-model，绝不猜点。

		// 说明：Dice(Roll) 目前仍在 ⑦.85 分支里内联实现（带 tried/max 守卫），
		// 等实测覆盖后再抽成独立处理器，避免现在抽出来丢掉守卫逻辑。

		// 【P1-2】Feeder(Reroll)：重置投食器 —— 有重掷按钮就按，没有就 NEXT（多数窗口点继续即可）
		private static void HandleFeederReroll(nint d, string cls, long now)
		{
			string[] btns = { "_resetButton", "resetButton", "_rerollButton", "rerollButton", "_resetDiceButton", "_rerollDiceButton" };   // _resetButton = 能力专属刷新（实测 ResetBirdfeederGetAllOfType... 用它）
			foreach (string b in btns)
			{
				int bo;
				if (!FieldOffDeep(d, b, out bo) || !Ok(P(d, bo))) continue;
				string rr = PressFieldOn(d, b);
				Trace.AppendLine("    → 重置投食器 " + b + " → " + rr);
				NextStep = now + Math.Max(500, 1000); return;
			}
			WaitNextCls = cls;
			Trace.AppendLine("    → 无重掷按钮,按继续（NEXT）");
			NextStep = now + Math.Max(300, 1000);
		}

		// 【P1-3】RefreshTray：刷新托盘（点刷新按钮，没有就 NEXT）
		private static void HandleRefreshTray(nint d, string cls, long now)
		{
			string[] btns = { "_refreshTrayButton", "refreshTrayButton", "_refreshButton", "RefreshButton" };
			foreach (string b in btns)
			{
				int bo;
				if (!FieldOffDeep(d, b, out bo) || !Ok(P(d, bo))) continue;
				string rr = PressFieldOn(d, b);
				Trace.AppendLine("    → 刷新托盘 " + b + " → " + rr);
				NextStep = now + Math.Max(500, 1000); return;
			}
			WaitNextCls = cls;
			NextStep = now + Math.Max(300, 1000);
		}

		// 【P1-3】Swap：交换类，有 picks 就复用选卡；否则交回模型
		private static void HandleSwap(nint d, string cls, long now)
		{
			if (WantPicks.Length > 0) { HandlePicks(d, cls, now); return; }
			FinishText("交换窗: 请用 picks=[卡id...]（或 give/receive）指定" + Environment.NewLine + "  类名 " + cls + Environment.NewLine + Trace);
		}

		// 【P1-3】FieldsOnly：读得到字段但点法不确定的类，只报字段，交模型
		private static void HandleFieldsOnly(nint d, string cls, long now, string what)
		{
			var sb = new StringBuilder("[需要你决定]" + what + "窗（" + cls + "）" + Environment.NewLine);
			try
			{
				foreach (string fld in new string[] { "_birdsToResolve", "_notActivatedBirds", "foodToCache", "_cachedFoodOn", "_foodType", "_birdToCacheOn", "_playersToStealFrom", "playerButtons", "_tokens", "_availableSlots", "_chosenSlots", "Dice", "_eggIcons", "_predatorsToRepeat", "_repeatedPredators", "_cardsToPickFrom", "validCardsToChoose", "birdsLeftToChoose" })
				{
					int fo;
					if (!FieldOffDeep(d, fld, out fo)) continue;
					sb.AppendLine("  " + fld + " = " + P(d, fo).ToString("X"));
				}
			}
			catch { }
			sb.Append(Trace);
			FinishText(sb.ToString());
		}

		// 死流程窗口：模型/玩家没有真实选择，直接点继续即可。
		// 已确认：牌库顶掠食塞牌（TuckACardFromDeckIfSmaller）、储食 1 个食物（Cache1FoodFromSupply）。
		// 以后遇到同类「只点继续」的窗口，往里加即可，避免每个都单独写分支。
		private static readonly string[] DeadFlowClasses =
		{
			"Cache1FoodFromSupply",
			"CacheFoodFromSupply",
		};

		private static bool IsDeadFlowWindow(string cls)
		{
			foreach (string k in DeadFlowClasses)
				if (cls.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
			return false;
		}

		private static void HandlePicks(nint d, string cls, long now)
		{
			var q = Quota.Read(d);
			int done = PickDoneNow(d);
			if (done < 0) done = 0;

			if (PickPendingId > 0)
			{
				int after = PickDoneNow(d);
				int handNow = Eggs.MyHandIds().Count;
				// 生效判定：进度涨了，或手牌数变了（塞牌/弃牌都会让手牌少一张）
				bool progressed = after > PickBefore || (PickHandMode && handNow != PickHandBefore);
				if (progressed)
				{
					Trace.AppendLine("    → 选卡 " + PickPendingId + " 生效（进度 " + PickBefore + "→" + after
						+ (PickHandMode ? ",手牌 " + PickHandBefore + "→" + handNow : "") + ",点了 " + PickClicks + "/" + PickNeedClicks + " 次）");
					PickPendingId = 0; PickExcOk = false; PickRetried = false; PickIndex++;
					NextStep = now + Math.Max(300, 1000); return;
				}
				// 还没点够次数就继续点（弃牌：第一次放大，第二次才选中）
				if (PickClicks < PickNeedClicks)
				{
					PickClicks++;
					string r2 = PickHandMode ? Eggs.ClickHandCard(PickPendingId) : DrawPick.ClickById(PickPendingId);
					PickExcOk = ExcZero(r2);
					Trace.AppendLine("    → 选卡 " + PickPendingId + " 第 " + PickClicks + "/" + PickNeedClicks + " 次点击（弃牌类第一次只是放大预览）→ " + r2);
					NextStep = now + Math.Max(450, 1000); return;
				}
				// 次数已够仍无变化：再等一帧复核（面板可能晚一拍刷新），仍无变化才判失败——绝不点第三次
				if (PickExcOk && !PickRetried)
				{
					PickRetried = true;
					Trace.AppendLine("    → 选卡 " + PickPendingId + " 已点满 " + PickClicks + " 次仍无变化,再等一帧复核");
					NextStep = now + Math.Max(400, 1000); return;
				}
				Trace.AppendLine("    ⚠ 选卡 " + PickPendingId + " 未生效（点了 " + PickClicks + " 次）,跳过");
				PickPendingId = 0; PickClicks = 0; PickIndex++;
				NextStep = now + Math.Max(300, 1000); return;
			}

			// 判满用 PickDoneNow 量到的进度（含 cardsDiscarded 等实测字段），不能只看 Quota.Done
			if (q.Has && done >= q.Need)
			{
				// keep 窗口：选满后先按 keep 开关，再交给 NEXT
				if (KeepMode && !KeepToggled)
				{
					string tf = null;
					if (Has(d, "keepToggle")) tf = "keepToggle";
					else if (Has(d, "_keepOneToggle")) tf = "_keepOneToggle";
					if (tf != null) { string kres = PressFieldOn(d, tf); Trace.AppendLine("[keep] 按 " + tf + " → " + kres); }
					KeepToggled = true;
					NextStep = now + Math.Max(350, 1000); return;
				}
				WaitNextCls = cls;
				SayPower("选了 " + done + " 张牌");
				Trace.AppendLine("    → 选卡已满 " + done + "/" + q.Need + ",排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}

			if (PickIndex >= WantPicks.Length)
			{
				// 【额度循环】数组用完了但额度还没满 → 回到第一个重复使用，直到额度满
					if (q.Has && done < q.Need && PickIndex > 0)
				{
					PickIndex = 0;
					Trace.AppendLine("    → picks 用完了,额度还差 " + (q.Need - q.Done) + ",从第一个循环复用");
				}else{
				FinishText("[需要你决定]选卡 " + done + "/" + (q.Has ? q.Need : -1)
					+ Environment.NewLine + "  用 ability_settle(picks=[卡id...]) 指定" + Environment.NewLine + Trace);
				return;
			}
			}

			int id = WantPicks[PickIndex];
			PickBefore = done;
			// 弃牌类窗口固定两次：第 1 次选中（进中间弃牌区）、第 2 次确认；塞牌类一次即生效。用类名判定。
			// （实测 DiscardBirds：两次点完再点第 3 次会把牌点回手里）
			PickNeedClicks = cls.IndexOf("Discard", StringComparison.Ordinal) >= 0 ? 2 : 1; PickClicks = 1;

			var hand = Eggs.MyHandIds();
			if (hand.Contains(id))
			{
				PickHandMode = true;
				PickHandBefore = hand.Count;
				string r = Eggs.ClickHandCard(id);
				PickExcOk = ExcZero(r);
				Trace.AppendLine("    → 选卡 手牌 " + id + " 第一次点击 → " + r + ",待校验");
				NextStep = now + Math.Max(450, 1000); return;
			}

			PickHandMode = false;
			string kr = DrawPick.ClickById(id);
			PickExcOk = ExcZero(kr);
			Trace.AppendLine("    → 选卡 " + id + " → " + kr + ",待校验");
			NextStep = now + Math.Max(500, 1000);
		}

		// 塞牌：优先 tuckAllButton（MCButton → OnPointerClick），断言 tuckedCardsAmount 增长
	// 抽完再弃：进度只看决策字段（严禁用手牌数判断，手牌里含刚抽到的卡）
	private static void HandleDrawThenDiscard(nint d, string cls, long now)
	{
		int need = 0, o1;
		if (FieldOffDeep(d, "amountToChoose", out o1)) need = I(d, o1);
		else if (FieldOffDeep(d, "_amountToChoose", out o1)) need = I(d, o1);
		int tray = 0, deck = 0;
		if (FieldOffDeep(d, "_cardsTakenFromTray", out o1)) { nint l1 = P(d, o1); if (Ok(l1)) tray = I(l1, 12); }
		if (FieldOffDeep(d, "_cardsDrawnFromDeck", out o1)) { nint l2 = P(d, o1); if (Ok(l2)) deck = I(l2, 12); }
		int takenCnt = FieldOffDeep(d, "cardsTakenCount", out o1) ? I(d, o1) : 0;
		int done = Math.Max(takenCnt, tray + deck);
		int discardNeed = FieldOffDeep(d, "amountDiscard", out o1) ? I(d, o1) : 0;
		Trace.AppendLine("    [抽弃两段] need=" + need + " done=" + done + "(托盘" + tray + "/牌堆" + deck + "/计数" + takenCnt + ") 弃=" + discardNeed);
		if (done < need)
		{
			nint mD = il2cpp_class_get_method_from_name(RP(d), "OnDeckSelected", 0);
			string rr = "无 OnDeckSelected";
			if (mD != 0) { il2cpp_runtime_invoke(mD, d, null, out nint eD); rr = "OnDeckSelected exc=" + eD.ToString("X"); }
			Trace.AppendLine("    → 牌堆抽 " + (done + 1) + "/" + need + " → " + rr);
			NextStep = now + 1800; return;
		}
		// 本窗口只负责“抽牌”；弃牌发生在回合结束的独立窗口，绝不能在这里点手牌
		// （实测：双击手牌 = 打出手牌，会越级触发 PlayBird 与食物不足弹窗）
		WaitNextCls = cls;
		Trace.AppendLine("    → 抽满 " + done + "/" + need + "，点 NEXT 收窗（弃牌留到回合结束窗口）");
		NextStep = now + 800;
		WaitNextCls = cls; NextStep = now + 800;
	}

		private static void HandleTuck(nint d, string cls, long now)
		{
			int o1, o2;
			int done = FieldOffDeep(d, "tuckedCardsAmount", out o1) ? I(d, o1) : -1;
			int need = FieldOffDeep(d, "cardsToTuckAmount", out o2) ? I(d, o2) : -1;
			if (need < 0) { FinishText("塞牌: 读不到 cardsToTuckAmount" + Environment.NewLine + Trace); return; }
			if (done < 0) done = 0;

			// 验证上一次
			if (TuckPending)
			{
				if (done > TuckBefore)
				{
					Trace.AppendLine("    → 塞牌生效 " + TuckBefore + "→" + done + "/" + need);
					TuckPending = false;
				}
				else
				{
					Trace.AppendLine("    → 塞牌按钮未生效（" + done + "/" + need + "）");
					TuckPending = false; TuckTries++;
				}
				NextStep = now + Math.Max(350, 1000); return;
			}

			if (done >= need)
			{
				TuckTries = 0;
				WaitNextCls = cls;
				SayPower("塞入" + need + "张牌");
				Trace.AppendLine("    → 塞牌已满 " + done + "/" + need + ",排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}

			if (TuckTries >= 3)
			{
				FinishText("塞牌: 点了 3 次都没有增加（" + done + "/" + need + "）" + Environment.NewLine + Trace);
				return;
			}

			if (Has(d, "tuckAllButton"))
			{
				string r = PressFieldOn(d, "tuckAllButton");
				TuckPending = true; TuckBefore = done;
				Trace.AppendLine("    → 一键全塞 tuckAllButton → " + r + ",待校验");
				NextStep = now + Math.Max(500, 1000); return;
			}

			FinishText("塞牌: 没有 tuckAllButton,需要逐张点（当前 " + done + "/" + need + "）"
				+ Environment.NewLine + "  可用 ability_settle(action=\"field:<按钮字段>\") 手动推进" + Environment.NewLine + Trace);
		}

		// 弃食物：点食物 Button（m_OnClick），断言 discardedFood.Count +1
		// 字段：targetAmount / discardedFood(List) / playerFood(Rules.Food) / 六个 Button
		private static bool ExcZero(string r)
		{
			if (string.IsNullOrEmpty(r)) return false;
			int i = r.IndexOf("exc=", StringComparison.Ordinal);
			if (i < 0) return false;
			return r.Substring(i + 4).Trim() == "0";
		}
		
		// 食物名 → 下标（0虫 1麦 2果 3鱼 4鼠 5蜜）
		private static int FoodZhIndex(string zh)
		{
			switch ((zh ?? "").Trim())
			{
				case "虫": case "无脊椎": return 0;
				case "麦": case "种子": case "谷": return 1;
				case "果": case "水果": return 2;
				case "鱼": return 3;
				case "鼠": case "啮齿": return 4;
				case "蜜": case "花蜜": return 5;
			}
			return -1;
		}
		
		private static void HandleDiscardFood(nint d, string cls, long now)
		{
			int targetOff;
			int target = FieldOffDeep(d, "targetAmount", out targetOff) ? I(d, targetOff) : -1;
			if (target <= 0) { FinishText("弃食物: 读不到 targetAmount" + Environment.NewLine + Trace); return; }
			int[] food = FoodPick.MyFoodCounts();
			string[] zh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
			string[] flds = { "Invertebrate", "Seed", "Fruit", "Fish", "Rodent", "Nectar" };
			
			// 校验上一次点击：只判 exc（exc≠0 一律算失败）。
			// 不再用"持有数没降"判负——这个面板点了可能只是选中,提交时才真扣,
			// 拿数量变化当判据会把正常的点击判成失败，然后去点下一个食物。
			if (DiscardPending != null)
			{
				if (DiscardExcOk)
				{
					DiscardDone++;
					int nowCount = (DiscardIdx >= 0 && DiscardIdx < 6) ? Math.Max(0, food[DiscardIdx]) : -1;
					Trace.AppendLine("    → 弃食物 " + DiscardPending + " 生效（exc=0,持有 " + DiscardBeforeCount + "→" + nowCount + "）,已弃 " + DiscardDone + "/" + target);
				DiscardPending = null; DiscardTry = 0; DiscardIdx = -1; DiscardBeforeCount = -1;
				}
				else
				{
					Trace.AppendLine("    → 弃食物 " + DiscardPending + " 未生效（exc≠0）,换下一个");
					DiscardPending = null; DiscardIdx = -1; DiscardBeforeCount = -1; DiscardTry++;
				}
				NextStep = now + Math.Max(300, 1000); return;
			}
			
			if (DiscardDone >= target)
			{
				DiscardTry = 0; DiscardPending = null; DiscardDone = 0;
				WaitNextCls = cls;
				SayPower("弃掉" + target + "份食物");
				Trace.AppendLine("    → 弃食物已满 " + target + "/" + target + ",排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}
			
			// 不替模型挑弃哪种食物：没给 foods 就把手上存量交回去让它决定。
			if (WantFoods.Length == 0)
			{
				var have = new StringBuilder();
				for (int i = 0; i < 6; i++) if (food[i] > 0) have.Append(food[i]).Append(zh[i]).Append(" ");
				FinishText("[需要你决定]弃食物 0/" + target + ",我不替你挑弃哪种。"
					+ Environment.NewLine + "  我手上的食物: " + (have.Length > 0 ? have.ToString() : "无")
					+ Environment.NewLine + "  用 ability_settle(action=settle, foods=[\"虫\",\"麦\"]) 按顺序指定；可重复"
					+ Environment.NewLine + "  放弃这次弃食物 → ability_settle(action=skip)"
					+ Environment.NewLine + Trace);
				return;
			}
			
			if (DiscardTry >= WantFoods.Length)
			{
				// 【额度循环】指定的都点完了但额度还没满 → 从第一个重复使用
				DiscardTry = 0;
				Trace.AppendLine("    → foods 用完了,额度还差 " + (target - DiscardDone) + ",从第一个循环复用");
			}
			
			int fi = FoodZhIndex(WantFoods[DiscardTry]);
			if (fi < 0)
			{
				FinishText("弃食物: 不认识的食物「" + WantFoods[DiscardTry] + "」,只能填 虫/麦/果/鱼/鼠/蜜" + Environment.NewLine + Trace);
				return;
			}
			if (food[fi] <= 0)
			{
				Trace.AppendLine("    ⚠ 手上没有" + zh[fi] + ",跳过 foods[" + DiscardTry + "]");
				DiscardTry++;
				NextStep = now; return;
			}
			if (!Has(d, flds[fi]))
			{
				FinishText("弃食物: 当前窗口没有 " + flds[fi] + " 按钮,这个食物点不了" + Environment.NewLine + Trace);
				return;
			}
			DiscardIdx = fi; DiscardBeforeCount = food[fi];
			string r = PressButtonField(d, flds[fi]);
			DiscardPending = flds[fi]; DiscardExcOk = ExcZero(r);
			Trace.AppendLine("    → 弃食物 " + (DiscardDone + 1) + "/" + target + " 「" + zh[fi] + "」→ " + flds[fi] + " " + r + ",待校验");
			NextStep = now + Math.Max(450, 1000);
		}
		private static void HandleSupplyFood(nint d, string cls, long now)
		{
			int amount = SupplyAmount(d);
			int chosen = SupplyChosen(d);
			if (amount <= 0) { FinishText("供应堆取食: 读不到 amount,交回模型" + Environment.NewLine + Trace); return; }
			if (FoodPendingField != null)
			{
				int after = SupplyChosen(d);
				if (after > FoodBefore)
				{
					Trace.AppendLine("    → " + FoodPendingField + " 生效,已选 " + FoodBefore + "→" + after);
					FoodPendingField = null; FoodRetried = false; FoodIndex++;
					NextStep = now + Math.Max(300, 1000); return;
				}
				if (!FoodRetried)
				{
					FoodRetried = true;
					string r2 = PressFieldOn(d, FoodPendingField);
					Trace.AppendLine("    → " + FoodPendingField + " 未生效,改 OnPointerClick: " + r2);
					NextStep = now + Math.Max(350, 1000); return;
				}
				FinishText("供应堆取食: 按钮 " + FoodPendingField + " 点了两次没增加已选数（" + FoodBefore + "→" + after + "）" + Environment.NewLine + Trace);
				return;
			}
			if (chosen >= amount)
			{
				WantFoods = new string[0]; FoodIndex = 0; FoodPendingField = null;
				WaitNextCls = cls;
				SayPower("获得了" + chosen + "份食物");
				Trace.AppendLine("    → 供应堆已选满 " + chosen + "/" + amount + ",排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}
			if (FoodIndex >= WantFoods.Length)
			{
				// 【额度循环】指定列表用完了但额度还没满 → 从第一个重复使用
				FoodIndex = 0;
				Trace.AppendLine("    → foods 用完了,额度还差 " + (amount - chosen) + ",从第一个循环复用");
			}
			string want = (WantFoods[FoodIndex] ?? "").Trim();
			string field = SupplyFieldFor(want);
			if (field == null) { FinishText("供应堆取食: 不认识的食物「" + want + "」；可选: " + SupplyAvailable(d) + Environment.NewLine + Trace); return; }
			if (!Has(d, field)) { FinishText("供应堆取食: 当前窗口没有 " + field + "；可选: " + SupplyAvailable(d) + Environment.NewLine + Trace); return; }
			FoodBefore = chosen; FoodPendingField = field; FoodRetried = false;
			string pr = PressButtonField(d, field);
			Trace.AppendLine("    → 供应堆取食 " + (FoodIndex + 1) + "/" + WantFoods.Length + " 「" + want + "」→ " + field + " " + pr + ",待校验");
			NextStep = now + Math.Max(350, 1000); return;
		}

		// 【选食物·投食器】两段式：点骰子 → 等下一帧找选面面板 → 选面。
		// 而且 wantFood=0 时默认取双面的后面，等于工具替模型选了面。
		// ================= 分支可行性预检 + Toggle 回退 =================

		// 投食器现在有没有骰子
		private static bool FeederHasDice()
		{
			try { return FoodPick.DiceCountPublic() > 0; } catch { return false; }
		}

		// 投食器能不能刷新（和 gain_foods 工具同一套判断：RerollButton 存在且本轮没用过）
		private static bool FeederRerollAvailable(nint d)
		{
			if (!Ok(d)) return false;
			int off;
			if (!FieldOffDeep(d, "RerollButton", out off) || !Ok(P(d, off))) return false;
			if (FieldOffDeep(d, "birdfeederWasRerolled", out off) && I(d, off) != 0) return false;
			return true;
		}

		// 「从投食器取食」这一支现在能不能完成
		private static bool GainFoodFeasible(nint d)
		{
			return FeederHasDice() || FeederRerollAvailable(d);
		}

		// 按字段名找分支 Toggle（名字里含关键词）
		private static string FindToggleByKeyword(nint d, string kw)
		{
			var ts = new List<string>();
			CollectToggles(d, ts);
			foreach (string nm in ts)
			{
				if (nm.ToLowerInvariant().IndexOf(kw, StringComparison.Ordinal) >= 0) return nm;
			}
			return null;
		}

		// 【R64①】二选一分支窗口：先做可行性预检，不可行的那支绝不选。
		// 例：LayEggsOnBirdOrGainFoodFromBirdFeeder，投食器空且没有刷新按钮 → 取食支物理上不可能完成，
		// 选了它只会 canActivate=False 死锁（NEXT/accept/skip 全都无效）。
		private static void HandleEitherBranch(nint d, string cls, long now)
		{
			string eggFld = FindToggleByKeyword(d, "layegg");
			string foodFld = FindToggleByKeyword(d, "gainfood");
			if (foodFld == null) foodFld = FindToggleByKeyword(d, "feeder");
			bool canEgg = Has(d, "Eggs") || Has(d, "laidEggs") || Has(d, "amountToLayEgg") || eggFld != null;
			bool canGain = GainFoodFeasible(d);
			string why = "投食器骰子 " + (FeederHasDice() ? "有" : "0") + ",刷新" + (FeederRerollAvailable(d) ? "可用" : "不可用");

			string want = (WantBranch ?? "").Trim();
			if (want.Length > 0)
			{
				bool wantGain = want.ToLowerInvariant().IndexOf("gain", StringComparison.Ordinal) >= 0
					|| want.ToLowerInvariant().IndexOf("food", StringComparison.Ordinal) >= 0
					|| want.ToLowerInvariant().IndexOf("feeder", StringComparison.Ordinal) >= 0;
				if (wantGain && !canGain)
				{
					FinishText("[需要你决定]你要走「从投食器取食」支,但它现在做不了（" + why + "）。"
						+ Environment.NewLine + "  可行的是「下蛋」支" + (eggFld != null ? "（" + eggFld + "）" : "")
						+ Environment.NewLine + "  用 ability_settle(action=settle, branch=" + (eggFld ?? "<下蛋支字段>") + ") 改走另一支"
						+ Environment.NewLine + Trace);
					return;
				}
				PressToggleTracked(d, want, cls, now);
				return;
			}

			// 取食支不可行 → 自动走下蛋支（如果下蛋支存在）
			if (!canGain && eggFld != null)
			{
				Trace.AppendLine("    → 取食支不可行（" + why + "）,自动改选下蛋支 " + eggFld);
				PressToggleTracked(d, eggFld, cls, now);
				return;
			}
			// 两支都不可行 → 直接退出，绝不点继续（点了就是死锁）
			if (!canGain && eggFld == null)
			{
				FinishText("[需要你决定]" + cls + " 两支都做不了: " + why + ",也没找到下蛋支的开关。"
					+ Environment.NewLine + "  面板仍打开,我没有点继续（点继续会 canActivate=False 死锁）"
					+ Environment.NewLine + "  请手工处理后用 ability_settle(action=field:<字段名>) 推进" + Environment.NewLine + Trace);
				return;
			}
			// 取食支可行：交给模型决定走哪支
			var ts2 = new List<string>();
			CollectToggles(d, ts2);
			FinishText("[需要你决定]" + cls + " 要选一支走。" + Environment.NewLine
				+ "  取食支: " + (canGain ? "可行（" + why + "）" : "不可行（" + why + "）") + Environment.NewLine
				+ "  下蛋支: " + (canEgg ? "可行" : "未知") + Environment.NewLine
				+ ToggleReport(d, ts2)
				+ "  用 ability_settle(action=settle, branch=<上面某个字段名>) 指定" + Environment.NewLine + Trace);
		}

		// 【R64②】决策自身的分支 Toggle：set_isOn 不触发游戏回调，必须校验后回退 OnPointerClick。
		private static string TogPendField = "";
		private static string TogPendFp = "";
		private static bool TogRetried;

		private static void PressToggleTracked(nint d, string field, string cls, long now)
		{
			TogPendField = field; TogPendFp = Fingerprint(d); TogRetried = false;
			string r = PressFieldOn(d, field);
			Trace.AppendLine("    → 按分支开关 " + field + " → " + r + ",下一次校验");
			NextStep = now + Math.Max(300, 1000);
		}

		// 每 tick 校验上一次 Toggle 是否真的改变了窗口状态
		private static bool CheckTogglePending(nint d, long now)
		{
			if (TogPendField.Length == 0) return false;
			string fpNow = Fingerprint(d);
			if (fpNow != TogPendFp)
			{
				Trace.AppendLine("    → 分支开关 " + TogPendField + " 生效");
				TogPendField = ""; TogRetried = false;
				NextStep = now + Math.Max(200, 1000);
				return true;
			}
			if (!TogRetried)
			{
				TogRetried = true;
				string f = TogPendField;
				string r2 = PressFieldOnClickOnly(d, f);
				Trace.AppendLine("    → " + f + " 没反应,回退 OnPointerClick: " + r2);
				NextStep = now + Math.Max(350, 1000);
				return true;
			}
			Trace.AppendLine("    ⚠ 分支开关 " + TogPendField + " set_isOn 和 OnPointerClick 都没反应");
			TogPendField = ""; TogRetried = false;
			return false;
		}

		// 只走 OnPointerClick（真实点击路径，会触发游戏回调）
		internal static string PressFieldOnClickOnly(nint d, string field)
		{
			if (!Ok(d)) return "无决策";
			int off;
			if (!FieldOffDeep(d, field, out off)) return "无字段 " + field;
			nint tg = P(d, off);
			if (!PlausibleObj(tg) || !NativeAlive(tg)) return field + " 字段空/已销毁";
			nint m = il2cpp_class_get_method_from_name(RP(tg), "OnPointerClick", 1);
			if (m == 0) return field + " 无 OnPointerClick";
			il2cpp_runtime_invoke(m, tg, new nint[1] { MakePointerEventData() }, out nint e);
			return field + " OnPointerClick exc=" + e.ToString("X");
		}

		// 复制能力：CopyBrownPowerFromOtherPlayerHabitat_Decision
		// 流程（按用户定的顺序）：
		// ① 选目标玩家 —— 可能是自己，那就没这一步，直接跳到 ②
		// ② 列出该玩家可复制的鸟 + 能力文本 → 模型用 birds=[id] 选一条
		// ③ 点那只鸟，触发被复制的能力（新窗口由其它适配器接手）
		// ④ 回到本窗 → 提交（B18：中途绝不点继续）
		// 有些决策窗口的候选不放在 List 字段里，而是由 Get*Available* / Get*ToChoose*
		// 这类无参方法临时生成（例：GetBirdsAvailableToCopy）。候选优先级：
		// ① 决策自身的 List 字段（cardsToChooseFrom / matchingBirds …）
		// ② 决策上的 Get 型无参方法
		// ③ 都拿不到，才判「候选为空」
		private static readonly List<nint> GetterObjs = new List<nint>();
		private static readonly List<int> GetterIds = new List<int>();
		private static readonly List<int> CopyIds = new List<int>();
		private static readonly List<nint> CopyObjs = new List<nint>();
		private static string GetterUsed = "";
		private static string GetterLog = "";   // 诊断: 试过哪些 Get* 方法、各自返回什么

		private static bool FillFromGetter(nint d)
		{
			GetterObjs.Clear(); GetterIds.Clear(); GetterUsed = ""; GetterLog = "";
			var diag0 = new StringBuilder();
			if (!Ok(d)) return false;
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint m = il2cpp_class_get_methods(k, ref iter);
					if (m == 0) break;
					if (il2cpp_method_get_param_count(m) != 0) continue;
					string nm = CStr(il2cpp_method_get_name(m)) ?? "";
					if (nm.Length < 5 || !nm.StartsWith("Get", StringComparison.Ordinal)) continue;
					string low = nm.ToLowerInvariant();
					bool hit = (low.Contains("available") && (low.Contains("bird") || low.Contains("card")))
						|| (low.Contains("tochoose") && (low.Contains("bird") || low.Contains("card")))
						|| low.Contains("forautoma");
					if (!hit) continue;
					diag0.Append(nm).Append("/0");
					nint rv = 0;
					try { rv = InvokeInstance0(m, d); } catch { continue; }
					if (!Ok(rv) || !PlausibleObj(rv)) { diag0.Append("→null "); continue; }
					string rcn = SafeClassName(RP(rv)) ?? "";
					bool isList = rcn.IndexOf("List", StringComparison.Ordinal) >= 0;
					bool isArr = rcn.IndexOf("[]", StringComparison.Ordinal) >= 0;
					if (!isList && !isArr) { diag0.Append("→非List(" + rcn + ") "); continue; }
					int n = I(rv, 12);
					if (n < 0 || n > 40) { diag0.Append("→count=" + n + " "); continue; }
					diag0.Append("→count=" + n + " ");
					nint items = isList ? P(rv, 8) : rv;
					if (!Ok(items)) continue;
					for (int i = 0; i < n; i++)
					{
						nint el = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
						if (el == 0) continue;
						if (el.ToInt64() < 100000)
						{
							int id0 = (int)el.ToInt64();
							if (id0 > 0 && !GetterIds.Contains(id0)) { GetterIds.Add(id0); GetterObjs.Add(0); }
							continue;
						}
						if (!PlausibleObj(el)) continue;
						int bid = BirdId(el);
						if (bid <= 0) bid = FI(el, "id");
						if (bid <= 0)
						{
							// 卡面对象通常叫 xxx_123(Clone)
							try
							{
								nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
								nint og = getGoOf(el);
								string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
								int us = onm.LastIndexOf('_');
								if (us > 0) int.TryParse(onm.Substring(us + 1).Replace("(Clone)", "").Trim(), out bid);
							}
							catch { }
						}
						if (bid <= 0) continue;
						if (!GetterIds.Contains(bid)) { GetterIds.Add(bid); GetterObjs.Add(el); }
					}
					if (GetterIds.Count > 0) { GetterUsed = nm; GetterLog = diag0.ToString(); return true; }
				}
				k = il2cpp_class_get_parent(k);
			}
			GetterLog = diag0.ToString();
			return false;
		}


		// 本窗的上下文：从哪个栖息地选。
		// habitatToChooseFrom 是 ActionType 枚举（实测 草原=4），不再瞎猜映射，直接读提示原文里的 habitat_* 标记。
		private static string CopyContext(nint d)
		{
			try
			{
				string p = Ability.SafePrompt() ?? "";
				if (p.IndexOf("habitat_grassland", StringComparison.OrdinalIgnoreCase) >= 0) return "（从草原选）";
				if (p.IndexOf("habitat_forest", StringComparison.OrdinalIgnoreCase) >= 0) return "（从森林选）";
				if (p.IndexOf("habitat_wetland", StringComparison.OrdinalIgnoreCase) >= 0) return "（从湿地选）";
				int off;
				if (FieldOffDeep(d, "habitatToChooseFrom", out off))
				{
					int hv = I(d, off);
					string hz = hv == 4 ? "草原" : (hv == 1 ? "森林" : (hv == 8 ? "湿地" : null));
					if (hz != null) return "（从" + hz + "选）";
					return "（habitatToChooseFrom=" + hv + "）";
			}
		}
		catch { }
		return "";
		}
				// 点中候选：先按 id 找 BirdCardView → OnCardSelected(view)；找不到再用 BirdData 走 ActivateBird；最后兜底。
		private static nint FindCardViewById(int id)
		{
			try
			{
				nint clsV = ClassAny("", "BirdCardView");
				if (clsV == 0) return 0;
				nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				string suffix = "_" + id + "(Clone)";
				foreach (nint v in FindAllOf(clsV))
				{
					if (!Ok(v) || !InHier(v)) continue;
					nint og = getGoOf(v);
					string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
					if (onm.EndsWith(suffix, StringComparison.Ordinal)) return v;
				}
			}
			catch { }
			return 0;
		}
		
		private static string PressCopyCandidate(nint d, int id)
		{
				var log = new StringBuilder();
				// ActivateBird/1 的形参就是 BirdData —— 和 otherPlayerBirdsAvailable 里的元素同型，直接用
				nint obj = CopyObjOf(id);
				if (Ok(obj) && PlausibleObj(obj))
				{
						nint m1 = il2cpp_class_get_method_from_name(RP(d), "ActivateBird", 1);
						if (m1 != 0)
						{
								il2cpp_runtime_invoke(m1, d, new nint[1] { obj }, out nint e1);
								log.Append("ActivateBird exc=" + e1.ToString("X"));
								if (e1 == 0) return log.ToString();
						}
				}
				// 退一步：找卡面走 OnCardSelected(ICardClick)
				nint view = FindCardViewById(id);
				if (Ok(view))
				{
						nint m = il2cpp_class_get_method_from_name(RP(d), "OnCardSelected", 1);
						if (m != 0)
						{
								il2cpp_runtime_invoke(m, d, new nint[1] { view }, out nint e0);
								log.Append(" | OnCardSelected exc=" + e0.ToString("X"));
								if (e0 == 0) return log.ToString();
						}
				}
				else log.Append(" | 没找到 BirdCardView " + id);
				string fb = Ability.SelectBirdViaDecision(id);
				return log.Append(" | 兜底 ").Append(fb).ToString();
		}
		// 窗口分类：出牌流程（PlayBird）与「打出时能力」（PlaceActionCubeUsedToPlayBird…ActivateIt）
		// 这两类要单独归类，方便以后把 settle 嵌进 play_bird 里跑。
		// 窗口类别（给只读信息用，也给 play_bird 嵌套时判断）
		internal static string WindowKind(string cls)
		{
			if (cls == null) return "";
			if (IsWhenPlayedWindow(cls)) return "打出时能力";
			if (IsPlayBirdWindow(cls)) return "出牌流程";
			if (cls.IndexOf("ChoosePlayer", StringComparison.Ordinal) >= 0) return "选玩家";
			if (cls.IndexOf("ChooseBonusCards", StringComparison.Ordinal) >= 0) return "选奖励卡";
			if (cls.IndexOf("DrawBonusMayDiscardBonusToCacheFood", StringComparison.Ordinal) >= 0) return "抽奖励卡";
			if (cls.IndexOf("DiscardBonusCardToCacheFood", StringComparison.Ordinal) >= 0) return "弃奖励卡换食物";
			// 所有复制类能力都走同一个处理器（棕/白/黄/奖励卡），不只 CopyBrownPower
				if (cls.IndexOf("Copy", StringComparison.Ordinal) >= 0
					&& (cls.IndexOf("Power", StringComparison.Ordinal) >= 0 || cls.IndexOf("BonusCard", StringComparison.Ordinal) >= 0)) return "复制能力";
			if (cls.IndexOf("MoveBird", StringComparison.Ordinal) >= 0) return "移鸟";
			return "";
		}
	
		private static bool IsPlayBirdWindow(string cls)
		{
			return cls.IndexOf("PlayBird_Decision", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("DiscardCardToPlayBird", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("DiscardEggToPlayBird", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("DiscardEggsFromHabitatToPlayBird", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("DiscardFoodToPlayBird", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("CannotPlayBirdWarnings", StringComparison.Ordinal) >= 0;
		}

		private static bool IsWhenPlayedWindow(string cls)
		{
			return cls.IndexOf("PlaceActionCubeUsedToPlayBird", StringComparison.Ordinal) >= 0
				|| cls.IndexOf("WhenPlayed", StringComparison.Ordinal) >= 0;
		}

		// 出牌流程窗：只报告状态，不代替 play_bird 做决定（避免又变成自动点继续）
		// 出牌流程里的「叠在另一只鸟上」：选择入口在**状态机**上，不在 Decision 上。
		// ShouldPlayOnBirdStateController 有 OnPlayOnBirdSelected/1 和 PlayOnBirdSelectionFilter/1。
		internal static nint CurrentPlayBirdStatePublic(nint d) { return CurrentPlayBirdState(d); }
		private static nint CurrentPlayBirdState(nint d)
		{
			int off;
			if (!FieldOffDeep(d, "_currentState", out off)) return 0;
			nint st = P(d, off);
			if (!Ok(st) || !PlausibleObj(st)) return 0;
			return st;
		}

		// 我方某行里的鸟对象（按 id 找 Bird 实例）
		private static nint MyBirdObj(int id)
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return 0;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint tr = FieldObj(me, tk);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
					if (BirdId(b) == id) return b;
			}
			return 0;
		}

		// 这一步「能被替换」的鸟：用状态机自己的 PlayOnBirdSelectionFilter 逐个筛，等于读高亮
		// PlayOnBirdSelectionFilter/1 的形参是 IBirdCardSelectorCandidate（不是 Rules.Bird），
		// 所以要拿 BirdCardView 卡面对象去问；拿鸟对象去问永远 false（这就是高亮列表为空的原因）。
		internal static List<int> PlayOnCandidates(nint d)
		{
			var ids = new List<int>();
			if (!Ok(d)) return ids;
			nint st = CurrentPlayBirdState(d);
			if (!Ok(st)) return ids;
			nint filter = il2cpp_class_get_method_from_name(RP(st), "PlayOnBirdSelectionFilter", 1);
			if (filter == 0) return ids;
			nint clsV = ClassAny("", "BirdCardView");
			if (clsV == 0) return ids;
			try
			{
				nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				foreach (nint v in FindAllOf(clsV))
				{
					if (!Ok(v) || !InHier(v)) continue;
					nint og = getGoOf(v);
					string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
					int us = onm.LastIndexOf("_");
					if (us <= 0) continue;
					int id = 0;
					if (!int.TryParse(onm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id) || id <= 0) continue;
					if (ids.Contains(id)) continue;
					nint rv = il2cpp_runtime_invoke(filter, st, new nint[1] { v }, out nint ex);
					if (ex != 0 || !Ok(rv)) continue;
					if (I(rv, 16) != 0) ids.Add(id);
				}
			}
			catch { }
			return ids;
		}

		// 通过状态机选鸟（出牌流程专用）
		internal static string SelectPlayOnBird(nint d, int id)
		{
			nint st = CurrentPlayBirdState(d);
			if (!Ok(st)) return "fail: 读不到 _currentState";
			nint m = il2cpp_class_get_method_from_name(RP(st), "OnPlayOnBirdSelected", 1);
			if (m == 0) return "fail: 状态机没有 OnPlayOnBirdSelected";
			nint b = FindCardViewById(id);
			if (!Ok(b)) b = MyBirdObj(id);   // 优先传卡面（IBirdCardSelectorCandidate）
			if (!Ok(b)) return "fail: 我方栖息地里没有 id=" + id;
			il2cpp_runtime_invoke(m, st, new nint[1] { b }, out nint e);
			return "OnPlayOnBirdSelected(" + BirdZh(id) + "_" + id + ") exc=" + e.ToString("X");
		}

		// 把「可被替换/可叠上去」的鸟列出来（等于读界面高亮）
		private static string PlayOnLine(nint d)
		{
			var ids = PlayOnCandidates(d);
			if (ids.Count == 0) return "  可叠的鸟: （这一步没有高亮候选,或不是叠鸟步骤）";
			var sb = new StringBuilder("  可叠的鸟（高亮）: ");
			for (int i = 0; i < ids.Count; i++)
			{
				string where = "";
				int tr = MyHabitatRowOf(ids[i]);
				string[] hz = { "森林", "草原", "湿地" };
				if (tr >= 0) where = hz[tr] + " "; 
				sb.Append((i > 0 ? " / " : "")).Append(where).Append(BirdZh(ids[i])).Append("_").Append(ids[i]);
			}
			return sb.ToString();
		}

		// 抽奖励卡窗口：DrawBonusMayDiscardBonusToCacheFoodFromSupplyOnBird_Decision
		// 两个分支：收下这张奖励卡 / 弃掉它换 N 个食物存到鸟上（DiscardBonusToCacheFood/0）
		// 决定窗：DiscardBonusCardToCacheFoodFromSupplyOnBird_Decision
		// 保留 → NEXT（实测：窗关掉，奖励卡进手）
		// 弃掉换食物 → OnBonusChosenFromHandToDiscard(BonusCardView) → CacheFood()
		// 选奖励卡窗：GenericChooseBonusCards_Decision
		// 候选在 _cardsToChooseFrom(List<Int32>)；点卡面触发 _onCardsSelected(List<BonusCardView>)
		// 选玩家窗：列出「除自己外」的玩家（id/颜色/分数/鸟/蛋），模型用 player=<id> 选
		// 选玩家窗实测：GenericChooseOtherPlayer_Decision
		// playerButtons(List<PlayerButton>)  selectedPlayerID(String) = "2"（游戏已预选）
		// onPlayerSelected(Action<String>)，点 PlayerButton 才会触发
		private static void HandleChoosePlayer(nint d, string cls, long now)
		{
			int off;
			var ids = new List<string>();
			var views = new List<nint>();
			var rows = new List<string>();
			nint lst = 0;
			if (FieldOffDeep(d, "playerButtons", out off)) lst = P(d, off);
			if (!Ok(lst) && FieldOffDeep(d, "PlayerButtons", out off)) lst = P(d, off);
			if (Ok(lst))
			{
				int n = I(lst, 12);
				nint items = P(lst, 8);
				for (int i = 0; Ok(items) && i < n && i < 8; i++)
				{
					nint pb = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
					if (!PlausibleObj(pb)) continue;
					string pid = "";
					int po;
					if (FieldOffDeep(pb, "<PlayerId>k__BackingField", out po)) pid = Str(P(pb, po)) ?? "";
					if (pid.Length == 0 && FieldOffDeep(pb, "PlayerId", out po)) pid = Str(P(pb, po)) ?? "";
					if (pid.Length == 0) continue;
					int col = FieldOffDeep(pb, "Color", out po) ? I(pb, po) : -1;
					if (col == MyColor) continue;
					if (ids.Contains(pid)) continue;
					ids.Add(pid); views.Add(pb);
					rows.Add("    " + pid + (col >= 0 ? "（c" + col + "）" : ""));
				}
			}
			string sel = "";
			if (FieldOffDeep(d, "selectedPlayerID", out off)) sel = Str(P(d, off)) ?? "";
			if (sel.Length == 0 && FieldOffDeep(d, "_selectedPlayerId", out off)) sel = Str(P(d, off)) ?? "";
			string want = (WantPlayer ?? "").Trim();
			if (want.Length == 0)
			{
				// 游戏已预选（多数情况只有一个对手）：直接提交，不打断模型
				if (sel.Length > 0)
				{
					WaitNextCls = cls;
					SayPower("另一张奖励卡给了 " + sel);
					Trace.AppendLine("    → 玩家已预选 " + sel + ",排队 NEXT");
					NextStep = now + Math.Max(250, 1000); return;
				}
				if (rows.Count == 0)
				{
					FinishText("[需要你决定]" + cls + " 要选一位玩家,但窗口上没有可选的按钮" + Environment.NewLine + Trace);
					return;
				}
				FinishText("[需要你决定]" + cls + " 要把另一份给谁？"
					+ Environment.NewLine + string.Join(Environment.NewLine, rows.ToArray())
					+ Environment.NewLine + "  用 ability_settle(action=settle, player=<上面的 id>) 指定"
					+ Environment.NewLine + Trace);
				return;
			}
			int at = ids.IndexOf(want);
			if (at < 0)
			{
				FinishText("选玩家: player=" + want + " 不在候选（候选: " + string.Join(",", ids.ToArray()) + "）" + Environment.NewLine + Trace);
				return;
			}
			nint view = views[at];
			nint m = il2cpp_class_get_method_from_name(RP(view), "OnPointerClick", 1);
			if (m != 0)
			{
				il2cpp_runtime_invoke(m, view, new nint[1] { MakePointerEventData() }, out nint e1);
				Trace.AppendLine("    → 点玩家按钮 " + want + " → OnPointerClick exc=" + e1.ToString("X"));
			}
			WaitNextCls = cls;
			SayPower("另一张奖励卡给了 " + want);
			NextStep = now + Math.Max(400, 1000);
		}

		// 手牌弃牌窗口（弗吉尼亚秧鸡等：弃 k 张 → 抓 k+1 张）
		// 抽牌面板：额度 = _amountToChoose，已抽 = 托盘 + 牌堆
		// 掠食（牌库顶按翼展判定）：抽一张 → 等 1s → 继续
		private static string PredFp = "";
		private static int PredStep;

		private static void HandlePredatorTuck(nint d, string cls, long now)
		{
			string fp = Fingerprint(d);
			if (fp != PredFp) { PredFp = fp; PredStep = 0; }
			if (PredStep == 0)
			{
				PredStep = 1;
				nint m = il2cpp_class_get_method_from_name(RP(d), "OnDeckSelected", 0);
				string r;
				if (m == 0) r = "没有 OnDeckSelected/0";
				else { il2cpp_runtime_invoke(m, d, null, out nint e); r = "OnDeckSelected exc=" + e.ToString("X"); }
				Trace.AppendLine("    → 掠食抽牌堆顶 → " + r + ",1s 后点继续");
				NextStep = now + 1200;
				return;
			}
			WaitNextCls = cls;
			// 【结果行】抓到的是哪张（若窗口里带 id 就读出来）+ 是否塞入（由游戏按翼展判定，看提示文字）
			int gotId = 0;
			int gOff;
			foreach (string fn in new string[] { "_card", "_drawnCard", "_bird", "_tuckedCard", "_cardToTuck" })
			{
				if (!FieldOffDeep(d, fn, out gOff)) continue;
				nint ob = P(d, gOff);
				if (!Ok(ob)) continue;
				int cid2 = 0;
				try { cid2 = BirdId(ob); } catch { }
				if (cid2 <= 0) { try { cid2 = I(d, gOff); } catch { } }
				if (cid2 > 0) { gotId = cid2; break; }
			}
			string gotName = gotId > 0 ? (BirdZh(gotId) + "_" + gotId) : "1 张牌";
			bool predFail = false;
			try
			{
				if (FindPromptText("不能") != null || FindPromptText("无法") != null || FindPromptText("不足") != null) predFail = true;
			}
			catch { }
			Res(BirdTag() + (predFail ? " | 没抓到鸟,掠食失败" : " | 抓到 " + gotName + ",已塞牌,掠食成功"));
			Trace.AppendLine("    → 掠食判定结束,排队 NEXT");
			NextStep = now + 1000;
		}

		private static string DrawFp = "";
		private static string DrawDumpFp = "";   // 抽牌窗字段转储去重
		private static int DrawTries;           // 当前抽牌窗已尝试次数
		private static int DrawHandBefore = -1; // 抽牌前手牌数

		private static void HandleDrawBirds(nint d, string cls, long now)
		{
			int off, need = 0, done = 0;
			if (FieldOffDeep(d, "_amountToChoose", out off)) need = I(d, off);
			int n1 = 0, n2 = 0;
			if (FieldOffDeep(d, "_cardsTakenFromTray", out off)) { nint l1 = P(d, off); if (Ok(l1)) n1 = I(l1, 12); }
			if (FieldOffDeep(d, "_cardsDrawnFromDeck", out off)) { nint l2 = P(d, off); if (Ok(l2)) n2 = I(l2, 12); }
			done = n1 + n2;
			string fp = Fingerprint(d);
			if (fp != DrawFp) { DrawFp = fp; };

			// 【R162/R164】DrawBirdsFromDeck*（能力：从牌库顶抓 1 张）：必须先抽再继续。
			// 不再猜字段，改成三段自证，走不通就【停】而不是继续点继续：
			// ① 调 OnDeckSelected（0 参，sig: 已确认）
			// ② 校验手牌 / _cardsDrawnFromDeck 有没有涨；没涨再点一次
			// ③ 还是没涨 → 停 + 打印该窗全部字段（下次就能对症下药）
			// DrawBirdsDiscardAtEndOfTurnIfYouDo：两段（先抽 amountToChoose，再弃 amountDiscard 张手牌）
			if (cls.IndexOf("DiscardAtEndOfTurn", StringComparison.Ordinal) >= 0)
			{
				HandleDrawThenDiscard(d, cls, now);
				return;
			}
			if (cls.IndexOf("DrawBirdsFromDeck", StringComparison.Ordinal) >= 0)
			{
				string dkey = cls + "#" + Handled;
				if (dkey != DrawDumpFp)
				{
					DrawDumpFp = dkey; DrawTries = 0; DrawHandBefore = -1;
					var dsb = new StringBuilder();
					AppendFieldsAll(dsb, d, 30);
					Trace.AppendLine("    [抽牌窗字段] " + cls + dsb.ToString().Replace(Environment.NewLine, " ").Replace("   ", " "));
				}
				int deckDone = 0;
				bool hasCnt = FieldOffDeep(d, "_cardsDrawnFromDeck", out int ddOff);
				if (hasCnt) { nint ddL = P(d, ddOff); if (Ok(ddL)) deckDone = I(ddL, 12); }
				int handNow = Eggs.MyHandIds().Count;
				if (DrawHandBefore < 0) DrawHandBefore = handNow;
					int takenCnt = FI(d, "cardsTakenCount");
					int takenLen = 0;
					{ int to2; if (FieldOffDeep(d, "cardsTakenFromDeck", out to2)) { nint tl = P(d, to2); if (Ok(tl)) takenLen = I(tl, 12); } }
					bool got = deckDone > 0 || handNow > DrawHandBefore || takenCnt > 0 || takenLen > 0;

				if (got)
				{
					WaitNextCls = cls;
					Trace.AppendLine("    → 已抽到（手牌 " + DrawHandBefore + "→" + handNow + ",计数 " + (hasCnt ? deckDone.ToString() : "无") + "）,排队 NEXT");
					DrawTries = 0; DrawHandBefore = handNow;
					NextStep = now + 1000;
					return;
				}
				if (DrawTries >= 2)
				{
					// 两次都没抽到：别再点继续（会无限循环跳过窗），直接把真相交出去
					FinishText("抽牌没抽到,已停下（原来会无限点继续）: " + cls
						+ Environment.NewLine + "  手牌 " + DrawHandBefore + " → " + handNow
						+ "；_cardsDrawnFromDeck=" + (hasCnt ? deckDone.ToString() : "无此字段")
						+ Environment.NewLine + "  牌堆 GO: " + UiFindGo("Deck") + Environment.NewLine + Trace);
					return;
				}
				DrawTries++;
				nint mD = il2cpp_class_get_method_from_name(RP(d), "OnDeckSelected", 0);
				string rr;
				if (mD == 0) rr = "无 OnDeckSelected/0";
				else { il2cpp_runtime_invoke(mD, d, null, out nint eD); rr = "OnDeckSelected exc=" + eD.ToString("X"); }
				Trace.AppendLine("    → 牌库顶抓 1 张（第" + DrawTries + "次）→ " + rr + "；手牌 " + handNow);
					NextStep = now + 1800;
				return;
			}
			if (need > 0 && done >= need)
			{
				WaitNextCls = cls;
				Trace.AppendLine("    → 抽牌额度已满（" + done + "/" + need + "）,排队 NEXT");
				NextStep = now + 1000;
				return;
			}
			if (WantPicks.Length == 0)
			{
				FinishText("[需要你决定]" + cls + "（抽牌面板）额度 " + done + "/" + need
					+ Environment.NewLine + "  picks=[0,0] 从牌堆摸 2 张；picks=[卡id,...] 从托盘拿"
					+ Environment.NewLine + "  例: 摸 2 张 → picks=[0,0]" + Environment.NewLine + Trace);
				return;
			}
			int remain = (need > 0 ? need : WantPicks.Length) - done;
			if (remain <= 0) { WaitNextCls = cls; NextStep = now + 1000; return; }
			int idx = done;
			if (idx >= WantPicks.Length) idx = WantPicks.Length - 1;
			int wantId = WantPicks.Length > idx ? WantPicks[idx] : 0;
			string r;
			if (wantId <= 0)
			{
				// picks 里 <=0 表示从牌堆摸（rd）
				nint mDeck = il2cpp_class_get_method_from_name(RP(d), "OnDeckSelected", 0);
				if (mDeck == 0) { FinishText("抽牌面板没有 OnDeckSelected/0"); return; }
				il2cpp_runtime_invoke(mDeck, d, null, out nint eDeck);
				r = "OnDeckSelected exc=" + eDeck.ToString("X");
			}
			else r = Play.ClickBirdCardUi(wantId);
			Trace.AppendLine("    → 抽牌 " + (done + 1) + "/" + need + " 「" + (wantId <= 0 ? "rd" : wantId.ToString()) + "」→ " + r);
			NextStep = now + 1000;
		}

		private static string CbFp = "";
		private static int CbIdx;
		private static int CbStage;   // 0=第一次点击 1=手牌模式的第二次点击

		private static void HandleChooseBirdsDiscard(nint d, string cls, long now)
		{
			int off;
			var ids = new List<int>();
			if (FieldOffDeep(d, "_cardsToChooseFrom", out off))
			{
				nint lst = P(d, off);
				if (Ok(lst))
				{
					int n = I(lst, 12);
					nint items = P(lst, 8);
					for (int i = 0; Ok(items) && i < n && i < 12; i++)
					{
						int id = Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
						if (id > 0 && !ids.Contains(id)) ids.Add(id);
					}
				}
			}
			string fp = Fingerprint(d);
			if (fp != CbFp) { CbFp = fp; CbIdx = 0; CbStage = 0; }

			if (WantPicks.Length == 0)
			{
				var sb = new StringBuilder();
				foreach (int id in ids)
				{
					var rec = GetCard(id);
					sb.AppendLine("    [" + BirdZh(id) + "_" + id + " | 栖息地:" + rec.Habitats + " | 巢:" + rec.Nest + " | " + rec.Points + "分]");
				}
				FinishText("[需要你决定]" + cls + "｜从手牌弃任意数量,弃 k 张后抓 k+1 张。"
					+ Environment.NewLine + "  可选（手牌）: " + Environment.NewLine + sb
					+ Environment.NewLine + "  picks=[卡id,...] 指定要弃的卡；picks=[] 表示不弃（只抓 1 张）。"
					+ Environment.NewLine + Trace);
				return;
			}
			if (CbIdx < WantPicks.Length)
			{
				int id = WantPicks[CbIdx];
				// 手牌区：点两次（选中→移入中间弃牌区）；中间候选区：点一次即选中
				bool inHand = Play.CardIsInHand(id);
				string r = Play.ClickBirdCardUi(id);
				Trace.AppendLine("    → 弃牌选 " + id + (inHand ? "（手牌,第" + (CbStage + 1) + "次）" : "（中间区,一次）") + " → " + r);
				if (inHand && CbStage == 0) { CbStage = 1; NextStep = now + 1000; return; }
				CbStage = 0; CbIdx++;
				NextStep = now + 1000;
				return;
			}
			// 选完 → 提交（抓 k+1）
			WaitNextCls = cls;
			SayPower("弃 " + WantPicks.Length + " 张手牌,抓 " + (WantPicks.Length + 1) + " 张");
			Trace.AppendLine("    → 弃牌选完（" + WantPicks.Length + " 张）,排队 NEXT");
			NextStep = now + 1000;
		}

		// 抽奖励卡窗（DrawBonusCards_Decision）的两步状态：0=还没点卡，1=已点卡、下一步点继续
		private static int DbStage;
		private static int DbPick;                                   // 本次选中的奖励卡（结果播报用）
		private static readonly List<int> DbCands = new List<int>();  // 本次候选（结果播报用）

		// 【流程】读候选 → 输出给模型 → 模型给 picks=[奖励卡id] → 点一次卡 → 1 秒后点一次继续。
		// 不循环点卡：实测这个窗只选一张，点第二下会把已选中取消。
		// 实测字段（fields:DrawBonusCards_Decision）：_amountToChoose=1、_bonusesAmount=2、
		//   _bonusCardsDrawn(List<int>) = 本次抽到的 2 张、alreadyDrewBonusCards=[]、_bonusCardTaken=null。
		private static void HandleDrawBonusCards(nint d, string cls, long now)
		{
			if (DbStage == 1)
			{
				DbStage = 0;
				// 能力处理完直接把结果贴出来：保留了哪张、另一张去哪了
				string dbRes = "";
				if (DbPick > 0)
				{
					var dbOthers = new List<string>();
					foreach (int c in DbCands) if (c != DbPick) dbOthers.Add(BonusZh(c) + "_" + c);
					Res(BirdTag() + " | " + BonusResText(DbPick));
				dbRes = "抽奖励卡: 保留 " + BonusZh(DbPick)
						+ (dbOthers.Count > 0 ? ",弃除 " + string.Join(" / ", dbOthers.ToArray()) : "");
					DbPick = 0; DbCands.Clear();
				}
				string nr = UiClickGo("NEXT");
				SayPower(dbRes.Length > 0 ? dbRes + ",点继续" : "确定奖励卡后点继续");
				Trace.AppendLine("    → 抽奖励卡窗: 点继续 NEXT → " + (nr ?? "").Replace(Environment.NewLine, " "));
				NextStep = now + Math.Max(600, 1000);
				return;
			}
			var cand = new List<int>();
			var lines = new List<string>();
			int off;
			// 决策字段优先（实测 _bonusCardsDrawn 就是候选）；读不到才退回扫卡面
			foreach (string fn in new string[] { "_bonusCardsDrawn", "_cardsToChooseFrom", "_bonuses", "_bonusCards", "bonusCardDraw", "_cardsDrawn" })
			{
				if (!FieldOffDeep(d, fn, out off)) continue;
				nint lst = P(d, off);
				int cnt = ListLen(lst);
				for (int i2 = 0; i2 < cnt; i2++)
				{
					int bid = (int)ListItem(lst, i2);
					if (bid <= 0 || cand.Contains(bid)) continue;
					cand.Add(bid);
					lines.Add(StdBonusLine1(bid, cand.Count));
					lines.Add(StdBonusLine2(bid));
				}
				if (cand.Count > 0) break;
			}
			if (cand.Count == 0)
			{
				// 兜底：扫场景卡面。必须排除「已经在手上的奖励卡」，否则会把手牌也当成候选。
				var handB = new List<int>(Ints(FP(MyPlayerObj(), "BonusCards")));
				var scanLines = new List<string>();
				var scanSeen = new List<int>(handB);
				ScanBonusViews(scanLines, scanSeen);
				foreach (int bid in scanSeen)
				{
					if (handB.Contains(bid)) continue;
					cand.Add(bid);
					lines.Add(StdBonusLine1(bid, cand.Count));
					lines.Add(StdBonusLine2(bid));
				}
			}
			if (cand.Count == 0)
			{
				FinishText("[需要你决定]" + cls + ": 读不到候选奖励卡（_bonusCardsDrawn 为空,场景里也没有 BonusCardView 卡面）"
					+ Environment.NewLine + Trace);
				return;
			}
			if (WantPicks.Length == 0)
			{
				FinishText("[需要你决定]" + cls + " 抽到 " + cand.Count + " 张奖励卡,要哪一张？"
					+ Environment.NewLine + string.Join(Environment.NewLine, lines.ToArray())
					+ Environment.NewLine + "  用 ability_settle(action=settle, picks=[奖励卡id]) 指定（只点一次卡,然后点一次继续）"
					+ Environment.NewLine + Trace);
				return;
			}
			int pick = WantPicks[0];
			if (!cand.Contains(pick))
			{
				FinishText("抽奖励卡: picks 里的 " + pick + " 不在候选（候选: "
					+ string.Join(",", cand.ConvertAll(x => x.ToString()).ToArray()) + "）" + Environment.NewLine + Trace);
				return;
			}
			string r = ClickBonusById(pick.ToString());
			DbStage = 1; DbPick = pick; DbCands.Clear(); DbCands.AddRange(cand);
			SayPower(BonusResText(pick));
			Trace.AppendLine("    → 点奖励卡 id=" + pick + " " + BonusZh(pick) + " → " + (r ?? "").Replace(Environment.NewLine, " ")
				+ "（只点这一次,下一步点继续）");
			NextStep = now + Math.Max(800, 1000);
		}

		// 能力「在你的 X 里再打出一张鸟卡」：决策是 PlaySecondBirdInHabitat_Decision（实测字段：
		// habitat/bird/usedPlayBirdDecision/selectedBirdCard/payForBirdInProgress，点手牌后会开出内层 PlayBird_Decision）。
		// 流程 = 完整出牌流程再跑一遍，所以不在这里代按，直接交回模型用 play_bird(card=…, habitat=…)。
		private static void HandleSecondBirdInHabitat(nint d, string cls, long now)
		{
			try { int tb = CurrentBirdId(); if (tb > 0) ExtraMoveTrigger = tb; } catch { }
			string hab = LastPlayHab ?? "";
			var sb = new StringBuilder();
			int n = 0;
			foreach (int hid in Eggs.MyHandIds())
			{
				var rec = GetCard(hid);
				if (hab.Length > 0 && rec.Habitats.IndexOf(hab, StringComparison.Ordinal) < 0) continue;
				n++;
				sb.AppendLine("    id=" + hid + " " + BirdZh(hid) + " | 费用:" + CostZh(rec.Food)
					+ " | 巢:" + (rec.Nest == "任意" ? "星形" : rec.Nest) + " 蛋容" + rec.Eggs
					+ " | " + rec.Points + "分");
			}
			FinishText("[需要你决定]" + cls + ": " + (hab.Length > 0 ? "在[" + hab + "]再打出一张鸟卡（照常支付费用）" : "再打出一张鸟卡（照常支付费用）")
				+ (n > 0 ? Environment.NewLine + "  可打出的手牌:" + Environment.NewLine + sb.ToString().TrimEnd() : Environment.NewLine + "  手牌里没有能进这一行的鸟")
				+ Environment.NewLine + "  用 play_bird(card=<id>, habitat=\"" + (hab.Length > 0 ? hab : "森林") + "\") 执行"
				+ Environment.NewLine + Trace);
		}

		// ===== 弃手牌族（DiscardBirds*）=====
		// 实测：DiscardBirds_Decision 额度 _amountToChoose=1、q=1:0；
		// 手牌**点一次即选中**（进弃牌虚线格），再点一次会把牌点回手里 → 绝不能在代码里连点两次。
		private static int DiscardPendId, DiscardClicks;
		private static void HandleDiscardHand(nint d, string cls, long now)
		{
			var q = Quota.Read(d);
			int need = q.Has && q.Need > 0 ? q.Need : 1;
			int done = q.Has ? Math.Max(0, q.Done) : 0;
			if (done >= need)
			{
				DiscardPendId = 0; DiscardClicks = 0;
				WaitNextCls = cls;
				Trace.AppendLine("    → 弃牌额度已满（" + done + "/" + need + "）,排队 NEXT");
				NextStep = now + 1000;
				return;
			}
			// 上次点过：先看有没有登记（q.Done 涨了或手牌少了）
				if (DiscardPendId > 0)
				{
					// 【实测】手牌弃牌固定两次：第 1 次选中（进中间弃牌区）、第 2 次确认、然后点继续。
					// 第 3 次点击会把牌点回手里（用户实测），所以这里严格两次 + 一次继续。
					if (DiscardClicks < 2)
					{
						DiscardClicks++;
						string r2 = Eggs.ClickHandCard(DiscardPendId);
						Trace.AppendLine("    → 弃牌 第 " + DiscardClicks + "/2 次点击 " + DiscardPendId + " " + BirdZh(DiscardPendId) + " → " + r2);
						NextStep = now + 800;
						return;
					}
					// 两次点完 → 排队继续（弃牌额度要等继续才入账，不在这里判断）
					Res(BirdTag() + " | 弃掉 " + BirdZh(DiscardPendId) + "_" + DiscardPendId);
					Trace.AppendLine("    → 弃牌两次点击完成,排队 NEXT");
					DiscardPendId = 0; DiscardClicks = 0;
					WaitNextCls = cls;
					NextStep = now + 500;
					return;
				}
			if (WantPicks.Length == 0)
			{
				var sb = new StringBuilder();
				foreach (int hid in Eggs.MyHandIds())
				{
					var rec = GetCard(hid);
					sb.AppendLine("    id=" + hid + " " + BirdZh(hid) + " | 费用:" + CostZh(rec.Food) + " | 巢:" + (rec.Nest == "任意" ? "星形" : rec.Nest) + " 蛋容" + rec.Eggs + " | " + rec.Points + "分");
				}
				FinishText("[需要你决定]" + cls + " 要从手牌弃 " + (need - done) + " 张（额度 " + done + "/" + need + "）" + Environment.NewLine + sb.ToString().TrimEnd() + Environment.NewLine + "  用 ability_settle(action=settle, picks=[卡id]) 指定" + Environment.NewLine + Trace);
				return;
			}
			int pick = WantPicks[Math.Min(done, WantPicks.Length - 1)];
			if (!Eggs.MyHandIds().Contains(pick))
			{
				FinishText("弃牌: picks 里的 " + pick + " 不在手牌（手牌: " + string.Join(",", Eggs.MyHandIds().ConvertAll(x => x.ToString()).ToArray()) + "）" + Environment.NewLine + Trace);
				return;
			}
			string r1 = Eggs.ClickHandCard(pick);
			Trace.AppendLine("    → 弃牌 点一次 " + pick + " " + BirdZh(pick) + " → " + r1 + "（只点一次,再点会取消）");
			NextStep = now + 1000;
		}
		
		private static void HandleBonusChoose(nint d, string cls, long now)
		{
			int off;
			int need = FieldOffDeep(d, "_amountToChoose", out off) ? I(d, off) : 1;
			var ids = new List<int>();
			if (FieldOffDeep(d, "_cardsToChooseFrom", out off))
			{
				nint lst = P(d, off);
				if (Ok(lst))
				{
					int n = I(lst, 12);
					nint items = P(lst, 8);
					for (int i = 0; Ok(items) && i < n && i < 12; i++)
					{
						int id = Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
						if (id > 0 && !ids.Contains(id)) ids.Add(id);
					}
				}
			}
			int chosenN = 0;
			if (FieldOffDeep(d, "_chosenCards", out off))
			{
				nint cl = P(d, off);
				if (Ok(cl)) chosenN = I(cl, 12);
			}
			if (chosenN >= need)
			{
				WaitNextCls = cls;
				SayPower("获得了" + chosenN + "张奖励卡");
				Trace.AppendLine("    → 已选 " + chosenN + "/" + need + " 张奖励卡,排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}
			if (ids.Count == 0)
			{
				FinishText("[需要你决定]" + cls + " 读不到候选奖励卡（_cardsToChooseFrom 为空）"
					+ Environment.NewLine + Trace);
				return;
			}
			if (WantPicks.Length == 0)
			{
				var sb = new StringBuilder();
				foreach (int id in ids)
				{
					sb.AppendLine("    id=" + id + " " + (BonusZh(id) ?? ""));
					// 按开局选牌的格式输出奖励卡详情（卡面文本 TextsOfGo）
					try
					{
						nint bv = FindBonusCardViewById(id);
						if (Ok(bv))
						{
							string info = TextsOfGo(getGoOf(bv));
							if (!string.IsNullOrEmpty(info))
							{
								info = info.Replace("\n", " ").Trim();
								if (info.Length > 160) info = info.Substring(0, 160);
								sb.AppendLine("        信息:" + info);
							}
						}
					}
					catch { }
				}
				FinishText("[需要你决定]" + cls + " 抽到 " + ids.Count + " 张奖励卡,要保留哪一张？"
					+ Environment.NewLine + sb
					+ Environment.NewLine + "  用 ability_settle(action=settle, picks=[奖励卡id]) 指定（另一张按能力送人）"
					+ Environment.NewLine + Trace);
				return;
			}
			int pick = WantPicks[0];
			if (ids.IndexOf(pick) < 0)
			{
				FinishText("选奖励卡: picks 里的 " + pick + " 不在候选（候选: "
					+ string.Join(",", ids.ConvertAll(x => x.ToString()).ToArray()) + "）" + Environment.NewLine + Trace);
				return;
			}
			nint view = FindBonusCardViewById(pick);
			if (!Ok(view))
			{
				FinishText("选奖励卡: 找不到 id=" + pick + " 的 BonusCardView（卡面名可能不含 _id）"
					+ Environment.NewLine + "  候选: " + string.Join(",", ids.ConvertAll(x => x.ToString()).ToArray())
					+ Environment.NewLine + Trace);
				return;
			}
			nint m = il2cpp_class_get_method_from_name(RP(view), "OnPointerClick", 1);
			if (m == 0) { FinishText("选奖励卡: 卡面没有 OnPointerClick" + Environment.NewLine + Trace); return; }
			il2cpp_runtime_invoke(m, view, new nint[1] { MakePointerEventData() }, out nint e);
			SayPower(BonusResText(pick));
			Trace.AppendLine("    → 点奖励卡 " + pick + " " + (BonusZh(pick) ?? "") + " → OnPointerClick exc=" + e.ToString("X") + ",待校验");
			NextStep = now + Math.Max(600, 1000);
		}

		private static void HandleBonusDiscard(nint d, string cls, long now)
		{
			int off;
			int amount = FieldOffDeep(d, "_cacheAmount", out off) ? I(d, off) : -1;
			int want = FieldOffDeep(d, "amountToDiscard", out off) ? I(d, off) : 1;
			int id = 0;   // 没有“上一次奖励卡”状态：下面直接取手牌最后一张
			if (id <= 0)
			{
				nint me = MyPlayerObj();
				if (Ok(me))
				{
					int[] bons = Ints(FP(me, "BonusCards"));
					if (bons.Length > 0) id = bons[bons.Length - 1];
				}
			}
			string card = id > 0 ? ("id=" + id + " " + (BonusZh(id) ?? "")) : "（读不到卡 id）";
			string w = (WantBonus ?? "").Trim().ToLowerInvariant();

			if (w.Length == 0)
			{
				FinishText("[需要你决定]抽到了奖励卡 " + card
					+ Environment.NewLine + "  A) 保留这张奖励卡 → ability_settle(action=settle, bonus=\"keep\")"
					+ Environment.NewLine + "  B) 弃掉它,换 " + amount + " 个食物存到 这只鸟 上（不用选鸟）→ ability_settle(action=settle, bonus=\"discard\")"
					+ Environment.NewLine + Trace);
				return;
			}

			if (w == "discard")
			{
				// 第一步：把这张奖励卡标记为要弃
				if (BonusStep == 0)
				{
					nint view = FindBonusCardViewById(id);
					if (!Ok(view))
					{
						FinishText("弃奖励卡: 找不到 id=" + id + " 的 BonusCardView"
							+ Environment.NewLine + "  手牌奖励卡: " + string.Join(",", Array.ConvertAll(Ints(FP(MyPlayerObj(), "BonusCards")), x => x.ToString()))
							+ Environment.NewLine + Trace);
						return;
					}
					nint m = il2cpp_class_get_method_from_name(RP(d), "OnBonusChosenFromHandToDiscard", 1);
					if (m == 0) { FinishText("弃奖励卡: 窗口没有 OnBonusChosenFromHandToDiscard" + Environment.NewLine + Trace); return; }
					il2cpp_runtime_invoke(m, d, new nint[1] { view }, out nint e);
					BonusStep = 1;
					Trace.AppendLine("    → 选中要弃的奖励卡 " + card + " → OnBonusChosenFromHandToDiscard exc=" + e.ToString("X"));
					NextStep = now + Math.Max(600, 1000); return;
				}
				// 第二步：换食物（缓存到本鸟）
				if (BonusStep == 1)
				{
					string r = PressMethodOn(d, "CacheFood");
					BonusStep = 2;
					SayPower("弃掉奖励卡,换了" + amount + "份食物");
					Trace.AppendLine("    → CacheFood → " + r);
					NextStep = now + Math.Max(700, 1000); return;
				}
				WaitNextCls = cls;
				Trace.AppendLine("    → 弃卡换食物已完成,排队 NEXT");
				NextStep = now + Math.Max(300, 1000); return;
			}

			// keep
			BonusStep = 0;
			WaitNextCls = cls;
			SayPower("保留抽到的奖励卡 " + card);
			Trace.AppendLine("    → 保留奖励卡（" + card + "）,排队 NEXT");
			NextStep = now + Math.Max(300, 1000);
		}

		// 按 id 找奖励卡卡面
		private static nint FindBonusCardViewById(int id)
		{
			try
			{
				nint clsB = ClassAny("", "BonusCardView");
				if (clsB == 0) return 0;
				nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				foreach (nint v in FindAllOf(clsB))
				{
					if (!Ok(v) || !InHier(v)) continue;
					nint og = getGoOf(v);
					string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
					if (Ability.NameMatchesId(onm, id)) return v;
				}
			}
			catch { }
			return 0;
		}

		private static void HandleBonusDraw(nint d, string cls, long now)
		{
			int off;
			int amount = FieldOffDeep(d, "_cacheAmount", out off) ? I(d, off) : -1;
			int ft = FieldOffDeep(d, "_foodToCache", out off) ? I(d, off) : -1;
			var ids = new List<int>();
			if (FieldOffDeep(d, "bonusCardDraw", out off))
			{
				nint lst = P(d, off);
				if (Ok(lst))
				{
					int n = I(lst, 12);
					nint items = P(lst, 8);
					for (int i = 0; Ok(items) && i < n && i < 12; i++)
					{
						int id = Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
						if (id > 0) ids.Add(id);
					}
				}
			}
			string cards = ids.Count == 0 ? "（没读到卡 id）" : string.Join(" / ", ids.ConvertAll(x => "id=" + x).ToArray());
			string want = (WantBonus ?? "").Trim().ToLowerInvariant();
			if (want.Length == 0)
			{
				FinishText("[需要你决定]" + cls + " 抽到了奖励卡: " + cards
					+ Environment.NewLine + "  A) 收下这张奖励卡 → ability_settle(action=settle, bonus=\"keep\")"
					+ Environment.NewLine + "  B) 弃掉它,换 " + amount + " 个" + (ft > 0 ? FoodTypeZh(ft) : "食物") + " 存到一只鸟上 → ability_settle(action=settle, bonus=\"discard\")"
					+ Environment.NewLine + "  （discard 之后还会让你选存到哪只鸟）"
					+ Environment.NewLine + Trace);
				return;
			}
			if (want == "discard")
			{
				string r = PressMethodOn(d, "DiscardBonusToCacheFood");
				SayPower("弃掉抽到的奖励卡,换了" + amount + "份食物");
				Trace.AppendLine("    → 弃奖励卡换食物 → " + r);
				NextStep = now + Math.Max(700, 1000); return;
			}
			// keep：直接提交，奖励卡收下
			WaitNextCls = cls;
			SayPower("收下抽到的奖励卡");
			Trace.AppendLine("    → 收下奖励卡（" + cards + "）,排队 NEXT");
			NextStep = now + Math.Max(300, 1000);
		}

private static void HandlePlayFlow(nint d, string cls, long now)
		{
			string kind = IsWhenPlayedWindow(cls) ? "打出时能力" : "出牌流程";
			string stateCls = "";
			int so;
			if (FieldOffDeep(d, "_currentState", out so))
			{
				nint st = P(d, so);
				if (Ok(st) && PlausibleObj(st)) stateCls = SafeClassName(RP(st)) ?? "";
			}
			int bird = 0;
			int bo;
			if (FieldOffDeep(d, "_currentBirdCardView", out bo))
			{
				nint cv = P(d, bo);
				if (Ok(cv) && PlausibleObj(cv))
				{
					try
					{
						nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
						nint og = getGoOf(cv);
						string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
						int us = onm.LastIndexOf('_');
						if (us > 0) int.TryParse(onm.Substring(us + 1).Replace("(Clone)", "").Trim(), out bird);
					}
					catch { }
				}
			}
			FinishText("[" + kind + "]" + cls
				+ Environment.NewLine + "  子状态: " + (stateCls.Length > 0 ? stateCls : "读不到 _currentState")
				+ (bird > 0 ? Environment.NewLine + "  正在打出: " + BirdZh(bird) + "_" + bird : "")
				+ Environment.NewLine + PlayOnLine(d)
				+ Environment.NewLine + "  这一类走 play_bird 工具（打出流程）,settle 只报告不代按"
				+ Environment.NewLine + "  需要单步: ability_settle(action=\"field:<字段名>\") / submit"
				+ Environment.NewLine + Trace);
		}

				private static void HandleCopy(nint d, string cls, long now)
		{
			int off;

			bool canCopy = !FieldOffDeep(d, "canCopyPower", out off) || I(d, off) != 0;
			bool copied = FieldOffDeep(d, "powerCopied", out off) && I(d, off) != 0;
			bool copying = FieldOffDeep(d, "isBirdCopyingInProgress", out off) && I(d, off) != 0;

			// isBirdCopyingInProgress 从窗口一打开就是 True（它表示“复制流程在进行中”，不是“已经点了鸟”），
			// 单独用它会把还没选鸟的窗口直接提交掉。只有 powerCopied，或者我们自己点过鸟之后，才算进入等待/收尾。
			if (copied || (copying && CopyTriggered))
			{
				if (CopyTriggered)
				{
					string fpNow = Fingerprint(d);
					if (fpNow != CopyFp) { CopyFp = fpNow; CopyStall = 0; Trace.AppendLine("    …被复制的能力还在跑,继续等"); NextStep = now + Math.Max(500, 1000); return; }
					CopyStall++;
						if (CopyStall < 4) { Trace.AppendLine("    …等被复制的能力收尾（" + CopyStall + "/4）"); NextStep = now + Math.Max(500, 1000); return; }
				}
				CopyTriggered = false; CopyStall = 0;
				WaitNextCls = cls;
				Trace.AppendLine("    → 复制已完成（powerCopied=" + copied + " copying=" + copying + "）,排队提交");
				NextStep = now + Math.Max(300, 1000); return;
			}

			// 候选：otherPlayerBirdsAvailable
			var cands = CopyCandidateIds(d);
			if (cands.Count == 0)
			{
				if (!canCopy)
				{
					WaitNextCls = cls;
					Say("这个复制能力没有可复制的目标");
					Trace.AppendLine("    → canCopyPower=False 且候选为空,排队提交");
					NextStep = now + Math.Max(250, 1000); return;
				}
				FinishText("[需要你决定]" + cls + " 读不到可复制的鸟（otherPlayerBirdsAvailable 为空）。"
					+ Environment.NewLine + (GetterLog.Length > 0 ? "  试过: " + GetterLog : "  canCopyPower=" + canCopy)
					+ Environment.NewLine + "  用 ability_settle(action=skip) 放弃这次复制"
					+ Environment.NewLine + Trace);
				return;
			}

			// 让模型选一条
			if (WantBirds.Length == 0)
			{
				var bs = new StringBuilder();
				foreach (int bid in cands)
				{
					string pl = PowerLine(bid);
					bs.AppendLine("    id=" + bid + " " + BirdZh(bid) + (string.IsNullOrEmpty(pl) ? "" : " | ★ " + pl));
				}
				FinishText("[需要你决定]" + cls + " " + CopyContext(d) + " 要复制哪条棕色能力？"
					+ Environment.NewLine + "  可复制: " + Environment.NewLine + bs
					+ Environment.NewLine + "  用 ability_settle(action=settle, birds=[鸟id]) 指定一条"
					+ Environment.NewLine + Trace);
				return;
			}

			int pick = WantBirds[0];
			if (cands.IndexOf(pick) < 0)
			{
				FinishText("复制能力: birds 里的 " + pick + " 不在候选里（候选: "
					+ string.Join(",", cands.ConvertAll(x => x.ToString()).ToArray()) + "）" + Environment.NewLine + Trace);
				return;
			}

			CopyFp = Fingerprint(d); CopyStall = 0; CopyTriggered = true;
			Say("复制了 " + BirdZh(pick) + "_" + pick + " 的能力");
			string cr0 = PressCopyCandidate(d, pick);
			Trace.AppendLine("    → 复制 " + BirdZh(pick) + "_" + pick + " 的能力 → " + cr0 + ",等被复制的能力接手");
			NextStep = now + Math.Max(700, 1000);
		}

		// 候选来自 otherPlayerBirdsAvailable(List<BirdData>)；没有就退到 Get*Available* 方法
		private static List<int> CopyCandidateIds(nint d)
		{
			CopyIds.Clear(); CopyObjs.Clear();
			int off;
			if (FieldOffDeep(d, "otherPlayerBirdsAvailable", out off))
			{
				nint lst = P(d, off);
				if (Ok(lst) && PlausibleObj(lst))
				{
					int n = I(lst, 12);
					nint items = P(lst, 8);
					if (Ok(items) && n >= 0 && n <= 40)
					{
						for (int i = 0; i < n; i++)
						{
							nint el = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
							if (el == 0) continue;
							if (!PlausibleObj(el)) continue;
							// BirdData 没有 id 字段，身份就是 <BirdName> 枚举值（430 = 家八哥）
							int bid = FI(el, "<BirdName>k__BackingField");
							if (bid <= 0) bid = FI(el, "BirdName");
							if (bid <= 0) bid = FI(el, "id");
							if (bid <= 0) bid = FI(el, "birdId");
							if (bid <= 0) bid = BirdId(el);
							if (bid <= 0) continue;
							if (CopyIds.Contains(bid)) continue;
							CopyIds.Add(bid); CopyObjs.Add(el);
						}
					}
				}
			}
			if (CopyIds.Count == 0)
			{
				// 退路：决策自身的 Get*Available* 方法
				try
				{
					if (FillFromGetter(d))
					{
						for (int i = 0; i < GetterIds.Count; i++)
						{
							if (CopyIds.Contains(GetterIds[i])) continue;
							CopyIds.Add(GetterIds[i]);
							CopyObjs.Add(i < GetterObjs.Count ? GetterObjs[i] : 0);
						}
					}
				}
				catch { }
			}
			return new List<int>(CopyIds);
		}
		
		// 取候选对应的 BirdData（ActivateBird 的形参）
		private static nint CopyObjOf(int id)
		{
			int at = CopyIds.IndexOf(id);
			return at >= 0 && at < CopyObjs.Count ? CopyObjs[at] : 0;
		}

		private static void HandleFeederFood(nint d, string cls, long now)
		{
			// 进行中的双面骰：先把选面补完，不重复点骰子
			if (FoodPick.HasPendingFace())
			{
				string rr = FoodPick.ResumeFace();
				if (FoodPick.HasPendingFace())
				{
					Trace.AppendLine("    …双面骰选面面板还没出现,等一帧");
					NextStep = now + Math.Max(250, 1000); return;
				}
				Trace.AppendLine("    → 双面骰选面: " + rr);
				SayPower("获得了1份食物");
				FoodIndex++;
				NextStep = now + Math.Max(500, 1000); return;
			}

			var fq = Quota.Read(d);
			if (fq.Has && fq.Satisfied)
			{
				WaitNextCls = cls;
				Trace.AppendLine("    → 取食额度已满,排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}
			if (FoodPick.DiceCountPublic() <= 0)
			{
				// 和 gain_foods 工具同一套判断：投食器空了先看能不能刷新，能刷新就刷新一次再取食
				if (FeederRerollAvailable(d))
				{
					string rr0 = PressButtonField(d, "RerollButton");
					Trace.AppendLine("    → 投食器没有骰子,先刷新投食器: " + rr0 + ",待校验");
					SayPower("刷新了投食器");
					NextStep = now + Math.Max(700, 1000); return;
				}
				FinishText("取食窗口没有可用骰子,而且不能刷新投食器（RerollButton 不存在或本轮已用过）,需要模型决策"
					+ Environment.NewLine + Trace);
				return;
			}

			// 【不替模型挑】没指定要哪种食物，就把投食器现状交回去
			if (WantFoods.Length == 0 || FoodIndex >= WantFoods.Length)
			{
				if (WantFoods.Length == 0)
				{
					FinishText("[需要你决定]" + cls + " 要从投食器取食,我不替你挑骰子和面。"
						+ Environment.NewLine + "  " + FoodPick.FeederTextPublic()
						+ Environment.NewLine + "  单面骰写食物名: 「果」；双面骰必须写清要哪一面: 「蜜|果:蜜」"
						+ Environment.NewLine + "  用 ability_settle(action=settle, foods=[\"果\",\"蜜|果:蜜\"]) 指定"
						+ Environment.NewLine + Trace);
					return;
				}
				// 指定的都用完了但额度还没满 → 循环复用
				if (fq.Has && !fq.Satisfied) { FoodIndex = 0; Trace.AppendLine("    → foods 用完了,额度还差 " + (fq.Need - fq.Done) + ",循环复用"); }
				else { WaitNextCls = cls; NextStep = now + Math.Max(250, 1000); return; }
			}

			string spec = (WantFoods[FoodIndex] ?? "").Trim();
			int want = FoodPick.FoodTypeByName(spec);
			if (want < 0)
			{
				FinishText("取食: 不认识的食物「" + spec + "」。单面写 虫/麦/果/鱼/鼠/蜜,双面写 面|面:要的面（如 蜜|果:蜜）"
					+ Environment.NewLine + "  " + FoodPick.FeederTextPublic() + Environment.NewLine + Trace);
				return;
			}
			string fr = FoodPick.PickDieForFood(want);
			Trace.AppendLine("    → 投食器取食 " + (FoodIndex + 1) + "/" + WantFoods.Length + " 「" + spec + "」: " + fr);
			bool ok0 = fr.StartsWith("Dice#", StringComparison.Ordinal)
				&& fr.IndexOf("失败", StringComparison.Ordinal) < 0
				&& fr.IndexOf("没有", StringComparison.Ordinal) < 0;
			if (ok0 && !FoodPick.HasPendingFace()) { SayPower("从投食器拿了 1 个食物"); FoodIndex++; NextStep = now + Math.Max(600, 1000); return; }
			// 【停止而不是空转】要的面在投食器里没有：立刻交回模型，不重试、不点继续
			if (fr.IndexOf("没有能给", StringComparison.Ordinal) >= 0)
			{
				FinishText("[需要你决定]" + cls + " 要的「" + spec + "」在投食器里没有对应骰子。"
					+ Environment.NewLine + "  " + FoodPick.FeederTextPublic()
					+ Environment.NewLine + "  改填现有骰面（双面写清面,如 蜜|果:蜜）,或用 ability_settle(action=skip) 放弃这条能力"
					+ Environment.NewLine + Trace);
				return;
			}
			NextStep = now + Math.Max(600, 1000);
		}

		private static int EggAmount(nint d)
		{
			// 直接复用 Quota.NeedFields，不要再维护第二份额度字段表。
			// 这已经是第三次因为两份列表不同步踩坑（B5/B13/B16）。
			int off;
			foreach (string fld in Quota.NeedFields)
			{
				if (!FieldOffDeep(d, fld, out off)) continue;
				int v = I(d, off);
				if (v > 0) return v;
			}
			return -1;
		}

		private static int EggDone(nint d)
		{
			// 以 EggPay 为准（蛋支付面板的权威计数）。laidEggs 之类在部分窗口里
			{
				string[] payFirst = { "_pay", "birdPayment" };
				foreach (string pn0 in payFirst)
				{
					int off0;
					if (!FieldOffDeep(d, pn0, out off0)) continue;
					nint pay0 = P(d, off0);
					if (!PlausibleObj(pay0)) continue;
					int po0;
					if (!FieldOffDeep(pay0, "EggPay", out po0)) continue;
					int n0 = ListLen(P(pay0, po0));
					if (n0 >= 0) return n0;
				}
			}
			string[] names = { "laidEggs", "chosenEggs", "discardedEggs", "_eggsDiscarded" };
			foreach (string nm in names)
			{
				int off;
				if (!FieldOffDeep(d, nm, out off)) continue;
				nint lst = P(d, off);
				int n = ListLen(lst);
				if (n >= 0) return n;
			}
			return -1;
		}

		// 这只鸟在不在我方三行（0森林 1草原 2湿地），不在就点不到，一律不算候选
		private static int MyHabitatRowOf(int id)
		{
			if (id <= 0) return -1;
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			string[] tks = { "_hf", "_hg", "_hw" };
			for (int ti = 0; ti < 3; ti++)
			{
				nint tr = FieldObj(me, tks[ti]);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
					if (BirdId(b) == id) return ti;
			}
			return -1;
		}
	
		private static List<int> EggCandidates(nint d, bool layMode)
		{
			var ids = new List<int>();
			int off;
			if (FieldOffDeep(d, "matchingBirds", out off))
			{
				foreach (nint b in Objs(P(d, off)))
				{
					if (!PlausibleObj(b)) continue;
					int id = BirdId(b);
					if (id > 0 && MyHabitatRowOf(id) >= 0 && !ids.Contains(id)) ids.Add(id);
				}
			}
			if (ids.Count > 0) return ids;
			nint me = MyPlayerObj();
			if (!Ok(me)) return ids;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint tr = FieldObj(me, tk);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
				{
					if (!PlausibleObj(b)) continue;
					int id = BirdId(b);
					if (id <= 0) continue;
					int eggs = ObscF(b, "eggs");
					int cap = GetCard(id).Eggs;
					if (layMode) { if (cap > 0 && eggs >= cap) continue; }
					else { if (eggs <= 0) continue; }
					if (MyHabitatRowOf(id) >= 0 && !ids.Contains(id)) ids.Add(id);
				}
			}
			return ids;
		}

		internal static string EggSummary(nint d)
		{
			if (!Has(d, "numberOfEggs") && !Has(d, "matchingBirds") && !Has(d, "laidEggs") && !Has(d, "Eggs")) return null;
			int amount = EggAmount(d);
			int done = EggDone(d);
			bool lay = Has(d, "numberOfEggs") || Has(d, "matchingBirds");
			var cand = EggCandidates(d, lay);
			// 候选必须带「在哪一行第几槽」，只报 id 没法判断能不能点
			// （用户指出：不在自己栖息地上的鸟根本点不到，报出来只会误导）
			var mine = new Dictionary<int, string>();
			nint me0 = MyPlayerObj();
			if (Ok(me0))
			{
				string[] tks = { "_hf", "_hg", "_hw" };
				string[] hz = { "森林", "草原", "湿地" };
				for (int ti = 0; ti < 3; ti++)
				{
					nint tr = FieldObj(me0, tks[ti]);
					if (!Ok(tr)) continue;
					nint lst = FP(tr, "Birds");
					int n = Ok(lst) ? I(lst, 12) : 0;
					nint items = Ok(lst) ? P(lst, 8) : 0;
					for (int si = 0; si < n; si++)
					{
						nint b = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + si * 4));
						if (!Ok(b) || !PlausibleObj(b)) continue;
						int id0 = BirdId(b);
						if (id0 <= 0 || mine.ContainsKey(id0)) continue;
						mine[id0] = hz[ti] + "[" + si + "]";
					}
				}
			}
			var parts = new List<string>();
			foreach (int id in cand)
			{
				int eggs = -1;
				int cap = GetCard(id).Eggs;
				if (Ok(me0))
				{
					foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
					{
						nint tr = FieldObj(me0, tk);
						if (!Ok(tr)) continue;
						foreach (nint b in Objs(FP(tr, "Birds")))
							if (BirdId(b) == id) { eggs = ObscF(b, "eggs"); break; }
						if (eggs >= 0) break;
					}
				}
				// 不在我方三行的鸟直接不列：点不到的东西列出来只会误导（宁可少输出，不要错输出）
				if (!mine.ContainsKey(id)) continue;
				parts.Add(mine[id] + " " + BirdZh(id) + "_" + id + "(蛋" + eggs + "/" + cap + ")");
			}
			return "蛋操作: 已选 " + done + "/" + amount + "  候选（行[槽]）: " + (parts.Count == 0 ? "—" : string.Join(" / ", parts.ToArray()))
				+ Environment.NewLine + "  用 ability_settle(action=settle, eggs=[鸟id,...]) 指定"
				+ Environment.NewLine + "  注意: 只能点自己栖息地上的鸟；行[槽] 就是它现在的位置"
				+ "";
		}

		private static void HandleEggBirds(nint d, string cls, long now)
		{
			int amount = EggAmount(d);
			int done = EggDone(d);
			if (amount <= 0) { FinishText("蛋操作: 读不到额度,交回模型" + Environment.NewLine + Trace); return; }
			if (EggPendingId > 0)
			{
				int after = EggDone(d);
				if (after > EggBefore)
				{
						LastEggBird = EggPendingId;
					Trace.AppendLine("    → 蛋操作生效,已选 " + EggBefore + "→" + after);
					EggPendingId = 0; EggRetried = false; EggIndex++;
					NextStep = now + Math.Max(300, 1000); return;
				}
				if (!EggRetried)
				{
					EggRetried = true;
					string r2 = Eggs.ClickBirdStable(EggPendingId);
					Trace.AppendLine("    → 蛋操作未生效,改 ClickBirdStable: " + r2);
					NextStep = now + Math.Max(350, 1000); return;
				}
				FinishText("蛋操作: 点鸟 " + EggPendingId + " 两次没有增加已选数（" + EggBefore + "→" + after + "）" + Environment.NewLine + Trace);
				return;
			}
			if (done >= amount)
			{
				WantEggs = new int[0]; EggIndex = 0; EggPendingId = 0;
				WaitNextCls = cls;
						string eggWho = LastEggBird > 0 ? (BirdZh(LastEggBird) + "_" + LastEggBird) : "";
						if (eggWho.Length > 0) { Say(eggWho + " 的能力: 产下" + amount + "颗鸟蛋"); Res(eggWho + " | 产下" + amount + "颗鸟蛋"); }
						else SayPower("产下" + amount + "颗鸟蛋");
						LastEggBird = 0;
				Trace.AppendLine("    → 蛋操作已选满 " + done + "/" + amount + ",排队 NEXT");
				NextStep = now + Math.Max(250, 1000); return;
			}
			// 额度还有余，但已经一只可操作的鸟都没有了（例：额度 2 只有 1 个空蛋槽）：
			// 这时没有别的选择，直接把已放置的提交掉，别停在这里等模型。
			{
				var cands0 = EggCandidates(d, Has(d, "numberOfEggs") || Has(d, "matchingBirds"));
				if (cands0.Count == 0)
				{
					NeedSkipPopup = true;
					WaitNextCls = cls;
					Trace.AppendLine("    → 额度 " + done + "/" + amount + ",但没有可操作的鸟了（空蛋槽/候选用尽）,提交已放置的");
					NextStep = now + Math.Max(250, 1000); return;
				}
			}
			
			if (WantEggs.Length == 0)
			{
				FinishText("[需要你决定]蛋操作 " + done + "/" + amount + Environment.NewLine + EggSummary(d) + Environment.NewLine + Trace);
				return;
			}
			if (EggIndex >= WantEggs.Length)
			{
				// 【额度循环】eggs 用完了但额度还没满 → 从头再来，已满槽的鸟会被候选过滤掉
				EggIndex = 0;
				Trace.AppendLine("    → eggs 用完了,额度还差 " + (amount - done) + ",从头循环复用");
			}
			// 【交集校验】不在候选里的 id 直接跳过并告警，不要照着点
			var cands = EggCandidates(d, Has(d, "numberOfEggs") || Has(d, "matchingBirds"));
			int skipped = 0;
			while (EggIndex < WantEggs.Length && cands.IndexOf(WantEggs[EggIndex]) < 0)
			{
				Trace.AppendLine("    ⚠ eggs 里的 " + WantEggs[EggIndex] + " 不在候选（" + string.Join(",", cands.ConvertAll(x => x.ToString()).ToArray()) + "）,跳过");
				EggIndex++; skipped++;
			}
			if (skipped > 0 && EggIndex >= WantEggs.Length)
			{
				FinishText("蛋操作: eggs 里的 id 都不在候选里" + Environment.NewLine + EggSummary(d) + Environment.NewLine + Trace);
				return;
			}
			int id = WantEggs[EggIndex];
				// 不在我方栖息地的鸟点不到，直接跳过，不要拿它去点
				if (MyHabitatRowOf(id) < 0)
				{
					Trace.AppendLine("    ⚠ " + BirdZh(id) + "_" + id + " 不在我方栖息地,跳过 eggs[" + EggIndex + "]");
					EggIndex++; NextStep = now; return;
				}

			EggBefore = done; EggPendingId = id; EggRetried = false;
			// 【R27 已回退】蛋操作仍然点鸟卡：lay_eggs 一直这么做且验证过能下蛋，
			// 而且 R27 现场 laidAnyEgg 由 False 变 True 本身就证明点鸟被接受了。
			// 蛋数当场没变是「结算后才刷新」，读得太早（R25 已记录同一个坑）。
			// 需要点蛋槽时用手动入口 ability_settle(action="eggslot:<i>")。
			string r = Ability.SelectBirdViaDecision(id);
			Trace.AppendLine("    → 蛋操作 点鸟 " + BirdZh(id) + "_" + id + " → " + r + ",待校验");
			NextStep = now + Math.Max(350, 1000); return;
		}

		// 字段优先：读当前决策窗口的契约槽，后续只按这些字段分派
		private static WindowInfo ReadWindow(nint d)
		{
			var w = new WindowInfo();
			w.HasYes = Has(d, "ToggleYes") || Has(d, "toggleYes");
			w.UniqueBird = Has(d, "_bird") || Has(d, "bird");
			w.HasList = HasAnyListOption(d);
			w.Toggle = FindNonYesToggle(d);
			w.IsPickHand = !Has(d, "_cardsTakenFromTray") && !Has(d, "_cardsDrawnFromDeck")
				&& (Has(d, "cardsFromHandToTuck") || Has(d, "cardsDiscarded") || Has(d, "_selectedCards") || Has(d, "cardsToTuck"));
			w.IsDraw = Has(d, "_cardsTakenFromTray") || Has(d, "_cardsDrawnFromDeck")
				|| Has(d, "cardsTakenFromDeck") || Has(d, "cardsTakenCount")
				|| Has(d, "isDrawingCardFromDeck") || Has(d, "cardsToChooseFrom") || Has(d, "cardsLeftIcons");
			w.IsEgg = Has(d, "numberOfEggs") || Has(d, "laidEggs") || Has(d, "matchingBirds") || Has(d, "eggSlotsAvailable")
				|| Has(d, "_eggsToLay") || Has(d, "_amountOfEggsToLay") || Has(d, "_eggsPerEachBird") || (Has(d, "BirdsLeftToChoose") && !Has(d, "_cardsDiscarded") && !Has(d, "_amountToChoose"));   // BirdsLeftToChoose 是通用字段（弃牌/奖励卡都有）,必须排除
			w.IsEggSpot = Has(d, "Eggs") || Has(d, "_pay");
			w.IsGainFoodSupply = Has(d, "chosenFoodButtons") || Has(d, "availableFoodTypes") || Has(d, "gainAllButton");
			w.IsGainFood = Has(d, "foodChosen") || Has(d, "foodToChoose") || Has(d, "gainedFoodIcons") || Has(d, "Dice") || Has(d, "_chosenDice");
			w.IsTuck = Has(d, "cardsFromHandToTuck") || Has(d, "cardsToTuck") || Has(d, "cardsToTuckAmount") || Has(d, "tuckedCardsAmount") || Has(d, "birdToTuckCardsOn");
			w.IsCache = Has(d, "_birdToCacheOn") || Has(d, "foodToChoose") || Has(d, "_foodType");
			w.IsDiscard = Has(d, "_cardsDiscarded") || Has(d, "_foodSelected") || Has(d, "amountDiscard") || Has(d, "discardFoodButton");
			w.IsMove = Has(d, "ToggleForest") || Has(d, "ToggleGrassland") || Has(d, "ToggleWetland");
			w.IsRepeat = Has(d, "canRepeatPower") || Has(d, "powerRepeated");
			w.StageField = FindStageField(d);
			w.StageOn = false;
			if (w.StageField != null)
			{
				int off;
				if (FieldOffDeep(d, w.StageField, out off)) w.StageOn = I(d, off) != 0;
			}
			return w;
		}

				// 【R126/P0-6】类名切分：只认「To/And 后面紧跟已知动词」，避免把 Token 切成 ken
		private static readonly string[] StageVerbs = {
			"DrawCards", "DrawCard", "DrawBonus", "TuckCards", "TuckACard", "LayEggs", "LayEgg",
			"GainFood", "TakeFood", "GiveFood", "GiveCard", "CacheFood", "DiscardFood", "DiscardCards",
			"DiscardACard", "PlayBird", "ChoosePlayer", "RollDice", "MoveEgg", "MoveBird", "KeepCards"
		};

		private static bool SplitTwoStage(string body, out string first, out string second)
		{
			first = null; second = null;
			for (int i = 1; i + 2 < body.Length; i++)
			{
				bool isTo = string.Compare(body, i, "To", 0, 2, StringComparison.Ordinal) == 0;
				bool isAnd = string.Compare(body, i, "And", 0, 3, StringComparison.Ordinal) == 0;
				if (!isTo && !isAnd) continue;
				int s = i + (isAnd ? 3 : 2);
				if (s >= body.Length) continue;
				foreach (string v in StageVerbs)
				{
					if (string.Compare(body, s, v, 0, v.Length, StringComparison.Ordinal) != 0) continue;
					first = body.Substring(0, i);
					second = body.Substring(s);
					return true;
				}
			}
			return false;
		}

		internal static bool IsEggStageField(nint d, out int off)
		{
			off = 0;
			string[] names = { "_eggsLayingInProgress", "eggsLayingInProgress", "_isLayingEggInProgress", "_layEggInProgress" };
			foreach (string n in names)
				if (FieldOffDeep(d, n, out off) && I(d, off) != 0) return true;
			return false;
		}

		private static string FindStageField(nint d)
		{
			string[] skip = { "isRerolling", "_isShowConditionAnimationInProgress", "_isDrawnCardAnimationInProgress", "_followUpInProgress", "_isBirdCopyingInProgress" };
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(k, ref iter);
					if (f == 0) break;
					if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
					string nm = CStr(il2cpp_field_get_name(f)) ?? "";
					bool hit = nm.EndsWith("InProgress", StringComparison.Ordinal)
						|| nm.IndexOf("WasReset", StringComparison.Ordinal) >= 0
						|| nm.IndexOf("hasDrawnACardFromDeck", StringComparison.Ordinal) >= 0
						|| nm.IndexOf("movedToNextDecision", StringComparison.Ordinal) >= 0;
					if (!hit) continue;
					bool bad = false;
					foreach (string b in skip) if (nm == b) { bad = true; break; }
					if (!bad) return nm;
				}
				k = il2cpp_class_get_parent(k);
			}
			return null;
		}

		private static bool FieldTrue(nint d, string field)
		{
			int off;
			return FieldOffDeep(d, field, out off) && I(d, off) != 0;
		}

		private static bool YesChosen(nint d)
		{
			return FieldTrue(d, "isYesChosen") || FieldTrue(d, "take") || FieldTrue(d, "_take");
		}

		// 是否存在任何数组/列表字段（通用「选择类」判据用）
		private static bool HasArrayField(nint d)
		{
			try
			{
				nint k = RP(d);
				for (int depth = 0; depth < 4 && Ok(k); depth++)
				{
					nint iter = 0;
					while (true)
					{
						nint f = il2cpp_class_get_fields(k, ref iter);
						if (f == 0) break;
						if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
						string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
						if (tn.IndexOf("[]", StringComparison.Ordinal) >= 0) return true;
						if (tn.IndexOf("List", StringComparison.Ordinal) >= 0) return true;
					}
					k = il2cpp_class_get_parent(k);
				}
			}
			catch { }
			return false;
		}

		// 窗口里还有没做完的进度字段时,不许因为"某个 Toggle 已选中"就确认。
		// 典型：_cacheToggle 是参数开关，选中它 ≠ 可以掷骰/提交。
		private static bool HasPendingProgress(nint d)
		{
			try
			{
				int o;
				// 正在滚动 / 正在播放 → 未完成
				if (FieldOffDeep(d, "_isRolling", out o) && I(d, o) != 0) return true;
				// 掷骰尚未成功 → 未完成
				if (FieldOffDeep(d, "_wasRollSuccessful", out o) && I(d, o) == 0) return true;
				// 次数没走完 → 未完成
				int to, mo;
				if (FieldOffDeep(d, "_triedRollsCount", out to) && FieldOffDeep(d, "_maxRollsCount", out mo))
					if (I(d, to) < I(d, mo)) return true;
				// 要掷但一次没掷 → 未完成
				if (FieldOffDeep(d, "_diceToRoll", out o) && I(d, o) > 0
					&& FieldOffDeep(d, "_triedRollsCount", out to) && I(d, to) == 0) return true;
			}
			catch { }
			return false;
		}

		private static bool AnyNonYesToggleOn(nint d)
		{
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(k, ref iter);
					if (f == 0) break;
					if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
					string nm = CStr(il2cpp_field_get_name(f)) ?? "";
					string low = nm.ToLowerInvariant();
					if (low.Contains("yes") || low.Contains("no")) continue;
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
					if (tn.IndexOf("Toggle", StringComparison.Ordinal) < 0 && nm.IndexOf("Toggle", StringComparison.Ordinal) < 0) continue;
					nint tg = P(d, il2cpp_field_get_offset(f));
					if (!PlausibleObj(tg) || !NativeAlive(tg)) continue;
					int o;
					if (FieldOffDeep(tg, "m_IsOn", out o) && I(tg, o) != 0) return true;
				}
				k = il2cpp_class_get_parent(k);
			}
			return false;
		}

		// 扫描字段（含父链）：是否存在非空 List 候选
		private static bool HasAnyListOption(nint d)
		{
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(k, ref iter);
					if (f == 0) break;
					if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
					if (tn.IndexOf("List`1", StringComparison.Ordinal) < 0) continue;
					nint v = P(d, il2cpp_field_get_offset(f));
					if (Ok(v) && I(v, 12) > 0) return true;
				}
				k = il2cpp_class_get_parent(k);
			}
			return false;
		}

		// 扫描字段（含父链）：找第一个非 YesNo 的 Toggle 字段名
		// 把所有非 YesNo 的 Toggle 字段名收出来（给模型选 branch，不默认取第一个）
		private static void CollectToggles(nint d, List<string> outp)
		{
			outp.Clear();
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(k, ref iter);
					if (f == 0) break;
					if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
					string nm = CStr(il2cpp_field_get_name(f)) ?? "";
					string low = nm.ToLowerInvariant();
					if (low.Contains("yes") || low.Contains("no")) continue;
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
					if (tn.ToLowerInvariant().Contains("togglegroup")) continue;
					bool isToggleType = tn.EndsWith("UnityEngine.UI.Toggle", StringComparison.Ordinal) || tn == "Toggle";
					if (!isToggleType) continue;
					if (!Ok(P(d, il2cpp_field_get_offset(f)))) continue;
					if (!outp.Contains(nm)) outp.Add(nm);
				}
				k = il2cpp_class_get_parent(k);
			}
		}
		
		private static string ToggleReport(nint d, List<string> ts)
		{
			var sb = new StringBuilder();
			foreach (string nm in ts)
			{
				bool on = false;
				try
				{
					int off0;
					if (FieldOffDeep(d, nm, out off0))
					{
						nint tg = P(d, off0);
						int mo;
						if (Ok(tg) && FieldOffDeep(tg, "m_IsOn", out mo)) on = I(tg, mo) != 0;
					}
				}
				catch { }
				sb.AppendLine("    " + nm + (on ? "（当前选中）" : "（未选中）"));
			}
			return sb.ToString();
		}
		private static string FindNonYesToggle(nint d)
		{
			nint k = RP(d);
			for (int depth = 0; depth < 4 && Ok(k); depth++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(k, ref iter);
					if (f == 0) break;
					if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;
					string nm = CStr(il2cpp_field_get_name(f)) ?? "";
					string low = nm.ToLowerInvariant();
					if (low.Contains("yes") || low.Contains("no")) continue;
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
					// ToggleGroup 是容器，没有 OnPointerClick，按了等于空操作
					if (tn.ToLowerInvariant().Contains("togglegroup")) continue;
					// 只认精确的 UnityEngine.UI.Toggle（或 MCButton 上的 Toggle 字段）
					bool isToggleType = tn.EndsWith("UnityEngine.UI.Toggle", StringComparison.Ordinal)
						|| tn == "Toggle";
					if (!isToggleType) continue;
					nint v = P(d, il2cpp_field_get_offset(f));
					if (Ok(v)) return nm;
				}
				k = il2cpp_class_get_parent(k);
			}
			return null;
		}

		private static int FirstHandCard()
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			int[] hand = Ints(FP(me, "BirdCards"));
			if (hand.Length > 0) return hand[0];
			if (HandCache.TryGetValue(MyColor, out var hc) && hc.Length > 0) return hc[0];
			return -1;
		}

		internal static string PressMethodOn(nint d, string name)
		{
			if (!Ok(d)) return "无决策";
			nint m = il2cpp_class_get_method_from_name(RP(d), name, 0);
			if (m == 0) return "无 " + name;
			il2cpp_runtime_invoke(m, d, null, out nint e);
			return name + " exc=" + e.ToString("X");
		}

		// 对「指定对象 + 已知偏移」的字段做按压（供状态机字段复用）
		private static string PressFieldOnObj(nint obj, string field, int off)
		{
			nint tg = P(obj, off);
			if (!PlausibleObj(tg) || !NativeAlive(tg)) return field + " 字段空/已销毁";
			nint k2 = RP(tg);
			string kn = (SafeClassName(k2) ?? "").ToLowerInvariant();
			if (kn.IndexOf("toggle", StringComparison.Ordinal) >= 0)
			{
				nint setOn = il2cpp_class_get_method_from_name(k2, "set_isOn", 1);
				if (setOn != 0) { il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e2); return field + " set_isOn(true) exc=" + e2.ToString("X"); }
			}
			int o2;
			nint onClick = FieldOff(k2, "m_OnClick", out o2) ? P(tg, o2) : 0;
			if (Ok(onClick))
			{
				nint inv = il2cpp_class_get_method_from_name(RP(onClick), "Invoke", 0);
				if (inv != 0) { il2cpp_runtime_invoke(inv, onClick, null, out nint e0); return field + " m_OnClick exc=" + e0.ToString("X"); }
			}
			nint m = il2cpp_class_get_method_from_name(k2, "OnPointerClick", 1);
			if (m != 0) { il2cpp_runtime_invoke(m, tg, new nint[1] { MakePointerEventData() }, out nint e1); return field + " OnPointerClick exc=" + e1.ToString("X"); }
			return "无法触发 " + field;
		}
	
		internal static string PressFieldOn(nint d, string field)
		{
			if (!Ok(d)) return "无决策";
			int off;
			if (!FieldOffDeep(d, field, out off))
			{
				// 出牌流程的两个选项按钮在 _currentState 上，不在 Decision 上：回退到状态机去找
				nint stF = CurrentPlayBirdState(d);
				// 这两个选项按钮在 state 的 shouldPlayBirdOnAnotherBirdPanel 上（playOnTopToggle / playOnTopAndDiscardToggle）
				int pOff2;
				if (Ok(stF) && FieldOffDeep(stF, "shouldPlayBirdOnAnotherBirdPanel", out pOff2))
				{
					nint pnl2 = P(stF, pOff2);
					if (Ok(pnl2) && PlausibleObj(pnl2) && FieldOffDeep(pnl2, field, out off)) return PressFieldOnObj(pnl2, field, off);
				}
				if (Ok(stF) && FieldOffDeep(stF, field, out off)) return PressFieldOnObj(stF, field, off);
				return "无字段 " + field;
			}
			nint tg = P(d, off);
			if (!PlausibleObj(tg) || !NativeAlive(tg)) return field + " 字段空/已销毁";

			// 【B18 配套】按字段类型分流：
			// UnityEngine.UI.Button / MCButton → m_OnClick.Invoke（PressButtonField 的语义）
				// UnityEngine.UI.Toggle 等       → OnPointerClick
			nint k = RP(tg);
			string kname = (SafeClassName(k) ?? "").ToLowerInvariant();
			// 只有 UnityEngine.UI.Button 才走 m_OnClick。
			// MCButton 是自己封装的组件，交互在 OnPointerClick（README 明确写过）。
			bool isButton = (kname == "button" || kname == "unityengine.ui.button" || kname.EndsWith(".button", StringComparison.Ordinal))
				&& kname.IndexOf("mcbutton", StringComparison.Ordinal) < 0
				&& kname.IndexOf("toggle", StringComparison.Ordinal) < 0;

			if (isButton)
			{
				int o2;
				nint onClick = FieldOff(k, "m_OnClick", out o2) ? P(tg, o2) : 0;
				if (Ok(onClick))
				{
					nint inv = il2cpp_class_get_method_from_name(RP(onClick), "Invoke", 0);
					if (inv != 0)
					{
						il2cpp_runtime_invoke(inv, onClick, null, out nint e0);
			return "无法触发 " + field;
		}
				}
			}

			// Toggle 优先 set_isOn(true)：这是「设值」不是「切换」，
			// 比 OnPointerClick 稳，不受当前 m_IsOn 状态影响。
			if (kname.IndexOf("toggle", StringComparison.Ordinal) >= 0)
			{
				nint setOn = il2cpp_class_get_method_from_name(k, "set_isOn", 1);
				if (setOn != 0)
				{
					il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e2);
					return field + " set_isOn(true) exc=" + e2.ToString("X");
				}
			}

			nint m = il2cpp_class_get_method_from_name(k, "OnPointerClick", 1);
			if (m == 0) return field + " 无 OnPointerClick（类型 " + kname + "）";
			il2cpp_runtime_invoke(m, tg, new nint[1] { MakePointerEventData() }, out nint e);
			return field + " OnPointerClick exc=" + e.ToString("X");
		}
	}
}
