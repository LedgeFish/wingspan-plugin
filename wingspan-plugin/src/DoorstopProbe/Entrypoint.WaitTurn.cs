// 对应工具：wait_turn　md：docs/工具文档/16-工具-wait_turn.md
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
	private static bool PopupOpen(int idx)
	{
		try
		{
			nint num = FindPanel(idx);
			if (!Ok(num))
			{
				return false;
			}
			nint num2 = ClassAny("", "CustomGameChoosePlayerType");
			if (num2 == 0)
			{
				return false;
			}
			nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
			nint exc = 0;
			nint num4 = il2cpp_runtime_invoke(m, num, new nint[2]
			{
				num3,
				BoxInt(1)
			}, out exc);
			int num5 = (Ok(num4) ? I(num4, 12) : 0);
			nint num6 = ClassAny("UnityEngine", "CanvasGroup");
			if (num6 == 0 || !FieldOff(num6, "m_Alpha", out var off))
			{
				return false;
			}
			for (int i = 0; i < num5; i++)
			{
				nint num7 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 16 + i * 4);
				if (Ok(num7) && (SafeClassName(RP(num7)) ?? "").IndexOf("Local", StringComparison.Ordinal) >= 0 && FieldOff(RP(num7), "canvasGroup", out var off2))
				{
					nint num8 = P(num7, off2);
					if (Ok(num8) && F(num8, off) > 0.5f)
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static void UiWaitChooser(string arg)
	{
		double result = 3.0;
		double.TryParse(arg, out result);
		if (AnyChooserVisible())
		{
			UiAppend("waitchooser -> 选择面板已出现");
			UiNext = DateTime.UtcNow.AddMilliseconds(300.0);
		}
		else if (result <= 0.3)
		{
			UiAppend("waitchooser -> 超时未出现");
		}
		else
		{
			UiCmds.Insert(0, "waitchooser:" + (result - 0.3).ToString("F1"));
			UiNext = DateTime.UtcNow.AddMilliseconds(300.0);
		}
	}

	private static string CnTurnType(string en)
	{
		if (string.IsNullOrEmpty(en))
		{
			return "能力窗口";
		}
		if (en.Contains("Food"))
		{
			return "选择食物";
		}
		if (en.Contains("Egg"))
		{
			return "选择下蛋的鸟";
		}
		if (en.Contains("Draft"))
		{
			return "选牌";
		}
		if (en.Contains("Card"))
		{
			return "选择卡牌";
		}
		if (en.Contains("Tuck"))
		{
			return "塞牌";
		}
		if (en.Contains("Draw"))
		{
			return "抽牌";
		}
		if (en.Contains("RoundEnd"))
		{
			return "回合结束能力";
		}
		if (en.Contains("BetweenTurn"))
		{
			return "回合之间能力";
		}
		if (en.Contains("Interjection"))
		{
			return "其他玩家的能力";
		}
		return "能力: " + en;
	}

	// 统一弹窗检测
	private static string UiPopup()
	{
		var sb = new StringBuilder("popup");
		nint cls = ClassAny("TMPro", "TextMeshProUGUI");
		if (cls == 0) return sb.Append(" 无 TMP").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int tap = 0;
		var texts = new List<string>();
		foreach (nint c in FindAllOf(cls))
		{
			if (!GoActive(c)) continue;
			nint go = getGoOf(c);
			string nm = SafeName(getName, go) ?? "";
			int off;
			if (!FieldOff(RP(c), "m_text", out off)) continue;
			string t = Str(P(c, off));
			if (string.IsNullOrEmpty(t)) continue;
			t = t.Replace("\n", " ").Trim();
			if (nm == "TapText") tap++;
			if (t.Length >= 4 && t.Length <= 90) texts.Add(t);
		}
		sb.Append(" TapText=" + tap);
		int shown = 0;
		foreach (var t in texts)
		{
			if (shown >= 6) break;
			if (t.IndexOf("点击", StringComparison.Ordinal) >= 0 || t.IndexOf("确定", StringComparison.Ordinal) >= 0 || t.IndexOf("继续", StringComparison.Ordinal) >= 0 || t.IndexOf("你不能", StringComparison.Ordinal) >= 0 || t.IndexOf("警告", StringComparison.Ordinal) >= 0)
			{
				sb.Append("\n  提示:" + t);
				shown++;
			}
		}
		return sb.ToString();
	}




	private static string PopupMaskText()
	{
		nint cls = ClassAny("TMPro", "TextMeshProUGUI");
		if (cls == 0) return null;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		string found = null;
		foreach (nint c in FindAllOf(cls))
		{
			if (!GoActive(c)) continue;
			nint go = getGoOf(c);
			if ((SafeName(getName, go) ?? "") != "TapText") continue;
			if (!InHier(c)) continue;
			int off;
			if (!FieldOff(RP(c), "m_text", out off)) continue;
			string t = Str(P(c, off));
			if (string.IsNullOrEmpty(t)) continue;
			if (t.IndexOf("任意处", StringComparison.Ordinal) >= 0 || t.IndexOf("点击开始回合", StringComparison.Ordinal) >= 0)
			{
				if (!TmpVisible(c)) continue;
				found = t.Replace("\n", " ").Trim();
				break;
			}
		}
		return found;
	}

	private static string UiPopupProbe()
	{
		string m = PopupMaskText();
		return m == null ? "popup: 无遮挡" : "popup: 有遮挡（" + m + "）";
	}

	private static string UiPopupClose()
	{
		string mask = PopupMaskText();
		if (mask == null) return "popupclose: 无遮挡（跳过）";
		// 优先用组件点击关掉（不动鼠标、不抢焦点）
		try { UiClickGo("NEXT"); } catch { }
		System.Threading.Thread.Sleep(300);
		if (PopupMaskText() == null) return "popupclose: 已用 NEXT 关闭（" + mask + "）";
		// 组件点不掉才考虑鼠标；noclick.on 存在时连这条路也封掉
		if (File.Exists(Path.Combine(OutDir, "noclick.on"))) return "popupclose: 遮罩仍在（" + mask + "）,noclick.on 已禁止鼠标点击";
		string safe = UiClickAtCursorSafe();
		System.Threading.Thread.Sleep(400);
		return "popupclose: " + safe + "（" + mask + "）";
	}

	// 回合开始：关弹窗 + 输出我方状态
	private static string UiTurnStart()
	{
		var sb = new StringBuilder("[回合开始]");
		// 回合横幅用 MCButton NEXT 关闭（实测有效）
		try { sb.Append("\n  关横幅:" + UiClickGo("NEXT")); } catch { }
		System.Threading.Thread.Sleep(600);
		sb.Append("\n  " + UiPopupClose().Replace("\n", " "));
		sb.Append("\n  " + UiTurn().Replace("\n", " "));
		sb.Append("\n" + UiHandData());
		sb.Append("\n" + UiTray().Replace("\n", "\n  "));
		return sb.ToString();
	}

	// 关横幅：扫出所有以 _Popup 结尾的类，对所有「活跃实例」调关闭方法。
	// 横幅判定（唯一真源）：找「点击开始回合/任意处/点击继续」的 TMP 文本
	// 返回文本，无横幅时以 “无” 结尾
	private static string UiBannerCheck()
	{
		var sb = new StringBuilder("bannercheck");
		int n = 0;
		try
		{
			nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			if (tmpCls != 0)
			foreach (nint t in FindAllOf(tmpCls))
			{
				if (!Ok(t) || !InHier(t) || !GoActive(t)) continue;
				int moff;
				if (!FieldOff(RP(t), "m_text", out moff)) continue;
				string txt = Str(P(t, moff)) ?? "";
				if (txt.IndexOf("点击开始回合", StringComparison.Ordinal) < 0 && txt.IndexOf("任意处", StringComparison.Ordinal) < 0 && txt.IndexOf("点击继续", StringComparison.Ordinal) < 0) continue;
				int enOff;
				if (FieldOffDeep(t, "m_Enabled", out enOff) && I(t, enOff) == 0) continue;   // 组件被 disable = 横幅已隐藏
				n++;
				nint go = getGoOf(t);
				string kind = txt.IndexOf("点击开始回合", StringComparison.Ordinal) >= 0 ? "[开始回合]"
					: (txt.IndexOf("点击继续", StringComparison.Ordinal) >= 0 ? "[继续]" : "[任意处]");
				string visTag = "[不可见]";
				try { if (TmpVisible(t) && !HiddenByCanvas(t)) visTag = "[可见]"; } catch { }
				sb.Append(" | " + kind + visTag + (Ok(go) ? (SafeName(getName, go) ?? "?") : "?"));
			}
		}
		catch (Exception ex) { sb.Append(" 异常 " + ex.GetType().Name); }
		if (n == 0) sb.Append(" 无"); else sb.Append(" 共" + n + "处");
		return sb.ToString();
	}


	// 强制隐藏横幅：拿组件上的 CanvasGroup 与 IsVisible 字段直接改
	private static string UiHideBanner()
	{
		var sb = new StringBuilder("hidebanner");
		nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
		nint popCls = ClassAny("", "IncomingInterjectionTurnAnnouncement_Popup");
		if (tmpCls == 0 || popCls == 0) return sb.Append(" 缺类").ToString();
		nint goCls = ClassAny("UnityEngine", "GameObject");
		nint getComp = il2cpp_class_get_method_from_name(goCls, "GetComponent", 1);
		nint popType = il2cpp_type_get_object(il2cpp_class_get_type(popCls));
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(tmpCls))
		{
			if (!Ok(c) || !InHier(c) || !GoActive(c)) continue;
			int moff;
			if (!FieldOff(RP(c), "m_text", out moff)) continue;
			string t = Str(P(c, moff)) ?? "";
			if (t.IndexOf("点击开始回合", StringComparison.Ordinal) < 0 && t.IndexOf("任意处", StringComparison.Ordinal) < 0) continue;
			nint tr = InvokeInstance0(getTr, c);
			for (int d = 0; d < 4 && Ok(tr); d++)
			{
				nint go = InvokeInstance0(getGo, tr);
				if (Ok(go))
				{
					nint pop = il2cpp_runtime_invoke(getComp, go, new nint[1] { popType }, out nint e0);
					if (Ok(pop))
					{
						// 1) CanvasGroup 隐藏
						nint cg = FieldObj(pop, "CanvasGroup");
						if (Ok(cg))
						{
							int off;
							if (FieldOff(RP(cg), "m_Alpha", out off)) { Marshal.WriteInt32((nint)(cg.ToInt32() + off), BitConverter.ToInt32(BitConverter.GetBytes(0f), 0)); sb.Append(" alpha=0"); }
							if (FieldOff(RP(cg), "m_BlocksRaycasts", out off)) { Marshal.WriteByte((nint)(cg.ToInt32() + off), 0); sb.Append(" raycast=off"); }
							if (FieldOff(RP(cg), "m_Interactable", out off)) { Marshal.WriteByte((nint)(cg.ToInt32() + off), 0); sb.Append(" interactable=off"); }
						}
						else sb.Append(" 无CanvasGroup");
						// 2) IsVisible = false
						int voff;
						if (FieldOff(RP(pop), "<IsVisible>k__BackingField", out voff)) { Marshal.WriteByte((nint)(pop.ToInt32() + voff), 0); sb.Append(" IsVisible=false"); }
						// 3) GO 失活
						nint setActive = il2cpp_class_get_method_from_name(goCls, "SetActive", 1);
						if (setActive != 0)
						{
							nint boxed = BoxBool(false);
							il2cpp_runtime_invoke(setActive, go, new nint[1] { boxed }, out nint e2);
							sb.Append(" SetActive(false) exc=" + e2.ToString("X"));
						}
						return sb.Append(" ← " + (SafeName(getName, go) ?? "?")).ToString();
					}
				}
				tr = InvokeInstance0(getParent, tr);
			}
		}
		return sb.Append(" 没找到横幅").ToString();
	}

	// 回合结束计分面板：场景里有激活的 TotalScore 物体（实测面板显示时 active=1，平时 0）
	// 回合结束的“轮末目标”计分面板（面板上一定有“轮末目标/总得分”字样）
	// 用“玩家ID”判定是否轮到我（轮转制下座位号会变，颜色也可能读错）
	// 当前决策类名（popup 盖住时 now 只显示 popup，这里直接读 CurrentDecision）
	// 我的玩家ID（字符串，轮转无关）
	internal static string MyPlayerId()
	{
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return "";
			int o;
			return FieldOff(RP(me), "ID", out o) ? (Str(P(me, o)) ?? "") : "";
		}
		catch { return ""; }
	}

	// 回合外能力触发里“需要响应的玩家ID”（InterjectionTurnData._rct）
	internal static string InterjectionTargetId()
	{
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return "";
			nint it = FieldObj(gs, "InterjectionTurnData");
			if (!Ok(it)) return "";
			int o;
			return FieldOff(RP(it), "_rct", out o) ? (Str(P(it, o)) ?? "") : "";
		}
		catch { return ""; }
	}

	// 横幅是否该由我处理：我的回合 或 能力影响的目标是我
	// 诊断：横幅归属相关值一次性打印
	internal static string BannerDiag()
	{
		try
		{
			return "bmdig myId=" + MyPlayerId() + " curId=" + CurrentPlayerId() + " rct=" + InterjectionTargetId()
				+ " isMine=" + (IsMyTurnById() ? "1" : "0") + " bannerMine=" + (BannerIsMine() ? "1" : "0")
				+ " bannerUp=" + (BannerPopupUp() ? "1" : "0");
		}
		catch (Exception e) { return "bmdig 异常:" + e.GetType().Name; }
	}

	internal static string CurrentPlayerId()
	{
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return "";
			int o;
			return FieldOff(RP(gs), "CurrentPlayerID", out o) ? (Str(P(gs, o)) ?? "") : "";
		}
		catch { return ""; }
	}

	internal static bool BannerIsMine()
	{
		if (IsMyTurnById()) return true;
		string me = MyPlayerId();
		string tgt = InterjectionTargetId();
		return me.Length > 0 && tgt.Length > 0 && me.Trim() == tgt.Trim();
	}

	internal static string DecisionClass()
	{
		try
		{
			nint d = CurrentDecision();
			return Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
		}
		catch { return ""; }
	}

	internal static bool IsMyTurnById()
	{
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return false;
			nint me = MyPlayerObj();
			if (!Ok(me)) return false;
			int o1, o2;
			string myId = FieldOff(RP(me), "ID", out o1) ? (Str(P(me, o1)) ?? "") : "";
			string curId = FieldOff(RP(gs), "CurrentPlayerID", out o2) ? (Str(P(gs, o2)) ?? "") : "";
			if (myId.Length == 0 || curId.Length == 0) return false;
			return myId.Trim() == curId.Trim();
		}
		catch { return false; }
	}

	internal static bool RoundGoalPanelUp()
	{
		try
		{
			if (FindPromptText("轮末目标") != null) return true;
			if (FindPromptText("总得分") != null) return true;
		}
		catch { }
		return false;
	}


	internal static bool TurnBannerVisible()
	{
		if (Ok(CurrentDecision())) return false;
		if (SkipPopupVisible()) return false;
		return BannerTextVisible();
	}

	internal static bool TurnBannerUp() { return TurnBannerVisible(); }

