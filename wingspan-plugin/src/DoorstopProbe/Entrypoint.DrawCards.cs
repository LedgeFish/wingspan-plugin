// 对应工具：draw_cards　md：docs/工具文档/12-工具-draw_cards.md
// ❌ 该工具尚未验收（切行修复后未复测）。改动前再次确认。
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
	internal static class DrawPick
	{
		internal static volatile bool Pending;
		private static readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
		private static readonly StringBuilder Trace = new StringBuilder();
		private static string Result = "";
		private static long Deadline, NextStep;
		private static int Phase;
		private static string[] Picks = new string[0];
		private static int Pending_ = 0;      // 已执行到第几个 pick
		private static int Placed;
		private static bool InfoOnly;
		private static int Need, HandBefore = -1;
		private static int FinalDone = -1, FinalNeed = -1;   // 收尾前的额度快照（Phase 7 用，避免读到新窗口）
		private static int DeckBefore = -1, DeckRetry = 0;
		private static int TrayTakenBefore = -1, TrayHandBefore = -1;
		private static int TrayIdPending;
		private static bool TrayFallbackDeck;   // 托盘失败后是否已退过牌堆
		private static bool DeckExhausted;      // 牌堆抽到上限（无可用选项）
		private static bool WantRefresh, CanRefresh, RefreshUsed;
		private static int EggTrack = -1;      // 弃蛋时当前所在行
		private static int EggBirdId;          // 要弃蛋的鸟
		private static string WantDiscardShown = "";
		private static long LastStartMs;
		private static int WantExchange;      // 1蛋/1蜜换1卡，换几次
		private static int ExchTries;
		private static readonly List<int> Tray = new List<int>();
		private static readonly List<string> AutoFixed = new List<string>();

		internal static string RunInfo(int timeoutMs)
		{
			lock (typeof(DrawPick))
			{
				if (Pending) return "抽牌已在执行中";
				Trace.Clear(); Result = ""; Phase = 0; InfoOnly = true; Picks = new string[0];
				WantRefresh = false; CanRefresh = false; RefreshUsed = false;
				Pending_ = 0; Placed = 0; Tray.Clear();
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "draw_cards超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		internal static string Run(string[] picks, bool refresh, int timeoutMs, int exchange = 0)
		{
			lock (typeof(DrawPick))
			{
				if (Pending)
				{
					// 卡死超过 2 分钟强制重置
					if (NowMs() - LastStartMs > 120000) { Pending = false; Trace.AppendLine("上次执行卡死,已强制重置"); }
					else return "抽牌已在执行中";
				}
				LastStartMs = NowMs();
				Trace.Clear(); Result = ""; Phase = 0; InfoOnly = false;
				Picks = picks ?? new string[0];
				WantRefresh = refresh; CanRefresh = false; RefreshUsed = false;
				WantExchange = exchange; ExchTries = 0;
				Pending_ = 0; Placed = 0; Tray.Clear(); AutoFixed.Clear(); FinalDone = -1; FinalNeed = -1;
				DeckExhausted = false; TrayFallbackDeck = false; DeckRetry = 0;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "draw_cards超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		// ── 供 Settle 复用：处理一步抽牌（托盘优先，其次牌堆），额度满则 NEXT ──
		internal static string AutoOne()
		{
			nint d = CurrentDecision();
			if (!Ok(d)) return "no decision";
			var q = Quota.Read(d);
			if (q.Has && q.Satisfied) return "NEXT " + (UiClickGo("NEXT") ?? "").Replace(Environment.NewLine, " ");
			ReadTray2();
			if (Tray.Count > 0)
			{
				int id = Tray[0];
				string r = ClickById(id);
				if (r != null && r.IndexOf("没找到", StringComparison.Ordinal) < 0) Tray.RemoveAt(0);
				return "tray " + id + " " + (r ?? "");
			}
			return "deck " + PressMethod(d, "OnDeckSelected");
		}
		private static string Cls(nint d) { return Ok(d) ? (SafeClassName(RP(d)) ?? "") : ""; }

		// 按字段名点按钮（DrawBirds_Decision 上的能力按钮）
		private static string PressBtn(nint d, string field)
		{
			int off;
			if (!Ok(d) || !FieldOffDeep(d, field, out off)) return "无字段 " + field;
			nint btn = P(d, off);
			if (!Ok(btn)) return "字段为空 " + field;
			nint onClick = FieldOff(RP(btn), "m_OnClick", out off) ? P(btn, off) : 0;
			if (Ok(onClick))
			{
				nint inv = il2cpp_class_get_method_from_name(RP(onClick), "Invoke", 0);
				if (inv != 0) { il2cpp_runtime_invoke(inv, onClick, null, out nint e0); return field + " exc=" + e0.ToString("X"); }
			}
			nint m = il2cpp_class_get_method_from_name(RP(btn), "OnPointerClick", 1);
			if (m != 0) { il2cpp_runtime_invoke(m, btn, new nint[1] { MakePointerEventData() }, out nint e1); return field + " exc=" + e1.ToString("X"); }
			return "无法触发 " + field;
		}

		// 读游戏"实际已选托盘卡数"（_cardsTakenFromTray.count）
		// 已从牌堆抽了几张（_cardsDrawnFromDeck.count）
		private static int ReadDeckDrawn()
		{
			nint d = CurrentDecision();
			if (!Ok(d)) return -1;
			int off;
			if (!FieldOffDeep(d, "_cardsDrawnFromDeck", out off)) return -1;
			nint lst = P(d, off);
			return Ok(lst) ? I(lst, 12) : -1;
		}




		// 候选来源优先级：cardsToChooseFrom → Tray → cardsFromHandToTuck
		// 返回用的是哪个来源（提示文案据此变化,不再一律叫"托盘"）
		private static string TraySource = "Tray";

		private static void ReadTray2()
		{
			Tray.Clear();
			// DrawCardsChooseOneKeepOrTuck 这类窗口的候选是"牌堆临时抽出的 N 张",
			// 存在 cardsToChooseFrom (List<int>) 里，既不在 Tray 也不在 BirdTray 场景下。
			{
				nint dd0 = CurrentDecision();
				int cfOff;
				if (Ok(dd0) && FieldOffDeep(dd0, "cardsToChooseFrom", out cfOff))
				{
					nint cfList = P(dd0, cfOff);
					if (Ok(cfList))
					{
						var hand0 = Eggs.MyHandIds();
						// 已选进 chosenCardViews 的也要排除（它们已经从候选里拿走了）
						var chosen0 = new HashSet<int>();
						int cvOff0;
						if (FieldOffDeep(dd0, "chosenCardViews", out cvOff0))
						{
							nint cvl = P(dd0, cvOff0);
							if (Ok(cvl))
							{
								nint cvi = P(cvl, 8);
								int cvn = I(cvl, 12);
								if (Ok(cvi))
								{
									nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
									for (int ci2 = 0; ci2 < cvn && ci2 < 20; ci2++)
									{
										nint cvw = (nint)Marshal.ReadInt32((nint)(cvi.ToInt32() + 16 + ci2 * 4));
										if (!PlausibleObj(cvw)) continue;
										nint cvg = getGoOf(cvw);
										string cvm = Ok(cvg) ? (SafeName(gnm, cvg) ?? "") : "";
										int u2 = cvm.LastIndexOf('_');
										if (u2 <= 0) continue;
										int v2;
										if (int.TryParse(cvm.Substring(u2 + 1).Replace("(Clone)", "").Trim(), out v2)) chosen0.Add(v2);
									}
								}
							}
						}
						int cn0 = I(cfList, 12);
						nint citems = P(cfList, 8);
						if (Ok(citems))
						{
							for (int ci = 0; ci < cn0 && ci < 20; ci++)
							{
								int cid = (int)Marshal.ReadInt32((nint)(citems.ToInt32() + 16 + ci * 4));
								if (cid <= 0 || hand0.Contains(cid) || chosen0.Contains(cid)) continue;
								if (!Tray.Contains(cid)) Tray.Add(cid);
							}
						}
						TraySource = "cardsToChooseFrom";
						if (Tray.Count > 0) return;   // 这个来源优先
					}
				}
			}
			// 已被本窗口选中的卡 id（_cardsTakenFromTray 里的 BirdCardView）
			var takenIds = new HashSet<int>();
			nint dd = CurrentDecision();
			if (Ok(dd))
			{
				int toff;
				if (FieldOffDeep(dd, "_cardsTakenFromTray", out toff))
				{
					nint lst0 = P(dd, toff);
					if (Ok(lst0))
					{
						nint getName0 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
						int n0 = I(lst0, 12);
						// List 元素必须先取 _items 指针(+8)，元素在 items+16+i*4。
						// 已抽进手牌的卡排除不掉，仍然留在托盘候选里。
						nint items0 = P(lst0, 8);
						if (!Ok(items0)) { n0 = 0; }
						for (int k0 = 0; k0 < n0 && k0 < 20; k0++)
						{
							nint item = (nint)Marshal.ReadInt32((nint)(items0.ToInt32() + 16 + k0 * 4));
							if (!Ok(item)) continue;
							nint igo = getGoOf(item);
							string inm = Ok(igo) ? (SafeName(getName0, igo) ?? "") : "";
							int us0 = inm.LastIndexOf('_');
							if (us0 <= 0) continue;
							int tid;
							if (int.TryParse(inm.Substring(us0 + 1).Replace("(Clone)", "").Trim(), out tid)) takenIds.Add(tid);
						}
					}
				}
			}
			var mine = new HashSet<int>();
			nint me = MyPlayerObj();
			if (Ok(me))
			{
				foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
				{
					nint t = FieldObj(me, tk);
					if (!Ok(t)) continue;
					foreach (nint b in Objs(FP(t, "Birds"))) mine.Add(BirdId(b));
				}
				foreach (int id in Ints(FP(me, "BirdCards"))) mine.Add(id);
			}
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				if ((SafeClassName(RP(c)) ?? "").IndexOf("BirdCardView", StringComparison.Ordinal) < 0) continue;
				string nm = SafeName(getName, getGoOf(c)) ?? "";
				int us = nm.LastIndexOf('_');
				if (us <= 0) continue;
				int id;
				if (!int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id) || id <= 0) continue;
				if (mine.Contains(id)) continue;
				if (takenIds.Contains(id)) continue;      // 已选中（还没提交）的也算"抽走了"
				if (nm.IndexOf("Preview", StringComparison.OrdinalIgnoreCase) >= 0) continue;  // 排除预览卡
				if (nm.IndexOf("Discard", StringComparison.OrdinalIgnoreCase) >= 0) continue;  // 排除弃牌堆
				if (!Tray.Contains(id)) Tray.Add(id);
			}
		}



		// 候选清点 + 候选清单（给模型挑，不替它挑）
		internal static int CandidateCount()
		{
			try { ReadTray2(); return Tray.Count; } catch { return 0; }
		}
		
		internal static string CandidateReport()
		{
			var sb = new StringBuilder();
			try
			{
				ReadTray2();
				sb.AppendLine("  候选来源=" + TraySource + ",共 " + Tray.Count + " 张: ");
				for (int i = 0; i < Tray.Count; i++)
				{
					var rec = GetCard(Tray[i]);
					sb.AppendLine("    id=" + Tray[i] + " " + BirdZh(Tray[i])
						+ " | 栖息地:" + rec.Habitats
						+ " | 费用:" + CostZh(rec.Food)
						+ " | 巢:" + rec.Nest + " 蛋容" + rec.Eggs + " | " + rec.Points + "分");
					}
				if (Tray.Count == 0) sb.AppendLine("    （没有候选）");
			}
			catch (Exception ex) { sb.AppendLine("  候选读取异常: " + ex.Message); }
			return sb.ToString();
		}
		private static string TrayReport(nint d, bool usedExchange)
		{
			var sb = new StringBuilder();
			int baseN = usedExchange ? Math.Max(1, Need - 1) : Need;
			sb.AppendLine("[抽牌面板]当前一共可以抽取 " + Need + " 张鸟类卡"
				+ (usedExchange ? "（基础 " + baseN + " 张 + 鸟蛋/花蜜交换的额外 1 张）" : "") + "。");
			sb.AppendLine("填写方式: draw_cards(picks=[...])");
			sb.AppendLine("  · 填鸟类卡对应的 id 数字（如 \"157\"）→ 从托盘拿这一张");
			sb.AppendLine("  · 填 \"rd\" → 从牌堆随机抽一张");
			sb.AppendLine("  · 参数个数 = 你打算拿几张,最多 " + Need + " 个,不要多填");
			sb.AppendLine("  · 参数少于 " + Need + " 个也行: 选完会弹「想要跳过」,再调 ability_settle(action=skip) 放弃剩余");
			sb.AppendLine("建议: 先想清楚需要什么卡（栖息地/费用/分数/能力）,再决定填几个、填哪些。");
			sb.AppendLine();
			sb.AppendLine("候选: ");
			for (int i = 0; i < Tray.Count; i++)
			{
				var rec = GetCard(Tray[i]);
				sb.AppendLine("  #" + (i + 1) + " id=" + Tray[i] + " " + BirdZh(Tray[i])
					+ " | 栖息地:" + rec.Habitats + " | 费用:" + CostZh(rec.Food)
					+ " | 巢:" + rec.Nest + " 蛋容" + rec.Eggs + " | " + rec.Points + "分");
				string pl = PowerLine(Tray[i]);
				if (!string.IsNullOrEmpty(pl)) sb.AppendLine("      " + pl);
			}
			if (Tray.Count == 0) sb.AppendLine("  （托盘没有卡了）");
			sb.AppendLine("  #牌堆随机抽取一张_rd");
			return sb.ToString();
		}

		// 找鸟在第几行（0森林 1草原 2湿地）
		private static int FindBirdTrackD(int id, out int eggs)
		{
			eggs = 0;
			try
			{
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
						return i;
					}
				}
			}
			catch { }
			return -1;
		}

		// 托盘卡在 DrawBirds 面板上 OnPointerClick 不生效，必须调 OnCardSelected(索引)。
		// 索引来自 BirdCardView 在 BirdTray 下的枚举顺序（不做排序，保持实例顺序）。
		private static int TrayIndexOf(int id)
		{
			try
			{
				nint cls = ClassAny("", "BirdCardView");
				if (cls == 0) return -1;
				nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
				string suffix = "_" + id + "(Clone)";
				int idx = 0;
				foreach (nint c in FindAllOf(cls))
				{
					if (!PlausibleObj(c) || !InHier(c)) continue;
					nint go = getGoOf(c);
					if (!Ok(go)) continue;
					string nm = SafeName(getName, go) ?? "";
					if (nm.Length == 0) continue;
					nint tr = InvokeInstance0(getTr, c);
					if (!Ok(tr) || !AncestorNameContains(tr, "BirdTray", 6)) continue;
					if (nm.EndsWith(suffix, StringComparison.Ordinal)) return idx;
					idx++;
				}
			}
			catch { }
			return -1;
		}

		internal static string ClickById(int id)
		{
			// 已经在手牌里的卡绝不能再当托盘候选点：
			// 点了会被游戏判为无效选择 → 弹「想要跳过」→ 整条链卡死。
			var handNow = Eggs.MyHandIds();
			if (handNow.Contains(id)) return "拒绝: " + id + " 已在手牌里,不是托盘候选";
			// ① 托盘卡：OnCardSelected(index)
			int ti = TrayIndexOf(id);
			if (ti >= 0)
			{
				nint d = CurrentDecision();
				if (Ok(d))
				{
					nint m = il2cpp_class_get_method_from_name(RP(d), "OnCardSelected", 1);
					if (m != 0)
					{
						il2cpp_runtime_invoke(m, d, new nint[1] { BoxInt(ti) }, out nint e);
						return "托盘[" + ti + "] OnCardSelected exc=" + e.ToString("X");
					}
				}
			}
			// ①.5 cardsToChooseFrom 类窗口（牌堆临时抽出的 N 张）：
			// 候选不在 BirdTray 下，按 id 找 BirdCardView 直接调 OnCardSelected(BirdCardView)。
			{
				nint d0 = CurrentDecision();
				int cfOff0;
				if (Ok(d0) && FieldOffDeep(d0, "cardsToChooseFrom", out cfOff0))
				{
					nint cls0 = ClassAny("", "BirdCardView");
					nint getName0 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
					string suffix0 = "_" + id + "(Clone)";
					if (cls0 != 0)
					{
						foreach (nint c0 in FindAllOf(cls0))
						{
							if (!PlausibleObj(c0) || !InHier(c0)) continue;
							nint go0 = getGoOf(c0);
							if (!Ok(go0)) continue;
							string nm0 = SafeName(getName0, go0) ?? "";
							if (!nm0.EndsWith(suffix0, StringComparison.Ordinal)) continue;
							nint m0 = il2cpp_class_get_method_from_name(RP(d0), "OnCardSelected", 1);
							if (m0 == 0) break;
							il2cpp_runtime_invoke(m0, d0, new nint[1] { c0 }, out nint e0);
							return "cardsToChooseFrom[" + id + "] OnCardSelected(BirdCardView) exc=" + e0.ToString("X");
						}
					}
				}
			}
			// ② 兜底：按 GO 名点
			if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
			string en;
			if (BirdEn.TryGetValue(id, out en) && !string.IsNullOrEmpty(en))
			{
				string r = UiClickGo(en + "(Clone)");
				if (r != null && r.IndexOf("没找到", StringComparison.Ordinal) < 0) return r.Replace(Environment.NewLine, " ");
			}
			return "没找到 id=" + id + (ti < 0 ? "（托盘里也没有）" : "");
		}

		private static string PressMethod(nint d, string name)
		{
			if (!Ok(d)) return "无决策";
			nint m = il2cpp_class_get_method_from_name(RP(d), name, 0);
			if (m == 0) return "决策上没有 " + name + "/0";
			il2cpp_runtime_invoke(m, d, null, out nint e);
			return name + "() exc=" + e.ToString("X");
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
						nint d = CurrentDecision();
						string cn = Cls(d);
						if (cn.IndexOf("DrawBirds", StringComparison.Ordinal) >= 0) { Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
						nint me = MyPlayerObj();
						HandBefore = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
						nint m = il2cpp_class_get_method_from_name(RP(d), "DrawBirds", 0);
						if (m != 0) il2cpp_runtime_invoke(m, d, null, out nint e0);
						Phase = 9; NextStep = now + Math.Max(600, 1000); Deadline = now + 30000;
						return;
					}
					case 9:
					{
						string cn = Cls(CurrentDecision());
						if (cn.IndexOf("DrawBirds", StringComparison.Ordinal) >= 0) { Trace.AppendLine("已在湿地,直接进面板"); Phase = 1; NextStep = now + Math.Max(150, 1000); return; }
						Trace.AppendLine("不在湿地 → 切行 ButtonWetland → 再调 DrawBirds()（只点一次）");
						UiClickGo("ButtonWetland");
						// 与 lay_eggs / gain_foods 同步：切行后立刻关一次教学框，避免它吃掉后面的点击
						{
							string tdW = DismissHabTutorial();
							if (tdW.Length > 0) Trace.AppendLine("    → " + tdW);
						}
						Phase = 10; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 10:
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("ChooseAction", StringComparison.Ordinal) >= 0)
						{
							nint m = il2cpp_class_get_method_from_name(RP(d), "DrawBirds", 0);
							if (m != 0) il2cpp_runtime_invoke(m, d, null, out nint e1);
						}
						Phase = 1; NextStep = now + Math.Max(800, 1000);
						return;
					}
					case 1:
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("DrawBirds", StringComparison.Ordinal) < 0) { NextStep = now + Math.Max(250, 1000); return; }
						int off;
						Need = FieldOffDeep(d, "_amountToChoose", out off) ? I(d, off) : 1;
						ReadTray2();
						Trace.AppendLine("面板就绪 额度=" + Need + " 托盘=" + string.Join(",", Tray.ConvertAll(x => x.ToString()).ToArray()));
						bool usedEx = false;
						int uoff;
						if (FieldOffDeep(d, "_isDiscardNectarOrEggToGainCardUsed", out uoff)) usedEx = I(d, uoff) != 0;
						// 【优化】刷新能力（OE 湿地：1食换自动刷新托盘）
						int roff;
						CanRefresh = FieldOffDeep(d, "DiscardFoodToResetTrayButton", out roff) && Ok(P(d, roff));
						RefreshUsed = FieldOffDeep(d, "_discardFoodToResetTrayUsed", out roff) && I(d, roff) != 0;
						Trace.AppendLine("刷新能力=" + (CanRefresh ? (RefreshUsed ? "已使用" : "可用") : "无"));
									string dcHint = "[填参格式] picks=[\"rd\", <托盘卡id>]（rd=从牌堆抽）\n  示例: draw_cards(picks=[\"rd\",\"rd\"])";
			if (InfoOnly) { Finish(TrayReport(d, usedEx) + Environment.NewLine + dcHint); return; }
						if (Picks.Length == 0) { Finish(TrayReport(d, usedEx)); return; }
						if (Picks.Length > Need) Trace.AppendLine("参数 " + Picks.Length + " 个超过额度 " + Need + ",只执行前 " + Need + " 个");
						// 【交换】1蛋/1蜜换1卡
						if (WantExchange > 0)
						{
							bool exUsed = FieldOffDeep(d, "_isDiscardNectarOrEggToGainCardUsed", out roff) && I(d, roff) != 0;
							bool exBtn = FieldOffDeep(d, "DiscardNectarOrEggToGainCardButton", out roff) && Ok(P(d, roff));
							if (exBtn && !exUsed) { Trace.AppendLine("先交换: 1蛋/1蜜换1卡（还剩 " + WantExchange + " 次）"); Phase = 20; NextStep = now + Math.Max(300, 1000); return; }
							Trace.AppendLine("交换按钮不可用（used=" + exUsed + " btn=" + exBtn + "）,跳过");
							WantExchange = 0;
						}
						if (WantRefresh && CanRefresh && !RefreshUsed)
						{
							Trace.AppendLine("先刷新托盘 → 点 DiscardFoodToResetTrayButton");
							Phase = 2; NextStep = now + Math.Max(150, 1000);
							return;
						}
						Phase = 4; NextStep = now + Math.Max(150, 1000);
						return;
					}
					case 20:   // 点 1蛋/1蜜换1卡
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("DrawBirds", StringComparison.Ordinal) < 0) { Finish("交换: 面板已不在"); return; }
						// 优先按 GO 名点 EggOrNectarToGainMore，退字段按钮
						string r0 = UiClickGo("EggOrNectarToGainMore");
						Trace.AppendLine("点 EggOrNectarToGainMore → " + (r0 ?? "").Replace(Environment.NewLine, " "));
						if (r0 != null && r0.IndexOf("没找到", StringComparison.Ordinal) >= 0)
						{
							string r1 = PressBtn(d, "DiscardNectarOrEggToGainCardButton");
							Trace.AppendLine("退字段按钮 → " + r1);
						}
						Phase = 21; NextStep = now + Math.Max(1000, 1000);
						return;
					}
					case 21:   // 等交换生效 / 处理弃蛋弃蜜面板
					{
						nint d = CurrentDecision();
						string cn = Cls(d);
						// 【弃蛋/弃蜜面板】勾选一个 → 继续
						if (cn.IndexOf("DiscardNectarOrEggToGainCard", StringComparison.Ordinal) >= 0)
						{
							int off21;
							int totalEggs = 0, nectar = 0;
							try
							{
								nint me0 = MyPlayerObj();
								if (Ok(me0))
								{
									foreach (string tk0 in new string[] { "_hf", "_hg", "_hw" })
									{
										nint tr0 = FieldObj(me0, tk0);
										if (!Ok(tr0)) continue;
										foreach (nint b0 in Objs(FP(tr0, "Birds"))) totalEggs += ObscF(b0, "eggs");
									}
									nint pf0 = FieldObj(me0, "_pf");
									if (Ok(pf0) && FieldOffDeep(pf0, "_nectar", out off21)) { int v0 = I(pf0, off21) ^ I(pf0, off21 + 4); if (v0 < 0 || v0 > 30) v0 = I(pf0, off21 + 12); nectar = v0; }
								}
							}
							catch { }
							Trace.AppendLine("弃蛋/弃蜜面板: 蛋共 " + totalEggs + " 个,蜜 " + nectar + " 个");
							string want = "egg";
							if (want == "nectar" && nectar <= 0) { Trace.AppendLine("  没蜜 → 改弃蛋"); want = "egg"; }
							if (want == "egg" && totalEggs <= 0) { Trace.AppendLine("  没蛋 → 改弃蜜"); want = "nectar"; }
							WantDiscardShown = want;
							nint tg = P(d, want == "egg" ? 112 : 108);
							if (Ok(tg) && Ok(RP(tg)) && InHier(tg))
							{
								nint setOn = il2cpp_class_get_method_from_name(RP(tg), "set_isOn", 1);
								if (setOn != 0) { il2cpp_runtime_invoke(setOn, tg, new nint[1] { BoxBool(true) }, out nint e21); Trace.AppendLine("勾选「" + (want == "egg" ? "丢弃蛋" : "花费蜜") + "」exc=" + e21.ToString("X")); }
							}
							string nr21 = UiClickGo("NEXT");
							Trace.AppendLine("继续 NEXT → " + (nr21 ?? "").Replace(Environment.NewLine, " "));
							Phase = 22; NextStep = now + Math.Max(1000, 1000);
							return;
						}
						if (cn.IndexOf("DrawBirds", StringComparison.Ordinal) < 0)
						{
							Trace.AppendLine("交换后进入新窗口: " + (cn.Length == 0 ? "无" : cn));
							if (ExchTries++ < 5) { Phase = 21; NextStep = now + Math.Max(800, 1000); return; }
							Trace.AppendLine("交换未生效,放弃");
							WantExchange = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						int off, amt = FieldOffDeep(d, "_amountToChoose", out off) ? I(d, off) : -1;
						bool exUsed = FieldOffDeep(d, "_isDiscardNectarOrEggToGainCardUsed", out off) && I(d, off) != 0;
						if (exUsed || amt > Need)
						{
							WantExchange--;
							Trace.AppendLine("交换成功（额度 " + Need + "→" + amt + "）剩 " + WantExchange + " 次");
							if (amt > 0) Need = amt;
							ExchTries = 0;
							Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						if (ExchTries++ < 3) { Phase = 21; NextStep = now + Math.Max(800, 1000); return; }
						Trace.AppendLine("交换未生效,放弃");
						WantExchange = 0; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 22:   // 选蛋 → 进入点鸟界面；选蜜 → 直接等额度
					{
						nint d = CurrentDecision();
						string cn = Cls(d);
						if (WantDiscardShown == "nectar")
						{
							// 蜜自动扣除，等额度变化
							int off, amt = FieldOffDeep(d, "_amountToChoose", out off) ? I(d, off) : -1;
							if (amt > Need) { WantExchange--; Trace.AppendLine("交换成功（额度 " + Need + "→" + amt + "）剩 " + WantExchange + " 次"); Need = amt; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
							if (ExchTries++ < 5) { Phase = 22; NextStep = now + Math.Max(800, 1000); return; }
							WantExchange = 0; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
							return;
						}
						// 选蛋：查找点鸟界面
						if (cn.IndexOf("DiscardEgg", StringComparison.Ordinal) >= 0 || cn.IndexOf("EggFromHabitat", StringComparison.Ordinal) >= 0)
						{
							// 输出鸟和蛋
							try
							{
								nint me0 = MyPlayerObj();
								string[] hn22 = { "森林", "草原", "湿地" };
								string[] tk22 = { "_hf", "_hg", "_hw" };
								for (int ti = 0; ti < 3; ti++)
								{
									nint tr0 = Ok(me0) ? FieldObj(me0, tk22[ti]) : 0;
									if (!Ok(tr0)) continue;
									foreach (nint b0 in Objs(FP(tr0, "Birds")))
									{
										int bid = BirdId(b0);
										int beg = ObscF(b0, "eggs");
										if (bid > 0 && beg > 0) Trace.AppendLine("    " + hn22[ti] + " " + BirdZh(bid) + "_" + bid + " 蛋" + beg);
									}
								}
							}
							catch { }
							// 【自动点第一只有蛋的鸟】
							int pickBird = 0;
							try
							{
								nint me0 = MyPlayerObj();
								foreach (string tk0 in new string[] { "_hf", "_hg", "_hw" })
								{
									nint tr0 = Ok(me0) ? FieldObj(me0, tk0) : 0;
									if (!Ok(tr0)) continue;
									foreach (nint b0 in Objs(FP(tr0, "Birds"))) { if (BirdId(b0) > 0 && ObscF(b0, "eggs") > 0) { pickBird = BirdId(b0); break; } }
									if (pickBird > 0) break;
								}
							}
							catch { }
							if (pickBird <= 0) { Trace.AppendLine("没有带蛋的鸟,放弃交换"); WantExchange = 0; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
							// 【先切到鸟所在行】和下蛋一致
							EggBirdId = pickBird;
							int eggs22, tr22 = FindBirdTrackD(pickBird, out eggs22);
							if (tr22 >= 0 && EggTrack != tr22)
							{
								string btn22 = tr22 == 0 ? "ButtonForest" : (tr22 == 1 ? "ButtonGrass" : "ButtonWetland");
								UiClickGo(btn22);
								EggTrack = tr22;
								Trace.AppendLine("弃蛋: 切到 " + (tr22 == 0 ? "森林" : tr22 == 1 ? "草原" : "湿地") + " → 等 1s");
								Phase = 24; NextStep = now + Math.Max(1000, 1000);
								return;
							}
							string cr22 = ClickBirdByIdGlobal(pickBird);
							Trace.AppendLine("弃蛋 → 点鸟 " + BirdZh(pickBird) + "_" + pickBird + " " + cr22);
							string nr22 = UiClickGo("NEXT");
							Trace.AppendLine("弃蛋确认 NEXT → " + (nr22 ?? "").Replace(Environment.NewLine, " "));
							Phase = 23; NextStep = now + Math.Max(1000, 1000);
							return;
						}
						if (ExchTries++ < 5) { Phase = 22; NextStep = now + Math.Max(800, 1000); return; }
						WantExchange = 0; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 24:   // 切行后点鸟弃蛋
					{
						int eggs24, tr24 = FindBirdTrackD(EggBirdId, out eggs24);
						if (tr24 < 0 || eggs24 <= 0) { Trace.AppendLine("切行后鸟不可用,放弃"); WantExchange = 0; EggTrack = -1; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
						string cr24 = ClickBirdByIdGlobal(EggBirdId);
						Trace.AppendLine("弃蛋 → 点鸟 " + BirdZh(EggBirdId) + "_" + EggBirdId + " " + cr24);
						string nr24 = UiClickGo("NEXT");
						Trace.AppendLine("弃蛋确认 NEXT → " + (nr24 ?? "").Replace(Environment.NewLine, " "));
						EggTrack = -1;
						Phase = 23; NextStep = now + Math.Max(1000, 1000);
						return;
					}
					case 23:   // 弃蛋后等额度变化
					{
						nint d = CurrentDecision();
						string cn = Cls(d);
						if (cn.IndexOf("DrawBirds", StringComparison.Ordinal) >= 0)
						{
							int off, amt = FieldOffDeep(d, "_amountToChoose", out off) ? I(d, off) : -1;
							if (amt > Need || amt > 0) { WantExchange--; Trace.AppendLine("交换成功（额度 " + Need + "→" + amt + "）剩 " + WantExchange + " 次"); if (amt > 0) Need = amt; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000); return; }
						}
						if (ExchTries++ < 6) { Phase = 23; NextStep = now + Math.Max(800, 1000); return; }
						Trace.AppendLine("弃蛋后额度未变,放弃");
						WantExchange = 0; ExchTries = 0; Phase = 1; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 2:   // 点刷新按钮
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("DrawBirds", StringComparison.Ordinal) < 0) { Finish("刷新: 面板已不在" + Environment.NewLine + Trace); return; }
						Trace.AppendLine("刷新托盘 → " + PressBtn(d, "DiscardFoodToResetTrayButton"));
						WantRefresh = false;   // 只刷一次
						Phase = 3; NextStep = now + Math.Max(900, 1000);
						return;
					}
					case 3:   // 等刷新生效，重读面板后回到执行
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("DrawBirds", StringComparison.Ordinal) < 0) { NextStep = now + Math.Max(250, 1000); return; }
						int off3;
						Need = FieldOffDeep(d, "_amountToChoose", out off3) ? I(d, off3) : Need;
						ReadTray2();
						Trace.AppendLine("刷新后 额度=" + Need + " 托盘=" + string.Join(",", Tray.ConvertAll(x => x.ToString()).ToArray()));
						Phase = 4; NextStep = now + Math.Max(200, 1000);
						return;
					}
					case 4:   // 执行第 Pending_ 个 pick
					{
						// 额度以游戏实时值为准（增量调用时本地计数不可靠）
						var q4 = Quota.Read(CurrentDecision());
						bool quotaFull = q4.Has ? q4.Satisfied : (Pending_ >= Need);
						if (Pending_ >= Picks.Length || quotaFull) { Phase = 5; NextStep = now + Math.Max(200, 1000); return; }
						string pick = (Picks[Pending_] ?? "").Trim().ToLowerInvariant();
						if (pick == "rd" || pick == "random")
						{
							DeckBefore = ReadDeckDrawn();
							Trace.AppendLine("#" + (Pending_ + 1) + " 牌堆随机(before=" + DeckBefore + ") → " + PressMethod(CurrentDecision(), "OnDeckSelected"));
							Phase = 41; NextStep = now + Math.Max(1500, 1000);   // 等展示出来
							return;
						}
						int id;
						if (!int.TryParse(pick, out id) || id <= 0)
						{
							AutoFixed.Add("「" + (Picks[Pending_] ?? "") + "」无法识别（只接受数字 id 或 rd）,请重新填写");
							Trace.AppendLine("#" + (Pending_ + 1) + " 参数无效(" + pick + ") → 跳过");
							Pending_++;
							Phase = 4; NextStep = now + Math.Max(300, 1000);
							return;
						}
						if (!Tray.Contains(id)) { ReadTray2(); }
						if (!Tray.Contains(id))
						{
							// 【不自动 rd】记录待重选，跳过这一项
							AutoFixed.Add("「" + id + "」不在候选（来源 " + TraySource + ",当前候选: "
								+ (Tray.Count == 0 ? "空" : string.Join(",", Tray.ConvertAll(x => x.ToString()).ToArray()))
								+ "）,请重新选择");
							Trace.AppendLine("#" + (Pending_ + 1) + " 候选(" + TraySource + ")里没有 " + id
								+ (Tray.Count == 0 ? "（候选为空）" : "（现有 " + string.Join(",", Tray.ConvertAll(x => x.ToString()).ToArray()) + "）")
								+ " → 跳过（最后会提示重选）");
							Pending_++;
							Phase = 4; NextStep = now + Math.Max(300, 1000);
							return;
						}
						string clickRes = ClickById(id);
						if (clickRes.StartsWith("拒绝", StringComparison.Ordinal))
						{
							// 托盘被拒不能就这么停——自动退到牌堆抽，这一张仍然能拿到。
							AutoFixed.Add("「" + id + "」" + clickRes + " → 已自动改抽牌堆");
							DeckBefore = ReadDeckDrawn();
							Trace.AppendLine("#" + (Pending_ + 1) + " " + clickRes + " → 自动改牌堆 OnDeckSelected(before=" + DeckBefore + ")");
							PressMethod(CurrentDecision(), "OnDeckSelected");
							Tray.Remove(id);
							Phase = 41; NextStep = now + Math.Max(1500, 1000);
							return;
						}
						TrayTakenBefore = Quota.Read(CurrentDecision()).Done;
						TrayHandBefore = Eggs.MyHandIds().Count;
						TrayIdPending = id;
						Trace.AppendLine("#" + (Pending_ + 1) + " 选托盘 " + BirdZh(id) + "_" + id + " → " + clickRes + ",待校验");
						Tray.Remove(id);
						Phase = 43; NextStep = now + Math.Max(800, 1000);
						return;
					}
					case 41:  // 验证这次牌堆抽牌是否真的计入，再确认
					{
						int after = ReadDeckDrawn();
						if (DeckBefore >= 0 && after >= 0 && after <= DeckBefore)
						{
							if (DeckRetry < 2)
							{
								DeckRetry++;
								Trace.AppendLine("#" + (Pending_ + 1) + " 牌堆抽牌未生效(count " + DeckBefore + "→" + after + "),重试 " + DeckRetry);
								PressMethod(CurrentDecision(), "OnDeckSelected");
								Phase = 41; NextStep = now + Math.Max(900, 1000);
								return;
							}
							// 连续抽不动说明这个窗口的抽牌上限到了（很多窗口 _amountToChoose=2
							// 是继承来的默认值，实际只能抽 1 张）。不再试后续 pick，直接收尾——
							// 已抽到的算数，额度不满如实报告，绝不点 NEXT 去撞跳过窗。
							Trace.AppendLine("#" + (Pending_ + 1) + " 牌堆抽牌连续失败 → 判定本窗口抽牌已达上限,收尾");
							AutoFixed.Add("牌堆抽到上限（第" + (Pending_ + 1) + "张起抽不动,游戏未计入）");
							DeckRetry = 0;
							DeckExhausted = true;          // 供 Phase 5 判断"无可用选项"
							Pending_ = Picks.Length;       // 不再试后续 pick
							Phase = 5; NextStep = now + Math.Max(400, 1000);
							return;
						}
						DeckRetry = 0;
						Trace.AppendLine("#" + (Pending_ + 1) + " 牌堆抽牌成功(count " + DeckBefore + "→" + after + "),确认 → " + (UiClickGo("NEXT") ?? "").Replace(Environment.NewLine, " "));
						Phase = 42; NextStep = now + Math.Max(1000, 1000);
						return;
					}
					case 43:  // 验证托盘点选是否真的生效
					{
						int takenNow = Quota.Read(CurrentDecision()).Done;
						int handNow = Eggs.MyHandIds().Count;
						if (takenNow > TrayTakenBefore || handNow > TrayHandBefore)
						{
							Trace.AppendLine("#" + (Pending_ + 1) + " 托盘选择生效（已选 " + TrayTakenBefore + "→" + takenNow
								+ ",手牌 " + TrayHandBefore + "→" + handNow + "）");
							Placed++; Pending_++;
							Phase = 4; NextStep = now + Math.Max(600, 1000);
							return;
						}
						// 没生效 → 先退一次牌堆；牌堆也试过了才停
						if (!TrayFallbackDeck)
						{
							TrayFallbackDeck = true;
							DeckBefore = ReadDeckDrawn();
							Trace.AppendLine("#" + (Pending_ + 1) + " 托盘 " + TrayIdPending + " 未生效 → 改抽牌堆(before=" + DeckBefore + ")");
							PressMethod(CurrentDecision(), "OnDeckSelected");
							Phase = 41; NextStep = now + Math.Max(1500, 1000);
							return;
						}
						// 没生效且牌堆也退过了：停下，别继续凑额度也别点 NEXT
						Finish("[抽牌_err]: 选托盘 " + TrayIdPending + " 没有生效（已选 " + TrayTakenBefore + "→" + takenNow
							+ ",手牌 " + TrayHandBefore + "→" + handNow + "）"
							+ Environment.NewLine + "  这类情况通常是候选里混进了不能选的卡（已抽走/手牌）,"
							+ Environment.NewLine + "  继续点会弹「想要跳过」把整条链卡死。已停止。"
							+ Environment.NewLine + "trace:" + Environment.NewLine + Trace);
						return;
					}
					case 42:  // 确认完成，进入下一个 pick
					{
						Placed++;
						Pending_++;
						Phase = 4; NextStep = now + Math.Max(600, 1000);
						return;
					}
					case 5:   // 收尾
					{
						// 【关键】统一用 Quota 判断额度，避免各处重复实现
						nint dq = CurrentDecision();
						var q5 = Quota.Read(dq);
						int doneCount = q5.Has ? q5.Done : Placed;
						int needCount = q5.Has ? q5.Need : Need;
						FinalDone = doneCount; FinalNeed = needCount;   // 快照，供 Phase 7 汇总
						if (doneCount < needCount)
						{
							// 【R44/R47】牌堆已抽到上限（无可用选项）时，额度就是做不到，
							// 按实际可达上限提交，而不是死等或点 NEXT 撞跳过窗。
							if (DeckExhausted)
							{
								HandleSkipPopup(true);
								Trace.AppendLine("额度 " + doneCount + "/" + needCount + ",但牌堆抽到上限（无可用选项）→ 按实际可达上限提交");
								UiClickGo("NEXT");
								Phase = 6; NextStep = now + Math.Max(1100, 1000);
								return;
							}
							HandleSkipPopup(true);   // 先清掉可能已弹出的跳过窗（点"不跳过"回面板）
							Finish(Quota.AskMessage(dq, "抽牌") + Environment.NewLine + "trace:" + Environment.NewLine + Trace);
							return;
						}
						HandleSkipPopup(true);
						Trace.AppendLine("收尾 NEXT → " + (UiClickGo("NEXT") ?? "").Replace(Environment.NewLine, " "));
						Phase = 6; NextStep = now + Math.Max(1100, 1000);
						return;
					}
					case 6:
					{
						nint d = CurrentDecision();
						string cn = Cls(d);
						if (cn.IndexOf("DrawBirds", StringComparison.Ordinal) >= 0)
						{
							UiClickGo("NEXT");
							Phase = 7; NextStep = now + Math.Max(900, 1000);
							return;
						}
						Phase = 7; NextStep = now + Math.Max(150, 1000);
						return;
					}
					case 7:
					{
						nint me = MyPlayerObj();
						int handNow = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
						nint d7 = CurrentDecision();
						var q7 = Quota.Read(d7);
						// 收尾后决策可能已切到下一个窗口，这里必须用收尾前的快照
						int done7 = FinalDone >= 0 ? FinalDone : (q7.Has ? q7.Done : Placed);
						int need7 = FinalNeed >= 0 ? FinalNeed : (q7.Has ? q7.Need : Need);
						string extra = "";
						if (AutoFixed.Count > 0) extra += Environment.NewLine + "⚠ " + string.Join(Environment.NewLine + "⚠ ", AutoFixed.ToArray());
						if (done7 < need7)
							extra += Environment.NewLine + "⚠ 只选了 " + done7 + "/" + need7 + " 张,游戏会弹「想要跳过」→ 调 ability_settle(action=skip) 跳过剩余";
						Finish("[抽牌完成] 选了=" + done7 + "/" + need7 + " 手牌 " + HandBefore + "→" + handNow + extra);
						return;
					}
				}
			}
			catch (Exception ex) { Finish("[抽牌_err]: 抽牌异常 Phase=" + Phase + ": " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + Trace); }
		}

		private static void Finish(string text) { Result = text; Pending = false; Done.Set(); }
	}
}
