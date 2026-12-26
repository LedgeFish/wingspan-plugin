// 对应工具：get_state　md：docs/工具文档/17-工具-get_state.md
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
	private static string UiPlayers()
	{
		var sb = new StringBuilder("players");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 读不到 GameState").ToString();
		nint list = FP(gs, "Players");
		if (!Ok(list)) return sb.Append(" 没有 Players").ToString();
		int n = I(list, 12);
		nint items = P(list, 8);
		sb.Append(" n=" + n);
		if (n > 0)
		{
			nint first = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16));
			if (Ok(first)) AppendAllFieldsWide(sb, first, 40);
		}
		for (int i = 0; i < n; i++)
		{
			nint pl = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
			if (!Ok(pl)) continue;
			sb.Append("\n  [" + i + "] " + (SafeClassName(RP(pl)) ?? "?"));
			var fields = new string[] { "Name", "PlayerName", "Color", "PlayerColor", "IsHuman", "IsAI", "PlayerIndex", "Index", "Seat", "Id", "PlayerId", "Order" };
			foreach (var fn in fields)
			{
				int off;
				if (!FieldOff(RP(pl), fn, out off)) continue;
				string tn = "";
				try
				{
					nint fldIt = 0;
					while (true)
					{
						nint f = il2cpp_class_get_fields(RP(pl), ref fldIt);
						if (f == 0) break;
						if ((CStr(il2cpp_field_get_name(f)) ?? "") != fn) continue;
						tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
						break;
					}
				}
				catch { }
				string val = "?";
				try
				{
					if (tn.IndexOf("String") >= 0) val = Str(P(pl, off)) ?? "null";
					else if (tn.IndexOf("Boolean") >= 0) val = (Marshal.ReadByte(P(pl, off)) != 0).ToString();
					else if (tn.IndexOf("Int") >= 0 || tn.IndexOf("Enum") >= 0) val = I(pl, off).ToString();
				}
				catch { }
				sb.Append(" " + fn + "=" + val);
			}
		}
		return sb.ToString();
	}

	private static string UiPlayers2()
	{
		var sb = new StringBuilder("players2");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint list = FP(gs, "Players");
		int n = I(list, 12);
		nint items = P(list, 8);
		for (int i = 0; i < n; i++)
		{
			nint pl = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
			if (!Ok(pl)) continue;
			sb.Append("\n[" + i + "]");
			nint it = 0;
			int cnt = 0;
			while (cnt < 14)
			{
				nint f = il2cpp_class_get_fields(RP(pl), ref it);
				if (f == 0) break;
				string fn = CStr(il2cpp_field_get_name(f)) ?? "";
				string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
				if (tn.IndexOf("Int32") < 0 && tn.IndexOf("Boolean") < 0) continue;
				int off = il2cpp_field_get_offset(f);
				string v;
				if (tn.IndexOf("Boolean") >= 0) v = (Marshal.ReadByte(P(pl, off)) != 0) ? "T" : "F";
				else v = I(pl, off).ToString();
				sb.Append(" " + fn + "=" + v);
				cnt++;
			}
		}
		return sb.ToString();
	}

	// ===== 回合判定：控制器类名最可靠 =====
	private static string UiTurn()
	{
		var sb = new StringBuilder("turn");
		nint drv = DriverState();
		if (!Ok(drv)) return sb.Append(" 读不到 GameStateDriver").ToString();
		// 主判据：GameState.CurrentPlayerSlot → Players[slot].Color 是否等于我的颜色
		try
		{
			int offS, offP;
			if (FieldOff(RP(drv), "CurrentPlayerSlot", out offS) && FieldOff(RP(drv), "Players", out offP))
			{
				int slot = I(drv, offS);
				nint list = P(drv, offP);
				int n = Ok(list) ? I(list, 12) : 0;
				if (slot >= 0 && slot < n)
				{
					nint items = P(list, 8);
					int cur = Marshal.ReadInt32((nint)(items.ToInt32() + 16 + slot * 4));
					int cc = Ok(cur) ? FI(cur, "Color") : -1;
					sb.Append(" controller=slot 我的颜色=c" + MyColor + " 是我的回合=" + (cc == MyColor) + " 控制器颜色=c" + cc + " 当前座位=" + slot);
					sb.Append(" TurnType=" + FI(drv, "TurnType") + " 轮次=" + FI(drv, "RoundsCounter") + " 步数=" + FI(drv, "MovesCounter"));
					return sb.ToString();
				}
			}
		}
		catch { }
		nint getCtl = il2cpp_class_get_method_from_name(RP(drv), "get_CurrentPlayerController", 0);
		nint ctl = 0;
		if (getCtl != 0)
		{
			ctl = InvokeInstance0(getCtl, drv);
		}
		if (!Ok(ctl))
		{
			// 退路：Driver 上的 CurrentPlayerController 字段
			int offC;
			if (FieldOff(RP(drv), "CurrentPlayerController", out offC)) ctl = P(drv, offC);
		}
		if (!Ok(ctl))
		{
			// 再退：GameState.CurrentPlayerSlot + Players 列表
			nint gs0 = DriverState();
			int offS, offP;
			if (Ok(gs0) && FieldOff(RP(gs0), "CurrentPlayerSlot", out offS) && FieldOff(RP(gs0), "Players", out offP))
			{
				int slot = I(gs0, offS);
				nint list0 = P(gs0, offP);
				if (Ok(list0))
				{
					int n0 = I(list0, 12);
					nint items0 = P(list0, 8);
					if (slot >= 0 && slot < n0 && Ok(items0))
					{
						ctl = (nint)Marshal.ReadInt32((nint)(items0.ToInt32() + 16 + slot * 4));
					}
				}
			}
		}
		string cls = Ok(ctl) ? (SafeClassName(RP(ctl)) ?? "?") : "null";
		sb.Append(" controller=" + cls + " 我的颜色=c" + MyColor);
		int off;
		int cColor = PlayerColor(ctl);
		bool isAi = cls.IndexOf("AIPlayer", StringComparison.OrdinalIgnoreCase) >= 0 || cls.IndexOf("AiPlayer", StringComparison.Ordinal) >= 0;
		bool mine = Ok(ctl) && !isAi && cColor == MyColor;
		sb.Append(" 是我的回合=" + mine + " 控制器颜色=" + (cColor >= 0 ? "c" + cColor : "?"));
		nint gs = DriverState();
		if (Ok(gs))
		{
			if (FieldOff(RP(gs), "TurnType", out off)) sb.Append(" TurnType=" + I(gs, off));
			if (FieldOff(RP(gs), "RoundsCounter", out off)) sb.Append(" 轮次=" + I(gs, off));
			if (FieldOff(RP(gs), "MovesCounter", out off)) sb.Append(" 步数=" + I(gs, off));
			if (FieldOff(RP(gs), "CurrentPlayerSlot", out off)) sb.Append(" 当前座位=" + I(gs, off));
		}
		return sb.ToString();
	}

	// 结算分：Rules.GameState.Scores → List<Rules.PlayerScore>
	private static string UiScores()
	{
		nint gs = DriverState();
		if (!Ok(gs)) return "scores: 读不到 GameState";
		nint sc = FieldObj(gs, "Scores");
		if (!Ok(sc)) return "scores: 读不到 Scores";
		var list = Objs(sc);
		var sb = new StringBuilder("scores[" + list.Count + " 名玩家]");
		for (int i = 0; i < list.Count; i++)
		{
			nint ps = list[i];
			if (!Ok(ps)) continue;
			sb.Append(Environment.NewLine + "  玩家" + (i + 1)
				+ " 总=" + FI(ps, "_ts")
				+ " | 鸟=" + FI(ps, "_bp")
				+ " 奖励=" + FI(ps, "_bcp")
				+ " 目标=" + FI(ps, "_gp")
				+ " 蛋=" + FI(ps, "_ep")
				+ " 缓存食=" + FI(ps, "_cfp")
				+ " 塞牌=" + FI(ps, "_tcp")
				+ " 花蜜=" + FI(ps, "_snp")
				+ " 其他=" + FI(ps, "_ft"));
		}
		return sb.ToString();
	}

	// 每轮目标分：Goal._p（GoalPlayer）里的 _score/_count/_place（ObscuredInt）
	// 每轮目标计分：Goal._p[j] = 玩家 j 的 {进度计数 _count, 名次 _place(0=第1名,1=第2,2=第3,3=无进度), 得分 _score}
	// 每轮目标计分：按“玩家数组顺序”取 _p[j]，并用玩家 ID/颜色标注（轮转后顺序会变）
	// 诊断：我的玩家ID / 当前行动玩家ID / 座位槽

	// 诊断：回合外“能力触发”数据（发起者/受影响者/鸟），来自 GameState.InterjectionTurnData
	private static string UiInterjection()
	{
		var sb = new StringBuilder("interj");
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
			nint it = FieldObj(gs, "InterjectionTurnData");
			if (!Ok(it)) return sb.Append(" InterjectionTurnData=空").ToString();
			sb.AppendLine();
			AppendAllFieldsWide(sb, it, 50);
			nint q = FieldObj(gs, "InterjectionsQueue");
			if (Ok(q))
			{
				sb.AppendLine("[InterjectionsQueue]");
				AppendAllFieldsWide(sb, q, 40);
			}
		}
		catch (Exception e) { sb.Append(" 异常:" + e.GetType().Name); }
		return sb.ToString();
	}

	private static string UiRoundScore()
	{
		nint gs = DriverState();
		if (!Ok(gs)) return "rscore: 读不到 GameState";
		nint gb = FP(gs, "GoalBoardState");
		if (!Ok(gb)) return "rscore: 读不到 GoalBoardState";
		var players = Objs(FP(gs, "Players"));
		nint me = MyPlayerObj();
		var goals = Objs(FP(gb, "Goals"));
		int cur = FI(gs, "RoundsCounter");
		var sb = new StringBuilder("roundscore[4 轮]");
		for (int i = 0; i < goals.Count; i++)
		{
			string gn = GoalName(gs, i);
			var gps = Objs(FP(goals[i], "_p"));
			sb.Append(Environment.NewLine + "  R" + (i + 1) + (i == cur ? "(本轮)" : "") + " 目标:" + gn);
			for (int j = 0; j < gps.Count; j++)
			{
				int o1, o2, o3;
				int sc = FieldOff(RP(gps[j]), "_score", out o1) ? Obsc(gps[j], o1) : -1;
				int ct = FieldOff(RP(gps[j]), "_count", out o2) ? Obsc(gps[j], o2) : -1;
				int pl = FieldOff(RP(gps[j]), "_place", out o3) ? Obsc(gps[j], o3) : -1;
				string place = pl == 0 ? "第1名" : (pl == 1 ? "第2名" : (pl == 2 ? "第3名" : (pl == 3 ? "无进度" : ("名次?" + pl))));
				// 玩家身份：优先玩家 ID（字符串），其次颜色；不依赖列表下标
				string who = "?号";
				string pid = "";
				int col = -1;
				bool isMe = false;
				if (j < players.Count)
				{
					nint pq = players[j];
					int ioff;
					if (FieldOff(RP(pq), "ID", out ioff)) pid = Str(P(pq, ioff)) ?? "";
					col = FI(pq, "Color");
					isMe = Ok(me) && pq == me;
					who = (pid.Length > 0 ? (pid + "号") : ("位" + (j + 1))) + (col >= 0 ? ("c" + col) : "") + (isMe ? " 我方" : "");
				}
				sb.Append(Environment.NewLine + "    " + who + " 计数" + ct + " " + place + " " + sc + "分");
			}
		}
		return sb.ToString();
	}

	// 方法 B（安全）：只按名字爬父链找计分条文本，不做 GetComponent（避免 AV）
	private static string UiRoundScoreUi()
	{
		var sb = new StringBuilder("roundscoreui");
		try
		{
			nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
			if (tmpCls == 0) return sb.Append(" 无 TMP").ToString();
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint getPar = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			int hits = 0;
			foreach (nint tm in FindAllOf(tmpCls))
			{
				if (!Ok(tm) || !InHier(tm)) continue;
				int off;
				if (!FieldOff(RP(tm), "m_text", out off)) continue;
				string tx = (Str(P(tm, off)) ?? "").Trim();
				if (tx.Length == 0) continue;
				nint tr = InvokeInstance0(compTr, tm);
				string path = "";
				bool interesting = false;
				for (int d = 0; d < 8 && Ok(tr); d++)
				{
					string nm = SafeName(getName, getGoOf2(tr)) ?? "?";
					if (nm.IndexOf("EndOfRoundTrack", StringComparison.OrdinalIgnoreCase) >= 0) interesting = true;
					if (nm.IndexOf("GoalsSlots", StringComparison.OrdinalIgnoreCase) >= 0) interesting = true;
					if (nm.IndexOf("TotalScore", StringComparison.OrdinalIgnoreCase) >= 0) interesting = true;
					path = nm + "/" + path;
					tr = InvokeInstance0(getPar, tr);
				}
				if (!interesting) continue;
				hits++;
				sb.Append(Environment.NewLine + "  " + path + " = " + StdPlain(tx));
				if (hits >= 120) break;
			}
		}
		catch (Exception e2) { sb.Append(" 异常:" + e2.GetType().Name); }
		return sb.ToString();
	}

	private static string UiL1()
	{
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return "l1 未开始对局";
			nint me = MyPlayerObj();
			if (!Ok(me)) return "l1 找不到我方玩家对象";
			List<nint> plist = Objs(FP(gs, "Players"));
			if (plist.Count == 0) return "l1 玩家列表为空";
			StringBuilder sb = new StringBuilder();
			sb.Append(RenderMine(gs, me, plist));
			return sb.ToString();
		}
		catch (Exception ex) { return "l1 失败:" + ex.GetType().Name + " " + ex.Message; }
	}

	private static string UiState()
	{
		var sb = new StringBuilder("state");
		bool draft = CondMet("draft");
		// 场景名以「选牌/对局」为准：CardChoiceWithDeck 常驻会让 SceneNow() 永远返回 cards

		sb.Append(" 选牌=" + (draft ? "是" : "否"));
		nint gs = DriverState();
		bool match = Ok(gs);
		if (match)
		{
			int off;
			if (FieldOff(RP(gs), "Players", out off))
			{
				nint lst = P(gs, off);
				sb.Append(" 玩家=" + (Ok(lst) ? I(lst, 12).ToString() : "?"));
			}
			if (FieldOff(RP(gs), "MovesCounter", out off)) sb.Append(" 步数=" + I(gs, off));
			if (FieldOff(RP(gs), "RoundsCounter", out off)) sb.Append(" 轮次=" + I(gs, off));
		}
		else sb.Append(" 对局=未开始");
		sb.Append(" 我的回合=" + (Ok(CurrentDecision()) ? "是" : "否"));   // 有决策 = 轮到我操作
		sb.Append(" 手牌=" + (CondMet("hand") ? "有" : "无"));
		var pop = UiPopupProbe();   // 只读：不再顺手点击
		sb.Append(" 弹窗=" + (pop.IndexOf("无遮挡") >= 0 ? "无" : "有"));
		return sb.ToString();
	}
}
