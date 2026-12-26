// 对应工具：lay_eggs　md：docs/工具文档/13-工具-lay_eggs.md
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
	internal static class Eggs
	{
		internal static volatile bool Pending;
		private static readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
		private static readonly StringBuilder Trace = new StringBuilder();
		private static string Result = "";
		private static long Deadline, NextStep;
		private static int Phase, Placed, MaxEggs = 3;
		private static int[] Picks = new int[0];
		private static int Pending_;
		private static readonly List<string> AutoFixed = new List<string>();
		private static int Need = -1;   // 面板真实额度（numberOfEggs）
		private static bool InfoOnly;
		private static int WantExchange;      // 想交换几次（1食换1蛋）
		private static int DiscardTries;      // 弃食确认重试次数（防死循环）
		private static bool CacheLoaded;                                   // 是否已读过一次（空手牌也能区分）
		private static readonly List<int> CachedHand = new List<int>();   // 一次读出，循环复用
		private static int[] CachedFood = new int[6];
		private static int PickHandId;        // 当前要弃的手牌 id
		private static int Phase2Log;         // Phase2 进入日志计数
		private static int Phase1Wait;        // Phase1 等面板重试次数
		private static int DiscardMode;       // 0=自动(有食弃食) 1=总弃食 2=总弃卡
		private static int ExchangeTried;     // 已试到第几个交换按钮
		private static readonly Dictionary<int, int> LocalPlaced = new Dictionary<int, int>();   // 本次给每只鸟放了几颗（字段有延迟，用本地计）
		private static int EggsBeforeBird = -1;   // 点击前该鸟的蛋数
		private static int LaidBefore = -1;   // 点击前的已放蛋数
		private static int ClickId;           // 刚点的鸟 id
		private static bool Paused;          // 弹窗时暂停等决定
		private static int NeedDecision = -1; // 1=跳过提交 2=继续放
		private static readonly List<int> Used = new List<int>();

		internal static string RunInfo(int timeoutMs)
		{
			lock (typeof(Eggs))
			{
				if (Pending) return "下蛋已在执行中";
				Trace.Clear(); Result = ""; Phase = 0; Placed = 0; MaxEggs = 99; Used.Clear(); Need = -1;
				Picks = new int[0]; Pending_ = 0; AutoFixed.Clear();
				InfoOnly = true;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "lay_eggs超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		// 从暂停点继续：decision 1=跳过提交
		internal static string Resume(int decision, int timeoutMs)
		{
			lock (typeof(Eggs))
			{
				if (!Paused) return "lay_eggs: 没有暂停中的动作,不需要 decision";
				if (Pending) return "lay_eggs正在执行中,请稍后重试";
				Paused = false;
				NeedDecision = decision;
				Phase = 4;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "lay_eggs超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		internal static string Run(int[] picks, int timeoutMs, int exchange = 0, int discardMode = 0)
		{
			lock (typeof(Eggs))
			{
				if (Pending) return "lay_eggs正在执行中,请稍后重试";
				WantExchange = exchange;
				DiscardMode = discardMode;   // 0自动 1弃食 2弃卡
				Phase1Wait = 0;
				ExchangeTried = 0;
				DiscardTries = 0;
				Trace.Clear(); Result = ""; Phase = 0; Placed = 0;
				Picks = picks ?? new int[0];
				MaxEggs = Picks.Length > 0 ? Picks.Length : 3;
				Pending_ = 0; AutoFixed.Clear();
				Used.Clear(); Need = -1;
				CachedHand.Clear(); CachedFood = new int[6]; CacheLoaded = false; LocalPlaced.Clear();
				Paused = false; NeedDecision = -1;
				InfoOnly = false;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "lay_eggs超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}


		private static nint DecisionOf(string clsName)
		{
			nint cls = ClassAny("", clsName);
			if (cls == 0) return 0;
			foreach (nint c in FindAllOf(cls)) { if (Ok(c) && InHier(c)) return c; }
			return 0;
		}

		// 决策上的已放蛋数（laidEggs List 长度）——比鸟的 eggs 字段可靠
		private static int LaidTotal(nint d)
		{
			try
			{
				int off;
				if (!Ok(d) || !FieldOffDeep(d, "laidEggs", out off)) return -1;
				nint lst = P(d, off);
				return Ok(lst) ? I(lst, 12) : -1;
			}
			catch { return -1; }
		}

		// 点鸟卡：优先 Toggle（和开局选牌一致），兜底 OnPointerClick
		internal static string ClickBirdStable(int id)
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "无 BirdCardView";
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !Ok(RP(c)) || !InHier(c)) continue;
				nint cgo = getGoOf(c);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				// ① Toggle
				try
				{
					nint togCls = ClassAny("UnityEngine.UI", "Toggle");
					if (togCls != 0)
					{
						nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(togCls));
						nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentInChildren", 1);
						if (gic != 0)
						{
							nint tg = il2cpp_runtime_invoke(gic, cgo, new nint[1] { typeT }, out nint e0);
							if (e0 == 0 && Ok(tg) && Ok(RP(tg)) && InHier(tg))
							{
								nint setOn = il2cpp_class_get_method_from_name(RP(tg), "set_isOn", 1);
								if (setOn != 0)
								{
									il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e1);
									return "toggle " + nm + " exc=" + e1.ToString("X");
								}
							}
						}
					}
				}
				catch { }
				// ② OnPointerClick 兜底
				try
				{
					nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
					if (m == 0) return "无 OnPointerClick";
					il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
					return "click " + nm + " exc=" + e.ToString("X");
				}
				catch { return "点击异常"; }
			}
			return "没找到 id=" + id;
		}

		// 找鸟在第几行（0森林 1草原 2湿地），-1 表示没有
		private static int FindBirdTrack(int id, out int cap, out int eggs)
		{
			cap = 0; eggs = 0;
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			string[] tk = { "_hf", "_hg", "_hw" };
			for (int i = 0; i < 3; i++)
			{
				nint tr = FieldObj(me, tk[i]);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
				{
					if (BirdId(b) != id) continue;
					eggs = ObscF(b, "eggs");
					var rec = GetCard(id);
					cap = rec.Eggs > 0 ? rec.Eggs : 4;
					return i;
				}
			}
			return -1;
		}

		// 我方手牌 id 列表（按 UI 的 PlayerHand 祖先找 CardView）
		internal static List<int> MyHandIds()
		{
			var ids = new List<int>();
			try
			{
				nint cls = ClassAny("", "BirdCardView");
				if (cls == 0) return ids;
				nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				int guard = 0;
				var sw = System.Diagnostics.Stopwatch.StartNew();
				// 缓存 transform 方法（每帧查一次很慢）
				nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
				foreach (nint c in FindAllOf(cls))
				{
					if (++guard > 200 || sw.ElapsedMilliseconds > 400) break;
					if (!Ok(c) || !Ok(RP(c)) || !InHier(c)) continue;
					nint cgo = getGoOf(c);
					if (!Ok(cgo)) continue;
					if (!AncestorNameContains(InvokeInstance0(getTr, c), "PlayerHand", 6)) continue;
					string nm = SafeName(getName, cgo) ?? "";
					// 名字形如 Xxx_123(Clone)
					int us = nm.LastIndexOf('_');
					int lp = nm.LastIndexOf('(');
					if (us < 0 || lp <= us) continue;
					int id;
					if (int.TryParse(nm.Substring(us + 1, lp - us - 1), out id) && id > 0 && !ids.Contains(id)) ids.Add(id);
				}
			}
			catch { }
			return ids;
		}

		// 点一张手牌卡（按 id）
		internal static string ClickHandCard(int id)
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "无 BirdCardView";
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !Ok(RP(c)) || !InHier(c)) continue;
				nint cgo = getGoOf(c);
				if (!Ok(cgo)) continue;
				string nm = SafeName(getName, cgo) ?? "";
				if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
				nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
				if (m == 0) return "无 OnPointerClick";
				il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
				return "click " + nm + " exc=" + e.ToString("X");
			}
			return "手牌里没找到 " + id;
		}

		// 读某只鸟当前蛋数（校验放蛋是否生效）
		// 我方食物数量（6 项：虫 麦 果 鱼 鼠 蜜）
		private static int[] FoodCounts()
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

		private static int BirdEggs(int id)
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint tr = FieldObj(me, tk);
				if (!Ok(tr)) continue;
				foreach (nint b in Objs(FP(tr, "Birds")))
					if (BirdId(b) == id) return ObscF(b, "eggs");
			}
			return -1;
		}

		// 找一只还有空蛋槽的鸟（按 森林→草原→湿地 顺序，每只只用一次）
		private static int PickBirdWithFreeSlot()
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return -1;
			foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
			{
				nint track = FieldObj(me, tk);
				if (!Ok(track)) continue;
				foreach (nint bird in Objs(FP(track, "Birds")))
				{
					int id = BirdId(bird);
					if (id <= 0) continue;
					int eggs = ObscF(bird, "eggs");
					var rec = GetCard(id);
					int cap = rec.Eggs > 0 ? rec.Eggs : 4;
					int local;
					LocalPlaced.TryGetValue(id, out local);
					// 【本地计数兜底】字段更新有延迟，加上本次已放数
					if (eggs + local >= cap) continue;
					return id;
				}
			}
			return -1;
		}


		internal static void Tick()
		{
			long now = NowMs();
			if (now < NextStep) return;
			// 【无超时】
			try
			{
				switch (Phase)
				{
					case 0:
					{
						nint act = CurrentDecision();
						string cn = Ok(act) ? (SafeClassName(RP(act)) ?? "") : "";
						// 已经在下蛋面板里 → 直接进 Phase 1
						if (cn.IndexOf("LayEggs", StringComparison.Ordinal) >= 0)
						{
							Trace.AppendLine("已在下蛋面板,直接进入");
							Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						Trace.AppendLine("试探 LayEggs()（不点栖息地按钮）");
						nint m = il2cpp_class_get_method_from_name(RP(act), "LayEggs", 0);
						if (m == 0) { Finish("[下蛋_err]: 决策上没有 LayEggs/0"); return; }
						il2cpp_runtime_invoke(m, act, null, out nint e);
						Phase = 9; NextStep = now + Math.Max(500, 1000);
						// 【不要缩短总期限】只在前 15 秒内需要快速失败，之后仍用原始期限
						if (Deadline < now + 15000) Deadline = now + 15000;
						return;
					}
					case 9:
					{
						nint d = CurrentDecision();
						string cn = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
						if (cn.IndexOf("LayEggs", StringComparison.Ordinal) >= 0)
						{
							Trace.AppendLine("直接进入（已在草原）");
							Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						Trace.AppendLine("不在草原 → 点 ButtonGrass 切行,下一拍再调 LayEggs()（与抽牌/觅食同一套节奏）");
						UiClickGo("ButtonGrass");
						DismissHabTutorial();
						Phase = 10; NextStep = now + Math.Max(700, 1000);
						return;
					}
					case 10:
					{
						nint d2 = CurrentDecision();
						string cn2 = Ok(d2) ? (SafeClassName(RP(d2)) ?? "") : "";
						if (cn2.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0)
						{
							nint m2 = il2cpp_class_get_method_from_name(RP(d2), "LayEggs", 0);
							if (m2 != 0) { il2cpp_runtime_invoke(m2, d2, null, out nint e2); Trace.AppendLine("切行后 LayEggs() exc=" + e2.ToString("X")); }
						}
						Phase = 1; NextStep = now + Math.Max(900, 1000);
						return;
					}
					case 1:
					{
						nint d = DecisionOf("LayEggsOnMats_Decision");
						if (!Ok(d))
						{
							// 面板没回来（例如交换后面板被关）→ 重试打开，最多 5 次
							if (Phase1Wait++ < 5)
							{
								nint act = CurrentDecision();
								string cn = Ok(act) ? (SafeClassName(RP(act)) ?? "") : "";
								if (cn.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0)
								{
									nint m = il2cpp_class_get_method_from_name(RP(act), "LayEggs", 0);
									if (m != 0) il2cpp_runtime_invoke(m, act, null, out nint e0);
									Trace.AppendLine("Phase1 面板不在 → 重开 LayEggs() 第 " + Phase1Wait + " 次");
									Phase1Wait = 0;
									Phase = 9; NextStep = now + Math.Max(500, 1000);
									return;
								}
							}
							NextStep = now + Math.Max(500, 1000);
							return;
						}
						Phase1Wait = 0;
						// 【优化】读面板真实额度，参数不能超过它
						int noff;
						Need = FieldOffDeep(d, "numberOfEggs", out noff) ? I(d, noff) : -1;
						int slots = FieldOffDeep(d, "eggSlotsAvailable", out noff) ? I(d, noff) : -1;
						int want = MaxEggs;
						if (Need >= 0 && want > Need) want = Need;
						if (slots >= 0 && want > slots) want = slots;
						MaxEggs = Math.Max(1, want);
						// 能力：用食物/卡换额外蛋
						int ex = FieldOffDeep(d, "numberOfExchanges", out noff) ? I(d, noff) : 0;
						bool canFood = FieldOffDeep(d, "TradeFoodToEgg", out noff);
						bool canFoodOrCard = FieldOffDeep(d, "TradeFoodOrCardToEgg", out noff);
						bool firstUsed = FieldOffDeep(d, "isFirstTradeUsed", out noff) && I(d, noff) != 0;
						bool secondUsed = FieldOffDeep(d, "isSecondTradeUsed", out noff) && I(d, noff) != 0;
						Trace.AppendLine("面板就绪 额度=" + (Need < 0 ? "?" : Need.ToString())
							+ " 蛋槽=" + (slots < 0 ? "?" : slots.ToString()) + " 本次放=" + MaxEggs
							+ " 交换=" + ex);
						if (InfoOnly)
						{
							var sb = new StringBuilder();
							// 【DLC 口径】大洋洲开：显示「1食/1卡换1蛋」；基础局：显示「1食换1蛋」
							bool oeOn = HasOceania();
							string exLine = null;
							if (oeOn)
							{
								if (canFoodOrCard && !secondUsed) exLine = "1食/1卡换1蛋";
								else if (canFood && ex > 0 && !firstUsed) exLine = "1食换1蛋(可换" + ex + "次)";
							}
							else if (canFood && ex > 0 && !firstUsed) exLine = "1食换1蛋(可换" + ex + "次)";
							if (exLine != null)
							{
								sb.Append("[升级行动] " + exLine);
								sb.AppendLine("  用法: lay_eggs(exchange=1, discard=food|card)");
							}
							int myEggs = 0, myCap = 0;
							nint meE = MyPlayerObj();
							if (Ok(meE))
								foreach (string tkE in new string[] { "_hf", "_hg", "_hw" })
								{
									nint trE = FieldObj(meE, tkE);
									if (!Ok(trE)) continue;
									foreach (nint bE in Objs(FP(trE, "Birds")))
									{
										int bidE = BirdId(bE);
										if (bidE <= 0) continue;
										myEggs += ObscF(bE, "eggs");
										myCap += GetCard(bidE).Eggs;
									}
								}
							sb.AppendLine("[下蛋] 额度=" + (Need < 0 ? "?" : Need.ToString()) + " 我方总蛋:" + myEggs + "/" + myCap);
							sb.AppendLine(HabitatEggLines());
							sb.AppendLine("[填写示例]: lay_eggs(picks=[鸟id,...]),严格依据额度填写,同一只可重复,每只鸟禁止超过剩余蛋容");
			sb.AppendLine("[填参格式] picks=[<鸟id>,...]（同一只可重复,表示多个蛋）");
			sb.AppendLine("  示例: lay_eggs(picks=[115,115,12])");
							Finish(sb.ToString().TrimEnd());
							return;
						}
						// 要交换就先去交换（1食换1蛋）
						if (WantExchange > 0 && canFood && !firstUsed)
						{
							Trace.AppendLine("先交换: 1食换1蛋（还剩 " + WantExchange + " 次）");
							Phase = 20; NextStep = now + Math.Max(500, 1000);
							return;
						}
						Phase = 2; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 20:   // 点 TradeFoodToEgg
					{
						nint d = DecisionOf("LayEggsOnMats_Decision");
						if (!Ok(d)) { Finish("交换: 面板不在了"); return; }
						// 依次尝试：TradeFoodToEgg(1食换1蛋) → TradeFoodOrCardToEgg(1卡/1食换1蛋)
						string[] btnNames = { "TradeFoodToEgg", "TradeFoodOrCardToEgg", "TradeSecondFoodOrCardToEgg" };
						string useName = null;
						int boff = 0;
						for (int bi = ExchangeTried; bi < btnNames.Length; bi++)
						{
							if (!FieldOffDeep(d, btnNames[bi], out boff)) continue;
							if (!Ok(P(d, boff))) continue;
							useName = btnNames[bi]; ExchangeTried = bi;
							break;
						}
						if (useName == null) { Trace.AppendLine("没有可用的交换按钮"); WantExchange = 0; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
						nint btn = P(d, boff);
						if (!Ok(btn) || !Ok(RP(btn))) { Trace.AppendLine(useName + " 对象无效"); WantExchange = 0; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
						nint m = il2cpp_class_get_method_from_name(RP(btn), "OnPointerClick", 1);
						if (m != 0) il2cpp_runtime_invoke(m, btn, new nint[1] { MakePointerEventData() }, out nint e0);
						else
						{
							int off;
							nint oc = FieldOff(RP(btn), "m_OnClick", out off) ? P(btn, off) : 0;
							if (Ok(oc)) { nint inv = il2cpp_class_get_method_from_name(RP(oc), "Invoke", 0); if (inv != 0) il2cpp_runtime_invoke(inv, oc, null, out nint e2); }
						}
						Trace.AppendLine("点 " + useName + "（第 " + (ExchangeTried + 1) + " 个按钮）");
						Phase = 21; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 21:   // 等交换生效
					{
						// 【顺序重要】先处理具体的弃食选择面板，否则外层面板会让流程绕圈
						nint dd0 = DecisionOf("DiscardFood_Decision");
						if (Ok(dd0)) { Trace.AppendLine("交换弹出弃食面板 → 选一个食物"); Phase = 22; NextStep = now + Math.Max(500, 1000); return; }
						nint ddc = DecisionOf("DiscardFoodOrCardToGainEgg_Decision");
						if (Ok(ddc)) { Trace.AppendLine("交换弹出弃卡/弃食面板 → 处理"); Phase = 26; NextStep = now + Math.Max(500, 1000); return; }
						nint d = DecisionOf("LayEggsOnMats_Decision");
						if (!Ok(d))
						{
							string nr = UiClickGo("NEXT");
							Trace.AppendLine("交换后 NEXT → " + (nr ?? "").Replace(Environment.NewLine, " "));
							WantExchange = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						int off;
						int amtNow = FieldOffDeep(d, "numberOfEggs", out off) ? I(d, off) : -1;
						// [只认额度增加]isFirstTradeUsed 是"第一次用过"的标记,第二次会一直是 1,会造成假成功
						bool amtUp = amtNow > 0 && Need > 0 && amtNow > Need;
						if (amtUp)
						{
							WantExchange--;
							Trace.AppendLine("交换成功（" + (amtUp ? "额度 " + Need + "→" + amtNow : "isFirstTradeUsed=1") + "）剩 " + WantExchange + " 次");
							Need = amtNow > 0 ? amtNow : Need;
							if (WantExchange > 0) { Phase = 20; NextStep = now + Math.Max(500, 1000); }
							// 【不检测面板】交换完直接去下蛋，面板其实一直在
							else { MaxEggs = Need; Phase = 2; NextStep = now + Math.Max(500, 1000); }
							return;
						}
						// 这个按钮没反应 → 试下一个
						ExchangeTried++;
						if (ExchangeTried < 3) { Trace.AppendLine("按钮没反应,试第 " + (ExchangeTried + 1) + " 个"); Phase = 20; NextStep = now + Math.Max(500, 1000); return; }
						Trace.AppendLine("所有交换按钮都没反应,放弃");
						WantExchange = 0; ExchangeTried = 0; Phase = 2; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 22:   // 弃食面板：勾选一个食物
					{
						nint dd = DecisionOf("DiscardFood_Decision");
						if (!Ok(dd)) { Trace.AppendLine("弃食面板已关"); Phase = 21; NextStep = now + Math.Max(500, 1000); return; }
						int[] tOffs = { 108, 112, 116, 120, 124, 128 };   // 果 鱼 虫 鼠 麦 蜜
						string[] tNames = { "果", "鱼", "虫", "鼠", "麦", "蜜" };
						int[] tFoodIdx = { 2, 3, 0, 4, 1, 5 };            // 对应 MyFoodCounts 下标
						int[] fc = FoodCounts();
						// 【先输出我方食物，让模型/日志知道有哪些可弃】
						string[] fnames = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
						var haveSb = new StringBuilder();
						for (int i = 0; i < 6; i++) if (fc[i] > 0) haveSb.Append(fnames[i]).Append(fc[i]).Append(' ');
						Trace.AppendLine("弃食面板: 我方食物 [" + (haveSb.Length > 0 ? haveSb.ToString().Trim() : "全空") + "]");
						string picked = "无";
						for (int k = 0; k < tOffs.Length; k++)
						{
							// 【关键】只勾我方数量 > 0 的食物，否则游戏不接受，面板关不掉
							if (fc != null && tFoodIdx[k] < fc.Length && fc[tFoodIdx[k]] <= 0) continue;
							nint tg = P(dd, tOffs[k]);
							if (!Ok(tg) || !Ok(RP(tg)) || !InHier(tg)) continue;
							nint setOn = il2cpp_class_get_method_from_name(RP(tg), "set_isOn", 1);
							if (setOn == 0) continue;
							il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e1);
							picked = tNames[k] + "(有" + (fc != null && tFoodIdx[k] < fc.Length ? fc[tFoodIdx[k]].ToString() : "?") + ")";
							Trace.AppendLine("弃食 → 勾选 " + picked + " exc=" + e1.ToString("X"));
							break;
						}
						if (picked == "无") { Trace.AppendLine("我方没有可选食物,放弃交换"); WantExchange = 0; Phase = 23; NextStep = now + Math.Max(300, 1000); return; }
						Phase = 23; NextStep = now + Math.Max(600, 1000);
						return;
					}
					case 26:   // 弃卡/弃食面板：每次只勾一个（弃食物 或 弃卡牌）
					{
						nint dd = DecisionOf("DiscardFoodOrCardToGainEgg_Decision");
						if (!Ok(dd)) { Trace.AppendLine("弃卡面板已关"); Phase = 21; NextStep = now + Math.Max(300, 1000); return; }
						// 【只读一次，循环复用】
						if (!CacheLoaded)
						{
							CachedHand.AddRange(MyHandIds());
							CachedFood = FoodCounts();
							var hand0 = new StringBuilder();
							foreach (int hid in CachedHand) hand0.Append(BirdZh(hid)).Append("_").Append(hid).Append(" ");
							string[] fn0 = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
							var fs0 = new StringBuilder();
							for (int i = 0; i < 6; i++) if (CachedFood[i] > 0) fs0.Append(fn0[i]).Append(CachedFood[i]).Append(' ');
							Trace.AppendLine("弃卡/弃食面板（首次读取）: 手牌 [" + hand0.ToString().Trim() + "] 食物 [" + (fs0.Length > 0 ? fs0.ToString().Trim() : "空") + "]");
							if (CachedHand.Count == 0) Trace.AppendLine("  没有手牌 → 弃卡按钮是灰的,只能用食物交换");
							CacheLoaded = true;
						}
						int[] fc = CachedFood;
						int foodSum = 0;
						for (int i = 0; i < 6; i++) foodSum += fc[i];
						// 【关键】每次只选一个；没有手牌时弃卡按钮是灰的，必须改弃食物
						bool canCard = CachedHand.Count > 0;
						bool canFood = foodSum > 0;
						// 【四象限】没手牌只能弃食，没食物只能弃卡，都没有就无法交换
						if (!canCard && !canFood)
						{
							Trace.AppendLine("⚠ 既没手牌也没食物,无法继续交换");
							WantExchange = 0; Phase = 2; NextStep = now + Math.Max(500, 1000);
							return;
						}
						bool useFood;
						if (!canCard) useFood = true;                     // 只能弃食物
						else if (!canFood) useFood = false;               // 只能弃手牌
						else if (DiscardMode == 1) useFood = true;        // 指定弃食
						else if (DiscardMode == 2) useFood = false;       // 指定弃卡
						else useFood = true;                              // 默认优先弃食
						if (!useFood && !canCard) { Trace.AppendLine("⚠ 要弃卡但没手牌"); WantExchange = 0; Phase = 2; NextStep = now + Math.Max(500, 1000); return; }
						if (useFood)
						{
							nint tgFood = P(dd, 108);
							if (Ok(tgFood) && Ok(RP(tgFood)))
							{
								nint setOn = il2cpp_class_get_method_from_name(RP(tgFood), "set_isOn", 1);
								if (setOn != 0) { il2cpp_runtime_invoke(setOn, tgFood, new nint[1] { BoxBool(true) }, out nint e2); Trace.AppendLine("勾选「丢弃食物」（本次只选这一个）exc=" + e2.ToString("X")); }
							}
							Phase = 291; NextStep = now + Math.Max(500, 1000);
							return;
						}
						// 弃卡
						nint tgCard = P(dd, 112);
						if (Ok(tgCard) && Ok(RP(tgCard)))
						{
							nint setOn = il2cpp_class_get_method_from_name(RP(tgCard), "set_isOn", 1);
							if (setOn != 0) { il2cpp_runtime_invoke(setOn, tgCard, new nint[1] { BoxBool(true) }, out nint e1); Trace.AppendLine("勾选「丢弃卡」（本次只选这一个）exc=" + e1.ToString("X")); }
						}
						Phase = 291; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 291:   // 勾完 Toggle → 点 NEXT，让游戏弹出弃牌/弃食界面
					{
						string nr = UiClickGo("NEXT");
						Trace.AppendLine("确认选择 NEXT → " + (nr ?? "").Replace(Environment.NewLine, " "));
						Phase = 27; NextStep = now + Math.Max(500, 1000);
						Trace.AppendLine("→ 排程 P27 于 " + NextStep + " (now=" + now + ")");
						return;
					}
					case 27:   // 弃牌界面：点手牌（第 1 次 = 选中）
					{
						Trace.AppendLine("P27 用缓存手牌 count=" + CachedHand.Count + " @now=" + now);
						if (CachedHand.Count > 0)
						{
							PickHandId = CachedHand[0];
							string c1 = ClickHandCard(PickHandId);
							Trace.AppendLine("丢弃卡 → 点手牌(1) " + BirdZh(PickHandId) + "_" + PickHandId + " " + c1);
							CachedHand.Remove(PickHandId);
						}
						else
						{
							Trace.AppendLine("⚠ 手牌缓存为空 → 跳过弃牌,直接确认");
							Phase = 292; NextStep = now + Math.Max(500, 1000);
							return;
						}
						Phase = 271; NextStep = now + Math.Max(500, 1000);
						Trace.AppendLine("→ 排程 P271 于 " + NextStep);
						return;
					}
					case 271:   // 点手牌（第 2 次 = 打出）
					{
						Trace.AppendLine("P271 执行 @now=" + now + " (NextStep=" + NextStep + ")");
						string c2 = ClickHandCard(PickHandId);
						Trace.AppendLine("丢弃卡 → 点手牌(2) " + PickHandId + " " + c2);
						Phase = 292; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 292:   // 弃牌确认
					{
						Trace.AppendLine("P292 执行 @now=" + now);
						string nr = UiClickGo("NEXT");
						Trace.AppendLine("弃牌确认 NEXT → " + (nr ?? "").Replace(Environment.NewLine, " "));
						Phase = 293; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 293:   // 检查弃牌是否真的完成
					{
						nint dbd = DecisionOf("DiscardBirds_Decision");
						if (Ok(dbd)) Trace.AppendLine("⚠ 弃鸟界面仍在（可能需要手动确认）");
						Phase = 21; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 28:   // 勾选「丢弃食物」
					{
						nint dd = DecisionOf("DiscardFoodOrCardToGainEgg_Decision");
						if (!Ok(dd)) { Trace.AppendLine("面板已关,跳过勾食物"); Phase = 21; NextStep = now + Math.Max(300, 1000); return; }
						nint tgFood = P(dd, 108);
						if (Ok(tgFood) && Ok(RP(tgFood)))
						{
							nint setOn = il2cpp_class_get_method_from_name(RP(tgFood), "set_isOn", 1);
							if (setOn != 0) { il2cpp_runtime_invoke(setOn, tgFood, new nint[1] { BoxBool(true) }, out nint e2); Trace.AppendLine("勾选「丢弃食物」exc=" + e2.ToString("X")); }
						}
						Phase = 29; NextStep = now + Math.Max(900, 1000);
						return;
					}
					case 29:   // 确认
					{
						string nr = UiClickGo("NEXT");
						Trace.AppendLine("弃卡/弃食确认 NEXT → " + (nr ?? "").Replace(Environment.NewLine, " "));
						Phase = 21; NextStep = now + Math.Max(1000, 1000);
						return;
					}
					case 25:   // 校验这一颗蛋是否放上（用 laidEggs，不用鸟的 eggs）
					{
						nint d = DecisionOf("LayEggsOnMats_Decision");
						int laidNow = Ok(d) ? LaidTotal(d) : -1;
						int myEggsNow = BirdEggs(ClickId);
						// 【双判据】laidEggs 增加 或 鸟自己的蛋数增加，任一成立即成功
						bool ok = (LaidBefore >= 0 && laidNow > LaidBefore)
						       || (EggsBeforeBird >= 0 && myEggsNow > EggsBeforeBird);
						if (ok) Placed++;
						else
						{
							AutoFixed.Add("鸟 " + ClickId + " 这一下没放上（可能蛋槽已满）");
							Trace.AppendLine("    ⚠ laidEggs " + LaidBefore + "→" + laidNow + " 没增加");
						}
						if (ok) Trace.AppendLine("    ✓ laidEggs " + LaidBefore + "→" + laidNow);
						Phase = 2; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 23:   // 弃食确认
					{
						if (DiscardTries >= 3)
						{
							Trace.AppendLine("弃食确认连续 " + DiscardTries + " 次没关掉面板,放弃交换");
							WantExchange = 0; DiscardTries = 0;
							Finish("升级行动失败: 弃食面板关不掉");
							return;
						}
						DiscardTries++;
						string nr = UiClickGo("NEXT");
						Trace.AppendLine("弃食确认 NEXT(" + DiscardTries + ") → " + (nr ?? "").Replace(Environment.NewLine, " "));
						Phase = 21; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 2:   // 按 picks 里的鸟 id 逐个放蛋
					{
						bool usePicks = Picks.Length > 0 && Picks[0] > 0;
						if (Need > 0 && MaxEggs < Need) MaxEggs = Need;   // 额度优先
						if (Phase2Log++ < 3) Trace.AppendLine("P2 进入 Pending_=" + Pending_ + " Placed=" + Placed + " Max=" + MaxEggs + " Need=" + Need + " picks=" + Picks.Length);
						int wantId = 0;
						// 【按 picks 顺序点，用完就停，不自动补】
						if (Placed >= MaxEggs || (usePicks && Pending_ >= Picks.Length))
						{ Trace.AppendLine("选蛋完成 共" + Placed + "个（额度 " + Need + "）"); Phase = 3; NextStep = now + Math.Max(300, 1000); return; }
						if (usePicks) { wantId = Picks[Pending_]; }   // 【关键】不提前 ++，成功放蛋后才 ++
						else
						{
							wantId = PickBirdWithFreeSlot();
							if (wantId <= 0) { Trace.AppendLine("没有可放的鸟槽了"); Phase = 3; NextStep = now + Math.Max(300, 1000); return; }
						}
						int cap, eggsNow;
						int track = FindBirdTrack(wantId, out cap, out eggsNow);
						if (track < 0)
						{
							AutoFixed.Add("鸟 " + wantId + " 不在我方任意栖息地,已跳过");
							Trace.AppendLine("#" + (Pending_ + 1) + " " + wantId + " 找不到 → 跳过");
							if (usePicks) Pending_++;
							NextStep = now + Math.Max(300, 1000);
							return;
						}
						{ int lp0; LocalPlaced.TryGetValue(wantId, out lp0); if (eggsNow + lp0 >= cap) eggsNow = cap; }
						if (eggsNow >= cap)
						{
							AutoFixed.Add("鸟 " + wantId + " 蛋槽已满(" + eggsNow + "/" + cap + "),已跳过");
							Trace.AppendLine("#" + (Pending_ + 1) + " " + wantId + " 蛋槽满 → 跳过");
							if (usePicks) Pending_++;
							NextStep = now + Math.Max(300, 1000);
							return;
						}
						// 【直接点，不做单颗校验】全部点完再统一判断
						ClickId = wantId;
						EggsBeforeBird = eggsNow;
						string cr = ClickBirdStable(wantId);
						Trace.AppendLine("#" + (Pending_ + 1) + " 放蛋 " + wantId + "(" + track + ") " + cr);
						Placed++;
						{ int lp; LocalPlaced.TryGetValue(wantId, out lp); LocalPlaced[wantId] = lp + 1; }
						if (usePicks) Pending_++;
						Phase = 2; NextStep = now + Math.Max(500, 1000);   // 直接下一只
						return;
					}
					case 3:
					{
						Trace.AppendLine("继续");
						UiClickGo("NEXT");
						Phase = 4; NextStep = now + Math.Max(1200, 1000);
						return;
					}
					case 4:   // 有余额弹窗 → 暂停，让模型决定
					{
						string mask = FindPromptText("仍然可以产下鸟蛋");
						if (mask == null) mask = FindPromptText("产下鸟蛋");
						bool hasSkip = FindPromptText("跳过") != null;
						int curNeed = Need;
						if (curNeed <= 0)
						{
							nint dNow = DecisionOf("LayEggsOnMats_Decision");
							int noff;
							if (Ok(dNow) && FieldOffDeep(dNow, "numberOfEggs", out noff)) curNeed = I(dNow, noff);
						}
						bool quotaFull = curNeed > 0 && Placed >= curNeed;
						if (hasSkip && !quotaFull)
						{
							// 若已经决定跳过 → 点掉
							if (NeedDecision == 1)
							{
								Trace.AppendLine("决定跳过 → 点「跳过」提交已放的");
								UiClickEx("跳过");
								NeedDecision = -1;
								Phase = 5; NextStep = now + Math.Max(1200, 1000);
								return;
							}
							// 否则暂停等决定
							int remain = curNeed - Placed;
							Paused = true;
							Finish("[需要决定]还有 " + remain + " 个额度没放（可能蛋槽已满/鸟限制）"
								+ Environment.NewLine + "  A) 跳过提交已放的 → lay_eggs(decision=1)"
								+ Environment.NewLine + "  B) 继续放 → lay_eggs(picks=[鸟id...])"
								+ Environment.NewLine + HabitatEggLines());
							return;
						}
						Phase = 5; NextStep = now + Math.Max(300, 1000);
						return;
					}
					case 5:
					{
						nint me = MyPlayerObj();
						int total = 0, totalCap = 0;
						if (Ok(me))
						{
							foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
							{
								nint track = FieldObj(me, tk);
								if (!Ok(track)) continue;
								foreach (nint b in Objs(FP(track, "Birds")))
								{
									int bid = BirdId(b);
									if (bid <= 0) continue;
									total += ObscF(b, "eggs");
									totalCap += GetCard(bid).Eggs;
								}
							}
						}
						Finish("[下蛋完成] 放了=" + Placed + "/" + (Need < 0 ? "?" : Need.ToString()) + " 我方总蛋:" + total + "/" + totalCap
							+ Environment.NewLine + HabitatEggLines());
						return;
					}
				}
			}
			catch (Exception ex) { Finish("[下蛋_err]: 下蛋异常 Phase=" + Phase + ": " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + Trace); }
		}

		private static void Finish(string text)
		{
			Result = text; Pending = false; Done.Set();
		}
	}
}