internal static bool BannerTextVisible()
	{
		try
		{
			nint cls = ClassAny("TMPro", "TextMeshProUGUI");
			if (cls == 0) return false;
			foreach (nint t in FindAllOf(cls))
			{
				if (!Ok(t) || !InHier(t) || !GoActive(t)) continue;
				int off;
				if (!FieldOff(RP(t), "m_text", out off)) continue;
				string s = Str(P(t, off));
				if (string.IsNullOrEmpty(s)) continue;
				if (s.IndexOf("点击开始回合", StringComparison.Ordinal) < 0 && s.IndexOf("任意处", StringComparison.Ordinal) < 0) continue;
				if (!TmpVisible(t)) continue;
				try { if (HiddenByCanvas(t)) continue; } catch { }
				return true;
			}
		}
		catch { }
		return false;
	}

internal static bool BannerPopupUp()
{
	try
	{
		nint cls = ClassAny("", "NewTurnAnnouncement_Popup");
		if (cls == 0) return false;
		foreach (nint pop in FindAllOf(cls))
		{
			if (!Ok(pop) || !InHier(pop)) continue;
			int off;
			bool hiding = FieldOffDeep(pop, "_hiding", out off) && I(pop, off) != 0;
			bool removing = FieldOffDeep(pop, "_removeCounter", out off) && I(pop, off) != 0;
			if (hiding || removing) continue;
			try { if (!TmpVisible(pop)) continue; } catch { }
			return true;
		}
	}
	catch { }
	return false;
}

	private static string UiNow()
	{
		// 开局选牌窗：CurrentDecision() 扫不到它（InHier=false），必须单独报，
		// 否则 wait_turn 以为「没有决策」就去发 C —— C 在选牌界面等于确认/提交。
		if (TurnBannerUp()) return "now: NewTurnAnnouncement_Popup  ← 自己的回合开始横幅（点 TapText 中心收起,不要按空格）";
		if (DraftWindowUp()) return "now: PlayerResourcesSetup_Decision  ← 开局选牌窗口（选鸟卡/食物/奖励卡）,用 pick_draft 选牌,别按空格";
		nint d = CurrentDecision();
		if (!Ok(d)) return "now: 当前没有决策（可能在动画/全屏层,试试 accept 或 wait）";
		string cls = SafeClassName(RP(d)) ?? "?";
		bool isAction = cls.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0;
		bool isWait = cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) >= 0;
		var sb = new StringBuilder("now: " + cls);
		if (isAction) sb.Append("  ← 我的回合,选行动");
		else if (isWait) sb.Append("  ← 等对手");
		else
		{
			sb.Append("  ← 能力窗口（可能来自对手的鸟,回合外触发）");
			string[] row = AbilTable.Lookup(cls);
			if (row != null) sb.Append(Environment.NewLine + "  建议: " + row[3]);
			else sb.Append(Environment.NewLine + "  未登记 → 调 ability_settle() 看结构推断");
		}
		return sb.ToString();
	}

	private static nint FindExpansionPopup()
	{
		nint cls = ClassAny("", "CustomGameChooseExpansion_Popup");
		if (cls == 0) return 0;
		foreach (nint o in FindAllOf(cls)) if (Ok(o) && InHier(o)) return o;
		return 0;
	}

	// 检测并处理「想要跳过 / 要触发能力吗」弹窗
	// preferContinue=true → 点"不跳过"（回到面板继续操作）
	// preferContinue=false → 点"跳过"（放弃该能力）
	// 共用跳过函数：skip=true 点「跳过」，false 点「不跳过/继续」；返回可读结果
	internal static string SkipPower(bool skip)
	{
		try
		{
			if (!SkipPopupVisible()) return "无跳过窗";
			bool ok = HandleSkipPopup(!skip);   // HandleSkipPopup(preferContinue)：true=继续
			return ok ? (skip ? "已点「跳过」" : "已点「不跳过」") : "点击未生效";
		}
		catch (Exception e) { return "跳过异常:" + e.GetType().Name; }
	}

	internal static bool HandleSkipPopup(bool preferContinue)
	{
		nint popCls = ClassAny("", "SkipPower_Popup");
		if (popCls == 0) return false;
		foreach (nint pc in FindAllOf(popCls))
		{
			if (!Ok(pc) || !InHier(pc)) continue;
			int voff;
			if (FieldOffDeep(pc, "<IsVisible>k__BackingField", out voff) && I(pc, voff) == 0) continue;
			nint m = il2cpp_class_get_method_from_name(RP(pc), preferContinue ? "Continue" : "Skip", 0);
			if (m != 0)
			{
				il2cpp_runtime_invoke(m, pc, null, out nint e0);
				return e0 == 0;
			}
			// 【R64④】弹窗没有 Continue/Skip 方法时，真正点它的按钮/开关（名字里带 continue/skip/yes/no）
			nint kk = RP(pc);
			for (int depth = 0; depth < 3 && Ok(kk); depth++)
			{
				nint iter2 = 0;
				while (true)
				{
					nint f2 = il2cpp_class_get_fields(kk, ref iter2);
					if (f2 == 0) break;
					if ((il2cpp_field_get_flags(f2) & 0x10) != 0) continue;
					string fn2 = CStr(il2cpp_field_get_name(f2)) ?? "";
					string low2 = fn2.ToLowerInvariant();
					bool hit2 = preferContinue ? (low2.Contains("continue") || (low2.Contains("no") && low2.Contains("toggle")))
						: (low2.Contains("skip") || (low2.Contains("yes") && low2.Contains("toggle")));
					if (!hit2) continue;
					if (!FieldOffDeep(pc, fn2, out int foff2)) continue;
					nint ctl = P(pc, foff2);
					if (!PlausibleObj(ctl) || !NativeAlive(ctl)) continue;
					string rr2 = Settle.PressFieldOn(pc, fn2);
					return rr2.IndexOf("exc=0", StringComparison.Ordinal) >= 0;
				}
				kk = il2cpp_class_get_parent(kk);
			}
			continue;
		}
		return false;
	}

	// 跳过弹窗（SkipPower_Popup）当前是否真的挡在屏幕上。
	// 注意：<IsVisible> 同样不可信——弹窗关掉后实例留在场景里，IsVisible 仍为 True，
	// 只有 _hiding / _removeCounter 变成 True（实测就是这样，导致横幅判据一直被它挡掉）。
	// 所以判据 = IsVisible && !_hiding && !_removeCounter && 文字控件真的可见。
	internal static bool SkipPopupVisible()
	{
		// 文本判据最稳：弹窗标题「想要跳过」/正文「如果选择跳过」只要在屏幕上就算弹出
		try
		{
			if (FindPromptText("想要跳过") != null) return true;
			if (FindPromptText("如果选择跳过") != null) return true;
		}
		catch { }
		nint popCls = ClassAny("", "SkipPower_Popup");
		if (popCls == 0) return false;
		foreach (nint pc in FindAllOf(popCls))
		{
			if (!Ok(pc) || !InHier(pc)) continue;
			int voff;
			if (FieldOffDeep(pc, "<IsVisible>k__BackingField", out voff) && I(pc, voff) == 0) continue;
			int hoff;
			if (FieldOffDeep(pc, "_hiding", out hoff) && I(pc, hoff) != 0) continue;
			if (FieldOffDeep(pc, "_removeCounter", out hoff) && I(pc, hoff) != 0) continue;
			int toff;
			if (FieldOffDeep(pc, "skipBenefitText", out toff))
			{
				nint t = P(pc, toff);
				if (Ok(t) && !TmpVisible(t)) continue;
			}
			return true;
		}
		return false;
	}

	// 点「不跳过/继续」把面板要回来（绝不用 C：C 会把弹窗当成确认吃掉）
	internal static string SkipPopupDismiss()
	{
		if (!SkipPopupVisible()) return "无跳过窗";
		bool ok = HandleSkipPopup(true);
		return ok ? "跳过窗已点「不跳过/继续」回面板" : "跳过窗还在,点 Continue 没成功";
	}
}
