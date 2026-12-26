// 对应工具：gain_foods　md：docs/工具文档/11-工具-gain_foods.md
// ❌ 该工具尚未验收（逐骰输出/弃牌换额度待实测）。改动前再次确认。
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
	internal static class FoodPick
	{
		private static int WantDiscardCardId;   // discard_card：指定弃哪张手牌（0=第一张）
		private static int DiscardPickId;        // 当前正在弃的那张
		private static int DiscardClicksLeft;    // 还要点几次（手牌弃牌固定两次）
		internal static volatile bool Pending;
		private static readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
		private static readonly StringBuilder Trace = new StringBuilder();
		private static string Result = "";
		private static long Deadline, NextStep;
		private static int Phase;
		private static string[] Picks = new string[0];
		private static int Pending_ = 0, Placed = 0;
		private static bool InfoOnly, WantReroll, WantCard;
		private static bool CardDone, RerollDone;
		private static bool WantUndo;
		private static SlotObs.Snap ObsBefore;
		private static int OtherTries = 0;
		private static string LastWantFace = "";
		private static string LastOtherFace = "";
		private static int Need, HandBefore = -1;
		private static int FinalDone = -1, FinalNeed = -1;
		private static int BeforeDone = -1;      // 点击前的已选数（用于验证单次是否生效）
		private static readonly List<string> AutoFixed = new List<string>();
		private static readonly string[] FoodNames = new string[] { "虫", "麦", "果", "鱼", "鼠", "蜜" };

		internal static string RunInfo(int timeoutMs)
		{
			lock (typeof(FoodPick))
			{
				if (Pending) return "取食已在执行中";
				Trace.Clear(); Result = ""; Phase = 0; InfoOnly = true; Picks = new string[0];
				Pending_ = 0; Placed = 0; AutoFixed.Clear(); FinalDone = -1; FinalNeed = -1;
				WantReroll = false; WantCard = false; CardDone = false; RerollDone = false;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "gain_foods超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		internal static string Run(string[] picks, bool reroll, bool useCard, int timeoutMs, bool undo = false, int discardCardId = 0)
		{
			lock (typeof(FoodPick))
			{
				if (Pending) return "取食已在执行中";
				Trace.Clear(); Result = ""; Phase = 0; InfoOnly = false;
				Picks = picks ?? new string[0];
				Pending_ = 0; Placed = 0; AutoFixed.Clear(); FinalDone = -1; FinalNeed = -1;
				WantReroll = reroll; WantCard = useCard; CardDone = false; RerollDone = false; OtherTries = 0;
			WantDiscardCardId = discardCardId;
				WantUndo = undo;
				Done.Reset(); Deadline = NowMs() + timeoutMs; NextStep = 0; Pending = true;
			}
			if (!Done.Wait(120000)) { return "gain_foods超时2min,请检查当前状态get_state,如无法解决请及时呼叫手动干预"; }
			return Result;
		}

		private static string Cls(nint d) { return Ok(d) ? (SafeClassName(RP(d)) ?? "") : ""; }

		private static int[] FeederCounts()
		{
			var a = new int[6];
			nint d = CurrentDecision();
			var dice = DiceList(d);
			foreach (nint die in dice)
			{
				if (!PlausibleObj(die)) continue;
				string faces = DiceFaces(die);
				if (string.IsNullOrEmpty(faces)) continue;
				// 双面骰不塞进单类计数（否则 虫|麦 会让 虫 和 麦 各 +1，数字虚高）。
				// 双面骰单独走 FeederDualText 输出明细。
				if (faces.IndexOf('|') >= 0) continue;
				int idx = Array.IndexOf(FoodNames, faces.Trim());
				if (idx >= 0) a[idx]++;
			}
			return a;
		}

		// 双面骰明细，形如 蜜|麦×2 虫|麦×1
		private static string FeederDualText()
		{
			var keys = new List<string>();
			var vals = new List<int>();
			foreach (nint die in DiceList(CurrentDecision()))
			{
				if (!PlausibleObj(die)) continue;
				string faces = DiceFaces(die);
				if (string.IsNullOrEmpty(faces) || faces.IndexOf('|') < 0) continue;
				string k = faces.Trim();
				int at = keys.IndexOf(k);
				if (at >= 0) vals[at]++;
				else { keys.Add(k); vals.Add(1); }
			}
			if (keys.Count == 0) return "";
			var sb = new StringBuilder();
			for (int i = 0; i < keys.Count; i++)
			{
				if (sb.Length > 0) sb.Append(' ');
				sb.Append(keys[i]).Append('×').Append(vals[i]);
			}
			return sb.ToString();
		}

		private static string FeederText()
		{
			int[] a = FeederCounts();
			var sb = new StringBuilder("投食器: ");
			for (int i = 0; i < 6; i++) { sb.Append(a[i]).Append(FoodNames[i]).Append(' '); }   // 量词在前：1虫 2鼠
			string d = (SafeClassName(RP(CurrentDecision())) ?? "").Length >= 0 ? FeederDiceText() : "";
			if (!string.IsNullOrEmpty(d) && d != "?") sb.Append("| 骰子:").Append(d);
			string dual = FeederDualText();
			if (dual.Length > 0) sb.Append("| 双面:").Append(dual);
			return sb.ToString().Trim();
		}

		// 读骰子列表
		private static List<nint> DiceList(nint d)
		{
			var list = new List<nint>();
			int off;
			if (!Ok(d) || !FieldOffDeep(d, "Dice", out off)) return list;
			nint arr = P(d, off);
			if (!Ok(arr)) return list;
			int n = I(arr, 12);
			// Dice 是数组（DiceUI_Image[]）：元素从 +16 开始；List 则先取 items 指针
			bool isArray = (SafeClassName(RP(arr)) ?? "").IndexOf("List", StringComparison.Ordinal) < 0;
			nint items = arr;
			if (!isArray)
			{
				items = P(arr, 8);
				if (!Ok(items)) return list;
			}
			for (int i = 0; i < n && i < 20; i++)
			{
				nint die = Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
				if (!Ok(die)) continue;
				string cn = SafeClassName(RP(die)) ?? "";
				if (cn.IndexOf("DiceUI", StringComparison.Ordinal) < 0) { Trace.AppendLine("    [骰子] 跳过非 DiceUI 条目 #" + (i + 1) + " 类名=" + cn); continue; }
				if (list.Contains(die)) continue;   // 同指针重复
				list.Add(die);
			}
			return list;
		}

		// 读某个骰子的食物面：优先 get_FoodType（权威），退 sprite 名
		private static string DiceFaces(nint die)
		{
			if (!Ok(die)) return "";
			int ftv = DieFoodType(die);
			if (ftv > 0)
			{
				string t0 = FoodTypeText(ftv);
				if (t0.Length > 0) return t0;
			}
			try
			{
				int off;
				if (!FieldOff(RP(die), "Renderer", out off)) return "";
				nint img = P(die, off);
				if (!Ok(img)) return "";
				nint getSprite = il2cpp_class_get_method_from_name(RP(img), "get_sprite", 0);
				if (getSprite == 0) return "";
				nint spr = il2cpp_runtime_invoke(getSprite, img, null, out nint e1);
				if (!Ok(spr)) return "";
				nint sprCls = ClassAny("UnityEngine", "Sprite");
				if (sprCls == 0) return "";
				nint getName = il2cpp_class_get_method_from_name(sprCls, "get_name", 0);
				if (getName == 0) return "";
				string nm = SafeName(getName, spr) ?? "";
				if (nm.Length == 0) return "";
				return SpriteToFood(nm);
			}
			catch { return ""; }
		}

		// sprite 名 → 食物面（通用组合识别，覆盖基础+全 DLC 骰子）
		private static string SpriteToFood(string nm)
		{
			string t = (nm ?? "").ToLower();
			if (t.IndexOf("empty") >= 0 || t.Length == 0) return "";
			var faces = new List<string>();
			// 注意：游戏的 sprite 名有多种拼写错误（invertbrate / inevrtebrate / intervebrate）
			// 统一用 "vrt" / "vertebrate" / "invert" 宽松匹配,避免漏面
			if (t.IndexOf("vertebrate") >= 0 || t.IndexOf("vrt") >= 0 || t.IndexOf("invert") >= 0 || t.IndexOf("interverb") >= 0)
				faces.Add("虫");
			if (t.IndexOf("seed") >= 0) faces.Add("麦");
			if (t.IndexOf("fruit") >= 0) faces.Add("果");
			if (t.IndexOf("fish") >= 0) faces.Add("鱼");
			if (t.IndexOf("rodent") >= 0) faces.Add("鼠");
			if (t.IndexOf("nectar") >= 0) faces.Add("蜜");
			if (faces.Count == 0) return "";
			return string.Join("|", faces.ToArray());   // 单面返回一个,双面返回 A|B
		}

		private static int ChosenCount(nint d)
		{
			int off;
			if (!Ok(d) || !FieldOffDeep(d, "ChosenDice", out off)) return -1;
			nint arr = P(d, off);
			if (!Ok(arr)) return -1;
			int n = I(arr, 12);
			// 合理性校验：骰子最多 6 个，超出视为读错
			return (n >= 0 && n <= 6) ? n : -1;
		}

		// 【逐骰输出·用户口径】[当前食物]:1虫 1鼠 1鼠 1麦|蜜（每个骰子各列一次，不聚合、不显示已取走的）
		private static string DiceLineText(nint d)
		{
			var dice = DiceList(d);
			var sb = new StringBuilder("[当前食物] ");
			foreach (nint die in dice)
			{
				string f = DiceFaces(die);
				sb.Append(f.Length > 0 ? f : "?").Append(' ');
			}
			if (dice.Count == 0) sb.Append("（读不到骰子）");
			return sb.ToString().TrimEnd();
		}

		private static string PanelText(nint d)
		{
			int off;
			int need = FieldOffDeep(d, "amountToChoose", out off) ? I(d, off) : -1;
			int chosen = ChosenCount(d);
			bool canCard = FieldOffDeep(d, "DiscardCardToGainFoodButton", out off);
			bool canReroll = FieldOffDeep(d, "RerollButton", out off);
			bool rerollUsed = FieldOffDeep(d, "birdfeederWasRerolled", out off) && I(d, off) != 0;
			bool extraUsed = FieldOffDeep(d, "discardToGainMoreUsed", out off) && I(d, off) != 0;
			var sb = new StringBuilder();
			sb.AppendLine("[取食面板]可以取 " + (need < 0 ? "?" : need.ToString()) + " 个食物"
				+ (chosen >= 0 ? "（已选 " + chosen + "）" : ""));
			sb.AppendLine("  " + DiceLineText(d));
			var dice = DiceList(d);
			sb.AppendLine("  骰子（按界面从左到右）: ");
			for (int i = 0; i < dice.Count; i++)
			{
				string face = DiceFaces(dice[i]);
				nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				string dn = SafeName(getName, getGoOf(dice[i])) ?? "?";
				sb.AppendLine("    #" + (i + 1) + " " + (string.IsNullOrEmpty(face) ? "(面未知) " : face + " ") + "[" + dn + "]");
			}
			if (dice.Count == 0) sb.AppendLine("    （读不到骰子列表）");
			sb.AppendLine("  可交换: ");
			sb.AppendLine("    · 弃 1 张手牌换 1 个额外食物: " + (canCard ? (extraUsed ? "已使用" : "可用") : "无此按钮"));
			sb.AppendLine("    · 重置投食器: " + (canReroll ? (rerollUsed ? "已使用" : "可用") : "无此按钮"));
			sb.AppendLine();
			sb.AppendLine("填写方式: food_pick(picks=[...])");
			sb.AppendLine("  · 普通食物填名字,如 \"麦\" / \"鼠\"");
			sb.AppendLine("  · 双面骰填 \"A|B\"（如 \"果|鱼\",表示选这枚骰子的果面）");
			sb.AppendLine("  · 参数个数 = 想取几个,最多 " + (need < 0 ? "?" : need.ToString()) + " 个,不要多填");
			sb.AppendLine("  · 也可用 flags: reroll=true（先重置投食器）、use_card=true（弃牌换额外食物）");
			return sb.ToString();
		}

		private static string ClickDie(nint d, int idx)
		{
			var dice = DiceList(d);
			if (idx < 0 || idx >= dice.Count) return "序号越界（骰子 " + dice.Count + " 个）";
			return "Dice#" + (idx + 1) + " " + ClickDieObj(dice[idx]);
		}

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

		private static void Finish(string text) { Result = text; Pending = false; Done.Set(); }

		internal static void Tick()
		{
			long now = NowMs();
			if (now < NextStep) return;
			// 【无超时】
			try
			{
				switch (Phase)
				{
					case 0:   // 试探进面板
					{
						nint d = CurrentDecision();
						string cn = Cls(d);
						// 步骤 1.5：模型要求撤销本次觅食
						if (WantUndo)
						{
							string ur = UiUndoAction();
							Finish("[已撤销本次觅食]" + Environment.NewLine + ur);
							return;
						}
						if (cn.IndexOf("GainFood", StringComparison.Ordinal) >= 0) { Phase = 1; NextStep = now + Math.Max(150, 1000); return; }
						nint me = MyPlayerObj();
						HandBefore = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
						ObsBefore = SlotObs.Take();      // 动作前快照
						nint m = il2cpp_class_get_method_from_name(RP(d), "GainFood", 0);
						if (m != 0) il2cpp_runtime_invoke(m, d, null, out nint e0);
						Phase = 9; NextStep = now + Math.Max(600, 1000); Deadline = now + 30000;
						return;
					}
					case 9:   // 没开就切行
					{
						string cn = Cls(CurrentDecision());
						if (cn.IndexOf("GainFood", StringComparison.Ordinal) >= 0) { Trace.AppendLine("已在森林,直接进面板"); Phase = 1; NextStep = now + Math.Max(150, 1000); return; }
						Trace.AppendLine("不在森林 → 切行 ButtonForest → 再调 GainFood()");
						UiClickGo("ButtonForest");
						Phase = 10; NextStep = now + Math.Max(500, 1000);
						return;
					}
					case 10:
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("ChooseAction", StringComparison.Ordinal) >= 0)
						{
							nint m = il2cpp_class_get_method_from_name(RP(d), "GainFood", 0);
							if (m != 0) il2cpp_runtime_invoke(m, d, null, out nint e1);
						}
						Phase = 1; NextStep = now + Math.Max(800, 1000);
						return;
					}
					case 1:   // 面板就绪
					{
						nint d = CurrentDecision();
						string cnNow = Cls(d);
						if (cnNow.IndexOf("GainFood", StringComparison.Ordinal) < 0)
						{
							// 换额度的弃牌子窗口：NEXT 确认后回取食面板
							if (WantCard && !CardDone && (cnNow.IndexOf("Discard", StringComparison.Ordinal) >= 0
								|| cnNow.IndexOf("Choose", StringComparison.Ordinal) >= 0))
							{
								Trace.AppendLine("弃牌确认 NEXT → " + (UiClickGo("NEXT") ?? "").Replace(Environment.NewLine, " "));
								CardDone = true;
								Phase = 1; NextStep = now + Math.Max(1000, 1000);
								return;
							}
							// 其他情况：重试有限次数后报告
							OtherTries++;
							if (OtherTries > 6)
							{
								Finish("[觅食_err]: 取食流程停在窗口: " + (cnNow.Length == 0 ? "无决策" : cnNow)
									+ Environment.NewLine + "trace:" + Environment.NewLine + Trace);
								return;
							}
							Trace.AppendLine("等待取食面板（当前=" + (cnNow.Length == 0 ? "无" : cnNow) + ",重试 " + OtherTries + "）");
							NextStep = now + Math.Max(400, 1000);
							return;
						}
						OtherTries = 0;
						int off;
						Need = FieldOffDeep(d, "amountToChoose", out off) ? I(d, off) : 1;
						Trace.AppendLine("面板就绪 额度=" + Need + " " + FeederText());
									string gfHint = "[填参格式] picks=[\"虫\",\"麦\"] | refresh=yes(可选,刷新投食器)\n  示例: gain_foods(picks=[\"虫\"])";
			if (InfoOnly) { Finish(PanelText(d) + Environment.NewLine + gfHint); return; }
						// 顺序：先弃牌换额度 → 再重置投食器 → 最后逐个选
						if (WantCard && !CardDone) { Phase = 4; NextStep = now + Math.Max(100, 1000); return; }
						if (WantReroll && !RerollDone) { Phase = 2; NextStep = now + Math.Max(100, 1000); return; }
						if (Picks.Length == 0) { Finish(PanelText(d)); return; }
						Phase = 3; NextStep = now + Math.Max(150, 1000);
						return;
					}
					case 2:   // 重置投食器
					{
						nint d = CurrentDecision();
						Trace.AppendLine("重置投食器 → " + PressBtn(d, "RerollButton"));
						RerollDone = true;
						Phase = 1; NextStep = now + Math.Max(1200, 1000);   // 重置后重读面板（骰子变了）
						return;
					}
					case 3:   // 逐个 pick
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("GainFood", StringComparison.Ordinal) < 0) { Phase = 5; NextStep = now + Math.Max(200, 1000); return; }
						// 取食面板的 ChosenDice 是"全部骰子"数组,不能当已选计数 → 用本地 Placed
						bool full = Placed >= Need;
						if (Pending_ >= Picks.Length || full) { Phase = 5; NextStep = now + Math.Max(200, 1000); return; }
						string pick = (Picks[Pending_] ?? "").Trim();
						// 支持两种写法：
						// "虫"          单面
						// "虫|麦"       双面（未指定选哪面 → 默认第一个）
						// "虫|麦:虫"    双面且显式选虫面
						string wantFace = "";
						int colon = pick.IndexOf(':');
						if (colon > 0) { wantFace = pick.Substring(colon + 1).Trim(); pick = pick.Substring(0, colon).Trim(); }
						string faceA = pick, faceB = "";
						int bar = pick.IndexOf('|');
						if (bar > 0) { faceA = pick.Substring(0, bar).Trim(); faceB = pick.Substring(bar + 1).Trim(); }
						// 容错: 没写、或写了不在两个面里 → 一律默认"后面的面"（用户偏好）
						if (wantFace.Length == 0 || (wantFace != faceA && (faceB.Length == 0 || wantFace != faceB)))
						{
							if (wantFace.Length > 0) AutoFixed.Add("参数「" + wantFace + "」不在 " + faceA + (faceB.Length > 0 ? "|" + faceB : "") + " 里,已默认选后面的面");
							wantFace = faceB.Length > 0 ? faceB : faceA;
						}
						// 找匹配的骰子（未选过的优先）
						var dice = DiceList(d);
						int hit = -1;
						string wantCombo = faceB.Length > 0 ? (faceA + "|" + faceB) : faceA;   // 完整面组合
						// 第一轮：精确匹配完整组合（双面骰必须整组相等，避免和单面骰混淆）
						for (int i = 0; i < dice.Count; i++)
						{
							string f = DiceFaces(dice[i]);
							if (string.IsNullOrEmpty(f)) continue;
							if (SameFaces(f, wantCombo)) { hit = i; break; }
						}
						// 第二轮: 找不到整组,才退化为"包含任一面"
						if (hit < 0)
						{
							for (int i = 0; i < dice.Count; i++)
							{
								string f = DiceFaces(dice[i]);
								if (string.IsNullOrEmpty(f)) continue;
								if (FacesOverlap(f, faceA) || (faceB.Length > 0 && FacesOverlap(f, faceB))) { hit = i; break; }
							}
						}
						if (hit < 0)
						{
							// 面读不到：退化为按序号（用户按 feeder 顺序填）
							int idx;
							if (int.TryParse(faceA, out idx) && idx >= 0 && idx < dice.Count) hit = idx;
						}
						if (hit < 0)
						{
							AutoFixed.Add("第" + (Pending_ + 1) + "个参数「" + pick + "」找不到对应骰子 → 跳过");
							Trace.AppendLine("#" + (Pending_ + 1) + " 无匹配骰子 → 跳过");
							Pending_++; Phase = 3; NextStep = now + Math.Max(200, 1000); return;
						}
						BeforeDone = ChosenCount(d);   // 取食面板的"已选"就是 ChosenDice.count
						LastWantFace = wantFace;
						LastOtherFace = (wantFace == faceA) ? faceB : faceA;
						Trace.AppendLine("#" + (Pending_ + 1) + " 取「" + faceA + (faceB.Length > 0 ? "|" + faceB : "") + (wantFace != faceA ? ":" + wantFace : "") + "」(before=" + BeforeDone + ") → " + ClickDie(d, hit));
						Phase = 31; NextStep = now + Math.Max(600, 1000);
						return;
					}
					case 31:  // 双面骰：验证是否选上；没有则尝试选面
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("GainFood", StringComparison.Ordinal) < 0) { Phase = 5; NextStep = now + Math.Max(200, 1000); return; }
						int nowChosen = ChosenCount(d);
						// ChosenDice 读不到时保守认为成功（避免误跳过）
						bool ok = (BeforeDone < 0 || nowChosen < 0) ? true : nowChosen > BeforeDone;
						if (ok) { Placed++; Pending_++; }
						if (!ok)
						{
							// 可能是双面骰需要选一面：尝试 OnChooseBetweenTwoFoodTypes
							int ft = FoodTypeOf(LastWantFace);
							if (ft > 0)
							{
								// 面板选面：ChooseBetweenTwoFoodTypes_Panel.ChooseFood(FoodType)
								int ftOther = FoodTypeOf(LastOtherFace);
								string cf = ChooseFaceViaPanel(ft, ftOther > 0 ? ftOther : ft);
								Trace.AppendLine("    " + cf);
								Pending_++; Placed++;
								Phase = 3; NextStep = now + Math.Max(800, 1000);
								return;
							}
							// 拿不到 OnChooseBetweenTwoFoodTypes 或面不匹配：记录并**推进**，绝不重复点同一枚
							Trace.AppendLine("    警告: 骰子点击后未确认选中（ChosenDice 不可读）,推进以避免死循环");
							AutoFixed.Add("第" + (Pending_ + 1) + "个参数未确认（骰子选择状态不可读）");
							Pending_++;
							Phase = 3; NextStep = now + Math.Max(500, 1000);
							return;
						}
						Phase = 3; NextStep = now + Math.Max(300, 1000);
						return;
					}
					case 4:   // 弃牌换额外食物
					{
						nint d = CurrentDecision();
						Trace.AppendLine("弃牌换额外食物 → " + PressBtn(d, "DiscardCardToGainFoodButton"));
						Phase = 41; NextStep = now + Math.Max(900, 1000);
						return;
					}
					case 41:  // 弃牌选择：手牌固定点两次（选中→确认），然后 case 42 点一次继续
					{
						nint me = MyPlayerObj();
						int[] hand = Ok(me) ? Ints(FP(me, "BirdCards")) : new int[0];
						// 第一次进来决定弃哪张：discard_card 指定优先，否则取手牌第一张
						if (DiscardPickId <= 0)
						{
							DiscardPickId = WantDiscardCardId > 0 ? WantDiscardCardId : (hand.Length > 0 ? hand[0] : 0);
							DiscardClicksLeft = 2;
						}
						if (DiscardPickId <= 0) { Trace.AppendLine("弃牌换额度: 手牌为空,跳过"); DiscardPickId = 0; Phase = 1; NextStep = now + 600; return; }
						DiscardClicksLeft--;
						string rc = ClickBirdByIdGlobal(DiscardPickId);
						Trace.AppendLine("弃手牌 " + (DiscardClicksLeft == 1 ? "第1次点击(选中)" : "第2次点击(确认)") + " " + DiscardPickId + " → " + rc);
						if (DiscardClicksLeft > 0) { Phase = 41; NextStep = now + 900; return; }
						DiscardPickId = 0;
						Phase = 42; NextStep = now + Math.Max(800, 1000);
						return;
					}
					case 5:   // 收尾（额度校验，未满不点继续）
					{
						nint d = CurrentDecision();
						if (Cls(d).IndexOf("GainFood", StringComparison.Ordinal) < 0) { Phase = 6; NextStep = now + Math.Max(150, 1000); return; }
						int done = Placed;
						int need = Need;
						FinalDone = done; FinalNeed = need;
						if (done < need)
						{
							HandleSkipPopup(true);
							Finish("[需要你决定]取食额度未满: 取了 " + done + "/" + need + "。面板仍打开,我没有点继续。"
								+ Environment.NewLine + "  A) 补齐 → 再调 food_pick 补 " + (need - done) + " 个"
								+ Environment.NewLine + "  B) 放弃剩余 → ability_settle(action=skip)"
								+ Environment.NewLine + "trace:" + Environment.NewLine + Trace);
							return;
						}
						HandleSkipPopup(true);
						Trace.AppendLine("收尾 NEXT → " + (UiClickGo("NEXT") ?? "").Replace(Environment.NewLine, " "));
						Phase = 6; NextStep = now + Math.Max(1000, 1000);
						return;
					}
					case 6:
					{
						// 槽位观测：记录本次森林取食的实际收益
						try
						{
							int birds, col;
							SlotObs.RowInfo(0, out birds, out col);
							SlotObs.Record("forest", birds, col, FinalNeed >= 0 ? FinalNeed : Need, ObsBefore);
						}
						catch { }
						nint me = MyPlayerObj();
						int handNow = Ok(me) ? Ints(FP(me, "BirdCards")).Length : -1;
						var sb = new StringBuilder();
						sb.Append("[觅食完成] 取了=" + (FinalDone >= 0 ? FinalDone : Placed) + "/" + (FinalNeed >= 0 ? FinalNeed : Need));
						sb.Append(" 手牌 " + HandBefore + "→" + handNow);
						if (AutoFixed.Count > 0) sb.Append(Environment.NewLine + "⚠ " + string.Join(Environment.NewLine + "⚠ ", AutoFixed.ToArray()));
						Finish(sb.ToString());
						return;
					}
				}
			}
			catch (Exception ex) { Finish("[觅食_err]: 取食异常 Phase=" + Phase + ": " + ex.GetType().Name + " " + ex.Message + Environment.NewLine + Trace); }
		}

		// 判断两个面集合是否完全相同（顺序无关）
		private static bool SameFaces(string a, string b)
		{
			if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
			var sa = a.Split('|');
			var sb = b.Split('|');
			if (sa.Length != sb.Length) return false;
			var la = new List<string>();
			foreach (string x in sa) la.Add(x.Trim());
			foreach (string y in sb) if (!la.Contains(y.Trim())) return false;
			return true;
		}

		// 判断骰子面集合与目标面是否有交集（"果|蜜" 与 "蜜" 算命中）
		private static bool FacesOverlap(string diceFaces, string want)
		{
			if (string.IsNullOrEmpty(diceFaces) || string.IsNullOrEmpty(want)) return false;
			if (diceFaces == want) return true;
			var parts = diceFaces.Split('|');
			foreach (string p in parts) if (p.Trim() == want.Trim()) return true;
			return false;
		}


		internal static int DiceCountPublic()
		{
			try
			{
				nint d = CurrentDecision();
				return Ok(d) ? DiceList(d).Count : 0;
			}
			catch { return 0; }
		}

		private static int FoodTypeOf(string zh)
		{
			switch ((zh ?? "").Trim())
			{
				case "虫": return 1;
				case "麦": return 2;
				case "果": return 3;
				case "鱼": return 4;
				case "鼠": return 5;
				case "蜜": return 7;
			}
			return -1;
		}

		private static string FoodTypeText(int ft)
		{
			switch (ft)
			{
				case 1: return "虫";
				case 2: return "麦";
				case 3: return "果";
				case 4: return "鱼";
				case 5: return "鼠";
				case 6: return "虫|麦";
				case 7: return "蜜";
				case 8: return "蜜|果";
				case 9: return "蜜|麦";
			}
			return "";
		}

		// 读骰子的 FoodType（-1 = 读不到）
		private static int DieFoodType(nint die)
		{
			if (!Ok(die)) return -1;
			try
			{
				nint m = il2cpp_class_get_method_from_name(RP(die), "get_FoodType", 0);
				if (m == 0) return -1;
				nint r = il2cpp_runtime_invoke(m, die, null, out nint e);
				if (!Ok(r)) return -1;
				int v = r.ToInt32() & 0xFFFF;
				return (v >= 0 && v <= 9) ? v : -1;
			}
			catch { return -1; }
		}

		// 点骰子：优先 OnDiceClick/0，退 OnChosenDice(die)
		private static string ClickDieObj(nint die)
		{
			if (!Ok(die)) return "骰子无效";
			nint m = il2cpp_class_get_method_from_name(RP(die), "OnDiceClick", 0);
			if (m != 0)
			{
				il2cpp_runtime_invoke(m, die, null, out nint e0);
				return "OnDiceClick exc=" + e0.ToString("X");
			}
			nint d = CurrentDecision();
			nint m2 = Ok(d) ? il2cpp_class_get_method_from_name(RP(d), "OnChosenDice", 1) : 0;
			if (m2 == 0) return "无 OnDiceClick/OnChosenDice";
			il2cpp_runtime_invoke(m2, d, new nint[1] { die }, out nint e1);
			return "OnChosenDice exc=" + e1.ToString("X");
		}



		private static string FoodEn(int ft)
		{
			switch (ft)
			{
				case 1: return "Invertebrate";
				case 2: return "Seed";
				case 3: return "Fruit";
				case 4: return "Fish";
				case 5: return "Rodent";
				case 7: return "Nectar";
			}
			return "";
		}


		// 定位当前活着的选面面板: 优先精确 GO 名,退化为"含任一面名"的宽松匹配
		// 【选食物·双面骰两段式】点了骰子但选面面板还没出现时，把「要选哪一面」记下来，
		// 下一次 tick 再补选。避免点完当场找面板必然失败（主线程不能 Sleep 等面板）。
		private static int PfA, PfB, PfWant;
		internal static bool HasPendingFace() { return PfWant > 0; }

		internal static string ResumeFace()
		{
			int a = PfA, b = PfB, want = PfWant;
			nint p = FindLiveFacePanel(a, b);
			if (!Ok(p)) return "";
			PfA = PfB = PfWant = 0;
			return ChooseFace(p, a, b, want);
		}
		internal static void ClearPendingFace() { PfA = PfB = PfWant = 0; }


		// 食物名 → FoodType（1虫 2麦 3果 4鱼 5鼠 7蜜；也接受 面|面:面 双面写法）
		internal static int FoodTypeByName(string spec)
		{
			string s = (spec ?? "").Trim();
			if (s.IndexOf(':') >= 0) s = s.Substring(s.LastIndexOf(':') + 1).Trim();
			else if (s.IndexOf('|') >= 0) return -2;     // 双面但没写要哪一面 → 让模型补
			switch (s)
			{
				case "虫": return 1;
				case "麦": return 2;
				case "果": return 3;
				case "鱼": return 4;
				case "鼠": return 5;
				case "蜜": return 7;
			}
			return -1;
		}

		internal static string FeederTextPublic() { try { return FeederText(); } catch { return "投食器: ?"; } }

		// 点面板上的某一面（抽出来供两段式复用）
		private static string ChooseFace(nint p, int a, int b, int want)
		{
			int off;
			int ft1 = FieldOffDeep(p, "_foodType1", out off) ? I(p, off) : -1;
			int ft2 = FieldOffDeep(p, "_foodType2", out off) ? I(p, off) : -1;
			nint m = 0; string which = "";
			if (want == ft1) { m = il2cpp_class_get_method_from_name(RP(p), "ChooseFoodType1", 0); which = "Type1"; }
			else if (want == ft2) { m = il2cpp_class_get_method_from_name(RP(p), "ChooseFoodType2", 0); which = "Type2"; }
			if (m == 0) return "面板=[" + FoodTypeText(ft1) + "," + FoodTypeText(ft2) + "] 里没有 " + FoodTypeText(want);
			int[] before = MyFoodCounts();
			il2cpp_runtime_invoke(m, p, null, out nint e);
			bool ok = MyFoodChanged(before);
			return "双面=" + FoodTypeText(a) + "|" + FoodTypeText(b) + " → " + which + "(" + FoodTypeText(want) + ") exc=" + e.ToString("X") + (ok ? " 已到账 ✓" : " 未到账 ✗");
		}

		internal static nint FindLiveFacePanel(int a, int b)
		{
			string ea = FoodEn(a), eb = FoodEn(b);
			string g1 = "Choose" + ea + "Or" + eb + "_Panel";
			string g2 = "Choose" + eb + "Or" + ea + "_Panel";
			nint cls = ClassAny("", "ChooseBetweenTwoFoodTypes_Panel");
			nint cls2 = ClassAny("", "ChooseBetweenTwoFoodTypesOrGainBoth_Panel");
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint loose = 0;
			foreach (nint c in new nint[] { cls, cls2 })
			{
				if (c == 0) continue;
				foreach (nint o in FindAllOf(c))
				{
					if (!Ok(o) || !InHier(o)) continue;
					nint go = getGoOf(o);
					string gn = Ok(go) ? (SafeName(getName, go) ?? "") : "";
					if (gn == g1 || gn == g2) return o;
					// 宽松：只要 Choose* 且含任一面名（游戏命名不统一：有的带 _Panel，有的是 ChooseNectarOrSeedPanel）
					if (loose == 0 && gn.StartsWith("Choose", StringComparison.Ordinal)
						&& (gn.IndexOf(ea, StringComparison.Ordinal) >= 0 || gn.IndexOf(eb, StringComparison.Ordinal) >= 0))
						loose = o;
				}
			}
			return loose;
		}

		// 诊断：列出所有 Choose*_Panel 的 GO 名（供 Entrypoint 调用）
		internal static string UiFacePanels()
		{
			var sb = new StringBuilder("facepanels");
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (string cn in new string[] { "ChooseBetweenTwoFoodTypes_Panel", "ChooseBetweenTwoFoodTypesOrGainBoth_Panel" })
			{
				nint c = ClassAny("", cn);
				if (c == 0) { sb.Append(Environment.NewLine + "  " + cn + ": 无此类"); continue; }
				int n = 0;
				foreach (nint o in FindAllOf(c))
				{
					if (!Ok(o)) continue;
					n++;
					nint go = getGoOf(o);
					string gn = Ok(go) ? (SafeName(getName, go) ?? "?") : "(无GO)";
					sb.Append(Environment.NewLine + "  [" + cn + "] #" + n + " GO=" + gn + " inHier=" + InHier(o));
					if (n >= 8) break;
				}
				if (n == 0) sb.Append(Environment.NewLine + "  [" + cn + "] 无实例");
			}
			return sb.ToString();
		}

		// 选面：按 GO 名精确定位面板；判定用【投食器计数变化】（唯一客观标准）
		internal static string ChooseFaceViaPanel(int wanted, int other)
		{
			nint p = FindLiveFacePanel(wanted, other);
			if (!Ok(p))
			{
				// 单面骰本来就不弹面板，属于正常路径，不算错误
				if (other <= 0 || other == wanted) return "单面骰,无需选面";
				return "选面面板未找到（Choose" + FoodEn(wanted) + "Or" + FoodEn(other) + "_Panel）";
			}
			// 读面板的两个面，确定 1/2 哪个是目标
			int off;
			int ft1 = FieldOffDeep(p, "_foodType1", out off) ? I(p, off) : -1;
			int ft2 = FieldOffDeep(p, "_foodType2", out off) ? I(p, off) : -1;
			var sb = new StringBuilder("面板=[" + FoodTypeText(ft1) + "," + FoodTypeText(ft2) + "] 要=" + FoodTypeText(wanted));
			nint m = 0;
			string which = "";
			if (wanted == ft1) { m = il2cpp_class_get_method_from_name(RP(p), "ChooseFoodType1", 0); which = "ChooseFoodType1"; }
			else if (wanted == ft2) { m = il2cpp_class_get_method_from_name(RP(p), "ChooseFoodType2", 0); which = "ChooseFoodType2"; }
			if (m == 0)
			{
				// 面读不到或对不上：退回 ChooseFood(枚举)
				nint cf = il2cpp_class_get_method_from_name(RP(p), "ChooseFood", 1);
				if (cf != 0)
				{
					nint enumCls = il2cpp_class_from_type(il2cpp_method_get_param(cf, 0));
					nint arg = BoxEnum(enumCls, wanted);
					if (Ok(arg))
					{
						int[] b0 = MyFoodCounts();
						int[] b0f = FeederCounts();
						il2cpp_runtime_invoke(cf, p, new nint[1] { arg }, out nint e0);
						/* no-block */
						bool ok0 = MyFoodChanged(b0) || FeederChanged(b0f);
						sb.Append(" | ChooseFood exc=" + e0.ToString("X") + (ok0 ? " ✓" : " ✗"));
						return sb.ToString();
					}
				}
				sb.Append(" | 目标面不在面板里,也没有 ChooseFood");
				return sb.ToString();
			}
			int[] before = MyFoodCounts();
			int[] beforeF = FeederCounts();
			il2cpp_runtime_invoke(m, p, null, out nint e);
			/* no-block */
			bool ok = MyFoodChanged(before) || FeederChanged(beforeF);
			sb.Append(" | " + which + " exc=" + e.ToString("X") + (ok ? " → 已入账 ✓" : " → 已选面(待 NEXT 确认)"));
			return sb.ToString();
		}


		// ── 可复用：从投食器挑「能给 wantFood」的骰子并选面 ──
		// 单面骰直接点；双面骰点开后按 _foodType1/2 精确选面。
		// 供 food_pick 与能力窗口（"获得1麦"之类）共用。
		internal static string PickDieForFood(int wantFoodIn)
		{
			int wantFood = wantFoodIn;
			nint d = CurrentDecision();
			if (!Ok(d)) return "没有决策对象";
			var dice = DiceList(d);
			if (dice.Count == 0) return "读不到骰子";
			// 指定了具体食物时，先找「单面精确匹配」，找不到才退「双面包含匹配」。
			// 否则同时存在 单面虫 与 双面虫|麦 时，选中哪枚不可控。
			if (wantFood > 0)
			{
				int exact = -1;
				for (int i = 0; i < dice.Count; i++)
				{
					int ft2 = DieFoodType(dice[i]);
					if (ft2 == wantFood) { exact = i; break; }
				}
				if (exact >= 0)
				{
					string cr2 = ClickDieObj(dice[exact]);
					return "Dice#" + (exact + 1) + " 单面=" + FoodTypeText(wantFood) + " 已选 " + cr2;
				}
			}
			for (int i = 0; i < dice.Count; i++)
			{
				int ft = DieFoodType(dice[i]);
				if (ft <= 0) continue;
				int a = -1, b = -1;
				bool dual = SplitFoodType(ft, out a, out b);
				bool hit;
				if (wantFood <= 0)
				{
					hit = true;                       // 任意：第一枚即可
					if (dual) wantFood = b;           // 双面默认后面的面（用户偏好）
					else wantFood = ft;
				}
				else hit = (ft == wantFood) || (dual && (a == wantFood || b == wantFood));
				if (!hit) continue;
				// 双面骰命中提示（规范写法提示给模型，避免语义含糊）
				// 点开这枚骰子
				string cr = ClickDieObj(dice[i]);
				if (cr.IndexOf("exc=0") < 0) return "Dice#" + (i + 1) + " 点击失败 " + cr;
				if (!dual) return "Dice#" + (i + 1) + " 单面=" + FoodTypeText(ft) + " 已选 " + cr;
				// 双面：面板可能还没生成 —— 记下要选哪一面，下一次 tick 再补（主线程不能等）
				/* no-block */
				nint p = FindLiveFacePanel(a, b);
				if (!Ok(p))
				{
					PfA = a; PfB = b; PfWant = wantFood;
					return "Dice#" + (i + 1) + " 双面=" + FoodTypeText(ft) + " 已点开,选面面板待出现（下一 tick 补选 " + FoodTypeText(wantFood) + "）";
				}
				string chosen = ChooseFace(p, a, b, wantFood);
				string hint0 = wantFoodIn > 0
					? " ⚠ 命中双面骰,规范写法 " + FoodTypeText(a) + "|" + FoodTypeText(b) + ":" + FoodTypeText(wantFood)
					: "";
				return "Dice#" + (i + 1) + " 双面=" + FoodTypeText(ft) + " → " + chosen + hint0;
			}
			return "投食器里没有能给 " + FoodTypeText(wantFood) + " 的骰子";
		}

		// 复合 FoodType 拆两面
		internal static bool SplitFoodType(int v, out int a, out int b)
		{
			switch (v)
			{
				case 6: a = 1; b = 2; return true;   // 虫+麦
				case 8: a = 7; b = 3; return true;   // 蜜+果
				case 9: a = 7; b = 2; return true;   // 蜜+麦
			}
			a = b = 0; return false;
		}

		private static bool FeederChanged(int[] before)
		{
			int[] now = FeederCounts();
			for (int i = 0; i < 6; i++) if (now[i] != before[i]) return true;
			return false;
		}

		// 我方 6 种食物计数（判断选面是否真的到账，比投食器可靠）
		internal static int[] MyFoodCounts()
		{
			var a = new int[6];
			nint me = MyPlayerObj();
			if (!Ok(me)) return a;
			nint pf = FieldObj(me, "_pf");          // 食物在 Player._pf 上
			if (!Ok(pf)) return a;
			string[] names = new string[] { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
			for (int i = 0; i < names.Length; i++)
			{
				int off;
				if (!FieldOff(RP(pf), names[i], out off)) continue;
				int v = I(pf, off) ^ I(pf, off + 4);
				int fake = I(pf, off + 12);
				if (v < 0 || v > 20) v = fake;
				a[i] = v;
			}
			return a;
		}

		private static bool MyFoodChanged(int[] before)
		{
			int[] now = MyFoodCounts();
			for (int i = 0; i < 6; i++) if (now[i] != before[i]) return true;
			return false;
		}

	}
}
