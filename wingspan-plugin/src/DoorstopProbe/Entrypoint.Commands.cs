// dev 命令实现层（只供 command 工具/调试；prod 下 command 被 HiddenInProd 隐藏，模型看不到）
// md：docs/工具文档/19-工具-command.md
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
	private static string UiBonusProbe2()
	{
		StringBuilder stringBuilder = new StringBuilder("bonus_probe2");
		nint k = ClassAny("", "BonusCardDatabase");
		stringBuilder.Append("\ncls=" + ((IntPtr)k).ToString("X") + " name=" + (SafeClassName(k) ?? "?"));
		nint num = Marshal.AllocHGlobal(8);
		try
		{
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(k, ref iter);
				if (num2 == 0)
				{
					break;
				}
				string text = CStr(il2cpp_field_get_name(num2)) ?? "";
				if ((il2cpp_field_get_flags(num2) & 0x10) != 0)
				{
					il2cpp_field_static_get_value(num2, num);
					int num3 = Marshal.ReadInt32(num);
					string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num2))) ?? "";
					stringBuilder.Append("\n  " + text + " [" + text2 + "] = " + num3 + " (0x" + num3.ToString("X") + ")");
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
		return stringBuilder.ToString();
	}

	private static string UiCardFields(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "card_fields: 需要 id";
		}
		nint num = BirdDataById(result);
		if (!Ok(num))
		{
			return "card_fields: 找不到 BirdData";
		}
		StringBuilder stringBuilder = new StringBuilder("[卡牌全部字段] id=" + result + " " + BirdZh(result) + " DLC=" + DlcOfId(result));
		string[] array = new string[32]
		{
			"BirdName", "LatinName", "NestType", "BeakDirection", "BirdPowerHeader", "PowerType", "HabitatForest", "HabitatGrass", "HabitatWetlands", "FoodNone",
			"FoodWild", "FoodInvertebrate", "FoodSeed", "FoodFruit", "FoodFish", "FoodRodent", "FoodNectar", "EggLimit", "VictoryPoints", "WingspanCM",
			"IsTucking", "IsPredator", "IsFlocking", "GivesBonusCard", "IsCachingFood", "IsFlightless", "NorthAmerica", "SouthAmerica", "Europe", "Africa",
			"Asia", "Australia"
		};
		foreach (string text in array)
		{
			string text2 = Prop(num, text);
			if (text2 != null)
			{
				stringBuilder.Append("\n  " + text + " = " + text2);
			}
		}
		nint num2 = FieldObj(num, "<CachingFoodTypes>k__BackingField");
		if (Ok(num2))
		{
			int[] array2 = Ints(num2);
			if (array2.Length != 0)
			{
				stringBuilder.Append("\n  CachingFoodTypes = [" + string.Join(",", array2) + "]");
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiCardDump(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 2)
		{
			return "card_dump: 用法 <id>|<Prop>";
		}
		if (!int.TryParse(array[0].Trim(), out var result))
		{
			return "card_dump: id 错";
		}
		nint num = BirdDataById(result);
		if (!Ok(num))
		{
			return "card_dump: 找不到 BirdData";
		}
		string text = array[1].Trim();
		nint num2 = il2cpp_class_get_method_from_name(RP(num), "get_" + text, 0);
		if (num2 == 0)
		{
			return "card_dump: 没有属性 " + text;
		}
		nint num3 = Invoke1(num2, num, 0);
		if (!Ok(num3))
		{
			return "card_dump: 返回空";
		}
		StringBuilder stringBuilder = new StringBuilder("card_dump id=" + result + " " + text + " cls=" + (SafeClassName(RP(num3)) ?? "?"));
		stringBuilder.Append(" bytes:");
		for (int i = 8; i <= 32; i++)
		{
			stringBuilder.Append(" +" + i + "=" + Marshal.ReadByte(((IntPtr)num3).ToInt32() + i).ToString("X2"));
		}
		stringBuilder.Append(" | ints:");
		for (int j = 8; j <= 28; j += 4)
		{
			stringBuilder.Append(" +" + j + "=" + I(num3, j));
		}
		try
		{
			nint iter = 0;
			while (true)
			{
				nint num4 = il2cpp_class_get_methods(RP(num3), ref iter);
				if (num4 == 0)
				{
					break;
				}
				if ((CStr(il2cpp_method_get_name(num4)) ?? "").IndexOf("op_Implicit", StringComparison.Ordinal) >= 0 && il2cpp_method_get_param_count(num4) == 1)
				{
					nint num5 = il2cpp_runtime_invoke(num4, 0, new nint[1] { num3 }, out var _);
					stringBuilder.Append(" opImplicit: rv=" + ((IntPtr)num5).ToString("X"));
					if (Ok(num5))
					{
						stringBuilder.Append(" byte0=" + Marshal.ReadByte(num5).ToString("X2") + " int0=" + I(num5, 0) + " float0=" + F(num5, 0).ToString("0.###"));
						stringBuilder.Append(" | +8: byte=" + Marshal.ReadByte(((IntPtr)num5).ToInt32() + 8).ToString("X2") + " int=" + I(num5, 8) + " float=" + F(num5, 8).ToString("0.###"));
					}
					break;
				}
			}
		}
		catch (Exception ex)
		{
			stringBuilder.Append(" opImplicit异常" + ex.GetType().Name);
		}
		string[] array2 = new string[2] { "GetDecrypted", "InternalDecrypt" };
		foreach (string text2 in array2)
		{
			nint num6 = il2cpp_class_get_method_from_name(RP(num3), text2, 0);
			if (num6 != 0)
			{
				try
				{
					nint v = Invoke1(num6, num3, 0);
					stringBuilder.Append(" " + text2 + "=" + (PropValue(v, 1) ?? "null"));
				}
				catch
				{
					stringBuilder.Append(" " + text2 + "=异常");
				}
			}
		}
		stringBuilder.Append(" | methods:");
		nint iter2 = 0;
		int num7 = 0;
		while (num7 < 12)
		{
			nint num8 = il2cpp_class_get_methods(RP(num3), ref iter2);
			if (num8 == 0)
			{
				break;
			}
			string text3 = CStr(il2cpp_method_get_name(num8)) ?? "";
			if (text3.Length != 0)
			{
				stringBuilder.Append(" " + text3 + "/" + il2cpp_method_get_param_count(num8));
				num7++;
			}
		}
		stringBuilder.Append(" | floats:");
		for (int l = 8; l <= 20; l += 4)
		{
			stringBuilder.Append(" +" + l + "=" + F(num3, l).ToString("0.###"));
		}
		return stringBuilder.ToString();
	}

	// 只读：列出卡面的 sprite 名（用来确认鸟喙朝向/能力色/食物图标的真实资源名）
	private static string UiSprites(string filter)
	{
		var sb = new StringBuilder("[sprites" + (filter.Length > 0 ? ":" + filter : "") + "]");
		nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (string cn in new string[] { "BirdCardView", "BonusCardView" })
		{
			nint cls = ClassAny("", cn);
			if (cls == 0) continue;
			foreach (nint v in FindAllOf(cls))
			{
				if (!Ok(v) || !InHier(v)) continue;
				string nm = SafeName(gnm, getGoOf(v)) ?? "";
				if (filter.Length > 0 && nm.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
				var sp = SpritesOfGo(getGoOf(v));
				sb.AppendLine(cn + "|" + nm + "|" + string.Join(",", sp.ToArray()));
				if (++n >= 30) return sb.ToString() + Environment.NewLine + "(到 30 张上限)";
			}
		}
		if (n == 0) sb.AppendLine("(没找到匹配卡面)");
		return sb.ToString();
	}

	private static string UiDec2(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "dec2: 需要 id";
		}
		nint num = BirdDataById(result);
		if (!Ok(num))
		{
			return "dec2: 找不到 BirdData";
		}
		StringBuilder stringBuilder = new StringBuilder("dec2 id=" + result + " " + BirdZh(result));
		string[] array = new string[8] { "FoodNone", "FoodWild", "FoodInvertebrate", "FoodSeed", "FoodFruit", "FoodFish", "FoodRodent", "EggLimit" };
		foreach (string text in array)
		{
			nint num2 = il2cpp_class_get_method_from_name(RP(num), "get_" + text, 0);
			if (num2 == 0)
			{
				continue;
			}
			nint num3 = Invoke1(num2, num, 0);
			if (Ok(num3))
			{
				stringBuilder.Append("\n  " + text + ":");
				for (int j = 8; j <= 32; j += 4)
				{
					stringBuilder.Append(" +" + j + "=" + I(num3, j) + "/" + F(num3, j).ToString("0.##"));
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiDec3(string arg)
	{
		StringBuilder stringBuilder = new StringBuilder("dec3");
		string[] array = arg.Split(',');
		for (int i = 0; i < array.Length; i++)
		{
			if (!int.TryParse(array[i].Trim(), out var result))
			{
				continue;
			}
			nint num = BirdDataById(result);
			if (!Ok(num))
			{
				stringBuilder.Append("\nid=" + result + " 无数据");
				continue;
			}
			stringBuilder.Append("\nid=" + result + " " + BirdZh(result) + ":");
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			StringBuilder stringBuilder2 = new StringBuilder();
			string[] array2 = new string[3] { "Forest", "Grass", "Wetlands" };
			foreach (string text in array2)
			{
				nint num5 = il2cpp_class_get_method_from_name(RP(num), "get_Habitat" + text, 0);
				if (num5 == 0)
				{
					continue;
				}
				nint num6 = Invoke1(num5, num, 0);
				if (Ok(num6))
				{
					int num7 = I(num6, 8) ^ I(num6, 12);
					byte b = Marshal.ReadByte(((IntPtr)num6).ToInt32() + 16);
					byte b2 = Marshal.ReadByte(((IntPtr)num6).ToInt32() + 17);
					byte b3 = Marshal.ReadByte(((IntPtr)num6).ToInt32() + 18);
					if (num7 == 213)
					{
						num2++;
					}
					if (b2 != 0)
					{
						num3++;
					}
					if (b3 != 0)
					{
						num4++;
					}
					stringBuilder2.Append(" " + text[0] + "(x" + num7 + ",b16=" + b + ",b17=" + b2 + ",b18=" + b3 + ")");
				}
			}
			stringBuilder.Append(stringBuilder2.ToString());
			stringBuilder.Append(" | sums: 213计=" + num2 + " b17=" + num3 + " b18=" + num4);
		}
		return stringBuilder.ToString();
	}

	private static string UiDecProbe()
	{
		StringBuilder stringBuilder = new StringBuilder("dec_probe");
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			return stringBuilder.Append(" 没有决策实例").ToString();
		}
		stringBuilder.Append("\nclass=" + (SafeClassName(RP(decision)) ?? "?"));
		stringBuilder.Append("\n" + DecSummary(decision));
		nint iter = 0;
		int num = 0;
		while (num < 40)
		{
			nint num2 = il2cpp_class_get_methods(RP(decision), ref iter);
			if (num2 == 0)
			{
				break;
			}
			string text = CStr(il2cpp_method_get_name(num2)) ?? "";
			if (!text.StartsWith("get_") && !text.StartsWith("set_"))
			{
				stringBuilder.Append("\n  " + text + "/" + il2cpp_method_get_param_count(num2));
				num++;
			}
		}
		nint iter2 = 0;
		for (int i = 0; i < 20; i++)
		{
			nint num3 = il2cpp_class_get_fields(RP(decision), ref iter2);
			if (num3 == 0)
			{
				break;
			}
			stringBuilder.Append("\n  F " + CStr(il2cpp_field_get_name(num3)) + " [" + CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) + "]");
		}
		return stringBuilder.ToString();
	}

	private static string UiDecTest(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "dec_test: 需要 id";
		}
		nint num = BirdDataById(result);
		if (!Ok(num))
		{
			return "dec_test: 找不到 BirdData";
		}
		StringBuilder stringBuilder = new StringBuilder("dec_test id=" + result + " " + BirdZh(result));
		string[] array = new string[6] { "HabitatForest", "HabitatGrass", "HabitatWetlands", "FoodSeed", "FoodWild", "EggLimit" };
		foreach (string text in array)
		{
			nint num2 = il2cpp_class_get_method_from_name(RP(num), "get_" + text, 0);
			if (num2 == 0)
			{
				stringBuilder.Append("\n  " + text + ": 无 getter");
				continue;
			}
			nint num3 = Invoke1(num2, num, 0);
			if (!Ok(num3))
			{
				stringBuilder.Append("\n  " + text + ": 空");
				continue;
			}
			bool flag = DecryptObscured(num3, out var intVal, out var floatVal, out var _);
			stringBuilder.Append("\n  " + text + ": key=" + I(num3, 8) + " hidden=" + I(num3, 12) + " | Decrypt=" + (flag ? ("int=" + intVal + " float=" + floatVal.ToString("0.###")) : "失败") + " | xor=" + (I(num3, 8) ^ I(num3, 12)));
		}
		return stringBuilder.ToString();
	}

	// ================= 信息导出命令族（游戏更新后重跑即可刷新数据） =================
	// info:birds / info:bonuses / info:loc / info:version / info:all
	// tr:<term> —— 测试翻译链路（info:loc / 能力正文都靠它）
	private static string UiI2Find()
	{
		var sb = new StringBuilder("i2find");
		nint lsa = ClassAny("", "LanguageSourceAsset");
		sb.Append("\n  LanguageSourceAsset=" + (lsa != 0 ? "有" : "无"));
		if (lsa != 0) sb.Append(" 实例=" + FindAllOfAll(lsa).Length);
		nint ls = ClassAny("", "LanguageSource");
		sb.Append("\n  LanguageSource 实例=" + (ls != 0 ? FindAllOfAll(ls).Length : 0));
		nint sd = GetLangSourceData();
		sb.Append("\n  sourceData=" + (Ok(sd) ? "ok" : "null"));
		if (Ok(sd))
		{
			nint m = il2cpp_class_get_method_from_name(RP(sd), "GetTermsList", 1);
			sb.Append("  GetTermsList=" + (m != 0 ? "有" : "无"));
		}
		return sb.ToString();
	}

	private static string UiTranslateTerm(string arg)
	{
		string term = (arg ?? "").Trim();
		if (term.Length == 0) return "tr: 需要词条,如 tr:BirdCards/Powers/107";
		var sb = new StringBuilder("tr[" + term + "]");
		nint lsd = GetLangSourceData();
		sb.Append(" lsd=").Append(Ok(lsd) ? "ok" : "null");
		string a = TranslateViaSourceData(term);
		sb.Append(" sourceData=").Append(a == null ? "空" : a);
		string b = TranslateViaLocalize(term);
		sb.Append("\n  localize=").Append(b == null ? "空" : b);
		string d = Translate(term);
		sb.Append("\n  Translate=").Append(d == null ? "空" : d);
		return sb.ToString();
	}

	private static string UiInfo(string arg)
	{
		string what = (arg ?? "").Trim().ToLowerInvariant();
		var sb = new StringBuilder("info:" + what);
		bool any = false;
		if (what == "birds" || what == "all") { sb.Append("\n  " + InfoBirds()); any = true; }
		if (what == "bonuses" || what == "all") { sb.Append("\n  " + InfoBonuses()); any = true; }
		if (what == "loc" || what == "all") { sb.Append("\n  " + InfoLoc()); any = true; }
		if (what == "version" || what == "all") { sb.Append("\n  " + InfoVersion()); any = true; }
		if (!any) sb.Append(" 用法: info:birds | info:bonuses | info:loc | info:version | info:all");
		return sb.ToString();
	}

	private static string UiCardStd(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "cardstd: 需要 id";
		if (!Ok(BirdDataById(id))) return "cardstd: 卡库没有 id=" + id;
		return StdBirdLine1(id, 0).Substring(2) + Environment.NewLine + StdBirdLine2(id);
	}

	private static string UiBonusStd(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "bonusstd: 需要 id";
		return StdBonusLine1(id, 0).Substring(2) + Environment.NewLine + StdBonusLine2(id);
	}

	// 开发探针：按名字关键字打印场景对象（含未激活）+ 父名 + 组件类型，用于找按钮
	private static string UiTreeDump(string kw)
	{
		string key = (kw ?? "").Trim();
		string parentKey = null;
		int at = key.IndexOf('@');
		if (at >= 0) { parentKey = key.Substring(at + 1).Trim(); key = key.Substring(0, at).Trim(); }
		if (key.Length == 0 && string.IsNullOrEmpty(parentKey)) return "treedump: 需要关键字,如 treedump:Bonus 或 treedump:@DraftCardsChooser";
		var sb = new StringBuilder("treedump[" + key + "]");
		int hit = 0;
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint compCls = ClassAny("UnityEngine", "Component");
		nint mGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint mPar = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
		nint mName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint t in FindAllOfAll(trCls))
		{
			if (!Ok(t)) continue;
			try
			{
				nint go = InvokeInstance0(mGo, t);
				string nm = SafeName(mName, go) ?? "?";
				if (key.Length > 0 && nm.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0) continue;
				nint par = InvokeInstance0(mPar, t);
				string pn = Ok(par) ? (SafeName(mName, InvokeInstance0(mGo, par)) ?? "?") : "(root)";
				if (!string.IsNullOrEmpty(parentKey) && pn.IndexOf(parentKey, StringComparison.OrdinalIgnoreCase) < 0) continue;
				bool act = false;
				try { act = GoActive(t); } catch { }
				hit++;
				sb.Append("\n  " + nm + " | active=" + (act ? "1" : "0") + " | parent=" + pn);
				if (hit >= 60) { sb.Append("\n  …(截断)"); break; }
			}
			catch { }
		}
		if (hit == 0) sb.Append("\n  没有匹配对象");
		return sb.ToString();
	}

	// 托盘预览信息（独立输出，之后可用来选托盘卡）
	// 只读探针：列出所有 BirdCardView 的 GO 名 + 父链 + 被判成托盘与否
	private static string UiCardDump()
	{
		var sb = new StringBuilder("carddump");
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return sb.Append(" 无 BirdCardView 类").ToString();
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint getPar = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		int n = 0, tray = 0;
		foreach (nint v in FindAllOf(cls))
		{
			if (!Ok(v) || !InHier(v)) continue;
			nint tr = InvokeInstance0(getTr, v);
			string nm = SafeName(getName, getGoOf(v)) ?? "?";
			bool isTray = InScopeLike(tr, "CardTray");
			n++; if (isTray) tray++;
			var path = new List<string>();
			nint t2 = tr;
			for (int d = 0; d < 5 && Ok(t2); d++)
			{
				nint go = InvokeInstance0(getGo, t2);
				path.Add(SafeName(getName, go) ?? "?");
				t2 = InvokeInstance0(getPar, t2);
			}
			sb.Append("\n  " + nm + " | tray=" + (isTray ? "1" : "0") + " | " + string.Join(" < ", path));
		}
		sb.Append("\n  合计 " + n + " 个,其中托盘 " + tray + " 个");
		return sb.ToString();
	}

	private static string UiTrayInfo()
	{
		var ids = TrayBirdIds();
		var sb = new StringBuilder("[托盘预览] " + ids.Count + " 张（不可选）");
		for (int i = 0; i < ids.Count; i++)
		{
			sb.Append("\n  T#" + (i + 1) + " " + StdBirdLine1(ids[i], i + 1).TrimStart().Replace("#" + (i + 1) + " ", ""));
			sb.Append("\n" + StdBirdLine2(ids[i]));
		}
		return sb.ToString();
	}

	private static string UiBirdExport()
	{
		Dictionary<string, List<CardRec>> dictionary = new Dictionary<string, List<CardRec>>();
		int num = 0;
		nint num2 = ClassAny("", "BirdDatabase");
		if (num2 != 0)
		{
			string[] array = new string[8] { "BaseGameBirdsCount", "SwiftStartBirdsCount", "EuropeanExpansionBirdsCount", "OceaniaExpansionBirdsCount", "AsianExpansionBirdsCount", "BritishBirdsFanPackBirdsCount", "AdditionalAsianAviansFanPackBirdsCount", "BirdsOfContinentalEuropeCount" };
			foreach (string fieldName in array)
			{
				num += StaticInt(num2, fieldName);
			}
		}
		if (num <= 0)
		{
			num = 521;
		}
		for (int j = 1; j <= num; j++)
		{
			CardRec card = GetCard(j);
			if (!string.IsNullOrEmpty(card.Name) && !(card.Name == "?") && (!string.IsNullOrEmpty(card.Habitats) || card.Eggs != 0 || card.Points != 0 || card.Wingspan != 0))
			{
				if (!dictionary.ContainsKey(card.Dlc))
				{
					dictionary[card.Dlc] = new List<CardRec>();
				}
				dictionary[card.Dlc].Add(card);
			}
		}
		StringBuilder stringBuilder = new StringBuilder("bird_export");
		foreach (KeyValuePair<string, List<CardRec>> item in dictionary)
		{
			StringBuilder stringBuilder2 = new StringBuilder("id\t名称\tDLC\t栖息地\t巢\t蛋容\t分数\t翼展\t食物\t活跃\t掠食\t群飞\t奖励\t储食\t不能飞\t洲");
			foreach (CardRec item2 in item.Value)
			{
				nint bd = BirdDataById(item2.Id);
				string text = "";
				if (Ok(bd))
				{
					string text2 = "";
					string[] array2 = new string[6] { "NorthAmerica", "SouthAmerica", "Europe", "Africa", "Asia", "Australia" };
					string[] array3 = new string[6] { "北美", "南美", "欧洲", "非洲", "亚洲", "澳洲" };
					for (int k = 0; k < array2.Length; k++)
					{
						if (B(array2[k]) == "1")
						{
							text2 += array3[k];
						}
					}
					text = "\t" + B("IsTucking") + "\t" + B("IsPredator") + "\t" + B("IsFlocking") + "\t" + B("GivesBonusCard") + "\t" + B("IsCachingFood") + "\t" + B("IsFlightless") + "\t" + text2;
				}
				stringBuilder2.Append("\n" + item2.Id + "\t" + item2.Name + "\t" + item2.Dlc + "\t" + item2.Habitats + "\t" + item2.Nest + "\t" + item2.Eggs + "\t" + item2.Points + "\t" + item2.Wingspan + "\t" + item2.Food + text);
				string B(string p)
				{
					if (!(Prop(bd, p) == "True"))
					{
						return "0";
					}
					return "1";
				}
			}
			string text3 = "birds_" + item.Key + ".tsv";
			try
			{
				File.WriteAllText(Path.Combine(OutDir, text3), stringBuilder2.ToString(), Encoding.UTF8);
			}
			catch
			{
			}
			stringBuilder.Append("\n  " + text3 + " n=" + item.Value.Count);
		}
		return stringBuilder.ToString();
	}

	private static string UiBonusProbe()
	{
		StringBuilder stringBuilder = new StringBuilder("bonus_probe");
		nint num = ClassAny("", "BonusCardDatabase");
		if (num == 0)
		{
			return stringBuilder.Append(" 无类").ToString();
		}
		string[] array = new string[2] { "get_Count", "get_AutomaCardsCount" };
		foreach (string text in array)
		{
			nint num2 = il2cpp_class_get_method_from_name(num, text, 0);
			if (num2 == 0)
			{
				stringBuilder.Append(" " + text + "=无");
				continue;
			}
			nint num3 = il2cpp_runtime_invoke(num2, 0, null, out var exc);
			StringBuilder stringBuilder2 = stringBuilder;
			string text2 = text;
			string text3;
			if (exc != 0)
			{
				text3 = "异常";
			}
			else
			{
				text3 = (Ok(num3) ? I(num3, 8).ToString() : "空");
			}
			stringBuilder2.Append(" " + text2 + "=" + text3);
		}
		nint num4 = il2cpp_class_get_method_from_name(num, "Get", 1);
		stringBuilder.Append(" Get=" + ((num4 != 0) ? "有" : "无"));
		for (int j = 0; j <= 3; j++)
		{
			nint num5 = il2cpp_runtime_invoke(num4, 0, new nint[1] { BoxInt(j) }, out var exc2);
			stringBuilder.Append("\n  Get(" + j + ") exc=" + (exc2 != 0) + " cls=" + (Ok(num5) ? (SafeClassName(RP(num5)) ?? "?") : "null"));
		}
		return stringBuilder.ToString();
	}

	private static string UiBonusExport()
	{
		nint num = ClassAny("", "BonusCardDatabase");
		if (num == 0)
		{
			return "bonus_export: 没找到类";
		}
		nint num2 = il2cpp_class_get_method_from_name(num, ".cctor", 0);
		if (num2 != 0)
		{
			try
			{
				il2cpp_runtime_invoke(num2, 0, null, out var _);
			}
			catch
			{
			}
		}
		nint num3 = il2cpp_class_get_method_from_name(num, "get_Count", 0);
		if (num3 != 0)
		{
			try
			{
				il2cpp_runtime_invoke(num3, 0, null, out var _);
			}
			catch
			{
			}
		}
		nint num4 = StaticObj(num, "_bonuses");
		if (!Ok(num4))
		{
			return "bonus_export: _bonuses 为空 (cnt=" + ((num3 != 0) ? "有" : "无") + ")";
		}
		int num5 = I(num4, 12);
		int num6 = StaticInt(num, "BaseGameBonusCardsCount");
		int num7 = StaticInt(num, "EuropeanExpansionBonusCardsCount");
		int num8 = StaticInt(num, "OceaniaExpansionBonusCardsCount");
		int num9 = StaticInt(num, "AsianExpansionBonusCardsCount");
		StringBuilder stringBuilder = new StringBuilder("id\t名称\tDLC\t类型\tP1\tP2\tP3\tC1\tC2\tC3\tC4\t设计占比");
		for (int i = 0; i < num5; i++)
		{
			nint num10 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 16 + i * 4);
			if (Ok(num10))
			{
				int num11 = i + 1;
				string text;
				if (num11 <= num6)
				{
					text = "基础";
				}
				else if (num11 <= num6 + num7)
				{
					text = "欧洲";
				}
				else if (num11 <= num6 + num7 + num8)
				{
					text = "大洋洲";
				}
				else
				{
					text = ((num11 <= num6 + num7 + num8 + num9) ? "亚洲" : "其他");
				}
				string nmRaw = Prop(num10, "Name") ?? "?";
				int ev0;
				string nmZh = int.TryParse(nmRaw, out ev0) ? (BonusZh(ev0) ?? nmRaw) : nmRaw;
				stringBuilder.Append("\n" + num11 + "\t" + nmZh + "\t" + text + "\t" + Prop(num10, "BonusCardType") + "\t" + Prop(num10, "Points1") + "\t" + Prop(num10, "Points2") + "\t" + Prop(num10, "Points3") + "\t" + Prop(num10, "BirdCounts1") + "\t" + Prop(num10, "BirdCounts2") + "\t" + Prop(num10, "BirdCounts3") + "\t" + Prop(num10, "BirdCounts4") + "\t" + Prop(num10, "DesignBirdsPercentage"));
			}
		}
		try
		{
			File.WriteAllText(Path.Combine(OutDir, "bonus.tsv"), stringBuilder.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
		return "bonus_export n=" + num5 + " (基础" + num6 + " 欧洲" + num7 + " 大洋洲" + num8 + " 亚洲" + num9 + ")";
	}

	private static string UiPick(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 3)
		{
			return "E20 参数格式应为 鸟卡|奖励卡|食物（内部顺序）";
		}
		List<int> list = new List<int>();
		string[] array2 = array[0].Split(',');
		for (int i = 0; i < array2.Length; i++)
		{
			if (int.TryParse(array2[i].Trim(), out var result))
			{
				list.Add(result);
			}
		}
		List<int> list2 = new List<int>();
		array2 = array[2].Split(',');
		for (int i = 0; i < array2.Length; i++)
		{
			if (int.TryParse(array2[i].Trim(), out var result2))
			{
				list2.Add(result2);
			}
		}
		int result3 = 0;
		if (!string.IsNullOrWhiteSpace(array[1].Trim()) && !int.TryParse(array[1].Trim(), out result3))
		{
			return "E21 奖励卡 ID 不是数字（可不填,表示先只交鸟卡+食物）";
		}
		if (list.Count + list2.Count != 5)
		{
			return "E23 鸟卡(" + list.Count + ") + 食物(" + list2.Count + ") 必须等于 5（不要求必须有鸟卡或食物）";
		}
		foreach (int item in list2)
		{
			if (item < 1 || item > 6)
			{
				return "E24 食物类型越界（1-6）";
			}
		}
		_expectCards = list.Count;
		_expectBonus = 1;
		_expectFoods = list2.Count;
		List<string> list3 = new List<string> { "wait:400", "draft_info", "wait:400" };
		foreach (int item2 in list)
		{
			list3.Add("draftcard:" + item2);   // 直接点卡面（选牌界面不是 Decision,selcard 找不到卡）
		}
		foreach (int item3 in list2)
		{
			list3.Add("food:" + item3);
		}
		list3.Add("go:NEXT");
		list3.Add("wait:1200");
		if (result3 > 0)
		{
			list3.Add("bonus:" + result3);
			list3.Add("wait:1200");
			list3.Add("go:NEXT");
		}
		list3.Add("wait:5000");     // 等其他人完成选牌
		list3.Add("pickcheck");
		EnqueueFlow(list3);
		return "OK 已提交选牌 鸟=" + list.Count + " 食物=" + list2.Count + " 奖励=" + (result3 > 0 ? "1" : "未选") + " （排队 " + list3.Count + " 步）";
	}

	private static string UiPickCheck()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "E25 校验时读不到 GameState";
		}
		List<nint> list = Objs(FP(num, "Players"));
		if (list.Count == 0)
		{
			return "E25 校验时没有玩家";
		}
		nint obj = list[0];
		int[] array = Ints(FP(obj, "BirdCards"));
		int[] array2 = Ints(FP(obj, "BonusCards"));
		bool pickOk = array.Length == _expectCards && array2.Length == _expectBonus;
		StringBuilder stringBuilder = new StringBuilder((pickOk ? "OK" : "FAIL") + " 选牌校验 手牌=" + array.Length + "/" + _expectCards + " 奖励=" + array2.Length + "/" + _expectBonus);
		if (array.Length != _expectCards)
		{
			stringBuilder.Append(" E26 手牌数量不符");
		}
		if (array2.Length != _expectBonus)
		{
			stringBuilder.Append(" E27 奖励卡数量不符");
		}
		stringBuilder.Append(" 手[" + string.Join(",", array) + "] 奖[" + string.Join(",", array2) + "]");
		return stringBuilder.ToString();
	}

	private static string UiGsCheck()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "E10 开局后读不到 GameState（可能未进入对局）";
		}
		int count = Objs(FP(num, "Players")).Count;
			return "OK 开局成功,玩家数=" + count;
	}

	private static string UiFindVariant()
	{
		StringBuilder stringBuilder = new StringBuilder("findvariant");
		nint num = ClassAny("", "CustomGameMenuSettingsVariant");
		nint num2 = ClassAny("", "CustomPlayerSettings");
		if (num == 0 || num2 == 0)
		{
			return stringBuilder.Append(" 类缺失").ToString();
		}
		int num3 = ((IntPtr)num).ToInt32();
		byte[] array = new byte[524288];
		long num4 = 0L;
		int num5 = 0;
		try
		{
			while (num4 < 2147418112 && num5 < 10)
			{
				MBI info = default;
				if (VirtualQuery((nint)num4, ref info, Marshal.SizeOf(typeof(MBI))) == 0)
				{
					break;
				}
				long num6 = ((IntPtr)info.BaseAddress).ToInt64();
				long num7 = info.RegionSize;
				if (num7 <= 0)
				{
					break;
				}
				uint num8 = info.Protect & 0xFF;
				bool flag = num8 == 2 || num8 == 4 || num8 == 8 || num8 == 32 || num8 == 64 || num8 == 128;
				if (((info.State == 4096) & flag) && info.Type == 131072 && num7 >= 4096 && num7 <= 629145600)
				{
					for (long num9 = 0L; num9 < num7; num9 += array.Length)
					{
						int num10 = (int)Math.Min(array.Length, num7 - num9);
						nint read = 0;
						if (!ReadProcessMemory(Self, (nint)(num6 + num9), array, num10, out read))
						{
							break;
						}
						int num11 = ((IntPtr)read).ToInt32();
						for (int i = 0; i + 4 <= num11; i += 4)
						{
							if (array[i] != num3 % 256 || array[i + 1] != (num3 >> 8) % 256 || array[i + 2] != (num3 >> 16) % 256 || array[i + 3] != (num3 >> 24) % 256)
							{
								continue;
							}
							nint num12 = (nint)(num6 + num9 + i);
							if (RP(num12) != num)
							{
								continue;
							}
							nint num13 = P(num12, 16);
							if (!Ok(num13))
							{
								continue;
							}
							int num14 = I(num13, 12);
							if (num14 < 1 || num14 > 5)
							{
								continue;
							}
							nint p = P(num13, 8);
							if (!Ok(p))
							{
								continue;
							}
							StringBuilder stringBuilder2 = new StringBuilder("  " + ((IntPtr)num12).ToString("X") + " n=" + num14 + ":");
							bool flag2 = true;
							for (int j = 0; j < num14; j++)
							{
								nint num15 = Marshal.ReadInt32(((IntPtr)p).ToInt32() + 16 + j * 4);
								if (!Ok(num15) || RP(num15) != num2)
								{
									flag2 = false;
									break;
								}
								stringBuilder2.Append(" " + I(num15, 8) + "/" + I(num15, 12));
							}
							if (flag2)
							{
								stringBuilder.Append(Environment.NewLine + stringBuilder2.ToString());
								num5++;
								if (num5 >= 10)
								{
									break;
								}
							}
						}
						if (num5 >= 10)
						{
							break;
						}
					}
				}
				num4 = num6 + num7;
			}
		}
		catch (Exception ex)
		{
			stringBuilder.Append(" 异常" + ex.GetType().Name);
		}
		if (num5 == 0)
		{
			stringBuilder.Append(" 没找到");
		}
		return stringBuilder.ToString();
	}

	private static string UiFindCps()
	{
		StringBuilder stringBuilder = new StringBuilder("findcps");
		nint num = ClassAny("", "CustomPlayerSettings");
		if (num == 0)
		{
			return stringBuilder.Append(" 没找到类").ToString();
		}
		int num2 = ((IntPtr)num).ToInt32();
		byte[] array = new byte[524288];
		long num3 = 0L;
		int num4 = 0;
		try
		{
			while (num3 < 2147418112 && num4 < 20)
			{
				MBI info = default;
				if (VirtualQuery((nint)num3, ref info, Marshal.SizeOf(typeof(MBI))) == 0)
				{
					break;
				}
				long num5 = ((IntPtr)info.BaseAddress).ToInt64();
				long num6 = info.RegionSize;
				if (num6 <= 0)
				{
					break;
				}
				uint num7 = info.Protect & 0xFF;
				bool flag = num7 == 2 || num7 == 4 || num7 == 8 || num7 == 32 || num7 == 64 || num7 == 128;
				if (((info.State == 4096) & flag) && info.Type == 131072 && num6 >= 4096 && num6 <= 629145600)
				{
					for (long num8 = 0L; num8 < num6; num8 += array.Length)
					{
						int num9 = (int)Math.Min(array.Length, num6 - num8);
						nint read = 0;
						if (!ReadProcessMemory(Self, (nint)(num5 + num8), array, num9, out read))
						{
							break;
						}
						int num10 = ((IntPtr)read).ToInt32();
						for (int i = 0; i + 4 <= num10; i += 4)
						{
							if (array[i] != num2 % 256 || array[i + 1] != (num2 >> 8) % 256 || array[i + 2] != (num2 >> 16) % 256 || array[i + 3] != (num2 >> 24) % 256)
							{
								continue;
							}
							nint num11 = (nint)(num5 + num8 + i);
							if (RP(num11) == 0)
							{
								continue;
							}
							int num12 = I(num11, 8);
							int num13 = I(num11, 12);
							if (num12 >= 0 && num12 <= 12 && num13 >= 0 && num13 <= 1000 && (num12 != 0 || num13 != 0))
							{
								stringBuilder.Append(Environment.NewLine + "  " + ((IntPtr)num11).ToString("X") + " PlayerType=" + num12 + " Color=" + num13);
								num4++;
								if (num4 >= 20)
								{
									break;
								}
							}
						}
						if (num4 >= 20)
						{
							break;
						}
					}
				}
				num3 = num5 + num6;
			}
		}
		catch (Exception ex)
		{
			stringBuilder.Append(" 异常" + ex.GetType().Name);
		}
		if (num4 == 0)
		{
			stringBuilder.Append(" 没找到实例");
		}
		return stringBuilder.ToString();
	}

	private static string UiPanelMeths(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var _))
		{
			return "panelmeths: 需要 1-5";
		}
		nint num = ClassAny("", "CustomGamePlayer_Panel");
		if (num == 0)
		{
			return "panelmeths: 没找到类";
		}
		StringBuilder stringBuilder = new StringBuilder("panelmeths");
		nint iter = 0;
		int num2 = 0;
		while (num2 < 60)
		{
			nint num3 = il2cpp_class_get_methods(num, ref iter);
			if (num3 == 0)
			{
				break;
			}
			string text = CStr(il2cpp_method_get_name(num3)) ?? "";
			if (text.Length != 0)
			{
				stringBuilder.Append(" " + text);
				num2++;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiBcvFields()
	{
		nint num = ClassAny("", "BirdCardView");
		if (num == 0)
		{
			return "bcv_fields: 没有类";
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "bcv_fields: 没有实例";
		}
		StringBuilder stringBuilder = new StringBuilder("bcv_fields count=" + array.Length);
		AppendAllFieldsWide(stringBuilder, array[0], 30);
		return stringBuilder.ToString();
	}

	private static string UiSlotSprites()
	{
		StringBuilder stringBuilder = new StringBuilder("slot_sprites");
		for (int i = 1; i <= 5; i++)
		{
			nint num = FindGoByName("Slot" + i);
			if (!Ok(num))
			{
				num = FindGoByName("Slot" + i + "Rotate");
			}
			if (!Ok(num))
			{
				stringBuilder.Append("\n  Slot" + i + ": 没找到");
				continue;
			}
			List<string> values = SpritesOfGo(num);
			stringBuilder.Append("\n  Slot" + i + ": " + string.Join(",", values));
		}
		return stringBuilder.ToString();
	}

	private static string UiScene()
	{
		return "scene=" + SceneNow();
	}

	// 只读：逐个屏幕实例输出 IsVisible + CanvasGroup.alpha（判断当前真正显示的是哪个页面）
	private static string UiScreenProbe()
	{
		var sb = new StringBuilder("screenprobe");
		string[] names = {
			"CardTrayAndDiscardPiles_Screen", "DuetMap_Screen", "GameFinished_Screen", "HabitatsOverview_Screen",
			"PauseMenu_Screen", "PlayerPreview_Screen", "AtlasGamepadScreen", "CreditsGamepadScreen",
			"CustomGameMenu_Screen", "FriendsList_Screen", "CustomGameAutomaDifficulty_Screen", "ArchiveMenu_Screen",
			"OnlineMenu_Screen", "PlayerOnlineProfile_Screen", "OptionsMenu_Screen", "LocalMenu_Screen",
			"TutorialGamepadScreen", "Shop_Screen", "NewsCenter_Screen", "NewsEditor_Screen",
			"GoalAndNectarMat_Screen", "AutomaRulebook_Screen", "AutomaMove_Screen", "StartMenuGamepadScreen"
		};
		try
		{
			foreach (string nm in names)
			{
				nint cls = ClassAny("", nm);
				if (cls == 0) continue;
				int cnt = 0;
				foreach (nint o in FindAllOf(cls))
				{
					if (!Ok(o)) continue;
					cnt++;
					if (cnt > 3) continue;
					int off;
					int vis = -1;
					if (FieldOffDeep(o, "<IsVisible>k__BackingField", out off)) vis = I(o, off) != 0 ? 1 : 0;
					float alpha = -1f;
					if (FieldOffDeep(o, "CanvasGroup", out off))
					{
						nint cg = P(o, off);
						if (Ok(cg)) { int ao; if (FieldOffDeep(cg, "m_Alpha", out ao)) alpha = F(cg, ao); }
					}
					sb.Append("\n  " + nm + " #" + cnt + " IsVisible=" + vis + " alpha=" + (alpha < 0f ? "?" : alpha.ToString("F2")));
				}
			}
		}
		catch (Exception e) { sb.Append(" 异常 " + e.GetType().Name); }
		return sb.ToString();
	}

	// 只读：列出当前“活跃”的 TMP 文本（GoActive+InHier），用于判断当前在哪个页面
	private static string UiTextsDump()
	{
		var sb = new StringBuilder("uitexts");
		try
		{
			nint cls = ClassAny("TMPro", "TextMeshProUGUI");
			if (cls == 0) return sb.Append(" 无 TMP").ToString();
			int off;
			if (!FieldOff(cls, "m_text", out off)) return sb.Append(" 无 m_text").ToString();
			var seen = new HashSet<string>();
			int n = 0;
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c)) continue;
				if (!GoActive(c)) continue;
				if (!InHier(c)) continue;
				string t = Str(P(c, off)) ?? "";
				t = t.Replace("\n", " ").Replace("\r", " ").Trim();
				if (t.Length == 0 || t.Length > 120) continue;
				if (!seen.Add(t)) continue;
				sb.Append("\n  " + t);
				if (++n >= 80) break;
			}
			sb.Append("\n  共 " + n + " 条");
		}
		catch (Exception e) { sb.Append(" 异常 " + e.GetType().Name); }
		return sb.ToString();
	}

	// 只读：候选页眉文本 + 现有判据状态（判断在哪个页面）
	private static string UiPageProbe()
	{
		var sb = new StringBuilder("pageprobe");
		string[] needles = { "开始", "商店", "线上", "图鉴", "你的对局", "自定义游戏", "自动鸟模式", "教程", "游戏模式", "目标版块", "顺序", "扩展包", "自定义对局设置" };
		foreach (string nd in needles)
		{
			bool f = false;
			try { f = FindPromptText(nd) != null; } catch { }
			sb.Append(" [" + nd + "=" + (f ? "1" : "0") + "]");
		}
		sb.Append("\n  scene=" + SceneNow());
		sb.Append(" mainmenuCond=" + (CondMet("mainmenu") ? "1" : "0"));
		sb.Append(" custommenu=" + (CondMet("custommenu") ? "1" : "0"));
		sb.Append(" seatscreen=" + (CondMet("seatscreen") ? "1" : "0"));
		return sb.ToString();
	}

	private static string UiPress(string text)
	{
		string[] array = new string[3] { "MCButton", "Button", "MeshButton" };
		foreach (string text2 in array)
		{
			nint num = ClassAny("", text2);
			if (num == IntPtr.Zero)
			{
				continue;
			}
			nint[] array2 = FindAllOf(num);
			foreach (nint num2 in array2)
			{
				if (!GoActive(num2))
				{
					continue;
				}
				string text3 = TextsOfGo(getGoOf(num2));
				if (text3.Length != 0 && text3.IndexOf(text, StringComparison.Ordinal) >= 0)
				{
					nint num3 = il2cpp_class_get_method_from_name(RP(num2), "OnPointerClick", 1);
					if (num3 != IntPtr.Zero)
					{
						il2cpp_runtime_invoke(num3, num2, new nint[1] { MakePointerEventData() }, out var exc);
						string[] array3 = new string[8] { "press:", text, " -> ", text2, "「", text3, "」exc=", null };
						nint num4 = exc;
						array3[7] = ((IntPtr)num4).ToString("X");
						return string.Concat(array3);
					}
				}
			}
		}
		return "press:" + text + " 未找到";
	}

	private static string UiCtFields(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "ctfields: 需要 1-5";
		}
		nint num = FindPanel(result);
		if (!Ok(num))
		{
			return "ctfields: 没找到面板";
		}
		nint num2 = ClassAny("", "CustomGameChoosePlayerType");
		if (num2 == IntPtr.Zero)
		{
			return "ctfields: 没找到类";
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint num4 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc);
		int num5 = (Ok(num4) ? I(num4, 12) : 0);
		StringBuilder stringBuilder = new StringBuilder("ctfields " + result + " 实例数=" + num5);
		for (int i = 0; i < num5; i++)
		{
			exc = num4;
			nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (Ok(num6))
			{
				string text = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num6)) ?? "?";
				stringBuilder.Append(Environment.NewLine + "== " + text + " active=" + InHier(num6));
				AppendAllFieldsWide(stringBuilder, num6, 18);
				if (i >= 1)
				{
					break;
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPanelFields(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "panelfields: 需要 1-5";
		}
		nint num = FindPanel(result);
		if (!Ok(num))
		{
			return "panelfields: 没找到面板";
		}
		nint num2 = ClassAny("", "CustomGamePlayer_Panel");
		if (num2 == IntPtr.Zero)
		{
			return "panelfields: 没找到类";
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint num4 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc);
		if (!Ok(num4) || I(num4, 12) == 0)
		{
			return "panelfields: 没有组件";
		}
		exc = num4;
		nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16);
		StringBuilder stringBuilder = new StringBuilder("panelfields " + result);
		nint num6 = RP(num5);
		int num7 = 0;
		int num8 = 0;
		while (Ok(num6) && num7++ < 3 && num8 < 40)
		{
			nint iter = IntPtr.Zero;
			while (num8 < 40)
			{
				nint num9 = il2cpp_class_get_fields(num6, ref iter);
				if (num9 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num9) & 0x10) == 0)
				{
					string text = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num9))) ?? "";
					string text2 = CStr(il2cpp_field_get_name(num9)) ?? "?";
					int off = il2cpp_field_get_offset(num9);
					string text3;
					if (text == "System.Int32")
					{
						text3 = I(num5, off).ToString();
					}
					else if (text == "System.Boolean")
					{
						text3 = (I(num5, off) != 0).ToString();
					}
					else if (text.StartsWith("System.String"))
					{
						text3 = Str(P(num5, off)) ?? "null";
					}
					else
					{
						text3 = (text.StartsWith("System.Single") ? F(num5, off).ToString("F2") : ((IntPtr)P(num5, off)).ToString("X"));
					}
					if (text.IndexOf("Int32") >= 0 || text.IndexOf("Boolean") >= 0 || text.IndexOf("String") >= 0 || text.IndexOf("Game") >= 0 || text.IndexOf("Type") >= 0)
					{
						stringBuilder.Append(Environment.NewLine + "  " + text2 + " (" + text + ") = " + text3 + " @" + off);
					}
					num8++;
				}
			}
			num6 = il2cpp_class_get_parent(num6);
		}
		return stringBuilder.ToString();
	}

	private static string UiPtFields(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "ptfields: 需要 1-5";
		}
		nint num = FindPanel(result);
		if (!Ok(num))
		{
			return "ptfields: 没找到面板";
		}
		nint num2 = ClassAny("", "ChoosePlayerTypeButton");
		if (num2 == IntPtr.Zero)
		{
			return "ptfields: 没找到类";
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint num4 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc);
		int num5 = (Ok(num4) ? I(num4, 12) : 0);
		StringBuilder stringBuilder = new StringBuilder("ptfields " + result + " n=" + num5);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		for (int i = 0; i < num5; i++)
		{
			exc = num4;
			nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (Ok(num6) && InHier(num6))
			{
				stringBuilder.Append(Environment.NewLine + "== " + (SafeName(getName, getGoOf(num6)) ?? "?"));
				AppendAllFieldsWide(stringBuilder, num6, 16);
				if (i >= 2)
				{
					break;
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiCtOff(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "ctoff: 需要 1-5";
		}
		nint num = FindPanel(result);
		if (!Ok(num))
		{
			return "ctoff: 没找到面板";
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("", "CustomGameChoosePlayerType")));
		nint num3 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num2,
			BoxInt(1)
		}, out var exc);
		int num4 = (Ok(num3) ? I(num3, 12) : 0);
		StringBuilder stringBuilder = new StringBuilder("ctoff " + result + " n=" + num4);
		for (int i = 0; i < num4; i++)
		{
			exc = num3;
			nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (!Ok(num5))
			{
				continue;
			}
			string text = SafeClassName(RP(num5)) ?? "?";
			stringBuilder.Append(Environment.NewLine + "== " + text);
			nint num6 = RP(num5);
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num6))
				{
					break;
				}
				nint iter = IntPtr.Zero;
				while (true)
				{
					nint num7 = il2cpp_class_get_fields(num6, ref iter);
					if (num7 == IntPtr.Zero)
					{
						break;
					}
					if ((il2cpp_field_get_flags(num7) & 0x10) == 0)
					{
						string text2 = CStr(il2cpp_field_get_name(num7)) ?? "";
						if (text.IndexOf("Local", StringComparison.Ordinal) < 0 || text2.IndexOf("lastSelected", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							int off = il2cpp_field_get_offset(num7);
							nint num8 = P(num5, off);
							string[] array = new string[7]
							{
								Environment.NewLine,
								"  ",
								text2,
								" off=",
								off.ToString(),
								" val=",
								null
							};
							exc = num8;
							array[6] = ((IntPtr)exc).ToString("X");
							stringBuilder.Append(string.Concat(array));
						}
					}
				}
				num6 = il2cpp_class_get_parent(num6);
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPanelComps(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "panelcomps: 需要 1-5";
		}
		nint num = FindPanel(result);
		if (!Ok(num))
		{
			return "panelcomps: 没找到面板";
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint num3 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num2,
			BoxInt(1)
		}, out var exc);
		int num4 = (Ok(num3) ? I(num3, 12) : 0);
		StringBuilder stringBuilder = new StringBuilder("panelcomps " + result + " 组件数=" + num4);
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < num4; i++)
		{
			exc = num3;
			nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (!Ok(num5) || !InHier(num5))
			{
				continue;
			}
			string text = SafeClassName(RP(num5)) ?? "?";
			if (hashSet.Add(text))
			{
				stringBuilder.Append(Environment.NewLine + "  " + text);
				if (hashSet.Count > 6)
				{
					break;
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiFlow(string arg)
	{
		if (arg == "open")
		{
			EnqueueFlow(new string[8] { "scene", "cx:开始", "cx:自定义游戏@LocalMenu_Screen", "next", "tap", "scene", "hand", "choices" });
			return "flow:open 排队 " + FlowQueue.Count + " 步";
		}
		if (arg == "cards")
		{
			EnqueueFlow(new string[2] { "hand", "choices" });
			return "flow:cards 排队 " + FlowQueue.Count + " 步";
		}
		if (arg.StartsWith("setup:"))
		{
			string[] array = arg.Substring(6).Split('|');
			if (array.Length < 3)
			{
				return "flow:setup 需要 cards|bonus|foods";
			}
			List<string> list = new List<string> { "clean" };
			string[] array2 = array[0].Split(',');
			for (int i = 0; i < array2.Length; i++)
			{
				string text = array2[i].Trim();
				if (text.Length > 0)
				{
					list.Add("card:" + text);
				}
			}
			array2 = array[2].Split(',');
			for (int j = 0; j < array2.Length; j++)
			{
				string text2 = array2[j].Trim();
				if (text2.Length > 0)
				{
					list.Add("food:" + text2);
				}
			}
			list.Add("go:NEXT");
			string text3 = array[1].Trim();
			if (text3.Length > 0)
			{
				list.Add("bonus:" + text3);
			}
			list.Add("go:NEXT");
			list.Add("tap");
			list.Add("gs");
			EnqueueFlow(list);
			return "flow:setup 排队 " + list.Count + " 步";
		}
		return "flow: 用法 open | cards | setup:cards|bonus|foods";
	}

	private static void UiPrepare()
	{
		if (_fieldsReady)
		{
			return;
		}
		try
		{
			_getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			_getPos = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_position", 0);
			_getScale = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_lossyScale", 0);
			_getCull = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "CanvasRenderer"), "get_cull", 0);
			if (FieldOff(C_TmpUI, "m_canvas", out var off))
			{
				_canvasOff = off;
			}
			if (FieldOff(C_TmpUI, "m_canvasRenderer", out var off2))
			{
				_rendererOff = off2;
			}
			_fieldsReady = true;
		}
		catch
		{
		}
	}

	private static void UiPrepare2(nint tmp)
	{
		try
		{
			if (_typeCanvas == IntPtr.Zero)
			{
				_typeCanvas = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "Canvas")));
			}
			if (_typeGroup == IntPtr.Zero)
			{
				_typeGroup = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "CanvasGroup")));
			}
			if (_getComp == IntPtr.Zero)
			{
				_getComp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "GetComponent", 1);
			}
			if (_getAlpha == IntPtr.Zero)
			{
				_getAlpha = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "CanvasGroup"), "get_alpha", 0);
			}
			if (_getParentTr == IntPtr.Zero)
			{
				_getParentTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			}
			if (_beEnabled2 == IntPtr.Zero)
			{
				_beEnabled2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Behaviour"), "get_enabled", 0);
			}
		}
		catch
		{
		}
	}

	private static void UiScreenSize()
	{
		try
		{
			nint k = ClassAny("UnityEngine", "Screen");
			nint m = il2cpp_class_get_method_from_name(k, "get_width", 0);
			nint m2 = il2cpp_class_get_method_from_name(k, "get_height", 0);
			nint num = il2cpp_runtime_invoke(m, IntPtr.Zero, null, out var exc);
			nint num2 = il2cpp_runtime_invoke(m2, IntPtr.Zero, null, out exc);
			long num3;
			if (num == IntPtr.Zero)
			{
				num3 = 0L;
			}
			else
			{
				nint num4 = num;
				if (((IntPtr)num4).ToInt64() >= 65536)
				{
					num4 = num;
					num3 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 8);
				}
				else
				{
					num4 = num;
					num3 = ((IntPtr)num4).ToInt64();
				}
			}
			int num5 = (int)num3;
			long num6;
			if (num2 == IntPtr.Zero)
			{
				num6 = 0L;
			}
			else
			{
				nint num4 = num2;
				if (((IntPtr)num4).ToInt64() >= 65536)
				{
					num4 = num2;
					num6 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 8);
				}
				else
				{
					num4 = num2;
					num6 = ((IntPtr)num4).ToInt64();
				}
			}
			int num7 = (int)num6;
			if (num5 > 100)
			{
				_scrW = num5;
			}
			if (num7 > 100)
			{
				_scrH = num7;
			}
		}
		catch
		{
		}
	}

	private static string UiDump()
	{
		List<UiItem> list = CollectButtons(200);
		List<UiItem> list2 = new List<UiItem>();
		foreach (UiItem item in list)
		{
			if (item.OnScreen)
			{
				list2.Add(item);
			}
		}
		string text = (UiLastFp = Fingerprint(list2));
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("=== 界面 " + text + " 屏内=" + list2.Count + "/" + list.Count + " " + _scrW + "x" + _scrH + " ===");
		foreach (UiItem item2 in list2)
		{
			stringBuilder.Append(Environment.NewLine + "  [" + (item2.Can ? "可点" : "灰") + "] (" + item2.X + "," + item2.Y + ") " + item2.Text);
		}
		return stringBuilder.ToString();
	}

	private static string UiEnumDump(string name)
	{
		nint num = ClassAny("", name);
		if (num == IntPtr.Zero)
		{
			return "enumdump: 没找到 " + name;
		}
		StringBuilder stringBuilder = new StringBuilder("enum " + name);
		nint iter = IntPtr.Zero;
		nint num2 = Marshal.AllocHGlobal(8);
		try
		{
			while (true)
			{
				nint num3 = il2cpp_class_get_fields(num, ref iter);
				if (num3 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num3) & 0x10) != 0)
				{
					string text = CStr(il2cpp_field_get_name(num3)) ?? "?";
					int num4 = 0;
					try
					{
						il2cpp_field_static_get_value(num3, num2);
						num4 = Marshal.ReadInt32(num2);
					}
					catch
					{
					}
					stringBuilder.Append(Environment.NewLine + "  " + text + " = " + num4);
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num2);
		}
		return stringBuilder.ToString();
	}

	private static string UiSetSeat(string arg)
	{
		int num = arg.IndexOf('=');
		if (num <= 0)
		{
			return "setseat: 用 n=mode";
		}
		string text = arg.Substring(0, num).Trim();
		string text2 = arg.Substring(num + 1).Trim();
		int num2 = FindTypeValue(text2);
		if (num2 < 0)
		{
			return "setseat: 未知模式 " + text2;
		}
		string text3 = "CustomGamePlayer_Panel (" + text + ")";
		nint cls = ClassAny("", "CustomGamePlayer_Panel");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint[] array = FindAllOf(cls);
		nint num7;
		foreach (nint num3 in array)
		{
			nint goOf = getGoOf(num3);
			if (SafeName(getName, goOf) != text3)
			{
				continue;
			}
			if (!FieldOff(RP(num3), "localPlayersTypes", out var off))
			{
				break;
			}
			nint num4 = P(num3, off);
			if (!Ok(num4) || !FieldOff(RP(num4), "playerTypes", out var off2))
			{
				break;
			}
			nint num5 = P(num4, off2);
			if (!Ok(num5))
			{
				break;
			}
			int num6 = I(num5, 12);
			for (int j = 0; j < num6; j++)
			{
				num7 = num5;
				nint num8 = Marshal.ReadInt32(((IntPtr)num7).ToInt32() + 16 + j * 4);
				if (Ok(num8) && FieldOff(RP(num8), "playerType", out var off3) && I(num8, off3) == num2)
				{
					if (!FieldOff(RP(num8), "onPlayerChosen", out var off4))
					{
						break;
					}
					nint num9 = P(num8, off4);
					if (!Ok(num9))
					{
						break;
					}
					nint num10 = il2cpp_class_get_method_from_name(RP(num9), "Invoke", 1);
					if (num10 == IntPtr.Zero)
					{
						break;
					}
					il2cpp_runtime_invoke(num10, num9, new nint[1] { BoxInt(num2) }, out var exc);
					string[] array2 = new string[8]
					{
						"setseat ",
						text3,
						"=",
						text2,
						"(",
						num2.ToString(),
						") via local exc=",
						null
					};
					num7 = exc;
					array2[7] = ((IntPtr)num7).ToString("X");
					return string.Concat(array2);
				}
			}
			break;
		}
		_ = IntPtr.Zero;
		int num11 = -1;
		nint num12 = IntPtr.Zero;
		foreach (nint item in ChooseTypeComps())
		{
			if (ChooserOwner(item) != text3 || !FieldOff(RP(item), "playerTypes", out var off5))
			{
				continue;
			}
			nint num13 = P(item, off5);
			if (!Ok(num13))
			{
				continue;
			}
			int num14 = I(num13, 12);
			bool flag = false;
			nint num15 = IntPtr.Zero;
			for (int k = 0; k < num14; k++)
			{
				num7 = num13;
				nint num16 = Marshal.ReadInt32(((IntPtr)num7).ToInt32() + 16 + k * 4);
				if (Ok(num16) && FieldOff(RP(num16), "playerType", out var off6))
				{
					int num17 = I(num16, off6);
					if (num17 == 4)
					{
						flag = true;
					}
					if (num17 == num2 && !Ok(num15))
					{
						num15 = num16;
					}
				}
			}
			int num18 = (flag ? 10 : 0) + (Ok(num15) ? 1 : 0);
			if (Ok(num15) && num18 > num11)
			{
				num11 = num18;
				num12 = num15;
			}
		}
		if (!Ok(num12))
		{
			return "setseat: " + text3 + " 没有 type=" + num2 + " 的按钮";
		}
		if (!FieldOff(RP(num12), "onPlayerChosen", out var off7))
		{
			return "setseat: 没有 onPlayerChosen 字段";
		}
		nint num19 = P(num12, off7);
		if (!Ok(num19))
		{
			return "setseat: onPlayerChosen 为空";
		}
		nint num20 = il2cpp_class_get_method_from_name(RP(num19), "Invoke", 1);
		if (num20 == IntPtr.Zero)
		{
			return "setseat: 委托 Invoke 未找到";
		}
		il2cpp_runtime_invoke(num20, num19, new nint[1] { BoxInt(num2) }, out var exc2);
		string[] array3 = new string[10]
		{
			"setseat ",
			text3,
			"=",
			text2,
			"(",
			num2.ToString(),
			") score=",
			num11.ToString(),
			" exc=",
			null
		};
		num7 = exc2;
		array3[9] = ((IntPtr)num7).ToString("X");
		return string.Concat(array3);
	}

	private static string UiChildren(string name)
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		StringBuilder stringBuilder = new StringBuilder("children[" + name + "]");
		int num = 0;
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint tr in array)
		{
			if (!(SafeName(getName, getGoOf2(tr)) != name))
			{
				int num2 = ChildCount(tr);
				stringBuilder.Append(Environment.NewLine + " 实例 childCount=" + num2);
				for (int j = 0; j < num2 && j < 12; j++)
				{
					nint comp = ChildAt(tr, j);
					stringBuilder.Append(Environment.NewLine + "   - " + (SafeName(getName, getGoOf(comp)) ?? "?"));
				}
				num++;
				if (num >= 2)
				{
					break;
				}
			}
		}
		if (num == 0)
		{
			stringBuilder.Append(" 没找到");
		}
		return stringBuilder.ToString();
	}

	private static string UiGStatic(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return "gstatic: 没找到 " + clsName;
		}
		StringBuilder stringBuilder = new StringBuilder("gstatic[" + clsName + "]");
		nint iter = IntPtr.Zero;
		nint num2 = Marshal.AllocHGlobal(8);
		try
		{
			while (true)
			{
				nint num3 = il2cpp_class_get_fields(num, ref iter);
				if (num3 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num3) & 0x10) != 0)
				{
					string text = CStr(il2cpp_field_get_name(num3)) ?? "?";
					string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) ?? "";
					nint num4 = IntPtr.Zero;
					try
					{
						il2cpp_field_static_get_value(num3, num2);
						num4 = Marshal.ReadInt32(num2);
					}
					catch
					{
					}
					string[] array = new string[8]
					{
						Environment.NewLine,
						"  ",
						text,
						" (",
						text2,
						") = ",
						null,
						null
					};
					nint num5 = num4;
					array[6] = ((IntPtr)num5).ToString("X");
					array[7] = (Ok(num4) ? (" class=" + (SafeClassName(RP(num4)) ?? "?")) : "");
					stringBuilder.Append(string.Concat(array));
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num2);
		}
		return stringBuilder.ToString();
	}

	private static string UiScanDriverRef()
	{
		nint num = ClassAny("UnityEngine", "MonoBehaviour");
		nint num2 = ClassAny("", "GameStateDriver");
		if (num == IntPtr.Zero || num2 == IntPtr.Zero)
		{
			return "scandrv: 类没找到";
		}
		nint[] array = FindAllOf(num);
		StringBuilder stringBuilder = new StringBuilder("scandrv 组件数=" + array.Length);
		string value = SafeClassName(num2) ?? "?";
		int num3 = 0;
		int num4 = 0;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint[] array2 = array;
		foreach (nint num5 in array2)
		{
			if (++num3 > 6000)
			{
				break;
			}
			nint num6 = RP(num5);
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num6))
				{
					break;
				}
				nint iter = IntPtr.Zero;
				while (true)
				{
					nint num7 = il2cpp_class_get_fields(num6, ref iter);
					if (num7 == IntPtr.Zero)
					{
						break;
					}
					if ((il2cpp_field_get_flags(num7) & 0x10) != 0 || (CStr(il2cpp_type_get_name(il2cpp_field_get_type(num7))) ?? "").IndexOf(value, StringComparison.OrdinalIgnoreCase) < 0)
					{
						continue;
					}
					int off = il2cpp_field_get_offset(num7);
					nint num8 = P(num5, off);
					if (Ok(num8) && RP(num8) == num2)
					{
						string text = CStr(il2cpp_field_get_name(num7)) ?? "?";
						string[] array3 = new string[7]
						{
							Environment.NewLine,
							"  ★ ",
							text,
							" = ",
							null,
							null,
							null
						};
						nint num9 = num8;
						array3[4] = ((IntPtr)num9).ToString("X");
						array3[5] = " on ";
						array3[6] = SafeName(getName, getGoOf(num5)) ?? "?";
						stringBuilder.Append(string.Concat(array3));
						num4++;
						if (num4 >= 5)
						{
							return stringBuilder.ToString();
						}
					}
				}
				num6 = il2cpp_class_get_parent(num6);
			}
		}
		return stringBuilder.Append(" 扫了 " + num3 + " 个组件,找到 " + num4).ToString();
	}

	private static string UiGFields()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "gfields: 没有 GameState";
		}
		nint num2 = num;
		StringBuilder stringBuilder = new StringBuilder("gfields gs=" + ((IntPtr)num2).ToString("X"));
		AppendAllFieldsWide(stringBuilder, num, 80);
		return stringBuilder.ToString();
	}

	private static string UiRefOf(string arg)
	{
		int num = arg.IndexOf(':');
		if (num <= 0)
		{
			return "refof: 用 OwnerClass:TargetClass";
		}
		string text = arg.Substring(0, num);
		string text2 = arg.Substring(num + 1);
		nint num2 = ClassAny("", text);
		nint num3 = ClassAny("", text2);
		if (num2 == IntPtr.Zero || num3 == IntPtr.Zero)
		{
			return "refof: 类没找到";
		}
		nint[] array = FindAllOf(num2);
		StringBuilder stringBuilder = new StringBuilder("refof " + text + " -> " + text2 + " owners=" + array.Length);
		nint[] array2 = array;
		int num4 = 0;
		if (num4 < array2.Length)
		{
			nint num5 = array2[num4];
			nint num6 = RP(num5);
			for (int i = 0; i < 4; i++)
			{
				if (!Ok(num6))
				{
					break;
				}
				nint iter = IntPtr.Zero;
				while (true)
				{
					nint num7 = il2cpp_class_get_fields(num6, ref iter);
					if (num7 == IntPtr.Zero)
					{
						break;
					}
					if ((il2cpp_field_get_flags(num7) & 0x10) == 0)
					{
						int off = il2cpp_field_get_offset(num7);
						nint num8 = P(num5, off);
						if (Ok(num8) && RP(num8) == num3)
						{
							string text3 = CStr(il2cpp_field_get_name(num7)) ?? "?";
							string[] array3 = new string[7]
							{
								Environment.NewLine,
								"  ★ ",
								text3,
								" @",
								off.ToString(),
								" = ",
								null
							};
							nint num9 = num8;
							array3[6] = ((IntPtr)num9).ToString("X");
							stringBuilder.Append(string.Concat(array3));
						}
					}
				}
				num6 = il2cpp_class_get_parent(num6);
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiObjs(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return "objs: 没找到类 " + clsName;
		}
		nint[] array = FindAllOf(num);
		StringBuilder stringBuilder = new StringBuilder("objs[" + clsName + "] " + array.Length);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int num2 = 0;
		nint[] array2 = array;
		foreach (nint comp in array2)
		{
			num2++;
			stringBuilder.Append(Environment.NewLine + "  #" + num2 + " " + (SafeName(getName, getGoOf(comp)) ?? "?"));
			if (num2 == 1)
			{
				AppendAllFieldsWide(stringBuilder, comp, 30);
			}
			if (num2 >= 3)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiDFields()
	{
		if (!Ok(DriverState()))
		{
			return "dfields: 没有 GameState";
		}
		nint num = FindDriverReal();
		if (!Ok(num))
		{
			return "dfields: 没找到 driver";
		}
		nint num2 = num;
		StringBuilder stringBuilder = new StringBuilder("dfields driver=" + ((IntPtr)num2).ToString("X"));
		AppendAllFieldsWide(stringBuilder, num, 60);
		return stringBuilder.ToString();
	}

	private static string UiTrayCards()
	{
		StringBuilder stringBuilder = new StringBuilder("traycards");
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return "traycards: 没有类";
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint num3 in array)
		{
			if (AncestorNameContains(InvokeInstance0(method, num3), "CardTray", 6))
			{
				num2++;
				string text = SafeName(getName, getGoOf(num3)) ?? "?";
				if (text.EndsWith("(Clone)"))
				{
					text = text.Substring(0, text.Length - 7);
				}
				int num4 = text.LastIndexOf('_');
				int result = -1;
				if (num4 > 0)
				{
					int.TryParse(text.Substring(num4 + 1), out result);
				}
				string text2 = ((result >= 0) ? BirdZh(result) : null);
				stringBuilder.Append(Environment.NewLine + " 托盘" + num2 + " " + (text2 ?? text) + " id=" + result);
				if (num2 >= 6)
				{
					break;
				}
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 没有托盘卡");
		}
		return stringBuilder.ToString();
	}

	private static string UiFoodClick(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "foodclick: 需要 FoodType(1-5)";
		}
		if (!new Dictionary<int, string>
		{
			{ 1, "Invertebrate" },
			{ 2, "Seed" },
			{ 3, "Fruit" },
			{ 4, "Fish" },
			{ 5, "Rodent" }
		}.TryGetValue(result, out var value))
		{
			return "foodclick: 未知类型";
		}
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			return "foodclick: 没有决策实例";
		}
		if (!FieldOff(RP(decision), value, out var off))
		{
			return "foodclick: 没有字段 " + value;
		}
		nint num = P(decision, off);
		if (!Ok(num))
		{
			return "foodclick: Toggle 为空";
		}
		StringBuilder stringBuilder = new StringBuilder("foodclick " + value + " 前:" + DecSummary(decision));
		nint num2 = il2cpp_class_get_method_from_name(RP(num), "OnPointerClick", 1);
		if (num2 == IntPtr.Zero)
		{
			return stringBuilder.Append(" 无 OnPointerClick").ToString();
		}
		il2cpp_runtime_invoke(num2, num, new nint[1] { MakePointerEventData() }, out var exc);
		nint num3 = exc;
		stringBuilder.Append(" exc=" + ((IntPtr)num3).ToString("X") + " 后:" + DecSummary(decision));
		return stringBuilder.ToString();
	}

	private static string UiHeadCount()
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "headcount: 没有 TMP";
		}
		StringBuilder stringBuilder = new StringBuilder("headcount");
		int num = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num2 in array)
		{
			string text = null;
			try
			{
				text = Str(P(num2, off));
			}
			catch
			{
			}
			if (!string.IsNullOrEmpty(text) && text.IndexOf("张鸟类卡和食物", StringComparison.Ordinal) >= 0 && text.Length <= 80)
			{
				num++;
				stringBuilder.Append(Environment.NewLine + "  「" + text.Replace("\n", " ") + "」 hidden=" + HiddenByCanvas(num2));
				if (num >= 4)
				{
					break;
				}
			}
		}
		if (num == 0)
		{
			stringBuilder.Append(" 没找到标题");
		}
		return stringBuilder.ToString();
	}

	private static string UiOSnapGo(string prefix)
	{
		nint num = FindCardViewByPrefix(prefix);
		if (!Ok(num))
		{
			return "osnapgo: 找不到卡 " + prefix;
		}
		_osnapObj = num;
		_osnap = new int[60];
		for (int i = 0; i < _osnap.Length; i++)
		{
			_osnap[i] = I(num, 8 + i * 4);
		}
		nint num2 = num;
		return "osnapgo " + prefix + " ptr=" + ((IntPtr)num2).ToString("X");
	}

	private static string UiODiffGo(string prefix)
	{
		if (_osnap == null)
		{
			return "odiffgo: 先 osnapgo";
		}
		nint num = FindCardViewByPrefix(prefix);
		if (!Ok(num))
		{
			return "odiffgo: 找不到卡";
		}
		StringBuilder stringBuilder = new StringBuilder("odiffgo " + prefix);
		if (num != _osnapObj)
		{
			stringBuilder.Append(" (实例变了)");
		}
		int num2 = 0;
		for (int i = 0; i < _osnap.Length; i++)
		{
			int num3 = I(num, 8 + i * 4);
			if (num3 != _osnap[i])
			{
				stringBuilder.Append(Environment.NewLine + "  +" + (8 + i * 4) + " : " + _osnap[i] + " -> " + num3);
				num2++;
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 无变化");
		}
		return stringBuilder.ToString();
	}

	private static string UiOSnap(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return "osnap: 没找到类 " + clsName;
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "osnap: 没有实例 " + clsName;
		}
		_osnapObj = array[0];
		_osnap = new int[60];
		for (int i = 0; i < _osnap.Length; i++)
		{
			_osnap[i] = I(_osnapObj, 8 + i * 4);
		}
		string[] array2 = new string[5] { "osnap ", clsName, " ptr=", null, null };
		nint osnapObj = _osnapObj;
		array2[3] = ((IntPtr)osnapObj).ToString("X");
		array2[4] = " 记录 60 个 int";
		return string.Concat(array2);
	}

	private static string UiODiff(string clsName)
	{
		if (_osnap == null)
		{
			return "odiff: 先 osnap";
		}
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return "odiff: 没找到类";
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "odiff: 没有实例";
		}
		nint num2 = array[0];
		nint num3 = num2;
		StringBuilder stringBuilder = new StringBuilder("odiff " + clsName + " ptr=" + ((IntPtr)num3).ToString("X"));
		if (num2 != _osnapObj)
		{
			num3 = _osnapObj;
			stringBuilder.Append(" (实例变了,原 " + ((IntPtr)num3).ToString("X") + ")");
		}
		int num4 = 0;
		for (int i = 0; i < _osnap.Length; i++)
		{
			int num5 = I(num2, 8 + i * 4);
			if (num5 != _osnap[i])
			{
				stringBuilder.Append(Environment.NewLine + "  +" + (8 + i * 4) + " : " + _osnap[i] + " -> " + num5);
				num4++;
			}
		}
		if (num4 == 0)
		{
			stringBuilder.Append(" 无变化");
		}
		return stringBuilder.ToString();
	}

	private static string UiDMap()
	{
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			return "dmap: 没有决策实例";
		}
		nint num = decision;
		StringBuilder stringBuilder = new StringBuilder("dmap dec=" + ((IntPtr)num).ToString("X"));
		string[] decFields = DecFields;
		foreach (string text in decFields)
		{
			if (!FieldOff(RP(decision), text, out var off))
			{
				stringBuilder.Append(Environment.NewLine + "  " + text + " = 未找到");
				continue;
			}
			stringBuilder.Append(Environment.NewLine + "  " + text + " off=" + off + " val=" + I(decision, off).ToString("X"));
		}
		return stringBuilder.ToString();
	}

	private static void UiDSnap()
	{
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			UiAppend("dsnap: 没有决策实例");
			return;
		}
		_decSnap = new int[41];
		for (int i = 0; i < _decSnap.Length; i++)
		{
			_decSnap[i] = I(decision, 8 + i * 4);
		}
		UiAppend("dsnap 已记录 41 个 int（+8..+168）");
	}

	private static string UiDDiff()
	{
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			return "ddiff: 没有决策实例";
		}
		if (_decSnap == null)
		{
			return "ddiff: 先 dsnap";
		}
		StringBuilder stringBuilder = new StringBuilder("ddiff");
		int num = 0;
		for (int i = 0; i < _decSnap.Length; i++)
		{
			int num2 = I(decision, 8 + i * 4);
			if (num2 != _decSnap[i])
			{
				stringBuilder.Append(Environment.NewLine + "  +" + (8 + i * 4) + " : " + _decSnap[i] + " -> " + num2);
				num++;
			}
		}
		if (num == 0)
		{
			stringBuilder.Append(" 无变化");
		}
		return stringBuilder.ToString();
	}

	private static string UiDecState()
	{
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			return "decstate: 没有决策实例";
		}
		return "decstate" + DecSummary(decision);
	}

	private static string UiSelCard(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "selcard: 需要卡牌 ID";
		}
		nint decision = GetDecision();
		if (!Ok(decision))
		{
			// 选牌/起始资源这类界面不是 Decision，直接点卡面（点一次=选中，已选中则跳过防止取消）
			return UiDraftCard(result.ToString());
		}
		nint num = FindCardViewInStarting(result.ToString());
		if (!Ok(num))
		{
			return "selcard: 找不到卡 " + result;
		}
		StringBuilder stringBuilder = new StringBuilder("selcard " + result + " 前:" + DecSummary(decision));
		nint togCls = ClassAny("UnityEngine.UI", "Toggle");
		nint cardGo = getGoOf(num);
		nint toggle = 0;
		if (togCls != 0 && Ok(cardGo))
		{
			nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(togCls));
			nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentInChildren", 1);
			if (gic != 0)
			{
				try
				{
					nint r0 = il2cpp_runtime_invoke(gic, cardGo, new nint[1] { typeT }, out nint e0);
					if (e0 == 0 && Ok(r0)) toggle = r0;
				}
				catch { }
			}
		}
		if (Ok(toggle))
		{
			nint tc = il2cpp_class_get_method_from_name(RP(decision), "OnCardTypeToggleValueChanged", 1);
			if (tc != 0)
			{
				il2cpp_runtime_invoke(tc, decision, new nint[1] { toggle }, out nint et);
				stringBuilder.Append(" toggleClick exc=" + et.ToString("X") + " 后:" + DecSummary(decision));
				return stringBuilder.ToString();
			}
			nint tc2 = il2cpp_class_get_method_from_name(RP(decision), "OnCardSelected", 1);
			if (tc2 != 0)
			{
				il2cpp_runtime_invoke(tc2, decision, new nint[1] { toggle }, out nint et2);
				stringBuilder.Append(" toggleSel exc=" + et2.ToString("X") + " 后:" + DecSummary(decision));
				return stringBuilder.ToString();
			}
		}
		nint num2 = il2cpp_class_get_method_from_name(RP(decision), "OnCardSelected", 1);
		nint[] args2;
		if (num2 != IntPtr.Zero)
		{
			args2 = new nint[1] { num };
		}
		else
		{
			num2 = il2cpp_class_get_method_from_name(RP(decision), "OnCardSelected", 2);
			if (num2 == IntPtr.Zero)
			{
				return stringBuilder.Append(" 方法缺失").ToString();
			}
			args2 = new nint[2] { num, BoxBool(true) };
		}
		int before = TakenCount(decision);          // 调用前先读
		il2cpp_runtime_invoke(num2, decision, args2, out var exc);
		stringBuilder.Append(" exc=" + ((IntPtr)exc).ToString("X"));
		System.Threading.Thread.Sleep(120);
		int after = TakenCount(decision);
		stringBuilder.Append(" 选中数 " + before + "->" + after);
		if (after <= before)
		{
			// 兜底 1：卡片自带的 Toggle 置 true
			nint togCls2 = ClassAny("UnityEngine.UI", "Toggle");
			if (togCls2 != 0)
			{
				nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(togCls2));
				nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentInChildren", 1);
				nint t = il2cpp_runtime_invoke(gic, getGoOf(num), new nint[1] { typeT }, out nint e0);
				if (Ok(t))
				{
					nint setOn = il2cpp_class_get_method_from_name(RP(t), "set_isOn", 1);
					if (setOn != 0)
					{
						il2cpp_runtime_invoke(setOn, t, new nint[1] { BoxBool(true) }, out nint e1);
						System.Threading.Thread.Sleep(150);
						stringBuilder.Append(" | toggle兜底 " + TakenCount(decision));
					}
				}
			}
			// 兜底 2：直接 OnPointerClick
			if (TakenCount(decision) <= before)
			{
				nint opc = il2cpp_class_get_method_from_name(RP(num), "OnPointerClick", 1);
				if (opc != 0)
				{
					il2cpp_runtime_invoke(opc, num, new nint[1] { MakePointerEventData() }, out nint e2);
					System.Threading.Thread.Sleep(150);
					stringBuilder.Append(" | click兜底 " + TakenCount(decision));
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiIfaces(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return "ifaces: 没找到类";
		}
		StringBuilder stringBuilder = new StringBuilder("ifaces[" + clsName + "]");
		nint iter = IntPtr.Zero;
		while (true)
		{
			nint num2 = il2cpp_class_get_interfaces(num, ref iter);
			if (num2 == IntPtr.Zero)
			{
				break;
			}
			stringBuilder.Append(Environment.NewLine + "  " + (SafeClassName(num2) ?? "?"));
		}
		return stringBuilder.ToString();
	}

	private static string UiBirdCards()
	{
		StringBuilder stringBuilder = new StringBuilder("birdcards");
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return "birdcards: 没有类";
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint num3 in array)
		{
			num2++;
			string text = SafeName(getName, getGoOf(num3)) ?? "?";
			if (text.EndsWith("(Clone)"))
			{
				text = text.Substring(0, text.Length - 7);
			}
			StringBuilder stringBuilder2 = new StringBuilder();
			nint num4 = InvokeInstance0(method2, num3);
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num4))
				{
					break;
				}
				num4 = InvokeInstance0(method, num4);
				if (!Ok(num4))
				{
					break;
				}
				string text2 = SafeName(getName, getGoOf2(num4)) ?? "?";
				stringBuilder2.Append(" / " + text2);
			}
			stringBuilder.Append(Environment.NewLine + "  #" + num2 + " " + text + " hidden=" + HiddenByCanvas(num3) + " 父:" + stringBuilder2);
			if (num2 >= 14)
			{
				break;
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 没有 BirdCardView");
		}
		return stringBuilder.ToString();
	}

	private static string UiFoodOnly(string arg)
	{
		StringBuilder stringBuilder = new StringBuilder("foodonly:" + arg);
		nint num = ClassAny("", "PlayerResourcesSetup_Decision");
		if (num == IntPtr.Zero)
		{
			return stringBuilder.Append(" 没决策类").ToString();
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return stringBuilder.Append(" 没决策实例").ToString();
		}
		nint obj = array[0];
		Dictionary<int, string> dictionary = new Dictionary<int, string>
		{
			{ 1, "Invertebrate" },
			{ 2, "Seed" },
			{ 3, "Fruit" },
			{ 4, "Fish" },
			{ 5, "Rodent" }
		};
		nint k = ClassAny("UnityEngine.UI", "Toggle");
		string[] array2 = arg.Split(',');
		for (int i = 0; i < array2.Length; i++)
		{
			if (!int.TryParse(array2[i].Trim(), out var result) || !dictionary.TryGetValue(result, out var value))
			{
				continue;
			}
			if (!FieldOff(num, value, out var off))
			{
				stringBuilder.Append(" 无字段" + value);
				continue;
			}
			nint num2 = P(obj, off);
			if (!Ok(num2))
			{
				stringBuilder.Append(" " + value + "=null");
				continue;
			}
			il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(k, "set_isOn", 1), num2, new nint[1] { BoxBool(v: true) }, out var exc);
			string text = value;
			nint num3 = exc;
			stringBuilder.Append(" " + text + " exc=" + ((IntPtr)num3).ToString("X"));
		}
		return stringBuilder.ToString();
	}

	private static string UiFoodPick(string arg)
	{
		string[] array = arg.Split('|');
		List<int> list = new List<int>();
		string[] array2 = ((array.Length != 0) ? array[0] : "").Split(',');
		for (int i = 0; i < array2.Length; i++)
		{
			if (int.TryParse(array2[i].Trim(), out var result))
			{
				list.Add(result);
			}
		}
		int result2 = -1;
		if (array.Length > 1)
		{
			int.TryParse(array[1].Trim(), out result2);
		}
		List<int> list2 = new List<int>();
		if (array.Length > 2)
		{
			array2 = array[2].Split(',');
			for (int j = 0; j < array2.Length; j++)
			{
				if (int.TryParse(array2[j].Trim(), out var result3))
				{
					list2.Add(result3);
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder("foodpick cards=" + list.Count + " bonus=" + result2 + " foods=" + string.Join(",", list2));
		nint num = FindDriverReal();
		if (!Ok(num))
		{
			return stringBuilder.Append(" 没 driver").ToString();
		}
		if (!Ok(FP(num, "_currentPlayerController")))
		{
			return stringBuilder.Append(" 没 controller").ToString();
		}
		nint num2 = ClassAny("", "PlayerResourcesSetup_Decision");
		if (num2 == IntPtr.Zero)
		{
			return stringBuilder.Append(" 没决策类").ToString();
		}
		nint[] array3 = FindAllOf(num2);
		if (array3.Length == 0)
		{
			return stringBuilder.Append(" 没决策实例").ToString();
		}
		nint obj = array3[0];
		nint m = il2cpp_class_get_method_from_name(num2, "OnCardSelected", 2);
		nint num3 = ClassAny("", "BirdCardView");
		nint exc;
		foreach (int item in list)
		{
			string value = "_" + item + "(Clone)";
			nint num4 = IntPtr.Zero;
			nint[] array4 = FindAllOf(ClassAny("UnityEngine", "Transform"));
			nint[] array5 = array4;
			foreach (nint num5 in array5)
			{
				if ((SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num5)) ?? "").EndsWith(value) && AncestorNameContains(num5, "StartingBirdCardsChoice", 6))
				{
					num4 = getGoOf(num5);
					break;
				}
			}
			if (!Ok(num4))
			{
				stringBuilder.Append(" 找不到卡" + item);
				continue;
			}
			nint num6 = IntPtr.Zero;
			if (num3 != IntPtr.Zero)
			{
				array4 = FindAllOf(num3);
				for (int l = 0; l < array4.Length; l++)
				{
					RP(P(array4[l], 8));
					_ = IntPtr.Zero;
				}
				nint m2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
				nint num7 = il2cpp_type_get_object(il2cpp_class_get_type(num3));
				nint num8 = il2cpp_runtime_invoke(m2, num4, new nint[2]
				{
					num7,
					BoxInt(1)
				}, out exc);
				if (Ok(num8) && I(num8, 12) > 0)
				{
					exc = num8;
					num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16);
				}
			}
			if (!Ok(num6))
			{
				stringBuilder.Append(" 卡组件找不到" + item);
				continue;
			}
			il2cpp_runtime_invoke(m, obj, new nint[2]
			{
				num6,
				BoxInt(1)
			}, out var exc2);
			string text = item.ToString();
			exc = exc2;
			stringBuilder.Append(" 卡" + text + " exc=" + ((IntPtr)exc).ToString("X"));
		}
		if (result2 >= 0)
		{
			nint num9 = IntPtr.Zero;
			string value2 = "_" + result2 + "(Clone)";
			nint[] array5 = FindAllOf(ClassAny("UnityEngine", "Transform"));
			foreach (nint comp in array5)
			{
				if ((SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(comp)) ?? "").EndsWith(value2))
				{
					num9 = getGoOf(comp);
					break;
				}
			}
			nint num10 = il2cpp_class_get_method_from_name(num2, "OnBonusCardSelected", 1);
			nint num11 = ClassAny("", "BonusCardView");
			nint num12 = IntPtr.Zero;
			if (Ok(num9) && num11 != IntPtr.Zero)
			{
				nint m3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
				nint num13 = il2cpp_type_get_object(il2cpp_class_get_type(num11));
				nint num14 = il2cpp_runtime_invoke(m3, num9, new nint[2]
				{
					num13,
					BoxInt(1)
				}, out exc);
				if (Ok(num14) && I(num14, 12) > 0)
				{
					exc = num14;
					num12 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16);
				}
			}
			if (Ok(num12) && num10 != IntPtr.Zero)
			{
				il2cpp_runtime_invoke(num10, obj, new nint[1] { num12 }, out var exc3);
				string text2 = result2.ToString();
				exc = exc3;
				stringBuilder.Append(" 奖励" + text2 + " exc=" + ((IntPtr)exc).ToString("X"));
			}
			else
			{
				stringBuilder.Append(" 奖励卡未找到");
			}
		}
		Dictionary<int, string> dictionary = new Dictionary<int, string>
		{
			{ 1, "Invertebrate" },
			{ 2, "Seed" },
			{ 3, "Fruit" },
			{ 4, "Fish" },
			{ 5, "Rodent" }
		};
		nint k2 = ClassAny("UnityEngine.UI", "Toggle");
		foreach (int item2 in list2)
		{
			if (!dictionary.TryGetValue(item2, out var value3))
			{
				continue;
			}
			if (!FieldOff(num2, value3, out var off))
			{
				stringBuilder.Append(" 无字段" + value3);
				continue;
			}
			nint num15 = P(obj, off);
			if (!Ok(num15))
			{
				stringBuilder.Append(" " + value3 + "=null");
				continue;
			}
			il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(k2, "set_isOn", 1), num15, new nint[1] { BoxBool(v: true) }, out var exc4);
			string text3 = value3;
			exc = exc4;
			stringBuilder.Append(" " + text3 + " exc=" + ((IntPtr)exc).ToString("X"));
		}
		stringBuilder.Append(" (skip commit)");
		return stringBuilder.ToString();
	}

	private static string UiFindDriverCmd()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "finddriver: 没有 GameState";
		}
		nint num2 = ScanDriver(num);
		if (num2 != IntPtr.Zero)
		{
			nint num3 = num2;
			string text = ((IntPtr)num3).ToString("X");
			num3 = num;
			return "finddriver: driver=" + text + " gs=" + ((IntPtr)num3).ToString("X");
		}
		return "finddriver: 没找到";
	}

	private static string UiPickStart(string arg)
	{
		StringBuilder stringBuilder = new StringBuilder("pickstart:" + arg);
		int num = arg.IndexOf('|');
		string obj = ((num > 0) ? arg.Substring(0, num) : arg);
		string text = ((num > 0) ? arg.Substring(num + 1) : "");
		List<int> list = new List<int>();
		string[] array = obj.Split(',');
		for (int i = 0; i < array.Length; i++)
		{
			if (int.TryParse(array[i].Trim(), out var result))
			{
				list.Add(result);
			}
		}
		List<int> list2 = new List<int>();
		array = text.Split(',');
		for (int j = 0; j < array.Length; j++)
		{
			if (int.TryParse(array[j].Trim(), out var result2))
			{
				list2.Add(result2);
			}
		}
		if (list.Count == 0)
		{
			return stringBuilder.Append(" 没有卡片 ID").ToString();
		}
		nint num2 = DriverState();
		if (!Ok(num2))
		{
			return stringBuilder.Append(" 没有 GameState").ToString();
		}
		nint num3 = FindDriverReal();
		if (!Ok(num3))
		{
			return stringBuilder.Append(" 没找到 driver").ToString();
		}
		nint num4 = FP(num3, "_currentPlayerController");
		if (!Ok(num4))
		{
			return stringBuilder.Append(" driver 没有 _currentPlayerController").ToString();
		}
		stringBuilder.Append(" ctl=" + (SafeClassName(RP(num4)) ?? "?"));
		List<nint> list3 = Objs(FP(num2, "Players"));
		nint templateList = ((list3.Count > 0) ? FP(list3[0], "BirdCards") : IntPtr.Zero);
		nint num5 = NewIntList(templateList, list);
		nint num6 = NewIntList(templateList, list2);
		if (!Ok(num5) || !Ok(num6))
		{
			return stringBuilder.Append(" 构造 List 失败").ToString();
		}
		nint num7 = il2cpp_class_get_method_from_name(RP(num4), "PickStartingCardsAndPay", 3);
		if (num7 == IntPtr.Zero)
		{
			return stringBuilder.Append(" 方法未找到").ToString();
		}
		il2cpp_runtime_invoke(num7, num4, new nint[3] { num3, num5, num6 }, out var exc);
		nint num8 = exc;
		return stringBuilder.Append(" invoke exc=" + ((IntPtr)num8).ToString("X")).ToString();
	}

	private static string UiSig(string arg)
	{
		int num = arg.IndexOf(':');
		if (num <= 0)
		{
			return "sig: 用 Class:Method";
		}
		string text = arg.Substring(0, num);
		string text2 = arg.Substring(num + 1);
		nint num2 = ClassAny("", text);
		if (num2 == IntPtr.Zero)
		{
			return "sig: 没找到类 " + text;
		}
		StringBuilder stringBuilder = new StringBuilder("sig " + text + "." + text2);
		nint iter = IntPtr.Zero;
		while (true)
		{
			nint num3 = il2cpp_class_get_methods(num2, ref iter);
			if (num3 == IntPtr.Zero)
			{
				break;
			}
			string text3 = null;
			try
			{
				text3 = CStr(il2cpp_method_get_name(num3));
			}
			catch
			{
			}
			if (text3 != null && text3.StartsWith(text2))
			{
				int num4 = il2cpp_method_get_param_count(num3);
				stringBuilder.Append(Environment.NewLine + "  " + text3 + "/" + num4 + " params:");
				for (uint num5 = 0u; num5 < num4; num5++)
				{
					nint num6 = il2cpp_method_get_param(num3, num5);
					string text4 = (Ok(num6) ? (CStr(il2cpp_type_get_name(num6)) ?? "?") : "?");
					stringBuilder.Append(" [" + num5 + "]" + text4);
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPLists()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "plists: 读不到 GameState";
		}
		List<nint> list = Objs(FP(num, "Players"));
		StringBuilder stringBuilder = new StringBuilder("plists players=" + list.Count);
		int num2 = 0;
		foreach (nint item in list)
		{
			num2++;
			stringBuilder.Append(Environment.NewLine + "== P" + num2);
			nint k = RP(item);
			nint iter = IntPtr.Zero;
			while (true)
			{
				nint num3 = il2cpp_class_get_fields(k, ref iter);
				if (num3 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num3) & 0x10) == 0 && (CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) ?? "").IndexOf("List<System.Int32>") >= 0)
				{
					string text = CStr(il2cpp_field_get_name(num3)) ?? "?";
					int off = il2cpp_field_get_offset(num3);
					nint num4 = P(item, off);
					string[] array = new string[7]
					{
						Environment.NewLine,
						"  ",
						text,
						" off=",
						off.ToString(),
						" ptr=",
						null
					};
					nint num5 = num4;
					array[6] = ((IntPtr)num5).ToString("X");
					stringBuilder.Append(string.Concat(array));
					if (Ok(num4))
					{
						stringBuilder.Append(" size12=" + I(num4, 12) + " size8=" + I(num4, 8));
						int[] values = Ints(num4);
						stringBuilder.Append(" items=[" + string.Join(",", values) + "]");
					}
				}
			}
			if (num2 >= 2)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPDump()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "pdump: 读不到 GameState";
		}
		List<nint> list = Objs(FP(num, "Players"));
		StringBuilder stringBuilder = new StringBuilder("pdump players=" + list.Count);
		int num2 = 0;
		foreach (nint item in list)
		{
			num2++;
			string[] array = new string[5]
			{
				Environment.NewLine,
				"== P",
				num2.ToString(),
				" ptr=",
				null
			};
			nint num3 = item;
			array[4] = ((IntPtr)num3).ToString("X");
			stringBuilder.Append(string.Concat(array));
			StringBuilder stringBuilder2 = new StringBuilder();
			for (int i = 0; i <= 120; i += 4)
			{
				stringBuilder2.Append("+" + i + "=" + I(item, i).ToString("X") + " ");
				if (i % 32 == 28)
				{
					stringBuilder.Append(Environment.NewLine + "  " + stringBuilder2);
					stringBuilder2.Clear();
				}
			}
			if (stringBuilder2.Length > 0)
			{
				stringBuilder.Append(Environment.NewLine + "  " + stringBuilder2);
			}
			if (num2 >= 2)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPFields()
	{
		nint num = DriverState();
		if (!Ok(num))
		{
			return "pfields: 读不到 GameState";
		}
		List<nint> list = Objs(FP(num, "Players"));
		StringBuilder stringBuilder = new StringBuilder("pfields players=" + list.Count);
		int num2 = 0;
		foreach (nint item in list)
		{
			num2++;
			string[] array = new string[7]
			{
				Environment.NewLine,
				"== 玩家",
				num2.ToString(),
				" ptr=",
				null,
				null,
				null
			};
			nint num3 = item;
			array[4] = ((IntPtr)num3).ToString("X");
			array[5] = " class=";
			array[6] = (Ok(item) ? (SafeClassName(RP(item)) ?? "?") : "无效");
			stringBuilder.Append(string.Concat(array));
			if (Ok(item))
			{
				AppendAllFieldsWide(stringBuilder, item, 40);
				if (num2 >= 2)
				{
					break;
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiGsFind()
	{
		nint num = ClassAny("", "LocalGameStateView");
		if (num == IntPtr.Zero)
		{
			return "gsfind: 没有类";
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "gsfind: 没有实例";
		}
		StringBuilder stringBuilder = new StringBuilder("gsfind");
		nint num2 = array[0];
		nint num3 = RP(num2);
		int num4 = 0;
		int num5 = 0;
		for (int i = 0; i < 5; i++)
		{
			if (!Ok(num3))
			{
				break;
			}
			nint iter = IntPtr.Zero;
			while (num4 < 400)
			{
				nint num6 = il2cpp_class_get_fields(num3, ref iter);
				if (num6 == IntPtr.Zero)
				{
					break;
				}
				num4++;
				if ((il2cpp_field_get_flags(num6) & 0x10) == 0)
				{
					string text = CStr(il2cpp_field_get_name(num6));
					string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num6))) ?? "";
					if (text2.IndexOf("GenericEvent", StringComparison.OrdinalIgnoreCase) < 0 && (text2.IndexOf("GameState", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("Driver", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("driver", StringComparison.OrdinalIgnoreCase) >= 0))
					{
						int off = il2cpp_field_get_offset(num6);
						nint num7 = P(num2, off);
						string[] array2 = new string[8]
						{
							Environment.NewLine,
							"  ★ ",
							text,
							" (",
							text2,
							") ptr=",
							null,
							null
						};
						nint num8 = num7;
						array2[6] = ((IntPtr)num8).ToString("X");
						array2[7] = (Ok(num7) ? (" class=" + (SafeClassName(RP(num7)) ?? "?")) : "");
						stringBuilder.Append(string.Concat(array2));
						num5++;
					}
				}
			}
			num3 = il2cpp_class_get_parent(num3);
		}
		stringBuilder.Insert(0, "gsfind scanned=" + num4 + " found=" + num5);
		return stringBuilder.ToString();
	}

	private static string UiGs()
	{
		StringBuilder stringBuilder = new StringBuilder("gs");
		nint num = DriverState();
		if (!Ok(num))
		{
			return stringBuilder.Append(" 读不到 GameState（扫描失败）").ToString();
		}
		string[] array = new string[5]
		{
			Environment.NewLine,
			" gs=",
			null,
			null,
			null
		};
		nint num2 = num;
		array[2] = ((IntPtr)num2).ToString("X");
		array[3] = " class=";
		array[4] = SafeClassName(RP(num)) ?? "?";
		stringBuilder.Append(string.Concat(array));
		stringBuilder.Append(Environment.NewLine + " R=" + (FI(num, "RoundsCounter") + 1) + " Turn=" + FI(num, "TurnNumber") + " Moves=" + FI(num, "MovesCounter") + " TurnType=" + FI(num, "TurnType"));
		nint num3 = FP(num, "Players");
		int num4 = (Ok(num3) ? I(num3, 12) : (-1));
		List<nint> list = Objs(num3);
		string[] array2 = new string[7]
		{
			Environment.NewLine,
			" players=",
			list.Count.ToString(),
			" listPtr=",
			null,
			null,
			null
		};
		num2 = num3;
		array2[4] = ((IntPtr)num2).ToString("X");
		array2[5] = " size@";
		array2[6] = num4.ToString();
		stringBuilder.Append(string.Concat(array2));
		foreach (nint item in list)
		{
			int num5 = FI(item, "Color");
			int num6 = FI(item, "TokensLeft");
			int num7 = FI(item, "_ms");
			int[] values = Ints(FP(item, "BirdCards"));
			int[] values2 = Ints(FP(item, "BonusCards"));
			nint num8 = FP(item, "_pf");
			int num9 = 0;
			string[] array3;
			if (Ok(num8))
			{
				array3 = new string[6] { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
				foreach (string name in array3)
				{
					if (FieldOff(ObjClass(num8), name, out var off))
					{
						num9 += Obsc(num8, off);
					}
				}
			}
			int num10 = 0;
			array3 = new string[3] { "_hf", "_hg", "_hw" };
			foreach (string name2 in array3)
			{
				nint num11 = FP(item, name2);
				if (!Ok(num11))
				{
					continue;
				}
				foreach (nint item2 in Objs(FP(num11, "Birds")))
				{
					num10 += ObscF(item2, "eggs");
				}
			}
			stringBuilder.Append(Environment.NewLine + "   颜色" + num5 + " 分" + num7 + " 动作" + num6 + " 鸟" + OnBoard(item) + " 蛋" + num10 + " 食" + num9 + " 手[" + string.Join(",", values) + "] 奖励[" + string.Join(",", values2) + "]");
		}
		try
		{
			nint num12 = ClassAny("", "LocalGameStateView");
			if (num12 != IntPtr.Zero)
			{
				nint[] array4 = FindAllOf(num12);
				if (array4.Length != 0)
				{
					stringBuilder.Append(Environment.NewLine + " op=" + (FS(array4[0], "CurrentOperation") ?? "?"));
				}
			}
		}
		catch
		{
		}
		return stringBuilder.ToString();
	}

	private static string UiMethods2(string arg)
	{
		string text = arg;
		string text2 = null;
		int num = arg.IndexOf(':');
		if (num > 0)
		{
			text = arg.Substring(0, num);
			text2 = arg.Substring(num + 1);
		}
		nint num2 = ClassAny("", text);
		if (num2 == IntPtr.Zero)
		{
			return "methods2: 没找到 " + text;
		}
		StringBuilder stringBuilder = new StringBuilder("methods2[" + text + "]");
		nint iter = IntPtr.Zero;
		int num3 = 0;
		while (num3 < 200)
		{
			nint num4 = il2cpp_class_get_methods(num2, ref iter);
			if (num4 == IntPtr.Zero)
			{
				break;
			}
			string text3 = null;
			try
			{
				text3 = CStr(il2cpp_method_get_name(num4));
			}
			catch
			{
			}
			if (string.IsNullOrEmpty(text3))
			{
				num3++;
				continue;
			}
			if (text2 != null && text3.IndexOf(text2, StringComparison.OrdinalIgnoreCase) < 0)
			{
				num3++;
				continue;
			}
			stringBuilder.Append(Environment.NewLine + "  " + text3 + "/" + il2cpp_method_get_param_count(num4));
			num3++;
			if (num3 > 80)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiGsView()
	{
		nint num = ClassAny("", "LocalGameStateView");
		if (num == IntPtr.Zero)
		{
			return "gsview: 没有 LocalGameStateView 类";
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "gsview: 没有实例";
		}
		StringBuilder stringBuilder = new StringBuilder("gsview fields");
		AppendAllFieldsWide(stringBuilder, array[0], 90);
		return stringBuilder.ToString();
	}

	private static string UiGsProbe()
	{
		StringBuilder stringBuilder = new StringBuilder("gsprobe");
		nint num = ClassAny("", "GameStateDriver");
		nint num2 = ClassAny("", "LocalGameStateView");
		string[] array = new string[5]
		{
			Environment.NewLine,
			" classes driver=",
			null,
			null,
			null
		};
		nint num3 = num;
		array[2] = ((IntPtr)num3).ToString("X");
		array[3] = " view=";
		num3 = num2;
		array[4] = ((IntPtr)num3).ToString("X");
		stringBuilder.Append(string.Concat(array));
		if (num != IntPtr.Zero)
		{
			nint[] array2 = FindAllOf(num);
			stringBuilder.Append(Environment.NewLine + " GameStateDriver 组件数=" + array2.Length);
			int num4 = 0;
			nint[] array3 = array2;
			foreach (nint comp in array3)
			{
				num4++;
				stringBuilder.Append(Environment.NewLine + "  #" + num4 + " " + (SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(comp)) ?? "?"));
				if (num4 == 1)
				{
					AppendFieldsAll(stringBuilder, comp, 18);
				}
			}
		}
		if (num2 != IntPtr.Zero)
		{
			nint[] array4 = FindAllOf(num2);
			stringBuilder.Append(Environment.NewLine + " LocalGameStateView 组件数=" + array4.Length);
			int num5 = 0;
			nint[] array3 = array4;
			foreach (nint comp2 in array3)
			{
				num5++;
				stringBuilder.Append(Environment.NewLine + "  #" + num5 + " " + (SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(comp2)) ?? "?"));
				if (num5 == 1)
				{
					AppendFieldsAll(stringBuilder, comp2, 30);
				}
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiAllButtons()
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		List<string> list = new List<string>();
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		for (int i = 0; i < array.Length; i++)
		{
			nint goOf = getGoOf(array[i]);
			string text = SafeName(getName, goOf) ?? "";
			if (text.Length == 0)
			{
				continue;
			}
			nint num2 = il2cpp_runtime_invoke(m, goOf, new nint[1] { num }, out var exc);
			if (!Ok(num2))
			{
				continue;
			}
			int num3 = I(num2, 12);
			string text2 = null;
			for (int j = 0; j < num3; j++)
			{
				exc = num2;
				nint num4 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
				if (Ok(num4))
				{
					string text3 = SafeClassName(RP(num4)) ?? "";
					if (text3 == "MCButton")
					{
						text2 = "MC";
						break;
					}
					if (text3 == "MeshButton")
					{
						text2 = "Mesh";
					}
				}
			}
			if (text2 != null && !HiddenGo(goOf))
			{
				string item = text2 + " " + text;
				if (!list.Contains(item))
				{
					list.Add(item);
				}
				if (list.Count >= 120)
				{
					break;
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder("allbuttons " + list.Count);
		foreach (string item2 in list)
		{
			stringBuilder.Append(Environment.NewLine + "  " + item2);
		}
		return stringBuilder.ToString();
	}

	private static string UiFoods()
	{
		StringBuilder stringBuilder = new StringBuilder("foods");
		int num = 0;
		foreach (nint item in FoodButtons())
		{
			num++;
			stringBuilder.Append(Environment.NewLine + "  #" + num + " 「" + FoodButtonLabel(item) + "」 hidden=" + HiddenGo(item));
			if (num >= 8)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiClickFoodText(string want)
	{
		StringBuilder stringBuilder = new StringBuilder("clickfoodtext:" + want);
		foreach (nint item in FoodButtons())
		{
			string text = FoodButtonLabel(item);
			if (text.Length == 0 || text.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
			nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
			nint num2 = il2cpp_runtime_invoke(m, item, new nint[1] { num }, out var exc);
			if (!Ok(num2))
			{
				continue;
			}
			int num3 = I(num2, 12);
			for (int i = 0; i < num3; i++)
			{
				exc = num2;
				nint num4 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
				if (!Ok(num4) || SafeClassName(RP(num4)) != "MCButton")
				{
					continue;
				}
				nint num5 = il2cpp_class_get_method_from_name(RP(num4), "OnPointerClick", 1);
				if (num5 != IntPtr.Zero)
				{
					nint exc2 = IntPtr.Zero;
					try
					{
						il2cpp_runtime_invoke(num5, num4, new nint[1] { MakePointerEventData() }, out exc2);
					}
					catch
					{
					}
					exc = exc2;
					return stringBuilder.Append(" -> 「" + text + "」 exc=" + ((IntPtr)exc).ToString("X")).ToString();
				}
			}
		}
		return stringBuilder.Append(" 没找到匹配的食物按钮").ToString();
	}

	private static string UiCompsDeep(string goName)
	{
		nint num = FindGoByName(goName);
		if (!Ok(num))
		{
			return "compsdeep: 没找到 " + goName;
		}
		nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		StringBuilder stringBuilder = new StringBuilder("compsdeep[" + goName + "]");
		try
		{
			nint num4 = ((num2 == IntPtr.Zero) ? IntPtr.Zero : il2cpp_runtime_invoke(num2, num, new nint[2]
			{
				num3,
				BoxInt(1)
			}, out var exc));
			if (Ok(num4))
			{
				int num5 = I(num4, 12);
				int num6 = 0;
				for (int i = 0; i < num5; i++)
				{
					if (num6 >= 30)
					{
						break;
					}
					exc = num4;
					nint num7 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
					if (Ok(num7))
					{
						string text = SafeClassName(RP(num7)) ?? "?";
						string text2 = SafeName(getName, getGoOf(num7)) ?? "?";
						stringBuilder.Append(Environment.NewLine + "  " + text + " @ " + text2);
						num6++;
					}
				}
			}
		}
		catch
		{
		}
		return stringBuilder.ToString();
	}

	private static string UiClickViewDeep(string goName)
	{
		nint num = FindGoByName(goName);
		if (!Ok(num))
		{
			return "clickviewdeep: 没找到 " + goName;
		}
		nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		StringBuilder stringBuilder = new StringBuilder("clickviewdeep:" + goName);
		nint num4 = ((num2 == IntPtr.Zero) ? IntPtr.Zero : il2cpp_runtime_invoke(num2, num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc));
		if (!Ok(num4))
		{
			return stringBuilder.Append(" 枚举失败").ToString();
		}
		int num5 = I(num4, 12);
		for (int i = 0; i < num5; i++)
		{
			exc = num4;
			nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (!Ok(num6))
			{
				continue;
			}
			string text = SafeClassName(RP(num6)) ?? "?";
			if (text.IndexOf("CardView", StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			nint num7 = il2cpp_class_get_method_from_name(RP(num6), "OnPointerClick", 1);
			if (num7 == IntPtr.Zero)
			{
				stringBuilder.Append(Environment.NewLine + "  " + text + " 无方法");
				continue;
			}
			nint exc2 = IntPtr.Zero;
			try
			{
				il2cpp_runtime_invoke(num7, num6, new nint[1] { MakePointerEventData() }, out exc2);
			}
			catch
			{
			}
			string[] array = new string[5]
			{
				Environment.NewLine,
				"  -> ",
				text,
				".OnPointerClick exc=",
				null
			};
			exc = exc2;
			array[4] = ((IntPtr)exc).ToString("X");
			stringBuilder.Append(string.Concat(array));
			if (exc2 == IntPtr.Zero)
			{
				return stringBuilder.ToString();
			}
		}
		return stringBuilder.Append(" 没找到 CardView 组件").ToString();
	}

	private static string UiClickSlot(string goName)
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		StringBuilder stringBuilder = new StringBuilder("clickslot:" + goName);
		int num2 = 0;
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num3 in array)
		{
			string text = SafeName(getName, getGoOf(num3)) ?? "";
			if (text != goName && !text.StartsWith(goName))
			{
				continue;
			}
			num2++;
			nint num4 = num3;
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num4))
				{
					break;
				}
				nint goOf = getGoOf(num4);
				nint num5 = il2cpp_runtime_invoke(m, goOf, new nint[1] { num }, out var exc);
				if (Ok(num5))
				{
					int num6 = I(num5, 12);
					for (int k = 0; k < num6; k++)
					{
						exc = num5;
						nint num7 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + k * 4);
						if (!Ok(num7))
						{
							continue;
						}
						string text2 = SafeClassName(RP(num7)) ?? "?";
						if (text2.IndexOf("CardSlot", StringComparison.OrdinalIgnoreCase) < 0)
						{
							continue;
						}
						string[] array2 = new string[4] { "OnPointerClick", "Select", "Choose", "OnCardChosen" };
						foreach (string text3 in array2)
						{
							nint num8 = il2cpp_class_get_method_from_name(RP(num7), text3, (text3 == "OnPointerClick") ? 1 : 0);
							if (num8 == IntPtr.Zero)
							{
								continue;
							}
							nint exc2 = IntPtr.Zero;
							try
							{
								if (text3 == "OnPointerClick")
								{
									il2cpp_runtime_invoke(num8, num7, new nint[1] { MakePointerEventData() }, out exc2);
								}
								else
								{
									il2cpp_runtime_invoke(num8, num7, null, out exc2);
								}
							}
							catch
							{
								continue;
							}
							string[] array3 = new string[9]
							{
								Environment.NewLine,
								"  -> ",
								text2,
								".",
								text3,
								" exc=",
								null,
								null,
								null
							};
							exc = exc2;
							array3[6] = ((IntPtr)exc).ToString("X");
							array3[7] = " lv=";
							array3[8] = j.ToString();
							stringBuilder.Append(string.Concat(array3));
							if (exc2 == IntPtr.Zero)
							{
								return stringBuilder.ToString();
							}
						}
					}
				}
				num4 = InvokeInstance0(method, num4);
			}
		}
		return stringBuilder.Append(" 命中 " + num2 + " 个,没有可用方法").ToString();
	}

	private static string UiLeanSelect(string goName)
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		StringBuilder stringBuilder = new StringBuilder("leanselect:" + goName);
		int num2 = 0;
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint comp in array)
		{
			string text = SafeName(getName, getGoOf(comp)) ?? "";
			if (text != goName && !text.StartsWith(goName))
			{
				continue;
			}
			num2++;
			nint goOf = getGoOf(comp);
			nint num3 = il2cpp_runtime_invoke(m, goOf, new nint[1] { num }, out var exc);
			if (!Ok(num3))
			{
				continue;
			}
			int num4 = I(num3, 12);
			for (int j = 0; j < num4; j++)
			{
				exc = num3;
				nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
				if (!Ok(num5))
				{
					continue;
				}
				string text2 = SafeClassName(RP(num5)) ?? "?";
				if (!text2.StartsWith("LeanSelectable"))
				{
					continue;
				}
				string[] array2 = new string[3] { "Select", "OnPointerClick", "OnPointerDown" };
				foreach (string text3 in array2)
				{
					nint num6 = il2cpp_class_get_method_from_name(RP(num5), text3, 0);
					if (num6 != IntPtr.Zero)
					{
						nint exc2 = IntPtr.Zero;
						try
						{
							il2cpp_runtime_invoke(num6, num5, null, out exc2);
						}
						catch
						{
							continue;
						}
						string[] array3 = new string[7]
						{
							Environment.NewLine,
							"  -> ",
							text2,
							".",
							text3,
							" exc=",
							null
						};
						exc = exc2;
						array3[6] = ((IntPtr)exc).ToString("X");
						stringBuilder.Append(string.Concat(array3));
						if (exc2 == IntPtr.Zero)
						{
							return stringBuilder.ToString();
						}
					}
				}
			}
		}
		return stringBuilder.Append(" 命中实例 " + num2 + ",没成功").ToString();
	}

	private static string UiSetToggle(string arg)
	{
		int num = arg.LastIndexOf('=');
		if (num <= 0)
		{
			return "settoggle: 用 GoName=1";
		}
		string text = arg.Substring(0, num).Trim();
		bool flag = arg.Substring(num + 1).Trim() != "0";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint k = ClassAny("UnityEngine.UI", "Toggle");
		StringBuilder stringBuilder = new StringBuilder("settoggle:" + text + "=" + (int)(flag ? 1 : 0));
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num3 in array)
		{
			string text2 = SafeName(getName, getGoOf(num3)) ?? "";
			if (text2 != text && !text2.StartsWith(text))
			{
				continue;
			}
			nint goOf = getGoOf2(num3);
			nint num4 = il2cpp_runtime_invoke(m, goOf, new nint[1] { num2 }, out var exc);
			if (!Ok(num4))
			{
				continue;
			}
			int num5 = I(num4, 12);
			for (int j = 0; j < num5; j++)
			{
				exc = num4;
				nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
				if (Ok(num6) && !(SafeClassName(RP(num6)) != "Toggle"))
				{
					nint num7 = il2cpp_class_get_method_from_name(k, "set_isOn", 1);
					if (num7 == IntPtr.Zero)
					{
						return stringBuilder.Append(" set_isOn 未找到").ToString();
					}
					il2cpp_runtime_invoke(num7, num6, new nint[1] { BoxInt(flag ? 1 : 0) }, out var exc2);
					exc = exc2;
					return stringBuilder.Append(" -> Toggle.set_isOn exc=" + ((IntPtr)exc).ToString("X")).ToString();
				}
			}
		}
		return stringBuilder.Append(" 没找到 GO").ToString();
	}

	private static string UiClickFood(string icon)
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		StringBuilder stringBuilder = new StringBuilder("clickfood:" + icon);
		int num2 = 0;
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint tr in array)
		{
			if (SafeName(getName, getGoOf2(tr)) != "FoodButton")
			{
				continue;
			}
			num2++;
			if (!ChildNamesContain(tr, icon, 3))
			{
				continue;
			}
			nint goOf = getGoOf2(tr);
			nint num3 = il2cpp_runtime_invoke(m, goOf, new nint[1] { num }, out var exc);
			if (!Ok(num3))
			{
				continue;
			}
			int num4 = I(num3, 12);
			for (int j = 0; j < num4; j++)
			{
				exc = num3;
				nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
				if (!Ok(num5))
				{
					continue;
				}
				string text = SafeClassName(RP(num5)) ?? "?";
				string[] array2 = new string[5] { "OnPointerClick", "Click", "OnClick", "OnSubmit", "Press" };
				foreach (string text2 in array2)
				{
					nint num6 = il2cpp_class_get_method_from_name(RP(num5), text2, (text2 == "OnPointerClick") ? 1 : 0);
					if (num6 == IntPtr.Zero)
					{
						continue;
					}
					nint exc2 = IntPtr.Zero;
					try
					{
						if (text2 == "OnPointerClick")
						{
							il2cpp_runtime_invoke(num6, num5, new nint[1] { MakePointerEventData() }, out exc2);
						}
						else
						{
							il2cpp_runtime_invoke(num6, num5, null, out exc2);
						}
					}
					catch
					{
						continue;
					}
					string[] array3 = new string[7]
					{
						Environment.NewLine,
						"  -> ",
						text,
						".",
						text2,
						" exc=",
						null
					};
					exc = exc2;
					array3[6] = ((IntPtr)exc).ToString("X");
					stringBuilder.Append(string.Concat(array3));
					if (exc2 == IntPtr.Zero)
					{
						return stringBuilder.ToString();
					}
				}
			}
		}
		return stringBuilder.Append(" 匹配失败（FoodButton 实例数 " + num2 + "）").ToString();
	}

	private static string UiSlots()
	{
		StringBuilder stringBuilder = new StringBuilder("slots");
		nint num = ClassAny("", "CardSlot");
		if (num == IntPtr.Zero)
		{
			return "slots: 没找到 CardSlot";
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint num3 in array)
		{
			nint num4 = FP(num3, "_card");
			string text = "null";
			if (Ok(num4))
			{
				text = SafeName(getName, getGoOf(num4)) ?? "?";
				if (text.EndsWith("(Clone)"))
				{
					text = text.Substring(0, text.Length - 7);
				}
			}
			num2++;
			stringBuilder.Append(Environment.NewLine + " 槽" + num2 + " go=" + (SafeName(getName, getGoOf(num3)) ?? "?") + " hidden=" + HiddenByCanvas(num3) + " card=" + text);
			if (num2 >= 10)
			{
				break;
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 没有 CardSlot");
		}
		return stringBuilder.ToString();
	}

	private static string UiHand()
	{
		StringBuilder stringBuilder = new StringBuilder("hand");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int num = 0;
		int num2 = 0;
		nint num3 = ClassAny("", "BirdCardView");
		if (num3 != IntPtr.Zero)
		{
			nint[] array = FindAllOf(num3);
			foreach (nint num4 in array)
			{
				if (GoActive(num4) && AncestorNameContains(InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), num4), "StartingBirdCardsChoice", 6))
				{
					string text = SafeName(getName, getGoOf(num4)) ?? "";
					if (text.EndsWith("(Clone)"))
					{
						text = text.Substring(0, text.Length - 7);
					}
					int num5 = text.LastIndexOf('_');
					int result = -1;
					if (num5 > 0)
					{
						int.TryParse(text.Substring(num5 + 1), out result);
					}
					string text2 = ((num5 > 0) ? text.Substring(0, num5) : text);
					string text3 = ((result >= 0) ? BirdZh(result) : null);
					num++;
					stringBuilder.Append(Environment.NewLine + " 鸟" + num + " " + (text3 ?? text2) + " | " + text2 + " | id=" + result);
					if (num >= 12)
					{
						break;
					}
				}
			}
		}
		nint num6 = ClassAny("", "BonusCardView");
		if (num6 != IntPtr.Zero)
		{
			nint[] array = FindAllOf(num6);
			foreach (nint num7 in array)
			{
				if (GoActive(num7))
				{
					string text4 = SafeName(getName, getGoOf(num7)) ?? "";
					if (text4.EndsWith("(Clone)"))
					{
						text4 = text4.Substring(0, text4.Length - 7);
					}
					string text5 = "?";
					if (FieldOff(RP(num7), "ID", out var off))
					{
						text5 = I(num7, off).ToString();
					}
					num2++;
					stringBuilder.Append(Environment.NewLine + " 奖励" + num2 + " " + text4 + " | ID=" + text5);
					if (num2 >= 8)
					{
						break;
					}
				}
			}
		}
		stringBuilder.Insert(0, "hand 鸟=" + num + " 奖励=" + num2);
		return stringBuilder.ToString();
	}

	private static string UiCardInfo()
	{
		StringBuilder stringBuilder = new StringBuilder("cardinfo");
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return "cardinfo: 没找到 BirdCardView";
		}
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint comp in array)
		{
			num2++;
			string text = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(comp));
			stringBuilder.Append(Environment.NewLine + "#" + num2 + " " + text + " active=" + GoActive(comp));
			AppendFieldsAll(stringBuilder, comp, 22);
			if (num2 >= 6)
			{
				break;
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 没有 BirdCardView");
		}
		return stringBuilder.ToString();
	}

	private static string UiCards(string arg)
	{
		string text = (arg ?? "").Trim();
		if (text.Length == 0)
		{
			text = "CardChoice";
		}
		nint num = ClassAny("", text);
		if (num == IntPtr.Zero)
		{
			return "cards: 没找到 " + text;
		}
		StringBuilder stringBuilder = new StringBuilder("cards[" + text + "]");
		bool flag = FieldOff(num, "IsPresenting", out var off);
		bool flag2 = FieldOff(num, "Slots", out var off2);
		if (!flag2)
		{
			FieldOff(num, "_slots", out off2);
		}
		if (!flag2)
		{
			return "cards: Slots 字段没找到";
		}
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint obj in array)
		{
			if (flag && I(obj, off) == 0)
			{
				continue;
			}
			num2++;
			List<nint> list = Objs(P(obj, off2));
			stringBuilder.Append(Environment.NewLine + "CardChoice #" + num2 + " slots=" + list.Count);
			int num3 = 0;
			foreach (nint item in list)
			{
				num3++;
				nint num4 = FP(item, "_card");
				stringBuilder.Append(Environment.NewLine + " 槽" + num3 + " card=" + (Ok(num4) ? (SafeClassName(RP(num4)) ?? "?") : "null"));
				if (Ok(num4))
				{
					AppendFieldsAll(stringBuilder, num4, 14);
				}
				if (num3 >= 6)
				{
					break;
				}
			}
			if (num2 >= 2)
			{
				break;
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 当前没有 IsPresenting 的 CardChoice");
		}
		return stringBuilder.ToString();
	}

	private static string UiButtons2(string rootName)
	{
		nint cls = ClassAny("UnityEngine", "Transform");
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_activeInHierarchy", 0);
		List<string> list = new List<string>();
		nint[] array = FindAllOf(cls);
		foreach (nint obj in array)
		{
			nint obj2 = InvokeInstance0(method, obj);
			if (SafeName(getName, obj2) != rootName)
			{
				continue;
			}
			try
			{
				nint num3 = il2cpp_runtime_invoke(m, obj2, new nint[2]
				{
					num,
					BoxInt(1)
				}, out var exc);
				if (!Ok(num3))
				{
					return "btns2: 枚举失败";
				}
				int num4 = I(num3, 12);
				for (int j = 0; j < num4; j++)
				{
					exc = num3;
					nint num5 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
					if (Ok(num5) && !(SafeClassName(RP(num5)) != "MCButton"))
					{
						nint obj3 = InvokeInstance0(method, num5);
						string item = SafeName(getName, obj3) + ((num2 != IntPtr.Zero && InvokeBool(num2, obj3)) ? " [ON]" : " [off]");
						if (!list.Contains(item))
						{
							list.Add(item);
						}
					}
				}
			}
			catch
			{
			}
			break;
		}
		StringBuilder stringBuilder = new StringBuilder("btns2[" + rootName + "] " + list.Count);
		foreach (string item2 in list)
		{
			stringBuilder.Append(Environment.NewLine + "  · " + item2);
		}
		return stringBuilder.ToString();
	}

	private static string UiButtons(string rootName)
	{
		nint cls = ClassAny("UnityEngine", "Transform");
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		if (num == IntPtr.Zero)
		{
			num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 1);
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint num3 = IntPtr.Zero;
		nint[] array = FindAllOf(cls);
		foreach (nint obj in array)
		{
			nint num4 = InvokeInstance0(method, obj);
			if (SafeName(getName, num4) == rootName)
			{
				num3 = num4;
				break;
			}
		}
		if (!Ok(num3))
		{
			return "btns: 没找到 " + rootName;
		}
		List<string> list = new List<string>();
		try
		{
			nint[] args = ((il2cpp_method_get_param_count(num) == 2) ? new nint[2]
			{
				num2,
				BoxInt(1)
			} : new nint[1] { num2 });
			nint num5 = il2cpp_runtime_invoke(num, num3, args, out var exc);
			if (Ok(num5))
			{
				int num6 = I(num5, 12);
				for (int j = 0; j < num6; j++)
				{
					exc = num5;
					nint num7 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
					if (Ok(num7) && !((SafeClassName(RP(num7)) ?? "?") != "MCButton"))
					{
						nint obj2 = InvokeInstance0(method, num7);
						string item = SafeName(getName, obj2);
						if (!list.Contains(item))
						{
							list.Add(item);
						}
					}
				}
			}
		}
		catch
		{
		}
		StringBuilder stringBuilder = new StringBuilder("btns[" + rootName + "] " + list.Count);
		foreach (string item2 in list)
		{
			stringBuilder.Append(Environment.NewLine + "  · " + item2);
		}
		return stringBuilder.ToString();
	}

	private static string UiTap()
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int num = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint comp in array)
		{
			if (!(SafeName(getName, getGoOf(comp)) != "TapText") && GoActive(comp) && !HiddenByCanvas(comp))
			{
				num++;
			}
		}
		if (num == 0)
		{
			return "tap: 当前没有 TapText 遮罩,跳过";
		}
		bool flag = ClickAtCursor();
		Thread.Sleep(350);
		int num2 = 0;
		array = FindAllOf(C_TmpUI);
		foreach (nint num3 in array)
		{
			InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), num3);
			if (GoActive(num3) && !(SafeName(getName, getGoOf(num3)) != "TapText") && !HiddenByCanvas(num3))
			{
				num2++;
			}
		}
		return "tap: 遮罩前 " + num + " 后 " + num2 + " 点击" + (flag ? "成功" : "失败") + ((num2 == 0) ? " 已关闭" : " 仍在");
	}

	private static string UiDismiss()
	{
		StringBuilder stringBuilder = new StringBuilder("dismiss:");
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint num2 = MakePointerEventData();
		int num3 = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num4 in array)
		{
			nint goOf = getGoOf(num4);
			if (SafeName(getName, goOf) != "TapText" || !GoActive(num4))
			{
				continue;
			}
			num3++;
			nint num5 = InvokeInstance0(method, num4);
			for (int j = 0; j < 5; j++)
			{
				if (!Ok(num5))
				{
					break;
				}
				nint obj = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0), num5);
				nint num6 = il2cpp_runtime_invoke(m, obj, new nint[1] { num }, out var exc);
				if (Ok(num6))
				{
					int num7 = I(num6, 12);
					for (int k = 0; k < num7; k++)
					{
						exc = num6;
						nint num8 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + k * 4);
						if (!Ok(num8))
						{
							continue;
						}
						nint num9 = il2cpp_class_get_method_from_name(RP(num8), "OnPointerClick", 1);
						if (num9 != IntPtr.Zero)
						{
							nint exc2 = IntPtr.Zero;
							try
							{
								il2cpp_runtime_invoke(num9, num8, new nint[1] { num2 }, out exc2);
							}
							catch
							{
								continue;
							}
							string[] array2 = new string[7]
							{
								Environment.NewLine,
								"  -> TapText 父级 ",
								SafeClassName(RP(num8)) ?? "?",
								".OnPointerClick exc=",
								null,
								null,
								null
							};
							exc = exc2;
							array2[4] = ((IntPtr)exc).ToString("X");
							array2[5] = " lv=";
							array2[6] = j.ToString();
							stringBuilder.Append(string.Concat(array2));
							if (exc2 == IntPtr.Zero)
							{
								return stringBuilder.ToString();
							}
						}
					}
				}
				num5 = InvokeInstance0(method2, num5);
			}
		}
		string[] array3 = new string[5] { "NEXTMENU", "AnywhereButton", "PopupBlocker", "OverlayButton", "SkipButton" };
		foreach (string text in array3)
		{
			if (UiClickGo(text).Contains("exc=0"))
			{
				stringBuilder.Append(Environment.NewLine + "  -> 兜底点击 " + text);
				return stringBuilder.ToString();
			}
		}
		return stringBuilder.Append(" 没有 TapText 弹窗（找到 " + num3 + " 个）").ToString();
	}

	private static string UiClassFields(string name)
	{
		nint num = ClassAny("", name);
		if (num == IntPtr.Zero)
		{
			return "classfields: 没找到类 " + name;
		}
		nint[] array = FindAllOf(num);
		StringBuilder stringBuilder = new StringBuilder("classfields[" + name + "] " + array.Length);
		int num2 = 0;
		nint[] array2 = array;
		foreach (nint comp in array2)
		{
			num2++;
			stringBuilder.Append(Environment.NewLine + "#" + num2);
			AppendFields(stringBuilder, comp);
			if (num2 >= 6)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiPanels()
	{
		nint num = ClassAny("", "CustomGamePlayer_Panel");
		if (num == IntPtr.Zero)
		{
			return "panels: 类未找到";
		}
		nint[] array = FindAllOf(num);
		StringBuilder stringBuilder = new StringBuilder("panels " + array.Length);
		int num2 = 0;
		nint[] array2 = array;
		foreach (nint num3 in array2)
		{
			num2++;
			stringBuilder.Append(Environment.NewLine + "#" + num2 + " " + (SafeClassName(RP(num3)) ?? "?"));
			AppendFields(stringBuilder, num3);
			if (num2 >= 8)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiClickNext()
	{
		string[] array = new string[7] { "NEXTMENU", "NextArrow", "NextPageButton", "NextButton", "ContinueButton", "ButtonConfirm", "Next" };
		StringBuilder stringBuilder = new StringBuilder("next:");
		string[] array2 = array;
		foreach (string text in array2)
		{
			string text2 = UiClickGo(text);
			if (text2.Contains("-> ") && !text2.Contains("没找到"))
			{
				stringBuilder.Append(" " + text + " ok");
				return stringBuilder.ToString();
			}
		}
		return stringBuilder.ToString() + " 全部候选都没点到";
	}

	private static string UiTree(string rootName)
	{
		nint num = ClassAny("UnityEngine", "Transform");
		il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint getGo = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint getChild = il2cpp_class_get_method_from_name(num, "GetChild", 1);
		nint getCount = il2cpp_class_get_method_from_name(num, "get_childCount", 0);
		nint getComps = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint typeMbe = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint num2 = IntPtr.Zero;
		nint[] array = FindAllOf(num);
		foreach (nint num3 in array)
		{
			nint obj = InvokeInstance0(getGo, num3);
			if (SafeName(getName, obj) == rootName && GoActive(num3))
			{
				num2 = num3;
				break;
			}
		}
		if (!Ok(num2))
		{
			return "tree: 没找到 " + rootName;
		}
		StringBuilder sb = new StringBuilder("tree:" + rootName);
		int lines = 0;
		Walk(num2, 0);
		return sb.ToString();
		void Walk(nint tr, int depth)
		{
			if (depth <= 4 && lines <= 120)
			{
				nint obj2 = InvokeInstance0(getGo, tr);
				string text = SafeName(getName, obj2);
				string text2 = "";
				try
				{
					nint num4 = il2cpp_runtime_invoke(getComps, obj2, new nint[1] { typeMbe }, out var exc);
					if (Ok(num4))
					{
						int num5 = I(num4, 12);
						for (int j = 0; j < num5 && j < 8; j++)
						{
							exc = num4;
							nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
							if (Ok(num6))
							{
								text2 = text2 + (SafeClassName(RP(num6)) ?? "?") + ",";
							}
						}
					}
				}
				catch
				{
				}
				bool flag = text2.Contains("MCButton");
				sb.Append(Environment.NewLine + new string(' ', depth * 2) + (flag ? "* " : "  ") + text + "  [" + text2.TrimEnd(',') + "]");
				lines++;
				int num7 = 0;
				if (getCount != IntPtr.Zero)
				{
					nint num8 = InvokeInstance0(getCount, tr);
					long num9;
					if (num8 == IntPtr.Zero)
					{
						num9 = 0L;
					}
					else
					{
						nint exc = num8;
						if (((IntPtr)exc).ToInt64() >= 65536)
						{
							exc = num8;
							num9 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 8);
						}
						else
						{
							exc = num8;
							num9 = ((IntPtr)exc).ToInt64();
						}
					}
					num7 = (int)num9;
				}
				for (int k = 0; k < num7; k++)
				{
					nint num10 = Invoke1(getChild, tr, BoxInt(k));
					if (Ok(num10))
					{
						Walk(num10, depth + 1);
					}
				}
			}
		}
	}

	private static string UiGameObjects(string scope)
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint method3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		List<string> list = new List<string>();
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint obj in array)
		{
			nint num2 = InvokeInstance0(method, obj);
			if (!InScope(num2, scope))
			{
				continue;
			}
			nint num3 = num2;
			for (int j = 0; j < 5; j++)
			{
				if (!Ok(num3))
				{
					break;
				}
				nint obj2 = InvokeInstance0(method2, num3);
				string text = SafeName(getName, obj2);
				bool flag = false;
				bool flag2 = false;
				try
				{
					nint num4 = il2cpp_runtime_invoke(m, obj2, new nint[1] { num }, out var exc);
					if (Ok(num4))
					{
						int num5 = I(num4, 12);
						for (int k = 0; k < num5; k++)
						{
							exc = num4;
							nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + k * 4);
							if (Ok(num6))
							{
								string text2 = SafeClassName(RP(num6)) ?? "";
								if (text2 == "MCButton")
								{
									flag = true;
								}
								if (text2 == "Image")
								{
									flag2 = true;
								}
							}
						}
					}
				}
				catch
				{
				}
				string item = text + (flag ? " [Btn]" : "") + (flag2 ? " [Img]" : "");
				if (!list.Contains(item))
				{
					list.Add(item);
				}
				num3 = InvokeInstance0(method3, num3);
			}
		}
		StringBuilder stringBuilder = new StringBuilder("gos[" + scope + "] " + list.Count);
		foreach (string item2 in list)
		{
			stringBuilder.Append(Environment.NewLine + "  · " + item2);
		}
		return stringBuilder.ToString();
	}

	private static string UiFields(string scope)
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var _))
		{
			return "fields: no TMP";
		}
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		List<int> list = new List<int>();
		StringBuilder stringBuilder = new StringBuilder("fields[" + scope + "]");
		int num2 = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint obj in array)
		{
			nint num3 = InvokeInstance0(method, obj);
			if (!InScope(num3, scope))
			{
				continue;
			}
			for (int i = 0; i < 4; i++)
			{
				if (!Ok(num3))
				{
					break;
				}
				nint obj2 = InvokeInstance0(method2, num3);
				nint num4 = il2cpp_runtime_invoke(m, obj2, new nint[1] { num }, out var exc);
				if (Ok(num4))
				{
					int num5 = I(num4, 12);
					for (int j = 0; j < num5; j++)
					{
						exc = num4;
						nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
						if (!Ok(num6))
						{
							continue;
						}
						exc = num6;
						if (!list.Contains(((IntPtr)exc).ToInt32()))
						{
							exc = num6;
							list.Add(((IntPtr)exc).ToInt32());
							num2++;
							if (num2 > 24)
							{
								break;
							}
							AppendFields(stringBuilder, num6);
						}
					}
				}
				num3 = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0), num3);
			}
			if (num2 > 24)
			{
				break;
			}
		}
		return stringBuilder.ToString();
	}

	private static string UiSetScale(string arg)
	{
		if (!float.TryParse(arg, out var result))
		{
			return "uiscale: 参数要数字";
		}
		nint num = ClassAny("UnityEngine", "Canvas");
		nint num2 = il2cpp_class_get_method_from_name(num, "set_scaleFactor", 1);
		if (num2 == IntPtr.Zero)
		{
			return "uiscale: set_scaleFactor 未找到";
		}
		int num3 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint obj in array)
		{
			il2cpp_runtime_invoke(num2, obj, new nint[1] { BoxFloat(result) }, out var exc);
			if (exc == IntPtr.Zero)
			{
				num3++;
			}
		}
		return "uiscale " + result + " 生效 " + num3 + " 个 Canvas";
	}

	private static string UiSetRes(string arg)
	{
		try
		{
			string[] array = arg.ToLowerInvariant().Split('x');
			int v = int.Parse(array[0]);
			int v2 = int.Parse(array[1]);
			nint num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Screen"), "SetResolution", 3);
			if (num == IntPtr.Zero)
			{
				return "res: SetResolution/3 未找到";
			}
			il2cpp_runtime_invoke(num, IntPtr.Zero, new nint[3]
			{
				BoxInt(v),
				BoxInt(v2),
				BoxInt(0)
			}, out var exc);
			string[] array2 = new string[6]
			{
				"res -> ",
				v.ToString(),
				"x",
				v2.ToString(),
				" exc=",
				null
			};
			nint num2 = exc;
			array2[5] = ((IntPtr)num2).ToString("X");
			return string.Concat(array2);
		}
		catch (Exception ex)
		{
			return "res fail " + ex.Message;
		}
	}

	private static string UiChain(string want)
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "chain: no TMP";
		}
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		StringBuilder stringBuilder = new StringBuilder("chain:" + want);
		int num = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num2 in array)
		{
			string text = null;
			try
			{
				text = Str(P(num2, off));
			}
			catch
			{
			}
			if (text == null || text.Trim() != want || !GoActive(num2))
			{
				continue;
			}
			num++;
			if (num > 4)
			{
				break;
			}
			stringBuilder.Append(Environment.NewLine + "★ " + text);
			nint num3 = InvokeInstance0(method, num2);
			for (int j = 0; j < 8; j++)
			{
				if (!Ok(num3))
				{
					break;
				}
				nint obj2 = InvokeInstance0(method2, num3);
				string text2 = SafeName(getName, obj2);
				stringBuilder.Append(Environment.NewLine + "   " + new string(' ', j) + "└ " + text2);
				num3 = InvokeInstance0(method3, num3);
			}
		}
		if (num == 0)
		{
			stringBuilder.Append(" -> 无匹配");
		}
		return stringBuilder.ToString();
	}

	private static string UiList(string scope)
	{
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "list: no TMP";
		}
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		List<string> list = new List<string>();
		int num = 0;
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num2 in array)
		{
			num++;
			if (!GoActive(num2))
			{
				continue;
			}
			string text = null;
			try
			{
				text = Str(P(num2, off));
			}
			catch
			{
			}
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			text = text.Trim();
			if (text.Length == 0 || text.Length > 60)
			{
				continue;
			}
			nint tr = InvokeInstance0(method, num2);
			if (scope.Length <= 0 || InScope(tr, scope))
			{
				if (!list.Contains(text))
				{
					list.Add(text);
				}
				if (list.Count >= 150)
				{
					break;
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder("list[" + ((scope.Length == 0) ? "*" : scope) + "] " + list.Count + "/" + num);
		foreach (string item in list)
		{
			stringBuilder.Append(Environment.NewLine + "  · " + item);
		}
		return stringBuilder.ToString();
	}

	private static string UiTexts()
	{
		UiScreenSize();
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "texts: no TMP";
		}
		if (C_Tmp == IntPtr.Zero)
		{
			C_Tmp = C_TmpUI;
		}
		List<string> list = new List<string>();
		List<int> sx = new List<int>();
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num in array)
		{
			string text = null;
			try
			{
				text = Str(P(num, off));
			}
			catch
			{
			}
			if (!string.IsNullOrEmpty(text))
			{
				text = text.Trim();
				if (text.Length != 0 && text.Length <= 40 && GoActive(num) && TryPos(num, out var px, out var py) && px >= 0 && py >= 0 && px <= _scrW && py <= _scrH)
				{
					list.Add("(" + px + "," + py + ") [" + VisFlags(num) + "] " + text);
					sx.Add(py * 10000 + px);
				}
			}
		}
		List<int> list2 = new List<int>();
		for (int j = 0; j < list.Count; j++)
		{
			list2.Add(j);
		}
		list2.Sort((int a, int b) => sx[a].CompareTo(sx[b]));
		StringBuilder stringBuilder = new StringBuilder("texts " + list.Count + " @ " + _scrW + "x" + _scrH);
		foreach (int item in list2)
		{
			stringBuilder.Append(Environment.NewLine + "  " + list[item]);
		}
		return stringBuilder.ToString();
	}

	// ============================================================================================
	// 命令分发器：command 工具 / McpHost.Game(...) / FlowQueue 都从这里进出。
	// 格式 "<命令>:<参数>",命令名大小写不敏感。命令分四类（改动时按类归位,别再往里塞一次性调试代码）: 
	// ① 只读查询：state / l1 / hand / now / turn / quota / scores / allbuttons / classes: / meths: /
	// inst: / classfields: / gos: / clickgo: / tr: / wins …（McpHost 白名单放行的就是这些）
	// ② 界面点击：accept / acceptfast / next / clickgo: / clickview: / submit / turnstart …
	// ③ 动作流程：draft_bonus_pick / draftcard: / playcard / gainfood / ability:* / settle …
	// ④ 开局设置：seat_set: / seatset / mainmenu / cfg* / ui_settings …
	// 约定: 工具（MCP）只调 ①②③ 里带语义的命令,绝不再新增"按屏幕比例盲点"的探测命令。
	// ============================================================================================
	private static void UiExec(string raw)
	{
		string text = raw.Trim();
		if (text.Length == 0)
		{
			return;
		}
		int num = text.IndexOf(':');
		string text2 = ((num < 0) ? text : text.Substring(0, num)).ToLowerInvariant();
		string text3 = ((num < 0) ? "" : text.Substring(num + 1).Trim());
		switch (text2)
		{
		case "dump":
			UiAppend(UiDump());
			break;
		case "texts":
			UiAppend(UiTexts());
			break;
		case "list":
			UiAppend(UiList(text3));
			break;
		case "chain":
			UiAppend(UiChain(text3));
			break;
		case "res":
			UiAppend(UiSetRes(text3));
			break;
		case "uiscale":
			UiAppend(UiSetScale(text3));
			break;
		case "sprites":
			UiAppend(UiSprites(text3));
			break;
		case "fields":
			UiAppend(UiFields(text3));
			break;
		case "gos":
			UiAppend(UiGameObjects(text3));
			break;
		case "clickgo":
			UiAppend(UiClickGo(text3));
			break;
		case "tree":
			UiAppend(UiTree(text3));
			break;
		case "btns":
			UiAppend(UiButtons(text3));
			break;
		case "sleep":
		{
			int.TryParse(text3, out var result2);
			if (result2 > 0)
			{
				UiNext = DateTime.UtcNow.AddMilliseconds(result2);
			}
			break;
		}
		case "seat":
			UiSeat(text3);
			break;
		case "panels":
			UiAppend(UiPanels());
			break;
		case "twostep":
			UiAppend(UiTwoStep());
			break;
		case "window":
			UiAppend(UiWindow());
			break;
		case "decprobe":
			UiAppend(Ok(CurrentDecision()) ? UiDecProbe2() : UiDecProbe());
			break;
		case "base":
			UiAppend(UiBase(text3));
			break;
		case "classfields":
			UiAppend(UiClassFields(text3));
			break;
		case "wins":
			UiAppend(UiWindows(text3));
			break;
		case "next":
			UiAppend(UiClickNext());
			break;
		case "seatstate":
			UiAppend(UiSeatState());
			break;
		case "btns2":
			UiAppend(UiButtons2(text3));
			break;
		case "seaticons":
			UiAppend(UiSeatIcons());
			break;
		case "cards":
			UiAppend(UiCards(text3));
			break;
		case "cardinfo":
			UiAppend(UiCardInfo());
			break;
		case "hand":
			UiAppend(UiHand());
			break;
		case "slots":
			UiAppend(UiSlots());
			break;
		case "children":
			UiAppend(UiChildren(text3));
			break;
		case "clickfood":
			UiAppend(UiClickFood(text3));
			break;
		case "clickview":
			UiAppend(UiClickView(text3));
			break;
		case "settoggle":
			UiAppend(UiSetToggle(text3));
			break;
		case "leanselect":
			UiAppend(UiLeanSelect(text3));
			break;
		case "clickslot":
			UiAppend(UiClickSlot(text3));
			break;
		case "compsdeep":
			UiAppend(UiCompsDeep(text3));
			break;
		case "clickviewdeep":
			UiAppend(UiClickViewDeep(text3));
			break;
		case "shot":
			UiAppend(UiShot(text3));
			break;
		case "feeder":
			UiAppend(UiFeeder());
			break;
		case "dec":
			UiAppend(UiDecCall(text3));
			break;
		case "dec1":
			UiAppend(UiDecCall1(text3));
			break;
		case "act":
			UiAppend(UiAct(text3));
			break;
		case "cbtn":
			UiAppend(UiClickButtonComp(text3));
			break;
		case "dectoggles":
			UiAppend(UiDecToggles());
			break;
		case "pickfood":
			UiAppend(UiPickFood(text3));
			break;
		case "foodcount":
			UiAppend(UiFoodCount());
			break;
		case "allbuttons":
			UiAppend(UiAllButtons());
			break;
		case "gsprobe":
			UiAppend(UiGsProbe());
			break;
		case "gsview":
			UiAppend(UiGsView());
			break;
		case "methods2":
			UiAppend(UiMethods2(text3));
			break;
		case "gs":
			UiAppend(UiGs());
			break;
		case "gsfind":
			UiAppend(UiGsFind());
			break;
		case "gstatic":
			UiAppend(UiGStatic(text3));
			break;
		case "pfields":
			UiAppend(UiPFields());
			break;
		case "pdump":
			UiAppend(UiPDump());
			break;
		case "plists":
			UiAppend(UiPLists());
			break;
		case "sig":
			UiAppend(UiSig(text3));
			break;
		case "finddriver":
			UiAppend(UiFindDriverCmd());
			break;
		case "pickstart":
			UiAppend(UiPickStart(text3));
			break;
		case "dfields":
			UiAppend(UiDFields());
			break;
		case "objs":
			UiAppend(UiObjs(text3));
			break;
		case "refof":
			UiAppend(UiRefOf(text3));
			break;
		case "gfields":
			UiAppend(UiGFields());
			break;
		case "scandrv":
			UiAppend(UiScanDriverRef());
			break;
		case "foodpick":
			UiAppend(UiFoodPick(text3));
			break;
		case "foodonly":
			UiAppend(UiFoodOnly(text3));
			break;
		case "birdcards":
			UiAppend(UiBirdCards());
			break;
		case "decstate":
			UiAppend(UiDecState());
			break;
		case "dmap":
			UiAppend(UiDMap());
			break;
		case "dsnap":
			UiDSnap();
			break;
		case "ddiff":
			UiAppend(UiDDiff());
			break;
		case "osnap":
			UiAppend(UiOSnap(text3));
			break;
		case "odiff":
			UiAppend(UiODiff(text3));
			break;
		case "osnapgo":
			UiAppend(UiOSnapGo(text3));
			break;
		case "flow":
			UiAppend(UiFlow(text3));
			break;
		case "choices":
			UiAppend(UiChoices());
			break;
		case "scene":
			UiAppend(UiScene());
			break;
		case "page":
			UiAppend(UiPage());
			break;
		case "press":
			UiAppend(UiPress(text3));
			break;
		case "seatbtn":
			UiAppend(UiSeatBtn(text3));
			break;
		case "dlcinfo":
			UiAppend(UiDlcInfo());
			break;
		case "seatinfo":
			UiAppend(UiSeatInfo());
			break;
		case "ctfields":
			UiAppend(UiCtFields(text3));
			break;
		case "seatread":
			UiAppend(UiSeatRead());
			break;
		case "ctoff":
			UiAppend(UiCtOff(text3));
			break;
		case "ptfields":
			UiAppend(UiPtFields(text3));
			break;
		case "panelfields":
			UiAppend(UiPanelFields(text3));
			break;
		case "panelcomps":
			UiAppend(UiPanelComps(text3));
			break;
		case "treedump":
			UiAppend(UiTreeDump(text3));
			break;
		case "draft_bonus_pick":
			UiAppend(UiDraftBonusPick(text3));
			break;
		case "carddump":
			UiAppend(UiCardDump());
			break;
		case "trayinfo":
			UiAppend(UiTrayInfo());
			break;
		case "draftbonus":
			UiAppend(UiDraftBonus());
			break;
		case "draftsummary":
			UiAppend(UiDraftSummary());
			break;
		case "draft_pick":
		case "pick":
			UiAppend(UiPick(text3));
			break;
		case "dec3":
			UiAppend(UiDec3(text3));
			break;
		case "dec2":
			UiAppend(UiDec2(text3));
			break;
		case "dec_test":
			UiAppend(UiDecTest(text3));
			break;
		case "dlc_map":
			UiAppend(UiDlcMap());
			break;
		case "bird_export":
			UiAppend(UiBirdExport());
			break;
		case "bonus_probe":
			UiAppend(UiBonusProbe());
			break;
		case "dictids":
			UiAppend(UiDictIds());
			break;
		case "dictcnt":
			UiAppend(UiDictCount());
			break;
		case "scrollall":
			UiAppend(UiScrollAll(text3));
			break;
		case "full_scan":
			UiAppend(UiFullScan());
			break;
		case "compof":
			UiAppend(UiCompOf(text3));
			break;
		case "cg_step":
			UiAppend(UiCgStep(text3));
			break;
		case "cg_page":
			UiAppend(UiCgPage(text3));
			break;
		case "cg_scan":
			UiAppend(UiCgScan());
			break;
		case "cg_scroll":
			{ double dv; double.TryParse(text3, out dv); UiAppend(UiCgScroll(dv)); }
			break;
		case "cg_verify":
			UiAppend(UiCgVerify());
			break;
		case "bonus_list":
			UiAppend(UiBonusList());
			break;
		case "anchor":
			UiAppend(UiAnchor(text3));
			break;
		case "players2":
			UiAppend(UiPlayers2());
			break;
		case "setcolor":
			UiAppend(UiSetColor(text3));
			break;
		case "tray":
			UiAppend(UiTray());
			break;
		case "seatraw":
			UiAppend(UiSeatRaw());
			break;
		case "popupclose":
			UiAppend(UiPopupClose());
			break;
		case "foods":
			UiAppend(UiFoods());
			break;
		case "state":
			UiAppend(UiState());
			break;
		case "uitexts":
			UiAppend(UiTextsDump());
			break;
		case "pageprobe":
			UiAppend(UiPageProbe());
			break;
		case "screenprobe":
			UiAppend(UiScreenProbe());
			break;
		case "l1":
			UiAppend(UiL1());
			break;
		case "msgpress":
			UiAppend(UiMsgPress(text3));
			break;
		case "decbird":
			UiAppend(UiDecObjByBird(text3));
			break;
		case "decobj":
			UiAppend(UiDecObjByIdx(text3));
			break;
		case "clickbird":
			UiAppend(UiClickBird(text3));
			break;
		case "meths":
			UiAppend(UiMeths(text3));
			break;
		case "pressfield":
			UiAppend(UiPressField(text3));
			break;
		case "reroll":
			UiAppend(UiReroll());
			break;
		case "cams":
			UiAppend(UiCams());
			break;
		case "dumpgo":
			// 禁用：DumpTr 递归 Transform 会 AV 崩溃（第8次）。改用 classfields / comps 等非递归探针
			UiAppend("dumpgo: 已禁用（递归遍历 Transform 会崩游戏）");
			break;
		case "diceface":
			UiAppend(UiDiceFaces());
			break;
		case "powerstyle":
			UiAppend(UiPowerStyle(text3));
			break;
		case "powerview":
			UiAppend(UiPowerView(text3));
			break;
		case "cardtexts":
			UiAppend(UiCardTexts(text3));
			break;
		case "selfcheck":
			UiAppend(UiSelfCheck(true));
			break;
		case "dump_abilities":
			UiAppend(UiDumpAbilities());
			break;
		case "beakdump":
			UiAppend(UiBeakDump());
			break;
		case "quota":
			UiAppend(UiQuota());
			break;
		case "scores":
			UiAppend(UiScores());
			break;
		case "dlcset":
			UiAppend("（已禁用: DLC 设置功能暂时关闭,等新方案）");
			break;
		case "dlcget":
			UiAppend(UiDlcGet());
			break;
		case "dlcapply":
			UiAppend("（已禁用: DLC 设置功能暂时关闭,等新方案）");
			break;
		case "vraw":
			UiAppend("（已禁用）");
			break;
		case "dlcbtn":
			UiAppend("（已禁用）");
			break;
		case "btnclick":
			UiAppend(UiBtnClick(text3));
			break;
		case "dlcdump":
			UiAppend(UiDlcDump());
			break;
		case "dlcopen":
			UiAppend("（已禁用）");
			break;
		case "dlcaccept":
			UiAppend("（已禁用）");
			break;
		case "pfraw":
			UiAppend(UiPfRaw());
			break;
		case "nectar":
			UiAppend(UiNectarCost());
			break;
		case "slotobs":
			UiAppend(UiSlotObs());
			break;
		case "facepanels":
			UiAppend(FoodPick.UiFacePanels());
			break;
		case "sigfields":
			UiAppend(UiSigFields(text3));
			break;
		case "undo":
			UiAppend(UiUndoAction());
			break;
		case "now":
			UiAppend(UiNow());
			break;
		case "decapi":
			UiAppend(UiDecApi());
			break;
		case "classes":
			UiAppend(UiListClasses(text3));
			break;
		case "skip":
			UiAppend(UiSkipAbility());
			break;
		case "objcomps":
			UiAppend(UiObjCompsSafe(text3));
			break;
		case "acthab":
			UiAppend(UiActHab(text3));
			break;
		case "habread":
			UiAppend(UiHabRead());
			break;
		case "campos":
			UiAppend(UiCamPos());
			break;
		case "habinit":
			UiAppend(UiHabInit(text3));
			break;
		case "habset":
			UiAppend(UiHabSet(text3));
			break;
		case "hab":
			UiAppend(UiHabShow());
			break;
		case "accept":
			UiAppend(UiAccept());
			break;
		case "acceptfast":
			UiAppend(UiAcceptFast());
			break;
		case "hidebanner":
			UiAppend(UiHideBanner());
			break;
		case "bannercheck":
			UiAppend(UiBannerCheck());
			break;
		case "call":
			UiAppend(UiCall(text3));
			break;
		case "submit":
			UiAppend(UiSubmit(text3));
			break;
		case "ancestors":
			UiAppend(UiAncestors(text3));
			break;
		case "tapinfo":
			UiAppend(UiTapInfo());
			break;
		case "pickdie":
			UiAppend(UiPickDie(text3));
			break;
		case "turnstart":
			UiAppend(UiTurnStart());
			break;
		case "hslots":
			UiAppend(UiHabitSlots());
			break;
		case "hclick":
			UiAppend(UiClickHabitSlot(text3));
			break;
		case "popup":
			UiAppend(UiPopup());
			break;
		case "who":
			UiAppend(UiWho());
			break;
			case "interj":
				UiAppend(UiInterjection());
				break;
		case "turn":
			UiAppend(UiTurn());
			break;
		case "playcard":
			UiAppend(UiPlayCard(text3));
			break;
		case "selectcard":
			UiAppend(UiSelectCard(text3));
			break;
			case "btndump":
				UiAppend(UiBtnDump());
				break;
			case "scdump":
				UiAppend(UiScoreDump());
				break;
			case "goaldump":
				UiAppend(UiGoalDump());
				break;
			case "rscore":
				UiAppend(UiRoundScore());
				break;
			case "forcebanner":
				UiAppend("forcebanner → " + UiAcceptFast());
				break;
			case "bmdig":
				UiAppend(BannerDiag());
				break;
			case "hi":
				UiAppend(UiHandHighlight());
				break;
			case "hl":
				UiAppend(UiCardHighlightOne(text3));
				break;
			case "hls":
			UiAppend(UiHandHighlights());
			break;
		case "hlall":
				{
					var hb = new StringBuilder("hlall");
					foreach (int hid in Eggs.MyHandIds()) hb.Append(Environment.NewLine + UiCardHighlightOne(hid.ToString()));
					UiAppend(hb.ToString());
				}
				break;
			case "payfood":
				UiAppend(UiPayFood(text3));
				break;
			case "paydump":
				UiAppend(UiPayDump());
				break;
			case "rscoreui":
				UiAppend(UiRoundScoreUi());
				break;
		case "inst":
			UiAppend(UiInst(text3));
			break;
		case "kids":
			UiAppend(UiKids(text3));
			break;
		case "parent":
			UiAppend(UiParent(text3));
			break;
		case "classparent":
			UiAppend(UiClassParent(text3));
			break;
		case "deckraw":
			UiAppend(UiDeckRaw());
			break;
		case "deckcards":
			UiAppend(UiDeckCards());
			break;
		case "deck":
			UiAppend(UiDeck());
			break;
		case "gsfields":
			UiAppend(UiGsFields());
			break;
		case "clickhere":
			UiAppend(UiClickHere());
			break;
		case "postclick":
			UiAppend(UiPostClick(text3));
			break;
		case "whoami":
			UiAppend(UiWhoAmI());
			break;
		case "players":
			UiAppend(UiPlayers());
			break;
		case "draft_state":
			UiAppend(UiDraftState());
			break;
		case "toggles":
			UiAppend(UiToggles());
			break;
		case "dec_probe":
			UiAppend(UiDecProbe());
			break;
		case "bonus_probe2":
			UiAppend(UiBonusProbe2());
			break;
		case "bonus_export":
			UiAppend(UiBonusExport());
			break;
		case "card_fields":
			UiAppend(UiCardFields(text3));
			break;
		case "cardstd":
			UiAppend(UiCardStd(text3));
			break;
		case "info":
			UiAppend(UiInfo(text3));
			break;
		case "tr":
			UiAppend(UiTranslateTerm(text3));
			break;
		case "i2find":
			UiAppend(UiI2Find());
			break;
		case "bonusstd":
			UiAppend(UiBonusStd(text3));
			break;
		case "bcv_fields":
			UiAppend(UiBcvFields());
			break;
		case "slot_sprites":
			UiAppend(UiSlotSprites());
			break;
		case "card_dump":
			UiAppend(UiCardDump(text3));
			break;
		case "draft_info":
			UiAppend(UiDraftInfo());
			break;
		case "settle":
			UiAppend(Settle.Run(8, 25000));
			break;
		case "ability":
			UiAppend(string.IsNullOrEmpty(text3) ? Ability.Info() : Ability.Do(text3));
			break;
		case "screencall":
			UiAppend(UiScreenCall(text3));
			break;
		case "draft_set":
			UiAppend(UiDraftSet(text3));
			break;
		case "screens":
			UiAppend(UiScreens());
			break;
		case "seat_set2":
			UiAppend(UiSeatSet2Cmd(text3));
			break;
		case "vscaninfo":
			UiAppend(UiVScanInfo());
			break;
		case "variantreset":
			CachedVariant = 0;
			UiAppend("variantreset: 已清除,下次重新扫描");
			break;
		case "clickstart":
			UiAppend(UiClickEx("开始"));
			break;
		case "clickcustom":
			UiAppend(UiClickEx("自定义游戏@LocalMenu_Screen"));
			break;
		case "seatready":
			UiAppend("seatready " + (SeatPageReady() ? "是" : "否"));
			break;
		case "mainmenu":
			UiAppend(UiMainMenu());
			break;
		case "flowstate":
			UiAppend(UiFlowState());
			break;
		case "setup":
			UiAppend(UiPage(text3));
			break;
		case "variants":
			UiAppend(UiVariants());
			break;
		case "cfgfmt":
			UiAppend(UiCfgFmt());
			break;
		case "cfgnow":
			UiAppend(UiCfgNow());
			break;
		case "ui_settings":
			UiAppend(UiSettingsRead());
			break;
		case "cfg2":
			UiAppend(UiCfg2(text3));
			break;
		case "cfgwrite":
			UiAppend(UiCfgWrite(text3));
			break;
		case "findvariant":
			UiAppend(UiFindVariant());
			break;
		case "findcps":
			UiAppend(UiFindCps());
			break;
		case "cfg":
			UiAppend(UiCfg(text3));
			break;
		case "seatone":
			UiAppend(UiSeatOne(text3));
			break;
		case "seatpanel":
			UiAppend(ClickSeatPanel(text3));
			break;
		case "tryset":
			UiAppend("tryset 已弃用: 请用 seat_set:<csv>");
			break;
		case "panelmeths":
			UiAppend(UiPanelMeths(text3));
			break;
		case "seatplan":
			UiAppend("seatplan 已弃用: 请用 seat_set:<csv>");
			break;
		case "probe2":
			UiAppend(ProbeOnClick(text3));
			break;
		case "seat2":
			UiAppend(SeatClick2(text3));
			break;
		case "seats":
			UiAppend(UiSeats());
			break;
		case "foodclick":
			UiAppend(UiFoodClick(text3));
			break;
		case "headcount":
			UiAppend(UiHeadCount());
			break;
		case "odiffgo":
			UiAppend(UiODiffGo(text3));
			break;
		case "draftcard":
			UiAppend(UiDraftCard(text3));
			break;
		case "selcard":
			UiAppend(UiSelCard(text3));
			break;
		case "ifaces":
			UiAppend(UiIfaces(text3));
			break;
		case "traycards":
			UiAppend(UiTrayCards());
			break;
		case "clickfoodtext":
			UiAppend(UiClickFoodText(text3));
			break;
		case "seattypes":
			UiAppend(UiSeatTypes());
			break;
		case "setseat":
			UiAppend(UiSetSeat(text3));
			break;
		case "enumdump":
			UiAppend(UiEnumDump(text3));
			break;
		case "dismiss":
			UiAppend(UiDismiss());
			break;
		case "tap":
			UiAppend(UiDismiss());
			break;
		case "waitchooser":
			UiWaitChooser(text3);
			break;
		case "click":
		{
			List<UiItem> items = CollectButtons(80);
			UiItem uiItem = PickOne(items, text3, out var why2);
			if (uiItem == null)
			{
				UiAppend("click:" + text3 + " -> " + why2 + " | " + UiDump());
			}
			else
			{
				bool flag = ClickComponent(uiItem.Btn);
				UiAppend("click:" + text3 + " -> " + (flag ? ("已点击「" + uiItem.Text + "」") : ("点击失败「" + uiItem.Text + "」")) + " | 点击前 " + Fingerprint(items));
				UiCmds.Insert(0, "dump");
				UiNext = DateTime.UtcNow.AddMilliseconds(700.0);
			}
			break;
		}
		case "wait":
		{
			double result = 8.0;
			string text4 = text3;
			int num2 = text3.LastIndexOf(',');
			if (num2 > 0)
			{
				double.TryParse(text3.Substring(num2 + 1), out result);
				text4 = text3.Substring(0, num2).Trim();
			}
			if (result < 0.0)
			{
				result = 0.0;
			}
			if (PickOne(CollectButtons(80), text4, out var _) != null)
			{
				UiAppend("wait:" + text4 + " -> 已出现");
				UiCmds.Insert(0, "dump");
			}
			else if (result <= 0.5)
			{
				UiAppend("wait:" + text4 + " -> 超时 | " + UiDump());
			}
			else
			{
				UiCmds.Insert(0, "wait:" + text4 + "," + (result - 0.5).ToString("F1"));
				UiNext = DateTime.UtcNow.AddMilliseconds(500.0);
			}
			break;
		}
		case "methods":
			UiAppend(UiMethods(text3));
			break;
		case "clickx":
			UiAppend(UiClickEx(text3));
			break;
		case "find":
			UiAppend(UiFind(text3));
			break;
		default:
			UiAppend("unknown:" + text);
			break;
		}
	}

	private static string UiMethods(string clsName)
	{
		StringBuilder stringBuilder = new StringBuilder("methods:" + clsName);
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			num = ClassAny("UnityEngine.UI", clsName);
		}
		if (num == IntPtr.Zero)
		{
			return stringBuilder.Append(" -> 类未找到").ToString();
		}
		nint iter = IntPtr.Zero;
		int num2 = 0;
		do
		{
			nint num3 = il2cpp_class_get_methods(num, ref iter);
			if (num3 == IntPtr.Zero)
			{
				break;
			}
			string text = SafeClassName(il2cpp_method_get_name(num3));
			int num4 = il2cpp_method_get_param_count(num3);
			stringBuilder.Append(Environment.NewLine + "  " + text + "/" + num4);
		}
		while (++num2 <= 80);
		return stringBuilder.ToString();
	}

	private static string UiFind(string want)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "find: no TMP class";
		}
		nint typeObj = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getComps = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num2 in array)
		{
			string text = null;
			try
			{
				text = Str(P(num2, off));
			}
			catch
			{
			}
			if (text == null)
			{
				continue;
			}
			text = text.Trim();
			if (text.Length == 0 || text.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			num++;
			if (num > 6)
			{
				break;
			}
			string[] array2 = new string[9]
			{
				Environment.NewLine,
				"★ 「",
				text,
				"」 tmp=",
				null,
				null,
				null,
				null,
				null
			};
			nint num3 = num2;
			array2[4] = ((IntPtr)num3).ToString("X");
			array2[5] = " active=";
			array2[6] = GoActive(num2).ToString();
			array2[7] = " enabled=";
			array2[8] = CompEnabled(num2).ToString();
			stringBuilder.Append(string.Concat(array2));
			nint num4 = InvokeInstance0(method, num2);
			stringBuilder.Append(Environment.NewLine + "  GO: " + SafeName(getName, num4));
			AppendComps(stringBuilder, getComps, typeObj, getName, num4);
			nint num5 = InvokeInstance0(method2, num2);
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num5))
				{
					break;
				}
				num5 = InvokeInstance0(method3, num5);
				if (!Ok(num5))
				{
					break;
				}
				nint num6 = InvokeInstance0(method, num5);
				stringBuilder.Append(Environment.NewLine + "  parent" + (j + 1) + ": " + SafeName(getName, num6));
				AppendComps(stringBuilder, getComps, typeObj, getName, num6);
			}
		}
		if (num == 0)
		{
			return "find:" + want + " -> 无匹配文字";
		}
		return "find:" + want + " hits=" + num + stringBuilder.ToString();
	}

	private static string UiToggles()
	{
		StringBuilder sb = new StringBuilder("toggles");
		nint cls = ClassAny("UnityEngine.UI", "Toggle");
		if (cls == 0) return sb.Append(" 无 Toggle 类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int i = 0;
		foreach (nint t in FindAllOf(cls))
		{
			if (!InHier(t)) continue;
			nint go = getGoOf(t);
			string nm = SafeName(getName, go) ?? "?";
			i++;
			if (i > 12) break;
			sb.Append("\n  T " + nm);
			nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), t);
			nint pc = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			for (int d = 0; d < 3 && Ok(tr) && pc != 0; d++)
			{
				tr = InvokeInstance0(pc, tr);
				if (!Ok(tr)) break;
				nint pg = getGoOf2(tr);
				sb.Append(" < " + (SafeName(getName, pg) ?? "?"));
			}
		}
		return sb.ToString();
	}

	private static string UiBonusList()
	{
		StringBuilder sb = new StringBuilder("bonus_list");
		nint cls = ClassAny("", "BonusCardView");
		if (cls == 0) return sb.Append(" 无类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			sb.Append("\n  " + (SafeName(getName, getGoOf(c)) ?? "?"));
		}
		return sb.ToString();
	}

	private static string UiCgVerify()
	{
		var sb = new StringBuilder("cg_verify");
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return sb.Append(" 无类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0, ok = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			int us = nm.LastIndexOf('_');
			if (us <= 0) continue;
			int id;
			if (!int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id)) continue;
			var rec = GetCard(id);
			var texts = TextsOfGoAny(getGoOf(c));
			string hab = HabitatZhFromSprite(SpriteNameOfComp(CompOfField(c, "Habitat")));
			string nest = NestZh(SpriteNameOfComp(CompOfField(c, "Nest")));
			string food = ParseFoodCost(texts) ?? "";
			int ws = ParseWingspanText(texts);
			n++;
			var diffs = new List<string>();
			if (hab != rec.Habitats) diffs.Add("栖息地 面=" + hab + " 库=" + rec.Habitats);
			if (ws > 0 && ws != rec.Wingspan) diffs.Add("翼展 面=" + ws + " 库=" + rec.Wingspan);
			string fs1 = SigStr(FoodSig(food));
			string fs2 = SigStr(FoodSig(rec.Food));
			if (fs1 != fs2) diffs.Add("食物 面=" + (food.Length == 0 ? "-" : food) + " 库=" + (rec.Food.Length == 0 ? "-" : rec.Food));
			if (diffs.Count == 0) { ok++; continue; }
			sb.Append("\n  MISMATCH id=" + id + " " + rec.Name + " | " + string.Join(" ; ", diffs));
			sb.Append("\n     巢 面=" + nest + " 库=" + rec.Nest);
		}
		sb.Append("\n  合计 " + n + " 张,一致 " + ok + ",差异 " + (n - ok));
		return sb.ToString();
	}

	private static string UiCgScan()
	{
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "cg_scan: 无类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			int us = nm.LastIndexOf('_');
			if (us <= 0) continue;
			int id;
			if (!int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id)) continue;
			if (id < 1) continue;
			var rec = GetCard(id);
			var texts = TextsOfGoAny(getGoOf(c));
			string hab = HabitatZhFromSprite(SpriteNameOfComp(CompOfField(c, "Habitat")));
			string nest = NestZhFromSprite(SpriteNameOfComp(CompOfField(c, "Nest")));
			string food = ParseFoodCost(texts);
			int ws = ParseWingspanText(texts);
			if (hab.Length > 0) rec.Habitats = hab;
			if (nest.Length > 0) rec.Nest = nest;
			if (!string.IsNullOrEmpty(food)) rec.Food = food;
			if (ws > 0) rec.Wingspan = ws;
			rec.Name = BirdZh(id) ?? rec.Name;
			CardCache[id] = rec;
			n++;
		}
		return "cg_scan 本页 " + n + " 张,缓存共 " + CardCache.Count;
	}

	private static string UiCgScroll(double delta)
	{
		nint cls = ClassAny("UnityEngine.UI", "ScrollRect");
		if (cls == 0) return "cg_scroll: 无 ScrollRect";
		foreach (nint sr in FindAllOf(cls))
		{
			if (!InHier(sr)) continue;
			nint getp = il2cpp_class_get_method_from_name(RP(sr), "get_verticalNormalizedPosition", 0);
			nint setp = il2cpp_class_get_method_from_name(RP(sr), "set_verticalNormalizedPosition", 1);
			if (getp == 0 || setp == 0) continue;
			nint cur = Invoke1(getp, sr, 0);
			double v = 0;
			try { v = BitConverter.ToDouble(BitConverter.GetBytes(cur.ToInt64()), 0); } catch { }
			double nv = Math.Max(0, Math.Min(1, v - delta));
			il2cpp_runtime_invoke(setp, sr, new nint[1] { BoxDouble(nv) }, out nint e);
			return "cg_scroll " + v.ToString("0.###") + " -> " + nv.ToString("0.###") + " exc=" + e.ToString("X");
		}
		return "cg_scroll: 没有可见 ScrollRect";
	}

	private static string UiCgPage(string arg)
	{
		double dy;
		if (!double.TryParse(arg, out dy)) dy = -0.5;
		nint tr = FirstCardTransform();
		if (!Ok(tr)) return "cg_page: 没有卡";
		nint pc = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		// 向上找 2 层（卡片 -> 格子 -> 容器）
		nint cur = tr;
		string names = "";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		for (int i = 0; i < 3 && Ok(cur); i++)
		{
			names += (SafeName(getName, getGoOf2(cur)) ?? "?") + " < ";
			nint up = InvokeInstance0(pc, cur);
			if (!Ok(up)) break;
			cur = up;
		}
		nint lp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_localPosition", 0);
		nint slp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "set_localPosition", 1);
		if (lp == 0 || slp == 0) return "cg_page: 无 localPosition";
		nint v3 = InvokeInstance0(lp, cur);
		float x = 0, y = 0, z = 0;
		try
		{
			x = F(v3, 8); y = F(v3, 12); z = F(v3, 16);
		}
		catch { }
		nint clsV = ClassAny("UnityEngine", "Vector3");
		nint nv = il2cpp_object_new(clsV);
		Marshal.WriteInt32(nv.ToInt32() + 8, BitConverter.SingleToInt32Bits(x));
		Marshal.WriteInt32(nv.ToInt32() + 12, BitConverter.SingleToInt32Bits(y + (float)dy));
		Marshal.WriteInt32(nv.ToInt32() + 16, BitConverter.SingleToInt32Bits(z));
		il2cpp_runtime_invoke(slp, cur, new nint[1] { nv }, out nint e);
		return "cg_page " + names + " y:" + y.ToString("0.##") + " -> " + (y + dy).ToString("0.##") + " exc=" + e.ToString("X");
	}

	private static string UiCgStep(string arg)
	{
		float dy;
		if (!float.TryParse(arg, out dy)) dy = -400f;
		nint sr = FindVisibleScrollRect();
		if (!Ok(sr)) return "cg_step: 无可见 ScrollRect";
		nint content = FieldObj(sr, "m_Content");
		if (!Ok(content)) return "cg_step: m_Content 为空";
		nint ga = il2cpp_class_get_method_from_name(RP(content), "get_anchoredPosition", 0);
		nint sa = il2cpp_class_get_method_from_name(RP(content), "set_anchoredPosition", 1);
		if (ga == 0 || sa == 0) return "cg_step: 无 anchoredPosition";
		nint v = InvokeInstance0(ga, content);
		float x = 0, y = 0;
		try { x = F(v, 8); y = F(v, 12); }
		catch { }
		il2cpp_runtime_invoke(sa, content, new nint[1] { BoxVector2(x, y + dy) }, out nint e);
		return "cg_step y " + y.ToString("0") + " -> " + (y + dy).ToString("0") + " exc=" + e.ToString("X");
	}

	private static string UiCompOf(string name)
	{
		nint go = FindGoByName(name);
		if (!Ok(go)) return "compof: 没找到 " + name;
		var sb = new StringBuilder("compof " + name);
		nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint getComps = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint arr = il2cpp_runtime_invoke(getComps, go, new nint[1] { typeT }, out nint e);
		int n = Ok(arr) ? I(arr, 12) : 0;
		for (int i = 0; i < n; i++)
		{
			nint c = (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + i * 4));
			if (!Ok(c)) continue;
			sb.Append("\n  " + (SafeClassName(RP(c)) ?? "?"));
			AppendAllFieldsWide(sb, c, 8);
		}
		return sb.ToString();
	}

	private static string UiFullScan()
	{
		nint holder = FindCardsHolder("birdCards");
		if (!Ok(holder)) return "full_scan: 没找到 birdCards 持有者";
		nint dict = FieldObj(holder, "birdCards");
		if (!Ok(dict)) return "full_scan: birdCards 为空";
		int cntOff;
		if (!FieldOff(RP(dict), "_count", out cntOff)) return "full_scan: 无 _count";
		int entryCnt = I(dict, cntOff);
		int entOff;
		if (!FieldOff(RP(dict), "_entries", out entOff)) return "full_scan: 无 _entries";
		nint entries = P(dict, entOff);
		if (!Ok(entries)) return "full_scan: _entries 为空";
		var report = new StringBuilder("id\tname\t字段\t库值\t卡面值");
		int total = 0, bad = 0, foodBad = 0, habBad = 0, wsBad = 0;
		var brief = new StringBuilder();
		for (int idx = 0; idx < entryCnt; idx++)
		{
			nint baseAddr = (nint)(entries.ToInt32() + 16 + idx * 16);
			int id = I(baseAddr, 8);
			nint view = P(baseAddr, 12);
			if (id < 1 || !Ok(view)) continue;
			total++;
			string hab, nest, food, nm; int ws;
			ReadFace(view, out hab, out nest, out food, out ws, out nm);
			var old = GetCard(id);
			var diffs = new List<string>();
			if (hab.Length > 0 && hab != old.Habitats) { diffs.Add("栖息地:" + old.Habitats + "->" + hab); habBad++; }
			var fs1 = FoodSig(food ?? "");
			var fs2 = FoodSig(old.Food);
			if (food != null && SigStr(fs1) != SigStr(fs2)) { diffs.Add("食物:" + old.Food + "->" + food); foodBad++; }
			if (ws > 0 && ws != old.Wingspan) { diffs.Add("翼展:" + old.Wingspan + "->" + ws); wsBad++; }
			if (diffs.Count > 0)
			{
				bad++;
				report.Append("\n" + id + "\t" + old.Name + "\t" + string.Join(" ; ", diffs));
				if (bad <= 12) brief.Append("\n  #" + id + " " + old.Name + " " + string.Join(" ; ", diffs));
			}
			// 用卡面值覆盖缓存（卡面为权威）
			if (hab.Length > 0) old.Habitats = hab;
			if (nest.Length > 0) old.Nest = nest;
			if (food != null) old.Food = food;
			if (ws > 0) old.Wingspan = ws;
			CardCache[id] = old;
		}
		try { File.WriteAllText(Path.Combine(OutDir, "data_diff.tsv"), report.ToString(), Encoding.UTF8); } catch { }
		var sb = new StringBuilder("full_scan 共 " + total + " 张,差异 " + bad
			+ "（栖息地 " + habBad + " / 食物 " + foodBad + " / 翼展 " + wsBad + "）");
		sb.Append(brief.ToString());
		return sb.ToString();
	}

	private static string UiScrollAll(string arg)
	{
		float dy;
		if (!float.TryParse(arg, out dy)) dy = -400f;
		nint cls = ClassAny("UnityEngine.UI", "ScrollRect");
		if (cls == 0) return "scrollall: 无类";
		int moved = 0;
		var names = new StringBuilder("scrollall");
		foreach (nint sr in FindAllOf(cls))
		{
			if (!InHier(sr)) continue;
			nint content = FieldObj(sr, "m_Content");
			if (!Ok(content)) continue;
			nint ga = il2cpp_class_get_method_from_name(RP(content), "get_anchoredPosition", 0);
			nint sa = il2cpp_class_get_method_from_name(RP(content), "set_anchoredPosition", 1);
			if (ga == 0 || sa == 0) continue;
			nint v = InvokeInstance0(ga, content);
			float x = 0, y = 0;
			try { x = F(v, 8); y = F(v, 12); } catch { }
			il2cpp_runtime_invoke(sa, content, new nint[1] { BoxVector2(x, y + dy) }, out nint e);
			moved++;
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			names.Append(" [" + (SafeName(getName, getGoOf2(content)) ?? "?") + " y=" + y.ToString("0") + "]");
		}
		return names.Append(" moved=" + moved).ToString();
	}

	private static string UiDictCount()
	{
		nint holder = FindCardsHolder("birdCards");
		if (!Ok(holder)) return "dictcnt: 无持有者";
		nint dict = FieldObj(holder, "birdCards");
		if (!Ok(dict)) return "dictcnt: 空";
		int off;
		if (!FieldOff(RP(dict), "_count", out off)) return "dictcnt: 无 _count";
		return "dictcnt=" + I(dict, off) + " cache=" + CardCache.Count;
	}

	private static string UiDictIds()
	{
		nint holder = FindCardsHolder("birdCards");
		if (!Ok(holder)) return "dictids: 无持有者";
		nint dict = FieldObj(holder, "birdCards");
		int cntOff, entOff;
		if (!FieldOff(RP(dict), "_count", out cntOff)) return "dictids: 无 _count";
		if (!FieldOff(RP(dict), "_entries", out entOff)) return "dictids: 无 _entries";
		int cnt = I(dict, cntOff);
		nint entries = P(dict, entOff);
		var ids = new List<int>();
		for (int i = 0; i < cnt; i++)
		{
			nint b = (nint)(entries.ToInt32() + 16 + i * 16);
			int id = I(b, 8);
			nint v = P(b, 12);
			if (id > 0 && Ok(v)) ids.Add(id);
		}
		ids.Sort();
		var byDlc = new Dictionary<string, int>();
		foreach (var id in ids)
		{
			var d = DlcOfId(id);
			if (!byDlc.ContainsKey(d)) byDlc[d] = 0;
			byDlc[d]++;
		}
		var sb = new StringBuilder("dictids n=" + ids.Count);
		foreach (var kv in byDlc) sb.Append(" " + kv.Key + "=" + kv.Value);
		sb.Append("\n范围 " + (ids.Count > 0 ? ids[0] + "-" + ids[ids.Count - 1] : "-"));
		sb.Append("\n前20: " + string.Join(",", ids.GetRange(0, Math.Min(20, ids.Count))));
		sb.Append("\n后20: " + string.Join(",", ids.GetRange(Math.Max(0, ids.Count - 20), Math.Min(20, ids.Count))));
		return sb.ToString();
	}

	private static string UiAnchor(string arg)
	{
		int c;
		if (!int.TryParse(arg, out c)) return "anchor: 需要颜色(0-4)";
		AnchorColor = c;
		return "anchor 已锁定颜色 c" + c;
	}

	private static string UiWhoAmI()
	{
		var sb = new StringBuilder("whoami");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 读不到 GameState").ToString();
		nint list = FP(gs, "Players");
		if (!Ok(list)) return sb.Append(" 没有 Players").ToString();
		int n = I(list, 12);
		nint items = P(list, 8);
		sb.Append(" 锚定=" + (AnchorColor >= 0 ? "c" + AnchorColor : "未设置"));
		for (int i = 0; i < n; i++)
		{
			nint pl = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
			if (!Ok(pl)) continue;
			int col = -1;
			string cs = Prop(pl, "Color");
			if (cs != null) int.TryParse(cs, out col);
			string mark = (AnchorColor >= 0 && col == AnchorColor) ? "  <= 小鱼" : "";
			sb.Append("\n  [" + i + "] c" + col + mark);
		}
		return sb.ToString();
	}

	private static string UiPostClick(string arg)
	{
		double rx = 0.5, ry = 0.5;
		var parts = (arg ?? "").Split(',');
		if (parts.Length == 2)
		{
			double.TryParse(parts[0], out rx);
			double.TryParse(parts[1], out ry);
		}
		bool ok = PostClickRelative(rx, ry);
		return "postclick " + rx + "," + ry + " -> " + (ok ? "已发送" : "失败");
	}

	// ===== 【仅测试用途】=====
	// 真实鼠标点击（mouse_event）。正式上线时注释掉本函数与 clickhere 命令，
	// 以及下面 ClickRelative / UiTap 这些调试路径；下次开发再注释回来。
	// =====
	private static string UiClickHere()
	{
		PTS before;
		if (!GetCursorPos(out before)) return "clickhere: 读不到光标";
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		bool inside = false;
		POINT tl = default(POINT), br = default(POINT);
		if (GameWnd != IntPtr.Zero && GetClientRect(GameWnd, out var r))
		{
			tl = new POINT { X = r.Left, Y = r.Top };
			br = new POINT { X = r.Right, Y = r.Bottom };
			ClientToScreen(GameWnd, ref tl);
			ClientToScreen(GameWnd, ref br);
			inside = before.X >= tl.X && before.X <= br.X && before.Y >= tl.Y && before.Y <= br.Y;
		}
		if (!inside && GameWnd != IntPtr.Zero && GetClientRect(GameWnd, out var r2))
		{
			POINT c = new POINT { X = (r2.Right - r2.Left) / 2, Y = (r2.Bottom - r2.Top) / 2 };
			ClientToScreen(GameWnd, ref c);
			SetCursorPos(c.X, c.Y);
			System.Threading.Thread.Sleep(30);
		}
		mouse_event(2u, 0u, 0u, 0u, UIntPtr.Zero);
		System.Threading.Thread.Sleep(40);
		mouse_event(4u, 0u, 0u, 0u, UIntPtr.Zero);
		System.Threading.Thread.Sleep(30);
		if (!inside) SetCursorPos(before.X, before.Y);
		return "clickhere: 已点击（光标已复原,inside=" + inside + "）";
	}

	private static string UiSelectCard(string name)
	{
		nint go = FindGoByName(name);
		if (!Ok(go)) return "selectcard: 没找到 " + name;
		nint cls = ClassAny("Lean.Touch", "LeanSelectable");
		if (cls == 0) return "selectcard: 无 LeanSelectable";
		nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(cls));
		nint getComp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponent", 1);
		nint comp = il2cpp_runtime_invoke(getComp, go, new nint[1] { typeT }, out nint e0);
		if (!Ok(comp)) return "selectcard: 卡上没有 LeanSelectable";
		nint sel = il2cpp_class_get_method_from_name(RP(comp), "Select", 0);
		if (sel == 0)
		{
			sel = il2cpp_class_get_method_from_name(RP(comp), "SelectFinger", 1);
			if (sel == 0) return "selectcard: 无 Select 方法";
		}
		il2cpp_runtime_invoke(sel, comp, null, out nint e1);
		return "selectcard 已选择 " + name + " exc=" + e1.ToString("X");
	}

	private static string UiGsFields()
	{
		var sb = new StringBuilder("gsfields");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint it = 0;
		int n = 0;
		while (n < 220)
		{
			nint f = il2cpp_class_get_fields(RP(gs), ref it);
			if (f == 0) break;
			string fn = CStr(il2cpp_field_get_name(f)) ?? "";
			string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
			if (fn.IndexOf("Deck", StringComparison.OrdinalIgnoreCase) >= 0 || fn.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0 || fn.IndexOf("Tray", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				sb.Append("\n  " + fn + " [" + tn + "]");
			}
			n++;
		}
		return sb.ToString();
	}

	private static string UiDeck()
	{
		var sb = new StringBuilder("deck");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint ds = FieldObj(gs, "BirdsDeckState");
		if (!Ok(ds)) return sb.Append(" 无 BirdsDeckState").ToString();
		sb.Append(" cls=" + (SafeClassName(RP(ds)) ?? "?"));
		nint it = 0;
		int n = 0;
		while (n < 30)
		{
			nint f = il2cpp_class_get_fields(RP(ds), ref it);
			if (f == 0) break;
			string fn = CStr(il2cpp_field_get_name(f)) ?? "";
			string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "";
			int off = il2cpp_field_get_offset(f);
			string val = "";
			try
			{
				if (tn.IndexOf("List") >= 0)
				{
					nint lst = P(ds, off);
					if (Ok(lst))
					{
						int cnt = I(lst, 12);
						nint items = P(lst, 8);
						val = " n=" + cnt;
						if (Ok(items) && cnt > 0)
						{
							val += " [";
							for (int i = 0; i < cnt && i < 8; i++)
							{
								int v = I((nint)(items.ToInt32() + 16 + i * 4), 8);
								val += (i > 0 ? "," : "") + v;
							}
							val += "]";
						}
					}
				}
				else if (tn.IndexOf("Int32") >= 0) val = " = " + I(ds, off);
			}
			catch { }
			sb.Append("\n  " + fn + " [" + tn + "]" + val);
			n++;
		}
		return sb.ToString();
	}

	private static string UiDeckCards()
	{
		var sb = new StringBuilder("deckcards");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint ds = FieldObj(gs, "BirdsDeckState");
		if (!Ok(ds)) return sb.Append(" 无 BirdsDeckState").ToString();
		string[] names = { "_deck", "_visible", "_discard" };
		foreach (var nm in names)
		{
			int off;
			if (!FieldOff(RP(ds), nm, out off)) continue;
			nint lst = P(ds, off);
			if (!Ok(lst)) continue;
			int cnt = I(lst, 12);
			nint items = P(lst, 8);
			sb.Append("\n" + nm + " n=" + cnt);
			if (Ok(items) && cnt > 0)
			{
				int show = Math.Min(cnt, 12);
				for (int i = 0; i < show; i++)
				{
					nint el = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
					int id = DecodeObscuredInt(el);
					sb.Append(" " + id + "(" + (BirdZh(id) ?? "?") + ")");
				}
			}
		}
		return sb.ToString();
	}

	private static string UiDeckRaw()
	{
		var sb = new StringBuilder("deckraw");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint ds = FieldObj(gs, "BirdsDeckState");
		int off;
		if (!FieldOff(RP(ds), "_deck", out off)) return sb.Append(" 无 _deck").ToString();
		nint lst = P(ds, off);
		int cnt = I(lst, 12);
		nint items = P(lst, 8);
		sb.Append(" n=" + cnt);
		for (int i = 0; i < 4 && i < cnt; i++)
		{
			nint el = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
			sb.Append("\n  #" + i + " ptr=" + el.ToString("X"));
			if (!Ok(el)) continue;
			for (int o = 8; o <= 28; o += 4) sb.Append(" +" + o + "=" + I(el, o));
			sb.Append(" | cls=" + (SafeClassName(RP(el)) ?? "?"));
		}
		return sb.ToString();
	}

	private static string UiKids(string name)
	{
		nint go = FindGoByName(name);
		if (!Ok(go)) return "kids: 没找到 " + name;
		nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_transform", 0);
		nint t = InvokeInstance0(getTr, go);
		nint gc = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_childCount", 0);
		nint getChild = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "GetChild", 1);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("kids[" + name + "]");
		// childCount 修正：整型返回是指向值的指针
		{
			nint cntRet = Invoke1(gc, t, 0);
			int cc = -1;
			if (Ok(cntRet))
			{
				int a = I(cntRet, 0), b = I(cntRet, 8), d = I(cntRet, 4);
				if (a >= 0 && a <= 60) cc = a;
				else if (b >= 0 && b <= 60) cc = b;
				else if (d >= 0 && d <= 60) cc = d;
			}
			sb.Append(" childCount=" + cc);
		}
		int shown = 0;
		for (int i = 0; i < 12; i++)
		{
			nint ch = 0;
			try { ch = il2cpp_runtime_invoke(getChild, t, new nint[1] { BoxInt(i) }, out nint e); }
			catch { break; }
			if (!Ok(ch)) break;
			string cn = SafeName(getName, ch);          // Transform 本身也继承 Object.get_name
			if (string.IsNullOrEmpty(cn)) cn = SafeName(getName, getGoOf2(ch));
			sb.Append("\n  [" + i + "] " + (string.IsNullOrEmpty(cn) ? "?" : cn));
			shown++;
		}
		sb.Append(" (shown " + shown + ")");
		return sb.ToString();
	}

	private static string UiClassParent(string name)
	{
		nint k = ClassAny("", name);
		if (!Ok(k)) return "classparent: 没找到类 " + name;
		var sb = new StringBuilder("classparent[" + name + "]");
		for (int i = 0; i < 8; i++)
		{
			k = il2cpp_class_get_parent(k);
			if (!Ok(k)) break;
			sb.Append(" <- " + (SafeClassName(k) ?? "?"));
		}
		return sb.ToString();
	}

	private static string UiParent(string name)
	{
		nint go = FindGoByName(name);
		if (!Ok(go)) return "parent: 没找到 " + name;
		nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_transform", 0);
		nint t = InvokeInstance0(getTr, go);
		nint pc = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("parent[" + name + "]");
		for (int i = 0; i < 4 && Ok(t); i++)
		{
			t = InvokeInstance0(pc, t);
			if (!Ok(t)) break;
			sb.Append(" < " + (SafeName(getName, getGoOf2(t)) ?? "?"));
		}
		return sb.ToString();
	}

	// 栖息地按钮状态转储：MCButton 字段 + 子物体 Image 的 sprite/color + 屏幕坐标
	private static string UiBtnDump()
	{
		var sb = new StringBuilder("btndump");
			try
			{
				nint camCls = ClassAny("UnityEngine", "Transform");
				nint getName0 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				nint compGetGo0 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
				foreach (nint t0 in FindAllOf(camCls))
				{
					if (!Ok(t0)) continue;
					nint g0 = InvokeInstance0(compGetGo0, t0);
					string n0 = SafeName(getName0, g0) ?? "";
					if (n0 != "MainCamera") continue;
					int lo;
					if (FieldOff(RP(t0), "m_LocalPosition", out lo))
					{
						float x0 = BitConverter.ToSingle(ReadBytes4(t0, lo), 0);
						float y0 = BitConverter.ToSingle(ReadBytes4(t0, lo + 4), 0);
						sb.Append(" cameraX=" + x0.ToString("F2") + " cameraY=" + y0.ToString("F2"));
					}
					break;
				}
			}
			catch { }
		try
		{
			nint mc = ClassAny("", "MCButton");
			if (mc == 0) return sb.Append(" 没有 MCButton 类").ToString();
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compGetGo = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			nint goGetTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_transform", 0);
			nint trGetChild = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "GetChild", 1);
			nint trChildCount = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_childCount", 0);
			nint compGetTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint imgCls = ClassAny("UnityEngine.UI", "Image");
			nint imgGo = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			string[] names = { "ButtonForest", "ButtonGrass", "ButtonWetland" };
			foreach (string want in names)
			{
				foreach (nint b in FindAllOf(mc))
				{
					if (!Ok(b) || !InHier(b)) continue;
					nint bgo = InvokeInstance0(compGetGo, b);
					string bnm = SafeName(getName, bgo) ?? "";
					if (bnm != want) continue;
					int io;
					int interact = FieldOffDeep(b, "m_Interactable", out io) ? I(b, io) : -1;
					int prev = FieldOffDeep(b, "_prevInteractable", out io) ? I(b, io) : -1;
					sb.Append("\n  " + bnm + " interactable=" + interact + " prev=" + prev);
					// 子物体 Frame / HabitatIndicator 的 Image
					nint tr = InvokeInstance0(compGetTr, b);
					int cc = Ok(tr) ? I(tr, 12) : 0;
					for (int k = 0; k < cc; k++)
					{
						nint ch = il2cpp_runtime_invoke(trGetChild, tr, new nint[1] { (nint)k }, out nint ex);
						if (!Ok(ch)) continue;
						nint chGo = InvokeInstance0(compGetGo, ch);
						string chName = SafeName(getName, chGo) ?? "?";
						string imgInfo = "";
						if (imgCls != 0)
						{
							nint imgType = il2cpp_type_get_object(il2cpp_class_get_type(imgCls));
							nint getComp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponent", 1);
							nint img = il2cpp_runtime_invoke(getComp, chGo, new nint[1] { imgType }, out nint ex2);
							if (Ok(img))
							{
								int so;
								nint spr = FieldOff(RP(img), "m_Sprite", out so) ? P(img, so) : 0;
								string sprName = Ok(spr) ? (SafeName(getName, spr) ?? "?") : "none";
								string col = "";
								if (FieldOff(RP(img), "m_Color", out so))
								{
									float r = BitConverter.ToSingle(ReadBytes4(img, so), 0);
									float g2 = BitConverter.ToSingle(ReadBytes4(img, so + 4), 0);
									float b2 = BitConverter.ToSingle(ReadBytes4(img, so + 8), 0);
									float a2 = BitConverter.ToSingle(ReadBytes4(img, so + 12), 0);
									col = " color=" + r.ToString("F2") + "," + g2.ToString("F2") + "," + b2.ToString("F2") + "," + a2.ToString("F2");
								}
								imgInfo = " sprite=" + sprName + col;
							}
						}
						sb.Append("\n    " + chName + imgInfo);
					}
					break;
				}
			}
		}
		catch (Exception e) { sb.Append(" 异常:" + e.Message); }
		try
		{
			nint trCls2 = ClassAny("UnityEngine", "Transform");
			nint getNm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getGo2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			nint getLP = il2cpp_class_get_method_from_name(trCls2, "get_localPosition", 0);
			nint getLS = il2cpp_class_get_method_from_name(trCls2, "get_localScale", 0);
			string[] want2 = { "MainCamera", "HabitatsScale", "ActiveHabitat", "CannotPlayBirdWarning_InHabitat_Popup" };
			foreach (string w in want2)
			{
				foreach (nint t in FindAllOf(trCls2))
				{
					if (!Ok(t)) continue;
					nint g = InvokeInstance0(getGo2, t);
					if ((SafeName(getNm, g) ?? "") != w) continue;
					string pos = "?", scl = "?";
					if (getLP != 0) { nint v = InvokeInstance0(getLP, t); if (Ok(v)) pos = F(v, 8).ToString("F2") + "," + F(v, 12).ToString("F2"); }
					if (getLS != 0) { nint v2 = InvokeInstance0(getLS, t); if (Ok(v2)) scl = F(v2, 8).ToString("F2") + "," + F(v2, 12).ToString("F2"); }
					sb.Append("\n  " + w + " pos=" + pos + " scale=" + scl);
					break;
				}
			}
		}
		catch (Exception e2) { sb.Append("\n  extra异常:" + e2.GetType().Name); }
		return sb.ToString();
	}

	// 诊断：把 GameState / Scores / Player 的全字段打出来，找“每轮分数”字段
	private static string UiScoreDump()
	{
		var sb = new StringBuilder("scdump");
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return sb.Append(" 读不到 GameState").ToString();
			sb.AppendLine();
			sb.AppendLine("[GameState]");
			AppendAllFieldsWide(sb, gs, 60);
			nint sc = FieldObj(gs, "Scores");
			if (Ok(sc))
			{
				var list = Objs(sc);
				sb.AppendLine("[Scores] n=" + list.Count);
				for (int i = 0; i < list.Count && i < 3; i++)
				{
					sb.AppendLine(" --- PlayerScore " + (i + 1) + " ---");
					AppendAllFieldsWide(sb, list[i], 60);
				}
			}
			nint me = MyPlayerObj();
			if (Ok(me))
			{
			nint gb = FieldObj(gs, "GoalBoardState");
			if (Ok(gb)) { sb.AppendLine("[GoalBoardState]"); AppendAllFieldsWide(sb, gb, 80); }
			if (Ok(gb))
			{
				int goff;
				if (FieldOff(RP(gb), "Goals", out goff))
				{
					var goals = Objs(P(gb, goff));
					sb.AppendLine("[Goals] n=" + goals.Count);
					for (int gi2 = 0; gi2 < goals.Count && gi2 < 4; gi2++)
					{
						sb.AppendLine(" --- Goal " + (gi2 + 1) + " ---");
						AppendAllFieldsWide(sb, goals[gi2], 40);
					}
				}
			}
			foreach (nint pl in Objs(FP(gs, "Players")))
			{
				if (!Ok(pl)) continue;
				sb.AppendLine("[Player " + FI(pl, "ID") + "]");
				sb.AppendLine("  Color=" + FI(pl, "Color") + " ID=" + FI(pl, "ID"));
				AppendAllFieldsWide(sb, pl, 80);
			}
			// 计分面板上的 TMP 文本（按父链名过滤 Score/Goal/Round）
			nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
			if (tmpCls != 0)
			{
				sb.AppendLine("[面板文本]");
				nint getTr3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
				nint getPar3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
				nint getNm3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
				foreach (nint tm in FindAllOf(tmpCls))
				{
					if (!Ok(tm) || !InHier(tm)) continue;
					int off3;
					if (!FieldOff(RP(tm), "m_text", out off3)) continue;
					string tx = Str(P(tm, off3)) ?? "";
					if (tx.Trim().Length == 0) continue;
					nint tr3 = InvokeInstance0(getTr3, tm);
					string path = "";
					for (int d = 0; d < 4 && Ok(tr3); d++) { path = (SafeName(getNm3, getGoOf2(tr3)) ?? "?") + "/" + path; tr3 = InvokeInstance0(getPar3, tr3); }
					if (path.IndexOf("Score", StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf("Goal", StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf("Round", StringComparison.OrdinalIgnoreCase) < 0) continue;
					sb.AppendLine("  " + path + " = " + tx.Replace("\n", " ").Trim());
				}
			}
				sb.AppendLine("[Player 我方]");
				AppendAllFieldsWide(sb, me, 60);
			}
		}
		catch (Exception e) { sb.Append(" 异常:" + e.Message); }
		return sb.ToString();
	}

	// 安全版：只按字段读 GoalBoardState.Goals 与 Goal 字段（不遍历场景，避免 AV）
	private static string UiGoalDump()
	{
		var sb = new StringBuilder("goaldump");
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return sb.Append(" 读不到 GameState").ToString();
			nint gb = FieldObj(gs, "GoalBoardState");
			if (!Ok(gb)) return sb.Append(" 读不到 GoalBoardState").ToString();
			sb.AppendLine();
			AppendAllFieldsWide(sb, gb, 40);
			int goff;
			if (FieldOff(RP(gb), "Goals", out goff))
			{
				var goals = Objs(P(gb, goff));
				sb.AppendLine("[Goals] n=" + goals.Count);
				for (int i = 0; i < goals.Count && i < 4; i++)
				{
					sb.AppendLine(" --- Goal " + (i + 1) + " ---");
					AppendAllFieldsWide(sb, goals[i], 40);
					int poff;
					if (FieldOff(RP(goals[i]), "_p", out poff))
					{
						var gps = Objs(P(goals[i], poff));
						sb.AppendLine("   GoalPlayer n=" + gps.Count);
						for (int gi3 = 0; gi3 < gps.Count; gi3++)
						{
							sb.AppendLine("    --- GP " + (gi3 + 1) + " ---");
							AppendAllFieldsWide(sb, gps[gi3], 30);
						}
					}
				}
			}
		}
		catch (Exception e) { sb.Append(" 异常:" + e.Message); }
		return sb.ToString();
	}

	private static string UiInst(string clsName)
	{
		nint cls = ClassAny("", clsName);
		if (cls == 0) return "inst: 没找到类 " + clsName;
		nint inst = 0;
		foreach (nint o in FindAllOf(cls))
		{
			if (!Ok(o)) continue;
			inst = o;
			break;
		}
		if (!Ok(inst)) return "inst: 没有实例 " + clsName;
		var sb = new StringBuilder("inst[" + clsName + "]");
		AppendAllFieldsWide(sb, inst, 40);
		return sb.ToString();
	}

	private static string UiPlayCard(string arg, bool needSwitch = true)
	{
		// 支持 playcard:<id> 或 playcard:<id>|<栖息地>
		int id = -1;
		string forced = null;
		var segs = (arg ?? "").Split('|');
		if (!int.TryParse(segs[0].Trim(), out id)) return "playcard: 需要卡 id（可写成 id|栖息地）";
		if (segs.Length >= 2 && segs[1].Trim().Length > 0) forced = segs[1].Trim();
		var rec = GetCard(id);
		if (string.IsNullOrEmpty(rec.Name)) return "playcard: 未知卡 " + id;
		// 解析本卡可用的栖息地
		var habs = new List<string>();
		if (rec.Habitats.IndexOf("森林") >= 0) habs.Add("森林");
		if (rec.Habitats.IndexOf("草原") >= 0) habs.Add("草原");
		if (rec.Habitats.IndexOf("湿地") >= 0) habs.Add("湿地");
		// 找手牌 GO
		string goName = null;
		nint cls = ClassAny("", "BirdCardView");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			if (nm.IndexOf("_" + id + "(Clone)") < 0) continue;
			nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), c);
			if (AncestorNameContains(tr, "BirdTray", 4)) { goName = nm; break; }
			if (goName == null) goName = nm;
		}
		if (goName == null) return "playcard: 手牌里没有 " + id + " " + rec.Name;
		var steps = new List<string>();
		// 决定栖息地：指定优先；否则选当前鸟数最少的（同数按 森林→草原→湿地）
		string target = forced;
		if (!string.IsNullOrEmpty(target) && !habs.Contains(target))
			return "playcard: " + rec.Name + " 不能在 [" + target + "] 打出,可选 [" + string.Join("/", habs) + "]";
		if (string.IsNullOrEmpty(target) && habs.Count > 0)
		{
			int best = int.MaxValue;
			foreach (var h in habs)
			{
				int cnt = CountBirdsInHabitat(h);
				if (cnt < best) { best = cnt; target = h; }
			}
		}
		if (string.IsNullOrEmpty(target)) return "playcard: " + rec.Name + " 无可用栖息地";
		// 【避免重复点栖息地】由调用方判断当前是否已在目标行
		int tgtIdx = target == "森林" ? 0 : (target == "草原" ? 1 : 2);
		if (needSwitch)
		{
			if (tgtIdx == 0) steps.Add("go:ButtonForest");
			else if (tgtIdx == 1) steps.Add("go:ButtonGrass");
			else steps.Add("go:ButtonWetland");
			steps.Add("wait:1000");
		}
		// 不再做任何真实点击；NEXT 全部交给 Play 状态机，避免重复点
		steps.Add("wait:800");
		steps.Add("selectcard:" + goName);
		steps.Add("wait:800");
		steps.Add("go:" + goName);
		steps.Add("wait:800");
		EnqueueFlow(steps);
		string note = habs.Count > 1 ? "（该卡可选 " + string.Join("/", habs) + ",本次选 " + target + "）" : "";
		return "playcard 排队 " + rec.Name + "(" + id + ") 栖息地=" + target + note + " 步骤=" + steps.Count;
	}

	private static string UiSetColor(string arg)
	{
		int c;
		if (!int.TryParse(arg.Trim(), out c)) return "setcolor: 需要颜色(0-5)";
		MyColor = c;
		return "setcolor 我的颜色 = c" + c;
	}

	// 列出所有玩家的身份字段（区分双真人）
	private static string UiWho()
	{
		var sb = new StringBuilder("who");
		try
		{
			nint gs = DriverState();
			if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
			nint me = MyPlayerObj();
			int o2;
			string curId = FieldOff(RP(gs), "CurrentPlayerID", out o2) ? (Str(P(gs, o2)) ?? "") : "?";
			sb.Append(" CurrentPlayerID=" + curId + " 当前座位=" + FI(gs, "CurrentPlayerSlot"));
			int idx = 0;
			foreach (nint pl in Objs(FP(gs, "Players")))
			{
				if (!Ok(pl)) continue;
				int oi;
				string pid = FieldOff(RP(pl), "ID", out oi) ? (Str(P(pl, oi)) ?? "") : "?";
				int col = FI(pl, "Color");
				sb.Append(Environment.NewLine + "  [" + idx + "] ID=" + pid + " color=c" + col + (Ok(me) && pl == me ? "(我)" : ""));
				idx++;
			}
		}
		catch (Exception e) { sb.Append(" 异常:" + e.GetType().Name); }
		return sb.ToString();
	}

	private static string UiHabitSlots()
	{
		var sb = new StringBuilder("hslots");
		nint cls = ClassAny("", "CardSlot");
		if (cls == 0) return sb.Append(" 无 CardSlot 类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint sl in FindAllOf(cls))
		{
			if (!InHier(sl)) continue;
			string gn = SafeName(getName, getGoOf(sl)) ?? "";
			if (gn.IndexOf("Tray", StringComparison.OrdinalIgnoreCase) >= 0) continue;
			if (gn.IndexOf("Deck", StringComparison.OrdinalIgnoreCase) >= 0) continue;
			nint card = FieldObj(sl, "_card");
			n++;
			if (n > 20) break;
			sb.Append("\n  " + gn + " 占用=" + (Ok(card) ? "是" : "否"));
		}
		return sb.Append("\n  共 " + n + " 个").ToString();
	}

	// 点击槽位：hclick:<GO名>（如 Slot1 / Slot2），直接调 CardSlot.OnSelect
	private static string UiClickHabitSlot(string arg)
	{
		string want = (arg ?? "").Trim();
		if (want.Length == 0) return "hclick: 需要槽位名（Slot1/Slot2/...）";
		nint cls = ClassAny("", "CardSlot");
		if (cls == 0) return "hclick: 无 CardSlot 类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int hit = 0;
		foreach (nint sl in FindAllOf(cls))
		{
			if (!InHier(sl)) continue;
			string gn = SafeName(getName, getGoOf(sl)) ?? "";
			if (gn != want) continue;
			hit++;
			nint card = FieldObj(sl, "_card");
			if (Ok(card)) { continue; }   // 已占用，跳过
			nint m = il2cpp_class_get_method_from_name(RP(sl), "OnSelect", 1);
			if (m == 0) return "hclick: 无 OnSelect";
			il2cpp_runtime_invoke(m, sl, new nint[1] { MakePointerEventData() }, out nint e);
			return "hclick " + want + " 已点击 exc=" + e.ToString("X");
		}
		return "hclick: 未找到可用槽位 " + want + "（匹配 " + hit + " 个,均已被占用或不可见）";
	}

	// 选择第 idx 个骰子：决策.Dice[idx] → OnChosenDice(骰子对象)
	private static string UiPickDie(string arg)
	{
		int idx;
		if (!int.TryParse((arg ?? "").Trim(), out idx)) return "pickdie: 需要序号,例如 pickdie:0";
		nint d = 0;
		nint cls = ClassAny("", "GainFoodFromBirdFeeder_Decision");
		if (cls != 0)
		{
			foreach (nint o in FindAllOf(cls)) { if (InHier(o)) { d = o; break; } }
		}
		if (!Ok(d)) d = FindAnyDecision();
		if (!Ok(d)) return "pickdie: 当前没有决策对象（面板没开？先 act:food）";
		string cn2 = SafeClassName(RP(d)) ?? "?";
		int off;
		if (!FieldOffDeep(d, "Dice", out off)) return "pickdie: " + cn2 + " 没有 Dice 字段";
		nint arr = P(d, off);
		int n = ListLen(arr);
		if (n <= 0) return "pickdie: Dice 数组为空";
		if (idx < 0 || idx >= n) return "pickdie: 序号越界,Dice 共 " + n + " 个（0.." + (n - 1) + "）";
		nint die = ArrItem(arr, idx);
		if (!Ok(die)) return "pickdie: 第 " + idx + " 个骰子读不到";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		string dn = SafeName(getName, getGoOf(die)) ?? "?";
		nint m = il2cpp_class_get_method_from_name(RP(d), "OnChosenDice", 1);
		if (m == 0) return "pickdie: " + cn2 + " 没有 OnChosenDice/1";
		il2cpp_runtime_invoke(m, d, new nint[1] { die }, out nint exc);
		System.Threading.Thread.Sleep(250);
		int chosen = -1;
		int offC;
		if (FieldOffDeep(d, "ChosenDice", out offC)) chosen = ListLen(P(d, offC));
		int need = -1;
		if (FieldOffDeep(d, "amountToChoose", out offC)) need = I(d, offC);
		return "pickdie " + idx + " => " + dn + " exc=" + exc.ToString("X") + " 已选=" + chosen + "/" + need +
			(chosen >= 0 && need > 0 && chosen >= need ? "（选满,下一步确认）" : "");
	}

	// 窗口消息点击：不动光标、不抢焦点（比 mouse_event 温和）
	private static string UiMsgPress(string arg)
	{
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		if (GameWnd == IntPtr.Zero) return "msgpress: 没找到窗口";
		if (!GetClientRect(GameWnd, out var rc)) return "msgpress: 读不到客户区";
		int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
		int x = w / 2, y = h / 2;
		if (!string.IsNullOrEmpty(arg))
		{
			var parts = arg.Split(',');
			if (parts.Length == 2) { int.TryParse(parts[0], out x); int.TryParse(parts[1], out y); }
			else if (parts.Length == 2) { }
		}
		if (!string.IsNullOrEmpty(arg) && arg.StartsWith("r:"))
		{
			// r:0.5,0.5 相对坐标
			var pp = arg.Substring(2).Split(',');
			double rx = 0.5, ry = 0.5;
			if (pp.Length == 2) { double.TryParse(pp[0], out rx); double.TryParse(pp[1], out ry); }
			x = (int)(w * rx); y = (int)(h * ry);
		}
		int lp = ((y & 0xFFFF) << 16) | (x & 0xFFFF);
		PostMessage(GameWnd, 0x0200, 0, lp);   // WM_MOUSEMOVE
		System.Threading.Thread.Sleep(40);
		PostMessage(GameWnd, 0x0201, 1, lp);   // WM_LBUTTONDOWN
		System.Threading.Thread.Sleep(60);
		PostMessage(GameWnd, 0x0202, 0, lp);   // WM_LBUTTONUP
		return "msgpress client=" + w + "x" + h + " at " + x + "," + y + " (光标未移动)";
	}

	private static string UiReroll()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "reroll: 无决策";
		nint m = il2cpp_class_get_method_from_name(RP(d), "Reroll", 0);
		if (m == 0) return "reroll: 当前决策没有 Reroll/0";
		il2cpp_runtime_invoke(m, d, null, out nint e);
		return "reroll exc=" + e.ToString("X");
	}

	// 列出当前决策的方法名（参数个数），并可直接按字段名点击一个 Button 字段
	private static string UiMeths(string clsName)
	{
		nint d = 0;
		if (!string.IsNullOrEmpty(clsName))
		{
			nint cls = ClassAny("", clsName);
			if (cls == 0) return "meths: 没有类 " + clsName;
			foreach (nint c in FindAllOf(cls)) { if (Ok(c) && InHier(c)) { d = c; break; } }
			if (!Ok(d)) return "meths: " + clsName + " 没有活实例";
		}
		else d = CurrentDecision();
		if (!Ok(d)) return "meths: 无决策";
		var sb = new StringBuilder("meths[" + (SafeClassName(RP(d)) ?? "?") + "]");
		nint iter = 0;
		for (int i = 0; i < 120; i++)
		{
			nint m = il2cpp_class_get_methods(RP(d), ref iter);
			if (m == 0) break;
			string mn = CStr(il2cpp_method_get_name(m)) ?? "";
			if (mn.Length == 0 || mn.StartsWith("get_") || mn.StartsWith("set_")) continue;
			sb.Append("\n  " + mn + "/" + il2cpp_method_get_param_count(m));
		}
		return sb.ToString();
	}

	private static string UiPressField(string field)
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "pressfield: 无决策";
		int off;
		if (!FieldOffDeep(d, field, out off)) return "pressfield: 没有字段 " + field;
		nint btn = P(d, off);
		if (!Ok(btn)) return "pressfield: 字段 " + field + " 为空";
		string btnCls = SafeClassName(RP(btn)) ?? "";
		if (btnCls.IndexOf("Toggle", StringComparison.Ordinal) >= 0)
		{
			nint mt = il2cpp_class_get_method_from_name(RP(btn), "OnPointerClick", 1);
			if (mt != 0)
			{
				il2cpp_runtime_invoke(mt, btn, new nint[1] { MakePointerEventData() }, out nint et);
				return "pressfield " + field + " (Toggle) OnPointerClick exc=" + et.ToString("X");
			}
			nint ms = il2cpp_class_get_method_from_name(RP(btn), "set_isOn", 1);
			if (ms != 0)
			{
				il2cpp_runtime_invoke(ms, btn, new nint[1] { BoxBool(true) }, out nint es2);
				return "pressfield " + field + " (Toggle) set_isOn(true) exc=" + es2.ToString("X");
			}
		}
		nint mOnClick = FieldObj(btn, "m_OnClick");
		if (!Ok(mOnClick)) return "pressfield: " + field + " 没有 m_OnClick";
		nint inv = il2cpp_class_get_method_from_name(RP(mOnClick), "Invoke", 0);
		if (inv == 0) return "pressfield: 无 Invoke";
		il2cpp_runtime_invoke(inv, mOnClick, null, out nint e);
		return "pressfield " + field + " onClick exc=" + e.ToString("X");
	}

	// 安全版：只在已知 CardView 实例里按名字匹配后派发 OnPointerClick（不遍历 Transform / 不 GetComponents）
	private static string UiClickView(string goName)
	{
		string want = (goName ?? "").Trim();
		if (want.Length == 0) return "clickview: 需要名字";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		string[] classes = new string[] { "BirdCardView", "BonusCardView", "CardView" };
		foreach (string cn in classes)
		{
			nint cls = ClassAny("", cn);
			if (cls == 0) continue;
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				if (!Ok(RP(c))) continue;
				string cnChk = SafeClassName(RP(c)) ?? "";
				if (cnChk.IndexOf("CardView", StringComparison.Ordinal) < 0) continue;
				if (!Ok(getGoOf(c))) continue;
				string nm = SafeName(getName, getGoOf(c)) ?? "";
				if (nm != want && !nm.StartsWith(want, StringComparison.Ordinal)) continue;
				nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
				if (m == 0) continue;
				il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
				return "clickview " + nm + " (" + cn + ") exc=" + e.ToString("X");
			}
		}
		return "clickview: 没找到 " + want + " 对应的 CardView";
	}

	private static string UiClickBird(string idArg)
	{
		int id;
		if (!int.TryParse((idArg ?? "").Trim(), out id)) return "clickbird: 需要鸟 id";
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "clickbird: 无 BirdCardView 类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c) || !InHier(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
				// 名字匹配放宽：不同面板的卡名可能是 Green_Heron_77 / Green_Heron_77(Clone) / 带序号后缀，
				// 只要求包含 "_<id>" 且后面不是数字（避免 77 命中 770）。
					if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
			nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
			if (m == 0) return "clickbird: " + nm + " 没有 OnPointerClick";
			il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
			return "clickbird " + nm + " exc=" + e.ToString("X");
		}
		return "clickbird: 没有 id=" + id + " 的鸟卡";
	}

	// 用"第 N 个某类实例"或"指定 id 的鸟卡"作为参数调用当前决策的方法
	private static string UiDecObjByBird(string arg)
	{
		var parts = (arg ?? "").Split(':');
		if (parts.Length < 2) return "decbird: 用法 <方法名>:<鸟id>";
		string mn = parts[0].Trim();
		int id;
		if (!int.TryParse(parts[1].Trim(), out id)) return "decbird: id 不是整数";
		nint d = CurrentDecision();
		if (!Ok(d)) return "decbird: 无决策";
		nint m = il2cpp_class_get_method_from_name(RP(d), mn, 1);
		if (m == 0) return "decbird: 决策 " + (SafeClassName(RP(d)) ?? "?") + " 没有 " + mn + "/1";
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "decbird: 无 BirdCardView";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
			il2cpp_runtime_invoke(m, d, new nint[1] { c }, out nint e);
			return "decbird " + mn + "(" + nm + ") exc=" + e.ToString("X");
		}
		return "decbird: 没找到 id=" + id + " 的鸟卡";
	}

	private static string UiDecObjByIdx(string arg)
	{
		var parts = (arg ?? "").Split(':');
		if (parts.Length < 3) return "decobj: 用法 <方法名>:<类名>:<序号>";
		string mn = parts[0].Trim();
		string cn = parts[1].Trim();
		int idx;
		if (!int.TryParse(parts[2].Trim(), out idx)) return "decobj: 序号不是整数";
		nint d = CurrentDecision();
		if (!Ok(d)) return "decobj: 无决策";
		nint m = il2cpp_class_get_method_from_name(RP(d), mn, 1);
		if (m == 0) return "decobj: 没有 " + mn + "/1";
		nint cls = ClassAny("", cn);
		if (cls == 0) return "decobj: 没有类 " + cn;
		int i = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c)) continue;
			if (i++ != idx) continue;
			il2cpp_runtime_invoke(m, d, new nint[1] { c }, out nint e);
			return "decobj " + mn + "(" + cn + "#" + idx + ") exc=" + e.ToString("X");
		}
		return "decobj: " + cn + " 实例不足";
	}

	// 找到含关键词的 TMP，沿父链打印 GO 名与常见交互组件（只读）
	private static string UiAncestors(string keyword)
	{
		if (string.IsNullOrEmpty(keyword)) return "ancestors: 需要关键词";
		nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
		if (tmpCls == 0) tmpCls = ClassAny("", "TextMeshProUGUI");
		if (tmpCls == 0) return "ancestors: 找不到 TMP 类";
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint goCls = ClassAny("UnityEngine", "GameObject");
		nint getComp = il2cpp_class_get_method_from_name(goCls, "GetComponent", 1);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("ancestors[" + keyword + "]");
		foreach (nint c in FindAllOf(tmpCls))
		{
			if (!Ok(c) || !InHier(c)) continue;
			int moff;
			if (!FieldOff(RP(c), "m_text", out moff)) continue;
			string t = Str(P(c, moff));
			if (string.IsNullOrEmpty(t) || t.IndexOf(keyword, StringComparison.Ordinal) < 0) continue;
			nint tr = InvokeInstance0(getTr, c);
			for (int d = 0; d < 7 && Ok(tr); d++)
			{
				nint go = InvokeInstance0(getGo, tr);
				string nm = Ok(go) ? (SafeName(getName, go) ?? "?") : "?";
				sb.Append(Environment.NewLine + "  " + new string(' ', d * 2) + "[" + d + "] " + nm);
				if (Ok(go) && getComp != 0)
				{
					string[][] cand = new string[][]
					{
						new string[] { "", "MCButton" },
						new string[] { "UnityEngine.UI", "Button" },
						new string[] { "UnityEngine.EventSystems", "EventTrigger" },
						new string[] { "UnityEngine.UI", "Image" },
						new string[] { "UnityEngine", "CanvasGroup" },
						new string[] { "", "MeshButton" }
					};
					foreach (string[] cd in cand)
					{
						nint cls = ClassAny(cd[0], cd[1]);
						if (cls == 0) continue;
						nint ty = il2cpp_type_get_object(il2cpp_class_get_type(cls));
						if (ty == 0) continue;
						nint got = il2cpp_runtime_invoke(getComp, go, new nint[1] { ty }, out nint e1);
						if (Ok(got)) sb.Append(" [" + cd[1] + "]");
					}
				}
				tr = InvokeInstance0(getParent, tr);
			}
			break;
		}
		return sb.ToString();
	}

	// 查看 EventSystem 当前选中对象，并尝试用它的 Submit（空格/回车走的就是这条路）
	private static string UiSubmit(string mode)
	{
		nint esCls = ClassAny("UnityEngine.EventSystems", "EventSystem");
		if (esCls == 0) return "submit: 找不到 EventSystem 类";
		nint sel = 0;
		foreach (nint es in FindAllOf(esCls))
		{
			if (!Ok(es)) continue;
			int off;
			if (FieldOff(RP(es), "m_CurrentSelected", out off)) { sel = P(es, off); break; }
		}
		if (!Ok(sel)) return "submit: 当前没有选中对象（EventSystem.m_CurrentSelected 为空）";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		string nm = SafeName(getName, sel) ?? "?";
		var sb = new StringBuilder("submit: 当前选中=" + nm);
		if (string.IsNullOrEmpty(mode) || mode == "info")
		{
			sb.Append("（只查看；要执行用 command: submit:go）");
			return sb.ToString();
		}
		// 在选中对象上找 Button，调 OnSubmit / OnPointerClick
		nint btnCls = ClassAny("UnityEngine.UI", "Button");
		nint goCls = ClassAny("UnityEngine", "GameObject");
		nint getComp = il2cpp_class_get_method_from_name(goCls, "GetComponent", 1);
		if (btnCls != 0 && getComp != 0)
		{
			nint ty = il2cpp_type_get_object(il2cpp_class_get_type(btnCls));
			nint btn = il2cpp_runtime_invoke(getComp, sel, new nint[1] { ty }, out nint e0);
			if (Ok(btn))
			{
				nint m = il2cpp_class_get_method_from_name(RP(btn), "OnSubmit", 1);
				if (m != 0)
				{
					il2cpp_runtime_invoke(m, btn, new nint[1] { 0 }, out nint e1);
					sb.Append(" → OnSubmit(null) exc=" + e1.ToString("X"));
				}
				nint m2 = il2cpp_class_get_method_from_name(RP(btn), "OnPointerClick", 1);
				if (m2 != 0)
				{
					il2cpp_runtime_invoke(m2, btn, new nint[1] { MakePointerEventData() }, out nint e2);
					sb.Append(" → OnPointerClick exc=" + e2.ToString("X"));
				}
			}
			else sb.Append(" 选中对象上没有 Button");
		}
		return sb.ToString();
	}

	// 对任意类的活实例调用 0 参方法：call:<类名>:<方法名>
	private static string UiCall(string arg)
	{
		var parts = (arg ?? "").Split(':');
		if (parts.Length < 2) return "call: 用法 <类名>:<方法名>";
		string clsName = parts[0].Trim();
		string methName = parts[1].Trim();
		nint cls = ClassAny("", clsName);
		if (cls == 0) return "call: 没有类 " + clsName;
		nint inst = 0;
		foreach (nint c in FindAllOf(cls)) { if (Ok(c) && InHier(c)) { inst = c; break; } }
		if (!Ok(inst)) return "call: " + clsName + " 没有活实例";
		nint m = il2cpp_class_get_method_from_name(RP(inst), methName, 0);
		if (m == 0) return "call: " + clsName + " 没有方法 " + methName + "/0";
		il2cpp_runtime_invoke(m, inst, null, out nint e);
		return "call " + clsName + "." + methName + "() exc=" + e.ToString("X");
	}

	private static string UiAccept()
	{
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		if (GameWnd == IntPtr.Zero) return "accept: 找不到游戏窗口";
		SetForegroundWindow(GameWnd);
		System.Threading.Thread.Sleep(120);
		keybd_event(0x20, 0, 0, UIntPtr.Zero);
		System.Threading.Thread.Sleep(60);
		keybd_event(0x20, 0, 2, UIntPtr.Zero);
		System.Threading.Thread.Sleep(200);
		return "accept: 已发送 空格（关横幅）";
	}

	private static string UiClickGoSafe(string goName)
	{
		try { return " → " + (UiClickGo(goName) ?? ""); }
		catch (Exception ex) { return " → 点击异常 " + ex.GetType().Name; }
	}

	private static string UiHabRead()
	{
		int h = DetectHab();
		return "habread: 当前行=" + (h < 0 ? "未识别（提示文字没读到）" : h + "（" + (h == 0 ? "森林" : h == 1 ? "草原" : "湿地") + "）") + " 内部记录=" + CurHab;
	}

	private static string UiHabInit(string arg)
	{
		int v;
		if (!int.TryParse((arg ?? "").Trim(), out v) || v < 0 || v > 2) return "habinit: 需要 0(森林)/1(草原)/2(湿地)";
		CurHab = v;
		return "habinit: 当前行=" + v + "（森林0/草原1/湿地2）";
	}

	private static string UiHabSet(string arg)
	{
		int t;
		if (!int.TryParse((arg ?? "").Trim(), out t) || t < 0 || t > 2) return "habset: 需要 0(森林)/1(草原)/2(湿地)";
		int det = DetectHab();
		if (det >= 0) CurHab = det;          // 以实测为准
		if (CurHab < 0) return "habset: 还不知道当前行,先 habinit:<0-2>";
		if (CurHab == t) return "habset: 已经在目标行 " + t + ",不切换";
		string btn = t == 0 ? "ButtonForest" : (t == 1 ? "ButtonGrass" : "ButtonWetland");
		string clickRes = UiClickGoSafe(btn);
		System.Threading.Thread.Sleep(450);
		int after = DetectHab();
		CurHab = after >= 0 ? after : t;
		return "habset: 目标=" + t + "（点击 " + btn + "）" + clickRes + " 实测=" + (after < 0 ? "未识别" : after.ToString()) + (after == t ? " ✔" : " ✘");
	}

	private static string UiHabShow()
	{
		return "hab: 当前行=" + (CurHab < 0 ? "未知" : CurHab.ToString()) + "（森林0/草原1/湿地2）";
	}

	// 读主相机世界坐标（用于判断镜头停在哪一行：三行 y 不同）
	private static string UiCamPos()
	{
		nint camCls = ClassAny("UnityEngine", "Camera");
		if (camCls == 0) return "campos: 无 Camera 类";
		nint cam = 0;
		nint getMain = il2cpp_class_get_method_from_name(camCls, "get_main", 0);
		if (getMain != 0)
		{
			cam = il2cpp_runtime_invoke(getMain, 0, null, out nint e0);
		}
		if (!Ok(cam))
		{
			foreach (nint c in FindAllOf(camCls)) { if (Ok(c) && InHier(c)) { cam = c; break; } }
		}
		if (!Ok(cam)) return "campos: 没有相机实例";
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint tr = InvokeInstance0(getTr, cam);
		if (!Ok(tr)) return "campos: 相机没有 transform";
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getPos = il2cpp_class_get_method_from_name(trCls, "get_position", 0);
		if (getPos == 0) return "campos: 没有 get_position";
		nint boxed = il2cpp_runtime_invoke(getPos, tr, null, out nint e1);
		if (!Ok(boxed)) return "campos: 读位置失败 exc=" + e1.ToString("X");
		float x = F(boxed, 0), y = F(boxed, 4), z = F(boxed, 8);
		return "campos: x=" + x.ToString("0.00") + " y=" + y.ToString("0.00") + " z=" + z.ToString("0.00");
	}

	// 列出所有相机（名字 + 世界位置 + 正交/透视），找随镜头移动的那个
	private static string UiCams()
	{
		nint camCls = ClassAny("UnityEngine", "Camera");
		if (camCls == 0) return "cams: 无 Camera 类";
		var sb = new StringBuilder("cams");
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getPos = il2cpp_class_get_method_from_name(trCls, "get_position", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(camCls))
		{
			if (!Ok(c)) continue;
			nint go = getGoOf(c);
			string nm = Ok(go) ? (SafeName(getName, go) ?? "?") : "?";
			nint tr = InvokeInstance0(getTr, c);
			string pos = "?";
			if (Ok(tr) && getPos != 0)
			{
				nint boxed = il2cpp_runtime_invoke(getPos, tr, null, out nint e1);
				if (Ok(boxed)) pos = F(boxed, 0).ToString("0.0") + "," + F(boxed, 4).ToString("0.0") + "," + F(boxed, 8).ToString("0.0");
			}
			sb.Append(Environment.NewLine + "  " + nm + " pos=(" + pos + ") active=" + (InHier(c) ? 1 : 0));
		}
		return sb.ToString();
	}

	// 按"动作是否已就绪"来避免重复点栖息地按钮: food/egg/draw
	// 跳过当前能力窗口：先取消 ✓（ToggleNo），再 NEXT，再点确认里的「跳过」
	// 出牌支付：打开「更改」→ 按指定食物逐个点 → 试 NEXT 直到确认
	// 只读：当前“支付”行里已选的食物（FoodAboutToPay → FoodButton.FoodType + Image.enabled）
	// 手上每张牌的高亮信号（只读）：卡片子节点名+active，以及 Outline/Panel 上 Image 的 enabled/color
	// 手上每张牌的高亮信号（只读）：卡片直接子节点名 + 是否在层级 + Image.enabled/color
	// 手牌高亮信号（只读）：只扫手牌，递归 3 层，输出 active / Image(enabled,color) / CanvasGroup alpha
	// 单卡高亮探测（安全版）：只读指定 id 的卡片根节点 + 直接子节点的 Image 状态
	// 单卡高亮探测（多重判据一次抓全）：卡片 + 子节点（2 层）的 active / Image / CanvasGroup / Outline
	private static string UiCardHighlightOne(string arg)
	{
		var sb = new StringBuilder("hl " + arg);
		int want;
		if (!int.TryParse((arg ?? "").Trim(), out want) || want <= 0) return sb.Append(" 需要卡片id").ToString();
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return sb.Append(" 无 BirdCardView").ToString();
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint target = 0;
			foreach (nint v in FindAllOf(cls))
			{
				if (!Ok(v) || !InHier(v)) continue;
				nint go = getGoOf(v);
				if (!Ok(go) || !NativeAlive(go)) continue;
				string nm = SafeName(getName, go) ?? "";
				if (!nm.EndsWith("_" + want + "(Clone)", StringComparison.Ordinal)) continue;
				// hl 只认手牌区那一份克隆（同 id 在场景里可能有多个）
				nint trv = InvokeInstance0(compTr, v);
				if (!Ok(trv) || !AncestorNameContains(trv, "PlayerHand", 6)) continue;
				target = v; break;
			}
			if (!Ok(target)) return sb.Append(" 未找到手牌区该卡").ToString();
			nint goT = getGoOf(target);
			sb.Append(" card=" + (SafeName(getName, goT) ?? "?"));
			nint tr = InvokeInstance0(compTr, target);
			if (!Ok(tr)) return sb.Append(" 无 transform").ToString();
			FlowLog("hl id=" + want + " 开始读组件");
			HiComps(sb, goT);
			FlowLog("hl id=" + want + " 结束");
		}
		catch (Exception e) { sb.Append(" 异常:" + e.GetType().Name); }
		return sb.ToString();
	}

	// 只读：列出所有手牌的 SpriteOutline.IsShown（高亮判据候选）
	private static string UiHandHighlights()
	{
		var sb = new StringBuilder("hls");
		try
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return sb.Append(" 无 BirdCardView").ToString();
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint mbCls = ClassAny("UnityEngine", "MonoBehaviour");
			if (mbCls == 0) return sb.Append(" 无 MonoBehaviour").ToString();
			nint typeObj = il2cpp_type_get_object(il2cpp_class_get_type(mbCls));
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
			var ids = Eggs.MyHandIds();
			sb.Append(" hand=" + ids.Count);
			foreach (int id in ids)
			{
				nint target = 0;
				foreach (nint v in FindAllOf(cls))
				{
					if (!Ok(v) || !InHier(v)) continue;
					nint go0 = getGoOf(v);
					if (!Ok(go0) || !NativeAlive(go0)) continue;
					string nm = SafeName(getName, go0) ?? "";
					if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
					nint trv = InvokeInstance0(compTr, v);
					if (!Ok(trv) || !AncestorNameContains(trv, "PlayerHand", 6)) continue;
					target = v; break;
				}
				sb.Append("\n  #" + id + " " + BirdZh(id));
				if (!Ok(target)) { sb.Append(" 未找到手牌卡"); continue; }
				nint go = getGoOf(target);
				nint arr = il2cpp_runtime_invoke(m, go, new nint[2] { typeObj, BoxInt(1) }, out nint ex);
				if (ex != 0 || !Ok(arr)) { sb.Append(" 取组件失败"); continue; }
				int n = I(arr, 12);
				int found = 0;
				var flags = new List<string>();
				for (int i = 0; i < n; i++)
				{
					nint comp = Marshal.ReadInt32(arr.ToInt32() + 16 + i * 4);
					if (!Ok(comp)) continue;
					string cn = SafeClassName(RP(comp)) ?? "";
					if (cn.IndexOf("SpriteOutline", StringComparison.Ordinal) < 0) continue;
					found++;
					int off;
					if (FieldOffDeep(comp, "<IsShown>k__BackingField", out off)) flags.Add(I(comp, off) != 0 ? "1" : "0");
					else flags.Add("?");
				}
				sb.Append(" SpriteOutline=" + found + " IsShown=[" + string.Join(",", flags) + "]");
			}
			sb.Append("\n  （IsShown=1 即高亮）");
		}
		catch (Exception e) { sb.Append(" 异常:" + e.GetType().Name + " " + e.Message); }
		return sb.ToString();
	}

	// 只读高亮信号：一次 GetComponentsInChildren(MonoBehaviour,true) 取全部组件（与 TextsOfGoAny 同款，已在跑）
	// 输出：组件类统计 + Transform 位姿 + Image(sprite/color) + Outline(effect) + CanvasGroup(alpha)
	private static void HiComps(StringBuilder sb, nint go)
	{
		try
		{
			if (!Ok(go) || !NativeAlive(go)) { sb.Append(" 无卡片GO"); return; }
			nint mbCls = ClassAny("UnityEngine", "MonoBehaviour");
			if (mbCls == 0) { sb.Append(" 无 MonoBehaviour"); return; }
			nint typeObj = il2cpp_type_get_object(il2cpp_class_get_type(mbCls));
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
			if (m == 0) { sb.Append(" 无 GetComponentsInChildren"); return; }
			FlowLog("hl step1 调 GetComponentsInChildren");
			nint arr = il2cpp_runtime_invoke(m, go, new nint[2] { typeObj, BoxInt(1) }, out nint ex);
			if (ex != 0 || !Ok(arr)) { sb.Append(" 取组件失败 exc=" + ex.ToString("X")); return; }
			int n = I(arr, 12);
			FlowLog("hl step2 组件数=" + n);
			sb.Append(" 组件数=" + n);
			var hist = new Dictionary<string, int>();
			var lines = new List<string>();
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			for (int i = 0; i < n && i < 300; i++)
			{
				nint comp = Marshal.ReadInt32(arr.ToInt32() + 16 + i * 4);
				if (!Ok(comp)) continue;
				string full = SafeClassName(RP(comp)) ?? "?";
				string cn = full;
				int dot = cn.LastIndexOf('.');
				if (dot >= 0) cn = cn.Substring(dot + 1);
				if (hist.ContainsKey(cn)) hist[cn] = hist[cn] + 1; else hist[cn] = 1;
				int off;
				string extra = "";
				if (FieldOffDeep(comp, "m_Enabled", out off)) extra += " en=" + I(comp, off);
				if (cn == "RectTransform" || cn == "Transform")
				{
					if (FieldOffDeep(comp, "m_LocalPosition", out off))
						extra += " pos=(" + F(comp, off).ToString("F2") + "," + F(comp, off + 4).ToString("F2") + "," + F(comp, off + 8).ToString("F2") + ")";
					if (FieldOffDeep(comp, "m_LocalScale", out off))
						extra += " scale=(" + F(comp, off).ToString("F2") + "," + F(comp, off + 4).ToString("F2") + "," + F(comp, off + 8).ToString("F2") + ")";
				}
				else if (cn == "Outline" || cn == "Shadow")
				{
					if (FieldOffDeep(comp, "m_EffectColor", out off))
						extra += " effect=(" + F(comp, off).ToString("F2") + "," + F(comp, off + 4).ToString("F2") + "," + F(comp, off + 8).ToString("F2") + "," + F(comp, off + 12).ToString("F2") + ")";
				}
				else if (cn == "Image" || cn == "RawImage")
				{
					if (FieldOffDeep(comp, "m_Sprite", out off)) { nint sp = P(comp, off); if (Ok(sp)) extra += " sprite=" + (SafeName(getName, sp) ?? "?"); }
					if (FieldOffDeep(comp, "m_Color", out off))
						extra += " color=(" + F(comp, off).ToString("F2") + "," + F(comp, off + 4).ToString("F2") + "," + F(comp, off + 8).ToString("F2") + "," + F(comp, off + 12).ToString("F2") + ")";
				}
				else if (cn.IndexOf("SpriteOutline", StringComparison.Ordinal) >= 0)
				{
					if (FieldOffDeep(comp, "<IsShown>k__BackingField", out off)) extra += " IsShown=" + (I(comp, off) != 0 ? "1" : "0");
				}
				else if (cn == "CanvasGroup")
				{
					if (FieldOffDeep(comp, "m_Alpha", out off)) extra += " alpha=" + F(comp, off).ToString("F2");
				}
				else { continue; }
				if (lines.Count < 40) lines.Add(cn + extra);
			}
			var hs = new StringBuilder();
			foreach (var kv in hist) hs.Append(kv.Key + "×" + kv.Value + " ");
			sb.Append("\n  类统计: " + hs.ToString().TrimEnd());
			foreach (var ln in lines) sb.Append("\n  · " + ln);
			FlowLog("hl 类统计 " + hs.ToString().TrimEnd());
		}
		catch (Exception e) { sb.Append(" 异常:" + e.GetType().Name + " " + e.Message); }
	}

	// 递归打印子节点状态（最多 2 层，最多 12 个）
	private static void HiNodes(StringBuilder sb, nint tr, int depth)
	{
		if (depth > 2) return;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		for (int i = 0; i < 6; i++)
		{
			nint ch = ChildAt(tr, i);
			if (!Ok(ch)) break;
			nint cgo = getGoOf2(ch);
			if (!Ok(cgo) || !NativeAlive(cgo)) break;
			string cnm = SafeName(getName, cgo) ?? "";
			if (cnm.Length == 0) break;
			sb.Append("\n" + new string(' ', depth * 2) + "· " + cnm + " hier=" + (InHier(ch) ? 1 : 0));
			AppendState(sb, cgo);
			HiNodes(sb, ch, depth + 1);
		}
	}

	// 一次把一个 GameObject 上的可见性信号都读出来
	private static void AppendState(StringBuilder sb, nint go)
	{
		try
		{
			if (!Ok(go) || !NativeAlive(go)) return;
			nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponent", 1);
			if (gic != 0)
			{
				nint imgCls = ClassAny("UnityEngine.UI", "Image");
				if (imgCls != 0)
				{
					nint im = GetComp(gic, go, imgCls);
					if (Ok(im))
					{
						int eo; string en = "?";
						if (FieldOffDeep(im, "m_Enabled", out eo)) en = I(im, eo).ToString();
						string col = "";
						int co;
						if (FieldOffDeep(im, "m_Color", out co)) col = "(" + F(im, co).ToString("F2") + "," + F(im, co + 4).ToString("F2") + "," + F(im, co + 8).ToString("F2") + "," + F(im, co + 12).ToString("F2") + ")";
						sb.Append(" img=" + en + col);
					}
				}
				nint cgCls = ClassAny("UnityEngine", "CanvasGroup");
				if (cgCls != 0)
				{
					nint cg = GetComp(gic, go, cgCls);
					if (Ok(cg)) { int ao; if (FieldOffDeep(cg, "m_Alpha", out ao)) sb.Append(" alpha=" + F(cg, ao).ToString("F2")); }
				}
				nint olCls = ClassAny("UnityEngine.UI", "Outline");
				if (olCls != 0)
				{
					nint ol = GetComp(gic, go, olCls);
					if (Ok(ol))
					{
						int co2;
						if (FieldOffDeep(ol, "m_EffectColor", out co2)) sb.Append(" outline=(" + F(ol, co2).ToString("F2") + "," + F(ol, co2 + 4).ToString("F2") + "," + F(ol, co2 + 8).ToString("F2") + "," + F(ol, co2 + 12).ToString("F2") + ")");
					}
				}
			}
		}
		catch { }
	}

	private static nint GetComp(nint getComponent, nint go, nint cls)
	{
		try
		{
			if (!Ok(go) || !NativeAlive(go) || cls == 0) return IntPtr.Zero;
			nint typeObj = il2cpp_type_get_object(il2cpp_class_get_type(cls));
			nint r = il2cpp_runtime_invoke(getComponent, go, new nint[1] { typeObj }, out nint ex);
			return ex == IntPtr.Zero ? r : IntPtr.Zero;
		}
		catch { return IntPtr.Zero; }
	}


	private static string UiHandHighlight()
	{
		var sb = new StringBuilder("hi");
		try
		{
			var ids = Eggs.MyHandIds();
			sb.Append(" hand=" + ids.Count);
			nint cls = ClassAny("", "BirdCardView");
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint compTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			foreach (int id in ids)
			{
				sb.Append("\n  #" + id + " " + BirdZh(id));
				nint found = 0;
				foreach (nint v in FindAllOf(cls))
				{
					if (!Ok(v) || !InHier(v)) continue;
					nint go = getGoOf(v);
					string nm = Ok(go) ? (SafeName(getName, go) ?? "") : "";
					if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
					found = v; break;
				}
				if (!Ok(found)) { sb.Append(" 未找到卡片对象"); continue; }
				nint tr = InvokeInstance0(compTr, found);
				if (!Ok(tr)) { sb.Append(" 无 transform"); continue; }
				sb.Append(" children=" + ChildCount(tr));
				int n = 0;
				HiWalk(tr, 2, sb, ref n);
			}
		}
		catch (Exception e2) { sb.Append(" 异常:" + e2.GetType().Name); }
		return sb.ToString();
	}

	private static void HiWalk(nint tr, int depth, StringBuilder sb, ref int n)
	{
		if (!Ok(tr) || depth > 3 || n > 40) return;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint imgCls = ClassAny("UnityEngine.UI", "Image");
		nint cgCls = ClassAny("UnityEngine", "CanvasGroup");
		nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponent", 1);
		int cn = ChildCount(tr);
		for (int i = 0; i < cn; i++)
		{
			nint ch = ChildAt(tr, i);
			if (!Ok(ch)) continue;
			nint cgo = getGoOf2(ch);
			string cnm = Ok(cgo) ? (SafeName(getName, cgo) ?? "?") : "?";
			string pad = new string(' ', depth * 2);
			string extra = "";
			if (Ok(cgo))
			{
				if (imgCls != 0)
				{
					nint typeI = il2cpp_type_get_object(il2cpp_class_get_type(imgCls));
					nint im = il2cpp_runtime_invoke(gic, cgo, new nint[1] { typeI }, out nint exIm);
					if (Ok(im))
					{
						int eo; string en = "?";
						if (FieldOffDeep(im, "m_Enabled", out eo)) en = I(im, eo).ToString();
						string col = "";
						int co;
						if (FieldOffDeep(im, "m_Color", out co)) col = "(" + F(im, co).ToString("F2") + "," + F(im, co + 4).ToString("F2") + "," + F(im, co + 8).ToString("F2") + "," + F(im, co + 12).ToString("F2") + ")";
						extra += " img=" + en + col;
					}
				}
				if (cgCls != 0)
				{
					nint typeC = il2cpp_type_get_object(il2cpp_class_get_type(cgCls));
					nint cg = il2cpp_runtime_invoke(gic, cgo, new nint[1] { typeC }, out nint exCg);
					if (Ok(cg))
					{
						int ao;
						if (FieldOffDeep(cg, "m_Alpha", out ao)) extra += " alpha=" + F(cg, ao).ToString("F2");
					}
				}
			}
			sb.Append("\n" + pad + "· " + cnm + " active=" + (InHier(ch) ? 1 : 0) + extra);
			n++;
			HiWalk(ch, depth + 1, sb, ref n);
		}
	}

	private static string UiPayDump()
	{
		var sb = new StringBuilder("paydump");
		nint cls = ClassAny("", "FoodAboutToPay");
		if (cls == 0) return sb.Append(" 无 FoodAboutToPay 类").ToString();
		int idx = 0;
		foreach (nint fa in FindAllOf(cls))
		{
			if (!Ok(fa) || !InHier(fa)) continue;
			int fo;
			if (!FieldOffDeep(fa, "FoodButtons", out fo)) continue;
			nint lst = P(fa, fo);
			if (!Ok(lst)) continue;
			int cnt = I(lst, 12);
			nint items = P(lst, 8);
			for (int i = 0; i < cnt && i < 8; i++)
			{
				nint fb = P(items, 16 + i * 8);
				if (!Ok(fb)) continue;
				int ft = FI(fb, "<FoodType>k__BackingField");
				int io;
				string en = "?";
				if (FieldOffDeep(fb, "Image", out io))
				{
					nint im = P(fb, io);
					if (Ok(im)) { int eo; if (FieldOffDeep(im, "m_Enabled", out eo)) en = I(im, eo).ToString(); }
				}
				sb.Append("  [" + (idx++) + "] food=" + ft + " imgEnabled=" + en);
			}
		}
		return sb.ToString();
	}

	private static string UiPayFood(string arg)
	{
		var log = new StringBuilder("payfood");
		var map = new System.Collections.Generic.Dictionary<string, string> {
			{ "虫", "Invertebrate" }, { "麦", "Seed" }, { "果", "Fruit" },
			{ "鱼", "Fish" }, { "鼠", "Rodent" }, { "蜜", "Nectar" } };
		if (!string.IsNullOrEmpty(arg))
		{
			log.Append(" → 更改:" + UiClickGo("Change").Replace(Environment.NewLine, " "));
			Thread.Sleep(400);
			foreach (string raw in arg.Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries))
			{
				string f = raw.Trim();
				string en;
				if (!map.TryGetValue(f, out en)) { log.Append(" [" + f + ":不认识]"); continue; }
				string r = UiClickGo("ButtonInPanel_" + en).Replace(Environment.NewLine, " ");
				log.Append(" [" + f + ":" + (r.IndexOf("exc=0", StringComparison.Ordinal) >= 0 ? "ok" : r) + "]");
				Thread.Sleep(400);
			}
			for (int t = 0; t < 3; t++)
			{
				UiClickGo("NEXT");
				Thread.Sleep(800);
				string nw = UiNow();
				if (nw.IndexOf("PlayBird_Decision", StringComparison.Ordinal) < 0) { log.Append(" → NEXT 已生效(" + t + ")"); return log.ToString(); }
			}
			log.Append(" → NEXT 未生效(食物未满足/未选中)");
		}
		return log.ToString();
	}

	private static string UiSkipAbility()
	{
		return Entrypoint.SkipAbility();
	}

	// 安全版：反向遍历组件实例（不调 Transform 方法、不调 GetComponent），列出名字含关键词的组件
	private static string UiObjCompsSafe(string kw)
	{
		if (string.IsNullOrEmpty(kw)) return "objcomps: 需要关键词";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("objcomps[" + kw + "]");
		int hit = 0;
		string[][] kinds = new string[][]
		{
			new string[] { "", "MCButton" },
			new string[] { "UnityEngine.UI", "Button" },
			new string[] { "", "MeshButton" },
			new string[] { "", "BaseBirdCardView" },
			new string[] { "", "BirdCardView" },
			new string[] { "UnityEngine.UI", "Image" },
			new string[] { "UnityEngine.EventSystems", "EventTrigger" }
		};
		foreach (string[] kd in kinds)
		{
			nint cls = ClassAny(kd[0], kd[1]);
			if (cls == 0) continue;
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				nint go = getGoOf(c);
				if (!Ok(go)) continue;
				string nm = SafeName(getName, go) ?? "";
				if (nm.Length == 0 || nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
				sb.Append(Environment.NewLine + "  " + nm + "  ← " + kd[1]);
				hit++;
				if (hit > 20) break;
			}
			if (hit > 20) break;
		}
		if (hit == 0) sb.Append(" 没有名字含 " + kw + " 的组件实例");
		return sb.ToString();
	}

	// 只读：列出所有已加载类名中含关键词的类（用 il2cpp 反射，安全）
	private static string UiListClasses(string kw)
	{
		if (string.IsNullOrEmpty(kw)) kw = "Decision";
		var sb = new StringBuilder("classes[" + kw + "]");
		EnsureImages();
		var seen = new HashSet<string>();
		int hit = 0;
		foreach (nint img in Images)
		{
			if (!Ok(img)) continue;
			uint cc = 0;
			try { cc = il2cpp_image_get_class_count(img); } catch { continue; }
			for (uint k = 0; k < cc; k++)
			{
				nint cls = il2cpp_image_get_class(img, k);
				if (!Ok(cls)) continue;
				string nm = CStr(il2cpp_class_get_name(cls)) ?? "";
				if (nm.Length == 0 || nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
				if (!seen.Add(nm)) continue;
				sb.Append(Environment.NewLine + "  " + nm);
				hit++;
				if (hit >= 5000) break;
			}
			if (hit >= 5000) break;
		}
		sb.Append(Environment.NewLine + "共 " + hit + " 个");
		return sb.ToString();
	}

	// 从当前决策的【类结构】反推可操作面：UI 类型字段 + 操作类方法
	private static string UiDecApi()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "decapi: 当前没有决策";
		nint k = RP(d);
		string cls = SafeClassName(k) ?? "?";
		var sb = new StringBuilder("decapi[" + cls + "]");

		// 1) 字段：只列 UI / 数据类
		var fields = new StringBuilder();
		nint iter = 0;
		for (int i = 0; i < 200; i++)
		{
			nint fld = il2cpp_class_get_fields(k, ref iter);
			if (fld == 0) break;
			string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
			if (fn.Length == 0) continue;
			nint ft = il2cpp_field_get_type(fld);
			string tn = Ok(ft) ? (CStr(il2cpp_type_get_name(ft)) ?? "?") : "?";
			string low = tn.ToLowerInvariant();
			bool ui = low.Contains("toggle") || low.Contains("button") || low.Contains("cardview")
				|| low.Contains("image") || low.Contains("text") || low.Contains("list<");
			if (!ui) continue;
			fields.Append(Environment.NewLine + "    " + fn + " : " + tn);
		}
		sb.Append(Environment.NewLine + "  可交互字段:" + (fields.Length == 0 ? " 无" : ""));
		if (fields.Length > 0) sb.Append(fields);

		// 2) 方法：只列操作类
		var meths = new StringBuilder();
		nint mi = 0;
		for (int i = 0; i < 300; i++)
		{
			nint m = il2cpp_class_get_methods(k, ref mi);
			if (m == 0) break;
			string mn = CStr(il2cpp_method_get_name(m)) ?? "";
			if (mn.Length == 0) continue;
			bool op = mn.StartsWith("On") || mn.StartsWith("Accept") || mn.StartsWith("Select")
				|| mn.StartsWith("Submit") || mn.StartsWith("Finish") || mn.StartsWith("Commit")
				|| mn.StartsWith("Back") || mn.StartsWith("Start") || mn.StartsWith("Cancel");
			if (!op) continue;
			meths.Append(Environment.NewLine + "    " + mn + "/" + il2cpp_method_get_param_count(m));
		}
		sb.Append(Environment.NewLine + "  可调用方法:" + (meths.Length == 0 ? " 无" : ""));
		if (meths.Length > 0) sb.Append(meths);

		// 3) 推断
		string allFields = fields.ToString().ToLowerInvariant();
		string allMeths = meths.ToString().ToLowerInvariant();
		var hint = new StringBuilder();
		if (allFields.Contains("toggleno")) hint.Append(Environment.NewLine + "  ✔ 支持跳过: pressfield:toggleNo → NEXT → 弹窗点跳过");
		if (allFields.Contains("toggleforest") || allFields.Contains("toglegrassland")) hint.Append(Environment.NewLine + "  ✔ 有栖息地开关: pressfield:ToggleForest|ToggleGrassland|ToggleWetland");
		if (allMeths.Contains("ondeckselected")) hint.Append(Environment.NewLine + "  ✔ 可点牌堆: dec:OnDeckSelected");
		if (allMeths.Contains("oncardselected")) hint.Append(Environment.NewLine + "  ✔ 可选卡: clickview:<前缀>（点一次选中）");
		if (allMeths.Contains("onbirdselected")) hint.Append(Environment.NewLine + "  ✔ 可选鸟: ability_settle(action=bird:<id>)");
		if (allMeths.Contains("acceptbuttonclicked")) hint.Append(Environment.NewLine + "  ✔ 可确认: dec:AcceptButtonClicked");
		if (allMeths.Contains("submit")) hint.Append(Environment.NewLine + "  ✔ 有 Submit: dec:Submit");
		if (allMeths.Contains("finish")) hint.Append(Environment.NewLine + "  ✔ 有 Finish（跳过/收尾）");
		if (hint.Length == 0) hint.Append(Environment.NewLine + "  推断: 无特征字段/方法 → 先试 clickgo:NEXT");
		sb.Append(Environment.NewLine + "  推断操作面:" + hint);
		return sb.ToString();
	}

	// 只读：基类链（确认所有决策是否同一个父类）
	private static string UiBase(string clsName)
	{
		if (string.IsNullOrEmpty(clsName)) return "base: 需要类名";
		nint k = ClassAny("", clsName);
		if (k == 0) return "base: 没有类 " + clsName;
		var sb = new StringBuilder("base[" + (SafeClassName(k) ?? clsName) + "]");
		nint cur = k;
		for (int i = 0; i < 8; i++)
		{
			nint p = il2cpp_class_get_parent(cur);
			if (!Ok(p)) break;
			sb.Append(" → " + (SafeClassName(p) ?? "?"));
			cur = p;
		}
		return sb.ToString();
	}

	// 只读：把当前决策读成结构化档案（标量读值、集合读数量，不深入对象）
	private static string UiDecProbe2()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "decprobe: 当前没有决策";
		nint k = RP(d);
		string cls = SafeClassName(k) ?? "?";
		var sb = new StringBuilder("decprobe[" + cls + "]");
		nint par = il2cpp_class_get_parent(k);
		sb.Append(Environment.NewLine + "  父类: " + (Ok(par) ? (SafeClassName(par) ?? "?") : "无"));
		string pr = FindPromptText("产下") ?? FindPromptText("选择") ?? FindPromptText("获得") ?? FindPromptText("抽取");
		sb.Append(Environment.NewLine + "  提示: " + (pr == null ? "?" : pr.Replace("\n", " ").Trim()));
		int need = -1;
		string needName = "";
		var fieldsSb = new StringBuilder();
		nint iter = 0;
		int nf = 0;
		for (int i = 0; i < 200; i++)
		{
			nint fld = il2cpp_class_get_fields(k, ref iter);
			if (fld == 0) break;
			string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
			if (fn.Length == 0) continue;
			nint ft = il2cpp_field_get_type(fld);
			string tn = Ok(ft) ? (CStr(il2cpp_type_get_name(ft)) ?? "?") : "?";
			int off = il2cpp_field_get_offset(fld);
			string val = "";
			try
			{
				if (tn.IndexOf("Boolean", StringComparison.Ordinal) >= 0 && off >= 0)
					val = (Marshal.ReadByte((nint)(d.ToInt32() + off)) != 0) ? "true" : "false";
				else if (tn.IndexOf("Int32", StringComparison.Ordinal) >= 0 && off >= 0)
				{
					int v = Marshal.ReadInt32((nint)(d.ToInt32() + off));
					val = v.ToString();
					string low = fn.ToLowerInvariant();
					if ((low.Contains("amount") || low.Contains("count") || low.Contains("need") || low.Contains("choose")
						|| low.Contains("remaining") || low.Contains("left") || low.Contains("max")) && v >= 0)
					{
						if (need < 0 || v > need) { need = v; needName = fn; }
					}
				}
				else if (tn.IndexOf("List", StringComparison.Ordinal) >= 0 && off >= 0)
				{
					nint lst = Marshal.ReadInt32((nint)(d.ToInt32() + off));
					if (Ok(lst)) { int cnt = I(lst, 12); val = "count=" + cnt; }
				}
			}
			catch { val = "?"; }
			string low2 = tn.ToLowerInvariant();
			bool interesting = low2.Contains("toggle") || low2.Contains("button") || low2.Contains("cardview")
				|| low2.Contains("list") || val.Length > 0;
			if (!interesting) continue;
			fieldsSb.Append(Environment.NewLine + "    " + fn + " : " + tn + (val.Length > 0 ? " = " + val : ""));
			nf++;
		}
		sb.Append(Environment.NewLine + "  字段(" + nf + "):");
		if (fieldsSb.Length > 0) sb.Append(fieldsSb);
		sb.Append(Environment.NewLine + "  推断: Need=" + (need >= 0 ? need + " (" + needName + ")" : "未知"));
		return sb.ToString();
	}

	// 只读：完整窗口说明书（提示 + 字段值 + 带参数类型的方法）
	private static string UiWindow()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "window: 当前没有决策（可能是全屏层,试 accept）";
		nint k = RP(d);
		string cls = SafeClassName(k) ?? "?";
		nint par = il2cpp_class_get_parent(k);
		var sb = new StringBuilder("[窗口]" + cls);
		sb.Append(Environment.NewLine + "父类: " + (Ok(par) ? (SafeClassName(par) ?? "?") : "无"));
		string pr = VisiblePrompt(d);
		sb.Append(Environment.NewLine + "界面文本: " + (pr == null ? "（没读到）" : pr.Replace("\\n", " ")));

		// 字段（沿父类链合并，去重）
		sb.Append(Environment.NewLine + "字段:");
		int nf = 0;
		var seenF = new HashSet<string>();
		nint ck = k;
		for (int depth = 0; depth < 4 && Ok(ck); depth++)
		{
			nint iter = 0;
			for (int i = 0; i < 200; i++)
			{
				nint fld = il2cpp_class_get_fields(ck, ref iter);
				if (fld == 0) break;
				string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
				if (fn.Length == 0 || !seenF.Add(fn)) continue;
			nint ft = il2cpp_field_get_type(fld);
			string tn = Ok(ft) ? (CStr(il2cpp_type_get_name(ft)) ?? "?") : "?";
			int off = il2cpp_field_get_offset(fld);
			string val = "";
			try
			{
				if (tn.IndexOf("Int32", StringComparison.Ordinal) >= 0 && off >= 0)
					val = " = " + Marshal.ReadInt32((nint)(d.ToInt32() + off));
				else if (tn.IndexOf("Boolean", StringComparison.Ordinal) >= 0 && off >= 0)
					val = " = " + ((Marshal.ReadByte((nint)(d.ToInt32() + off)) != 0) ? "true" : "false");
				else if (tn.IndexOf("List", StringComparison.Ordinal) >= 0 && off >= 0)
				{
					nint lst = Marshal.ReadInt32((nint)(d.ToInt32() + off));
					if (Ok(lst)) val = " count=" + I(lst, 12);
				}
			}
			catch { }
			string low = tn.ToLowerInvariant();
			bool show = low.Contains("toggle") || low.Contains("button") || low.Contains("cardview")
				|| low.Contains("list") || val.Length > 0;
			if (!show) continue;
			sb.Append(Environment.NewLine + "  " + fn + " : " + tn + val);
			nf++;
			}
			ck = il2cpp_class_get_parent(ck);
		}
		if (nf == 0) sb.Append(" 无");

		// 方法（带参数类型）
		sb.Append(Environment.NewLine + "方法:");
		nint mi = 0;
		int nm = 0;
		for (int i = 0; i < 400; i++)
		{
			nint m = il2cpp_class_get_methods(k, ref mi);
			if (m == 0) break;
			string mn = CStr(il2cpp_method_get_name(m)) ?? "";
			if (mn.Length == 0 || mn.StartsWith("get_") || mn.StartsWith("set_")) continue;
			bool op = mn.StartsWith("On") || mn.StartsWith("Accept") || mn.StartsWith("Select")
				|| mn.StartsWith("Submit") || mn.StartsWith("Finish") || mn.StartsWith("Commit")
				|| mn.StartsWith("Reroll") || mn.StartsWith("Gain") || mn.StartsWith("Draw")
				|| mn.StartsWith("Lay") || mn.StartsWith("Back") || mn.StartsWith("Start")
				|| mn.StartsWith("Tuck") || mn.StartsWith("Discard") || mn.StartsWith("Move")
				|| mn.StartsWith("Refresh") || mn.StartsWith("Cancel");
			if (!op) continue;
			int pc = il2cpp_method_get_param_count(m);
			var ps2 = new StringBuilder();
			for (int pi = 0; pi < pc; pi++)
			{
				nint pt = il2cpp_method_get_param(m, (uint)pi);
				string ptn = Ok(pt) ? (CStr(il2cpp_type_get_name(pt)) ?? "?") : "?";
				if (pi > 0) ps2.Append(", ");
				ps2.Append(ptn);
			}
			sb.Append(Environment.NewLine + "  " + mn + "(" + ps2 + ")");
			nm++;
		}
		if (nm == 0) sb.Append(" 无");
		string tw = UiTwoStep();
		if (tw.IndexOf("不是两段式", StringComparison.Ordinal) < 0) sb.Append(Environment.NewLine + tw);
		return sb.ToString();
	}

	// 两段式窗口分析：XxxToYyy_Decision
	private static string UiTwoStep()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "twostep: 没有决策";
		string cls = SafeClassName(RP(d)) ?? "?";
		string body = cls;
		if (body.EndsWith("_Decision")) body = body.Substring(0, body.Length - 9);
		// To / And 都表示"两次动作拼接"（区分大小写,避开 Random 里的 and）
		int ti = body.IndexOf("To", StringComparison.Ordinal);
		string sep = "To";
		if (ti <= 0) { ti = body.IndexOf("And", StringComparison.Ordinal); sep = "And"; }
		if (ti <= 0 || ti >= body.Length - 2)
			return "twostep[" + cls + "] 不是两段式（没有 AToB / AAndB 结构）\n" + "单步操作: " + InferStep(body);
		string a = body.Substring(0, ti);
		string b = body.Substring(ti + sep.Length);
		if (body.StartsWith("Repeat", StringComparison.Ordinal))
		{
			var rb = new StringBuilder("twostep[" + cls + "]");
			rb.Append(Environment.NewLine + "  类型: [重复他人能力]需要嵌套结算");
			rb.Append(Environment.NewLine + "  步骤:");
			rb.Append(Environment.NewLine + "    1) 点本栖息地另一只带" + (body.Contains("Predator") ? "骷髅/猛禽" : "棕色") + "能力的鸟（clickbird:<id>）");
			rb.Append(Environment.NewLine + "    2) 递归结算被选中那只鸟的能力（回到 SettleAbilityChain）");
			rb.Append(Environment.NewLine + "    3) 返回后,继续从右到左结算本行剩余能力");
			rb.Append(Environment.NewLine + "  注意: 目标鸟必须排除自己");
			return rb.ToString();
		}
		if (body.StartsWith("Gain", StringComparison.Ordinal) && body.Contains("May"))
		{
			var mb = new StringBuilder("twostep[" + cls + "]");
			mb.Append(Environment.NewLine + "  类型: [May=条件判断]先检查条件是否满足");
			mb.Append(Environment.NewLine + "    条件满足 → 可选: 缓存 or 保留（二选一,看字段）");
			mb.Append(Environment.NewLine + "    条件不满足 → 只能跳过（ability_settle(action=skip)）");
			mb.Append(Environment.NewLine + "  判断依据: 投食器里有没有对应食物（feeder 读数）");
			return mb.ToString();
		}
		var sb = new StringBuilder("twostep[" + cls + "]");
		sb.Append(Environment.NewLine + "  结构: [" + a + "] → (" + sep + ") → [" + b + "]");
		sb.Append(Environment.NewLine + "  第1步: " + InferStep(a));
		sb.Append(Environment.NewLine + "  中间: clickgo:NEXT（提交第1步,进入第2步）");
		sb.Append(Environment.NewLine + "  第2步: " + InferStep(b));
		sb.Append(Environment.NewLine + "  收尾: 第2步做完再 clickgo:NEXT");
		return sb.ToString();
	}

	// 命令：查看当前窗口的额度状态
	private static string UiQuota()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "quota: 当前没有决策";
		string cls = SafeClassName(RP(d)) ?? "?";
		var q = Quota.Read(d);
		var sb = new StringBuilder("quota[" + cls + "]");
		sb.Append(Environment.NewLine + "  " + q.Describe());
		sb.Append(Environment.NewLine + "  是否满足: " + (q.Satisfied ? "是 ✓" : "否 ✗（现在点继续会弹跳过窗）"));
		if (!q.Satisfied) sb.Append(Environment.NewLine + "  " + Quota.AskMessage(d, "").Replace(Environment.NewLine, Environment.NewLine + "  "));
		return sb.ToString();
	}

	// dump_abilities：把当前场景里所有鸟卡的能力文本收集进缓存
	// beakdump：导出全部鸟的喙朝向 + 能力头（一次读 BirdData，不依赖界面/解锁/分页）
	private static string UiBeakDump()
	{
		var ids = new List<int>();
		var map = new Dictionary<int, int[]>();
		for (int id = 1; id <= 700; id++)
		{
			nint bd = BirdDataById(id);
			if (!Ok(bd)) continue;
			int beak = FI(bd, "<BeakDirection>k__BackingField");
			int header = FI(bd, "<BirdPowerHeader>k__BackingField");
			int power = FI(bd, "<PowerType>k__BackingField");
			if (beak < 0 && header < 0) continue;
			ids.Add(id);
			map[id] = new int[] { beak, header, power };
		}
		var sb = new StringBuilder("{");
		bool first = true;
		foreach (int id in ids)
		{
			if (!first) sb.Append(",");
			first = false;
			sb.Append("\"").Append(id).Append("\":{\"beak\":").Append(map[id][0])
			  .Append(",\"header\":").Append(map[id][1])
			  .Append(",\"power\":").Append(map[id][2]).Append("}");
		}
		sb.Append("}");
		try { File.WriteAllText(Path.Combine(OutDir, "beak.json"), sb.ToString()); } catch { }
		return "beakdump: " + ids.Count + " 条 → lionfish/beak.json";
	}

	private static string UiDumpAbilities()
	{
		LoadAbilityCache();
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "dump_abilities: 没有 BirdCardView 类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int found = 0, added = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c) || !InHier(c)) continue;
			if ((SafeClassName(RP(c)) ?? "").IndexOf("BirdCardView", StringComparison.Ordinal) < 0) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			int us = nm.LastIndexOf('_');
			if (us <= 0) continue;
			int id;
			if (!int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id) || id <= 0) continue;
			found++;
			if (AbilityCache.ContainsKey(id)) continue;
			string t = CardAbilityText(id);
			if (string.IsNullOrEmpty(t)) continue;
			AbilityCache[id] = t;
			added++;
		}
		SaveAbilityCache();
		return "dump_abilities: 场景内 " + found + " 张卡,新增 " + added + " 条,缓存共 " + AbilityCache.Count + " 条 → " + AbilityCachePath();
	}

	// ================= 启动自检 =================
	// 检查关键类/字段/UI 对象是否还在（游戏更新后一眼看出哪里坏了）
	private static string UiSelfCheck(bool verbose)
	{
		var sb = new StringBuilder("selfcheck");
		int ok = 0, miss = 0;
		var missList = new StringBuilder();

		Action<string, nint> checkCls = (label, p) =>
		{
			if (Ok(p)) { ok++; if (verbose) sb.Append(Environment.NewLine + "  ✔ " + label); }
			else { miss++; missList.Append(Environment.NewLine + "  ✘ 类缺失: " + label); }
		};
		Action<string, nint, string> checkField = (label, cls, fname) =>
		{
			if (!Ok(cls)) { miss++; missList.Append(Environment.NewLine + "  ✘ 无法检查字段(类缺失): " + label + "." + fname); return; }
			bool found = false;
			nint cur = cls;
			for (int depth = 0; depth < 4 && Ok(cur); depth++)      // 沿父类链找（字段常定义在基类）
			{
				nint it = 0;
				for (int i = 0; i < 300; i++)
				{
					nint fld = il2cpp_class_get_fields(cur, ref it);
					if (fld == 0) break;
					if ((CStr(il2cpp_field_get_name(fld)) ?? "") == fname) { found = true; break; }
				}
				if (found) break;
				cur = il2cpp_class_get_parent(cur);
			}
			if (found) { ok++; if (verbose) sb.Append(Environment.NewLine + "  ✔ " + label + "." + fname); }
			else { miss++; missList.Append(Environment.NewLine + "  ✘ 字段缺失: " + label + "." + fname); }
		};

		// —— 核心类
		nint decisionCls = ClassAny("", "Decision");
		checkCls("Decision", decisionCls);
		nint gsCls = ClassAny("", "GameState");
		checkCls("GameState", gsCls);
		// 用运行时真实玩家对象的类（ClassAny("Player") 可能匹配到别的同名类）
		nint me0 = MyPlayerObj();
		nint playerCls = Ok(me0) ? RP(me0) : ClassAny("", "Player");
		checkCls("Player(" + (Ok(playerCls) ? (SafeClassName(playerCls) ?? "?") : "?") + ")", playerCls);
		nint birdCls = ClassAny("", "Bird");
		checkCls("Bird", birdCls);
		checkCls("DrawBirds_Decision", ClassAny("", "DrawBirds_Decision"));
		checkCls("LayEggsOnMats_Decision", ClassAny("", "LayEggsOnMats_Decision"));
		checkCls("GainFoodFromBirdFeeder_Decision", ClassAny("", "GainFoodFromBirdFeeder_Decision"));
		checkCls("SkipPower_Popup", ClassAny("", "SkipPower_Popup"));
		checkCls("BirdCardView", ClassAny("", "BirdCardView"));

		// —— 关键字段
		checkField("GameState", gsCls, "Players");
		checkField("GameState", gsCls, "BirdFeederState");
		checkField("GameState", gsCls, "Scores");
		checkField("Player", playerCls, "BirdCards");
		checkField("Player", playerCls, "TokensLeft");
		checkField("Player", playerCls, "_hf");
		checkField("Bird", birdCls, "id");
		checkField("Bird", birdCls, "eggs");
		checkField("DrawBirds_Decision", ClassAny("", "DrawBirds_Decision"), "_amountToChoose");
		checkField("DrawBirds_Decision", ClassAny("", "DrawBirds_Decision"), "_cardsTakenFromTray");
		checkField("DrawBirds_Decision", ClassAny("", "DrawBirds_Decision"), "_cardsDrawnFromDeck");

		// —— 运行时对象（需要有对局）
		nint gs = DriverState();
		if (Ok(gs))
		{
			bool hasDeck = Ok(FieldObj(gs, "BirdsDeckState"));
			if (hasDeck) { ok++; if (verbose) sb.Append(Environment.NewLine + "  ✔ BirdsDeckState(运行时)"); }
			else { miss++; missList.Append(Environment.NewLine + "  ✘ BirdsDeckState 读不到"); }
		}
		else
		{
			sb.Append(Environment.NewLine + "  (未开局,运行时对象跳过)");
		}

		sb.Append(Environment.NewLine + "结果: " + ok + " 项正常, " + miss + " 项异常");
		if (miss > 0) sb.Append(missList);
		string report = sb.ToString();
		try
		{
			Directory.CreateDirectory(OutDir);
			File.WriteAllText(Path.Combine(OutDir, "selfcheck.log"),
				DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + report);
		}
		catch { }
		return report;
	}

	// 诊断：列出某张卡牌 GO 下所有 TMP 文本（不筛选），看结构
	private static string UiCardTexts(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "cardtexts: 需要卡牌 id";
		if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
		string en;
		if (!BirdEn.TryGetValue(id, out en) || string.IsNullOrEmpty(en)) return "cardtexts: 没有英文名 id=" + id;
		string goName = en + "(Clone)";
		var sb = new StringBuilder("cardtexts[" + id + " " + BirdZh(id) + " go=" + goName + "]");
		var tmpClasses = new List<nint>();
		nint c1 = ClassAny("TMPro", "TextMeshPro");
		if (c1 != 0) tmpClasses.Add(c1);
		nint c2 = ClassAny("TMPro", "TextMeshProUGUI");
		if (c2 != 0) tmpClasses.Add(c2);
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint cls in tmpClasses)
		{
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				int off;
				if (!FieldOff(RP(c), "m_text", out off)) continue;
				string t = Str(P(c, off));
				if (string.IsNullOrEmpty(t)) continue;
				string cl = CleanRich(t).Trim();
				if (cl.Length == 0) continue;
				// 父链是否含该卡
				bool hit = false;
				string chain = "";
				nint tr = InvokeInstance0(getTr, c);
				for (int d = 0; d < 6 && Ok(tr); d++)
				{
					nint go = InvokeInstance0(getGo, tr);
					string nm = Ok(go) ? (SafeName(getName, go) ?? "") : "";
					if (chain.Length < 60) chain += (chain.Length > 0 ? "<" : "") + nm;
					if (nm == goName) { hit = true; break; }
					tr = InvokeInstance0(getParent, tr);
				}
				if (!hit) continue;
				sb.Append(Environment.NewLine + "  [" + (n++) + "] " + cl + "   @链:" + chain);
				if (n >= 18) break;
			}
			if (n >= 18) break;
		}
		if (n == 0) sb.Append(Environment.NewLine + "  （没有找到父链含该 GO 的文本）");
		return sb.ToString();
	}

	// 诊断：某张卡的 能力 term / 翻译 / 已渲染文本 / 参数，用于对比
	private static string UiPowerView(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "powerview: 需要卡牌 id";
		if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
		string en;
		if (!BirdEn.TryGetValue(id, out en) || string.IsNullOrEmpty(en)) return "powerview: 没有英文名 id=" + id;
		string goName = en + "(Clone)";
		nint vcls = ClassAny("", "BirdCardView");
		if (vcls == 0) return "powerview: 没有 BirdCardView 类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("powerview[" + id + " " + BirdZh(id) + "]");
		foreach (nint v in FindAllOf(vcls))
		{
			if (!Ok(v) || !InHier(v)) continue;
			string vgo = SafeName(getName, getGoOf(v)) ?? "";
			if (vgo != goName) continue;
			nint pw = CompOfField(v, "BirdPower");
			string term = Ok(pw) ? PropString(pw, "mTerm") : null;
			sb.Append(Environment.NewLine + "  BirdPower.mTerm = " + (term ?? "(空)"));
			string tr = string.IsNullOrEmpty(term) ? null : Translate(term);
			sb.Append(Environment.NewLine + "  Translate()    = " + (tr ?? "(空)"));
			nint ph = CompOfField(v, "BirdPowerHeader");
			string hterm = Ok(ph) ? PropString(ph, "mTerm") : null;
			sb.Append(Environment.NewLine + "  Header.mTerm   = " + (hterm ?? "(空)") + "  → " + (string.IsNullOrEmpty(hterm) ? "" : (Translate(hterm) ?? "")));
			nint tm = CompOfField(v, "BirdPowerTextMesh");
			int off;
			sb.Append(Environment.NewLine + "  已渲染TextMesh = " + (Ok(tm) && FieldOff(RP(tm), "m_text", out off) ? (Str(P(tm, off)) ?? "(空)") : "(无/空)"));
			// 参数管理器内容
			nint pm = CompOfField(v, "BirdPowerTextParameter");
			if (Ok(pm))
			{
				sb.Append(Environment.NewLine + "  Params:");
				nint it = 0;
				for (int i = 0; i < 30; i++)
				{
					nint fld = il2cpp_class_get_fields(RP(pm), ref it);
					if (fld == 0) break;
					string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(fld))) ?? "";
					int fo = il2cpp_field_get_offset(fld);
					string val = "";
					if (tn.IndexOf("List") >= 0)
					{
						nint lst = P(pm, fo);
						if (Ok(lst)) val = "count=" + I(lst, 12);
					}
					sb.Append(Environment.NewLine + "    " + fn + " : " + tn + (val.Length > 0 ? " " + val : ""));
				}
			}
			else sb.Append(Environment.NewLine + "  Params: (无组件)");
			break;
		}
		return sb.ToString();
	}

	// 诊断：能力样式（触发时机 term / 颜色 / 卡面图标 sprite 名）
	private static string UiPowerStyle(string arg)
	{
		int id;
		if (!int.TryParse((arg ?? "").Trim(), out id) || id <= 0) return "powerstyle: 需要卡牌 id";
		if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
		string en;
		if (!BirdEn.TryGetValue(id, out en) || string.IsNullOrEmpty(en)) return "powerstyle: 没有英文名 id=" + id;
		string goName = en + "(Clone)";
		nint vcls = ClassAny("", "BirdCardView");
		if (vcls == 0) return "powerstyle: 无 BirdCardView";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("powerstyle[" + id + " " + BirdZh(id) + "]");
		foreach (nint v in FindAllOf(vcls))
		{
			if (!Ok(v) || !InHier(v)) continue;
			if ((SafeName(getName, getGoOf(v)) ?? "") != goName) continue;
			// Header term
			nint ph = CompOfField(v, "BirdPowerHeader");
			if (Ok(ph))
			{
				string ht = PropString(ph, "mTerm");
				sb.Append(Environment.NewLine + "  Header.mTerm = " + (ht ?? "(空)") + "  → " + (string.IsNullOrEmpty(ht) ? "" : (Translate(ht) ?? "(翻译空)")));
				// 不再对组件自身调 CompOfField（会对无效指针走字段遍历 → AV，已崩过一次）
			}
			break;
		}
		// 卡面图标 sprite（遍历 Image，父链匹配该卡）
		nint imgCls = ClassAny("UnityEngine.UI", "Image");
		if (imgCls != 0)
		{
			nint compCls = ClassAny("UnityEngine", "Component");
			nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
			nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
			nint trCls = ClassAny("UnityEngine", "Transform");
			nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
			nint getSprite = 0;
			if (Ok(imgCls)) getSprite = il2cpp_class_get_method_from_name(imgCls, "get_sprite", 0);   // 类指针必须先校验,否则 AV
			nint sprCls = ClassAny("UnityEngine", "Sprite");
			nint sprName = sprCls != 0 ? il2cpp_class_get_method_from_name(sprCls, "get_name", 0) : 0;
			sb.Append(Environment.NewLine + "  卡面 Image sprite:");
			int cnt = 0;
			foreach (nint im in FindAllOf(imgCls))
			{
				if (!Ok(im) || !InHier(im)) continue;
				bool hit = false;
				string chain = "";
				nint tr = InvokeInstance0(getTr, im);
				for (int d = 0; d < 5 && Ok(tr); d++)
				{
					nint go = InvokeInstance0(getGo, tr);
					string nm = Ok(go) ? (SafeName(getName, go) ?? "") : "";
					if (chain.Length < 50) chain += (chain.Length > 0 ? "<" : "") + nm;
					if (nm == goName) { hit = true; break; }
					tr = InvokeInstance0(getParent, tr);
				}
				if (!hit) continue;
				string spr = "?";
				if (getSprite != 0 && sprName != 0)
				{
					nint s = il2cpp_runtime_invoke(getSprite, im, null, out nint e1);
					if (Ok(s)) spr = SafeName(sprName, s) ?? "?";
				}
				sb.Append(Environment.NewLine + "    " + spr + "   @链:" + chain);
				if (++cnt >= 10) break;
			}
			if (cnt == 0) sb.Append(" (无)");
		}
		return sb.ToString();
	}

	// 诊断：列出取食面板里每个骰子的 Renderer.sprite 原始名 + 各 Sprite 字段指向
	private static string UiDiceFaces()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "diceface: 没有决策";
		var sb = new StringBuilder("diceface[" + (SafeClassName(RP(d)) ?? "?") + "]");
		// 1) 先看 Dice 字段（可能来自父类）
		int off;
		bool hasDice = FieldOffDeep(d, "Dice", out off);
		sb.Append(Environment.NewLine + "  Dice字段: " + (hasDice ? "有" : "无"));
		if (hasDice)
		{
			nint arr = P(d, off);
			int n = Ok(arr) ? I(arr, 12) : 0;
			bool isArr = (SafeClassName(RP(arr)) ?? "").IndexOf("List", StringComparison.Ordinal) < 0;
			nint itemsBase = arr;
			if (!isArr) { itemsBase = P(arr, 8); }
			sb.AppendLine("  Dice列表: " + n + " 个 (数组=" + isArr + ")");
			nint sprCls = ClassAny("UnityEngine", "Sprite");
			nint getSprName = sprCls != 0 ? il2cpp_class_get_method_from_name(sprCls, "get_name", 0) : 0;
			for (int i = 0; i < n && i < 10; i++)
			{
				nint die = Marshal.ReadInt32((nint)(itemsBase.ToInt32() + 16 + i * 4));
				if (!Ok(die)) { sb.AppendLine("    #" + (i + 1) + " (读不到)"); continue; }
				string cn = SafeClassName(RP(die)) ?? "?";
				sb.Append("    #" + (i + 1) + " cls=" + cn);
				// Renderer.sprite.name
				int roff;
				if (FieldOff(RP(die), "Renderer", out roff))
				{
					nint img = P(die, roff);
					if (Ok(img))
					{
						nint gs2 = il2cpp_class_get_method_from_name(RP(img), "get_sprite", 0);
						if (gs2 != 0)
						{
							nint spr = il2cpp_runtime_invoke(gs2, img, null, out nint e2);
							if (Ok(spr) && getSprName != 0)
								sb.Append(" sprite=" + (SafeName(getSprName, spr) ?? "?"));
							else sb.Append(" sprite=(none)");
						}
					}
				}
				else sb.Append(" 无Renderer字段");
				sb.Append(" → 识别=" + SpriteToFoodSafe(die));
				sb.AppendLine();
			}
		}
		// 2) 直接看决策上所有 Dice 相关的 List 字段
		sb.AppendLine("  决策上的候选列表字段: ");
		nint cur = RP(d);
		for (int depth = 0; depth < 4 && Ok(cur); depth++)
		{
			nint it2 = 0;
			for (int i = 0; i < 200; i++)
			{
				nint fld = il2cpp_class_get_fields(cur, ref it2);
				if (fld == 0) break;
				string fn = CStr(il2cpp_field_get_name(fld)) ?? "";
				string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(fld))) ?? "";
				if (tn.IndexOf("List", StringComparison.Ordinal) < 0 && tn.IndexOf("[]", StringComparison.Ordinal) < 0) continue;
				if (fn.IndexOf("Dice", StringComparison.OrdinalIgnoreCase) < 0 && fn.IndexOf("Chosen", StringComparison.OrdinalIgnoreCase) < 0) continue;
				int fo = il2cpp_field_get_offset(fld);
				nint lst = P(d, fo);
				sb.AppendLine("    " + fn + " : " + tn + " count=" + (Ok(lst) ? I(lst, 12) : -1));
			}
			cur = il2cpp_class_get_parent(cur);
		}
		return sb.ToString();
	}

	// 类级字段表（值类型也能看，不需要活实例）
	private static string UiSigFields(string name)
	{
		nint cls = ClassAny("", name);
		if (cls == 0) return "sigfields: 没找到 " + name;
		int align = 0;
		int size = 0;
		try { size = il2cpp_class_value_size(cls, out align); } catch { }
		var sb = new StringBuilder("sigfields " + name + " size=" + size + " align=" + align);
		nint it = 0;
		while (true)
		{
			nint f = 0;
			try { f = il2cpp_class_get_fields(cls, ref it); } catch { break; }
			if (f == 0) break;
			if ((il2cpp_field_get_flags(f) & 0x10) != 0) continue;   // static
			sb.Append(Environment.NewLine + "  " + (CStr(il2cpp_field_get_name(f)) ?? "?")
				+ " : " + (CStr(il2cpp_type_get_name(il2cpp_field_get_type(f))) ?? "?")
				+ " @" + il2cpp_field_get_offset(f));
		}
		return sb.ToString();
	}

	private static string UiSlotObs()
	{
		var sb = new StringBuilder("slotobs");
		string path = System.IO.Path.Combine(OutDir, "slot_obs.jsonl");
		try
		{
			if (!File.Exists(path)) return sb.Append(" 还没有记录（跑几次动作后再看）").ToString();
			string[] lines = File.ReadAllLines(path);
			sb.Append(" 共 " + lines.Length + " 条");
			// 按 habitat/col 分组，统计 diff 分布
			var map = new Dictionary<string, Dictionary<string, int>>();
			var amountMap = new Dictionary<string, int>();
			foreach (string ln in lines)
			{
				if (ln.Trim().Length == 0) continue;
				// 极简解析（不引入 JSON 库）：抓 habitat/col/amount/diff 片段
				string hab = Grab(ln, "\"habitat\":\"", "\"");
				string col = Grab(ln, "\"col\":", ",");
				string amt = Grab(ln, "\"amount\":", ",");
				string diff = Grab(ln, "\"diff\":", "}}") ;
				int di = ln.IndexOf("\"diff\":");
				if (di >= 0)
				{
					string rest = ln.Substring(di + 7).Trim();
					if (rest.EndsWith("}")) rest = rest.Substring(0, rest.Length - 1);
					diff = rest;
				}
				string key = hab + "/" + col;
				if (!map.ContainsKey(key)) map[key] = new Dictionary<string, int>();
				if (!map[key].ContainsKey(diff)) map[key][diff] = 0;
				map[key][diff]++;
				int a;
				if (int.TryParse(amt, out a)) amountMap[key] = a;
			}
			foreach (var kv in map)
			{
				sb.Append(Environment.NewLine + "  " + kv.Key + "  amount=" + (amountMap.ContainsKey(kv.Key) ? amountMap[kv.Key] : -1) + "  观察 " + kv.Value.Count + " 次");
				foreach (var d in kv.Value) sb.Append(Environment.NewLine + "     " + d.Value + "× " + d.Key);
			}
		}
		catch (Exception ex) { sb.Append(" 读取失败: " + ex.Message); }
		return sb.ToString();
	}

	// 大洋洲：每个栖息地已花费的花蜜数
	private static string UiNectarCost()
	{
		var sb = new StringBuilder("nectar");
		try
		{
			nint ui = 0;
			nint cls = ClassAny("", "SpentNectarIconsUI");
			if (cls == 0) return sb.Append(" 无 SpentNectarIconsUI 类").ToString();
			foreach (nint o in FindAllOf(cls))
			{
				if (!Ok(o) || !InHier(o)) continue;
				nint go = getGoOf(o);
				string gn = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), go) ?? "";
				if (gn == "HabitatsGUI_HUD") { ui = o; break; }
				if (!Ok(ui)) ui = o;
			}
			if (!Ok(ui)) return sb.Append(" 无实例").ToString();
			string[] fields = new string[] { "forestSpentNectar", "grasslandSpentNectar", "wetlandSpentNectar" };
			string[] zh = new string[] { "森林", "草原", "湿地" };
			for (int i = 0; i < 3; i++)
			{
				int off;
				if (!FieldOff(RP(ui), fields[i], out off)) { sb.Append(" " + zh[i] + "=?"); continue; }
				nint icon = P(ui, off);
				if (!Ok(icon)) { sb.Append(" " + zh[i] + "=?"); continue; }
				int voff;
				if (!FieldOff(RP(icon), "value", out voff)) { sb.Append(" " + zh[i] + "=?"); continue; }
				nint valProp = P(icon, voff);
				if (!Ok(valProp)) { sb.Append(" " + zh[i] + "=?"); continue; }
				int soff;
				if (!FieldOff(RP(valProp), "_value", out soff)) { sb.Append(" " + zh[i] + "=?"); continue; }
				string s = Str(P(valProp, soff)) ?? "";
				sb.Append(" " + zh[i] + "=" + (s.Length == 0 ? "0" : s));
			}
			// 我方花蜜数
			nint me = MyPlayerObj();
			if (Ok(me))
			{
				nint pf = FieldObj(me, "_pf");
				if (Ok(pf))
				{
					int noff;
					if (FieldOff(RP(pf), "_nectar", out noff))
					{
						int v = I(pf, noff) ^ I(pf, noff + 4);
						if (v < 0 || v > 30) v = I(pf, noff + 12);
						sb.Append("  | 我方花蜜=" + v);
					}
				}
			}
		}
		catch (Exception ex) { sb.Append(" 异常: " + ex.Message); }
		return sb.ToString();
	}

	// 诊断：_pf 的全部字段（名字/类型/原始值/解码值）
	private static string UiPfRaw()
	{
		var sb = new StringBuilder("pfraw");
		try
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return sb.Append(" 找不到我方").ToString();
			nint pf = FieldObj(me, "_pf");
			if (!Ok(pf)) return sb.Append(" 无 _pf").ToString();
			sb.Append(" 类=" + (SafeClassName(RP(pf)) ?? "?"));
			nint cur = RP(pf);
			for (int depth = 0; depth < 3 && Ok(cur); depth++)
			{
				nint it2 = 0;
				for (int i = 0; i < 40; i++)
				{
					nint fld = 0;
					try { fld = il2cpp_class_get_fields(cur, ref it2); } catch { break; }
					if (fld == 0) break;
					if ((il2cpp_field_get_flags(fld) & 0x10) != 0) continue;
					string fn = CStr(il2cpp_field_get_name(fld)) ?? "?";
					string tn = CStr(il2cpp_type_get_name(il2cpp_field_get_type(fld))) ?? "?";
					if (tn.IndexOf("Int32", StringComparison.Ordinal) < 0 && tn.IndexOf("Obscured", StringComparison.Ordinal) < 0) continue;
					int off = il2cpp_field_get_offset(fld);
					int raw = I(pf, off);
					int key = I(pf, off + 4);
					int dec = raw ^ key;
					int fake = I(pf, off + 12);
					sb.Append(Environment.NewLine + "  " + fn + " raw=" + raw + " key=" + key + " dec=" + dec + " fake=" + fake);
				}
				cur = il2cpp_class_get_parent(cur);
			}
		}
		catch (Exception ex) { sb.Append(" 异常 " + ex.Message); }
		return sb.ToString();
	}

	// 通用：按 GO 名找 UnityEngine.UI.Button 并触发 onClick.Invoke()
	private static string UiBtnClick(string name)
	{
		if (string.IsNullOrEmpty(name)) return "btnclick: 需要 GO 名";
		string want = name.Trim();
		int c = want.IndexOf(':');
		if (c > 0) { want = want.Substring(0, c).Trim(); }
		nint cls = ClassAny("UnityEngine.UI", "Button");
		if (cls == 0) return "btnclick: 无 Button 类";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var sb = new StringBuilder("btnclick[" + want + "]");
		int hit = 0;
		int clicked = 0;
		foreach (nint b in FindAllOf(cls))
		{
			if (!Ok(b) || !InHier(b)) continue;
			nint go = getGoOf(b);
			string gn = Ok(go) ? (SafeName(getName, go) ?? "") : "";
			if (gn != want) continue;
			hit++;
			if (clicked >= 1) continue;   // 【关键】只点第一个，避免同名对象连环触发
			clicked++;
			int off;
			nint onClick = FieldOff(RP(b), "m_OnClick", out off) ? P(b, off) : 0;
			if (Ok(onClick))
			{
				nint inv = il2cpp_class_get_method_from_name(RP(onClick), "Invoke", 0);
				if (inv != 0)
				{
					il2cpp_runtime_invoke(inv, onClick, null, out nint e);
					sb.Append(Environment.NewLine + "  onClick.Invoke exc=" + e.ToString("X"));
					continue;
				}
			}
			// 退：MCButton
			nint mc = il2cpp_class_get_method_from_name(RP(b), "OnPointerClick", 1);
			if (mc != 0)
			{
				il2cpp_runtime_invoke(mc, b, new nint[1] { MakePointerEventData() }, out nint e2);
				sb.Append(Environment.NewLine + "  OnPointerClick exc=" + e2.ToString("X"));
			}
			else sb.Append(Environment.NewLine + "  无可用触发方式");
			if (hit >= 2) break;
		}
		if (hit == 0) sb.Append(" 没找到该 GO 名下的 Button");
		return sb.ToString();
	}

	private static string UiTapInfo()
	{
		var sb = new StringBuilder("tapinfo");
		nint mbCls = ClassAny("UnityEngine", "MonoBehaviour");
		if (mbCls == 0) return sb.Append(" 无 MonoBehaviour 类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint c in FindAllOf(mbCls))
		{
			if (!Ok(c)) continue;
			nint go = getGoOf(c);
			if (!Ok(go)) continue;
			string gn = SafeName(getName, go) ?? "";
			if (gn.IndexOf("Tap", StringComparison.Ordinal) < 0) continue;
			n++;
			string cls = SafeClassName(RP(c)) ?? "?";
			sb.Append("\n  [" + gn + "] " + cls);
			nint iter = 0;
			for (int k = 0; k < 80; k++)
			{
				nint m = il2cpp_class_get_methods(RP(c), ref iter);
				if (m == 0) break;
				string mn = CStr(il2cpp_method_get_name(m)) ?? "";
				if (mn.Length == 0 || mn.StartsWith("get_") || mn.StartsWith("set_")) continue;
				if (il2cpp_method_get_param_count(m) != 0) continue;
				sb.Append("\n      " + mn + "/0");
			}
		}
		return sb.Append("\n  count=" + n).ToString();
	}

	// 我方食物数量（Rules.Player._pf，ObscuredInt 用 key^hidden 解）
	private static string UiFoodCount()
	{
		var sb = new StringBuilder("foods");
		nint pl = MyPlayerObj();
		if (!Ok(pl)) return sb.Append(" 找不到我方玩家").ToString();
		nint pf = FieldObj(pl, "_pf");
		if (!Ok(pf)) return sb.Append(" 无 _pf").ToString();
		string[] names = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
		string[] zh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		for (int i = 0; i < names.Length; i++)
		{
			int off;
			if (!FieldOff(RP(pf), names[i], out off)) continue;
			int key = I(pf, off);
			int hid = I(pf, off + 4);
			int v = key ^ hid;
			int fake = I(pf, off + 12);
			if (v < 0 || v > 20) v = fake;
			sb.Append(" " + zh[i] + "=" + v);
		}
		return sb.ToString();
	}

	// 用 Unity 自己的 ScreenCapture 截图：不受其他窗口遮挡
	private static string UiShot(string arg)
	{
		string file = string.IsNullOrEmpty(arg) ? "shot.png" : arg.Trim();
		if (file.IndexOf(".png", StringComparison.OrdinalIgnoreCase) < 0) file += ".png";
		string full = Path.Combine(OutDir, file);
		try
		{
			nint cls = ClassAny("UnityEngine", "ScreenCapture");
			if (cls == 0) return "shot: 无 ScreenCapture 类";
			nint m = il2cpp_class_get_method_from_name(cls, "CaptureScreenshot", 1);
			if (m == 0) return "shot: 无 CaptureScreenshot";
			nint boxed = StrBox(full);
			if (!Ok(boxed)) return "shot: 字符串装箱失败";
			il2cpp_runtime_invoke(m, 0, new nint[1] { boxed }, out nint e);
			return "shot -> " + full + " exc=" + e.ToString("X");
		}
		catch (Exception ex) { return "shot 异常:" + ex.GetType().Name; }
	}

	// 投食器内容
	private static string UiFeeder()
	{
		var sb = new StringBuilder("feeder");
		nint gs = DriverState();
		if (!Ok(gs)) return sb.Append(" 无 GameState").ToString();
		nint f = FieldObj(gs, "BirdFeederState");
		if (!Ok(f)) return sb.Append(" 无 BirdFeederState").ToString();
		string[] names = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
		string[] zh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		for (int i = 0; i < names.Length; i++)
		{
			int off;
			if (!FieldOff(RP(f), names[i], out off)) continue;
			int v = I(f, off) ^ I(f, off + 4);
			if (v < 0 || v > 20) v = I(f, off + 12);
			sb.Append(" " + zh[i] + "=" + v);
		}
		return sb.ToString();
	}

	// 当前决策可点的食物 Toggle
	private static string UiDecToggles()
	{
		var sb = new StringBuilder("dectoggles");
		nint d = CurrentDecision();
		if (!Ok(d)) return sb.Append(" 无决策实例").ToString();
		sb.Append(" 决策=" + (SafeClassName(RP(d)) ?? "?"));
		foreach (var fn in new[] { "Invertebrate", "Seed", "Fruit", "Fish", "Rodent", "Nectar", "Wild" })
		{
			int off;
			if (!FieldOff(RP(d), fn, out off)) continue;
			nint t = P(d, off);
			sb.Append(" " + fn + (Ok(t) ? "(有)" : "(空)"));
		}
		return sb.ToString();
	}

	// 点当前决策里的某种食物 Toggle：pickfood:<虫|麦|果|鱼|鼠|蜜>
	private static string UiPickFood(string want)
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "pickfood: 无决策实例";
		string map = want == "虫" ? "Invertebrate" : want == "麦" ? "Seed" : want == "果" ? "Fruit"
			: want == "鱼" ? "Fish" : want == "鼠" ? "Rodent" : want == "蜜" ? "Nectar" : null;
		if (map == null) return "pickfood: 需要 虫/麦/果/鱼/鼠/蜜";
		int off;
		if (!FieldOff(RP(d), map, out off)) return "pickfood: 决策无字段 " + map;
		nint t = P(d, off);
		if (!Ok(t)) return "pickfood: Toggle 为空";
		nint m = il2cpp_class_get_method_from_name(RP(t), "OnPointerClick", 1);
		if (m == 0) return "pickfood: Toggle 无 OnPointerClick";
		il2cpp_runtime_invoke(m, t, new nint[1] { MakePointerEventData() }, out nint e);
		return "pickfood " + want + " 已点击 exc=" + e.ToString("X");
	}

	// 按组件点击：从面板根向下 GetComponentsInChildren 找同名按钮并点击
	private static string UiClickButtonComp(string want)
	{
		string name = (want ?? "").Trim();
		if (name.Length == 0) return "cbtn: 需要按钮名";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		// 优先用"当前决策对象"的 GameObject 作为根（最可靠）
		var rootGos = new List<nint>();
		{
			nint dd = CurrentDecision();
			if (Ok(dd)) { nint g = getGoOf(dd); if (Ok(g)) rootGos.Add(g); }
		}
		{
			nint g2 = FindGoByName("HabitatsNotchPadding");
			if (Ok(g2)) rootGos.Add(g2);
		}
		{
			nint g3 = FindGoByName("GAME");
			if (Ok(g3)) rootGos.Add(g3);
		}
		string[] kinds = { "MCButton", "Button" };
		var seen = new List<string>();
		foreach (var root in rootGos)
		{
			string rn = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), root) ?? "?";
			foreach (var kn in kinds)
			{
				nint cls = ClassAny(kn == "MCButton" ? "" : "UnityEngine.UI", kn);
				if (cls == 0) continue;
				nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(cls));
				nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
				nint arr = il2cpp_runtime_invoke(gic, root, new nint[2] { typeT, BoxInt(1) }, out nint e0);
				int n = Ok(arr) ? I(arr, 12) : 0;
				for (int i = 0; i < n && i < 40; i++)
				{
					nint c = (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + i * 4));
					if (!Ok(c)) continue;
					string gn = SafeName(getName, getGoOf(c)) ?? "";
					if (gn.Length == 0) continue;
					if (seen.Count < 12 && !seen.Contains(gn)) seen.Add(gn);
					if (gn != name) continue;
					// 优先 InvokeClick/0（MCButton 的真正点击动作）
					nint mi = il2cpp_class_get_method_from_name(RP(c), "InvokeClick", 0);
					if (mi != 0)
					{
						il2cpp_runtime_invoke(mi, c, null, out nint e1);
						System.Threading.Thread.Sleep(200);
						return "cbtn " + name + " InvokeClick(" + rn + ") exc=" + e1.ToString("X");
					}
					nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
					if (m == 0) continue;
					il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
					System.Threading.Thread.Sleep(150);
					return "cbtn " + name + " OnPointerClick(" + rn + ") exc=" + e.ToString("X");
				}
			}
		}
		return "cbtn: 未点击 " + name + "（候选 " + string.Join("/", seen) + "）";
	}

	// 直接调用"选行动"决策的方法: act:food|egg|draw
	private static string UiAct(string want)
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "act: 无决策实例";
		string cn = SafeClassName(RP(d)) ?? "";
		if (cn.IndexOf("ChooseAction", StringComparison.Ordinal) < 0)
			return "act: 当前不是选行动阶段（" + cn + "）";
		string w = (want ?? "").Trim().ToLowerInvariant();
		string meth = (w == "food" || w == "取食") ? "GainFood"
			: (w == "egg" || w == "下蛋") ? "LayEggs"
			: (w == "draw" || w == "抽牌") ? "DrawBirds" : null;
		if (meth == null) return "act: 需要 food/egg/draw";
		nint m = il2cpp_class_get_method_from_name(RP(d), meth, 0);
		if (m == 0) return "act: 无方法 " + meth;
		int before;
		int.TryParse(Prop(d, "finished") ?? "0", out before);
		il2cpp_runtime_invoke(m, d, null, out nint e);
		System.Threading.Thread.Sleep(400);
		return "act " + meth + " 已调用 exc=" + e.ToString("X");
	}

	// 通用：对当前决策对象调用无参方法 dec:<方法名>
	private static string UiDecCall(string name)
	{
		string mn = (name ?? "").Trim();
		if (mn.Length == 0) return "dec: 需要方法名";
		nint d = CurrentDecision();
		if (!Ok(d)) return "dec: 无决策实例";
		nint m = il2cpp_class_get_method_from_name(RP(d), mn, 0);
		if (m == 0) return "dec: " + (SafeClassName(RP(d)) ?? "?") + " 上没有 " + mn + "/0";
		il2cpp_runtime_invoke(m, d, null, out nint e);
		System.Threading.Thread.Sleep(400);
		return "dec " + mn + " 已调用 exc=" + e.ToString("X");
	}

	// 通用：对当前决策对象调用 1 个 int 参数的方法 dec1:<方法名>:<int>
	private static string UiDecCall1(string arg)
	{
		var parts = (arg ?? "").Split(':');
		if (parts.Length < 2) return "dec1: 用法 <方法名>:<int>";
		string mn = parts[0].Trim();
		int v;
		if (!int.TryParse(parts[1].Trim(), out v)) return "dec1: 参数不是整数";
		nint d = CurrentDecision();
		if (!Ok(d)) return "dec: 无决策实例";
		nint m = il2cpp_class_get_method_from_name(RP(d), mn, 1);
		if (m == 0) return "dec1: 没有 " + mn + "/1";
		il2cpp_runtime_invoke(m, d, new nint[1] { BoxInt(v) }, out nint e);
		System.Threading.Thread.Sleep(400);
		return "dec1 " + mn + "(" + v + ") 已调用 exc=" + e.ToString("X");
	}

	// 只读：把当前所有活着的 Decision / Popup 组件一次列清（类名 + 激活 + 可见 + finished + GO 名）
	// 用途：彻底搞清「每种弹窗到底属于哪个 *_Decision」，不再靠猜。
	private static string UiWindows(string kw)
	{
		var sb = new StringBuilder("wins" + (string.IsNullOrEmpty(kw) ? "" : "[" + kw + "]"));
		nint mb = ClassAny("UnityEngine", "MonoBehaviour");
		if (mb == 0) return sb.Append(" 找不到 MonoBehaviour").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int hit = 0;
		foreach (nint c in FindAllOf(mb))
		{
			if (!Ok(c)) continue;
			string cn = SafeClassName(RP(c)) ?? "";
			if (cn.Length == 0) continue;
			bool dec = cn.EndsWith("_Decision", StringComparison.Ordinal);
			bool pop = cn.IndexOf("Popup", StringComparison.Ordinal) >= 0 || cn.IndexOf("Popup", StringComparison.OrdinalIgnoreCase) >= 0;
			if (!dec && !pop) continue;
			if (!string.IsNullOrEmpty(kw) && cn.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
			bool act;
			try { act = InHier(c); } catch { act = false; }
			string vis = "?";
			int voff;
			if (FieldOffDeep(c, "<IsVisible>k__BackingField", out voff)) vis = (I(c, voff) != 0) ? "Y" : "n";
			string fin = "?";
			int foff;
			if (FieldOffDeep(c, "finished", out foff)) fin = (I(c, foff) != 0) ? "Y" : "n";
			string gn = "?";
			try { nint go = getGoOf(c); if (Ok(go)) gn = SafeName(getName, go) ?? "?"; } catch { }
			sb.Append(Environment.NewLine + "  " + (act ? "●" : "○") + " " + cn + "  vis=" + vis + " fin=" + fin + "  GO=" + gn);
			if (++hit >= 40) { sb.Append(Environment.NewLine + "  …还有更多,已截断"); break; }
		}
		if (hit == 0) sb.Append(" 无（没有活着的 Decision/Popup 组件）");
		return sb.ToString();
	}

	// 列出所有 CustomGameMenu_Screen 实例：是否在层级里、有几个座位面板、LoadSetting 耗时
	private static string UiScreens()
	{
		var sb = new StringBuilder("screens");
		nint cls = ClassAny("", "CustomGameMenu_Screen");
		if (cls == 0) return sb.Append(" 无类").ToString();
		nint pc = ClassAny("", "CustomGamePlayer_Panel");
		nint typeT = pc != 0 ? il2cpp_type_get_object(il2cpp_class_get_type(pc)) : 0;
		nint gic = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint mLoad = il2cpp_class_get_method_from_name(cls, "LoadSetting", 0);
		nint[] arr = FindAllOf(cls);
		int idx = 0;
		foreach (nint sc in arr)
		{
			idx++;
			bool hier = false;
			bool active = false;
			int panels = -1;
			try { hier = InHier(sc); } catch { }
			try { active = GoActive(sc); } catch { }
			try
			{
				nint go = getGoOf(sc);
				if (Ok(go) && typeT != 0 && gic != 0)
				{
					nint r = il2cpp_runtime_invoke(gic, go, new nint[2] { typeT, BoxInt(1) }, out nint e0);
					panels = Ok(r) ? I(r, 12) : -1;
				}
			}
			catch { }
			string timing = "?";
			string excs = "";
			if (mLoad != 0)
			{
				long t0 = NowMs();
				try
				{
					il2cpp_runtime_invoke(mLoad, sc, null, out nint e);
					excs = " exc=" + e.ToString("X");
				}
				catch { excs = " throw"; }
				timing = (NowMs() - t0) + "ms";
			}
			sb.Append("\n  #" + idx + " @" + sc.ToString("X") + " inHier=" + hier + " active=" + active + " 面板=" + panels + " Load=" + timing + excs);
			if (idx >= 10) break;
		}
		sb.Append("\n  实例共 " + arr.Length + " 个");
		return sb.ToString();
	}

	// 扫描可行性诊断：类指针是否能在内存里找到 + 读到多少字节
	private static string UiVScanInfo()
	{
		var sb = new StringBuilder("vscaninfo");
		nint cv = ClassAny("", "CustomGameMenuSettingsVariant");
		nint cp = ClassAny("", "CustomPlayerSettings");
		if (cv == 0 || cp == 0) return sb.Append(" 类缺失 cv=" + cv.ToString("X") + " cp=" + cp.ToString("X")).ToString();
		int vcl = ((IntPtr)cv).ToInt32();
		int pcl = ((IntPtr)cp).ToInt32();
		sb.Append("\n  Variant类=@" + vcl.ToString("X") + "  PlayerSettings类=@" + pcl.ToString("X"));
		byte[] buf = new byte[262144];
		long addr = 0L;
		int regions = 0, readable = 0;
		long bytes = 0;
		int vHit = 0, pHit = 0;
		while (addr < 2147483647L)
		{
			MBI info = default;
			if (VirtualQuery((nint)addr, ref info, Marshal.SizeOf(typeof(MBI))) == 0) break;
			long basea = ((IntPtr)info.BaseAddress).ToInt64();
			long size = info.RegionSize;
			if (size <= 0) break;
			uint prot = info.Protect & 0xFF;
			bool okProt = prot == 2 || prot == 4 || prot == 8 || prot == 32 || prot == 64 || prot == 128;
			if ((info.State == 4096) && okProt && size >= 4096 && size <= 629145600)
			{
				regions++;
				for (long off = 0; off < size; off += buf.Length)
				{
					int want = (int)Math.Min(buf.Length, size - off);
					if (!ReadProcessMemory(Self, (nint)(basea + off), buf, want, out nint read))
					{
						break;
					}
					int got = ((IntPtr)read).ToInt32();
					if (got <= 0) break;
					readable++;
					bytes += got;
					for (int j = 0; j + 4 <= got; j += 4)
					{
						int w = buf[j] | (buf[j + 1] << 8) | (buf[j + 2] << 16) | (buf[j + 3] << 24);
						if (w == pcl) pHit++;
						else if (w == vcl) vHit++;
					}
				}
			}
			addr = basea + size;
		}
		sb.Append("\n  区域=" + regions + " 可读块=" + readable + " 字节=" + (bytes / 1048576) + "MB");
		sb.Append("\n  Variant类指针出现=" + vHit + "  PlayerSettings类指针出现=" + pHit);
		return sb.ToString();
	}

	private static string UiSettingsRead()
	{
		var sb = new StringBuilder("ui_settings");
		// 游戏模式：Screen 静态字段 s_currentGameMode
		int mode = -1;
		nint cls = ClassAny("", "CustomGameMenu_Screen");
		if (cls != 0)
		{
			nint c = cls;
			for (int lv = 0; lv < 4 && c != 0 && mode < 0; lv++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(c, ref iter);
					if (f == 0) break;
					string fn = CStr(il2cpp_field_get_name(f)) ?? "";
					if (fn != "s_currentGameMode") continue;
					if ((il2cpp_field_get_flags(f) & 0x10) == 0) continue;
					nint buf = Marshal.AllocHGlobal(8);
					il2cpp_field_static_get_value(f, buf);
					mode = Marshal.ReadInt32(buf);
					Marshal.FreeHGlobal(buf);
					break;
				}
				c = il2cpp_class_get_parent(c);
			}
		}
		string[] modeName = { "Custom(自定义/竞争)", "Custom_Automa(自动鸟)", "Custom_Automarazzi" };
		sb.Append("\n  游戏模式(静态) = " + mode + (mode >= 0 && mode < 3 ? "  " + modeName[mode] : ""));

		// 界面真值：四个 Toggle 的 m_IsOn
		nint scr = FindRealScreen();
		if (Ok(scr))
		{
			string[] tnames = { "_orderToggle", "_goalMatToggle", "_gameModeToggle", "_includeRavensToggle" };
			string[] labels = { "顺序Toggle", "目标版块Toggle", "游戏模式Toggle", "渡鸦Toggle" };
			for (int i = 0; i < tnames.Length; i++)
			{
				int off;
				if (!FieldOff(RP(scr), tnames[i], out off)) { sb.Append("\n  " + labels[i] + " 字段缺失"); continue; }
				nint tg = P(scr, off);
				if (!Ok(tg)) { sb.Append("\n  " + labels[i] + " 为空"); continue; }
				int moff;
				int on = -1;
				if (FieldOff(RP(tg), "m_IsOn", out moff)) on = Marshal.ReadByte(tg.ToInt32() + moff);
				sb.Append("\n  " + labels[i] + " = " + (on < 0 ? "?" : on.ToString()) );
			}
		}

		nint v = FindActiveVariant(out int n);
		if (v == 0) return sb.Append("\n  Variant 未找到" + VarScanInfo).ToString();
		int goal = I(v, 32);
		int order = Marshal.ReadByte(v.ToInt32() + 36);
		int ravens = Marshal.ReadByte(v.ToInt32() + 28);
		string[] goalName = { "Green_Majority(绿/多数)", "Blue_PerItem(蓝/每项)", "Friendly_Duet(友好双人)" };
		sb.Append("\n  目标版块 = " + goal + (goal >= 0 && goal < 3 ? "  " + goalName[goal] : ""));
		sb.Append("\n  顺序     = " + order + (order == 0 ? "  固定" : "  随机"));
		sb.Append("\n  渡鸦     = " + ravens);
		sb.Append("\n  Variant=@" + v.ToString("X") + " n=" + n);
		return sb.ToString();
	}

	// 游戏模式：ui_mode            只读（列出可选模式 + 当前）
	// ui_mode:<mode值>   切换（打开弹窗→左右切→确认）
	private static string UiModeCmd(string arg)
	{
		var sb = new StringBuilder("ui_mode " + arg);
		nint scr = FindRealScreen();
		if (!Ok(scr)) return sb.Append(" E30 找不到 Screen").ToString();
		int bo;
		if (!FieldOff(RP(scr), "_chooseModeButton", out bo)) return sb.Append(" E31 Screen 无 _chooseModeButton").ToString();
		nint btn = P(scr, bo);
		if (!Ok(btn)) return sb.Append(" E32 模式按钮为空").ToString();
		int po;
		if (!FieldOff(RP(btn), "_chooseModePopup", out po)) return sb.Append(" E33 按钮无 _chooseModePopup").ToString();
		nint pop = P(btn, po);
		// 弹窗未创建 → 点一次按钮打开
		bool needOpen = !Ok(pop);
		if (!needOpen)
		{
			int tso;
			if (!FieldOff(RP(pop), "_selectedGameModeData", out tso) || !Ok(P(pop, tso))) needOpen = true;
		}
		if (needOpen)
		{
			int mo;
			nint mBtn = FieldOff(RP(btn), "_mainButton", out mo) ? P(btn, mo) : 0;
			if (Ok(mBtn))
			{
				nint ic = il2cpp_class_get_method_from_name(RP(mBtn), "InvokeClick", 0);
				if (ic != 0) { il2cpp_runtime_invoke(ic, mBtn, null, out _); sb.Append("\n  已点开模式弹窗"); System.Threading.Thread.Sleep(700); }
			}
			pop = P(btn, po);
			if (!Ok(pop)) return sb.Append("\n  E34 弹窗仍未创建").ToString();
		}

		// 列出可选模式
		int lo;
		if (FieldOff(RP(pop), "_gameModes", out lo))
		{
			nint list = P(pop, lo);
			if (Ok(list))
			{
				int n = I(list, 12);
				nint items = P(list, 8);
				sb.Append("\n  可选 " + n + " 项: ");
				for (int i = 0; i < n && i < 8; i++)
				{
					nint gm = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
					if (!Ok(gm)) continue;
					sb.Append("\n    [" + i + "] mode=" + I(gm, 12) + " dlc=" + I(gm, 16));
				}
			}
		}
		// 当前选中
		int so;
		int cur = -1;
		if (FieldOff(RP(pop), "_selectedGameModeData", out so))
		{
			nint sel = P(pop, so);
			if (Ok(sel)) cur = I(sel, 12);
		}
		// 静态字段对照
		nint cls = ClassAny("", "CustomGameMenu_Screen");
		int stat = -1;
		if (cls != 0)
		{
			nint c = cls;
			for (int lv = 0; lv < 4 && c != 0 && stat < 0; lv++)
			{
				nint iter = 0;
				while (true)
				{
					nint f = il2cpp_class_get_fields(c, ref iter);
					if (f == 0) break;
					if ((CStr(il2cpp_field_get_name(f)) ?? "") != "s_currentGameMode") continue;
					if ((il2cpp_field_get_flags(f) & 0x10) == 0) continue;
					nint buf = Marshal.AllocHGlobal(8);
					il2cpp_field_static_get_value(f, buf);
					stat = Marshal.ReadInt32(buf);
					Marshal.FreeHGlobal(buf);
					break;
				}
				c = il2cpp_class_get_parent(c);
			}
		}
		sb.Append("\n  当前选中 mode=" + cur + "  静态 s_currentGameMode=" + stat);

		int want;
		if (!int.TryParse((arg ?? "").Trim(), out want)) return sb.ToString();

		if (cur == want) return sb.Append("\n  已经是目标模式,无需切换").ToString();
		nint mR = il2cpp_class_get_method_from_name(RP(pop), "OnRightArrowButtonClicked", 0);
		nint mL = il2cpp_class_get_method_from_name(RP(pop), "OnLeftArrowButtonClicked", 0);
		if (mR == 0 || mL == 0) return sb.Append("\n  E35 弹窗缺少箭头方法").ToString();
		for (int k = 0; k < 8 && cur != want; k++)
		{
			il2cpp_runtime_invoke(mR, pop, null, out _);
			System.Threading.Thread.Sleep(250);
			if (FieldOff(RP(pop), "_selectedGameModeData", out so))
			{
				nint sel = P(pop, so);
				if (Ok(sel)) cur = I(sel, 12);
			}
			sb.Append(" →" + cur);
		}
		if (cur != want) return sb.Append("\n  E36 未能切到目标模式（当前 " + cur + "）").ToString();
		nint mS = il2cpp_class_get_method_from_name(RP(pop), "OnSubmitButtonClicked", 0);
		if (mS == 0) return sb.Append("\n  E37 弹窗缺少确认方法").ToString();
		il2cpp_runtime_invoke(mS, pop, null, out nint es);
		System.Threading.Thread.Sleep(600);
		sb.Append("\n  已确认 exc=" + es.ToString("X"));
		sb.Append("\n  " + UiScreenCall("LoadSetting"));
		return sb.ToString();
	}

	// 是否在「没有进行中的对局、也不在选牌」的状态（即菜单体系内）
	// 判据用 state 的字段，最稳：对局=未开始 且 选牌=否
	private static string UiMainMenu()
	{
		string st = (UiState() ?? "").Trim();
		bool ok = st.Contains("对局=未开始") && !st.Contains("选牌=是");
		return "mainmenu " + (ok ? "是" : "否") + " (" + (st.Length > 80 ? st.Substring(0, 80) : st) + ")";
	}

	// 导航单步：每次只点一下，立即返回（等待由调用方在 MCP 线程做）
	// 流程状态（给 draft 判定“是否真的完成”用）
	private static string UiFlowState()
	{
		return "flowstate 剩余=" + FlowQueue.Count + " 最后=" + (FlowLastStep.Length > 0 ? FlowLastStep : "-")
			+ " 结果=" + (FlowLastResult.Length > 60 ? FlowLastResult.Substring(0, 60) : FlowLastResult)
			+ (FlowAbortMsg.Length > 0 ? " 中止=" + FlowAbortMsg : "");
	}
}
