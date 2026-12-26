// 对应工具：setup_match　md：docs/工具文档/18-工具-setup_match.md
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
	private static string UiDlcMap()
	{
		StringBuilder stringBuilder = new StringBuilder("dlc_map");
		object[][] array = new object[9][]
		{
			new object[2] { 1, "基础" },
			new object[2] { 2, "快速开始" },
			new object[2] { 4, "SB" },
			new object[2] { 8, "欧洲" },
			new object[2] { 16, "大洋洲" },
			new object[2] { 128, "亚洲" },
			new object[2] { 256, "英国" },
			new object[2] { 512, "亚洲新增" },
			new object[2] { 1024, "欧陆" }
		};
		foreach (object[] obj in array)
		{
			int flag = (int)obj[0];
			List<int> list = BirdsOfDlc(flag);
			string text = (string)obj[1];
			if (list.Count == 0)
			{
				stringBuilder.Append("\n" + text + "(" + flag + "): 空");
				continue;
			}
			list.Sort();
			stringBuilder.Append("\n" + text + "(" + flag + ") n=" + list.Count + " 范围=" + list[0] + "-" + list[list.Count - 1] + " 前5=" + string.Join(",", list.GetRange(0, Math.Min(5, list.Count))));
		}
		return stringBuilder.ToString();
	}

	private static string UiCfg2(string arg)
	{
		nint num = FindActiveVariant(out var n);
		if (num == 0)
		{
			return "cfg2: 没找到与面板匹配的 Variant";
		}
		StringBuilder stringBuilder = new StringBuilder("cfg2 variant=" + ((IntPtr)num).ToString("X") + " n=" + n);
		nint num2 = P(P(num, 20), 8);
		for (int i = 0; i < n; i++)
		{
			nint obj = Marshal.ReadInt32(((IntPtr)num2).ToInt32() + 16 + i * 4);
			stringBuilder.Append(" " + (i + 1) + "=" + I(obj, 8));
		}
		return stringBuilder.ToString();
	}

	private static string UiCfgWrite(string arg)
	{
		string[] array = arg.Split(',');
		nint num = FindActiveVariant(out var n);
		if (num == 0)
		{
			return "cfgwrite: 没找到目标 Variant" + VarScanInfo;
		}
		StringBuilder stringBuilder = new StringBuilder("cfgwrite");
		nint num2 = P(P(num, 20), 8);
		for (int i = 0; i < n && i < array.Length; i++)
		{
			if (!int.TryParse(array[i].Trim(), out var result))
			{
				continue;
			}
			int num3 = result switch
			{
				0 => 0, 
				1 => 1, 
				2 => 3, 
				3 => 4, 
				4 => 5, 
				_ => -1, 
			};
			if (num3 >= 0)
			{
				nint obj = Marshal.ReadInt32(((IntPtr)num2).ToInt32() + 16 + i * 4);
				try
				{
					Marshal.WriteInt32(((IntPtr)obj).ToInt32() + 8, num3);
					stringBuilder.Append(" " + (i + 1) + "->" + I(obj, 8));
				}
				catch (Exception)
				{
					stringBuilder.Append(" " + (i + 1) + "失败");
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiCfg(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == 0)
		{
			return "cfg: 没找到 " + clsName;
		}
		StringBuilder stringBuilder = new StringBuilder("cfg " + clsName);
		int i = 0;
		nint iter = 0;
		for (; i < 40; i++)
		{
			nint num2 = il2cpp_class_get_fields(num, ref iter);
			if (num2 == 0)
			{
				break;
			}
			string text = CStr(il2cpp_field_get_name(num2)) ?? "?";
			string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num2))) ?? "?";
			bool flag = (il2cpp_field_get_flags(num2) & 0x10) != 0;
			int num3 = il2cpp_field_get_offset(num2);
			stringBuilder.Append(Environment.NewLine + "  " + (flag ? "[静态] " : "") + text + " (" + text2 + ") @" + num3);
		}
		stringBuilder.Append(Environment.NewLine + " 字段数=" + i);
		return stringBuilder.ToString();
	}

	private static string UiSeatOne(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 2)
		{
			return "seatone: 用法 <n>|<type>";
		}
		if (!int.TryParse(array[0].Trim(), out var result) || !int.TryParse(array[1].Trim(), out var result2))
		{
			return "seatone: 参数错";
		}
		int num = result2 switch
		{
			0 => 0, 
			1 => 1, 
			2 => 3, 
			3 => 4, 
			4 => 5, 
			_ => -1, 
		};
		if (num < 0)
		{
			return "seatone: 类型越界";
		}
		List<string> list = new List<string>
		{
			"seatpanel:" + result,
			"seattype:" + result
		};
		switch (num)
		{
		case 0:
			list.Add("seatpick:" + result + ":NonePlayerButton");
			break;
		case 1:
			list.Add("seatpick:" + result + ":HumanPlayerButton");
			break;
		default:
			list.Add("seatpick:" + result + ":AIPlayerButton");
			switch (num)
			{
			case 3:
				list.Add("seatpick:" + result + ":AIEasyButton");
				break;
			case 4:
				list.Add("seatpick:" + result + ":AINormalButton");
				break;
			case 5:
				list.Add("seatpick:" + result + ":AIHardButton");
				break;
			}
			break;
		}
		list.Add("seatread");
		EnqueueFlow(list);
		return "seatone " + result + " -> " + result2 + " 排队 " + list.Count + " 步";
	}

	private static string UiPage()
	{
		StringBuilder stringBuilder = new StringBuilder("[场景] " + SceneZh(SceneNow()));
		List<string> list = new List<string>();
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI != IntPtr.Zero && FieldOff(C_TmpUI, "m_text", out var off))
		{
			nint[] array = FindAllOf(C_TmpUI);
			foreach (nint num in array)
			{
				if (!InHier(num))
				{
					continue;
				}
				string text = Str(P(num, off));
				if (string.IsNullOrEmpty(text))
				{
					continue;
				}
				text = text.Replace("\n", " ").Trim();
				if (text.Length >= 4 && text.Length <= 70)
				{
					if (text.IndexOf("选出", StringComparison.Ordinal) >= 0 || text.IndexOf("轮次", StringComparison.Ordinal) >= 0 || text.IndexOf("开始", StringComparison.Ordinal) >= 0 || text.IndexOf("奖励卡", StringComparison.Ordinal) >= 0)
					{
						list.Add(text);
					}
					if (list.Count >= 3)
					{
						break;
					}
				}
			}
		}
		if (list.Count > 0)
		{
			stringBuilder.Append(Environment.NewLine + "[标题] " + string.Join(" ／ ", list));
		}
		string text2 = string.Join(" ", list);
		string text3 = "未知";
		if (text2.IndexOf("鸟类卡和食物", StringComparison.Ordinal) >= 0)
		{
			text3 = "选牌界面";
		}
		else if (text2.IndexOf("奖励卡", StringComparison.Ordinal) >= 0 && text2.IndexOf("选出", StringComparison.Ordinal) >= 0)
		{
			text3 = "奖励卡界面";
		}
		else if (text2.IndexOf("轮次", StringComparison.Ordinal) >= 0)
		{
			text3 = "对局中";
		}
		else if (text2.IndexOf("张鸟类卡", StringComparison.Ordinal) >= 0)
		{
			text3 = "自定义对局设置";
		}
		stringBuilder.Insert(0, "");
		stringBuilder.Replace("[场景] " + SceneZh(SceneNow()), "[场景] " + text3);
		SceneNow();
		if (text3 == "选牌界面")
		{
			stringBuilder.Append(Environment.NewLine + UiChoices());
		}
		stringBuilder.Append(Environment.NewLine + UiButtonsZh());
		return stringBuilder.ToString();
	}

	private static string UiSeatBtn(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "seatbtn: 需要 1-5";
		}
		nint num = FindGoByName("CustomGamePlayer_Panel (" + result + ")");
		if (!Ok(num))
		{
			return "seatbtn: 没找到面板 " + result;
		}
		nint num2 = ClassAny("", "MCButton");
		if (num2 == IntPtr.Zero)
		{
			return "seatbtn: 没有 MCButton 类";
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint num4 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc);
		int num5 = (Ok(num4) ? I(num4, 12) : 0);
		StringBuilder stringBuilder = new StringBuilder("seatbtn " + result + " 按钮数=" + num5);
		for (int i = 0; i < num5; i++)
		{
			exc = num4;
			nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (!Ok(num6) || !InHier(num6))
			{
				continue;
			}
			string text = TextsOfGo(getGoOf(num6));
			string text2 = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num6)) ?? "?";
			stringBuilder.Append(Environment.NewLine + "  [" + i + "] " + text2 + " 文本「" + text + "」");
			if (text.Length == 0)
			{
				nint num7 = il2cpp_class_get_method_from_name(RP(num6), "OnPointerClick", 1);
				if (num7 != IntPtr.Zero)
				{
					il2cpp_runtime_invoke(num7, num6, new nint[1] { MakePointerEventData() }, out var exc2);
					exc = exc2;
					stringBuilder.Append(" → 已点击 exc=" + ((IntPtr)exc).ToString("X"));
					return stringBuilder.ToString();
				}
			}
		}
		return stringBuilder.Append(" 没找到无文字的按钮").ToString();
	}

	private static string UiSeats()
	{
		StringBuilder stringBuilder = new StringBuilder("seats");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return stringBuilder.Append(" 无 TMP").ToString();
		}
		int num = 0;
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint comp in array)
		{
			string text = SafeName(getName, getGoOf(comp)) ?? "";
			if (text.IndexOf("CustomGamePlayer_Panel", StringComparison.Ordinal) < 0)
			{
				continue;
			}
			num++;
			nint goOf = getGoOf(comp);
			List<string> list = new List<string>();
			try
			{
				nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(C_TmpUI));
				nint num3 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), goOf, new nint[2]
				{
					num2,
					BoxInt(1)
				}, out var exc);
				int num4 = (Ok(num3) ? I(num3, 12) : 0);
				for (int j = 0; j < num4 && j < 6; j++)
				{
					exc = num3;
					nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
					string text2 = (Ok(num5) ? Str(P(num5, off)) : null);
					if (!string.IsNullOrEmpty(text2) && !list.Contains(text2))
					{
						list.Add(text2);
					}
				}
			}
			catch
			{
			}
			stringBuilder.Append(Environment.NewLine + "  " + text + " : " + string.Join(" | ", list));
		}
		if (num == 0)
		{
			stringBuilder.Append(" 不在座位设置界面");
		}
		return stringBuilder.ToString();
	}

	private static string UiDlcInfo()
	{
		int mask = -1;
		try
		{
			nint buf = Marshal.AllocHGlobal(8);
			try
			{
				// 沿父类链找静态字段 ActiveDLCs
				var starts = new List<nint>();
				nint gs = ClassAny("", "GameStateDriver");
				if (gs != 0) starts.Add(gs);
				foreach (string cn in new string[] { "GameStateDriver", "GameState", "Rules.GameState" })
				{
					nint c = ClassAny("", cn);
					if (c != 0 && !starts.Contains(c)) starts.Add(c);
				}
				foreach (nint s in starts)
				{
					nint cur = s;
					for (int depth = 0; depth < 6 && cur != 0 && mask < 0; depth++)
					{
						nint iter = IntPtr.Zero;
						while (true)
						{
							nint fld = 0;
							try { fld = il2cpp_class_get_fields(cur, ref iter); } catch { break; }
							if (fld == IntPtr.Zero) break;
							if ((il2cpp_field_get_flags(fld) & 0x10) == 0) continue;
							string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
							if (fn.IndexOf("ActiveDLC", StringComparison.Ordinal) < 0) continue;
							try
							{
								il2cpp_field_static_get_value(fld, buf);
								mask = Marshal.ReadInt32(buf);
							}
							catch { }
							if (mask >= 0) break;
						}
						cur = il2cpp_class_get_parent(cur);
					}
					if (mask >= 0) break;
				}
			}
			finally { Marshal.FreeHGlobal(buf); }
		}
		catch { }
		if (mask < 0) return "dlc: 读不到 ActiveDLCs";
		var names = new List<string>();
		// 实测 DLCType 位掩码
		if ((mask & 1) != 0) names.Add("BASE(本体)");
		if ((mask & 2) != 0) names.Add("SS(快速开始)");
		if ((mask & 4) != 0) names.Add("SB");
		if ((mask & 8) != 0) names.Add("EE(欧洲)");
		if ((mask & 16) != 0) names.Add("OE(大洋洲)");
		if ((mask & 32) != 0) names.Add("WWP");
		if ((mask & 64) != 0) names.Add("SDP2");
		if ((mask & 128) != 0) names.Add("AE(亚洲)");
		if ((mask & 256) != 0) names.Add("FP_BB(英国)");
		if ((mask & 512) != 0) names.Add("FP_AAA(亚洲补充)");
		if ((mask & 1024) != 0) names.Add("FP_BoCE(欧洲鸟类)");
		if ((mask & 2048) != 0) names.Add("FP_BoUSA(美国鸟类)");
		if ((mask & 4096) != 0) names.Add("FP_BoC(加拿大鸟类)");
		if ((mask & 8192) != 0) names.Add("FP_BoNZ(新西兰鸟类)");
		if ((mask & 16384) != 0) names.Add("BP_SEASONPASS(季票)");
		var sb = new StringBuilder("dlc: ActiveDLCs=" + mask + " (0x" + mask.ToString("X") + ")");
		if (mask == 0)
		{
			sb.Append(" → 未进对局（进对局后再读才准）");
			return sb.ToString();
		}
		sb.Append(Environment.NewLine + "  启用: " + (names.Count == 0 ? "(无匹配)" : string.Join(" / ", names.ToArray())));
		// 需要额外收益表的 DLC
		bool oceania = (mask & 16) != 0;
		bool europe = (mask & 8) != 0;
		bool asia = (mask & 128) != 0;
		sb.Append(Environment.NewLine + "  额外收益表版本: " + (oceania || europe || asia ? "扩展" : "base"));
		if (oceania) sb.Append(Environment.NewLine + "  ⚠ 大洋洲: 投食器有花蜜/双面骰,槽位带弃蛋换食等能力");
		return sb.ToString();
	}

	private static string UiSeatRead()
	{
		StringBuilder stringBuilder = new StringBuilder("seatread");
		for (int i = 1; i <= 5; i++)
		{
			stringBuilder.Append(" " + i + "=" + SeatTypeOf(i));
		}
		return stringBuilder.ToString();
	}

	private static string UiSeatInfo()
	{
		nint num = ClassAny("", "CustomGamePlayer_Panel");
		if (num == IntPtr.Zero)
		{
			return "seatinfo: 没有面板类";
		}
		StringBuilder stringBuilder = new StringBuilder("seatinfo");
		nint[] array = FindAllOf(num);
		int num2 = 0;
		nint[] array2 = array;
		foreach (nint num3 in array2)
		{
			if (!InHier(num3))
			{
				continue;
			}
			num2++;
			string text = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num3)) ?? "?";
			stringBuilder.Append(Environment.NewLine + text);
			int num4 = 0;
			nint num5 = RP(num3);
			int num6 = 0;
			while (Ok(num5) && num6++ < 3 && num4 < 14)
			{
				nint iter = IntPtr.Zero;
				while (num4 < 14)
				{
					nint num7 = il2cpp_class_get_fields(num5, ref iter);
					if (num7 == IntPtr.Zero)
					{
						break;
					}
					if ((il2cpp_field_get_flags(num7) & 0x10) == 0)
					{
						string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num7))) ?? "";
						string text3 = CStr(il2cpp_field_get_name(num7)) ?? "?";
						int off = il2cpp_field_get_offset(num7);
						string text4;
						if (text2 == "System.Int32")
						{
							text4 = I(num3, off).ToString();
						}
						else if (text2 == "System.Boolean")
						{
							text4 = (I(num3, off) != 0).ToString();
						}
						else if (text2.StartsWith("System.String"))
						{
							text4 = Str(P(num3, off)) ?? "null";
						}
						else
						{
							text4 = ((text2.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0) ? ((IntPtr)P(num3, off)).ToString("X") : "-");
						}
						stringBuilder.Append(Environment.NewLine + "  " + text3 + " (" + text2 + ") = " + text4);
						num4++;
					}
				}
				num5 = il2cpp_class_get_parent(num5);
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiSeatIcons()
	{
		nint k = ClassAny("UnityEngine.UI", "Image");
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(k));
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		if (!FieldOff(k, "m_Sprite", out var off))
		{
			return "seaticons: m_Sprite 未找到";
		}
		StringBuilder stringBuilder = new StringBuilder("seaticons");
		for (int i = 1; i <= 5; i++)
		{
			string text = "CustomGamePlayer_Panel (" + i + ")";
			nint num2 = IntPtr.Zero;
			nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
			for (int j = 0; j < array.Length; j++)
			{
				nint goOf = getGoOf2(array[j]);
				if (!(SafeName(getName, goOf) != text))
				{
					nint[] array2 = FindAllOf(ClassAny("UnityEngine", "Transform"));
					for (int l = 0; l < array2.Length; l++)
					{
						_ = array2[l];
					}
					num2 = goOf;
					break;
				}
			}
			if (!Ok(num2))
			{
				stringBuilder.Append(Environment.NewLine + "座位" + i + " 未找到面板");
				continue;
			}
			nint num3 = il2cpp_runtime_invoke(m, num2, new nint[2]
			{
				num,
				BoxInt(1)
			}, out var exc);
			if (!Ok(num3))
			{
				stringBuilder.Append(Environment.NewLine + "座位" + i + " 枚举失败");
				continue;
			}
			int num4 = I(num3, 12);
			stringBuilder.Append(Environment.NewLine + "座位" + i + " images=" + num4);
			int num5 = 0;
			for (int n = 0; n < num4; n++)
			{
				if (num5 >= 6)
				{
					break;
				}
				exc = num3;
				nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + n * 4);
				if (Ok(num6))
				{
					nint goOf2 = getGoOf2(InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), num6));
					string text2 = SafeName(getName, goOf2);
					nint num7 = P(num6, off);
					string[] array3 = new string[5]
					{
						Environment.NewLine,
						"   ",
						text2,
						" sprite=",
						null
					};
					string text3;
					if (num7 != IntPtr.Zero)
					{
						exc = num7;
						text3 = ((IntPtr)exc).ToString("X");
					}
					else
					{
						text3 = "null";
					}
					array3[4] = text3;
					stringBuilder.Append(string.Concat(array3));
					num5++;
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiSeatTypes()
	{
		StringBuilder stringBuilder = new StringBuilder("seattypes");
		foreach (nint item in ChooseTypeComps())
		{
			if (!FieldOff(RP(item), "playerTypes", out var off))
			{
				continue;
			}
			nint num = P(item, off);
			if (!Ok(num))
			{
				continue;
			}
			int num2 = I(num, 12);
			stringBuilder.Append(Environment.NewLine + "owner=" + ChooserOwner(item) + " types=" + num2);
			for (int i = 0; i < num2; i++)
			{
				nint num3 = num;
				nint num4 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 16 + i * 4);
				if (Ok(num4) && FieldOff(RP(num4), "playerType", out var off2))
				{
					stringBuilder.Append(" [" + i + "]=" + I(num4, off2));
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiSeatState()
	{
		StringBuilder stringBuilder = new StringBuilder("seatstate");
		int num = 0;
		foreach (nint item in ChooseTypeComps())
		{
			num++;
			stringBuilder.Append(Environment.NewLine + "#" + num + " owner=" + ChooserOwner(item) + " alpha=" + ChooserAlpha(item).ToString("F2") + " last=" + ChooserLast(item));
			if (num >= 8)
			{
				break;
			}
		}
		if (num == 0)
		{
			stringBuilder.Append(" 没有 CustomGameChoosePlayerType");
		}
		return stringBuilder.ToString();
	}

	private static void UiSeat(string arg)
	{
		int num = arg.IndexOf('=');
		if (num <= 0)
		{
			UiAppend("seat: 参数要 n=mode");
			return;
		}
		string text = arg.Substring(0, num).Trim();
		string text2 = arg.Substring(num + 1).Trim().ToLowerInvariant();
		string text3 = "@CustomGamePlayer_Panel (" + text + ")";
		List<string> list = new List<string>();
		list.Add("clickgo:PlayerTypeButton" + text3);
		list.Add("waitchooser:3");
		switch (text2)
		{
		case "human":
			list.Add("clickgo:HumanPlayerButton" + text3);
			break;
		case "none":
			list.Add("clickgo:NonePlayerButton" + text3);
			break;
		case "easy":
		case "ai:easy":
			list.Add("clickgo:AIPlayerButton" + text3);
			list.Add("waitchooser:3");
			list.Add("clickgo:AIEasyButton" + text3);
			break;
		case "ai:normal":
		case "normal":
			list.Add("clickgo:AIPlayerButton" + text3);
			list.Add("waitchooser:3");
			list.Add("clickgo:AINormalButton" + text3);
			break;
		case "hard":
		case "ai:hard":
			list.Add("clickgo:AIPlayerButton" + text3);
			list.Add("waitchooser:3");
			list.Add("clickgo:AIHardButton" + text3);
			break;
		default:
			UiAppend("seat: 未知模式 " + text2);
			return;
		}
		list.Add("sleep:500");
		list.Add("seatstate");
		for (int num2 = list.Count - 1; num2 >= 0; num2--)
		{
			UiCmds.Insert(0, list[num2]);
		}
		UiAppend("seat " + text + "=" + text2 + " 已排队 " + list.Count + " 步");
	}

	private static string UiSeatSet2Cmd(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 2)
		{
			return "seat_set2: 用法 <types>|<colors>";
		}
		string[] array2 = array[0].Split(',');
		string[] array3 = array[1].Split(',');
		if (array2.Length != 5 || array3.Length != 5)
		{
			return "E30 类型和颜色都必须是 5 个";
		}
		// 颜色必须唯一（1000=无 表示空座，不参与）
		var seenColors = new Dictionary<int, int>();
		for (int ci = 0; ci < 5; ci++)
		{
			int cv;
			if (!int.TryParse(array3[ci].Trim(), out cv)) continue;
			if (cv == 1000) continue;
			if (seenColors.ContainsKey(cv))
				return "E32 颜色重复: 座位" + (seenColors[cv] + 1) + " 与 座位" + (ci + 1) + " 都是 c" + cv + "（身份标识依赖颜色唯一）";
			seenColors[cv] = ci;
		}
		StringBuilder stringBuilder = new StringBuilder("seat_set2");
		nint num = ClassAny("", "CustomGamePlayer_Panel");
		ClassAny("", "CustomGameMenuSettingsVariant");
		nint num2 = ClassAny("", "CustomPlayerSettings");
		if (num == 0)
		{
			return stringBuilder.Append(" 缺面板类").ToString();
		}
		int num3 = PanelFieldOff(num, "CustomGamePlayerType");
		int num4 = PanelFieldOff(num, "ColorName");
		stringBuilder.Append(" typeOff=" + num3 + " colorOff=" + num4);
		if (num3 < 0 || num4 < 0)
		{
			return stringBuilder.Append(" 字段缺失").ToString();
		}
		nint num5 = FindActiveVariant(out var _);
		stringBuilder.Append(" 变体=" + (num5 != 0 ? "有" : "无") + "(p=" + ((IntPtr)num5).ToString("X") + ")");
		nint p = 0;
		if (num5 != 0)
		{
			p = P(P(num5, 20), 8);   // PlayersSettings @20
			stringBuilder.Append(" 存储=" + (Ok(p) ? "有" : "无"));
		}
		for (int i = 0; i < 5; i++)
		{
			if (!int.TryParse(array2[i].Trim(), out var result) || !int.TryParse(array3[i].Trim(), out var result2))
			{
				stringBuilder.Append(" 参数" + (i + 1) + "坏");
				continue;
			}
			int num6 = result switch
			{
				0 => 0, 
				1 => 1, 
				2 => 3, 
				3 => 4, 
				4 => 5, 
				_ => -1, 
			};
			if (num6 < 0)
			{
				stringBuilder.Append(" 类型越界" + (i + 1));
				continue;
			}
			nint num7 = PanelComp(i + 1);
			if (num7 == 0)
			{
				stringBuilder.Append(" 无面板" + (i + 1));
				continue;
			}
			Marshal.WriteInt32(((IntPtr)num7).ToInt32() + num3, num6);
			Marshal.WriteInt32(((IntPtr)num7).ToInt32() + num4, result2);
			if (Ok(p))
			{
				nint num8 = Marshal.ReadInt32(((IntPtr)p).ToInt32() + 16 + i * 4);
				if (Ok(num8) && RP(num8) == num2)
				{
					Marshal.WriteInt32(((IntPtr)num8).ToInt32() + 8, num6);
					Marshal.WriteInt32(((IntPtr)num8).ToInt32() + 12, result2);
				}
			}
			stringBuilder.Append(" " + (i + 1) + "=t" + I(num7, num3) + "/c" + I(num7, num4));
		}
		stringBuilder.Append(" | " + UiScreenCall("LoadSetting"));
		stringBuilder.Append(" | " + UiScreenCall("ValidatePlayers"));
		return stringBuilder.ToString();
	}

	// 诊断：所有扩展包 Toggle 的状态
	private static string UiDlcDump()
	{
		nint popup = FindExpansionPopup();
		if (!Ok(popup)) return "dlcdump: 弹窗未开（先 dlcopen 或手动点扩展包）";
		var sb = new StringBuilder("dlcdump");
		foreach (string[] kv in DlcToggles)
		{
			int off;
			if (!FieldOff(RP(popup), kv[1], out off)) { sb.Append(Environment.NewLine + "  " + kv[0] + " 无字段"); continue; }
			nint tog = P(popup, off);
			if (!Ok(tog)) { sb.Append(Environment.NewLine + "  " + kv[0] + " 无Toggle"); continue; }
			bool on = ToggleGet(tog);
			bool act = ToggleInteractable(tog);
			sb.Append(Environment.NewLine + "  " + kv[0] + " on=" + (on ? "1" : "0") + " 可点=" + (act ? "1" : "0"));
		}
		return sb.ToString();
	}

	private static string UiDlcGet()
	{
		nint v = FindVariant();
		if (!Ok(v)) return "dlcget: 没找到设置变体";
		var sb = new StringBuilder("dlcget 当前启用:");
		foreach (string[] kv in DlcFields)
		{
			int off;
			if (!FieldOff(RP(v), kv[1], out off)) continue;
			byte cur = (byte)(I(v, off) & 0xFF);
			if (cur == 2) sb.Append(" " + kv[0]);
			else if (cur == 0) sb.Append(" (" + kv[0] + "=未购)");
		}
		return sb.ToString();
	}

	private static string UiSeatRaw()
	{
		var sb = new StringBuilder("seatraw");
		nint cls = ClassAny("", "CustomGamePlayer_Panel");
		if (cls == 0) return sb.Append(" 无类").ToString();
		int n = 0;
		foreach (nint o in FindAllOf(cls))
		{
			if (!Ok(o) || !InHier(o)) continue;
			n++;
			if (n > 2) break;
			sb.Append(Environment.NewLine + "  #" + n);
			sb.Append(" typeSprite=" + SpriteOfField(o, "PlayerTypeImage") + " colorSprite=" + SpriteOfField(o, "ColorImage"));
			nint gt = il2cpp_class_get_method_from_name(RP(o), "get_CustomGamePlayerType", 0);
			if (gt != 0)
			{
				try
				{
					nint rv = il2cpp_runtime_invoke(gt, o, null, out nint e);
					sb.Append(" gt rv=" + rv.ToString("X") + " exc=" + e.ToString("X"));
					if (Ok(rv))
					{
						sb.Append(" [+0]=" + (rv.ToInt32() & 0xFF) + " [+12]=" + (I(rv, 12) & 0xFF) + " [+16]=" + (I(rv, 16) & 0xFF));
					}
				}
				catch (Exception ex) { sb.Append(" gt 异常 " + ex.Message); }
			}
			nint gc = il2cpp_class_get_method_from_name(RP(o), "get_ColorName", 0);
			if (gc != 0)
			{
				try
				{
					nint rv = il2cpp_runtime_invoke(gc, o, null, out nint e);
					sb.Append(" gc rv=" + rv.ToString("X"));
					if (Ok(rv)) sb.Append(" [+12]=" + (I(rv, 12) & 0xFFFF) + " [+16]=" + (I(rv, 16) & 0xFFFF));
				}
				catch (Exception ex) { sb.Append(" gc 异常 " + ex.Message); }
			}
		}
		return sb.ToString();
	}

	// 给模型看的当前对局设置（进入设置页后调用）
	private static string UiCfgFmt()
	{
		var sb = new StringBuilder();
		int mode = -1, order = -1, goal = -1;
		var dlc = new int[9];
		try { mode = ReadStaticMode(); } catch { }
		try
		{
			nint v = FindActiveVariant(out int vn);
			if (v != 0)
			{
				order = I(v, 36) & 0xFF;
				goal = I(v, 32);
				for (int i = 0; i < 9; i++) dlc[i] = ((I(v, DlcOffs[i]) & 0xFF) == 2) ? 1 : 0;
			}
		}
		catch { }
		sb.Append("[当前比赛设置] : " + (mode == 5 ? "对决模式" : "标准模式") + " | "
			+ (goal == 1 ? "独立计分" : "竞争计分") + " | " + (order == 1 ? "乱序" : "顺序"));
		var panels = new nint[5];
		try { CountVisiblePanels(panels); } catch { }
		string[] seatName = { "空", "真人", "简单AI", "普通AI", "困难AI" };
		sb.Append("\n[玩家座位] : ");
		for (int i = 0; i < 5; i++)
		{
			if (i > 0) sb.Append(" | ");
			sb.Append((i + 1) + "号位:" + seatName[SeatTypeOf(panels[i])]);
		}
		string[] dlcName = { "基础", "ss雨燕包", "ee欧洲玩法", "oe大洋洲玩法", "ae亚洲玩法", "uk英国卡包", "as亚洲卡包", "ec欧洲卡包", "us美国卡包" };
		var on = new List<string>();
		for (int i = 0; i < 9; i++) if (dlc[i] == 1) on.Add(dlcName[i]);
		sb.Append("\n[dlc] : " + (on.Count == 0 ? "无" : string.Join(",", on)));
		return sb.ToString();
	}

	// 紧凑读取当前设置（给 setup 做“值相同就跳过”用）：mode + 5 个座位的 type/color
	private static string UiCfgNow()
	{
		var sb = new StringBuilder("cfgnow");
		try { sb.Append(" mode=" + ReadStaticMode()); } catch { sb.Append(" mode=?"); }
		var panels = new nint[5];
		try { CountVisiblePanels(panels); } catch { }
		for (int i = 0; i < 5; i++)
		{
			int t = -1;
			string sp = "";
			try { if (Ok(panels[i])) sp = SpriteOfField(panels[i], "PlayerTypeImage"); } catch { }
			if (sp.Contains("aiHard")) t = 4;
			else if (sp.Contains("aiNormal")) t = 3;
			else if (sp.Contains("aiEasy") || sp.Contains("temp_icon_ai")) t = 2;   // 简单AI 的图名是 "temp_icon_ai 1"
			else if (sp.Contains("human") || sp.Contains("player")) t = 1;
			else if (sp.Contains("none") || sp.Length == 0) t = 0;
			sb.Append(" s" + (i + 1) + "=" + t + "(" + sp + ")");
		}
		// 顺序（Variant +36）、目标版块（+32）、DLC（DlcOffs 逐字节，2=开 1=关）
		try
		{
			nint v = FindActiveVariant(out int vn0);
			if (v != 0)
			{
				sb.Append(" order=" + (I(v, 36) & 0xFF));
				sb.Append(" goal=" + I(v, 32));
				sb.Append(" dlc=");
				for (int i = 0; i < DlcKeys.Length; i++) sb.Append(((I(v, DlcOffs[i]) & 0xFF) == 2 ? "1" : "0") + (i + 1 < DlcKeys.Length ? "," : ""));
			}
		}
		catch { }
		return sb.ToString();
	}

	// 列出所有 CustomGameMenuSettingsVariant 候选（含座位数/目标/顺序），用于按当前界面挑选
	private static string UiVariants()
	{
		var sb = new StringBuilder("variants");
		nint cv = ClassAny("", "CustomGameMenuSettingsVariant");
		nint cp = ClassAny("", "CustomPlayerSettings");
		if (cv == 0 || cp == 0) return sb.Append(" 类缺失").ToString();
		int vcl = ((IntPtr)cv).ToInt32();
		byte[] buf = new byte[262144];
		long addr = 0L;
		int found = 0;
		while (addr < 2147483647L && found < 12)
		{
			MBI info = default;
			if (VirtualQuery((nint)addr, ref info, Marshal.SizeOf(typeof(MBI))) == 0) break;
			long basea = ((IntPtr)info.BaseAddress).ToInt64();
			long size = info.RegionSize;
			if (size <= 0) break;
			uint prot = info.Protect & 0xFF;
			bool ok = prot == 2 || prot == 4 || prot == 8 || prot == 32 || prot == 64 || prot == 128;
			if ((info.State == 4096) && ok && size >= 4096 && size <= 629145600)
			{
				for (long off = 0; off < size && found < 12; off += buf.Length)
				{
					int want = (int)Math.Min(buf.Length, size - off);
					if (!ReadProcessMemory(Self, (nint)(basea + off), buf, want, out nint rd)) break;
					int got = ((IntPtr)rd).ToInt32();
					if (got <= 0) break;
					for (int j = 0; j + 4 <= got && found < 12; j += 4)
					{
						int w = buf[j] | (buf[j + 1] << 8) | (buf[j + 2] << 16) | (buf[j + 3] << 24);
						if (w != vcl) continue;
						nint cand = (nint)(basea + off + j);
						if (RP(cand) != cv) continue;
						nint list = P(cand, 20);
						if (!Ok(list)) continue;
						int n = I(list, 12);
						if (n < 1 || n > 5) continue;
						nint items = P(list, 8);
						if (!Ok(items)) continue;
						var line = new StringBuilder();
						bool bad = false;
						for (int k = 0; k < n; k++)
						{
							nint st = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + k * 4));
							if (!Ok(st) || RP(st) != cp) { bad = true; break; }
							line.Append(" " + I(st, 8) + "/c" + I(st, 12));
						}
						if (bad) continue;
						found++;
						sb.Append("\n  #" + found + " @" + cand.ToString("X") + " n=" + n
							+ " 座位[" + line.ToString().Trim() + "]"
							+ " goal=" + I(cand, 32)
							+ " order=" + Marshal.ReadByte(cand.ToInt32() + 36)
							+ " ravens=" + Marshal.ReadByte(cand.ToInt32() + 28)
							+ " dlc=" + Marshal.ReadByte(cand.ToInt32() + 8) + Marshal.ReadByte(cand.ToInt32() + 9)
								+ Marshal.ReadByte(cand.ToInt32() + 10) + Marshal.ReadByte(cand.ToInt32() + 11)
								+ Marshal.ReadByte(cand.ToInt32() + 12));
					}
				}
			}
			addr = basea + size;
		}
		sb.Append("\n  共 " + found + " 个候选");
		return sb.ToString();
	}
}
