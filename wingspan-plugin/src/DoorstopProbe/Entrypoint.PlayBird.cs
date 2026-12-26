// 对应工具：play_bird　md：docs/工具文档/10-工具-play_bird.md
// ❌ 该工具尚未验收（等逐个实盘测试通过后再打勾）。改动前再次确认 md 与验收清单。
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
	internal static class Play
	{
		private static string CurrentHab;   // 最近一次判定的当前栖息地
	// 出牌付蛋花费（基础/OE 一致）：c1..c6，-1=不能放
	private static readonly int[] PlayCost = { 0, 1, 1, 2, 2, -1 };
	private const int QueuePollMs = 400;   // 等流程队列时的轮询间隔
	private const int StepMs = 700;        // 状态机常规步进

	private static int BirdsBefore = -1;   // 目标行动作前的鸟数（重算用实时值，这里只做完成判定）
	private static int[] EggPicks = new int[0];
	private static bool FoodPaid;          // 食物面板是否已点过 NEXT
	private static string[] FoodsSpec;      // 指定支付食物（中文），空=沿用系统默认
	private static int[] FoodBefore;          // 支付前食物快照
	private static string PaidFoodText = ""; // 实际花费的食物文本
	private static List<string> PayQueue;      // 支付面板要依次点的按钮（Change / ButtonInPanel_*），每 tick 点一个
	private static List<string> BackQueue;     // 失败撤回队列（BACK ×2）
	private static bool PayPaused;             // 队列点完后先等一拍再点 NEXT
	private static int PayConfirmStep;   // 0=未确认选择 1=已确认选择,待确认花费
	private static bool AffordOk = true; private static string NeedTxt = "", HaveTxt = "";
	private static bool SkipAsked;
	private static int EggFail;
	private static int EggNextTries;
	private static int LastBirdId;
	private static long SecondBirdAt;   // 进入第二只鸟窗口后先等支付/高亮刷新
	private static bool SecondHandled;   // 每个第二只鸟窗口只处理一次（避免每帧重复扫描/重复 Finish）
	private static readonly Dictionary<int, long> HighlightCache = new Dictionary<int, long>();  // id → 到期时间
	private static long SecondSkipAt; private static bool SecondSkipPending; private static string SecondSkipSpent = ""; private static int SecondSkipTries;
	internal static volatile bool Pending;
	private static readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
	private static readonly StringBuilder Trace = new StringBuilder();
	private static string Result = "";
	private static long Deadline, NextStep;
	private static int Phase;
	private static string Spec = "";
	private static int CardId;
	private static string TargetHab = "";   // 真正要打出的栖息地（统一算一次）
	private static int HandBefore = -1;
	private static int EggSteps;
	private static int SwitchRetries;      // 切行重试次数（提示消失后重切）
	private static long HintWaitUntil;     // 等「不能在该栖息地打出」提示消失的截止时间
		// 「点卡两次」整队只允许入队一次：入队两次 = 一串点击落在已完成的界面上（教学框就是这么来的）
		private static bool QueuedOnce;
		private static bool TutorialDismissed;   // 教学框本次出牌只关一次（HabTutorialUp 会因文字残留一直为真）
		private static int LastEggNeed = -9, LastEggPaid = -9;   // 付蛋判定日志去重
		private static bool WasNestedSecond;      // 本次出牌是能力里的“第二张鸟”
		private static int[] FoodSnapBefore;      // 付费用之前的食物快照（算实付用）
		private static int Phase1Idle;   // Phase1 连续无进展计数（防挂死）
	private static bool AbortReported;
	// 第二只鸟折扣（PlaySecondBirdInHabitatDiscountOr）：1=少付1麦 2=少付1蛋 0=未决定
	private static int DiscountChoice;
	private static bool DiscountApplied;   // 本次第二只鸟流程里折扣是否已处理过
	private static string DiscountNote = "";
	private static int EggsBefore = -1;   // 付蛋前的蛋总数（算实付蛋用）   // 上一次折扣动作的结果文本（给候选列表带出“已选中/已点击”）

	internal static string RunInfo(int timeoutMs)
	{
		lock (typeof(Play))
		{
			if (Pending) return "出牌已在执行中";
			Trace.Clear(); Result = ""; Phase = 90;
			Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
		}
		if (!Done.Wait(60000)) { return "play_bird超时60s,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
		return Result;
	}

internal static string Run(int cardId, string habitat, int timeoutMs, int[] eggPicks = null, string[] foods = null, bool skipNow = false, string discount = null)
	{
		if (skipNow)
		{
			string r = Entrypoint.SkipAbility();
			string nm = LastBirdId > 0 ? BirdZh(LastBirdId) : "该鸟";
			return "[提示] " + nm + " 额外打出能力已主动跳过（" + r + "）";
		}
FoodsSpec = foods; PayQueue = null; BackQueue = null; PayPaused = false; PayConfirmStep = 0;
		if (cardId > 0) { FoodBefore = null; PaidFoodText = ""; DiscountNote = ""; EggsBefore = -1; }
		lock (typeof(Play))
		{
			if (Pending) return "出牌动作已在执行中";
			Trace.Clear(); Result = ""; Phase = (cardId <= 0) ? 1 : 0; EggSteps = 0;
			if (cardId <= 0 && DiscountChoice > 0) Phase = 95;   // 只处理折扣选择（仅在折扣窗存在时）
			// cardId<=0 = 继续付蛋：保留上一次的 CardId/TargetHab，只补 eggs
			FoodPaid = (cardId <= 0); SkipAsked = false; AbortReported = false;
			QueuedOnce = false;   // 新一次出牌 = 允许入队一次「点卡两次」
			Phase1Idle = 0;
			TutorialDismissed = false;
			EggFail = 0; EggPicks = eggPicks ?? new int[0];
		EggNextTries = 0;
			// discount 只在“折扣窗（类名含 Discount）”存在时才认；其余情况一律忽略（防乱填）
			{
				string curCls0 = "";
				try { nint cd0 = CurrentDecision(); curCls0 = Ok(cd0) ? (SafeClassName(RP(cd0)) ?? "") : ""; } catch { }
				bool discountWin = curCls0.IndexOf("Discount", StringComparison.Ordinal) >= 0;
				if (discountWin)
				{
					if (!string.IsNullOrEmpty(discount))
					{
						string dk = discount.Trim();
						DiscountChoice = (dk == "麦" || dk == "food" || dk == "食物" || dk == "1麦") ? 1 : 2;
					}
					if (curCls0.IndexOf("SecondBird", StringComparison.Ordinal) < 0) DiscountApplied = false;
				}
				else
				{
					if (!string.IsNullOrEmpty(discount)) Trace.AppendLine("[折扣] 当前不是折扣窗(" + (curCls0.Length == 0 ? "无决策" : curCls0) + "),discount 参数已忽略");
					DiscountChoice = 0;
					DiscountApplied = false;
				}
			}
			if (cardId > 0)
			{
				CardId = cardId; LastBirdId = cardId; SecondBirdAt = 0; SecondHandled = false; HighlightCache.Clear();
				Spec = cardId + "|" + (string.IsNullOrEmpty(habitat) ? "" : habitat.Trim());
				TargetHab = "";
			}
			Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
		}
		if (!Done.Wait(60000)) { return "[出牌_err]: 超时60s,请检查当前状态get_state" + Environment.NewLine + "trace:" + Environment.NewLine + Trace.ToString(); }
		return Result;
	}

	// ---------- 读对局数据（不扫 UI） ----------
	private static int[] FoodCountsLocal()
	{
		var a = new int[6];
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return a;
			nint pf = FieldObj(me, "_pf");
			if (!Ok(pf)) return a;
			string[] fld = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
			for (int i = 0; i < 6; i++)
			{
				int off;
				if (!FieldOffDeep(pf, fld[i], out off)) continue;
				int v = I(pf, off) ^ I(pf, off + 4);
				if (v < 0 || v > 30) v = I(pf, off + 12);
				a[i] = v;
			}
		}
		catch { }
		return a;
	}

	private static int BirdsInRow(string hab)
	{
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			string tk = hab == "森林" ? "_hf" : (hab == "草原" ? "_hg" : "_hw");
			nint tr = FieldObj(me, tk);
			if (!Ok(tr)) return -1;
			return Objs(FP(tr, "Birds")).Count;
		}
		catch { return -1; }
	}

	private static int EggCountOf(int birdId)
	{
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint tr = FieldObj(me, tk);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
				{
					if (!Ok(b) || !Ok(RP(b))) continue;
					if (BirdId(b) != birdId) continue;
					return ObscF(b, "eggs");
				}
			}
		}
		catch { }
		return -1;
	}

	// 统一算目标栖息地：指定合法就用指定，否则取我方鸟最少的可用行
	// 【前置校验】卡面食物费用 vs 我方现有食物；支持 虫+麦 / 虫/鱼 / 任意食物+麦
	// 费用校验：先满足“指定食物”，最后再用「任意」补位（任意食物 2 顶 1 由游戏结算，这里只判可行性）
	// 栖息地鸟类信息：只保留 鸟名_id | 剩余蛋量
	// 单行：栖息地信息 + 该行鸟卡（鸟名_id | 剩余蛋）
	// 大洋洲：该行已花费花蜜（>0 才显示）
	private static string NectarPart(int ti)
	{
		try
		{
			if (!HasOceania()) return "";
			int[] sn = Entrypoint.ReadSpentNectarPub();
			if (sn == null || ti >= sn.Length || sn[ti] <= 0) return "";
			return " | 已花费蜜:" + sn[ti];
		}
		catch { return ""; }
	}

	// 第一只鸟的结果行：第二只鸟窗口出现时先打印这一行，再谈第二只（完全线性）。
	// 花费取 FoodBefore 与实际食物的差，不再依赖“结算前算好的花费”。
	private static string DoneLineFirst()
	{
		try
		{
			nint me = MyPlayerObj();
			string[] tks = { "_hf", "_hg", "_hw" };
			int trReal = -1, slotReal = -1;
			for (int ti = 0; ti < 3 && trReal < 0; ti++)
			{
				nint tr = Ok(me) ? FieldObj(me, tks[ti]) : 0;
				if (!Ok(tr)) continue;
				nint lst = FP(tr, "Birds");
				int rn = Ok(lst) ? I(lst, 12) : 0;
				nint it = Ok(lst) ? P(lst, 8) : 0;
				for (int si = 0; si < rn && si < 8; si++)
				{
					nint b = Ok(it) ? (nint)Marshal.ReadInt32((nint)(it.ToInt32() + 16 + si * 4)) : 0;
					if (Ok(b) && PlausibleObj(b) && BirdId(b) == CardId) { trReal = ti; slotReal = si; break; }
				}
			}
			string habReal = trReal == 0 ? "森林" : (trReal == 1 ? "草原" : (trReal == 2 ? "湿地" : TargetHab));
			string have = trReal < 0 ? "?" : (slotReal >= 0 ? slotReal.ToString() : (BirdsBefore >= 0 ? BirdsBefore.ToString() : "?"));
			string spend;
			if (FoodsSpec != null && FoodsSpec.Length > 0)
			{
				var cnt = new System.Collections.Generic.Dictionary<string, int>();
				foreach (string f0 in FoodsSpec) { string k0 = (f0 ?? "").Trim(); if (k0.Length == 0) continue; cnt[k0] = (cnt.ContainsKey(k0) ? cnt[k0] : 0) + 1; }
				var sb0 = new StringBuilder();
				foreach (var kv in cnt) sb0.Append(kv.Value).Append(kv.Key).Append(' ');
				spend = sb0.ToString().TrimEnd();
				if (spend.Length == 0) spend = "无食物花费";
			}
			else
			{
				var pf = new StringBuilder();
				if (FoodBefore != null)
				{
					int[] nowF = FoodCountsLocal();
					string[] fnm = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
					for (int k = 0; k < 6; k++) { int d = FoodBefore[k] - nowF[k]; if (d > 0) pf.Append(d).Append(fnm[k]).Append(' '); }
				}
				string paid = pf.ToString().Trim();
				if (paid.Length > 0) spend = "默认 " + paid;
				else
				{
					var rc = GetCard(CardId);
					string cf = rc == null ? "" : (rc.Food ?? "");
					spend = (cf.Contains("无食物花费") || cf == "无" || cf.Length == 0) ? "无食物花费" : "默认 ?";
				}
			}
			int eggPaidReal = EggSteps;
			if (EggsBefore >= 0) { int nowE = MyTotalEggs(); if (EggsBefore - nowE >= 0) eggPaidReal = EggsBefore - nowE; }
			return "[出牌完成] 在 " + habReal + "[" + have + "] 打出 " + BirdZh(CardId) + "_" + CardId + ",花费 " + spend + (eggPaidReal > 0 ? (" " + eggPaidReal + "蛋") : "");
		}
		catch { return "[出牌完成] 在 " + TargetHab + "[?] 打出 " + BirdZh(CardId) + "_" + CardId + ",花费 ?" + (EggSteps > 0 ? (" " + EggSteps + "蛋") : ""); }
	}

	// 折扣窗（PlaySecondBirdInHabitatDiscountOr_Decision，沙雀类卡）：额外打一张时「可以少支付 1麦 或 1蛋」。
	// 两个 Toggle 互斥：默认选中其一；选中态读 m_IsOn，已选就跳过点击。
	private static string DiscountPrompt(nint dec)
	{
		string foodOn = "?", eggOn = "?";
		try
		{
			int off;
			if (FieldOffDeep(dec, "_useFoodDiscountToggle", out off)) { nint t = I(dec, off); if (Ok(t) && FieldOffDeep(t, "m_IsOn", out int o1)) foodOn = I(t, o1) != 0 ? "已选" : "未选"; }
			if (FieldOffDeep(dec, "_useEggDiscountToggle", out off)) { nint t = I(dec, off); if (Ok(t) && FieldOffDeep(t, "m_IsOn", out int o2)) eggOn = I(t, o2) != 0 ? "已选" : "未选"; }
		}
		catch { }
		var sb = new StringBuilder();
		sb.AppendLine("[需要你决定] " + BirdZh(CardId) + "_" + CardId + " 的能力:额外打出一张鸟类卡,你可以少支付 1麦 或 1蛋");
		sb.AppendLine("  当前:少付1麦=" + foodOn + ",少付1蛋=" + eggOn);
		sb.AppendLine("  少付 1麦: play_bird(discount=麦)");
		sb.AppendLine("  少付 1蛋: play_bird(discount=蛋)");
		sb.Append("  选完不点「继续」,直接进入正常打第二只的流程");
		return sb.ToString();
	}

	// 选中折扣 Toggle：已选中就跳过；否则 set_isOn(true)，无效再真实点击
	private static string ApplyDiscount(nint dec, int choice)
	{
		string lab = choice == 2 ? "少付1蛋" : "少付1麦";
		try
		{
			string fld = choice == 2 ? "_useEggDiscountToggle" : "_useFoodDiscountToggle";
			int off;
			if (!FieldOffDeep(dec, fld, out off)) return "读不到 " + fld;
			nint tg = I(dec, off);
			if (!Ok(tg)) return fld + " 为空";
			int io;
			if (FieldOffDeep(tg, "m_IsOn", out io) && I(tg, io) != 0) return lab + " 已是选中态,跳过点击";
			if (!NativeAlive(tg)) return fld + " 实例不可用";
			nint setOn = il2cpp_class_get_method_from_name(RP(tg), "set_isOn", 1);
			if (setOn != 0) il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e1);
			if (FieldOffDeep(tg, "m_IsOn", out io) && I(tg, io) != 0) return lab + " set_isOn(true) 生效";
			nint m = il2cpp_class_get_method_from_name(RP(tg), "OnPointerClick", 1);
			if (m == 0) return lab + " set_isOn 未生效且 Toggle 无 OnPointerClick";
			il2cpp_runtime_invoke(m, tg, new nint[1] { MakePointerEventData() }, out nint e2);
			if (FieldOffDeep(tg, "m_IsOn", out io) && I(tg, io) != 0) return lab + " OnPointerClick 生效";
			return lab + " 点击后仍未选中(exc=" + e2.ToString("X") + ")";
		}
		catch (Exception e) { return lab + " 异常 " + e.GetType().Name; }
	}

	// PlaySecondBirdInHabitat_Decision：列出可打的第二只，或自动跳过
	private static void HandleSecondBird()
	{
		long now = NowMs();
		var cand = new List<int>();
		nint me = MyPlayerObj();
		int[] hand = Ok(me) ? Ints(FP(me, "BirdCards")) : new int[0];
		foreach (int cid in hand)
		{
			if (cid == CardId) continue;   // 排除刚打出的那张（动画期间可能仍在手牌列表）
			var rec = GetCard(cid);
			if (rec == null) continue;
			if (!string.IsNullOrEmpty(TargetHab) && (rec.Habitats ?? "").IndexOf(TargetHab, StringComparison.Ordinal) < 0) continue;

			// 高亮 = 游戏判定“这张能打出”（读 SpriteOutline.IsShown）；不高亮的直接排除
			if (!CardHighlighted(cid)) continue;
			cand.Add(cid);
		}
		if (cand.Count == 0)
		{
			UiClickGo("NEXT");
			Entrypoint.AutoSkipPopup = true;
			Entrypoint.AutoSkipAt = now + 1000;   // 点继续后 1s 再点跳过   // 交给主 tick：弹窗一出现就点「跳过」
			Finish((DiscountNote.Length > 0 ? ("[折扣] " + DiscountNote + Environment.NewLine) : (DoneLineFirst() + Environment.NewLine)) + "[提示] " + BirdZh(CardId) + " 额外打出能力因资源不足,无法打出第二只,已自动跳过");
			return;
		}
		var sb = new StringBuilder();
		var cname = BirdZh(CardId) + "_" + CardId;
		sb.AppendLine(DiscountNote.Length > 0 ? ("[折扣] " + DiscountNote) : DoneLineFirst());
		sb.AppendLine("[需要你决定] 你打出的 " + BirdZh(CardId) + " 可在 " + (string.IsNullOrEmpty(TargetHab) ? "该栖息地" : TargetHab) + " 额外打出一张鸟类卡(照常支付费用)");
		int[] fc = FoodCountsLocal();
		string[] fn = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		var fsb = new StringBuilder();
		for (int i2 = 0; i2 < 6; i2++) if (fc[i2] > 0) fsb.Append(fc[i2]).Append(fn[i2]).Append(' ');
		sb.AppendLine("[资源剩余] " + (fsb.Length > 0 ? fsb.ToString().Trim() : "无食物") + " " + MyTotalEggs() + "蛋");
		sb.AppendLine("可打出:");
		foreach (int cid in cand)
		{
			var r = GetCard(cid);
			sb.AppendLine("  #" + cid + " " + BirdZh(cid) + " | 栖息地:" + r.Habitats + " | 费用:" + CostZh(r.Food) + " | 巢:" + r.Nest + " | 蛋容:" + r.Eggs + " | 分:" + r.Points + " | " + Entrypoint.PowerLinePub(cid));
		}
		sb.AppendLine("打出第二张: play_bird(card=<id>" + (string.IsNullOrEmpty(TargetHab) ? "" : ", habitat=" + TargetHab) + ")");
		sb.AppendLine("跳过该能力: play_bird(skip=true)");
		Finish(sb.ToString());   // 候选列表必须 Finish，否则窗口不结束 → 60s 超时
	}

	private static string HabLine(string hn, int cnt)
	{
		int cost = (cnt >= 0 && cnt < PlayCost.Length) ? PlayCost[cnt] : 0;
		int ti = hn == "森林" ? 0 : (hn == "草原" ? 1 : 2);
		var sb = new StringBuilder();
		sb.Append("[" + hn + NectarPart(ti) + " | 鸟:" + (cnt < 0 ? "?" : cnt.ToString()) + "/5 | 可放:c" + (cnt + 1) + " | 额外花费:" + cost + "蛋]");
		string[] tk = { "_hf", "_hg", "_hw" };
		nint me = MyPlayerObj();
		nint tr = Ok(me) ? FieldObj(me, tk[ti]) : 0;
		if (!Ok(tr)) return sb.ToString();
		foreach (nint b in Objs(FP(tr, "Birds")))
		{
			int id = BirdId(b);
			if (id <= 0) continue;
			int cur = ObscF(b, "eggs");
			int cap = GetCard(id).Eggs;
			sb.Append(" : [" + BirdZh(id) + "_" + id + " | 剩余蛋:" + cur + "/" + cap + "]");
		}
		return sb.ToString();
	}

	private static string HabitatBirdLines()
	{
		var sb = new StringBuilder();
		nint me = MyPlayerObj();
		string[] tk = { "_hf", "_hg", "_hw" };
		string[] hn = { "森林", "草原", "湿地" };
		for (int i = 0; i < 3; i++)
		{
			sb.Append("[" + hn[i] + "]");
			nint tr = Ok(me) ? FieldObj(me, tk[i]) : 0;
			if (!Ok(tr)) { sb.Append(" —"); continue; }
			foreach (nint b in Objs(FP(tr, "Birds")))
			{
				int id = BirdId(b);
				if (id <= 0) continue;
				int cur = ObscF(b, "eggs");
				int cap = GetCard(id).Eggs;
				sb.Append(" " + BirdZh(id) + "_" + id + " | 蛋:" + cur + "/" + cap);
			}
			sb.Append("  ");
		}
		return sb.ToString().Trim();
	}

	// 生成支付点击队列（非阻塞，每 tick 点一个）
	private static List<string> BuildPayQueue(string[] foods)
	{
		var map = new System.Collections.Generic.Dictionary<string, string> {
			{ "虫", "Invertebrate" }, { "麦", "Seed" }, { "果", "Fruit" },
			{ "鱼", "Fish" }, { "鼠", "Rodent" }, { "蜜", "Nectar" } };
		var q = new List<string> { "Change" };
		foreach (string raw in foods)
		{
			string f = (raw ?? "").Trim();
			string en;
			if (!map.TryGetValue(f, out en)) continue;
			q.Add("ButtonInPanel_" + en);
		}
		return q;
	}

	// 费用校验：指定食物优先；缺的用「2 个任意食物顶 1 个指定食物」补；任意食物段各吃 1 个
	private static bool CanAffordCard(int cardId, out string needTxt, out string haveTxt)
	{
		var rec = GetCard(cardId);
		string spec = rec.Food ?? "";
		int[] pool = FoodCountsLocal();
		string[] names = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		int wild = 0;
		var named = new List<string>();
		foreach (string segRaw in spec.Split('+'))
		{
			string seg = segRaw.Trim();
			if (seg.Length == 0 || seg == "无" || seg == "免费") continue;
			if (seg.Contains("任意") || seg == "全") { wild++; continue; }
			named.Add(seg);
		}
		bool ok = true;
		foreach (string seg in named)
		{
			int pick = -1;
			foreach (string altRaw in seg.Split('/'))
			{
				string alt = altRaw.Trim();
				int ix = Array.IndexOf(names, alt);
				if (ix >= 0 && pool[ix] > 0) { pick = ix; break; }
			}
			if (pick >= 0) { pool[pick]--; continue; }
			int used = 0;
			for (int i2 = 0; i2 < 6 && used < 2; i2++)
				while (pool[i2] > 0 && used < 2) { pool[i2]--; used++; }
			if (used < 2) { ok = false; break; }
		}
		if (ok)
		{
			for (int w = 0; w < wild; w++)
			{
				int pick = -1;
				for (int i3 = 0; i3 < 6; i3++) if (pool[i3] > 0) { pick = i3; break; }
				if (pick < 0) { ok = false; break; }
				pool[pick]--;
			}
		}
		var hs = new StringBuilder();
		int[] now0 = FoodCountsLocal();
		for (int i4 = 0; i4 < 6; i4++) if (now0[i4] > 0) hs.Append(now0[i4]).Append(names[i4]).Append(' ');
		needTxt = CostZh(spec);
		haveTxt = hs.Length > 0 ? hs.ToString().Trim() : "空";
		return ok;
	}

	private static string ResolveTargetHab(int cardId, string forced)
	{
		var rec = GetCard(cardId);
		var habs = new List<string>();
		if (rec.Habitats.IndexOf("森林") >= 0) habs.Add("森林");
		if (rec.Habitats.IndexOf("草原") >= 0) habs.Add("草原");
		if (rec.Habitats.IndexOf("湿地") >= 0) habs.Add("湿地");
		if (!string.IsNullOrEmpty(forced))
		{
			if (habs.Contains(forced)) return forced;
			return null;
		}
		string best = null; int bestN = int.MaxValue;
		foreach (var h in habs)
		{
			int n = BirdsInRow(h);
			if (n < 0) n = 0;
			if (n < bestN) { bestN = n; best = h; }
		}
		return best;
	}

	// 当前所在行。两个来源交叉验证：
	//   ① 栖息地按钮 m_Interactable==0（不可点=已选中）
	//   ② 右下角动作说明文字（获得食物/产下鸟蛋/抽取鸟类卡）
	// 以前只用 ①，读不到就回落到记忆值，导致“其实已经在森林却以为不在”→点当前行按钮→弹教学框。
	// 只在「卡还没打出去」时把这条提示当失败信号
	private static string HabPlayBlockedText()
	{
		try
		{
			nint cls = ClassAny("TMPro", "TextMeshProUGUI");
			if (cls == 0) return null;
			foreach (nint t in FindAllOf(cls))
			{
				if (!Ok(t) || !InHier(t)) continue;
				int off;
				if (!FieldOff(RP(t), "m_text", out off)) continue;
				string s = Str(P(t, off)) ?? "";
				if (s.IndexOf("不能在该栖息地打出", StringComparison.Ordinal) >= 0) return s.Replace("\n", " ").Trim();
			}
		}
		catch { }
		return null;
	}

	// 读“当前栖息地”的可靠信号：ActiveHabitat / MainCamera 的 localPosition.y
	// 实测：森林 701.53 / 草原 204.33 / 湿地 -298.43（相机：3.30 / -2.50 / -8.73）
	private static bool TryHabAnchorY(string goName, out float y)
	{
		y = 0f;
		try
		{
			nint trCls = ClassAny("UnityEngine", "Transform");
			if (trCls == 0) return false;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getGo = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			nint getLP = il2cpp_class_get_method_from_name(trCls, "get_localPosition", 0);
			if (getLP == 0) return false;
			foreach (nint t in FindAllOf(trCls))
			{
				if (!Ok(t)) continue;
				nint g = InvokeInstance0(getGo, t);
				if ((SafeName(getName, g) ?? "") != goName) continue;
				nint v = InvokeInstance0(getLP, t);
				if (!Ok(v)) continue;
				y = F(v, 12);   // Vector3: x@8, y@12, z@16
				return true;
			}
		}
		catch { }
		return false;
	}

	private static string MapHabByY(float y, float forestMid, float grassMid)
	{
		if (y > forestMid) return "森林";
		if (y > grassMid) return "草原";
		return "湿地";
	}

	private static string CurrentHabRow()
	{
		float y;
		if (TryHabAnchorY("ActiveHabitat", out y)) return MapHabByY(y, 452.9f, -47.05f);
		if (TryHabAnchorY("MainCamera", out y)) return MapHabByY(y, 0.40f, -5.62f);
		return null;
	}

	// 场景里存在同名影子卡（托盘/预览），点到它等于什么都没发生——本次「点了两下毫无反应」就是这个原因。
	// 打开「更改」并按指定食物各点一次（累加；点同一个=取消）。禁止过量：foods 必须恰好等于费用。

	internal static string ClickHandCardById(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "没有 BirdCardView 类";
			nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint best = 0; string bestName = "";
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !Ok(RP(c)) || !InHier(c) || !GoActive(c)) continue;
				nint cgo = getGoOf(c);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				nint tr = getTr != 0 ? InvokeInstance0(getTr, c) : 0;
				bool inHand = tr != 0 && AncestorNameContains(tr, "PlayerHand", 6);
				if (inHand) { best = c; bestName = nm; break; }
				if (best == 0) { best = c; bestName = nm; }
			}
			if (Ok(best)) return InvokeClick(best, bestName);
			return "手牌里没有 id=" + id;
		}
		catch (Exception ex) { return "异常 " + ex.GetType().Name; }
	}

	internal static string InvokeClick(nint c, string nm)
	{
		try
		{
			nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
			if (m == 0) return "无 OnPointerClick (" + nm + ")";
			il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
			return "click " + nm + " exc=" + e.ToString("X");
		}
		catch (Exception ex) { return "点击异常 " + ex.GetType().Name; }
	}

	private static string FindHandCardGo(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return null;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			string fallback = null;
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !Ok(RP(c)) || !InHier(c)) continue;
				nint cgo = getGoOf(c);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				// 优先手牌区；找不到时退回「任意位置的同名卡」（手牌层级名可能变化/动画中不在 PlayerHand 下）
				nint tr = getTr != 0 ? InvokeInstance0(getTr, c) : 0;
				if (tr != 0 && AncestorNameContains(tr, "PlayerHand", 6)) return nm;
				if (fallback == null) fallback = nm;
			}
			if (fallback != null) return fallback;
		}
		catch { }
		return null;
	}

