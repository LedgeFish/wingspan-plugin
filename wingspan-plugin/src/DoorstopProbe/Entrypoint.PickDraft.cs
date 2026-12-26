// 对应工具：pick_draft　md：docs/工具文档/15-工具-pick_draft.md
// ❌ 未验收（今天修改了轮询间隔：每 3s 一次、最多 6 分钟；需重新测试验收）。改动前再次确认 md 与验收清单。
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
	private static string UiDraftInfo()
	{
		if (BirdPower.Count == 0) LoadExtras();
		if (ZhBonusDesc.Count == 0) LoadZh();
		var sb = new StringBuilder();
		sb.AppendLine("[开局选牌·候选信息]");
		nint getName2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint getTr2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint clsV = ClassAny("", "BirdCardView");
		int n = 0;
		var cardLines = new List<string>();
		var trayIds = new List<int>();
		if (clsV != 0)
		{
			foreach (nint v in FindAllOf(clsV))
			{
				if (!Ok(v) || !InHier(v)) continue;
				string nm = SafeName(getName2, getGoOf(v)) ?? "";
				int id = -1;
				int us = nm.LastIndexOf('_');
				if (us > 0) int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id);
				if (id <= 0) continue;
				nint trv = InvokeInstance0(getTr2, v);
				if (InScopeLike(trv, "CardTray")) { if (!trayIds.Contains(id)) trayIds.Add(id); continue; }   // 托盘卡不可选,单列
				n++;
				cardLines.Add(StdBirdLine1(id, n));
				cardLines.Add(StdBirdLine2(id));
			}
		}
		sb.AppendLine("[鸟类卡] " + n + " 张");
		foreach (string cl in cardLines) sb.AppendLine(cl);
		if (n == 0) sb.AppendLine("  E31 没读到鸟卡（若本局不选鸟卡可忽略；否则可能不在选牌界面）");
		// 食物：开局每种各 1 份（大洋洲开启时额外 1 蜜）
		sb.AppendLine("[食物] 1虫 1麦 1果 1鱼 1鼠" + (HasOceania() ? " 1蜜" : ""));
		// 奖励卡：优先决策字段 _bonuses，其次 BonusCardView 卡面
		int off;
		int nbon = 0;
		var bonLines = new List<string>();
		var seen = new List<int>();
		nint d = GetDecision();
		if (!Ok(d)) d = FindAnyDecision();
		if (Ok(d) && FieldOffDeep(d, "_bonuses", out off))
		{
			nint bl = P(d, off);
			int cnt = ListLen(bl);
			for (int i = 0; i < cnt; i++)
			{
				int bid = (int)ListItem(bl, i);
				if (bid <= 0 || seen.Contains(bid)) continue;
				seen.Add(bid);
				nbon++;
				bonLines.Add(StdBonusLine1(bid, nbon));
				bonLines.Add(StdBonusLine2(bid));
			}
		}
		if (nbon <= 0) nbon = ScanBonusViews(bonLines, seen);
		sb.AppendLine("[奖励卡] " + nbon + " 张");
		foreach (string bl2 in bonLines) sb.AppendLine(bl2);
		if (trayIds.Count > 0)
		{
			sb.AppendLine("[托盘预览] " + trayIds.Count + " 张");
			sb.AppendLine("  ※ 托盘预览的卡牌只作为你选牌时的决策判断,不可选");
			for (int i = 0; i < trayIds.Count; i++)
			{
				string l1 = StdBirdLine1(trayIds[i], i + 1);
				int hpos = l1.IndexOf('#');
				sb.AppendLine("  T" + (hpos >= 0 ? l1.Substring(hpos) : (i + 1) + " id=" + trayIds[i]));
				sb.AppendLine(StdBirdLine2(trayIds[i]));
			}
		}
		sb.AppendLine("[填写提示] 鸟类卡 + 食物的合计必须是 5,再选 1 张奖励卡");
		sb.AppendLine("  ※ 开局选牌过程中,每种食物只能选一次（同种食物点第二次会取消选择）");
		sb.AppendLine("[填参格式] picks=\"鸟类卡id|食物名|奖励卡id\"");
		sb.AppendLine("  示例: picks=\"107,42,1|麦,鼠|2\"");
		return sb.ToString();
	}

	// 只提交奖励卡（起始资源窗的 Bonus 页）：点 bonus:<id> → NEXT
	private static string UiDraftBonusPick(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "draft_bonus_pick: 需要奖励卡 id";
		var steps = new List<string> { "wait:400", "bonus:" + id, "wait:1200", "go:NEXT", "wait:2500", "pickcheck" };
		EnqueueFlow(steps);
		return "OK 已提交奖励卡 id=" + id + " （排队 " + steps.Count + " 步）";
	}

	private static string UiDraftBonus()
	{
		var lines = new List<string>();
		var seen = new List<int>();
		int n = ScanBonusViews(lines, seen);
		var sb = new StringBuilder("draftbonus " + n);
		foreach (string l in lines) sb.Append("\n" + l);
		return sb.ToString();
	}

	// draft 提交后的简报：只报「拿到了什么」，详细棋盘交给 wait_turn / get_state
	// 选牌成功：一行摘要（食物只列非零；蜜只有大洋洲开启才有）
	private static string UiDraftSummary()
	{
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return "[选牌成功]（读不到玩家信息）";
			var birds = new List<string>();
			foreach (int id in Ints(FP(me, "BirdCards"))) birds.Add(BirdZh(id) + "_" + id);
			var bons = new List<string>();
			foreach (int id in Ints(FP(me, "BonusCards"))) bons.Add(BonusZh(id) + "_" + id);
			// 食物只列非零
			string[] fld = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
			string[] zh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
			var fsb = new StringBuilder();
			nint pf = FieldObj(me, "_pf");
			for (int k2 = 0; k2 < fld.Length; k2++)
			{
				int off;
				if (!Ok(pf) || !FieldOff(RP(pf), fld[k2], out off)) continue;
				int v = I(pf, off) ^ I(pf, off + 4);
				if (v < 0 || v > 30) v = I(pf, off + 12);
				if (v > 0) fsb.Append(v).Append(zh[k2]).Append(' ');
			}
			return "[选牌成功] 鸟类卡:" + string.Join(",", birds.ToArray())
				+ " | 食物:" + (fsb.Length > 0 ? fsb.ToString().TrimEnd() : "无")
				+ " | 奖励卡:" + (bons.Count > 0 ? string.Join(",", bons.ToArray()) : "无");
		}
		catch (Exception e) { return "[选牌成功]（摘要读取失败: " + e.GetType().Name + "）"; }
	}

	// 直接点卡面（无决策界面用）：点一次=选中；已选中就跳过，避免二次点击取消
	// 直接点卡面（无决策界面用）：点一次=选中；不做二次点击（二次会取消选中）
	private static string UiDraftCard(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "draftcard: 需要鸟卡 id";
		nint clsV = ClassAny("", "BirdCardView");
		if (clsV == 0) return "draftcard: 没有 BirdCardView 类";
		nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint hit = 0;
		foreach (nint v in FindAllOf(clsV))
		{
			if (!Ok(v) || !InHier(v)) continue;
			nint og = getGoOf(v);
			string onm = Ok(og) ? (SafeName(gnm, og) ?? "") : "";
			int us = onm.LastIndexOf('_');
			int bid = -1;
			if (us > 0) int.TryParse(onm.Substring(us + 1).Replace("(Clone)", "").Trim(), out bid);
			if (bid == id) { hit = v; break; }
		}
		if (!Ok(hit)) return "draftcard: 界面没有 id=" + id + " 的鸟卡";
		nint g = getGoOf(hit);
		string nm = Ok(g) ? (SafeName(gnm, g) ?? "") : "";
		string r = UiClickGo(nm);
		return "draftcard id=" + id + " (" + nm + ") → " + (r ?? "").Replace("\n", " ").Trim();
	}

	private static string UiDraftSet(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "draft_set: 需要 0 或 1";
		}
		nint num = FindActiveVariant(out var _);
		if (num == 0)
		{
			return "draft_set: 没找到 Variant";
		}
		int num2 = PanelFieldOff(ClassAny("", "CustomGameMenuSettingsVariant"), "UseSwiftStart");
		if (num2 < 0)
		{
			return "draft_set: 没找到 UseSwiftStart 字段";
		}
		byte b = Marshal.ReadByte(((IntPtr)num).ToInt32() + num2);
		Marshal.WriteByte(((IntPtr)num).ToInt32() + num2, (byte)result);
		byte b2 = Marshal.ReadByte(((IntPtr)num).ToInt32() + num2);
		return "draft_set UseSwiftStart off=" + num2 + " " + b + " -> " + b2;
	}

	private static string UiDraftState()
	{
		StringBuilder sb = new StringBuilder("draft_state");
		nint d = GetDecision();
		if (!Ok(d)) return sb.Append(" 没有决策实例").ToString();
		int cards = 0;
		nint list = 0;
		int off;
		if (FieldOff(RP(d), "_cardsTaken", out off)) list = P(d, off);
		if (Ok(list))
		{
			cards = I(list, 12);
			sb.Append("\n  _cardsTaken n=" + cards);
			nint items = P(list, 8);
			if (Ok(items))
			{
				for (int i = 0; i < cards && i < 10; i++)
				{
					nint v = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
					if (!Ok(v)) continue;
					nint go = getGoOf(v);
					nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
					sb.Append(" " + (SafeName(getName, go) ?? "?"));
				}
			}
		}
		if (FieldOff(RP(d), "_foodSelected", out off)) sb.Append("\n  _foodSelected=" + I(d, off));
		if (FieldOff(RP(d), "_bonusCardTaken", out off))
		{
			nint b = P(d, off);
			if (Ok(b))
			{
				nint go2 = getGoOf(b);
				nint getName2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				sb.Append("\n  _bonusCardTaken=" + (SafeName(getName2, go2) ?? "?"));
			}
			else sb.Append("\n  _bonusCardTaken=空");
		}
		if (FieldOff(RP(d), "_cardsAvailable", out off))
		{
			nint av = P(d, off);
			if (Ok(av)) sb.Append("\n  _cardsAvailable n=" + I(av, 12));
		}
		return sb.ToString();
	}

	// 现状摘要：决策类名 + 是否能力窗口 + 建议
	// 开局选牌窗口的唯一判据：PlayerResourcesSetup_Decision 有实例且 IsVisible。
	// 实测该窗口 CurrentDecision() 扫不到（InHier 判 false），所以它既不是 ChooseAction 也不是普通 *_Decision，
	// 必须单独认；否则 wait_turn 会以为「没有决策」而去发 C。
	internal static nint DraftDecision()
	{
		nint cls = ClassAny("", "PlayerResourcesSetup_Decision");
		if (cls == 0) return 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c)) continue;
			int voff;
			if (FieldOffDeep(c, "<IsVisible>k__BackingField", out voff) && I(c, voff) == 0) continue;
			return c;
		}
		return 0;
	}

	internal static bool DraftWindowUp()
	{
		nint d = DraftDecision();
		if (!Ok(d)) return false;
		// 开局选牌一定发生在「还没走过任何一步、轮次为 0」的时候；对局中残留下来的实例靠这个排除
		nint gs = DriverState();
		if (Ok(gs))
		{
			int off;
			if (FieldOff(RP(gs), "MovesCounter", out off) && I(gs, off) > 0) return false;
			if (FieldOff(RP(gs), "RoundsCounter", out off) && I(gs, off) > 0) return false;
		}
		return true;
	}

	// 开局选牌窗（PlayerResourcesSetup_Decision）在对局中会作为残留实例留在层级里、IsVisible 恒为 True。
	// 不排除它的话：CurrentDecision() 会把“选牌窗”当当前决策 → now 报不出回合横幅、settle 派发到错误分支。
	private static bool IsStaleDraftDecision(string cn)
	{
		if (cn == null || cn.IndexOf("PlayerResourcesSetup_Decision", StringComparison.Ordinal) < 0) return false;
		try { return !DraftWindowUp(); } catch { return true; }
	}
}