// 付蛋候选：只列「有蛋的鸟」，带巢/蛋容/现有蛋
	// 付蛋：走 ChooseEggs_Panel.OnEggSelected(bird)，而不是点卡片（点卡片不登记）
	// 蛋操作统一：一律走 UiClickGo（真实 UI 点击，带射线检测）。
	// 实测：直接 invoke OnPointerClick / ChooseEggs_Panel.OnEggSelected 都不登记，只有 UiClickGo 生效。
	// 判断这张卡现在在「手牌区」还是「屏幕中间候选区」。
	// 手牌区：固定额度（要弃掉，点两次：选中→移入中间弃牌区）
	// 中间区：任意数量（点一次即选中，然后继续）
	internal static bool CardIsInHand(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return false;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			foreach (nint c2 in FindAllOf(cls))
			{
				if (!Ok(c2) || !Ok(RP(c2)) || !InHier(c2)) continue;
				nint cgo = getGoOf(c2);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				nint tr = getTr != 0 ? InvokeInstance0(getTr, c2) : 0;
				if (tr != 0 && AncestorNameContains(tr, "PlayerHand", 6)) return true;
				return false;
			}
		}
		catch { }
		return false;
	}

	// 读某张鸟卡的 Toggle 是否已选中（付蛋点击是否生效）
	private static bool EggToggleOn(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return false;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				nint cgo = getGoOf(c);
				string nm = Ok(cgo) ? (SafeName(getName, cgo) ?? "") : "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				nint togCls = ClassAny("UnityEngine.UI", "Toggle");
				if (togCls == 0) return false;
				nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(togCls));
				nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentInChildren", 1);
				if (gic == 0) return false;
				nint tg = il2cpp_runtime_invoke(gic, cgo, new nint[1] { typeT }, out nint e0);
				if (e0 != 0 || !Ok(tg)) return false;
				int io;
				if (FieldOffDeep(tg, "m_IsOn", out io)) return I(tg, io) != 0;
				return false;
			}
			return false;
		}
		catch { return false; }
	}

	// 付蛋点击：优先点鸟卡上的「蛋槽」子对象（实测这里点卡片 Toggle 不登记），失败再点卡片本体
	private static string PayEggClick(int id)
	{
		string cardGo = null;
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "无 BirdCardView";
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				nint cgo = getGoOf(c);
				string nm = Ok(cgo) ? (SafeName(getName, cgo) ?? "") : "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				cardGo = nm; break;
			}
		}
		catch { }
		if (cardGo == null) return "没找到卡片 id=" + id;
		// ① 蛋槽：卡片子对象里名字含 Egg 的最深一个（Egg/EggSlot/EggIcon…）
		try
		{
			nint trCls = ClassAny("UnityEngine", "Transform");
			nint getName2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			var found = new List<string>();
			foreach (nint t in FindAllOf(trCls))
			{
				if (!Ok(t) || !InHier(t)) continue;
				nint go = getGoOf2(t);
				if (!Ok(go)) continue;
				string nm = SafeName(getName2, go) ?? "";
				if (nm.IndexOf("Egg", StringComparison.OrdinalIgnoreCase) < 0) continue;
				if (!AncestorNameContains(t, cardGo, 3)) continue;
				found.Add(nm);
			}
			if (found.Count > 0)
			{
				string r0 = UiClickGo(found[found.Count - 1]);
				return "eggslot " + found[found.Count - 1] + " → " + r0;
			}
		}
		catch { }
		// ② 回退：点卡片本体（旧版实测可登记）
		return "card " + UiClickGo(cardGo);
	}

	internal static string ClickBirdCardUi(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "无 BirdCardView";
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			string bestGo = null;
			foreach (nint c2 in FindAllOf(cls))
			{
				if (!Ok(c2) || !Ok(RP(c2)) || !InHier(c2)) continue;
				nint cgo = getGoOf(c2);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				bestGo = nm; break;
			}
			if (bestGo == null) return "没找到卡片 id=" + id;
			string r = UiClickGo(bestGo) ?? "";
			return "clickgo " + bestGo + " -> " + r.Replace(Environment.NewLine, " ");
		}
		catch (Exception ex) { return "点击异常 " + ex.GetType().Name; }
	}


	// 有蛋可付的鸟 id（按 森林→草原→湿地 顺序）
	internal static List<int> EggDonorIds()
	{
		var ids = new List<int>();
		try
		{
			nint me = MyPlayerObj();
			string[] tk = { "_hf", "_hg", "_hw" };
			for (int i = 0; i < 3; i++)
			{
				nint tr = Ok(me) ? FieldObj(me, tk[i]) : 0;
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
				{
					int id = BirdId(b);
					if (id <= 0) continue;
					if (ObscF(b, "eggs") > 0 && !ids.Contains(id)) ids.Add(id);
				}
			}
		}
		catch { }
		return ids;
	}

	internal static string EggDonorLines()
	{
		var sb = new StringBuilder();
		nint me = MyPlayerObj();
		string[] tk = { "_hf", "_hg", "_hw" };
		string[] hn = { "森林", "草原", "湿地" };
		bool any = false;
		for (int i = 0; i < 3; i++)
		{
			nint tr = Ok(me) ? FieldObj(me, tk[i]) : 0;
			if (!Ok(tr)) continue;
			foreach (nint b in Objs(FP(tr, "Birds")))
			{
				int id = BirdId(b);
				if (id <= 0) continue;
				int cur = ObscF(b, "eggs");
				if (cur <= 0) continue;
				var rec = GetCard(id);
				string nest = rec.Nest; if (nest == "任意") nest = "星形";
				sb.AppendLine("  [" + BirdZh(id) + "_" + id + " | 鸟巢:" + nest + " | 蛋容:" + rec.Eggs + " | 现有蛋:" + cur + "]  " + hn[i]);
				any = true;
			}
		}
		return any ? sb.ToString().TrimEnd() : "  （没有可付蛋的鸟）";
	}

	// 鸟所在栖息地行（0 森林 / 1 草原 / 2 湿地 / -1 未找到）
	// 我方总蛋数（三行鸟卡 eggs 之和）
	private static int MyTotalEggs()
	{
		try
		{
			nint me = MyPlayerObj();
			int n = 0;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint tr = Ok(me) ? FieldObj(me, tk) : 0;
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds"))) n += ObscF(b, "eggs");
			}
			return n;
		}
		catch { return 0; }
	}

	// 手牌是否高亮（= 游戏判定这张能打出）：读卡片上 SpriteOutline 的 <IsShown>k__BackingField。
	// 只用 GetComponentsInChildren（与 TextsOfGoAny 同款，实测安全）；严禁 GetChild / GetComponent（会 AV 崩游戏）。
	private static bool CardHighlighted(int id)
	{
		return ScanHighlight(id);
	}

	private static bool ScanHighlight(int id)
	{
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return false;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint mbCls = ClassAny("UnityEngine", "MonoBehaviour");
			if (mbCls == 0) return false;
			nint typeObj = il2cpp_type_get_object(il2cpp_class_get_type(mbCls));
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
			if (m == 0) return false;
			foreach (nint v in FindAllOf(cls))
			{
				if (!Ok(v) || !InHier(v)) continue;
				nint go = getGoOf(v);
				if (!Ok(go) || !NativeAlive(go)) continue;
				string nm = SafeName(getName, go) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				nint tr = InvokeInstance0(compTr, v);   // 只认手牌区那一份
				if (!Ok(tr) || !AncestorNameContains(tr, "PlayerHand", 6)) continue;
				nint arr = il2cpp_runtime_invoke(m, go, new nint[2] { typeObj, BoxInt(1) }, out nint ex);
				if (ex != 0 || !Ok(arr)) continue;
				int n = I(arr, 12);
				for (int i = 0; i < n; i++)
				{
					nint comp = Marshal.ReadInt32(arr.ToInt32() + 16 + i * 4);
					if (!Ok(comp)) continue;
					string cn = SafeClassName(RP(comp)) ?? "";
					if (cn.IndexOf("SpriteOutline", StringComparison.Ordinal) < 0) continue;
					int off;
					if (FieldOffDeep(comp, "<IsShown>k__BackingField", out off) && I(comp, off) != 0) return true;
				}
				return false;
			}
			return false;
		}
		catch { return false; }
	}
	private static int BirdTrackOf(int birdId)
	{
		try
		{
			nint me = MyPlayerObj();
			string[] tk = { "_hf", "_hg", "_hw" };
			for (int i = 0; i < 3; i++)
			{
				nint tr = Ok(me) ? FieldObj(me, tk[i]) : 0;
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
					if (BirdId(b) == birdId) return i;
			}
		}
		catch { }
		return -1;
	}

	private static int PickBirdWithEgg()
	{
		nint me = MyPlayerObj();
		if (!Ok(me)) return -1;
		foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
		{
			nint track = FieldObj(me, tk);
			if (!Ok(track)) continue;
			foreach (nint b in Objs(FP(track, "Birds")))
			{
				try
				{
					if (!Ok(b) || !Ok(RP(b))) continue;
					int id = BirdId(b);
					if (id > 0 && ObscF(b, "eggs") > 0) return id;
				}
				catch { }
			}
		}
		return -1;
	}



	// 只负责「切行 → 选中 → 点卡」，NEXT 全部交给状态机
	private static bool QueuePlaySteps(int cardId, string target, bool needSwitch, out string msg)
	{
		string go = FindHandCardGo(cardId);
		if (string.IsNullOrEmpty(go)) { msg = "手牌里没有 " + cardId; return false; }
		var steps = new List<string>();
		// 【实测口径】切行 → 点手牌第 1 次（放大选中）→ 点手牌第 2 次（打出）。
		// 只有确认不在目标行才点行按钮：点当前行会弹「点击…来激活这块栖息地」教学框，挡掉后续点击
		// 顺序由调用方保证：需要切行时，Phase 0 已经点过一次行按钮（只点一次），这里只负责等动画 + 点卡两次。
		// 点当前行按钮会弹「点击…来激活这块栖息地」教学框，所以行按钮绝不重试。
					SwitchRetries = 0; HintWaitUntil = 0;
		if (QueuedOnce) { msg = "点卡队列已经入队过,拒绝重复入队（防止多打一串点击）"; return false; }
		QueuedOnce = true;
		steps.Add("wait:1200");          // 切行/选中动画
		steps.Add("handcard:" + cardId);
		steps.Add("wait:1000");
		steps.Add("handcard:" + cardId);
		steps.Add("wait:1000");
		EnqueueFlow(steps);
		msg = "入队 " + steps.Count + " 步 needSwitch=" + needSwitch + " go=" + go;
		return true;
	}


	// ============================================================================================
	// Settle.Tick：能力链结算主循环（每一步由 FlowQueue 之外的自有节拍驱动，NextStep 控制间隔）。
	// 结构（改动时保持这个顺序，越靠前优先级越高）：
	// 1. 终止判定：无决策 / 回到 ChooseAction / WaitForOtherPlayer(按空格收尾) → 结束
	// 2. 棕色链：读本栖息地可激活的棕色能力队列，逐个推进
	// 3. WaitNextCls 命中 → Commit()（面板方法 → AcceptButton → NEXT）
	// 4. 就绪门禁 IsReadyForInput（finished=True 直接放行）
	// 5. 预算 / 指纹停滞检测（同一类名 + 同一指纹连续 3 次 → 停下并导出 trace）
	// 6. 死循环护栏：跳过弹窗只在 NeedSkipPopup 时处理一次；抽牌窗最多试 2 次就停
	// 7. 决策派发：按「类名字符串 + 字段特征」的 if 链从上到下匹配，命中即 return
	// ============================================================================================
	internal static void Tick()
	{
		long now = NowMs();
		if (SecondSkipPending && now >= SecondSkipAt)
		{
			if (SkipPopupVisible())
			{
				SecondSkipPending = false;
				SkipPower(true);
				Finish((DiscountNote.Length > 0 ? ("[折扣] " + DiscountNote + Environment.NewLine) : (DoneLineFirst() + Environment.NewLine)) + "[提示] " + BirdZh(CardId) + " 额外打出能力因资源不足,无法打出第二只,已自动跳过");
				return;
			}
			if (++SecondSkipTries >= 3)
			{
				SecondSkipPending = false;
				Finish(DoneLineFirst() + Environment.NewLine + "[提示] " + BirdZh(CardId) + " 额外打出能力因资源不足,未出现跳过确认窗");
				return;
			}
			SecondSkipAt = now + 1000;   // 弹窗还没出现，1s 后再看
			return;
		}
		// 自动跳过第二只鸟：等确认窗出现后点「跳过」（分帧，不阻塞主线程）
		if (now < NextStep) return;
		if (Deadline > 0 && now > Deadline)
		{
			try { System.IO.File.AppendAllText(@"E:\\p0\\DoorstopProbe\\playtrace.log", "=== timeout Phase=" + Phase + " ===\r\n" + Trace.ToString() + "\r\n"); } catch { }
			Finish("[出牌_err]: 超时（Phase=" + Phase + ",超过时限）" + Environment.NewLine + "trace:" + Environment.NewLine + Trace.ToString());
			return;
		}
		try
		{
switch (Phase)
			{
				case 95:   // 只选折扣（play_bird(discount=麦|蛋)）：不开新的出牌流程
				{
					nint d95 = CurrentDecision();
					string c95 = Ok(d95) ? (SafeClassName(RP(d95)) ?? "") : "";
					if (c95.IndexOf("Discount", StringComparison.Ordinal) < 0)
					{
						Finish("[提示] 当前没有折扣窗口（当前=" + (c95.Length == 0 ? "无决策" : c95) + "）,无需选择折扣");
						return;
					}
					string r95 = ApplyDiscount(d95, DiscountChoice);
					DiscountApplied = true; DiscountNote = r95;
					Trace.AppendLine("[折扣] " + r95);
					Phase = 94; NextStep = now + 900;
					return;
				}
				case 94:   // 折扣已定 → 列第二只鸟候选（与 Phase 1 同一套逻辑）
				{
					nint d94 = CurrentDecision();
					string c94 = Ok(d94) ? (SafeClassName(RP(d94)) ?? "") : "";
					if (c94.IndexOf("Discount", StringComparison.Ordinal) >= 0 && !DiscountApplied)
					{
						if (DiscountChoice == 0) { Finish(DiscountPrompt(d94)); return; }
						string r94 = ApplyDiscount(d94, DiscountChoice);
						DiscountApplied = true; DiscountNote = r94;
						Trace.AppendLine("[折扣] " + r94);
						NextStep = now + 900;
						return;
					}
					HandleSecondBird();
					return;
				}
				case 0:
				{
					nint act0 = CurrentDecision();
					string cn0p = Ok(act0) ? (SafeClassName(RP(act0)) ?? "") : "";
					// 【只在完全没有决策时】才怀疑是「食物不足」弹窗挡住界面；
					// 有 ChooseAction 时绝不点任何东西（点了会直接执行当前栖息地动作）。

					nint act = CurrentDecision();
					string cn = Ok(act) ? (SafeClassName(RP(act)) ?? "") : "";
					// 【能力内出牌】PlaySecondBirdInHabitat_Decision = 在刚才那行再打一张鸟卡（照常付费）。
					// 决策不是 ChooseAction，但后续点卡/付食物/付蛋的流程完全一样，所以放行。
					bool nestedSecond = IsSecondBirdDecision(cn);
					nint me = MyPlayerObj();
					HandBefore = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
					string forced = "";
					int bar = Spec.IndexOf('|');
					if (bar >= 0 && bar + 1 < Spec.Length) forced = Spec.Substring(bar + 1).Trim();
					if (nestedSecond && forced.Length == 0) forced = string.IsNullOrEmpty(LastPlayHab) ? (CurrentHab ?? "") : LastPlayHab;
					WasNestedSecond = nestedSecond;
					// 能力内出牌时若还挂着折扣窗，先把折扣选好（已选过就不再动）
					if (nestedSecond && cn.IndexOf("DiscountOr", StringComparison.Ordinal) >= 0 && !DiscountApplied)
					{
						if (DiscountChoice == 0) { Finish(DiscountPrompt(act)); return; }
						DiscountNote = ApplyDiscount(act, DiscountChoice);
						Trace.AppendLine("[折扣] " + DiscountNote);
						DiscountApplied = true;
						NextStep = now + 900;
						return;
					}
					try { FoodSnapBefore = FoodCountsLocal(); } catch { FoodSnapBefore = null; }   // 能力限定行 = 刚才打出触发鸟的那一行
					TargetHab = ResolveTargetHab(CardId, forced);
					if (string.IsNullOrEmpty(TargetHab))
					{
						Finish("[出牌_err]: 这张卡没有可用栖息地或指定行不合法（" + Spec + "）,检查 habitat 参数");
						return;
					}
					BirdsBefore = BirdsInRow(TargetHab);
					LastPlayHab = TargetHab;
					// 【修正】优先用栖息地按钮状态（m_Interactable==0 = 已选中），读不到才退回动作说明文字。
					// 已经在目标行时绝不再点按钮——重复点击会弹「点击按钮激活这块栖息地」教学弹窗并卡住后续操作。
					// 判定顺序：按钮状态 → 上次记录的行 → 动作说明文字 → 未知
					// 以现场按钮状态为准（habread 验证过它读得对）；记忆值只在读不到时兜底
					string cur = CurrentHabRow();   // 只用按钮态；读不到就是 null（禁止退回 HUD 残留/记忆值）
					// 【禁止盲点】行读不到就不猜（用户口径：点当前行会弹教学框）
					CurrentHab = cur;
					bool needSwitch = cur == null || cur != TargetHab;   // 行已知按比较；未知也点一次（幂等）
					if (nestedSecond) { needSwitch = false; Trace.AppendLine("    → 能力内的第二张鸟: 栖息地由能力指定（" + TargetHab + "）,不点行按钮"); }
					Trace.AppendLine("playcard " + Spec + " 手牌=" + HandBefore + " 目标=" + TargetHab + " 当前=" + (cur ?? "未知") + " 该切行=" + needSwitch + " 行内鸟=" + BirdsBefore);
					// 行判定留证：三个行按钮的 m_Interactable(0=已选中) 和 HUD 文字各是什么，出错时一眼看出哪个来源骗人
					try
					{
						var rb = new StringBuilder();
						nint mc = ClassAny("", "MCButton");
						nint gn = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
						string[] rn = { "ButtonForest", "ButtonGrass", "ButtonWetland" };
						if (mc != 0)
						{
							foreach (nint bb in FindAllOf(mc))
							{
								if (!Ok(bb) || !InHier(bb)) continue;
								nint bgo = getGoOf(bb);
								string bnm = Ok(bgo) ? (SafeName(gn, bgo) ?? "") : "";
								if (Array.IndexOf(rn, bnm) < 0) continue;
								int io2;
								rb.Append(bnm.Replace("Button", "") + "=" + (FieldOffDeep(bb, "m_Interactable", out io2) ? I(bb, io2) : -1) + " ");
							}
						}
						int dhh = DetectHab();
						Trace.AppendLine("    行判定: 按钮 " + rb.ToString().Trim() + " | HUD=" + (dhh == 0 ? "森林" : (dhh == 1 ? "草原" : (dhh == 2 ? "湿地" : "无"))) + " → cur=" + (cur ?? "未知"));
					}
					catch { }
					// 【前置校验】食物不足直接拒绝，避免进了面板一直等（实测会卡 25s）
					// 食物够不够只做记录，不拦截：是否可支付由面板「继续」按钮决定
					{
						string needTxt2, haveTxt2;
						AffordOk = CanAffordCard(CardId, out needTxt2, out haveTxt2);
						NeedTxt = needTxt2; HaveTxt = haveTxt2;
					}
					// 以前这里直接点卡：卡如果能放进当前行（多栖息地卡），游戏不会拒绝，
					// 结果鸟被放进错误的行（实测 西丛鸦 森林/草原 → 落进了草原）。
					// 【用户口径】切行只点【一次】：切行按钮点第二次会命中“当前行”→ 弹「激活这块栖息地」教学框。
					// 正确顺序：点一次切行 → 等动画 → 点两次手牌 → 后续付食物/蛋。
					// 当前行读不准时【不点行按钮】：误点“当前行”会弹教学框，比多点一格更糟。
					// 这种情况直接报出来，让模型改用 play_bird(card=…, habitat=…) 明确指定或先人工确认行列。
					if (needSwitch)
					{
						string rowGo2 = TargetHab == "森林" ? "ButtonForest" : (TargetHab == "草原" ? "ButtonGrass" : "ButtonWetland");
						UiClickGo(rowGo2);
						string tD0 = TutorialDismissed ? "" : DismissHabTutorial();
						TutorialDismissed = true;
						Trace.AppendLine("切行 → " + rowGo2 + "（目标=" + TargetHab + " 当前=" + (cur ?? "未知") + ",只点一次）" + tD0);
					}
					string qmsg;
					if (!QueuePlaySteps(CardId, TargetHab, needSwitch, out qmsg))
					{
						Finish("[出牌_err]: " + qmsg + ",检查手牌与栖息地后重试");
						return;
					}
					Trace.AppendLine(qmsg);
					Phase = 1; NextStep = now + Math.Max(300, 1000);
					return;
				}
				case 90:
				{
					var sb = new StringBuilder();
					try
					{
						nint me = MyPlayerObj();
						int[] hand = Ok(me) ? Ints(FP(me, "BirdCards")) : new int[0];
						int[] fc = FoodCountsLocal();
						string[] fn0 = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
						var fsb0 = new StringBuilder();
						for (int i0 = 0; i0 < 6; i0++) if (fc[i0] > 0) fsb0.Append(fc[i0]).Append(fn0[i0]).Append(' ');
						string foodTxt = (fsb0.Length > 0 ? fsb0.ToString().Trim() : "空");
						sb.AppendLine("[出牌] 手牌:" + hand.Length + " | 食物:" + foodTxt);
						string curRow = CurrentHabRow();
						for (int i = 0; i < 3; i++)
						{
							string hn = i == 0 ? "森林" : (i == 1 ? "草原" : "湿地");
							int cnt = BirdsInRow(hn);
							sb.AppendLine(HabLine(hn, cnt));
						}
						// 栖息地鸟类信息（照搬下蛋口径，只留 鸟名_id | 剩余蛋量）
						sb.AppendLine("  手牌: ");
						foreach (int cid in hand)
						{
							var rec = GetCard(cid);
							sb.AppendLine("    #" + cid + " " + BirdZh(cid) + " | 栖息地:" + rec.Habitats + " | 费用:" + CostZh(rec.Food) + " | 巢:" + rec.Nest + " | 蛋容:" + rec.Eggs + " | 分:" + rec.Points + " | " + Entrypoint.PowerLinePub(cid));
						}
					}
					catch (Exception ex90) { sb.AppendLine("异常: " + ex90.Message); }
						sb.AppendLine(HasOceania()
							? "[食物规则] 蜜可以代替任何一种指定食物,2个任意非指定食物自由组合可以顶替1个指定食物,优先考虑不填参使用系统默认花费,怕系统自动花费你想保留的食物时,可以考虑填参指定食物花费,填参顺序优先级:蜜>指定食物>任意食物>2顶1拼凑的食物"
							: "[食物规则] 2个任意非指定食物自由组合可以顶替1个指定食物,优先考虑不填参使用系统默认花费,怕系统自动花费你想保留的食物时,可以考虑填参指定食物花费,填参顺序优先级:指定食物>任意食物>2顶1拼凑的食物");
						sb.AppendLine("[填参格式] play_bird(card=<想打的鸟类卡id> | habitat=指定的栖息地(可选) | foods=[\"食物名\"] (可选) | eggs=[<付蛋的鸟类卡id>...] (可选))");
						sb.AppendLine("[填参示例] play_bird(card=49, habitat=湿地, foods=[\"鱼,鱼,虫,麦\"], eggs=[115,20])");
					Finish(sb.ToString());
					return;
				}
				case 1:
				{
					// 出牌后可能先弹「支付一个鸟蛋」面板：此时队列里剩下的「点继续 / 点卡」永远等不到，
					// 不清理就会一直等到超时（实测 90s 超时、卡在 EggsPaymentStateController）。
					// 只按结构判定「已进入付蛋状态」：决策是 PlayBird 且带 ChooseEggsPanel 字段。
					try
					{
						nint dEgg = CurrentDecision();
						bool eggPanel = false;
						if (Ok(dEgg) && (SafeClassName(RP(dEgg)) ?? "").IndexOf("PlayBird", StringComparison.Ordinal) >= 0)
						{
							nint stE = Settle.CurrentPlayBirdStatePublic(dEgg);
							string stE2 = Ok(stE) ? (SafeClassName(RP(stE)) ?? "") : "";
							eggPanel = stE2.IndexOf("EggsPayment", StringComparison.Ordinal) >= 0;
						}
						if (FlowQueue.Count > 0 && eggPanel)
						{
							int drop = FlowQueue.Count;
							FlowQueue.Clear();
							Trace.AppendLine("已进入付蛋状态,丢弃队列里剩余 " + drop + " 步");
						}
					}
					catch { }
// 队列没跑完就等（失败立即报）
					if (FlowQueue.Count > 0 || FlowHold != null)
					{
						if (!string.IsNullOrEmpty(FlowAbortMsg) && !AbortReported) { AbortReported = true; Finish("出牌流程中止: " + FlowAbortMsg); return; }
						// 切行时如果点到了「当前行」的按钮，游戏会弹「点击…来激活这块栖息地」教学框，
						// 它会把后续点卡全部吃掉 —— 发现就点 ButtonGotIt 关掉，然后继续。
						if (!TutorialDismissed && HabTutorialUp())
						{
							TutorialDismissed = true;
							string dt = DismissHabTutorial();
							Trace.AppendLine("    → " + dt);
							NextStep = now + Math.Max(600, 1000);
							return;
						}
						NextStep = now + Math.Max(QueuePollMs, 1000);
						return;
					}
					if (!string.IsNullOrEmpty(FlowAbortMsg) && !AbortReported) { AbortReported = true; Finish("出牌流程中止: " + FlowAbortMsg); return; }

					var texts = CollectPromptTexts();
					// 付蛋文案不固定：可能「支付一个鸟蛋 / 支付两个鸟蛋 / 在…中产下鸟蛋」，
						// 一律按「同时出现 支付|产下 和 鸟蛋」判定，不再枚举具体字面。
						// 结构化优先：PlayBird 决策 + ChooseEggsPanel 非空 = 正在付蛋
						// 付蛋判定只看状态机：当前 PlayBird 子状态是 EggsPayment 才算，
						// 界面文字会被残留 HUD 命中，导致「还在确认食物」时就误报要付蛋。
											bool bonusWin = TextListContains(texts, "选出1") || TextListContains(texts, "选择1张卡");
					bool remain = TextListContains(texts, "仍然可以");
					bool hasSkip = TextListContains(texts, "跳过");
					nint d = CurrentDecision();
					string cls = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
					nint me2 = MyPlayerObj();
					int handNow = Ok(me2) ? Ints(FP(me2, "BirdCards")).Length : -1;
					Trace.AppendLine("[拍] cls=" + (cls.Length == 0 ? "无" : cls) + " FoodPaid=" + FoodPaid + " hand=" + handNow + "/" + HandBefore);
					bool handDown = HandBefore >= 0 && handNow >= 0 && handNow < HandBefore;
					// 【付蛋需求·数据为准】PlayBirdData.BirdPayment.EggsCost / EggPay.Count。
					// 旧写法看 _currentState 类名是否含 EggsPayment —— 实测这个子状态读不到（dump 为 ?），
					// 于是「要付蛋」永远判不出来，第二次出牌（森林第 2 格=1 蛋）就死死卡在付蛋窗前。
					int eggCostD = -1, eggPaidD = -1;
					bool eggData = Ok(d) && ReadBirdPayment(d, out eggCostD, out eggPaidD);
					int birdsNow = BirdsBefore >= 0 ? BirdsBefore : BirdsInRow(TargetHab);   // 必须是放下之前的鸟数，放下之后再数会多一只
					int slotNeed = (birdsNow >= 0 && birdsNow < PlayCost.Length) ? PlayCost[birdsNow] : 2;
					int eggNeed = slotNeed;   // 槽位表为准：实测刚付完食物时 EggsCost 还是 0，要等进入付蛋阶段才填
					if (DiscountApplied && DiscountChoice == 2 && eggNeed > 0) eggNeed--;   // 少付1蛋（折扣窗里选的）
					if (eggData && eggCostD > eggNeed) eggNeed = eggCostD;   // 数据更大时以数据为准（打折/免蛋卡）
					int eggPaidNow = (eggData && eggPaidD >= 0) ? eggPaidD : EggSteps;
					bool payEgg = FoodPaid && !handDown && eggNeed > eggPaidNow;
					if (eggNeed != LastEggNeed || eggPaidNow != LastEggPaid)
					{
						LastEggNeed = eggNeed; LastEggPaid = eggPaidNow;
						Trace.AppendLine("付蛋判定: 数据=" + (eggData ? "有" : "无") + " 应付=" + eggNeed + "(槽位算" + slotNeed + ") 已付=" + eggPaidNow + " 点过=" + EggSteps + (payEgg ? " → 开始付蛋" : ""));
					}


					// 「跳过/不跳过」弹窗：这类是能力收益确认，一律选「不跳过」
					{
						var skT = FindPromptText("你还可以从牌堆中抽取");
						if (skT != null)
						{
							Trace.AppendLine("    → 跳过弹窗,点「不跳过」");
							try { UiClickEx("不跳过"); } catch { }
							NextStep = now + 1200;
							return;
						}
					}
					if (remain && hasSkip && !SkipAsked)
					{
						SkipAsked = true;
						Finish("[需要你决定]出现「仍然可以」弹窗（可继续或跳过）。"
							+ Environment.NewLine + "  A) 跳过 → 手动点「跳过」后重试"
							+ Environment.NewLine + "  B) 继续 → 手动点「不跳过」后重试");
						return;
					}

					// 第二只鸟能力：由 play_bird 自己处理（不再交给 settle）
					if (IsSecondBirdDecision(cls))
					{
						Trace.AppendLine("[第二只鸟] 进入分支 SecondBirdAt=" + SecondBirdAt + " handled=" + SecondHandled);
						if (SecondBirdAt == 0) { SecondBirdAt = now + 1000; NextStep = now + 300; return; }
						if (SecondHandled) { NextStep = now + 500; return; }   // 已处理过，等 Finish 生效
						SecondHandled = true;
						// 折扣窗（PlaySecondBirdInHabitatDiscountOr）：先定折扣，再列候选
						if (cls.IndexOf("DiscountOr", StringComparison.Ordinal) >= 0 && !DiscountApplied)
						{
							if (DiscountChoice == 0) { Finish(DoneLineFirst() + Environment.NewLine + DiscountPrompt(d)); return; }
							string rD = ApplyDiscount(d, DiscountChoice);
							DiscountApplied = true; DiscountNote = rD;
							Trace.AppendLine("[折扣] " + rD);
							SecondHandled = false; SecondBirdAt = now + 900; NextStep = now + 400;
							return;
						}
						HandleSecondBird();
						return;
						try { HandleSecondBird(); } catch (Exception exSB) { Trace.AppendLine("[第二只鸟] 异常 " + exSB.GetType().Name + ": " + exSB.Message); Finish("[出牌_err]: 第二只鸟处理异常 " + exSB.GetType().Name); }
					}

					// 打出时能力窗口：本工具不再处理，交给 ability_settle
					if ((bonusWin || (cls.Length > 0 && cls.IndexOf("ChooseAction", StringComparison.Ordinal) < 0
						&& cls.IndexOf("PlayBird", StringComparison.Ordinal) < 0
						&& cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) < 0)) && !payEgg)
					{
						Trace.AppendLine("检测到能力/其它决策窗口 " + cls + ",交给 ability_settle");
						Finish("出牌后出现决策窗口,交给 ability_settle 处理（当前=" + (cls.Length == 0 ? "?" : cls) + "）");
						return;
					}

					// 【已删除的“重试切行”】旧代码在这里再点一次行按钮 → 弹「点击…激活这块栖息地」教学框，
// 并把「点卡两次」整队又入队一遍（events.log 实测：14:01 那局 handcard:146 被点了 4 次、
// ButtonWetland 被点了 2 次，教学框连点 5 次）。
// 依据：这条「不能在该栖息地打出」文本会残留在屏幕上，卡片第一次点击（选中/放大）时它也可能在，
// 拿它当“还没打出去”的证据必然误判。切行只在 Phase 0 做一次，这里只记录、绝不点任何按钮。
					// 切行验证：卡没打出去 + 出现「不能在该栖息地打出」→ 等提示消失后重切行（最多 2 次）
					if (!handDown && !payEgg)
					{
						string blocked = HabPlayBlockedText();
						if (blocked != null && HintWaitUntil == 0)
						{
							try { string cw = UiClickGo("ClosePanel"); Trace.AppendLine("    → 尝试关闭警告弹窗 ClosePanel: " + (cw ?? "")); } catch { }
							HintWaitUntil = now + 2500;
							Trace.AppendLine("    → 检测到提示「" + blocked + "」: 等它消失后重切行");
							NextStep = now + 400;
							return;
						}
						if (HintWaitUntil > 0)
						{
							if (blocked != null && now < HintWaitUntil) { NextStep = now + 300; return; }
							if (SwitchRetries >= 2) { Finish("[出牌_err]: 反复出现不能在该栖息地打出,切行未生效,可以先 get_state 确认当前行后重试"); return; }
							SwitchRetries++;
							HintWaitUntil = 0;
							string rowGo3 = TargetHab == "森林" ? "ButtonForest" : (TargetHab == "草原" ? "ButtonGrass" : "ButtonWetland");
							UiClickGo(rowGo3);
							Trace.AppendLine("    → 重试切行 → " + rowGo3 + "（第" + SwitchRetries + "次）");
							string qm3;
							if (!QueuePlaySteps(CardId, TargetHab, true, out qm3)) { Finish("出牌: " + qm3); return; }
							Trace.AppendLine(qm3);
							NextStep = now + 1200;
							return;
						}
					}
					if (payEgg)
					{
						int needEgg = eggNeed;   // 下游文案用
						int birds = birdsNow;
						// 够不够以「游戏数据已付数」优先，工具点击次数只作兜底（点完要等「继续」才入账）
						bool eggsEnough = (eggPaidNow >= eggNeed) || (EggSteps >= eggNeed);
						if (eggsEnough)
						{
							bool inPayPanel = cls.IndexOf("PlayBird", StringComparison.Ordinal) >= 0;
							if (inPayPanel && EggNextTries < 3)
							{
								if (HabPlayBlockedText() != null) { Trace.AppendLine("    → 提示还在,暂不点 NEXT"); NextStep = now + 400; return; }
								UiClickGo("NEXT");
								EggNextTries++;
								Trace.AppendLine("付蛋继续 " + EggNextTries + "/3（游戏已付" + eggPaidNow + ",工具点过" + EggSteps + ",需要" + needEgg + "）");
								NextStep = now + 1500;
								return;
							}
							if (inPayPanel)
							{
								Finish("[出牌_err]: 付蛋点了 3 次继续仍未生效（应付" + needEgg + ",游戏已付" + eggPaidNow + ",工具点过" + EggSteps + "）,可能是蛋槽点击未命中,请手动确认");
								return;
							}
							
							NextStep = now + Math.Max(StepMs, 1000);
							return;
						}
						if (EggFail >= 3) { Finish("[出牌_err]: 付蛋失败（连续 3 次点击未登记）,窗口=" + cls + ",检查场上是否有可点的高亮鸟"); return; }
						// 还没指定用哪只鸟付蛋 → 列出候选，交回模型填参
						// 没指定用哪只鸟付蛋：只有一只鸟有蛋时直接用它（必付花费，不打断模型）；多只才交回模型选
						if (EggPicks == null || EggPicks.Length == 0)
						{
							var donors = EggDonorIds();
							if (donors.Count == 1)
							{
								EggPicks = new int[] { donors[0] };
								Trace.AppendLine("付蛋: 只有 " + donors[0] + " 一只有蛋,自动用它");
							}
							else
							{
	Finish("[需要你决定]打出这只鸟需要支付 " + needEgg + " 颗蛋（" + TargetHab + " 第 " + (birds + 1) + " 格）。"
	+ Environment.NewLine + "可选（有蛋的鸟）: " + Environment.NewLine + EggDonorLines()
	+ Environment.NewLine + "请调用 play_bird(card=0, eggs=[鸟id,...]) 指定用哪几只鸟的蛋（同一只可重复）。");
								return;
							}
						}
						int id = 0;
						// 只接受“当前确实有蛋”的候选，避免填到没蛋的鸟
						if (EggPicks != null && EggSteps < EggPicks.Length)
						{
							int cand = EggPicks[EggSteps];
							if (cand > 0 && EggCountOf(cand) > 0) id = cand;
							else Trace.AppendLine("    → 跳过无蛋候选 " + cand + "(蛋=" + EggCountOf(cand) + ")");
						}
						if (id <= 0) id = PickBirdWithEgg();
						if (id <= 0) { EggFail++; NextStep = now + 1000; return; }
						// 【实测】付蛋点击不需要切行：直接点鸟卡（BirdCardView.OnPointerClick）即可登记；
						// 切行反而会连点栖息地按钮并弹「点击激活这块栖息地」教学框，故不切行。
						string cr = Entrypoint.ClickBirdGlobalPub(id);
						Trace.AppendLine("付蛋点击 " + (EggSteps + 1) + "/" + needEgg + " → 鸟" + id + " " + cr);
						EggSteps++; EggFail = 0;
						NextStep = now + 1500;
						return;
					}

					// 支付完成后按食物差分记录实际花费（默认支付也能显示具体食物）
					if (FoodPaid && PaidFoodText.Length == 0 && FoodBefore != null && cls.IndexOf("PlayBird", StringComparison.Ordinal) < 0)
					{
						int[] nowF = FoodCountsLocal();
						string[] fnm = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
						var pf = new StringBuilder();
						for (int k2 = 0; k2 < 6; k2++) { int d2 = FoodBefore[k2] - nowF[k2]; if (d2 > 0) pf.Append(d2).Append(fnm[k2]).Append(' '); }
						PaidFoodText = pf.Length > 0 ? pf.ToString().Trim() : "";
					}
					if (handDown)
					{
						Trace.AppendLine("手牌 " + HandBefore + "→" + handNow + ",动作完成");
						Phase = 2; NextStep = now + Math.Max(300, 1000);
						return;
					}

					bool costText = false;
					foreach (var t in texts) { if (!string.IsNullOrEmpty(t) && t.IndexOf("费用", StringComparison.Ordinal) >= 0) { costText = true; break; } }
					bool inPay = cls.IndexOf("PlayBird", StringComparison.Ordinal) >= 0;
					bool notChoosing = cls.IndexOf("ChooseAction", StringComparison.Ordinal) < 0 && cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) < 0;
					if (!FoodPaid && (inPay || (costText && notChoosing)))
					{
						if (FoodBefore == null) FoodBefore = FoodCountsLocal();   // 不论是否指定 foods 都记录，用于显示实际花费
				if (EggsBefore < 0) EggsBefore = MyTotalEggs();
						// 指定了 foods 时，先把 Change 与各食物按钮排进队列（每 tick 点一个，绝不 Sleep）
						if (FoodsSpec != null && FoodsSpec.Length > 0 && PayQueue == null)
						{
							if (FoodBefore == null) FoodBefore = FoodCountsLocal();
							PayQueue = BuildPayQueue(FoodsSpec);
							PayPaused = false;
							Trace.AppendLine("    支付队列: " + string.Join(",", PayQueue.ToArray()));
						}
						if (PayQueue != null && PayQueue.Count > 0)
						{
							string btn = PayQueue[0];
							PayQueue.RemoveAt(0);
							string rr = UiClickGo(btn);
							Trace.AppendLine("    支付点击 " + btn + " → " + (rr.IndexOf("exc=0", StringComparison.Ordinal) >= 0 ? "ok" : rr));
							NextStep = now + 1000; return;   // 1s 间隔由下一拍承担
						}
						if (PayQueue != null && PayQueue.Count == 0 && !PayPaused)
						{
							PayPaused = true;
							NextStep = now + 1000; return;   // 最后一次点击后再等 1s
						}
						if (!AffordOk && !Entrypoint.NextButtonReady())
						{
							// 撤回两次（分两拍，不阻塞）
							if (BackQueue == null) BackQueue = new List<string> { "BACK", "BACK" };
							if (BackQueue.Count > 0)
							{
								UiClickGo(BackQueue[0]); BackQueue.RemoveAt(0);
								if (BackQueue.Count > 0) { NextStep = now + 1000; return; }
							}
							Finish("[出牌_err]: 食物不足且继续按钮未出现（需要 " + NeedTxt + ",现有 " + HaveTxt + "）,已自动撤回 2 次（BACK）回到选行动,可先 gain_foods 再重试");
							return;
						}
						if (HabPlayBlockedText() != null) { Trace.AppendLine("    → 提示还在,暂不点 NEXT"); NextStep = now + 400; return; }
						// 指定了 foods 时：第一次「继续」= 确认食物选择（关闭更改面板）；第二次「继续」= 确认花费这些食物
						UiClickGo("NEXT");
						if (PayQueue != null && !PayPaused)
						{
							// 未指定 foods（默认支付）：只点一次继续即可
							FoodPaid = true;
							Trace.AppendLine("食物支付(默认) → NEXT 确认花费");
							NextStep = now + 1000; return;
						}
						if (PayConfirmStep == 0)
						{
							PayConfirmStep = 1;
							Trace.AppendLine("食物支付 1/2 → NEXT 确认食物选择");
							NextStep = now + 1000; return;   // 等 1s 再确认花费
						}
						FoodPaid = true;
						Trace.AppendLine("食物支付 2/2 → NEXT 确认花费");
						NextStep = now + 1000;
						return;
					}

					// 防挂死：付蛋/落位都没进展时不要无限等
					if (++Phase1Idle > 8)
					{
						Phase1Idle = 0;
						Finish("[出牌_err]: 付蛋/落位阶段连续 8 次没有进展（窗口=" + cls + ",应付蛋=" + eggNeed + ",已付=" + eggPaidNow + ",食物已付=" + FoodPaid + "）。已停止,未再点击。" + Environment.NewLine + "trace:" + Environment.NewLine + Trace);
						return;
					}
					NextStep = now + Math.Max(QueuePollMs, 1000);
					return;
				}
				case 2:
				{
					nint me = MyPlayerObj();
					int eggs = 0;
					if (Ok(me))
						foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
						{
							nint t = FieldObj(me, tk);
							if (!Ok(t)) continue;
							foreach (nint b in Objs(FP(t, "Birds"))) eggs += ObscF(b, "eggs");
						}
					int handEnd = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
					int trReal = -1;
					if (Ok(me))
					{
						string[] tks = { "_hf", "_hg", "_hw" };
						for (int ti = 0; ti < 3 && trReal < 0; ti++)
						{
							nint tr = FieldObj(me, tks[ti]);
							if (!Ok(tr)) continue;
							foreach (nint b in Objs(FP(tr, "Birds"))) if (BirdId(b) == CardId) { trReal = ti; break; }
						}
					}
					int slotReal = -1;
					if (trReal >= 0 && Ok(me))
					{
						nint tr2 = FieldObj(me, trReal == 0 ? "_hf" : trReal == 1 ? "_hg" : "_hw");
						nint lst2 = Ok(tr2) ? FP(tr2, "Birds") : 0;
						int rn2 = Ok(lst2) ? I(lst2, 12) : 0;
						nint it2 = Ok(lst2) ? P(lst2, 8) : 0;
						for (int si = 0; si < rn2 && si < 8; si++)
						{
							nint b2 = Ok(it2) ? (nint)Marshal.ReadInt32((nint)(it2.ToInt32() + 16 + si * 4)) : 0;
							if (Ok(b2) && PlausibleObj(b2) && BirdId(b2) == CardId) { slotReal = si; break; }
						}
					}
					string habReal = trReal == 0 ? "森林" : (trReal == 1 ? "草原" : (trReal == 2 ? "湿地" : TargetHab));
					string habWarn = (trReal >= 0 && habReal != TargetHab) ? ("  ⚠ 请求 " + TargetHab + ",实际落在 " + habReal) : "";
					// 能力内的第二张鸟：给 settle 收尾用的结果行（鸟名_id | 额外打出一张 鸟名_id，并支付X）
					if (WasNestedSecond)
					{
						try
						{
							var payParts = new StringBuilder();
							if (FoodSnapBefore != null)
							{
								var nowF = FoodCountsLocal();
								string[] fnm = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
								for (int fi = 0; fi < 6 && fi < nowF.Length && fi < FoodSnapBefore.Length; fi++)
								{
									int dl = FoodSnapBefore[fi] - nowF[fi];
									if (dl > 0) payParts.Append(dl).Append(fnm[fi]);
								}
							}
							int eggPaidFinal = EggSteps;
							if (eggPaidFinal > 0) payParts.Append(eggPaidFinal).Append("蛋");
							string payTxt = payParts.Length > 0 ? (",并支付" + payParts.ToString()) : "";
							int trig = ExtraMoveTrigger;
							string lead = trig > 0 ? (BirdZh(trig) + "_" + trig) : "能力";
							ExtraMoveResult = lead + " | 额外打出一张 " + BirdZh(CardId) + "_" + CardId + payTxt;
							Trace.AppendLine("[结果行] " + ExtraMoveResult);
						}
						catch { }
					}
						if (PaidFoodText.Length == 0 && FoodBefore != null)
						{
							int[] nowF2 = FoodCountsLocal();
							string[] fnm2 = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
							var pf2 = new StringBuilder();
							for (int k3 = 0; k3 < 6; k3++) { int d3 = FoodBefore[k3] - nowF2[k3]; if (d3 > 0) pf2.Append(d3).Append(fnm2[k3]).Append(' '); }
							PaidFoodText = pf2.ToString().Trim();
						}
						string spend;
						if (FoodsSpec != null && FoodsSpec.Length > 0)
						{
							var cnt = new System.Collections.Generic.Dictionary<string, int>();
							foreach (string f0 in FoodsSpec) { string k0 = (f0 ?? "").Trim(); if (k0.Length == 0) continue; cnt[k0] = (cnt.ContainsKey(k0) ? cnt[k0] : 0) + 1; }
							var sb2 = new StringBuilder();
							foreach (var kv in cnt) sb2.Append(kv.Value).Append(kv.Key).Append(' ');
							spend = sb2.ToString().TrimEnd();
						}
						else spend = "默认 " + (PaidFoodText.Length > 0 ? PaidFoodText : "?");
						if (spend == "默认 ?") { var rc0 = GetCard(CardId); if (rc0 != null && ((rc0.Food ?? "").Contains("无食物花费") || (rc0.Food ?? "") == "无" || (rc0.Food ?? "").Length == 0)) spend = "无食物花费"; }
						Finish("[出牌完成] 在 " + habReal + "[" + (slotReal >= 0 ? slotReal.ToString() : (BirdsBefore >= 0 ? BirdsBefore.ToString() : "?")) + "] 打出 " + BirdZh(CardId) + "_" + CardId + ",花费 " + spend + (EggSteps > 0 ? (" " + EggSteps + "蛋") : ""));
					return;
				}
			}
		}
		catch (Exception ex) { Finish("[出牌_err]: 异常 Phase=" + Phase + ": " + ex.GetType().Name + " " + ex.Message + ",可以用 get_state 检查局面"); }
	}

	private static void Finish(string text)
	{
		try { Log("play trace (" + Phase + "): " + Trace.ToString().Replace("\r\n", " | ")); } catch { }
		Result = text;
		Pending = false;
		Done.Set();
	}
	}
}
