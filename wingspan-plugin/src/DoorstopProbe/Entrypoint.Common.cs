// 共用层：IL2CPP/P-Invoke 封装、共用读取器（Quota/SlotObs/AbilTable/Ability）、dev 命令分发（UiExec）
// 不是模型可见工具；md：docs/07-共用读取器.md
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
	public class CardRec
	{
		public int Id;

		public string Name = "";

		public string Habitats = "";

		public string Nest = "";

		public int Eggs;

		public int Points;

		public int Wingspan;

		public string Food = "";

		public string Dlc = "";
	}

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	public struct MBI
	{
		public nint BaseAddress;

		public nint AllocationBase;

		public uint AllocationProtect;

		public nint RegionSize;

		public uint State;

		public uint Protect;

		public uint Type;
	}




	private class UiItem
	{
		public string Text;

		public nint Comp;

		public nint Btn;

		public bool Can;

		public int X;

		public int Y;

		public bool OnScreen;
	}

	private struct PTS
	{
		public int X;

		public int Y;
	}

	private static readonly Dictionary<int, CardRec> CardCache = new Dictionary<int, CardRec>();

	private static nint dlcFieldCache = 0;

	private static int _expectCards = -1;

	private static int _expectBonus = -1;

	private static int _expectFoods = -1;


	private const int SW_RESTORE = 9;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_SHOWWINDOW = 64u;

	private const uint MOUSEEVENTF_LEFTDOWN = 2u;

	private const uint MOUSEEVENTF_LEFTUP = 4u;

	private static nint GameWnd = IntPtr.Zero;

	private static nint Self;


	private static string Dir = "";

	private static string OutDir = "";

	// 合成点击的安全阀：节流 + 一分钟内超限自动上锁
	private static long LastClickMs;
	private static int ClickBurst;
	private static long ClickWindowStart;

	// ---- MCP 桥：HTTP 线程把命令投到主线程执行 ----
	private sealed class McpJob
	{
		public string Cmd;
		public string Result;
		public readonly ManualResetEventSlim Done = new ManualResetEventSlim(initialState: false);
	}

	private static readonly System.Collections.Concurrent.ConcurrentQueue<McpJob> McpQueue = new System.Collections.Concurrent.ConcurrentQueue<McpJob>();

	private static StringBuilder CaptureSink;

	private static readonly UTF8Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static readonly Dictionary<string, int> FieldCache = new Dictionary<string, int>();

	private static readonly Dictionary<string, nint> ClassCache = new Dictionary<string, nint>();

	private static readonly List<nint> Images = new List<nint>();

	private static nint DriverInst = IntPtr.Zero;

	private static DateTime NextRescan = DateTime.MinValue;
	private static long LastPollMs;
	private static int Regions;
	private static int PtrHits;
	private static int StructHits;
	private static string VarScanInfo = "";
	private static readonly List<int> SizeSamples = new List<int>();
	private static bool LogOn;

	private static DateTime NextBeat = DateTime.MinValue;

	private static int MyColor = 0;


	private static int LastHash = 0;


	private static bool loggedOff = false;

	private static bool loggedStatic = false;

	private static bool loggedOffFail = false;

	private static DateTime LastScanLog = DateTime.MinValue;

	private static int LastPrintedHash = -1;

	private static string LastWinText = "";


	private static string MdPath = "";

	private static nint C_Driver;

	private static nint C_GameState;



	private static readonly Dictionary<int, string> TurnType = new Dictionary<int, string>();

	private static readonly Dictionary<string, string> TurnTypeZh = new Dictionary<string, string>();

	private static readonly Dictionary<int, string> BirdEn = new Dictionary<int, string>();

	private static readonly Dictionary<string, string> ZhBirds = new Dictionary<string, string>();

	private static readonly Dictionary<string, string> ZhBonuses = new Dictionary<string, string>();
	// 离线补充数据：abilities.json（鸟卡能力文本）、wingspan_bonus.json（奖励卡档位）
	private static readonly Dictionary<int, string> BirdPower = new Dictionary<int, string>();
	private static readonly Dictionary<int, string> BonusTier = new Dictionary<int, string>();
	private static readonly Dictionary<string, string> ZhBonusDesc = new Dictionary<string, string>();
	private static readonly Dictionary<int, int> BonusPct = new Dictionary<int, int>();


	private static readonly Dictionary<int, string> LastAction = new Dictionary<int, string>();

	private static readonly Dictionary<int, int[]> HandCache = new Dictionary<int, int[]>();

	private static readonly Dictionary<int, int[]> BonusCache = new Dictionary<int, int[]>();

	private static readonly Dictionary<int, string> GoalEn = new Dictionary<int, string>();

	// 目标板块中文短名（GoalTileName 枚举 → 中文；游戏内无对应 I2 词条，只能自建映射）
	private static readonly Dictionary<string, string> GoalZhShort = new Dictionary<string, string>
	{
		{ "Empty", "无目标" },
		{ "Birds_in_Forest", "森林中的鸟" },
		{ "Birds_in_Grassland", "草原中的鸟" },
		{ "Birds_in_Wetland", "湿地中的鸟" },
		{ "Eggs_in_Forest", "森林中的蛋" },
		{ "Eggs_in_Grassland", "草原中的蛋" },
		{ "Eggs_in_Wetland", "湿地中的蛋" },
		{ "Sets_of_Eggs", "成套的蛋" },
		{ "Birds_with_Bowl_Nests_with_Egg", "碗状巢且有蛋的鸟" },
		{ "Birds_with_Cavity_Nests_with_Egg", "树洞巢且有蛋的鸟" },
		{ "Birds_with_Ground_Nests_with_Egg", "地面巢且有蛋的鸟" },
		{ "Birds_with_Platform_Nests_with_Egg", "平台巢且有蛋的鸟" },
		{ "Eggs_in_Bowl_Nests", "碗状巢中的蛋" },
		{ "Eggs_in_Cavity_Nests", "树洞巢中的蛋" },
		{ "Eggs_in_Ground_Nests", "地面巢中的蛋" },
		{ "Eggs_in_Platform_Nests", "平台巢中的蛋" },
		{ "Total_Birds", "鸟类总数" },
		{ "Any_Food_in_Personal_Supply", "个人食物区里的食物" },
		{ "Birds_Worh_More_4_Points", "4分以上的鸟" },
		{ "Birds_in_One_Row", "同一行的鸟" },
		{ "Brown_Powers_Count", "棕色能力数量" },
		{ "Birds_with_Tucked_Cards", "塞有卡牌的鸟" },
		{ "Filled_Collumns", "填满的列" },
		{ "Birds_with_No_Eggs", "没有蛋的鸟" },
		{ "Birds_Cards_in_Hand", "手牌数量" },
		{ "Food_Cost_of_Played_Bird", "已打出鸟的食物费用" },
		{ "Birds_with_White_and_No_Powers", "白色能力与无能力的鸟" },
		{ "Invertebrate_in_food_cost_of_your_birds", "鸟卡费用中的虫" },
		{ "Rodent_and_fish_in_food_cost_of_your_birds", "鸟卡费用中的鼠和鱼" },
		{ "Fruit_and_seed_in_food_cost_of_your_birds", "鸟卡费用中的果和麦" },
		{ "No_goal", "无目标" },
		{ "Beak_pointing_left", "鸟喙朝左的鸟" },
		{ "Beak_pointing_right", "鸟喙朝右的鸟" },
		{ "Cubes_on_play_a_bird", "打出鸟时放置的木块" },
		{ "Birds_worth_less_or_equal_3_points", "3分及以下的鸟" },
		{ "Tokens_in_Forest", "森林中的标记" },
		{ "Tokens_in_Grassland", "草原中的标记" },
		{ "Tokens_in_Wetland", "湿地中的标记" },
		{ "Tokens_in_any_one_horizontal_row", "同一横行的标记" },
		{ "Horizontal_rows_with_al_least_one_token", "至少一个标记的横行" },
		{ "Tokens_not_on_edge_of_map", "不在地图边缘的标记" },
		{ "Tokens_on_edge_of_map", "地图边缘的标记" },
		{ "Tokens_on_nest_slots", "巢位上的标记" },
		{ "Tokens_on_food_slots", "食物位上的标记" },
		{ "Tokens_on_pairs_of_matching_symbols", "成对符号上的标记" },
		{ "Total_tokens_on_map", "地图上的标记总数" },
		{ "Fewest_tokens_on_bonus_slots", "奖励位标记最少" },
	};

	private static readonly Dictionary<string, string> GoalZhMap = new Dictionary<string, string>();

	private static int LastEndHash = -1;

	private static readonly Queue<string> FlowQueue = new Queue<string>();
	private static string FlowLastStep = "";   // 最近执行的一步
	private static string FlowLastResult = ""; // 该步结果
	private static string FlowAbortMsg = "";   // 流程中止原因（空=没中止）

	private static long FlowNextAtMs;

	private static long FlowWaitUntilMs;

	private const uint MEM_COMMIT = 4096u;

	private const uint MEM_RESERVE = 8192u;

	private const uint PAGE_EXECUTE_READWRITE = 64u;

	private const uint INPUT_KEYBOARD = 1u;

	private const uint KEYEVENTF_KEYUP = 2u;

	private static Action MainTickDelegate;

	private static Action OriginalSendWillRender;

	private static nint OrigSendWillRenderPtr;

	private static volatile bool OnMainThreadAttached = false;

	private static int MainTickCount = 0;

	private static volatile bool InMainTick = false;

	private static volatile bool MainHookInstalled = false;


	private static nint CachedLocalPlayer = IntPtr.Zero;

	private static nint CachedRunner = IntPtr.Zero;

	private static nint PendingCoroutine = IntPtr.Zero;


	private static readonly string ActLogPath = "D:\\Document\\DPH Workspace\\Skills安装\\动作测试\\动作测试记录.md";

	private static nint C_TmpUI;

	private static nint C_BtnUI;

	private static nint C_SelUI;

	private static readonly List<string> UiCmds = new List<string>();

	private static DateTime UiNext = DateTime.MinValue;

	private static string UiLastFp = "";

	private static int _scrW = 1920;

	private static int _scrH = 1080;

	private static nint _getTr;

	private static nint _getPos;

	private static nint _getScale;

	private static nint _getCull;

	private static nint _canvasOff;

	private static nint _rendererOff;

	private static bool _fieldsReady;

	private static nint _typeCanvas;

	private static nint _typeGroup;

	private static nint _getComp;

	private static nint _getAlpha;

	private static nint _getParentTr;

	private static nint _beEnabled2;

	private static nint _typeCanvas2;

	private static nint _typeGroup2;

	private static nint _getComp2;

	private static int _offEnabled;

	private static int _offAlpha;

	private static bool _visReady;

	private static nint _osnapObj;

	private static int[] _osnap;

	private static int[] _decSnap;

	private static readonly string[] DecFields = new string[8] { "_foodSelected", "_cardsTakenTmp", "_cardsAvailable", "_bonuses", "_bonusCardTaken", "_cardsTaken", "_bonusScreenSelection", "_birdScreenSelection" };

	private static readonly string[] PopupClasses = new string[6] { "AwaitablePopup", "PlayerAnnouncerPopup", "InfoPopup", "Popup", "BasePopup", "ConfirmPopup" };


	private static string LearnBefore = "";

	private static DateTime LearnAt = DateTime.MinValue;


	private static bool PrevDown = false;

	private static readonly Dictionary<string, double[]> Hotspots = new Dictionary<string, double[]>();


	private static readonly List<string> Script = new List<string>();


	private static DateTime NextScript = DateTime.MinValue;









	private static nint C_Tmp;

	private static nint HookSlot = IntPtr.Zero;

	private static nint HookSlot2 = IntPtr.Zero;



	private static string UiPath => Path.Combine(OutDir, "ui.txt");

	private static string UiMdPath => Path.Combine(OutDir, "ui.md");


	private static int StaticInt(nint cls, string fieldName)
	{
		nint num = Marshal.AllocHGlobal(8);
		try
		{
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(cls, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num2) & 0x10) != 0 && !((CStr(il2cpp_field_get_name(num2)) ?? "") != fieldName))
				{
					il2cpp_field_static_get_value(num2, num);
					return Marshal.ReadInt32(num);
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
		return 0;
	}

	private static string DlcOfId(int id)
	{
		nint num = ClassAny("", "BirdDatabase");
		if (num == 0)
		{
			return "";
		}
		int num2 = StaticInt(num, "BaseGameBirdsCount");
		int num3 = StaticInt(num, "SwiftStartBirdsCount");
		int num4 = StaticInt(num, "EuropeanExpansionBirdsCount");
		int num5 = StaticInt(num, "OceaniaExpansionBirdsCount");
		int num6 = StaticInt(num, "AsianExpansionBirdsCount");
		int num7 = StaticInt(num, "BritishBirdsFanPackBirdsCount");
		int num8 = StaticInt(num, "AdditionalAsianAviansFanPackBirdsCount");
		int num9 = StaticInt(num, "BirdsOfContinentalEuropeCount");
		int num10 = 0;
		num10 += num2;
		if (id <= num10)
		{
			return "基础";
		}
		num10 += num3;
		if (id <= num10)
		{
			return "快速开始";
		}
		num10 += num4;
		if (id <= num10)
		{
			return "欧洲";
		}
		num10 += num5;
		if (id <= num10)
		{
			return "大洋洲";
		}
		num10 += num6;
		if (id <= num10)
		{
			return "亚洲";
		}
		num10 += num7;
		if (id <= num10)
		{
			return "英国";
		}
		num10 += num8;
		if (id <= num10)
		{
			return "亚洲新增";
		}
		num10 += num9;
		if (id <= num10)
		{
			return "欧陆";
		}
		return "其他";
	}

	private static string HabitatZhFromSprite(string sprite)
	{
		if (string.IsNullOrEmpty(sprite))
		{
			return "";
		}
		string text = sprite.Replace("icon_habitat_", "").ToUpperInvariant();
		List<string> list = new List<string>();
		if (text.IndexOf('F') >= 0)
		{
			list.Add("森林");
		}
		if (text.IndexOf('G') >= 0)
		{
			list.Add("草原");
		}
		if (text.IndexOf('W') >= 0)
		{
			list.Add("湿地");
		}
		return string.Join("/", list);
	}

	private static string NestZh(string sprite)
	{
		if (string.IsNullOrEmpty(sprite))
		{
			return "";
		}
		return sprite.Replace("IconNest", "");
	}

	private static string FoodFromFloats(double inv, double seed, double fruit, double fish, double rodent, double wild)
	{
		List<string> req = new List<string>();
		List<string> alt = new List<string>();
		Add("虫", inv);
		Add("麦", seed);
		Add("果", fruit);
		Add("鱼", fish);
		Add("鼠", rodent);
		if (req.Count == 0 && alt.Count == 0 && wild <= 0.01)
		{
			return "免费";
		}
		string text = ((wild > 0.01) ? "全" : "");
		string text2 = Fmt(req);
		string text3 = string.Join("/", alt);
		if (alt.Count > 0 && req.Count == 0)
		{
			if (text.Length <= 0)
			{
				return text3;
			}
			return text + "/" + text3;
		}
		if (alt.Count > 0)
		{
			return text2 + "+" + text3;
		}
		if (text.Length > 0)
		{
			if (text2.Length <= 0)
			{
				return text;
			}
			return text + "+" + text2;
		}
		return text2;
		void Add(string nm, double v)
		{
			if (!(v <= 0.01))
			{
				int num = (int)Math.Round(v);
				if (Math.Abs(v - (double)num) < 0.15 && num >= 1)
				{
					for (int i = 0; i < num; i++)
					{
						req.Add(nm);
					}
				}
				else
				{
					alt.Add(nm);
				}
			}
		}
		static string Fmt(List<string> list)
		{
			List<string> list2 = new List<string>();
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			foreach (string item in list)
			{
				if (!dictionary.ContainsKey(item))
				{
					dictionary[item] = 0;
					list2.Add(item);
				}
				dictionary[item]++;
			}
			List<string> list3 = new List<string>();
			foreach (string item2 in list2)
			{
				for (int fi = 0; fi < dictionary[item2]; fi++) list3.Add(item2);
			}
			return string.Join("+", list3);
		}
	}

	private static CardRec BuildRec(int id)
	{
		CardRec cardRec = new CardRec
		{
			Id = id,
			Name = BirdZh(id),
			Dlc = DlcOfId(id)
		};
		nint bd = BirdDataById(id);
		if (!Ok(bd))
		{
			return cardRec;
		}
		List<string> list = new List<string>();
		if (Prop(bd, "HabitatForest") == "True")
		{
			list.Add("森林");
		}
		if (Prop(bd, "HabitatGrass") == "True")
		{
			list.Add("草原");
		}
		if (Prop(bd, "HabitatWetlands") == "True")
		{
			list.Add("湿地");
		}
		cardRec.Habitats = string.Join("/", list);
		if (int.TryParse(Prop(bd, "NestType") ?? "", out var result))
		{
			switch (result)
			{
			case 1:
				cardRec.Nest = "地面";
				break;
			case 2:
				cardRec.Nest = "碗状";
				break;
			case 3:
				cardRec.Nest = "平台";
				break;
			case 4:
				cardRec.Nest = "树洞";
				break;
			case 5:
				cardRec.Nest = "任意";
				break;
			default:
				cardRec.Nest = "无";
				break;
			}
		}
		if (int.TryParse(Prop(bd, "EggLimit") ?? "", out var result2))
		{
			cardRec.Eggs = result2;
		}
		if (int.TryParse(Prop(bd, "VictoryPoints") ?? "", out result2))
		{
			cardRec.Points = result2;
		}
		if (int.TryParse(Prop(bd, "WingspanCM") ?? "", out result2))
		{
			cardRec.Wingspan = result2;
		}
		double d;
		cardRec.Food = FoodFromFloats(Fd("FoodInvertebrate"), Fd("FoodSeed"), Fd("FoodFruit"), Fd("FoodFish"), Fd("FoodRodent"), Fd("FoodWild"));
		return cardRec;
		double Fd(string n)
		{
			if (!double.TryParse(Prop(bd, n) ?? "0", out d))
			{
				return 0.0;
			}
			return d;
		}
	}

	private static CardRec GetCard(int id)
	{
		SeedCardsFromFiles();
		if (CardCache.TryGetValue(id, out var value))
		{
			return value;
		}
		value = BuildRec(id);
		CardCache[id] = value;
		return value;
	}



	private static nint BirdDataById(int id)
	{
		nint num = ClassAny("", "BirdDatabase");
		if (num == 0)
		{
			return 0;
		}
		nint num2 = il2cpp_class_get_method_from_name(num, ".cctor", 0);
		if (num2 != 0)
		{
			nint exc = 0;
			try
			{
				il2cpp_runtime_invoke(num2, 0, null, out exc);
			}
			catch
			{
			}
		}
		nint num3 = Marshal.AllocHGlobal(8);
		try
		{
			nint iter = 0;
			while (true)
			{
				nint num4 = il2cpp_class_get_fields(num, ref iter);
				if (num4 == 0)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num4) & 0x10) != 0 && !((CStr(il2cpp_field_get_name(num4)) ?? "") != "_birds"))
				{
					il2cpp_field_static_get_value(num4, num3);
					nint num5 = Marshal.ReadInt32(num3);
					if (!Ok(num5))
					{
						return 0;
					}
					int num6 = I(num5, 12);
					if (num6 <= 0)
					{
						return 0;
					}
					int num7 = id;
					if (num7 >= num6)
					{
						num7 = num6 - 1;
					}
					if (num7 < 0)
					{
						num7 = 0;
					}
					return Marshal.ReadInt32(((IntPtr)num5).ToInt32() + 16 + num7 * 4);
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num3);
		}
		return 0;
	}

	private static string PropValue(nint v, int depth)
	{
		if (!Ok(v) || depth > 3)
		{
			return null;
		}
		string text = SafeClassName(RP(v)) ?? "";
		if (text.StartsWith("Boolean"))
		{
			return (I(v, 8) != 0).ToString();
		}
		if (text.StartsWith("Int32"))
		{
			return I(v, 8).ToString();
		}
		if (text.StartsWith("Single"))
		{
			return F(v, 8).ToString("0.##");
		}
		if (text.StartsWith("String"))
		{
			return Str(v);
		}
		if (text.IndexOf("Obscured", StringComparison.Ordinal) >= 0)
		{
			if (text.IndexOf("Bool", StringComparison.Ordinal) >= 0)
			{
				return (Marshal.ReadByte(((IntPtr)v).ToInt32() + 17) != 0).ToString();
			}
			if (text.IndexOf("Float", StringComparison.Ordinal) >= 0)
			{
				return F(v, 24).ToString("0.##");
			}
			return I(v, 20).ToString();
		}
		if (!text.StartsWith("System."))
		{
			return I(v, 8).ToString();
		}
		return text;
	}

	private static string Prop(nint obj, string name)
	{
		if (!Ok(obj))
		{
			return null;
		}
		nint num = il2cpp_class_get_method_from_name(RP(obj), "get_" + name, 0);
		if (num == 0)
		{
			return null;
		}
		try
		{
			return PropValue(Invoke1(num, obj, 0), 0);
		}
		catch
		{
			return null;
		}
	}



	private static List<string> SpritesOfGo(nint go)
	{
		List<string> list = new List<string>();
		if (!Ok(go))
		{
			return list;
		}
		nint num = ClassAny("UnityEngine", "MonoBehaviour");
		if (num == 0)
		{
			return list;
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(num));
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint exc = 0;
		nint num3 = il2cpp_runtime_invoke(m, go, new nint[2]
		{
			num2,
			BoxInt(1)
		}, out exc);
		int num4 = (Ok(num3) ? I(num3, 12) : 0);
		for (int i = 0; i < num4; i++)
		{
			nint num5 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 16 + i * 4);
			if (!Ok(num5))
			{
				continue;
			}
			nint num6 = il2cpp_class_get_method_from_name(RP(num5), "get_sprite", 0);
			if (num6 == 0)
			{
				continue;
			}
			nint num7 = Invoke1(num6, num5, 0);
			if (!Ok(num7))
			{
				continue;
			}
			nint num8 = il2cpp_class_get_method_from_name(RP(num7), "get_name", 0);
			if (num8 != 0)
			{
				nint num9 = Invoke1(num8, num7, 0);
				string text = (Ok(num9) ? Str(num9) : null);
				if (!string.IsNullOrEmpty(text) && !list.Contains(text))
				{
					list.Add(text);
				}
			}
		}
		return list;
	}











	private static bool DecryptObscured(nint v, out int intVal, out float floatVal, out bool boolVal)
	{
		intVal = 0;
		floatVal = 0f;
		boolVal = false;
		if (!Ok(v))
		{
			return false;
		}
		int v2 = I(v, 8);
		int v3 = I(v, 12);
		nint num = il2cpp_class_get_method_from_name(RP(v), "Decrypt", 2);
		if (num == 0)
		{
			return false;
		}
		try
		{
			nint num2 = il2cpp_runtime_invoke(num, 0, new nint[2]
			{
				BoxInt(v3),
				BoxInt(v2)
			}, out var exc);
			if (exc != 0 || !Ok(num2))
			{
				return false;
			}
			intVal = I(num2, 8);
			floatVal = BitConverter.Int32BitsToSingle(intVal);
			boolVal = intVal != 0;
			return true;
		}
		catch
		{
			return false;
		}
	}


	private static List<int> BirdsOfDlc(int flag)
	{
		List<int> list = new List<int>();
		nint num = ClassAny("", "BirdDatabase");
		if (num == 0)
		{
			return list;
		}
		nint num2 = il2cpp_class_get_method_from_name(num, "GetAllBirdsFromDLCs", 1);
		if (num2 == 0)
		{
			return list;
		}
		_ = dlcFieldCache;
		nint num3 = il2cpp_runtime_invoke(num2, 0, new nint[1] { BoxInt(flag) }, out var exc);
		if (exc != 0 || !Ok(num3))
		{
			return list;
		}
		string text = SafeClassName(RP(num3)) ?? "";
		if (text.IndexOf("Array", StringComparison.Ordinal) >= 0 || text.IndexOf("[]", StringComparison.Ordinal) >= 0)
		{
			int num4 = I(num3, 12);
			for (int i = 0; i < num4 && i < 800; i++)
			{
				nint num5 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 16 + i * 4);
				if (Ok(num5))
				{
					list.Add(I(num5, 8));
				}
			}
		}
		else
		{
			int[] array = Ints(num3);
			foreach (int item in array)
			{
				list.Add(item);
			}
		}
		return list;
	}



	// 选牌界面读卡面：BirdCardView 上就有 Food/Wingspan/VictoryPoints/BirdPowerTextMesh
	// 把卡面富文本洗成可读：sprite→食物名，去掉 size 标签
	private static string CleanCardText(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		s = s.Replace("<size=70%>", "").Replace("<size=80%>", "").Replace("</size>", "").Replace("<size=100%>", "");
		s = s.Replace("<sprite name=\"food_invertebrate\">", "虫").Replace("<sprite name=\"food_seed\">", "麦")
			.Replace("<sprite name=\"food_fruit\">", "果").Replace("<sprite name=\"food_fish\">", "鱼")
			.Replace("<sprite name=\"food_rodent\">", "鼠").Replace("<sprite name=\"food_nectar\">", "蜜")
			.Replace("<sprite name=\"food_any\">", "任意食物").Replace("<sprite name=\"card\">", "卡")
			.Replace("<sprite name=\"egg\">", "蛋").Replace("<sprite name=\"wingspan_left\">", "").Replace("<sprite name=\"wingspan_right\">", "");
		return s.Replace("\n", " ").Trim();
	}







	private static string InfoGameVersion()
	{
		try
		{
			nint app = ClassAny("UnityEngine", "Application");
			nint gv = app != 0 ? il2cpp_class_get_method_from_name(app, "get_version", 0) : 0;
			if (gv != 0)
			{
				nint r = il2cpp_runtime_invoke(gv, 0, null, out nint e);
				if (e == 0 && Ok(r)) return Str(r) ?? "?";
			}
		}
		catch { }
		return "?";
	}

	private static string InfoBirds()
	{
		LoadZh();
		var sb = new StringBuilder("{\"game\":\"" + JsonEscSafe(InfoGameVersion()) + "\",\"birds\":{");
		int n = 0;
		for (int id = 1; id <= 700; id++)
		{
			nint bd = BirdDataById(id);
			if (!Ok(bd)) continue;
			int beak = FI(bd, "<BeakDirection>k__BackingField", -1);
			int header = FI(bd, "<BirdPowerHeader>k__BackingField", -1);
			int power = FI(bd, "<PowerType>k__BackingField", -1);
			if (header < 0 && power < 0) continue;
			CardRec rec = GetCard(id);
			string text = StdPlain(Translate("BirdCards/Powers/" + id) ?? TranslateViaLocalize("BirdCards/Powers/" + id) ?? "");
			if (n++ > 0) sb.Append(",");
			sb.Append("\"").Append(id).Append("\":{");
			sb.Append("\"name\":\"").Append(JsonEscSafe(rec.Name)).Append("\",");
			sb.Append("\"dlc\":\"").Append(JsonEscSafe(rec.Dlc)).Append("\",");
			sb.Append("\"habitats\":\"").Append(JsonEscSafe(rec.Habitats)).Append("\",");
			sb.Append("\"food\":\"").Append(JsonEscSafe(rec.Food)).Append("\",");
			sb.Append("\"nest\":\"").Append(JsonEscSafe(rec.Nest)).Append("\",");
			sb.Append("\"eggs\":").Append(rec.Eggs).Append(",");
			sb.Append("\"points\":").Append(rec.Points).Append(",");
			sb.Append("\"wingspan\":").Append(rec.Wingspan).Append(",");
			sb.Append("\"beak\":").Append(beak).Append(",");
			sb.Append("\"header\":").Append(header).Append(",");
			sb.Append("\"power\":").Append(power).Append(",");
			sb.Append("\"predator\":").Append(Prop(bd, "IsPredator") == "True" ? "true" : "false").Append(",");
			sb.Append("\"flocking\":").Append(Prop(bd, "IsFlocking") == "True" ? "true" : "false").Append(",");
			sb.Append("\"tucking\":").Append(Prop(bd, "IsTucking") == "True" ? "true" : "false").Append(",");
			sb.Append("\"caching\":").Append(Prop(bd, "IsCachingFood") == "True" ? "true" : "false").Append(",");
			sb.Append("\"flightless\":").Append(Prop(bd, "IsFlightless") == "True" ? "true" : "false").Append(",");
			sb.Append("\"givesBonus\":").Append(Prop(bd, "GivesBonusCard") == "True" ? "true" : "false").Append(",");
			sb.Append("\"powerText\":\"").Append(JsonEscSafe(text)).Append("\"}");
		}
		sb.Append("}}");
		try { File.WriteAllText(Path.Combine(OutDir, "info_birds.json"), sb.ToString()); } catch { }
		return "info_birds.json birds=" + n;
	}

	private static string InfoBonuses()
	{
		LoadZh();
		var sb = new StringBuilder("{\"game\":\"" + JsonEscSafe(InfoGameVersion()) + "\",\"bonuses\":{");
		int n = 0;
		try
		{
			string p = Path.Combine(OutDir, "wingspan_bonus.json");
			if (File.Exists(p))
			using (var doc = JsonDocument.Parse(File.ReadAllText(p)))
			{
				JsonElement cards;
				if (doc.RootElement.TryGetProperty("cards", out cards) && cards.ValueKind == JsonValueKind.Array)
				{
					foreach (var c in cards.EnumerateArray())
					{
						JsonElement idEl;
						if (!c.TryGetProperty("id", out idEl)) continue;
						int gid = LooseInt(idEl) - 1;
						if (gid <= 0) continue;
						var pts = new List<int>();
						var cnt = new List<int>();
						JsonElement pe, ce;
						if (c.TryGetProperty("points", out pe) && pe.ValueKind == JsonValueKind.Array)
							foreach (var x in pe.EnumerateArray()) pts.Add(LooseInt(x));
						if (c.TryGetProperty("bird_counts", out ce) && ce.ValueKind == JsonValueKind.Array)
							foreach (var x in ce.EnumerateArray()) cnt.Add(LooseInt(x));
						if (pts.Count < 2 || cnt.Count < 3) continue;
						bool allZero = cnt[0] == 0 && cnt[1] == 0 && cnt[2] == 0;
						string tier = allZero ? "每张" + pts[0] + "分"
							: (pts[1] == 0 ? cnt[0] + "张+:" + pts[0] + "分"
							: cnt[0] + "到" + cnt[1] + "张:" + pts[0] + "分 / " + cnt[2] + "张+:" + pts[1] + "分");
						int pct = 0;
						JsonElement pctEl;
						if (c.TryGetProperty("design_pct", out pctEl))
						{
							double dp;
							if (double.TryParse(pctEl.ValueKind == JsonValueKind.String ? pctEl.GetString() : pctEl.GetRawText(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dp))
								pct = (int)Math.Round(dp * 100);
						}
						if (n++ > 0) sb.Append(",");
						sb.Append("\"").Append(gid).Append("\":{");
						sb.Append("\"name\":\"").Append(JsonEscSafe(BonusZh(gid))).Append("\",");
						sb.Append("\"desc\":\"").Append(JsonEscSafe(StdBonusDesc(gid))).Append("\",");
						sb.Append("\"tier\":\"").Append(JsonEscSafe(tier)).Append("\",");
						sb.Append("\"pct\":").Append(pct).Append(",");
						sb.Append("\"points\":[").Append(pts[0]).Append(",").Append(pts[1]).Append("],");
						sb.Append("\"counts\":[").Append(cnt[0]).Append(",").Append(cnt[1]).Append(",").Append(cnt[2]).Append("]}");
					}
				}
			}
		}
		catch { }
		sb.Append("}}");
		try { File.WriteAllText(Path.Combine(OutDir, "info_bonuses.json"), sb.ToString()); } catch { }
		return "info_bonuses.json bonuses=" + n;
	}

	private static string InfoLoc()
	{
		nint lsd = GetLangSourceData();
		if (!Ok(lsd)) return "info_loc: 拿不到 LanguageSourceData";
		nint m = il2cpp_class_get_method_from_name(RP(lsd), "GetTermsList", 1);
		if (m == 0) return "info_loc: 无 GetTermsList";
		nint list = il2cpp_runtime_invoke(m, lsd, new nint[1] { 0 }, out nint e);
		if (e != 0 || !Ok(list)) return "info_loc: GetTermsList 失败 exc=" + e.ToString("X");
		var terms = Objs(list);
		var sb = new StringBuilder("{\"count\":" + terms.Count + ",\"terms\":{");
		int n = 0;
		foreach (nint t in terms)
		{
			string term = Str(t);
			if (string.IsNullOrEmpty(term)) continue;
			string v = TranslateViaSourceData(term);
			if (string.IsNullOrEmpty(v)) continue;
			if (n++ > 0) sb.Append(",");
			sb.Append("\"").Append(JsonEscSafe(term)).Append("\":\"").Append(JsonEscSafe(v)).Append("\"");
		}
		sb.Append("}}");
		try { File.WriteAllText(Path.Combine(OutDir, "info_loc.json"), sb.ToString()); } catch { }
		return "info_loc.json terms=" + terms.Count + " translated=" + n;
	}

	private static string InfoVersion()
	{
		var sb = new StringBuilder("{");
		sb.Append("\"game\":\"").Append(JsonEscSafe(InfoGameVersion())).Append("\",");
		sb.Append("\"time\":\"").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("\",");
		sb.Append("\"translate\":").Append(Ok(GetLangSourceData()) ? "true" : "false");
		sb.Append("}");
		try { File.WriteAllText(Path.Combine(OutDir, "info_version.json"), sb.ToString()); } catch { }
		return "info_version.json " + sb.ToString();
	}

	// ================= 标准卡面输出（唯一实现：pick_draft 与 get_state(bird) 共用） =================
	// 字段来源与取值规则见：模组/wingspan-开局信息输出标准.md
	private static readonly string[] BeakZhNames = new string[] { "左", "右", "左右双向", "直前", "左+直前" };

	// 去富文本：先按 CleanCardText 把 sprite 换成中文，再兜底剥掉剩余标签
	// 图标(TMP sprite) → 文本：卡面里的巢/栖息地/食物/卡牌图标在纯文本里是空白，必须映射成字
	private static string IconZh(string key)
	{
		if (string.IsNullOrEmpty(key)) return "[图标]";
		string k = key.ToLowerInvariant();
		// 具体图标先于泛类判断（巢型/投食器/奖励卡/群飞）
		if (k.Contains("nest_ground")) return "地面巢";
		if (k.Contains("nest_bowl")) return "碗状巢";
		if (k.Contains("nest_wild")) return "星形巢";
		if (k.Contains("nest_cavity")) return "树洞巢";
		if (k.Contains("nest_platform")) return "平台巢";
		if (k.Contains("birdfeeder")) return "投食器";
		if (k.Contains("flocking")) return "群飞";
		if (k.Contains("bonus")) return "奖励卡";
		if (k.Contains("predator")) return "掠食";
		if (k.Contains("forest") || k.Contains("森林")) return "森林";
		if (k.Contains("grass") || k.Contains("草原")) return "草原";
		if (k.Contains("wetland") || k.Contains("湿地")) return "湿地";
		if (k.Contains("habitat") || k.Contains("栖息地")) return "任意栖息地";
		if (k.Contains("invertebrate") || k.Contains("虫")) return "虫";
		if (k.Contains("seed") || k.Contains("麦") || k.Contains("wheat")) return "麦";
		if (k.Contains("fruit") || k.Contains("果")) return "果";
		if (k.Contains("fish") || k.Contains("鱼")) return "鱼";
		if (k.Contains("rodent") || k.Contains("鼠")) return "鼠";
		if (k.Contains("nectar") || k.Contains("蜜")) return "蜜";
		if (k.Contains("food") || k.Contains("食物")) return "任意食物";
		if (k.Contains("nest") || k.Contains("巢")) return "鸟巢";
		if (k.Contains("egg") || k.Contains("蛋")) return "蛋";
		if (k.Contains("card") || k.Contains("卡")) return "卡";
		if (k.Contains("bird") || k.Contains("鸟")) return "鸟";
		if (k.Contains("wing") || k.Contains("翼展")) return "翼展";
		if (k.Contains("score") || k.Contains("point") || k.Contains("分")) return "分";
		if (k.Contains("player") || k.Contains("玩家")) return "玩家";
		if (k.Contains("feather") || k.Contains("羽")) return "羽毛";
		if (k.Contains("action") || k.Contains("行动")) return "行动";
		if (k.Contains("target") || k.Contains("目标")) return "目标";
		if (k.Contains("dice") || k.Contains("骰")) return "骰子";
		if (k.Contains("tuck") || k.Contains("塞")) return "塞牌";
		if (k.Contains("cache") || k.Contains("储")) return "储食";
		if (k.Contains("predator") || k.Contains("掠食")) return "掠食";
		return "[" + key + "]";
	}

	internal static string StdPlainPub(string s) { try { return StdPlain(s) ?? ""; } catch { return s ?? ""; } }

	private static string StdPlain(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		s = CleanCardText(s);
		// 图标 → 文本：<sprite=3> / <sprite name="Bird">
		s = SpriteTagsToZh(s);
		var sb = new StringBuilder(s.Length);
		bool inTag = false;
		for (int i = 0; i < s.Length; i++)
		{
			char ch = s[i];
			if (ch == '<')
			{
				// 只有 '<' 后面是字母或 '/' 才当富文本标签；否则是字面量（如「如果<50cm」）
				char nx = i + 1 < s.Length ? s[i + 1] : '\0';
				if ((nx >= 'a' && nx <= 'z') || (nx >= 'A' && nx <= 'Z') || nx == '/') { inTag = true; continue; }
				sb.Append(ch); continue;
			}
			if (ch == '>') { if (inTag) { inTag = false; continue; } sb.Append(ch); continue; }
			if (!inTag) sb.Append(ch);
		}
		return sb.ToString().Replace("  ", " ").Trim();
	}

	// 只替换 sprite 标签：支持 <sprite=3>、<sprite name="Bird">、<sprite="Bird">
	private static string SpriteTagsToZh(string s)
	{
		int i = 0;
		var sb = new StringBuilder(s.Length);
		while (i < s.Length)
		{
			int st = s.IndexOf("<sprite", i, StringComparison.OrdinalIgnoreCase);
			if (st < 0) { sb.Append(s, i, s.Length - i); break; }
			sb.Append(s, i, st - i);
			int en = s.IndexOf('>', st);
			if (en < 0) { sb.Append(s, st, s.Length - st); break; }
			string tag = s.Substring(st + 7, en - st - 7);
			string name = null;
			int eq = tag.IndexOf('=');
			if (eq >= 0)
			{
				string v = tag.Substring(eq + 1).Trim().Trim('/').Trim();
				int ni = v.IndexOf("name", StringComparison.OrdinalIgnoreCase);
				if (ni >= 0)
				{
					int e2 = v.IndexOf('=', ni);
					if (e2 >= 0) v = v.Substring(e2 + 1);
				}
				name = v.Trim().Trim('"').Trim('\'').Trim();
			}
			else
			{
				int ni = tag.IndexOf("name", StringComparison.OrdinalIgnoreCase);
				if (ni >= 0) { int e2 = tag.IndexOf('=', ni); if (e2 >= 0) name = tag.Substring(e2 + 1).Trim().Trim('"').Trim('\'').Trim(); }
			}
			sb.Append(IconZh(name));
			i = en + 1;
		}
		return sb.ToString();
	}

	private static int StdBeakOf(int id)
	{
		nint bd = BirdDataById(id);
		return Ok(bd) ? FI(bd, "<BeakDirection>k__BackingField") : -1;
	}

	// 食物写法：全→任意食物、/→或、+ 保持、xN 已在 CardRec 里展开
	// 费用统一文案：无费用 = 「免费」。卡面数据里存的是「无」，所有对外输出都走这里。
	private static string CostZh(string food)
	{
		if (string.IsNullOrEmpty(food)) return "免费";
		string f0 = food.Trim();
		if (f0.Length == 0 || f0 == "无" || f0 == "免费") return "免费";
		return StdFood(f0);
	}

	private static string StdFood(string food)
	{
		// 【文案统一】无费用一律显示「免费」（卡面数据里存的是「无」，用户要求统一叫法）
		if (string.IsNullOrEmpty(food)) return "免费";
		var parts = new List<string>();
		foreach (string seg in food.Split('+'))
		{
			var toks = new List<string>();
			foreach (string t0 in seg.Split('/'))
			{
				string t = (t0 ?? "").Trim();
				if (t.Length == 0) continue;
				if (t == "无" || t == "免费") continue;
				if (t == "全" || t == "任意") t = "任意食物";
				toks.Add(t);
			}
			if (toks.Count > 0) parts.Add(string.Join("/", toks.ToArray()));
		}
		return parts.Count == 0 ? "免费" : string.Join("+", parts.ToArray());
	}

	// BirdPowerHeader(0..19) → 颜色/时机/标记
	private static void StdMapHeader(int header, out string color, out string timing, out List<string> marks)
	{
		color = ""; timing = ""; marks = new List<string>();
		switch (header)
		{
			case 1: case 2: case 3: case 17: color = "粉色"; timing = "回合轮转时"; break;
			case 4: case 5: case 6: color = "棕色"; timing = "激活时"; break;
			case 7: case 8: case 16: case 18: color = "白色"; timing = "打出时"; break;
			case 9: case 10: case 11: case 19: color = "绿色"; timing = "轮次结束"; break;
			case 12: case 13: case 14: case 15: color = "黄色"; timing = "游戏结束"; break;
		}
		if (header == 2 || header == 6 || header == 11 || header == 14 || header == 16) marks.Add("群飞");
		if (header == 3 || header == 5 || header == 10 || header == 13 || header == 18 || header == 19) marks.Add("掠食");
		if (header == 8 || header == 15 || header == 17 || header == 19) marks.Add("奖励卡");
	}

	// 鸟卡第 1 行（idx<=0 不带 #序号）
	private static string StdBirdLine1(int id, int idx)
	{
		CardRec rec = GetCard(id);
		var sb = new StringBuilder("  ");
		if (idx > 0) sb.Append("#").Append(idx).Append(" ");
		sb.Append("id=").Append(id > 0 ? id.ToString() : "-").Append(" ").Append(string.IsNullOrEmpty(rec.Name) ? "?" : rec.Name);
		sb.Append(" | 栖息地:").Append(string.IsNullOrEmpty(rec.Habitats) ? "未取到" : rec.Habitats);
		sb.Append(" | 食:").Append(StdFood(rec.Food));
		string nest = string.IsNullOrEmpty(rec.Nest) ? "未取到" : (rec.Nest == "任意" ? "星形" : rec.Nest);
		sb.Append(" | 巢:").Append(nest);
		sb.Append(" | 蛋容:").Append(rec.Eggs);
		int beak = StdBeakOf(id);
		sb.Append(" | 鸟喙朝向:").Append(beak >= 0 && beak < BeakZhNames.Length ? BeakZhNames[beak] : "未取到");
		sb.Append(" | 翼展:").Append(rec.Wingspan).Append("cm");
		sb.Append(" | 分:").Append(rec.Points);
		sb.Append(" |");
		return sb.ToString();
	}

	// 备用翻译：借用隐藏的 Localize 组件（不闪屏），SetTerm → 读目标文本 → 还原
	private static string TranslateViaLocalize(string term)
	{
		if (string.IsNullOrEmpty(term)) return null;
		nint cls = ClassAny("", "Localize");
		if (cls == 0) return null;
		nint setTerm = il2cpp_class_get_method_from_name(cls, "SetTerm", 1);
		nint getText = il2cpp_class_get_method_from_name(cls, "GetMainTargetsText", 0);
		nint getTerm = il2cpp_class_get_method_from_name(cls, "get_Term", 0);
		if (setTerm == 0 || getText == 0 || getTerm == 0) return null;
		var all = FindAllOfAll(cls);
		for (int pass = 0; pass < 2; pass++)
		{
			foreach (nint lz in all)
			{
				if (!Ok(lz)) continue;
				bool active = GoActive(lz);
				if (pass == 0 && active) continue;   // 先找未激活的，避免闪屏
				if (pass == 1 && !active) continue;
				try
				{
					nint ot = il2cpp_runtime_invoke(getTerm, lz, null, out nint e0);
					string oldTerm = (e0 == 0 && Ok(ot)) ? Str(ot) : null;
					nint ts = Str_Box(term);
					if (ts == 0) return null;
					il2cpp_runtime_invoke(setTerm, lz, new nint[1] { ts }, out nint e1);
					nint rt = il2cpp_runtime_invoke(getText, lz, null, out nint e2);
					string txt = (e2 == 0 && Ok(rt)) ? Str(rt) : null;
					if (!string.IsNullOrEmpty(oldTerm))
					{
						nint os = Str_Box(oldTerm);
						if (os != 0) il2cpp_runtime_invoke(setTerm, lz, new nint[1] { os }, out _);
					}
					if (!string.IsNullOrEmpty(txt) && txt != term) return txt;
				}
				catch { }
			}
		}
		return null;
	}

	// 卡在场上时：直接读 BirdPowerTextMesh 的已渲染文本
	private static string TmpAbilityOf(int id)
	{
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return null;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint v in FindAllOf(cls))
		{
			if (!Ok(v) || !InHier(v)) continue;
			string nm = SafeName(getName, getGoOf(v)) ?? "";
			if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
			nint tm = CompOfField(v, "BirdPowerTextMesh");
			if (!Ok(tm)) continue;
			int off;
			if (!FieldOff(RP(tm), "m_text", out off)) continue;
			string t = Str(P(tm, off));
			if (!string.IsNullOrEmpty(t)) return t;
		}
		return null;
	}

	// 鸟卡第 2 行：<颜色>能力[:标记] | <时机> | <正文>
	private static string StdBirdLine2(int id)
	{
		nint bd = BirdDataById(id);
		if (!Ok(bd)) return "       能力文字未取到";
		int header = FI(bd, "<BirdPowerHeader>k__BackingField", 0);
		int power = FI(bd, "<PowerType>k__BackingField", 0);
		if (power == 0 || header == 0) return "       无能力";
		string color, timing;
		List<string> marks;
		StdMapHeader(header, out color, out timing, out marks);
		if (Prop(bd, "IsCachingFood") == "True" && !marks.Contains("储食")) marks.Add("储食");
		if (Prop(bd, "IsTucking") == "True" && !marks.Contains("塞牌") && !marks.Contains("群飞")) marks.Add("塞牌");
		if (Prop(bd, "IsFlightless") == "True" && !marks.Contains("不会飞")) marks.Add("不会飞");
		string body = StdPlain(Translate("BirdCards/Powers/" + id) ?? "");
		if (body.Length == 0) body = StdPlain(TranslateViaLocalize("BirdCards/Powers/" + id) ?? "");
		if (body.Length == 0) body = StdPlain(TmpAbilityOf(id) ?? "");
		if (body.Length == 0)
		{
			string cached;
			if (BirdPower.TryGetValue(id, out cached)) body = StdPlain(cached ?? "");
		}
		if (body.Length == 0) body = "能力文字未取到";
		var sb = new StringBuilder("       ");
		sb.Append(string.IsNullOrEmpty(color) ? "能力" : color + "能力");
		if (marks.Count > 0) sb.Append(":").Append(string.Join("/", marks.ToArray()));
		if (!string.IsNullOrEmpty(timing)) sb.Append(" | ").Append(timing);
		sb.Append(" | ").Append(body);
		return sb.ToString();
	}

	private static string StdBonusDesc(int id)
	{
		if (ZhBonusDesc.Count == 0) LoadZh();
		string d;
		return ZhBonusDesc.TryGetValue(id.ToString(), out d) ? StdPlain(d) : "";
	}

	// 奖励卡第 1 行
	private static string StdBonusLine1(int id, int idx)
	{
		string desc = StdBonusDesc(id);
		string goal = desc.Length == 0 ? "未取到" : (desc.Length > 18 ? desc.Substring(0, 18) + "…" : desc);
		string tier;
		if (!BonusTier.TryGetValue(id, out tier) || string.IsNullOrEmpty(tier)) tier = "未取到";
		var sb = new StringBuilder("  ");
		if (idx > 0) sb.Append("B#").Append(idx).Append(" ");
		sb.Append("id=").Append(id).Append(" ").Append(BonusZh(id));
		sb.Append(" | ").Append(goal);
		sb.Append(" | ").Append(tier).Append(" |");
		return sb.ToString();
	}

	// 奖励卡第 2 行
	private static string StdBonusLine2(int id)
	{
		string desc = StdBonusDesc(id);
		if (desc.Length == 0) desc = "未取到";
		int pct;
		string tail = BonusPct.TryGetValue(id, out pct) && pct > 0 ? " | 占鸟类卡总数的" + pct + "%" : "";
		return "       " + desc + tail;
	}



	// 扫场景里的 BonusCardView 卡面（奖励卡页未展开时实例为 0，需要先翻页）
	private static int ScanBonusViews(List<string> bonLines, List<int> seen)
	{
		nint clsB = ClassAny("", "BonusCardView");
		if (clsB == 0) return 0;
		nint getName2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint bv in FindAllOf(clsB))
		{
			if (!Ok(bv) || !InHier(bv)) continue;
			string bnm = SafeName(getName2, getGoOf(bv)) ?? "";
			int bid = -1;
			int us2 = bnm.LastIndexOf('_');
			if (us2 > 0) int.TryParse(bnm.Substring(us2 + 1).Replace("(Clone)", "").Trim(), out bid);
			if (bid <= 0 || seen.Contains(bid)) continue;
			seen.Add(bid);
			n++;
			bonLines.Add(StdBonusLine1(bid, seen.Count));
			bonLines.Add(StdBonusLine2(bid));
		}
		return n;
	}


	// 托盘上的鸟卡（不可选，只做预览/后续托盘选择）
	private static List<int> TrayBirdIds()
	{
		var ids = new List<int>();
		try
		{
			nint clsV = ClassAny("", "BirdCardView");
			if (clsV == 0) return ids;
			nint gnm = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			foreach (nint v in FindAllOf(clsV))
			{
				if (!Ok(v) || !InHier(v)) continue;
				nint tr = InvokeInstance0(getTr, v);
				if (!InScopeLike(tr, "CardTray")) continue;
				string nm = SafeName(gnm, getGoOf(v)) ?? "";
				int us = nm.LastIndexOf('_');
				int id = -1;
				if (us > 0) int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id);
				if (id > 0 && !ids.Contains(id)) ids.Add(id);
			}
		}
		catch { }
		return ids;
	}













	private static nint StaticObj(nint cls, string fieldName)
	{
		nint num = Marshal.AllocHGlobal(8);
		try
		{
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(cls, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num2) & 0x10) != 0 && !((CStr(il2cpp_field_get_name(num2)) ?? "") != fieldName))
				{
					il2cpp_field_static_get_value(num2, num);
					return Marshal.ReadInt32(num);
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
		return 0;
	}


	private static string ClickViaOnClick(nint go)
	{
		try
		{
			nint num = ClassAny("UnityEngine.UI", "Button");
			if (num == 0)
			{
				return "没有 Button 类";
			}
			nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(num));
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
			nint exc = 0;
			nint num3 = il2cpp_runtime_invoke(m, go, new nint[2]
			{
				num2,
				BoxInt(1)
			}, out exc);
			if (!Ok(num3) || I(num3, 12) == 0)
			{
				return "该 GO 上没有 Button";
			}
			nint num4 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 16);
			if (!Ok(num4))
			{
				return "Button 指针无效";
			}
			nint num5 = il2cpp_class_get_method_from_name(RP(num4), "get_onClick", 0);
			if (num5 == 0)
			{
				return "没有 get_onClick";
			}
			nint num6 = Invoke1(num5, num4, 0);
			if (!Ok(num6))
			{
				return "onClick 为空";
			}
			nint num7 = il2cpp_class_get_method_from_name(RP(num6), "Invoke", 0);
			if (num7 == 0)
			{
				return "没有 Invoke";
			}
			nint exc2 = 0;
			il2cpp_runtime_invoke(num7, num6, null, out exc2);
			return "onClick.Invoke exc=" + ((IntPtr)exc2).ToString("X");
		}
		catch (Exception ex)
		{
			return "异常 " + ex.GetType().Name;
		}
	}








	private static string UiScreenCall(string arg)
	{
		nint num = ClassAny("", "CustomGameMenu_Screen");
		if (num == 0)
		{
			return "screencall: 没找到类";
		}
		nint[] array = FindAllOf(num);
		if (array.Length == 0)
		{
			return "screencall: 没找到实例";
		}
		// 【修正】用 owner 反查真正活着的 Screen，而不是 FindAllOf 的第一个
		nint obj = FindRealScreen();
		if (!Ok(obj))
		{
			foreach (nint o in array) if (Ok(o) && InHier(o)) { obj = o; break; }
		}
		if (!Ok(obj)) obj = array[0];
		// 安全校验：对象必须真的是 CustomGameMenu_Screen 且还在层级里
		// 否则 il2cpp_runtime_invoke 会访问已释放对象 → 游戏崩溃（0xc0000005）
		{
			string clsName = Str(il2cpp_class_get_name(RP(obj))) ?? "";
			bool inH = InHier(obj);
			// 层级里找不到 = 对象已销毁/未激活，绝不能再调用（会 AV 崩溃）
			// 类名只作辅助判断：部分对象取不到名字（空串），此时不拦
			if (!inH || (clsName.Length > 0 && clsName != "CustomGameMenu_Screen"))
			{
				return "screencall " + arg + " 已中止: 对象无效（class=" + clsName + " inHier=" + inH + "）";
			}
		}
		nint num2 = il2cpp_class_get_method_from_name(num, arg.Trim(), 0);
		if (num2 == 0)
		{
			return "screencall: 没找到方法 " + arg;
		}
		nint exc = 0;
		long t0 = NowMs();
		il2cpp_runtime_invoke(num2, obj, null, out exc);
		long dt = NowMs() - t0;
		return "screencall " + arg + " exc=" + ((IntPtr)exc).ToString("X") + " 耗时=" + dt + "ms"
			+ (dt < 50 ? " ⚠ 太快,可能没真正执行" : "");
	}



	private static nint FindActiveVariant(out int n)
	{
		n = 0;
		nint num = ClassAny("", "CustomGameMenuSettingsVariant");
		nint num2 = ClassAny("", "CustomPlayerSettings");
		if (num == 0 || num2 == 0)
		{
			return 0;
		}
		// 缓存：同一局内固定用第一次找到的那个 Variant（扫描顺序不稳定，会返回不同变体）
		if (Ok(CachedVariant) && RP(CachedVariant) == num)
		{
			n = 5;
			return CachedVariant;
		}
		int[] array = new int[5];
		for (int i = 0; i < 5; i++)
		{
			array[i] = SeatTypeRaw(i + 1);
		}
		nint firstLoose = 0;
		Regions = 0; PtrHits = 0; StructHits = 0; SizeSamples.Clear();
		int num3 = ((IntPtr)num).ToInt32();
		byte[] array2 = new byte[524288];
		long num4 = 0L;
		try
		{
			while (num4 < 2147483647L)
			{
				MBI info = default;
				if (VirtualQuery((nint)num4, ref info, Marshal.SizeOf(typeof(MBI))) == 0)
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
				if (((info.State == 4096) & flag) && num6 >= 4096 && num6 <= 629145600)
				{
					Regions++;
					for (long num8 = 0L; num8 < num6; num8 += array2.Length)
					{
						int num9 = (int)Math.Min(array2.Length, num6 - num8);
						nint read = 0;
						if (!ReadProcessMemory(Self, (nint)(num5 + num8), array2, num9, out read))
						{
							break;
						}
						int num10 = ((IntPtr)read).ToInt32();
						for (int j = 0; j + 4 <= num10; j += 4)
						{
							if (array2[j] != num3 % 256 || array2[j + 1] != (num3 >> 8) % 256 || array2[j + 2] != (num3 >> 16) % 256 || array2[j + 3] != (num3 >> 24) % 256)
							{
								continue;
							}
							nint num11 = (nint)(num5 + num8 + j);
							if (RP(num11) != num)
							{
								continue;
							}
							PtrHits++;
							nint num12 = P(num11, 20);   // PlayersSettings @20（实测布局）
							if (!Ok(num12))
							{
								continue;
							}
							int num13 = I(num12, 12);
							if (SizeSamples.Count < 8) SizeSamples.Add(num13);
							if (num13 < 2 || num13 > 5)
							{
								continue;
							}
							StructHits++;
							nint p = P(num12, 8);
							if (!Ok(p))
							{
								continue;
							}
							// 【修正】只验证结构（5 个 CustomPlayerSettings），不再要求座位类型与当前 UI 一致
							bool flag2 = true;
							int typeHits = 0;
							for (int k = 0; k < num13; k++)
							{
								nint num14 = Marshal.ReadInt32(((IntPtr)p).ToInt32() + 16 + k * 4);
								if (!Ok(num14) || RP(num14) != num2)
								{
									flag2 = false;
									break;
								}
								if (I(num14, 8) == array[k]) typeHits++;
							}
							if (flag2)
							{
								n = num13;
								// 若座位类型也吻合，优先返回（避免误命中别的变体）
								if (typeHits >= 4) { CachedVariant = num11; return num11; }
								if (num11 != 0 && firstLoose == 0) firstLoose = num11;
							}
						}
					}
				}
				num4 = num5 + num6;
			}
		}
		catch
		{
		}
		VarScanInfo = " [扫描 区域=" + Regions + " 指针命中=" + PtrHits + " 结构通过=" + StructHits + " 长度样本=" + string.Join(",", SizeSamples) + "]";
		if (firstLoose != 0) { n = 5; CachedVariant = firstLoose; return firstLoose; }
		return 0;
	}








	private static string ClickSeatPanel(string arg)
	{
		if (!int.TryParse(arg.Trim(), out var result))
		{
			return "seatpanel: 需要 1-5";
		}
		if (!Ok(FindPanel(result)))
		{
			return "seatpanel: 没找到面板 " + result;
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint num = ClassAny("", "MCButton");
		if (num == 0)
		{
			return "seatpanel: 没有 MCButton 类";
		}
		string text = "CustomGamePlayer_Panel (" + result + ")";
		nint[] array = FindAllOf(num);
		foreach (nint num2 in array)
		{
			if (!InHier(num2) || (SafeName(getName, getGoOf(num2)) ?? "") != "PlayerSkinButton")
			{
				continue;
			}
			nint num3 = InvokeInstance0(method2, num2);
			bool flag = false;
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num3))
				{
					break;
				}
				num3 = InvokeInstance0(method, num3);
				if (!Ok(num3))
				{
					break;
				}
				if ((SafeName(getName, getGoOf2(num3)) ?? "") == text)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				nint num4 = il2cpp_class_get_method_from_name(RP(num2), "OnPointerClick", 1);
				if (num4 != 0)
				{
					nint exc = 0;
					il2cpp_runtime_invoke(num4, num2, new nint[1] { MakePointerEventData() }, out exc);
					return "seatpanel " + result + " 点 PlayerSkinButton exc=" + ((IntPtr)exc).ToString("X");
				}
			}
		}
		return "seatpanel: 座位" + result + " 没找到 PlayerSkinButton";
	}



	private static nint BoxEnum(nint enumCls, int value)
	{
		try
		{
			if (enumCls == 0)
			{
				return 0;
			}
			nint num = il2cpp_object_new(enumCls);
			if (num == 0)
			{
				return 0;
			}
			Marshal.WriteInt32(((IntPtr)num).ToInt32() + 8, value);
			return num;
		}
		catch
		{
			return 0;
		}
	}






	private static string ProbeOnClick(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 2)
		{
			return "probe2: 用法 <n>|<按钮名>";
		}
		if (!int.TryParse(array[0].Trim(), out var result))
		{
			return "probe2: 需要 1-5";
		}
		string text = array[1].Trim();
		string text2 = "CustomGamePlayer_Panel (" + result + ")";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint[] array2 = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num in array2)
		{
			if ((SafeName(getName, getGoOf2(num)) ?? "") != text)
			{
				continue;
			}
			nint num2 = num;
			bool flag = false;
			for (int j = 0; j < 6; j++)
			{
				if (!Ok(num2))
				{
					break;
				}
				num2 = InvokeInstance0(method, num2);
				if (!Ok(num2))
				{
					break;
				}
				if ((SafeName(getName, getGoOf2(num2)) ?? "") == text2)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				nint goOf = getGoOf2(num);
				StringBuilder stringBuilder = new StringBuilder("probe2 座位" + result + " " + text);
				stringBuilder.Append(" go=" + ((IntPtr)goOf).ToString("X"));
				nint k = ClassAny("UnityEngine.UI", "Button");
				stringBuilder.Append(" Button类=" + ((IntPtr)k).ToString("X"));
				nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(k));
				nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
				nint exc = 0;
				nint num4 = il2cpp_runtime_invoke(m, goOf, new nint[2]
				{
					num3,
					BoxInt(1)
				}, out exc);
				int num5 = (Ok(num4) ? I(num4, 12) : (-1));
				stringBuilder.Append(" Button数=" + num5);
				if (num5 <= 0)
				{
					return stringBuilder.ToString();
				}
				nint num6 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 16);
				stringBuilder.Append(" btn=" + ((IntPtr)num6).ToString("X") + " cls=" + (Ok(num6) ? SafeClassName(RP(num6)) : "无效"));
				if (!Ok(num6))
				{
					return stringBuilder.ToString();
				}
				nint num7 = il2cpp_class_get_method_from_name(RP(num6), "get_onClick", 0);
				stringBuilder.Append(" get_onClick=" + ((IntPtr)num7).ToString("X"));
				if (num7 == 0)
				{
					return stringBuilder.ToString();
				}
				nint num8 = Invoke1(num7, num6, 0);
				stringBuilder.Append(" ev=" + ((IntPtr)num8).ToString("X") + " cls=" + (Ok(num8) ? SafeClassName(RP(num8)) : "无效"));
				if (!Ok(num8))
				{
					return stringBuilder.ToString();
				}
				if (FieldOff(RP(num8), "m_Calls", out var off))
				{
					nint num9 = P(num8, off);
					stringBuilder.Append(" m_Calls=" + ((IntPtr)num9).ToString("X") + " size=" + (Ok(num9) ? I(num9, 12) : (-1)));
				}
				return stringBuilder.ToString();
			}
		}
		return "probe2: 座位" + result + " 没找到 " + text;
	}

	private static string SeatClick2(string arg)
	{
		string[] array = arg.Split('|');
		if (array.Length < 2)
		{
			return "seat2: 用法 <n>|<按钮名>";
		}
		if (!int.TryParse(array[0].Trim(), out var result))
		{
			return "seat2: 需要 1-5";
		}
		string text = array[1].Trim();
		string text2 = "CustomGamePlayer_Panel (" + result + ")";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint[] array2 = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num in array2)
		{
			if ((SafeName(getName, getGoOf2(num)) ?? "") != text)
			{
				continue;
			}
			nint num2 = num;
			bool flag = false;
			for (int j = 0; j < 6; j++)
			{
				if (!Ok(num2))
				{
					break;
				}
				num2 = InvokeInstance0(method, num2);
				if (!Ok(num2))
				{
					break;
				}
				if ((SafeName(getName, getGoOf2(num2)) ?? "") == text2)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				return "座位" + result + " " + text + " -> " + ClickViaOnClick(getGoOf2(num));
			}
		}
		return "座位" + result + " 没找到 " + text;
	}

	private static List<string> TextsOfGoAny(nint go)
	{
		List<string> list = new List<string>();
		if (!Ok(go))
		{
			return list;
		}
		nint num = ClassAny("UnityEngine", "MonoBehaviour");
		if (num == 0)
		{
			return list;
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(num));
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint exc = 0;
		nint num3 = il2cpp_runtime_invoke(m, go, new nint[2]
		{
			num2,
			BoxInt(1)
		}, out exc);
		int num4 = (Ok(num3) ? I(num3, 12) : 0);
		for (int i = 0; i < num4; i++)
		{
			nint num5 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 16 + i * 4);
			if (!Ok(num5) || !FieldOff(RP(num5), "m_text", out var off))
			{
				continue;
			}
			string text = Str(P(num5, off));
			if (!string.IsNullOrEmpty(text))
			{
				text = text.Replace("\n", " ").Trim();
				if (text.Length != 0 && !list.Contains(text))
				{
					list.Add(text);
				}
			}
		}
		return list;
	}

	private static nint FieldObj(nint obj, string fieldName)
	{
		if (!Ok(obj))
		{
			return 0;
		}
		nint num = RP(obj);
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(num, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if (!((CStr(il2cpp_field_get_name(num2)) ?? "") != fieldName))
				{
					return P(obj, il2cpp_field_get_offset(num2));
				}
			}
			num = il2cpp_class_get_parent(num);
		}
		return 0;
	}




	private static string FoodZhFromSprite(string name)
	{
		string text = name.ToLowerInvariant();
		if (text.IndexOf("invertebrate") >= 0)
		{
			return "虫";
		}
		if (text.IndexOf("seed") >= 0)
		{
			return "麦";
		}
		if (text.IndexOf("fruit") >= 0)
		{
			return "果";
		}
		if (text.IndexOf("fish") >= 0)
		{
			return "鱼";
		}
		if (text.IndexOf("rodent") >= 0)
		{
			return "鼠";
		}
		if (text.IndexOf("nectar") >= 0)
		{
			return "蜜";
		}
		if (text.IndexOf("wild") >= 0)
		{
			return "全";
		}
		return null;
	}

	private static string ParseFoodCost(List<string> texts)
	{
		foreach (string text3 in texts)
		{
			List<string> list = new List<string>();
			List<char> list2 = new List<char>();
			int num = -1;
			int startIndex = 0;
			while (true)
			{
				int num2 = text3.IndexOf("<sprite name=\"food_", startIndex, StringComparison.Ordinal);
				if (num2 < 0)
				{
					break;
				}
				int num3 = text3.IndexOf('"', num2 + 14);
				if (num3 < 0)
				{
					break;
				}
				string name = text3.Substring(num2 + 14, num3 - (num2 + 14));
				int num4 = text3.IndexOf('>', num3);
				if (num4 < 0)
				{
					break;
				}
				string text = FoodZhFromSprite(name);
				if (text != null)
				{
					if (num >= 0)
					{
						char item = '/';
						for (int i = num; i < num2; i++)
						{
							if (text3[i] == '+')
							{
								item = '+';
								break;
							}
							if (text3[i] == '/')
							{
								item = '/';
								break;
							}
						}
						list2.Add(item);
					}
					list.Add(text);
					num = num4 + 1;
				}
				startIndex = num4 + 1;
			}
			if (list.Count == 0)
			{
				continue;
			}
			List<string> list3 = new List<string>();
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			for (int j = 0; j < list.Count; j++)
			{
				string text2 = list[j];
				if (j > 0)
				{
					_ = list2[j - 1] == '+';
				}
				else
					_ = 0;
				if (dictionary.ContainsKey(text2))
				{
					dictionary[text2]++;
					continue;
				}
				list3.Add(text2);
				dictionary[text2] = 1;
			}
			List<string> list4 = new List<string>();
			foreach (string item2 in list3)
			{
				// 展开重复：果x2 -> 果+果
				for (int ri = 0; ri < dictionary[item2]; ri++) list4.Add(item2);
			}
			bool flag = list2.Contains('+');
			bool flag2 = list4.Count < list.Count;
			return string.Join((flag | flag2) ? "+" : "/", list4);
		}
		return null;
	}



	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindow(string cls, string title);

	[DllImport("user32.dll")]
	private static extern bool GetClientRect(nint h, out RECT r);

	[DllImport("user32.dll")]
	private static extern bool ClientToScreen(nint h, ref POINT p);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint h);



	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nuint extra);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint h);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint h, int cmd);

	[DllImport("user32.dll")]
	private static extern bool BringWindowToTop(nint h);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint h, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

	private static bool EnsureForeground()
	{
		if (GameWnd == IntPtr.Zero)
		{
			GameWnd = FindGameWindow();
		}
		if (GameWnd == IntPtr.Zero)
		{
			Log("fg: window not found");
			return false;
		}
		if (IsIconic(GameWnd))
		{
			ShowWindow(GameWnd, 9);
			Thread.Sleep(300);
		}
		for (int i = 0; i < 20; i++)
		{
			if (GetForegroundWindow() == GameWnd)
			{
				return true;
			}
			uint currentThreadId = GetCurrentThreadId();
			uint windowThreadProcessId = GetWindowThreadProcessId(GetForegroundWindow(), out var _);
			bool flag = false;
			try
			{
				flag = AttachThreadInput(currentThreadId, windowThreadProcessId, attach: true);
			}
			catch
			{
			}
			try
			{
				BringWindowToTop(GameWnd);
				SetWindowPos(GameWnd, -1, 0, 0, 0, 0, 67u);
				SetWindowPos(GameWnd, -2, 0, 0, 0, 0, 67u);
				SetForegroundWindow(GameWnd);
			}
			catch
			{
			}
			finally
			{
				if (flag)
				{
					try
					{
						AttachThreadInput(currentThreadId, windowThreadProcessId, attach: false);
					}
					catch
					{
					}
				}
			}
			Thread.Sleep(100);
			if (GetForegroundWindow() == GameWnd)
			{
				return true;
			}
		}
		Log("fg: failed to activate");
		return false;
	}

	private static nint FindGameWindow()
	{
		nint num = FindWindow(null, "Wingspan");
		if (num == IntPtr.Zero)
		{
			num = FindWindow(null, "Wingspan ");
		}
		return num;
	}

	// 【仅测试用途】坐标点击（会移动光标 + mouse_event），正式上线时注释掉
	private static bool ClickRelative(double rx, double ry)
	{
		// 急停开关：lionfish\noclick.on 存在时，一切合成点击都被拒绝（防失控连点）
		try { if (File.Exists(Path.Combine(OutDir, "noclick.on"))) { Log("click blocked: noclick.on"); return false; } } catch { }
		long nowMs = NowMs();
		if (nowMs - ClickWindowStart > 60000) { ClickWindowStart = nowMs; ClickBurst = 0; }
		ClickBurst++;
		if (ClickBurst > 20)
		{
			try { File.WriteAllText(Path.Combine(OutDir, "noclick.on"), "auto lock: >20 synthetic clicks/min"); } catch { }
			Log("click burst > 20/min -> noclick.on written, clicks disabled");
			return false;
		}
		if (nowMs - LastClickMs < 700) System.Threading.Thread.Sleep((int)(700 - (nowMs - LastClickMs)));
		LastClickMs = NowMs();
		if (GameWnd == IntPtr.Zero)
		{
			GameWnd = FindGameWindow();
		}
		if (GameWnd == IntPtr.Zero)
		{
			Log("click: window not found");
			return false;
		}
		if (!GetClientRect(GameWnd, out var r))
		{
			return false;
		}
		int num = r.Right - r.Left;
		int num2 = r.Bottom - r.Top;
		if (num <= 0 || num2 <= 0)
		{
			return false;
		}
		POINT p = new POINT
		{
			X = (int)((double)num * rx),
			Y = (int)((double)num2 * ry)
		};
		if (!ClientToScreen(GameWnd, ref p))
		{
			return false;
		}
		if (!EnsureForeground())
		{
			return false;
		}
		Thread.Sleep(150);
		SetCursorPos(p.X - 8, p.Y - 8);
		Thread.Sleep(120);
		SetCursorPos(p.X, p.Y);
		Thread.Sleep(220);
		if (GameWnd != IntPtr.Zero) SetForegroundWindow(GameWnd);   // 点击前确保游戏在前台
		System.Threading.Thread.Sleep(60);
		mouse_event(2u, 0u, 0u, 0u, UIntPtr.Zero);
		Thread.Sleep(90);
		mouse_event(4u, 0u, 0u, 0u, UIntPtr.Zero);
		Thread.Sleep(120);
		Log("click at " + p.X + "," + p.Y + " (client " + num + "x" + num2 + ")");
		return true;
	}


	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadProcessMemory(nint h, nint addr, byte[] buf, nint size, out nint read);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadProcessMemory(nint h, nint addr, nint buf, nint size, out nint read);

	[DllImport("kernel32.dll")]
	private static extern int VirtualQuery(nint addr, ref MBI info, int len);


	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualProtect(nint addr, nint size, uint prot, out uint old);






	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_string_new([MarshalAs(UnmanagedType.LPStr)] string s);
	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_domain_get();

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_domain_get_assemblies(nint domain, ref int count);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_assembly_get_image(nint asm);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_image_get_name(nint img);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern uint il2cpp_image_get_class_count(nint img);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_image_get_class(nint img, uint idx);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_from_name(nint img, string ns, string name);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_parent(nint k);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_interfaces(nint k, ref nint iter);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_name(nint k);


	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_type(nint k);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_type_get_object(nint t);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_type_get_name(nint t);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_fields(nint k, ref nint iter);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_field_get_name(nint f);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_field_get_type(nint f);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern int il2cpp_field_get_offset(nint f);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern int il2cpp_field_get_flags(nint f);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern void il2cpp_field_static_get_value(nint f, nint value);


	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_method_from_name(nint k, string name, int argc);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_get_methods(nint k, ref nint iter);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_method_get_name(nint m);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern int il2cpp_method_get_param_count(nint m);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_method_get_param(nint m, uint i);


	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_runtime_invoke(nint m, nint obj, nint[] args, out nint exc);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_object_new(nint k);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_class_from_type(nint type);

	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern int il2cpp_class_value_size(nint klass, out int align);


	[DllImport("GameAssembly.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint il2cpp_thread_attach(nint domain);

	private static bool Ok(nint p)
	{
		nint num = p;
		uint num2 = (uint)((IntPtr)num).ToInt32();
		if (num2 >= 65536 && num2 < 4293918720u)
		{
			return num2 % 4 == 0;
		}
		return false;
	}

	private static nint RP(nint addr)
	{
		byte[] array = new byte[4];
		if (!ReadProcessMemory(Self, addr, array, 4, out var _))
		{
			return IntPtr.Zero;
		}
		return BitConverter.ToInt32(array, 0);
	}

	private static nint P(nint obj, int off)
	{
		if (!Ok(obj))
		{
			return IntPtr.Zero;
		}
		nint num = obj;
		return RP(((IntPtr)num).ToInt32() + off);
	}

	private static int I(nint obj, int off)
	{
		if (!Ok(obj))
		{
			return 0;
		}
		byte[] array = new byte[4];
		nint self = Self;
		nint num = obj;
		if (!ReadProcessMemory(self, ((IntPtr)num).ToInt32() + off, array, 4, out var _))
		{
			return 0;
		}
		return BitConverter.ToInt32(array, 0);
	}

	private static float F(nint obj, int off)
	{
		if (!Ok(obj))
		{
			return 0f;
		}
		byte[] array = new byte[4];
		nint self = Self;
		nint num = obj;
		if (!ReadProcessMemory(self, ((IntPtr)num).ToInt32() + off, array, 4, out var _))
		{
			return 0f;
		}
		return BitConverter.ToSingle(array, 0);
	}

	private static string Str(nint s)
	{
		if (!Ok(s))
		{
			return null;
		}
		int num = I(s, 8);
		if (num <= 0 || num > 4000)
		{
			return null;
		}
		byte[] array = new byte[num * 2];
		nint self = Self;
		nint num2 = s;
		if (!ReadProcessMemory(self, ((IntPtr)num2).ToInt32() + 12, array, array.Length, out var read))
		{
			return null;
		}
		Encoding unicode = Encoding.Unicode;
		num2 = read;
		return unicode.GetString(array, 0, (int)((IntPtr)num2).ToInt64());
	}

	private static string S(nint obj, int off)
	{
		return Str(P(obj, off));
	}

	private static string CStr(nint p)
	{
		nint num = p;
		if (((IntPtr)num).ToInt64() < 65536)
		{
			return null;
		}
		byte[] array = new byte[256];
		if (!ReadProcessMemory(Self, p, array, array.Length, out var read))
		{
			return null;
		}
		num = read;
		int num2 = (int)((IntPtr)num).ToInt64();
		int i;
		for (i = 0; i < num2 && array[i] != 0; i++)
		{
		}
		if (i == 0)
		{
			return "";
		}
		return Encoding.UTF8.GetString(array, 0, i);
	}

	// 【野指针闸】ReadProcessMemory 对野指针只返回垃圾，不报错；
	// 但把垃圾当类指针传给 il2cpp_class_get_fields 就是 AV。
	// 这里同时校验对象地址和它读出的类指针：非空、4 字节对齐、落在用户态地址范围。
	private static bool PlausiblePtr(nint p)
	{
		long v = p.ToInt64();
		return v > 0x10000L && v < 0x7FFF0000L && (v & 3) == 0;
	}

	private static bool PlausibleObj(nint obj)
	{
		if (!PlausiblePtr(obj)) return false;
		nint k = RP(obj);
		return PlausiblePtr(k);
	}

	private static nint ObjClass(nint obj)
	{
		if (!Ok(obj))
		{
			return IntPtr.Zero;
		}
		return RP(obj);
	}

	private static bool FieldOff(nint k, string name, out int off)
	{
		off = -1;
		if (k == IntPtr.Zero)
		{
			return false;
		}
		nint num = k;
		string key = ((IntPtr)num).ToInt32() + ":" + name;
		if (FieldCache.TryGetValue(key, out off))
		{
			return off >= 0;
		}
		nint num2 = k;
		int num3 = 0;
		while (num2 != IntPtr.Zero && num3++ < 10)
		{
			nint iter = IntPtr.Zero;
			while (true)
			{
				nint num4 = il2cpp_class_get_fields(num2, ref iter);
				if (num4 == IntPtr.Zero)
				{
					break;
				}
				if (CStr(il2cpp_field_get_name(num4)) == name)
				{
					int num5 = il2cpp_field_get_offset(num4);
					FieldCache[key] = num5;
					off = num5;
					return true;
				}
			}
			num2 = il2cpp_class_get_parent(num2);
		}
		return false;
	}

	private static int FI(nint obj, string name, int def = -1)
	{
		nint num = ObjClass(obj);
		if (num == IntPtr.Zero || !FieldOff(num, name, out var off))
		{
			return def;
		}
		return I(obj, off);
	}

	private static nint FP(nint obj, string name)
	{
		nint num = ObjClass(obj);
		if (num == IntPtr.Zero || !FieldOff(num, name, out var off))
		{
			return IntPtr.Zero;
		}
		return P(obj, off);
	}

	private static string FS(nint obj, string name)
	{
		nint num = ObjClass(obj);
		if (num == IntPtr.Zero || !FieldOff(num, name, out var off))
		{
			return null;
		}
		return S(obj, off);
	}

	private static int Obsc(nint obj, int off)
	{
		int num = I(obj, off);
		return I(obj, off + 4) ^ num;
	}

	private static int ObscF(nint obj, string name)
	{
		nint num = ObjClass(obj);
		if (num == IntPtr.Zero || !FieldOff(num, name, out var off))
		{
			return 0;
		}
		return Obsc(obj, off);
	}

	private static (nint items, int count) ListParts(nint list)
	{
		if (!Ok(list))
		{
			return (items: IntPtr.Zero, count: 0);
		}
		nint num = P(list, 8);
		int num2 = I(list, 12);
		if (Ok(num) && num2 >= 0 && num2 <= 10000)
		{
			return (items: num, count: num2);
		}
		num = P(list, 4);
		num2 = I(list, 8);
		if (num2 < 0 || num2 > 10000)
		{
			num2 = 0;
		}
		return (items: num, count: num2);
	}

	private static int[] Ints(nint list)
	{
		var (num, num2) = ListParts(list);
		if (!Ok(num) || num2 == 0)
		{
			return new int[0];
		}
		int[] array = new int[num2];
		byte[] array2 = new byte[num2 * 4];
		nint self = Self;
		nint num3 = num;
		if (!ReadProcessMemory(self, ((IntPtr)num3).ToInt32() + 16, array2, array2.Length, out var _))
		{
			return new int[0];
		}
		for (int i = 0; i < num2; i++)
		{
			array[i] = BitConverter.ToInt32(array2, i * 4);
		}
		return array;
	}

	private static List<nint> Objs(nint list)
	{
		List<nint> list2 = new List<nint>();
		var (num, num2) = ListParts(list);
		if (!Ok(num) || num2 == 0)
		{
			return list2;
		}
		for (int i = 0; i < num2; i++)
		{
			nint num3 = num;
			nint item = RP(((IntPtr)num3).ToInt32() + 16 + i * 4);
			list2.Add(item);
		}
		return list2;
	}

	private static void EnsureImages()
	{
		if (Images.Count > 0)
		{
			return;
		}
		try
		{
			int count = 0;
			nint num = il2cpp_domain_get_assemblies(il2cpp_domain_get(), ref count);
			for (int i = 0; i < count; i++)
			{
				nint num2 = num;
				nint num3 = RP(((IntPtr)num2).ToInt32() + i * 4);
				if (Ok(num3))
				{
					nint num4 = il2cpp_assembly_get_image(num3);
					if (num4 != IntPtr.Zero)
					{
						Images.Add(num4);
					}
				}
			}
			Log("images=" + Images.Count);
		}
		catch (Exception ex)
		{
			Log("images fail " + ex.Message);
		}
	}

	private static nint ClassAny(string ns, string name)
	{
		string key = ns + "|" + name;
		if (ClassCache.TryGetValue(key, out var value))
		{
			return value;
		}
		EnsureImages();
		foreach (nint image in Images)
		{
			nint num = il2cpp_class_from_name(image, ns ?? "", name);
			if (num != IntPtr.Zero)
			{
				ClassCache[key] = num;
				return num;
			}
		}
		foreach (nint image2 in Images)
		{
			uint num2 = 0u;
			try
			{
				num2 = il2cpp_image_get_class_count(image2);
			}
			catch
			{
				continue;
			}
			for (uint num3 = 0u; num3 < num2; num3++)
			{
				nint num4 = il2cpp_image_get_class(image2, num3);
				if (num4 != IntPtr.Zero && SafeClassName(num4) == name)
				{
					ClassCache[key] = num4;
					Log("class by scan " + name + " in " + (CStr(il2cpp_image_get_name(image2)) ?? "?"));
					return num4;
				}
			}
		}
		return IntPtr.Zero;
	}

	private static string SafeClassName(nint k)
	{
		if (k == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			return CStr(il2cpp_class_get_name(k));
		}
		catch
		{
			return null;
		}
	}

	private static void Log(string s)
	{
		if (!LogOn) return;
		try
		{
			File.AppendAllText(Path.Combine(OutDir, "events.log"), "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + s + Environment.NewLine, Utf8);
		}
		catch
		{
		}
	}

	private static void Con(string s)
	{
		if (!LogOn) return;
		try
		{
			if (MdPath.Length > 0)
			{
				File.AppendAllText(MdPath, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + Environment.NewLine + Environment.NewLine, Utf8);
			}
		}
		catch
		{
		}
	}

	public static void Start()
	{
		try
		{
			Dir = AppDomain.CurrentDomain.BaseDirectory;
			OutDir = Path.Combine(Dir, "lionfish");
			// 目录必须存在：卡库、mcp.log 都在这里
			try { Directory.CreateDirectory(OutDir); } catch { }
			LogOn = File.Exists(Path.Combine(OutDir, "debug.on"));
			// MCP 服务：插件主入口 127.0.0.1:18081
			try { McpHost.Start(18081); } catch (Exception mcpEx) { Log("mcp start: " + mcpEx.Message); }
			Self = Process.GetCurrentProcess().Id;
			Self = GetCurrentProcessHandle();
			Log("=== start myColor=" + MyColor + " ===");
			try
			{
				string text = "D:\\Document\\DPH Workspace\\Skills安装\\展翅测试日志.md";
				string path = Path.Combine(OutDir, "mdpath.txt");
				if (File.Exists(path))
				{
					string text2 = File.ReadAllText(path).Trim();
					if (text2.Length > 0)
					{
						text = text2;
					}
				}
				int id = Process.GetCurrentProcess().Id;
				MdPath = LogOn ? text.Replace(".md", "-" + id + ".md") : "";   // 仅调试模式写 md
			}
			catch
			{
			}
			LoadZh();
			LoadEnum("TurnType", TurnType);
			LoadEnum("GoalTileName", GoalEn);
			Thread thread = new Thread(Run);
			thread.IsBackground = true;
			thread.Name = "lionfish-main";
			thread.Start();
		}
		catch (Exception ex)
		{
			try
			{
				File.AppendAllText(Path.Combine(Dir, "startup-error.log"), ex.ToString());
			}
			catch
			{
			}
		}
	}

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	private static nint GetCurrentProcessHandle()
	{
		return GetCurrentProcess();
	}

	private static void Run()
	{
		// 后台线程只负责安装主线程钩子，装好后立即结束（不再有任何轮询）
		try
		{
			EnsureImages();
		}
		catch
		{
		}
		for (int i = 0; i < 30 && !MainHookInstalled; i++)
		{
			try
			{
				InstallMainThreadHook();
			}
			catch
			{
			}
			if (MainHookInstalled) break;
			Thread.Sleep(500);
		}
		Log("bg thread exit hook=" + MainHookInstalled);
	}

	private static nint DriverState()
	{
		if (C_Driver == IntPtr.Zero) { try { C_Driver = ClassAny("", "GameStateDriver"); } catch { } }
		if (C_GameState == IntPtr.Zero) { try { C_GameState = ClassAny("", "GameState"); } catch { } }
		if (C_Driver == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint result;
		try
		{
			nint iter = IntPtr.Zero;
			nint num = Marshal.AllocHGlobal(8);
			try
			{
				while (true)
				{
					nint num2 = il2cpp_class_get_fields(C_Driver, ref iter);
					if (num2 != IntPtr.Zero)
					{
						if ((il2cpp_field_get_flags(num2) & 0x10) == 0 || (CStr(il2cpp_field_get_name(num2)) ?? "") != "lastGameState")
						{
							continue;
						}
						il2cpp_field_static_get_value(num2, num);
						nint num3 = Marshal.ReadInt32(num);
						if (!Ok(num3) || (RP(num3) != C_GameState && !((SafeClassName(RP(num3)) ?? "") == "GameState")))
						{
							continue;
						}
						if (!loggedStatic)
						{
							loggedStatic = true;
							result = num3;
							Log("gs via static lastGameState=" + ((IntPtr)result).ToString("X"));
						}
						DriverInst = IntPtr.Zero;
						result = num3;
						goto IL_0724;
					}
					break;
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch
		{
		}
		if (!FieldOff(C_Driver, "_gameState", out var off))
		{
			if (!loggedOffFail)
			{
				loggedOffFail = true;
				Log("no _gameState field on driver");
			}
			return IntPtr.Zero;
		}
		if (!loggedOff)
		{
			loggedOff = true;
			Log("_gameState off=" + off);
		}
		bool flag = DateTime.UtcNow >= NextRescan;
		if (!flag && Ok(DriverInst) && RP(DriverInst) == C_Driver)
		{
			nint num4 = P(DriverInst, off);
			if (Ok(num4) && RP(num4) == C_GameState)
			{
				return num4;
			}
		}
		if (!flag)
		{
			return IntPtr.Zero;
		}
		// 内存扫描已整体禁用（周期性全内存扫描会造成卡顿）
		return IntPtr.Zero;
		IL_0724:
		return result;
	}

	private static void Action(string s)
	{
		try
		{
			File.AppendAllText(Path.Combine(OutDir, "actions.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + Environment.NewLine, Utf8);
		}
		catch
		{
		}
		Con(s);
	}

	private static void LoadEnum(string clsName, Dictionary<int, string> into)
	{
		try
		{
			nint num = ClassAny("", clsName);
			if (num == IntPtr.Zero)
			{
				Log("enum missing " + clsName);
				return;
			}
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
					if ((il2cpp_field_get_flags(num3) & 0x10) == 0)
					{
						continue;
					}
					string text = CStr(il2cpp_field_get_name(num3)) ?? "";
					if (text.Length != 0 && !(text == "value__"))
					{
						il2cpp_field_static_get_value(num3, num2);
						int key = Marshal.ReadInt32(num2);
						if (!into.ContainsKey(key))
						{
							into[key] = text;
						}
					}
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num2);
			}
			Log("enum " + clsName + " n=" + into.Count);
		}
		catch (Exception ex)
		{
			Log("enum fail " + clsName + " " + ex.Message);
		}
	}

	private static int LooseInt(JsonElement e)
	{
		try
		{
			if (e.ValueKind == JsonValueKind.Number) return e.GetInt32();
			if (e.ValueKind == JsonValueKind.String) { int v; return int.TryParse(e.GetString(), out v) ? v : 0; }
		}
		catch { }
		return 0;
	}

	private static void LoadExtras()
	{
		try
		{
			string p1 = Path.Combine(OutDir, "abilities.json");
			if (File.Exists(p1))
			{
				using (var doc = JsonDocument.Parse(File.ReadAllText(p1)))
					foreach (var kv in doc.RootElement.EnumerateObject())
					{
						int bid;
						if (!int.TryParse(kv.Name, out bid)) continue;
						if (kv.Value.ValueKind != JsonValueKind.String) continue;
						BirdPower[bid] = kv.Value.GetString() ?? "";
					}
			}
			string p2 = Path.Combine(OutDir, "wingspan_bonus.json");
			if (File.Exists(p2))
			{
				using (var doc = JsonDocument.Parse(File.ReadAllText(p2)))
				{
					JsonElement cards2;
					if (doc.RootElement.TryGetProperty("cards", out cards2) && cards2.ValueKind == JsonValueKind.Array)
					{
						foreach (var c in cards2.EnumerateArray())
						{
							JsonElement idEl;
							if (!c.TryGetProperty("id", out idEl)) continue;
							int jid = LooseInt(idEl);
							if (jid <= 0) continue;
							var pts = new List<int>();
							var cnt = new List<int>();
							JsonElement pe;
							if (c.TryGetProperty("points", out pe) && pe.ValueKind == JsonValueKind.Array)
								foreach (var x in pe.EnumerateArray()) pts.Add(LooseInt(x));
							JsonElement ce;
							if (c.TryGetProperty("bird_counts", out ce) && ce.ValueKind == JsonValueKind.Array)
								foreach (var x in ce.EnumerateArray()) cnt.Add(LooseInt(x));
							string tier = "";
							if (pts.Count >= 2 && cnt.Count >= 3)
							{
								bool allZero = cnt[0] == 0 && cnt[1] == 0 && cnt[2] == 0;
								if (allZero) tier = "每张" + pts[0] + "分";
								else if (pts[1] == 0) tier = cnt[0] + "张+:" + pts[0] + "分";
								else tier = cnt[0] + "到" + cnt[1] + "张:" + pts[0] + "分 / " + cnt[2] + "张+:" + pts[1] + "分";
							}
							BonusTier[jid - 1] = tier;
							JsonElement pctEl;
							if (c.TryGetProperty("design_pct", out pctEl))
							{
								double dp;
								if (double.TryParse(pctEl.ValueKind == JsonValueKind.String ? pctEl.GetString() : pctEl.GetRawText(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dp))
									BonusPct[jid - 1] = (int)Math.Round(dp * 100);
							}   // 游戏内奖励卡 id = JSON id - 1（已实测对齐）
						}
					}
				}
			}
			Log("extras loaded power=" + BirdPower.Count + " bonusTier=" + BonusTier.Count);
		}
		catch (Exception ex) { Log("extras fail " + ex.Message); }
	}

	private static void LoadZh()
	{
		try
		{
			string path = Path.Combine(OutDir, "zh.json");
			if (!File.Exists(path))
			{
				return;
			}
			JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
			try
			{
				Fill("birds", ZhBirds);
				Fill("bonuses", ZhBonuses);
				Fill("goals", GoalZhMap);
				Fill("bonusDesc", ZhBonusDesc);
				Log("zh loaded birds=" + ZhBirds.Count + " bonus=" + ZhBonuses.Count + " goals=" + GoalZhMap.Count);
			}
			finally
			{
				if (doc != null)
				{
					((IDisposable)doc).Dispose();
				}
			}
			void Fill(string sect, Dictionary<string, string> into)
			{
				if (!doc.RootElement.TryGetProperty(sect, out var value))
				{
					return;
				}
				foreach (JsonProperty item in value.EnumerateObject())
				{
					into[item.Name] = item.Value.GetString() ?? "";
				}
			}
		}
		catch (Exception ex)
		{
			Log("zh fail " + ex.Message);
		}
	}

	private static string Suffix(string en)
	{
		if (string.IsNullOrEmpty(en))
		{
			return null;
		}
		int num = en.LastIndexOf('_');
		if (num < 0 || num + 1 >= en.Length)
		{
			return null;
		}
		return en.Substring(num + 1);
	}

	private static string BirdZh(int id)
	{
		if (BirdEn.Count == 0)
		{
			LoadEnum("BirdName", BirdEn);
		}
		if (BirdEn.TryGetValue(id, out var value))
		{
			string text = Suffix(value);
			if (text != null && ZhBirds.TryGetValue(text, out var value2))
			{
				return value2;
			}
			return value;
		}
		return "#" + id;
	}

	private static string BonusZh(int id)
	{
		if (ZhBonuses.Count == 0)
		{
			LoadZh();
		}
		if (ZhBonuses.TryGetValue(id.ToString(), out var value))
		{
			return value;
		}
		return "#" + id;
	}



	private static void CheckGameEnd(nint gs, List<nint> plist)
	{
		List<nint> list = Objs(FP(gs, "Scores"));
		bool flag = plist.Count > 0;
		foreach (nint item in plist)
		{
			if (FI(item, "TokensLeft") > 0)
			{
				flag = false;
				break;
			}
		}
		int num = FI(gs, "RoundsCounter") + 1;
		if (FI(gs, "IsFinished") != 1 && (!flag || num < 4))
		{
			return;
		}
		int num2 = Hash(gs);
		if (num2 == LastEndHash)
		{
			return;
		}
		LastEndHash = num2;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("════════ 对局结束 ════════");
		for (int i = 0; i < plist.Count; i++)
		{
			int num3 = FI(plist[i], "Color");
			int num4 = FI(plist[i], "_ms");
			if (i < list.Count)
			{
				int num5 = FI(list[i], "_ts");
				if (num5 >= 0)
				{
					num4 = num5;
				}
			}
			int num6 = 0;
			int num7 = 0;
			string[] array = new string[3] { "_hf", "_hg", "_hw" };
			foreach (string name in array)
			{
				nint num8 = FP(plist[i], name);
				if (num8 == IntPtr.Zero)
				{
					continue;
				}
				foreach (nint item2 in Objs(FP(num8, "Birds")))
				{
					num6++;
					num7 += ObscF(item2, "eggs");
				}
			}
			stringBuilder.AppendLine("玩家" + (num3 + 1) + " 总分" + num4 + " | 鸟卡" + num6 + "只 蛋" + num7 + "个");
		}
		Con(stringBuilder.ToString());
	}

	private static int Hash(nint gs)
	{
		return FI(gs, "MovesCounter") * 31 + FI(gs, "RoundsCounter") * 7 + FI(gs, "TurnType");
	}

	private static int OnBoard(nint pl)
	{
		int num = 0;
		string[] array = new string[3] { "_hf", "_hg", "_hw" };
		foreach (string name in array)
		{
			nint num2 = FP(pl, name);
			if (num2 != IntPtr.Zero)
			{
				num += Objs(FP(num2, "Birds")).Count;
			}
		}
		return num;
	}

	private static void Tick(nint gs)
	{
		List<nint> list = Objs(FP(gs, "Players"));
		if (list.Count == 0)
		{
			return;
		}
		bool flag = false;
		foreach (nint item in list)
		{
			if (FI(item, "Color") == MyColor)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			int num = FI(list[0], "Color");
			if (num >= 0 && num != MyColor)
			{
				Log("myColor fallback " + MyColor + " -> " + num);
				MyColor = num;
			}
		}
		nint num2 = list[0];
		foreach (nint item2 in list)
		{
			if (FI(item2, "Color") == MyColor)
			{
				num2 = item2;
				break;
			}
		}
		int num3 = FI(num2, "Color");
		nint num4 = (Ok(DriverInst) ? FP(DriverInst, "_currentPlayer") : IntPtr.Zero);
		int num5 = (Ok(num4) ? FI(num4, "Color") : (-1));
		bool flag2 = num5 == MyColor;
		int num6 = Hash(gs);
		if (DateTime.UtcNow > NextBeat)
		{
			NextBeat = DateTime.UtcNow.AddSeconds(10.0);
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("[观察] R" + (FI(gs, "RoundsCounter") + 1) + " 动作" + FI(gs, "MovesCounter"));
			stringBuilder.Append(" 当前颜色=" + num5 + " 我的颜色=" + num3 + " 轮到我=" + flag2);
			stringBuilder.Append(" [");
			foreach (nint item3 in list)
			{
				stringBuilder.Append("c" + FI(item3, "Color") + "分" + FI(item3, "_ms") + "鸟" + OnBoard(item3) + "手" + Ints(FP(item3, "BirdCards")).Length + " | ");
			}
			stringBuilder.Append("]");
			Con(stringBuilder.ToString());
			LastHash = num6;
		}
		int num7 = FI(gs, "TurnType");
		if (flag2 && num7 != 0 && num7 != 1)
		{
			string text = RenderInterjection(gs, num2, num7);
			if (text != LastWinText)
			{
				LastWinText = text;
				Con(text);
				Action("能力窗口 " + num7);
			}
		}
		else if (flag2 && num6 != LastPrintedHash)
		{
			LastPrintedHash = num6;
			string text2 = RenderMine(gs, num2, list);
			Con("");
			Con("════════ 第 " + (FI(gs, "RoundsCounter") + 1) + " 轮 · 我的状态 ════════");
			Con(text2.TrimEnd());
			Action("回合信息");
		}
		if (File.Exists(Path.Combine(OutDir, "info.txt")))
		{
			try
			{
				File.Delete(Path.Combine(OutDir, "info.txt"));
			}
			catch
			{
			}
			InfoDump(gs, list);
		}
		CheckGameEnd(gs, list);
	}

	private static long NowMs()
	{
		return Environment.TickCount;
	}

	private static void FlowLog(string s)
	{
		try
		{
			Log("flow> " + s);
		}
		catch
		{
		}
	}

	private static string EnsureClean()
	{
		try
		{
			string text = UiTap();
			if (text != null && text.IndexOf("已关闭", StringComparison.Ordinal) >= 0)
			{
				return text;
			}
		}
		catch
		{
		}
		return "clean";
	}


	private static string ClickBonusById(string idStr)
	{
		if (!int.TryParse(idStr, out var result))
		{
			return "bonus: 需要 ID";
		}
		nint num = ClassAny("", "BonusCardView");
		if (num == 0)
		{
			return "bonus: 没有 BonusCardView 类";
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint[] array = FindAllOf(num);
		foreach (nint num2 in array)
		{
			if (!InHier(num2))
			{
				continue;
			}
			string text = SafeName(getName, getGoOf(num2)) ?? "";
			int num3 = text.LastIndexOf('_');
			if (num3 > 0 && int.TryParse(text.Substring(num3 + 1).Replace("(Clone)", "").Trim(), out var result2) && result2 == result)
			{
				nint dec = GetDecision();
				nint sel = Ok(dec) ? il2cpp_class_get_method_from_name(RP(dec), "OnBonusCardSelected", 1) : 0;
				if (sel != 0)
				{
					il2cpp_runtime_invoke(sel, dec, new nint[1] { num2 }, out var e1);
					return "bonus select " + text + " exc=" + ((IntPtr)e1).ToString("X");
				}
				nint num4 = il2cpp_class_get_method_from_name(RP(num2), "OnPointerClick", 1);
				if (num4 == 0)
				{
					return "bonus: " + text + " 无 OnPointerClick";
				}
				il2cpp_runtime_invoke(num4, num2, new nint[1] { MakePointerEventData() }, out var exc);
				return "bonus click " + text + " exc=" + ((IntPtr)exc).ToString("X");
			}
		}
		return "bonus: 没找到 id=" + result;
	}

	// Unity 原生对象是否还活着（m_CachedPtr != 0）。AV 不能靠 try/catch 接，必须先挡。
	// m_CachedPtr 偏移按类缓存（FieldOffDeep 每次遍历类字段，太贵，不能进每帧热路径）
	private static readonly Dictionary<nint, int> CachedPtrOff = new Dictionary<nint, int>();

	private static bool NativeAlive(nint obj)
	{
		if (!Ok(obj)) return false;
		nint k = RP(obj);
		if (!Ok(k)) return false;
		int off;
		if (!CachedPtrOff.TryGetValue(k, out off))
		{
			off = -1;
			try { if (FieldOffDeep(obj, "m_CachedPtr", out int o)) off = o; } catch { off = -1; }
			CachedPtrOff[k] = off;
		}
		if (off >= 0)
		{
			nint native = P(obj, off);
			if (!Ok(native)) return false;
		}
		return true;
	}

	private static bool InHier(nint comp)
	{
		try
		{
			if (!NativeAlive(comp)) return false;
			nint num = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0), comp);
			if (!Ok(num))
			{
				return false;
			}
			nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_activeInHierarchy", 0);
			if (num2 == IntPtr.Zero)
			{
				return false;
			}
			return InvokeBool(num2, num);
		}
		catch
		{
			return false;
		}
	}

	private static bool ActiveComp(string clsName)
	{
		nint num = ClassAny("", clsName);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		nint[] array = FindAllOf(num);
		for (int i = 0; i < array.Length; i++)
		{
			if (!InHier(array[i])) continue;
			// 只存在于层级里不算“在用”：被 alpha/enabled 挡住的（预制体/隐藏面板）要排除，
			// 否则主菜单也会被判成 cards/选牌，所有门禁全部误判。
			return true;   // 回退：BlockedByAncestor 在转场/已销毁对象上会 AV 崩溃
		}
		return false;
	}

	private static string SceneNow()
	{
		if (ActiveComp("CardChoiceWithDeck"))
		{
			return "cards";
		}
		if (ActiveComp("PlayerResourcesSetup_Decision"))
		{
			return "cards";
		}
		if (ActiveComp("PlayerSetupAnnouncement_Popup"))
		{
			return "announce";
		}
		if (ActiveComp("LocalGameStateView"))
		{
			return "game";
		}
		if (ActiveComp("LocalMenu_Screen"))
		{
			return "menu";
		}
		return "unknown";
	}

	private static string SceneZh(string s)
	{
		return s switch
		{
			"cards" => "选牌界面", 
			"announce" => "开局公告", 
			"game" => "对局中", 
			"menu" => "主菜单", 
			_ => "未知", 
		};
	}



	private static string UiButtonsZh()
	{
		StringBuilder stringBuilder = new StringBuilder("[可点]");
		HashSet<string> hashSet = new HashSet<string>();
		string[] array = new string[3] { "MCButton", "Button", "MeshButton" };
		foreach (string text in array)
		{
			nint num = ClassAny("", text);
			if (num == IntPtr.Zero)
			{
				continue;
			}
			nint[] array2 = FindAllOf(num);
			foreach (nint comp in array2)
			{
				if (!InHier(comp))
				{
					continue;
				}
				string text2 = ShortTextOf(getGoOf(comp));
				if (text2.Length == 0 || text2.Length > 10 || !HasCjk(text2) || text2.IndexOf("/", StringComparison.Ordinal) >= 0)
				{
					continue;
				}
				string item = text + ":" + text2;
				if (hashSet.Add(item))
				{
					stringBuilder.Append(" " + text2 + "|" + text);
					if (hashSet.Count >= 12)
					{
						break;
					}
				}
			}
			if (hashSet.Count >= 12)
			{
				break;
			}
		}
		if (hashSet.Count == 0)
		{
			stringBuilder.Append(" 无");
		}
		return stringBuilder.ToString();
	}

	private static string ShortTextOf(nint go)
	{
		if (!Ok(go))
		{
			return "";
		}
		string text = TextsOfGo(go);
		if (text.Length > 24)
		{
			text = text.Substring(0, 24);
		}
		return text;
	}

	private static nint FindPanel(int idx)
	{
		return FindGoByName("CustomGamePlayer_Panel (" + idx + ")");
	}

	private static string ClickGoInPanel(int idx, string goName)
	{
		nint num = ClassAny("", "MCButton");
		if (num == IntPtr.Zero)
		{
			return "seat: 没有 MCButton 类";
		}
		string text = "CustomGamePlayer_Panel (" + idx + ")";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint[] array = FindAllOf(num);
		foreach (nint num2 in array)
		{
			if (!InHier(num2))
			{
				continue;
			}
			nint goOf = getGoOf(num2);
			if ((SafeName(getName, goOf) ?? "") != goName)
			{
				continue;
			}
			nint num3 = InvokeInstance0(method2, num2);
			bool flag = false;
			for (int j = 0; j < 6; j++)
			{
				if (!Ok(num3))
				{
					break;
				}
				num3 = InvokeInstance0(method, num3);
				if (!Ok(num3))
				{
					break;
				}
				if ((SafeName(getName, getGoOf2(num3)) ?? "") == text)
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				nint num4 = il2cpp_class_get_method_from_name(RP(num2), "OnPointerClick", 1);
				if (num4 != IntPtr.Zero)
				{
					il2cpp_runtime_invoke(num4, num2, new nint[1] { MakePointerEventData() }, out var exc);
					string[] array2 = new string[6]
					{
						"座位",
						idx.ToString(),
						" 点 ",
						goName,
						" exc=",
						null
					};
					nint num5 = exc;
					array2[5] = ((IntPtr)num5).ToString("X");
					return string.Concat(array2);
				}
			}
		}
		return "座位" + idx + " 没有可点的 " + goName;
	}






	private static string TextsOfGo(nint go)
	{
		if (!Ok(go))
		{
			return "";
		}
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return "";
		}
		List<string> list = new List<string>();
		try
		{
			nint num = il2cpp_type_get_object(il2cpp_class_get_type(C_TmpUI));
			nint num2 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), go, new nint[2]
			{
				num,
				BoxInt(1)
			}, out var exc);
			int num3 = (Ok(num2) ? I(num2, 12) : 0);
			for (int i = 0; i < num3; i++)
			{
				exc = num2;
				nint num4 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
				string text = (Ok(num4) ? Str(P(num4, off)) : null);
				if (!string.IsNullOrEmpty(text))
				{
					text = text.Replace("\n", " ").Trim();
					if (text.Length != 0 && !list.Contains(text))
					{
						list.Add(text);
					}
				}
			}
		}
		catch
		{
		}
		return string.Join(" / ", list);
	}

	private static string UiChoices()
	{
		StringBuilder stringBuilder = new StringBuilder("choices");
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return stringBuilder.Append(" 没有 BirdCardView").ToString();
		}
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int num2 = 0;
		nint[] array = FindAllOf(num);
		foreach (nint num3 in array)
		{
			if (AncestorNameContains(InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), num3), "StartingBirdCardsChoice", 6))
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
				stringBuilder.Append(Environment.NewLine + "[" + num2 + "] id=" + result + " " + ((result >= 0) ? BirdZh(result) : "?"));
				string text2 = TextsOfGo(getGoOf(num3));
				if (text2.Length > 0)
				{
					stringBuilder.Append(Environment.NewLine + "     " + text2);
				}
			}
		}
		if (num2 == 0)
		{
			stringBuilder.Append(" 不在选牌界面");
		}
		return stringBuilder.ToString();
	}

	private static string RunFlowStep(string step)
	{
		try
		{
			switch (step)
			{
			case "tap":
			case "clean":
				return EnsureClean();
			case "gs":
				return UiGs();
			case "hand":
				return UiHand();
			case "choices":
				return UiChoices();
			case "scene":
				return UiScene();
			case "seats":
				return UiSeats();
			case "page":
				return UiPage();
			case "dlc":
				return UiDlcInfo();
			case "seatread":
				return UiSeatRead();
			case "next":
				return UiClickNext();
			default:
				if (step.StartsWith("handcard:"))
				{
					int hid = 0;
					if (!int.TryParse(step.Substring(9), out hid)) return "handcard 参数错误";
					// 优先点「手牌区里的那个对象」（精确）；找不到再退回按名字 UI 点击。
					// 按名字点击会命中同名影子卡（托盘/预览），点上去毫无反应——本次 541 就是这样。
					string r1 = Play.ClickHandCardById(hid);
					if (r1 != null && r1.IndexOf("手牌里没有", StringComparison.Ordinal) < 0) return "hand " + r1;
					return Play.ClickBirdCardUi(hid);
				}
				if (step.StartsWith("go:"))
				{
					return UiClickGo(step.Substring(3));
				}
				if (step.StartsWith("cx:"))
				{
					return UiClickEx(step.Substring(3));
				}
				if (step.StartsWith("btnclick:"))
				{
					return UiBtnClick(step.Substring(9));
				}
				if (step.StartsWith("view:"))
				{
					return UiClickViewDeep(step.Substring(5));
				}
				if (step.StartsWith("draftcard:"))
				{
					return UiDraftCard(step.Substring(10));
				}
				if (step.StartsWith("card:"))
				{
					return UiSelCard(step.Substring(5));
				}
				if (step.StartsWith("food:"))
				{
					return UiFoodClick(step.Substring(5));
				}
				if (step.StartsWith("bonus:"))
				{
					return ClickBonusById(step.Substring(6));
				}
				if (step.StartsWith("waitfor:"))
				{
					var segs2 = step.Split(':');
					string cond = segs2.Length >= 2 ? segs2[1] : "";
					int ms2 = 8000;
					if (segs2.Length >= 3) int.TryParse(segs2[2], out ms2);
					if (CondMet(cond)) return "waitfor " + cond + " 已满足";
					FlowHold = cond;
					FlowHoldDeadlineMs = NowMs() + ms2;
					FlowHoldAutoClick = false;
					FlowHoldNextClickMs = NowMs() + 1200;
					return "waitfor " + cond + " 等待中" + (FlowHoldAutoClick ? "（自适应点击）" : "");
				}
				if (step.StartsWith("shot:"))
				{
					return UiShot(step.Substring(5));
				}
				if (step == "foodcount")
				{
					return UiFoodCount();
				}
				if (step == "state")
				{
					return UiState();
				}
				if (step.StartsWith("hclick:"))
				{
					return UiClickHabitSlot(step.Substring(7));
				}
				if (step == "hslots")
				{
					return UiHabitSlots();
				}
				if (step == "fixswift")
				{
					return ForceSwiftStartOff();
				}
				if (step == "clickhere")
				{
					return UiClickHere();
				}
				if (step == "popupclose")
				{
					return UiPopupClose();
				}
				if (step == "turnstart")
				{
					return UiTurnStart();
				}
				if (step.StartsWith("selectcard:"))
				{
					return UiSelectCard(step.Substring(11));
				}
				if (step.StartsWith("playcard:"))
				{
					return UiPlayCard(step.Substring(9));
				}
				if (step.StartsWith("scrollall:"))
				{
					return UiScrollAll(step.Substring(10));
				}
				if (step == "dictcnt")
				{
					return UiDictCount();
				}
				if (step.StartsWith("cgstep:"))
				{
					return UiCgStep(step.Substring(7));
				}
				if (step == "cgscan")
				{
					return UiCgScan();
				}
				if (step.StartsWith("screencall:"))
				{
					return UiScreenCall(step.Substring(11));
				}
				if (step.StartsWith("wait:"))
				{
					int num = int.Parse(step.Substring(5));
					FlowWaitUntilMs = NowMs() + num;
					return "wait " + num + "ms";
				}
				switch (step)
				{
				case "draft_info":
					return UiDraftInfo();
				case "pickcheck":
					return UiPickCheck();
				case "gscheck":
					return UiGsCheck();
				default:
					if (step.StartsWith("seatpanel:"))
					{
						UiAppend(ClickSeatPanel(step.Substring(10)));
						return "seatpanel ok";
					}
					if (step.StartsWith("seattype:"))
					{
						int idx = int.Parse(step.Substring(9));
						if (PopupOpen(idx))
						{
							return "座位" + idx + " 弹窗已开,跳过 PlayerTypeButton";
						}
						return ClickGoInPanel(idx, "PlayerTypeButton");
					}
					if (step.StartsWith("seatpick:"))
					{
						string[] array = step.Substring(9).Split(':');
						return ClickGoInPanel(int.Parse(array[0]), array[1]);
					}
					return "未知步骤 " + step;
				}
			}
		}
		catch (Exception ex)
		{
			return "步骤异常 " + ex.GetType().Name;
		}
	}

	private static void PumpFlow()
	{
		if (FlowQueue.Count == 0)
		{
			return;
		}
		long num = NowMs();
		// 条件等待中：每 300ms 复查
		if (FlowHold != null)
		{
			if (num < FlowNextAtMs) return;
			// 自适应：条件未满足且到了点击时刻 → 点一下（可能是遮罩/继续）
			if (FlowHoldAutoClick && num >= FlowHoldNextClickMs && !CondMet(FlowHold))
			{
				ClickRelative(0.12, 0.5);   // 左边缘空白：可关全屏遮罩，不会误按「继续」
				FlowHoldNextClickMs = num + 1500;
				FlowLog(FlowHold + " -> 自动点击一次");
			}
			if (CondMet(FlowHold))
			{
				FlowLog(FlowHold + " -> 条件满足");
				FlowHold = null;
				FlowNextAtMs = num + 300;
				return;
			}
			if (num >= FlowHoldDeadlineMs)
			{
				FlowLog(FlowHold + " -> 超时");
				FlowHold = null;
				FlowNextAtMs = num + 300;
				return;
			}
			FlowNextAtMs = num + 300;
			return;
		}
		if (num >= FlowNextAtMs)
		{
			string text = FlowQueue.Dequeue();
			string text2 = RunFlowStep(text);
			FlowLog(text + " -> " + text2);
			FlowLastStep = text;
			FlowLastResult = text2 ?? "";
			if (IsFlowFailure(text2))
			{
				FlowLog("流程中止: " + text + " 失败,丢弃剩余 " + FlowQueue.Count + " 步");
				FlowAbortMsg = text + " → " + text2;
				FlowQueue.Clear();
				FlowHold = null;
				return;
			}
			long flowWaitUntilMs = FlowWaitUntilMs;
			FlowNextAtMs = num + 1000;               // 步进 1s
			if (flowWaitUntilMs > FlowNextAtMs)       // wait:N 真的生效
			{
				FlowNextAtMs = flowWaitUntilMs;
			}
			FlowWaitUntilMs = 0L;
		}
	}

	// 步骤失败就整条流程中止：绝不带着未完成的选牌去按 NEXT（会点坏界面）
	private static bool IsFlowFailure(string r)
	{
		if (string.IsNullOrEmpty(r)) return false;
		return r.Contains("未知步骤") || r.Contains("没有决策实例") || r.Contains("没找到 GameObject")
			|| r.Contains("E26") || r.Contains("E27") || r.Contains("FAIL 选牌校验")
			|| r.Contains("步骤异常") || r.Contains("找不到卡") || r.Contains("找不到 GO")
			|| r.Contains("没找到 id=") || r.Contains("没找到 GO");   // 奖励卡/候选卡没点到 → 立刻停,别继续按 NEXT
	}

	private static void EnqueueFlow(IEnumerable<string> steps)
	{
		FlowAbortMsg = "";
		foreach (string step in steps)
		{
			if (!string.IsNullOrEmpty(step))
			{
				FlowQueue.Enqueue(step);
			}
		}
		FlowNextAtMs = NowMs();
	}

	private static int SeatTypeRaw(int idx)
	{
		nint num = FindPanel(idx);
		if (!Ok(num))
		{
			return -999;
		}
		nint num2 = ClassAny("", "CustomGamePlayer_Panel");
		if (num2 == IntPtr.Zero)
		{
			return -999;
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint num4 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out var exc);
		int num5 = (Ok(num4) ? I(num4, 12) : 0);
		for (int i = 0; i < num5; i++)
		{
			exc = num4;
			nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
			if (!Ok(num6))
			{
				continue;
			}
			nint num7 = RP(num6);
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num7))
				{
					break;
				}
				nint iter = IntPtr.Zero;
				while (true)
				{
					nint num8 = il2cpp_class_get_fields(num7, ref iter);
					if (num8 == IntPtr.Zero)
					{
						break;
					}
					if ((il2cpp_field_get_flags(num8) & 0x10) == 0 && (CStr(il2cpp_field_get_name(num8)) ?? "").IndexOf("CustomGamePlayerType", StringComparison.Ordinal) >= 0)
					{
						return I(num6, il2cpp_field_get_offset(num8));
					}
				}
				num7 = il2cpp_class_get_parent(num7);
			}
		}
		return -999;
	}

	private static string TypeName(int t)
	{
		return t switch
		{
			0 => "空", 
			1 => "真人", 
			3 => "简单AI", 
			4 => "普通AI", 
			5 => "困难AI", 
			6 => "AI", 
			7 => "自动鸟", 
			10 => "联机真人", 
			11 => "联机真人", 
			12 => "联机真人", 
			-999 => "未读到", 
			_ => "类型" + t, 
		};
	}

	private static string SeatTypeOf(int idx)
	{
		return TypeName(SeatTypeRaw(idx));
	}









	// 真·座位设置页判定：面板在 + LoadSetting 不抛异常
	private static bool SeatPageReady()
	{
		nint scr = FindRealScreen();
		if (!Ok(scr) || !InHier(scr)) return false;
		int vis = 0;
		for (int i = 1; i <= 5; i++) if (Ok(PanelComp(i))) vis++;
		if (vis < 2) return false;
		return UiScreenCall("LoadSetting").IndexOf("exc=0", StringComparison.Ordinal) >= 0;
	}


















	private static bool InstallMainThreadHook()
	{
		try
		{
			nint num = ClassAny("UnityEngine", "Canvas");
			if (num == IntPtr.Zero)
			{
				Log("mt: Canvas class not found");
				return false;
			}
			nint num2 = il2cpp_class_get_method_from_name(num, "SendWillRenderCanvases", 0);
			if (num2 == IntPtr.Zero)
			{
				Log("mt: method not found");
				return false;
			}
			int num3 = I(num2, 0);
			if (num3 == 0)
			{
				Log("mt: null methodPointer");
				return false;
			}
			OrigSendWillRenderPtr = num3;
			OriginalSendWillRender = Marshal.GetDelegateForFunctionPointer<Action>(OrigSendWillRenderPtr);
			MainTickDelegate = MainTick;
			nint functionPointerForDelegate = Marshal.GetFunctionPointerForDelegate(MainTickDelegate);
			VirtualProtect(num2, 4, 64u, out var old);
			nint num4 = functionPointerForDelegate;
			Marshal.WriteInt32(num2, ((IntPtr)num4).ToInt32());
			VirtualProtect(num2, 4, old, out old);
			MainHookInstalled = true;
			string text = num3.ToString("X");
			num4 = functionPointerForDelegate;
			Log("mt: hooked SendWillRenderCanvases orig=0x" + text + " ours=0x" + ((IntPtr)num4).ToString("X"));
			return true;
		}
		catch (Exception ex)
		{
			Log("mt hook fail " + ex.Message);
			return false;
		}
	}


	private static nint InvokeStatic1(nint method, nint arg0)
	{
		try
		{
			nint[] args = new nint[1] { arg0 };
			nint result = il2cpp_runtime_invoke(method, IntPtr.Zero, args, out var exc);
			if (exc != IntPtr.Zero)
			{
				nint num = exc;
				Log("invoke exc " + ((IntPtr)num).ToString("X"));
				return IntPtr.Zero;
			}
			return result;
		}
		catch (Exception ex)
		{
			Log("invoke fail " + ex.Message);
			return IntPtr.Zero;
		}
	}

	private static bool InvokeBool(nint method, nint obj)
	{
		try
		{
			nint num = il2cpp_runtime_invoke(method, obj, null, out var exc);
			if (exc != IntPtr.Zero || num == IntPtr.Zero)
			{
				return false;
			}
			nint num2 = num;
			if (((IntPtr)num2).ToInt64() < 65536)
			{
				return true;
			}
			return Marshal.ReadByte(num, 8) != 0;
		}
		catch
		{
			return false;
		}
	}

	private static nint InvokeInstance0(nint method, nint obj)
	{
		// 【AV 总闸】Unity 已销毁对象调实例方法会直接 AV，try/catch 拦不住。
		// 所有走 il2cpp_runtime_invoke 的实例调用都必须先过这一关。
		if (method == IntPtr.Zero) return IntPtr.Zero;
		if (!NativeAlive(obj)) return IntPtr.Zero;
		try
		{
			nint result = il2cpp_runtime_invoke(method, obj, null, out var exc);
			if (exc != IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			return result;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}






	private static void ActLog(string action, string result)
	{
		try
		{
			if (File.Exists(ActLogPath))
			{
				string contents = "- [" + DateTime.Now.ToString("HH:mm:ss") + "] **" + action + "** → " + result + Environment.NewLine;
				File.AppendAllText(ActLogPath, contents, Utf8);
			}
		}
		catch
		{
		}
	}

	private static nint BoxInt(int v)
	{
		try
		{
			nint num = ClassAny("System", "Int32");
			if (num == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num2 = il2cpp_object_new(num);
			if (num2 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num3 = num2;
			Marshal.WriteInt32(((IntPtr)num3).ToInt32() + 8, v);
			return num2;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}



	private static void MainTick()
	{
		// 必须先跑原函数，否则 canvas 更新链会断
		try { OriginalSendWillRender?.Invoke(); } catch { }
		if (!OnMainThreadAttached)
		{
			OnMainThreadAttached = true;
			try
			{
				il2cpp_thread_attach(il2cpp_domain_get());
			}
			catch
			{
			}
		}
		if (InMainTick)
		{
			return;
		}
		InMainTick = true;
		try
		{
			MainTickCount++;
			// 【外部命令通道】ui.txt 轮询 10Hz —— 少了这行外部就没法下命令
			long _pnow = NowMs();
			if (_pnow - LastPollMs >= 100) { LastPollMs = _pnow; try { PollUi(); } catch { } }
			// 空闲时只做 bool 判断：不做 IO、不扫描 UI
			Bread("pump");
			if (McpQueue.Count > 0) { try { McpPump(); } catch { } }
			try { if (!_selfCheckDone) { _selfCheckDone = true; UiSelfCheck(false); } } catch { }
			Bread("observe");
			try { ObserveDecision(); } catch { }
			try { if (AutoSkipPopup && NowMs() >= AutoSkipAt && SkipPopupVisible()) { AutoSkipPopup = false; SkipPower(true); } } catch { }
			if (Eggs.Pending) { Bread("tick:eggs"); try { Eggs.Tick(); } catch { } }
			if (Play.Pending) { try { Play.Tick(); } catch { } }
			if (DrawPick.Pending) { Bread("tick:draw"); try { DrawPick.Tick(); } catch { } }
			if (Settle.Pending) { Bread("tick:settle"); try { Settle.Tick(); } catch { } }
			if (FoodPick.Pending) { try { FoodPick.Tick(); } catch { } }
			if (FlowQueue.Count > 0) { try { PumpFlow(); } catch { } }
			Bread("idle");
		}
		catch
		{
		}
		finally
		{
			InMainTick = false;
		}
	}

	private static void UiAppend(string s)
	{
		if (CaptureSink != null)
		{
			try { CaptureSink.AppendLine(s); } catch { }
		}
		try
		{
			File.AppendAllText(UiMdPath, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + Environment.NewLine, Utf8);
		}
		catch
		{
		}
		Log("ui " + s);
		Con("[UI] " + s);
	}

	private static nint UiClass(string ns, string name)
	{
		return ClassAny(ns, name);
	}

	private static nint[] FindAllOf(nint cls)
	{
		List<nint> list = new List<nint>();
		try
		{
			if (cls == IntPtr.Zero)
			{
				return list.ToArray();
			}
			nint num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "FindObjectsOfType", 1);
			if (num == IntPtr.Zero)
			{
				return list.ToArray();
			}
			nint num2 = InvokeStatic1(num, il2cpp_type_get_object(il2cpp_class_get_type(cls)));
			if (!Ok(num2))
			{
				return list.ToArray();
			}
			int num3 = I(num2, 12);
			for (int i = 0; i < num3; i++)
			{
				nint num4 = num2;
				nint num5 = Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 16 + i * 4);
				if (Ok(num5))
				{
					list.Add(num5);
				}
			}
		}
		catch
		{
		}
		return list.ToArray();
	}

	private static bool GoActive(nint comp)
	{
		try
		{
			if (!NativeAlive(comp)) return false;
			nint num = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0), comp);
			if (!Ok(num))
			{
				return false;
			}
			nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_activeInHierarchy", 0);
			return num2 != IntPtr.Zero && InvokeBool(num2, num);
		}
		catch
		{
			return false;
		}
	}

	private static bool CompEnabled(nint comp)
	{
		try
		{
			nint num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Behaviour"), "get_enabled", 0);
			return num != IntPtr.Zero && InvokeBool(num, comp);
		}
		catch
		{
			return false;
		}
	}

	private static nint ParentButton(nint comp)
	{
		try
		{
			if (C_BtnUI == IntPtr.Zero)
			{
				C_BtnUI = UiClass("UnityEngine.UI", "Button");
			}
			if (C_BtnUI == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num = il2cpp_type_get_object(il2cpp_class_get_type(C_BtnUI));
			nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "GetComponentInParent", 1);
			nint exc;
			if (num2 != IntPtr.Zero)
			{
				nint num3 = il2cpp_runtime_invoke(num2, comp, new nint[1] { num }, out exc);
				if (Ok(num3))
				{
					return num3;
				}
			}
			nint num4 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			nint num5 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint num6 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "GetComponent", 1);
			if (num4 == IntPtr.Zero || num5 == IntPtr.Zero || num6 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num7 = InvokeInstance0(num5, comp);
			for (int i = 0; i < 8; i++)
			{
				if (!Ok(num7))
				{
					break;
				}
				nint num8 = il2cpp_runtime_invoke(num6, num7, new nint[1] { num }, out exc);
				if (Ok(num8))
				{
					return num8;
				}
				num7 = InvokeInstance0(num4, num7);
			}
		}
		catch
		{
		}
		return IntPtr.Zero;
	}

	private static bool IsInteractable(nint btn)
	{
		try
		{
			if (C_SelUI == IntPtr.Zero)
			{
				C_SelUI = UiClass("UnityEngine.UI", "Selectable");
			}
			if (C_SelUI == IntPtr.Zero)
			{
				return true;
			}
			nint num = il2cpp_class_get_method_from_name(C_SelUI, "IsInteractable", 0);
			if (num == IntPtr.Zero)
			{
				return true;
			}
			return InvokeBool(num, btn);
		}
		catch
		{
			return true;
		}
	}

	private static bool ClickComponent(nint btn)
	{
		try
		{
			if (C_BtnUI == IntPtr.Zero)
			{
				C_BtnUI = UiClass("UnityEngine.UI", "Button");
			}
			nint num = il2cpp_class_get_method_from_name(C_BtnUI, "get_onClick", 0);
			if (num == IntPtr.Zero)
			{
				return false;
			}
			nint num2 = InvokeInstance0(num, btn);
			if (!Ok(num2))
			{
				return false;
			}
			nint num3 = il2cpp_class_get_method_from_name(RP(num2), "Invoke", 0);
			if (num3 == IntPtr.Zero)
			{
				return false;
			}
			il2cpp_runtime_invoke(num3, num2, null, out var exc);
			return exc == IntPtr.Zero;
		}
		catch
		{
			return false;
		}
	}



	private static bool BlockedByAncestor(nint tmp)
	{
		try
		{
			UiPrepare2(tmp);
			if (_getTr == IntPtr.Zero)
			{
				return false;
			}
			nint num = InvokeInstance0(_getTr, tmp);
			for (int i = 0; i < 8; i++)
			{
				if (!Ok(num))
				{
					break;
				}
				if (_typeCanvas != IntPtr.Zero && _getComp != IntPtr.Zero)
				{
					nint num2 = InvokeTyped(_getComp, num, _typeCanvas, _getParentTr);
					if (Ok(num2) && _beEnabled2 != IntPtr.Zero && !InvokeBool(_beEnabled2, num2))
					{
						return true;
					}
				}
				if (_typeGroup != IntPtr.Zero && _getAlpha != IntPtr.Zero)
				{
					nint num3 = InvokeTyped(_getComp, num, _typeGroup, _getParentTr);
					if (Ok(num3))
					{
						nint num4 = il2cpp_runtime_invoke(_getAlpha, num3, null, out var exc);
						if (Ok(num4))
						{
							byte[] array = new byte[4];
							nint self = Self;
							nint num5 = num4;
							if (ReadProcessMemory(self, ((IntPtr)num5).ToInt32() + 8, array, 4, out exc) && BitConverter.ToSingle(array, 0) < 0.01f)
							{
								return true;
							}
						}
					}
				}
				num = InvokeInstance0(_getParentTr, num);
			}
		}
		catch
		{
		}
		return false;
	}

	private static string VisFlags(nint tmp)
	{
		StringBuilder stringBuilder = new StringBuilder();
		try
		{
			stringBuilder.Append(GoActive(tmp) ? "A" : "a");
			stringBuilder.Append(CompEnabled(tmp) ? "E" : "e");
			if (_getCull != IntPtr.Zero && _rendererOff != IntPtr.Zero)
			{
				nint num = P(tmp, (int)_rendererOff);
				stringBuilder.Append((Ok(num) && InvokeBool(_getCull, num)) ? "C" : "c");
			}
			if (_typeCanvas != IntPtr.Zero && _getComp != IntPtr.Zero)
			{
				nint num2 = InvokeInstance0(_getTr, tmp);
				string text = "?";
				for (int i = 0; i < 6; i++)
				{
					if (!Ok(num2))
					{
						break;
					}
					nint num3 = InvokeTyped(_getComp, num2, _typeCanvas, IntPtr.Zero);
					if (Ok(num3))
					{
						nint num4 = il2cpp_runtime_invoke(_beEnabled2, num3, null, out var exc);
						string text2;
						if (exc != IntPtr.Zero)
						{
							text2 = "exc";
						}
						else
						{
							string text3;
							if (num4 != IntPtr.Zero)
							{
								nint num5 = num4;
								text3 = ((IntPtr)num5).ToInt64().ToString();
							}
							else
							{
								text3 = "?";
							}
							text2 = "en=" + text3;
						}
						text = text2;
						break;
					}
					num2 = InvokeInstance0(_getParentTr, num2);
				}
				stringBuilder.Append(" cv:" + text);
			}
		}
		catch
		{
		}
		return stringBuilder.ToString();
	}

	private static nint InvokeTyped(nint method, nint obj, nint typeObj, nint unused)
	{
		try
		{
			nint num = il2cpp_runtime_invoke(method, obj, new nint[1] { typeObj }, out var exc);
			return (exc == IntPtr.Zero) ? num : IntPtr.Zero;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}

	private static bool TryPos(nint tmp, out int px, out int py)
	{
		px = (py = 0);
		try
		{
			if (!_fieldsReady)
			{
				UiPrepare();
			}
			if (_getTr == IntPtr.Zero || _getPos == IntPtr.Zero)
			{
				return false;
			}
			if (_getCull != IntPtr.Zero && _rendererOff != IntPtr.Zero)
			{
				nint num = P(tmp, (int)_rendererOff);
				if (Ok(num) && InvokeBool(_getCull, num))
				{
					return false;
				}
			}
			nint num2 = InvokeInstance0(_getTr, tmp);
			if (!Ok(num2))
			{
				return false;
			}
			nint num3 = InvokeInstance0(_getPos, num2);
			if (!Ok(num3))
			{
				return false;
			}
			byte[] array = new byte[12];
			nint self = Self;
			nint num4 = num3;
			if (!ReadProcessMemory(self, ((IntPtr)num4).ToInt32() + 8, array, 12, out var read))
			{
				return false;
			}
			float num5 = BitConverter.ToSingle(array, 0);
			float num6 = BitConverter.ToSingle(array, 4);
			float num7 = 1f;
			float num8 = 1f;
			if (_canvasOff != IntPtr.Zero && _getScale != IntPtr.Zero)
			{
				nint num9 = P(tmp, (int)_canvasOff);
				if (Ok(num9))
				{
					nint num10 = InvokeInstance0(_getTr, num9);
					if (Ok(num10))
					{
						nint num11 = InvokeInstance0(_getScale, num10);
						byte[] array2 = new byte[12];
						if (Ok(num11))
						{
							nint self2 = Self;
							num4 = num11;
							if (ReadProcessMemory(self2, ((IntPtr)num4).ToInt32() + 8, array2, 12, out read))
							{
								num7 = BitConverter.ToSingle(array2, 0);
								num8 = BitConverter.ToSingle(array2, 4);
							}
						}
					}
				}
			}
			if (num7 == 0f)
			{
				num7 = 1f;
			}
			if (num8 == 0f)
			{
				num8 = 1f;
			}
			px = (int)(num5 / num7);
			py = (int)(num6 / num8);
			return true;
		}
		catch
		{
			return false;
		}
	}


	private static List<UiItem> CollectButtons(int max)
	{
		List<UiItem> list = new List<UiItem>();
		UiScreenSize();
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_BtnUI == IntPtr.Zero)
		{
			C_BtnUI = UiClass("UnityEngine.UI", "Button");
		}
		if (C_TmpUI == IntPtr.Zero || C_BtnUI == IntPtr.Zero)
		{
			return list;
		}
		if (C_Tmp == IntPtr.Zero)
		{
			C_Tmp = C_TmpUI;
		}
		if (!FieldOff(C_TmpUI, "m_text", out var off))
		{
			return list;
		}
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
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			text = text.Trim();
			if (text.Length == 0 || text.Length > 40 || !GoActive(num) || !CompEnabled(num))
			{
				continue;
			}
			nint num2 = ParentButton(num);
			if (Ok(num2))
			{
				UiItem uiItem = new UiItem
				{
					Text = text,
					Comp = num,
					Btn = num2,
					Can = IsInteractable(num2)
				};
				if (TryPos(num, out var px, out var py))
				{
					uiItem.X = px;
					uiItem.Y = py;
					uiItem.OnScreen = px >= 0 && py >= 0 && px <= _scrW && py <= _scrH;
				}
				list.Add(uiItem);
				if (list.Count >= max)
				{
					break;
				}
			}
		}
		return list;
	}

	private static int Fnv(string s)
	{
		int num = -2128831035;
		foreach (char c in s)
		{
			num ^= c;
			num *= 16777619;
		}
		return num & 0x7FFFFFFF;
	}

	private static string Fingerprint(List<UiItem> items)
	{
		List<string> list = new List<string>();
		foreach (UiItem item in items)
		{
			if (item.Can && !list.Contains(item.Text))
			{
				list.Add(item.Text);
			}
		}
		list.Sort(StringComparer.Ordinal);
		return Fnv(string.Join("|", list.ToArray())).ToString("x6") + " n=" + list.Count;
	}


	private static void AppendFieldsAll(StringBuilder sb, nint comp, int maxFields)
	{
		nint num = RP(comp);
		int num2 = 0;
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = IntPtr.Zero;
			while (num2 < maxFields)
			{
				nint num3 = il2cpp_class_get_fields(num, ref iter);
				if (num3 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num3) & 0x10) != 0)
				{
					continue;
				}
				string text = CStr(il2cpp_field_get_name(num3));
				string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) ?? "";
				int off = il2cpp_field_get_offset(num3);
				string text3 = "?";
				try
				{
					// List 类型打印实际内容（候选卡 id 就在 cardsToChooseFrom 这类字段里）
					// List 类型打印实际内容（候选卡 id 就在 cardsToChooseFrom 这类字段里）
					if (text2.StartsWith("System.Collections.Generic.List<", StringComparison.Ordinal))
					{
						nint lstv = P(comp, off);
						text3 = "[]";
						if (Ok(lstv))
						{
							int ln2 = I(lstv, 12);
							nint it2 = P(lstv, 8);
							var pv = new List<string>();
							if (Ok(it2))
							{
								bool isInt = text2.IndexOf("System.Int32", StringComparison.Ordinal) >= 0;
								nint gnm2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
								for (int li = 0; li < ln2 && li < 20; li++)
								{
									if (isInt)
									{
										pv.Add(Marshal.ReadInt32((nint)(it2.ToInt32() + 16 + li * 4)).ToString());
									}
									else
									{
										nint ov = (nint)Marshal.ReadInt32((nint)(it2.ToInt32() + 16 + li * 4));
										if (!Ok(ov) || !PlausibleObj(ov)) { pv.Add("null"); continue; }
										string ocn = SafeClassName(RP(ov)) ?? "?";
										// 只有 UnityEngine 对象才去取 GameObject/名字；
										// 普通类（Bird / PlayerBird 等）只打类型和地址，绝不调用 get_gameObject 解引用。
										if (IsUnityObjInst(ov))
										{
											nint og = getGoOf(ov);
											pv.Add((Ok(og) ? (SafeName(gnm2, og) ?? "?") : "?") + "<" + ocn + ">");
										}
										else pv.Add(ocn + "@" + ov.ToString("X"));
									}
								}
							}
							text3 = "[" + string.Join(",", pv.ToArray()) + "]";
						}
					sb.Append(Environment.NewLine + "   " + text + " (" + text2 + ") = " + text3);
					num2++;
					continue;
					}
					switch (text2)
					{
					case "System.Int32":
						text3 = I(comp, off).ToString();
						break;
					case "System.Boolean":
						text3 = (I(comp, off) != 0).ToString();
						break;
					case "System.Single":
						text3 = F(comp, off).ToString("F2");
						break;
					case "System.String":
						text3 = Str(P(comp, off)) ?? "null";
						break;
					default:
					if (!text2.Contains(".") || text2.StartsWith("Rules."))
					{
						// 对象字段打「类名@地址」：打出时/出牌流程靠 _currentState 的类名区分步骤
						nint ov2 = P(comp, off);
						if (Ok(ov2) && PlausibleObj(ov2)) text3 = (SafeClassName(RP(ov2)) ?? "?") + "@" + ov2.ToString("X");
						else text3 = "null";
					}
					break;
					}
				}
				catch
				{
				}
				sb.Append(Environment.NewLine + "   " + text + " (" + text2 + ") = " + text3);
				num2++;
			}
			num = il2cpp_class_get_parent(num);
		}
	}




	private static int FindTypeValue(string mode)
	{
		return mode.ToLowerInvariant() switch
		{
			"human" => 1, 
			"none" => 0, 
			"easy" => 3, 
			"normal" => 4, 
			"hard" => 5, 
			"ai" => 6, 
			_ => -1, 
		};
	}


	private static void VisPrepare()
	{
		if (_visReady)
		{
			return;
		}
		try
		{
			_typeCanvas2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "Canvas")));
			_typeGroup2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "CanvasGroup")));
			_getComp2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "GetComponent", 1);
			FieldOff(ClassAny("UnityEngine", "Behaviour"), "m_Enabled", out _offEnabled);
			FieldOff(ClassAny("UnityEngine", "CanvasGroup"), "m_Alpha", out _offAlpha);
			_visReady = true;
		}
		catch
		{
		}
	}

	private static bool HiddenByCanvas(nint comp)
	{
		try
		{
			VisPrepare();
			nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			nint num = InvokeInstance0(method, comp);
			for (int i = 0; i < 8; i++)
			{
				if (!Ok(num))
				{
					break;
				}
				if (_getComp2 != IntPtr.Zero && _typeCanvas2 != IntPtr.Zero)
				{
					nint num2 = Invoke1(_getComp2, num, _typeCanvas2);
					if (Ok(num2) && _offEnabled > 0 && I(num2, _offEnabled) == 0)
					{
						return true;
					}
				}
				if (_getComp2 != IntPtr.Zero && _typeGroup2 != IntPtr.Zero)
				{
					nint num3 = Invoke1(_getComp2, num, _typeGroup2);
					if (Ok(num3) && _offAlpha > 0 && F(num3, _offAlpha) < 0.01f)
					{
						return true;
					}
				}
				num = InvokeInstance0(method2, num);
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool HiddenGo(nint go)
	{
		try
		{
			nint num = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_transform", 0), go);
			if (!Ok(num))
			{
				return true;
			}
			return HiddenTr(num);
		}
		catch
		{
			return true;
		}
	}

	private static bool HiddenTr(nint tr)
	{
		try
		{
			VisPrepare();
			nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			for (int i = 0; i < 8; i++)
			{
				if (!Ok(tr))
				{
					break;
				}
				if (_getComp2 != IntPtr.Zero && _typeCanvas2 != IntPtr.Zero)
				{
					nint num = Invoke1(_getComp2, tr, _typeCanvas2);
					if (Ok(num) && _offEnabled > 0 && I(num, _offEnabled) == 0)
					{
						return true;
					}
				}
				if (_getComp2 != IntPtr.Zero && _typeGroup2 != IntPtr.Zero)
				{
					nint num2 = Invoke1(_getComp2, tr, _typeGroup2);
					if (Ok(num2) && _offAlpha > 0 && F(num2, _offAlpha) < 0.01f)
					{
						return true;
					}
				}
				tr = InvokeInstance0(method, tr);
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool AncestorNameContains(nint tr, string part, int maxLv)
	{
		try
		{
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			for (int i = 0; i < maxLv; i++)
			{
				if (!Ok(tr))
				{
					break;
				}
				if ((SafeName(getName, getGoOf2(tr)) ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return true;
				}
				tr = InvokeInstance0(method, tr);
			}
		}
		catch
		{
		}
		return false;
	}


	private static int ChildCount(nint tr)
	{
		try
		{
			nint num = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_childCount", 0);
			if (num == IntPtr.Zero)
			{
				return 0;
			}
			nint num2 = InvokeInstance0(num, tr);
			if (num2 == IntPtr.Zero)
			{
				return 0;
			}
			nint num3 = num2;
			long num4;
			if (((IntPtr)num3).ToInt64() >= 65536)
			{
				num3 = num2;
				num4 = Marshal.ReadInt32(((IntPtr)num3).ToInt32() + 8);
			}
			else
			{
				num3 = num2;
				num4 = ((IntPtr)num3).ToInt64();
			}
			return (int)num4;
		}
		catch
		{
			return 0;
		}
	}

	private static nint ChildAt(nint tr, int i)
	{
		try
		{
			if (!Ok(tr) || !NativeAlive(tr)) return IntPtr.Zero;
			nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "GetChild", 1);
			if (m == 0) return IntPtr.Zero;
			// GetChild(int) 的 int 参数要传原始值（装箱值会失败）
			nint r = il2cpp_runtime_invoke(m, tr, new nint[1] { (nint)i }, out nint ex);
			return ex == IntPtr.Zero ? r : IntPtr.Zero;
		}
		catch { return IntPtr.Zero; }
	}

	private static bool ChildNamesContain(nint tr, string part, int maxDepth)
	{
		if (maxDepth <= 0)
		{
			return false;
		}
		int num = ChildCount(tr);
		for (int i = 0; i < num && i < 12; i++)
		{
			nint num2 = ChildAt(tr, i);
			if (Ok(num2))
			{
				if ((SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num2)) ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return true;
				}
				if (ChildNamesContain(num2, part, maxDepth - 1))
				{
					return true;
				}
			}
		}
		return false;
	}









	private static nint BoxBool(bool v)
	{
		try
		{
			nint num = ClassAny("System", "Boolean");
			if (num == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num2 = il2cpp_object_new(num);
			if (num2 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num3 = num2;
			Marshal.WriteByte(((IntPtr)num3).ToInt32() + 8, v ? ((byte)1) : ((byte)0));
			return num2;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}

	private static nint GetDecision()
	{
		nint num = ClassAny("", "PlayerResourcesSetup_Decision");
		if (num == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint[] array = FindAllOf(num);
		if (array.Length > 0)
		{
			return array[0];
		}
		// 兜底：遍历所有 MonoBehaviour，按类名匹配（决策对象可能在未激活的父级下）
		nint mb = ClassAny("UnityEngine", "MonoBehaviour");
		if (mb != 0)
		{
			nint fallback = 0;
			foreach (nint c in FindAllOf(mb))
			{
				if (!Ok(c)) continue;
				if ((SafeClassName(RP(c)) ?? "") != "PlayerResourcesSetup_Decision") continue;
				if (InHier(c)) return c;
				if (fallback == 0) fallback = c;
			}
			if (fallback != 0) return fallback;
		}
		return IntPtr.Zero;
	}

	private static string DecSummary(nint dec)
	{
		if (!Ok(dec))
		{
			return "dec=null";
		}
		string text = "";
		if (FieldOff(RP(dec), "_foodSelected", out var off))
		{
			text = text + " foodSel=" + I(dec, off);
		}
		if (FieldOff(RP(dec), "_cardsTakenTmp", out off))
		{
			nint num = P(dec, off);
			text = text + " cardsTaken=" + (Ok(num) ? I(num, 12).ToString() : "null");
		}
		if (FieldOff(RP(dec), "_cardsAvailable", out off))
		{
			nint num2 = P(dec, off);
			text = text + " avail=" + (Ok(num2) ? I(num2, 12).ToString() : "null");
		}
		if (FieldOff(RP(dec), "_bonuses", out off))
		{
			nint num3 = P(dec, off);
			text = text + " bonuses=" + (Ok(num3) ? I(num3, 12).ToString() : "null");
		}
		return text;
	}



	private static nint FindCardViewByPrefix(string prefix)
	{
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(num));
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num3 in array)
		{
			if ((SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num3)) ?? "").StartsWith(prefix) && AncestorNameContains(num3, "StartingBirdCardsChoice", 6))
			{
				nint num4 = il2cpp_runtime_invoke(m, getGoOf(num3), new nint[2]
				{
					num2,
					BoxInt(1)
				}, out var exc);
				if (Ok(num4) && I(num4, 12) > 0)
				{
					exc = num4;
					return Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16);
				}
			}
		}
		return IntPtr.Zero;
	}









	private static nint FindCardViewInStarting(string id)
	{
		nint num = ClassAny("", "BirdCardView");
		if (num == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(num));
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		string value = "_" + id + "(Clone)";
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint num3 in array)
		{
			if ((SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num3)) ?? "").EndsWith(value) && AncestorNameContains(num3, "StartingBirdCardsChoice", 6))
			{
				nint num4 = il2cpp_runtime_invoke(m, getGoOf(num3), new nint[2]
				{
					num2,
					BoxInt(1)
				}, out var exc);
				if (Ok(num4) && I(num4, 12) > 0)
				{
					exc = num4;
					return Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16);
				}
			}
		}
		return IntPtr.Zero;
	}








	private static nint FindDriverReal()
	{
		try
		{
			nint num = ClassAny("UnityEngine", "MonoBehaviour");
			nint num2 = ClassAny("", "GameStateDriver");
			if (num == IntPtr.Zero || num2 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint[] array = FindAllOf(num);
			int num3 = 0;
			nint[] array2 = array;
			foreach (nint num4 in array2)
			{
				if (++num3 > 6000)
				{
					break;
				}
				nint num5 = RP(num4);
				for (int j = 0; j < 4; j++)
				{
					if (!Ok(num5))
					{
						break;
					}
					nint iter = IntPtr.Zero;
					while (true)
					{
						nint num6 = il2cpp_class_get_fields(num5, ref iter);
						if (num6 == IntPtr.Zero)
						{
							break;
						}
						if ((il2cpp_field_get_flags(num6) & 0x10) == 0 && !((CStr(il2cpp_type_get_name(il2cpp_field_get_type(num6))) ?? "") != "GameStateDriver"))
						{
							int off = il2cpp_field_get_offset(num6);
							nint num7 = P(num4, off);
							if (Ok(num7) && RP(num7) == num2)
							{
								return num7;
							}
						}
					}
					num5 = il2cpp_class_get_parent(num5);
				}
			}
		}
		catch
		{
		}
		return IntPtr.Zero;
	}

	private static nint ScanDriver(nint gs)
	{
		try
		{
			nint num = ClassAny("", "GameStateDriver");
			if (!Ok(num) || !Ok(gs))
			{
				return IntPtr.Zero;
			}
			nint num2 = num;
			int num3 = ((IntPtr)num2).ToInt32();
			long num4 = 0L;
			byte[] array = new byte[262144];
			while (num4 < 2147418112)
			{
				MBI info = default;
				if (VirtualQuery((nint)num4, ref info, Marshal.SizeOf(typeof(MBI))) == 0)
				{
					break;
				}
				num2 = info.BaseAddress;
				long num5 = ((IntPtr)num2).ToInt64();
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
						if (!ReadProcessMemory(Self, (nint)(num5 + num8), array, num9, out var read))
						{
							break;
						}
						num2 = read;
						int num10 = (int)((IntPtr)num2).ToInt64();
						for (int i = 0; i + 4 <= num10; i += 4)
						{
							if (array[i] != num3 % 256 || array[i + 1] != (num3 >> 8) % 256 || array[i + 2] != (num3 >> 16) % 256 || array[i + 3] != (num3 >> 24) % 256)
							{
								continue;
							}
							nint num11 = (nint)(num5 + num8 + i);
							for (int j = 8; j <= 80; j += 4)
							{
								if (P(num11, j) == gs)
								{
									return num11;
								}
							}
						}
					}
				}
				num4 = num5 + num6;
			}
		}
		catch
		{
		}
		return IntPtr.Zero;
	}


	private static nint NewIntList(nint templateList, IList<int> values)
	{
		if (!Ok(templateList))
		{
			return IntPtr.Zero;
		}
		nint k = RP(templateList);
		nint num = il2cpp_object_new(k);
		if (!Ok(num))
		{
			return IntPtr.Zero;
		}
		nint num2 = il2cpp_class_get_method_from_name(k, ".ctor", 0);
		nint exc;
		if (num2 != IntPtr.Zero)
		{
			il2cpp_runtime_invoke(num2, num, null, out exc);
		}
		nint num3 = il2cpp_class_get_method_from_name(k, "Add", 1);
		if (num3 == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		foreach (int value in values)
		{
			il2cpp_runtime_invoke(num3, num, new nint[1] { BoxInt(value) }, out exc);
		}
		return num;
	}










	private static void AppendAllFieldsWide(StringBuilder sb, nint comp, int maxFields)
	{
		nint num = RP(comp);
		int num2 = 0;
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = IntPtr.Zero;
			while (num2 < maxFields)
			{
				nint num3 = il2cpp_class_get_fields(num, ref iter);
				if (num3 == IntPtr.Zero)
				{
					break;
				}
				if ((il2cpp_field_get_flags(num3) & 0x10) != 0)
				{
					continue;
				}
				string text = CStr(il2cpp_field_get_name(num3));
				string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) ?? "";
				int off = il2cpp_field_get_offset(num3);
				string text3 = "?";
				try
				{
					// List 类型打印实际内容（候选卡 id 就在 cardsToChooseFrom 这类字段里）
					if (text2.StartsWith("System.Collections.Generic.List<", StringComparison.Ordinal))
					{
						nint lstv = P(comp, off);
						text3 = "[]";
						if (Ok(lstv))
						{
							int ln2 = I(lstv, 12);
							nint it2 = P(lstv, 8);
							var pv = new List<string>();
							if (Ok(it2))
							{
								bool isInt = text2.IndexOf("System.Int32", StringComparison.Ordinal) >= 0;
								nint gnm2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
								for (int li = 0; li < ln2 && li < 20; li++)
								{
									if (isInt)
									{
										pv.Add(Marshal.ReadInt32((nint)(it2.ToInt32() + 16 + li * 4)).ToString());
									}
									else
									{
										nint ov = (nint)Marshal.ReadInt32((nint)(it2.ToInt32() + 16 + li * 4));
										if (!Ok(ov)) { pv.Add("null"); continue; }
										nint og = getGoOf(ov);
										pv.Add(Ok(og) ? (SafeName(gnm2, og) ?? "?") : "?");
									}
								}
							}
							text3 = "[" + string.Join(",", pv.ToArray()) + "]";
						}
						sb.Append(Environment.NewLine + "   " + text + " (" + text2 + ") = " + text3);
						num2++;
						continue;
					}
					switch (text2)
					{
					case "System.Int32":
						text3 = I(comp, off).ToString();
						break;
					case "System.Boolean":
						text3 = (I(comp, off) != 0).ToString();
						break;
					case "System.Single":
						text3 = F(comp, off).ToString("F2");
						break;
					case "System.String":
						text3 = Str(P(comp, off)) ?? "null";
						break;
					}
				}
				catch
				{
				}
				if (text2.IndexOf("GameState", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("Driver", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("Decision", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("State", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Driver", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					sb.Append(Environment.NewLine + "  ★ " + text + " (" + text2 + ") = " + text3 + " ptr=" + ((IntPtr)P(comp, off)).ToString("X"));
				}
				else
				{
					sb.Append(Environment.NewLine + "    " + text + " (" + text2 + ") = " + text3);
				}
				num2++;
			}
			num = il2cpp_class_get_parent(num);
		}
	}



	private static string FoodButtonLabel(nint go)
	{
		try
		{
			nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("TMPro", "TextMeshProUGUI")));
			nint num2 = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2), go, new nint[2]
			{
				num,
				BoxInt(1)
			}, out var exc);
			if (!Ok(num2))
			{
				return "";
			}
			int num3 = I(num2, 12);
			for (int i = 0; i < num3; i++)
			{
				exc = num2;
				nint num4 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
				if (Ok(num4))
				{
					string text = FS(num4, "m_text");
					if (!string.IsNullOrEmpty(text))
					{
						return text.Trim();
					}
				}
			}
		}
		catch
		{
		}
		return "";
	}

	private static List<nint> FoodButtons()
	{
		List<nint> list = new List<nint>();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint comp in array)
		{
			if (SafeName(getName, getGoOf(comp)) == "FoodButton")
			{
				list.Add(getGoOf(comp));
			}
		}
		return list;
	}



	private static nint FindGoByName(string goName)
	{
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint[] array = FindAllOf(ClassAny("UnityEngine", "Transform"));
		foreach (nint comp in array)
		{
			string text = SafeName(getName, getGoOf(comp)) ?? "";
			if (text == goName || text.StartsWith(goName))
			{
				return getGoOf(comp);
			}
		}
		return IntPtr.Zero;
	}
















	private static string UiFindGo(string part)
	{
		nint cls = ClassAny("UnityEngine", "Transform");
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		List<string> list = new List<string>();
		int num2 = 0;
		nint[] array = FindAllOf(cls);
		foreach (nint obj in array)
		{
			if (++num2 > 20000)
			{
				break;
			}
			nint num3 = InvokeInstance0(method, obj);
			string text = SafeName(getName, num3) ?? "";
			if (text.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			bool flag = false;
			try
			{
				nint num4 = il2cpp_runtime_invoke(m, num3, new nint[1] { num }, out var exc);
				if (Ok(num4))
				{
					int num5 = I(num4, 12);
					for (int j = 0; j < num5; j++)
					{
						exc = num4;
						nint num6 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + j * 4);
						if (Ok(num6) && SafeClassName(RP(num6)) == "MCButton")
						{
							flag = true;
							break;
						}
					}
				}
			}
			catch
			{
			}
			string item = text + (flag ? " [Btn]" : "") + (HiddenGo(num3) ? " [hidden]" : " [visible]");
			if (!list.Contains(item))
			{
				list.Add(item);
			}
		}
		StringBuilder stringBuilder = new StringBuilder("findgo[" + part + "] " + list.Count);
		foreach (string item2 in list)
		{
			stringBuilder.Append(Environment.NewLine + "  · " + item2);
		}
		return stringBuilder.ToString();
	}





	private static nint getGoOf2(nint tr)
	{
		return tr;
	}

	private static List<nint> ChooseTypeComps()
	{
		List<nint> list = new List<nint>();
		nint num = ClassAny("", "CustomGameChoosePlayerType");
		if (num == IntPtr.Zero)
		{
			return list;
		}
		nint[] array = FindAllOf(num);
		foreach (nint item in array)
		{
			list.Add(item);
		}
		return list;
	}

	private static float ChooserAlpha(nint comp)
	{
		try
		{
			if (!FieldOff(RP(comp), "canvasGroup", out var off))
			{
				return 0f;
			}
			nint num = P(comp, off);
			if (!Ok(num))
			{
				return 0f;
			}
			nint num2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "CanvasGroup"), "get_alpha", 0);
			if (num2 == IntPtr.Zero)
			{
				return 0f;
			}
			nint num3 = il2cpp_runtime_invoke(num2, num, null, out var exc);
			if (!Ok(num3))
			{
				return 0f;
			}
			byte[] array = new byte[4];
			nint self = Self;
			nint num4 = num3;
			if (!ReadProcessMemory(self, ((IntPtr)num4).ToInt32() + 8, array, 4, out exc))
			{
				return 0f;
			}
			return BitConverter.ToSingle(array, 0);
		}
		catch
		{
			return 0f;
		}
	}

	private static string ChooserOwner(nint comp)
	{
		try
		{
			if (!FieldOff(RP(comp), "owner", out var off))
			{
				return "?";
			}
			nint num = P(comp, off);
			if (!Ok(num))
			{
				return "?";
			}
			return SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), getGoOf(num));
		}
		catch
		{
			return "?";
		}
	}

	private static string ChooserLast(nint comp)
	{
		try
		{
			if (!FieldOff(RP(comp), "_lastSelected", out var off))
			{
				return "?";
			}
			nint num = P(comp, off);
			if (!Ok(num))
			{
				return "(null)";
			}
			return SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), num);
		}
		catch
		{
			return "?";
		}
	}


	private static bool AnyChooserVisible()
	{
		foreach (nint item in ChooseTypeComps())
		{
			if (ChooserAlpha(item) > 0.5f)
			{
				return true;
			}
		}
		return false;
	}






	private static nint getGoOf(nint comp)
	{
		// 只对真正的 UnityEngine.Object 子类调 get_gameObject。
		// 在普通类（Bird / PlayerBird 之类）上调它，IL2CPP 会按 Component 的内存布局去读 gameObject 指针，
		// 拿到垃圾地址后再 SafeName 解引用 → 进程直接死（不是托管异常，catch 抓不住）。
		if (!IsUnityObjInst(comp)) return 0;
		return InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0), comp);
	}

	// 实例是否属于 UnityEngine.Object 派生类（沿父链比较类指针，≤10 层）
	private static bool IsUnityObjInst(nint o)
	{
		try
		{
			if (!Ok(o) || !PlausibleObj(o)) return false;
			nint want = ClassAny("UnityEngine", "Object");
			nint k = RP(o);
			for (int i = 0; i < 10 && Ok(k); i++)
			{
				if (k == want) return true;
				k = il2cpp_class_get_parent(k);
			}
		}
		catch { }
		return false;
	}


	private static nint Invoke1(nint method, nint obj, nint arg)
	{
		try
		{
			if (method == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num = il2cpp_runtime_invoke(method, obj, new nint[1] { arg }, out var exc);
			return (exc == IntPtr.Zero) ? num : IntPtr.Zero;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}



	private static string UiClickGo(string arg)
	{
		// 【中央护栏】回合/轮次横幅在挡时，NEXT/AcceptButton 会点成横幅按钮（把剩余能力全跳过、直接进下一回合）
		// 统一在这里拦掉，避免每个工具各写一遍（settle / 取食 / 抽牌 都在这上面翻车过）
		try
		{
			string nm0 = (arg ?? "").Trim();
			if ((nm0 == "NEXT" || nm0 == "AcceptButton") && BannerPopupUp())
				return "拒绝点击 " + nm0 + ": 回合横幅正在遮挡（先 wait_turn 收横幅,别越级）";
		}
		catch { }
		string text = arg;
		string text2 = null;
		int num = arg.IndexOf('@');
		if (num > 0)
		{
			text = arg.Substring(0, num).Trim();
			text2 = arg.Substring(num + 1).Trim();
		}
		nint num2 = ClassAny("UnityEngine", "Transform");
		il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint method2 = il2cpp_class_get_method_from_name(num2, "get_parent", 0);
		nint num4 = MakePointerEventData();
		int num5 = 0;
		StringBuilder stringBuilder = new StringBuilder("clickgo:" + arg);
		nint[] array = FindAllOf(num2);
		foreach (nint num6 in array)
		{
			num5++;
			if (num5 > 20000)
			{
				break;
			}
			nint obj = InvokeInstance0(method, num6);
			if (SafeName(getName, obj) != text || !GoActive(num6) || (text2 != null && !InScope(num6, text2)))
			{
				continue;
			}
			nint num7 = num6;
			for (int j = 0; j < 4; j++)
			{
				if (!Ok(num7))
				{
					break;
				}
				nint obj2 = InvokeInstance0(method, num7);
				nint num8 = il2cpp_runtime_invoke(m, obj2, new nint[1] { num3 }, out var exc);
				if (Ok(num8))
				{
					int num9 = I(num8, 12);
					for (int k = 0; k < num9; k++)
					{
						exc = num8;
						nint num10 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + k * 4);
						if (!Ok(num10))
						{
							continue;
						}
						string text3 = SafeClassName(RP(num10)) ?? "?";
						string[] array2 = new string[5] { "OnPointerClick", "Click", "OnClick", "Press", "Invoke" };
						foreach (string text4 in array2)
						{
							nint num11 = il2cpp_class_get_method_from_name(RP(num10), text4, (text4 == "OnPointerClick") ? 1 : 0);
							if (num11 == IntPtr.Zero)
							{
								continue;
							}
							nint exc2 = IntPtr.Zero;
							try
							{
								if (text4 == "OnPointerClick")
								{
									il2cpp_runtime_invoke(num11, num10, new nint[1] { num4 }, out exc2);
								}
								else
								{
									il2cpp_runtime_invoke(num11, num10, null, out exc2);
								}
							}
							catch (Exception)
							{
								continue;
							}
							string[] array3 = new string[9]
							{
								Environment.NewLine,
								"  -> ",
								text3,
								".",
								text4,
								" exc=",
								null,
								null,
								null
							};
							exc = exc2;
							array3[6] = ((IntPtr)exc).ToString("X");
							array3[7] = " @parent";
							array3[8] = j.ToString();
							stringBuilder.Append(string.Concat(array3));
							// 【点击账本】记到 events.log：同一个按钮到底被点了几次，看这里最准
							try { Log("CLICKGO " + text + " @" + j + " -> " + text3 + "." + text4); } catch { }
							if (exc2 == IntPtr.Zero)
							{
								return stringBuilder.ToString();
							}
						}
					}
				}
				num7 = InvokeInstance0(method2, num7);
			}
			return stringBuilder.Append("  -> 命中但没调用成功").ToString();
		}
		return stringBuilder.Append("  -> 没找到 GameObject（扫描 " + num5 + " 个 Transform）").ToString();
	}


	private static void AppendFields(StringBuilder sb, nint comp)
	{
		nint num = RP(comp);
		if (!Ok(num))
		{
			return;
		}
		sb.Append(Environment.NewLine + "▣ " + (SafeClassName(num) ?? "?"));
		nint iter = IntPtr.Zero;
		int num2 = 0;
		while (num2 < 10)
		{
			nint num3 = il2cpp_class_get_fields(num, ref iter);
			if (num3 == IntPtr.Zero)
			{
				break;
			}
			if ((il2cpp_field_get_flags(num3) & 0x10) != 0)
			{
				continue;
			}
			string text = CStr(il2cpp_field_get_name(num3));
			string text2 = CStr(il2cpp_type_get_name(il2cpp_field_get_type(num3))) ?? "";
			int off = il2cpp_field_get_offset(num3);
			string text3 = "?";
			try
			{
				switch (text2)
				{
				case "System.Int32":
					text3 = I(comp, off).ToString();
					break;
				case "System.Boolean":
					text3 = (I(comp, off) != 0).ToString();
					break;
				case "System.Single":
					text3 = F(comp, off).ToString("F2");
					break;
				case "System.String":
					text3 = Str(P(comp, off)) ?? "null";
					break;
				}
			}
			catch
			{
			}
			sb.Append(Environment.NewLine + "   " + text + " (" + text2 + ") = " + text3);
			num2++;
		}
	}

	private static nint BoxFloat(float v)
	{
		try
		{
			nint num = ClassAny("System", "Single");
			if (num == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num2 = il2cpp_object_new(num);
			if (num2 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			byte[] bytes = BitConverter.GetBytes(v);
			nint num3 = num2;
			Marshal.WriteInt32(((IntPtr)num3).ToInt32() + 8, BitConverter.ToInt32(bytes, 0));
			return num2;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}






	private static UiItem PickOne(List<UiItem> items, string want, out string why)
	{
		why = "";
		List<UiItem> list = new List<UiItem>();
		List<UiItem> list2 = new List<UiItem>();
		List<UiItem> list3 = new List<UiItem>();
		foreach (UiItem item in items)
		{
			if (item.Text == want)
			{
				list2.Add(item);
				if (item.Can)
				{
					list.Add(item);
				}
			}
			else if (item.Text.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 && item.Can)
			{
				list3.Add(item);
			}
		}
		List<UiItem> list4;
		if (list.Count <= 0)
		{
			list4 = ((list2.Count > 0) ? list2 : list3);
		}
		else
		{
			list4 = list;
		}
		if (list4.Count == 0)
		{
			why = "未找到:" + want;
			return null;
		}
		if (list4.Count > 1)
		{
			StringBuilder stringBuilder = new StringBuilder();
			foreach (UiItem item2 in list4)
			{
				stringBuilder.Append("「" + item2.Text + "」");
			}
			why = "命中 " + list4.Count + " 个,拒绝盲点: " + stringBuilder;
			return null;
		}
		return list4[0];
	}



	private static string UiClickEx(string rawWant)
	{
		string text = rawWant;
		string text2 = null;
		int num = rawWant.IndexOf('@');
		if (num > 0)
		{
			text = rawWant.Substring(0, num).Trim();
			text2 = rawWant.Substring(num + 1).Trim();
		}
		StringBuilder stringBuilder = new StringBuilder("clickx:" + rawWant);
		if (C_TmpUI == IntPtr.Zero)
		{
			C_TmpUI = UiClass("TMPro", "TextMeshProUGUI");
		}
		if (C_TmpUI == IntPtr.Zero || !FieldOff(C_TmpUI, "m_text", out var off))
		{
			return stringBuilder.Append(" no TMP").ToString();
		}
		nint num2 = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		nint method3 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
		nint num3 = MakePointerEventData();
		bool flag = false;
		List<nint> list = new List<nint>();
		List<string> list2 = new List<string>();
		nint[] array = FindAllOf(C_TmpUI);
		foreach (nint num4 in array)
		{
			string text3 = null;
			try
			{
				text3 = Str(P(num4, off));
			}
			catch
			{
			}
			if (text3 == null || text3.Trim() != text || !GoActive(num4))
			{
				continue;
			}
			nint num5 = InvokeInstance0(method2, num4);
			if (text2 != null && !InScope(num5, text2))
			{
				continue;
			}
			nint num6 = num5;
			for (int j = 0; j < 5; j++)
			{
				if (!Ok(num6))
				{
					break;
				}
				nint obj2 = InvokeInstance0(method, num6);
				list.Clear();
				list2.Clear();
				nint exc;
				try
				{
					nint num7 = il2cpp_runtime_invoke(m, obj2, new nint[1] { num2 }, out exc);
					if (Ok(num7))
					{
						int num8 = I(num7, 12);
						for (int k = 0; k < num8; k++)
						{
							exc = num7;
							nint num9 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + k * 4);
							if (Ok(num9))
							{
								list.Add(num9);
								list2.Add(SafeClassName(RP(num9)) ?? "?");
							}
						}
					}
				}
				catch
				{
				}
				for (int l = 0; l < list.Count; l++)
				{
					string[] array2 = new string[5] { "OnPointerClick", "Click", "OnClick", "Press", "Invoke" };
					foreach (string text4 in array2)
					{
						nint num10 = il2cpp_class_get_method_from_name(RP(list[l]), text4, (text4 == "OnPointerClick") ? 1 : 0);
						if (num10 == IntPtr.Zero)
						{
							continue;
						}
						nint exc2 = IntPtr.Zero;
						try
						{
							if (text4 == "OnPointerClick")
							{
								il2cpp_runtime_invoke(num10, list[l], new nint[1] { num3 }, out exc2);
							}
							else
							{
								il2cpp_runtime_invoke(num10, list[l], null, out exc2);
							}
						}
						catch (Exception ex)
						{
							stringBuilder.Append(Environment.NewLine + "  异常 " + list2[l] + "." + text4 + ": " + ex.Message);
							continue;
						}
						string[] array3 = new string[10]
						{
							Environment.NewLine,
							"  -> 调用 ",
							list2[l],
							".",
							text4,
							" exc=",
							null,
							null,
							null,
							null
						};
						exc = exc2;
						array3[6] = ((IntPtr)exc).ToString("X");
						array3[7] = " (parent";
						array3[8] = j.ToString();
						array3[9] = ")";
						stringBuilder.Append(string.Concat(array3));
						if (exc2 == IntPtr.Zero)
						{
							flag = true;
							break;
						}
					}
					if (flag)
					{
						break;
					}
				}
				if (flag)
				{
					break;
				}
				num6 = InvokeInstance0(method3, num6);
			}
			if (flag)
			{
				break;
			}
		}
		if (!flag)
		{
			stringBuilder.Append(Environment.NewLine + "  没有找到可调用组件（已遍历全部同名文字）");
		}
		return stringBuilder.ToString();
	}

	private static bool InScope(nint tr, string scope)
	{
		try
		{
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint method = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			nint method2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			for (int i = 0; i < 7; i++)
			{
				if (!Ok(tr))
				{
					break;
				}
				nint obj = InvokeInstance0(method, tr);
				if (SafeName(getName, obj) == scope)
				{
					return true;
				}
				tr = InvokeInstance0(method2, tr);
			}
		}
		catch
		{
		}
		return false;
	}

	// 父链上任意一级名字包含 frag 即为真（托盘节点叫 CardTray / BirdCardTray (1) 等）
	private static bool InScopeLike(nint tr, string frag)
	{
		try
		{
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			nint getGo = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_gameObject", 0);
			nint getPar = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_parent", 0);
			for (int i = 0; i < 8; i++)
			{
				if (!Ok(tr)) break;
				nint go = InvokeInstance0(getGo, tr);
				string nm = SafeName(getName, go) ?? "";
				if (nm.IndexOf(frag, StringComparison.OrdinalIgnoreCase) >= 0) return true;
				tr = InvokeInstance0(getPar, tr);
			}
		}
		catch { }
		return false;
	}

	private static nint MakePointerEventData()
	{
		try
		{
			nint num = il2cpp_runtime_invoke(il2cpp_class_get_method_from_name(ClassAny("UnityEngine.EventSystems", "EventSystem"), "get_current", 0), IntPtr.Zero, null, out var _);
			nint num2 = ClassAny("UnityEngine.EventSystems", "PointerEventData");
			if (num2 == IntPtr.Zero)
			{
				return IntPtr.Zero;
			}
			nint num3 = il2cpp_object_new(num2);
			nint num4 = il2cpp_class_get_method_from_name(num2, ".ctor", 1);
			if (num4 == IntPtr.Zero)
			{
				return num3;
			}
			il2cpp_runtime_invoke(num4, num3, new nint[1] { num }, out var exc2);
			if (FieldOff(num2, "position", out var off))
			{
				exc2 = num3;
				Marshal.WriteInt32(((IntPtr)exc2).ToInt32() + off, 1280);
				exc2 = num3;
				Marshal.WriteInt32(((IntPtr)exc2).ToInt32() + off + 4, 720);
			}
			if (FieldOff(num2, "pressPosition", out var off2))
			{
				exc2 = num3;
				Marshal.WriteInt32(((IntPtr)exc2).ToInt32() + off2, 1280);
				exc2 = num3;
				Marshal.WriteInt32(((IntPtr)exc2).ToInt32() + off2 + 4, 720);
			}
			return num3;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}


	private static string SafeName(nint getName, nint obj)
	{
		try
		{
			if (!Ok(obj) || getName == IntPtr.Zero)
			{
				return "?";
			}
			nint num = InvokeInstance0(getName, obj);
			return Ok(num) ? Str(num) : "?";
		}
		catch
		{
			return "?";
		}
	}

	private static void AppendComps(StringBuilder sb, nint getComps, nint typeObj, nint getName, nint go)
	{
		try
		{
			if (!Ok(go) || getComps == IntPtr.Zero)
			{
				return;
			}
			nint num = il2cpp_runtime_invoke(getComps, go, new nint[1] { typeObj }, out var exc);
			if (!Ok(num))
			{
				return;
			}
			int num2 = I(num, 12);
			sb.Append(" comps=");
			for (int i = 0; i < num2 && i < 12; i++)
			{
				exc = num;
				nint num3 = Marshal.ReadInt32(((IntPtr)exc).ToInt32() + 16 + i * 4);
				if (Ok(num3))
				{
					string text = SafeClassName(RP(num3));
					if (text != null)
					{
						sb.Append(text + ",");
					}
				}
			}
		}
		catch
		{
		}
	}

	private static void PollUi()
	{
		try
		{
			if (UiCmds.Count == 0)
			{
				if (!File.Exists(UiPath))
				{
					return;
				}
				string[] array = File.ReadAllLines(UiPath);
				try
				{
					File.Delete(UiPath);
				}
				catch
				{
				}
				string[] array2 = array;
				for (int i = 0; i < array2.Length; i++)
				{
					string text = array2[i].Trim();
					if (text.Length > 0 && !text.StartsWith("#"))
					{
						UiCmds.Add(text);
					}
				}
				if (UiCmds.Count > 0)
				{
					UiAppend("收到命令 " + UiCmds.Count + " 条");
				}
				UiNext = DateTime.UtcNow.AddMilliseconds(300.0);
			}
			if (UiCmds.Count != 0 && !(DateTime.UtcNow < UiNext))
			{
				string raw = UiCmds[0];
				UiCmds.RemoveAt(0);
				UiNext = DateTime.UtcNow.AddMilliseconds(350.0);
				UiExec(raw);
			}
		}
		catch (Exception ex)
		{
			UiAppend("poll fail " + ex.Message);
		}
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out PTS p);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);




	private static void PollMouseLearn()
	{
		if (!File.Exists(Path.Combine(OutDir, "learn.on")))
		{
			PrevDown = false;
			return;
		}
		try
		{
			if (GameWnd == IntPtr.Zero)
			{
				GameWnd = FindGameWindow();
				if (GameWnd == IntPtr.Zero)
				{
					return;
				}
			}
			if (!GetClientRect(GameWnd, out var r))
			{
				return;
			}
			int num = r.Right - r.Left;
			int num2 = r.Bottom - r.Top;
			if (num <= 0 || num2 <= 0 || !GetCursorPos(out var p))
			{
				return;
			}
			bool flag = (GetAsyncKeyState(1) & 0x8001) != 0;
			if (flag && !PrevDown)
			{
				POINT p2 = new POINT
				{
					X = 0,
					Y = 0
				};
				ClientToScreen(GameWnd, ref p2);
				int num3 = p.X - p2.X;
				int num4 = p.Y - p2.Y;
				if (num3 >= 0 && num4 >= 0 && num3 < num && num4 < num2)
				{
					double num5 = (double)num3 / (double)num;
					double num6 = (double)num4 / (double)num2;
					string text = "[" + DateTime.Now.ToString("HH:mm:ss") + "] (" + num3 + "," + num4 + ") = " + num5.ToString("F4") + "," + num6.ToString("F4");
					File.AppendAllText(Path.Combine(OutDir, "hotspots.raw.md"), text + Environment.NewLine, Utf8);
					Con("[学习] " + text);
					LearnBefore = string.Join(" | ", CollectTexts(12, chineseOnly: false));
					LearnAt = DateTime.UtcNow;
				}
			}
			PrevDown = flag;
		}
		catch
		{
		}
	}






	private static string FoodCn(nint food)
	{
		if (!Ok(food))
		{
			return "?";
		}
		StringBuilder stringBuilder = new StringBuilder();
		Add(stringBuilder, food, "_invertebrate", "虫");
		Add(stringBuilder, food, "_seed", "种");
		Add(stringBuilder, food, "_fruit", "果");
		Add(stringBuilder, food, "_fish", "鱼");
		Add(stringBuilder, food, "_rodent", "鼠");
		if (stringBuilder.Length != 0)
		{
			return stringBuilder.ToString().Trim();
		}
		return "?";
	}

	private static void Add(StringBuilder sb, nint o, string f, string label)
	{
		if (FieldOff(ObjClass(o), f, out var off))
		{
			int num = Obsc(o, off);
			if (num < 0)
			{
				num = I(o, off);
			}
			if (num >= 0)
			{
				sb.Append(num + label + " ");
			}
		}
	}

	// 轮次目标规则（1..34 核心目标；35+ 是对决模式的“对决标记”目标，暂不处理）
	// 短名只给"具体对象"（哪个栖息地/哪种巢型）,这里补一句"怎么算分"。
	private static readonly string[] GoalRule = new string[]
	{
		"",                                                        // 0 占位
		"该栖息地中的鸟数",                                        // 1
		"该栖息地中的鸟数",                                        // 2
		"该栖息地中的鸟数",                                        // 3
		"该栖息地所有鸟卡上的鸟蛋总数（同一张卡多个蛋都算）",       // 4
		"该栖息地所有鸟卡上的鸟蛋总数（同一张卡多个蛋都算）",       // 5
		"该栖息地所有鸟卡上的鸟蛋总数（同一张卡多个蛋都算）",       // 6
		"湿地/草原/森林各 1 个鸟蛋算 1 组,按组数计分",            // 7
		"该巢型且至少有 1 个蛋的鸟数（每只只算一次；星形巢任意）",  // 8
		"该巢型且至少有 1 个蛋的鸟数（每只只算一次；星形巢任意）",  // 9
		"该巢型且至少有 1 个蛋的鸟数（每只只算一次；星形巢任意）",  // 10
		"该巢型且至少有 1 个蛋的鸟数（每只只算一次；星形巢任意）",  // 11
		"该巢型鸟卡上的鸟蛋总数（同一张卡多个蛋都算；星形巢任意）", // 12
		"该巢型鸟卡上的鸟蛋总数（同一张卡多个蛋都算；星形巢任意）", // 13
		"该巢型鸟卡上的鸟蛋总数（同一张卡多个蛋都算；星形巢任意）", // 14
		"该巢型鸟卡上的鸟蛋总数（同一张卡多个蛋都算；星形巢任意）", // 15
		"打出的鸟卡总数",                                          // 16
		"个人供应堆里的食物标记数",                                // 17
		"打出的鸟卡中分值大于 4 分的张数",                          // 18
		"单一栖息地中鸟数最多的那一行",                            // 19
		"打出的棕色（激活时）能力鸟数",                            // 20
		"下方塞有至少 1 张卡的鸟数",                               // 21
		"三个卡槽全被覆盖的纵列数",                                // 22
		"打出的鸟卡中没有鸟蛋的鸟数",                              // 23
		"手牌中的鸟卡数",                                          // 24
		"打出的鸟卡食物费用总数（多选一只算 1 个）",               // 25
		"无能力或只有“打出时”能力的鸟数",                          // 26
		"鸟卡食物费用里的虫子数（多选一只算 1 个）",               // 27
		"鸟卡食物费用里的鼠+鱼总数（多选一只算 1 个）",            // 28
		"鸟卡食物费用里的果+麦总数（多选一只算 1 个）",            // 29
		"无目标: 本轮不计分,后续每轮多 1 个回合",                  // 30
		"鸟喙朝左的鸟数（朝前/朝上不算）",                          // 31
		"鸟喙朝右的鸟数（朝前/朝上不算）",                          // 32
		"在“打出鸟卡”行动上的行动方块数",                          // 33
		"打出的鸟卡中分值 ≤3 分的张数",                             // 34
	};

	private static string GoalRuleSuffix(nint gs, int idx)
	{
		string r = GoalRuleOf(gs, idx);
		return string.IsNullOrEmpty(r) ? "" : "（" + r + "）";
	}

	private static string GoalRuleOf(nint gs, int idx)
	{
		try
		{
			nint gb = FP(gs, "GoalBoardState");
			if (!Ok(gb)) return "";
			List<nint> list = Objs(FP(gb, "Goals"));
			if (idx < 0 || idx >= list.Count) return "";
			int key = FI(list[idx], "_gn");
			return (key >= 1 && key < GoalRule.Length) ? GoalRule[key] : "";
		}
		catch { return ""; }
	}

	private static string GoalName(nint gs, int idx)
	{
		nint num = FP(gs, "GoalBoardState");
		if (!Ok(num))
		{
			return "-";
		}
		List<nint> list = Objs(FP(num, "Goals"));
		if (idx >= list.Count)
		{
			return "-";
		}
		int key = FI(list[idx], "_gn");
		string text = (GoalEn.TryGetValue(key, out var value) ? value : ("goal#" + key));
		string baseKey = text;
		int us = baseKey.LastIndexOf('_');
		if (us > 0)
		{
			string tail = baseKey.Substring(us + 1);
			int n2;
			if (int.TryParse(tail, out n2)) baseKey = baseKey.Substring(0, us);
		}
		if (GoalZhShort.TryGetValue(baseKey, out var zhShort)) return zhShort;
		if (!GoalZhMap.TryGetValue(text, out var value2) && !GoalZhMap.TryGetValue(baseKey, out value2))
		{
			return baseKey;
		}
		return value2;
	}

	private static void Trace(nint gs, List<nint> plist)
	{
		try
		{
			int num = FI(gs, "RoundsCounter") + 1;
			int num2 = FI(gs, "MovesCounter");
			int num3 = FI(gs, "TurnNumber");
			int num4 = FI(gs, "TurnType");
			nint num5 = (Ok(DriverInst) ? FP(DriverInst, "_currentPlayer") : IntPtr.Zero);
			int num6 = (Ok(num5) ? FI(num5, "Color") : (-999));
			nint num7 = (Ok(DriverInst) ? FP(DriverInst, "_currentPlayerController") : IntPtr.Zero);
			string text = "-";
			if (Ok(num7))
			{
				nint num8 = ObjClass(num7);
				if (num8 != IntPtr.Zero)
				{
					text = SafeClassName(num8) ?? "?";
				}
			}
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("### 动作 " + num2 + " · 第 " + num + " 轮 · 回合号 " + num3 + " · TurnType " + num4);
			stringBuilder.AppendLine("- 当前玩家: 颜色" + num6 + " 控制器 " + text);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("| 颜色 | ps | 令牌 | 分 | 森林 | 草原 | 湿地 | 蛋 | 手牌 | 奖励 | 食物 |");
			stringBuilder.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
			for (int i = 0; i < plist.Count; i++)
			{
				nint obj = plist[i];
				int num9 = FI(obj, "Color");
				int num10 = FI(obj, "_ps");
				int num11 = FI(obj, "TokensLeft");
				int num12 = FI(obj, "_ms");
				int num13 = 0;
				string[] array = new string[3] { "_hf", "_hg", "_hw" };
				int[] array2 = new int[3];
				for (int j = 0; j < 3; j++)
				{
					nint num14 = FP(obj, array[j]);
					List<nint> list = ((num14 == IntPtr.Zero) ? new List<nint>() : Objs(FP(num14, "Birds")));
					array2[j] = list.Count;
					foreach (nint item2 in list)
					{
						int num15 = ObscF(item2, "eggs");
						if (num15 > 0)
						{
							num13 += num15;
						}
					}
				}
				StringBuilder stringBuilder2 = new StringBuilder();
				nint num16 = ObjClass(obj);
				if (num16 != IntPtr.Zero)
				{
					nint iter = IntPtr.Zero;
					int num17 = 0;
					while (num17++ < 40)
					{
						nint num18 = il2cpp_class_get_fields(num16, ref iter);
						if (num18 == IntPtr.Zero)
						{
							break;
						}
						if ((il2cpp_field_get_flags(num18) & 0x10) == 0 && (Str(il2cpp_type_get_name(il2cpp_field_get_type(num18))) ?? "").StartsWith("System.Collections.Generic.List`1[System.Int32]"))
						{
							string text2 = Str(il2cpp_field_get_name(num18));
							int off = il2cpp_field_get_offset(num18);
							int item = ListParts(P(obj, off)).count;
							if (item > 0)
							{
								stringBuilder2.Append(text2 + ":" + item + " ");
							}
						}
					}
				}
				int[] array3 = Ints(FP(obj, "BirdCards"));
				int[] array4 = Ints(FP(obj, "BonusCards"));
				stringBuilder.AppendLine("| c" + num9 + ((num9 == MyColor) ? "*" : "") + " | " + num10 + " | " + num11 + " | " + num12 + " | " + array2[0] + " | " + array2[1] + " | " + array2[2] + " | " + num13 + " | " + array3.Length + " | " + array4.Length + " | " + FoodCn(FP(obj, "_pf")) + " | " + stringBuilder2?.ToString() + " |");
			}
			stringBuilder.AppendLine();
			Con(stringBuilder.ToString().TrimEnd());
			Log("trace moves=" + num2);
		}
		catch (Exception ex)
		{
			Log("trace fail " + ex.Message);
		}
	}


	private static void InfoDump(nint gs, List<nint> plist)
	{
		try
		{
			if (plist.Count == 0)
			{
				ActLog("信息读取", "无玩家列表");
				return;
			}
			nint obj = plist[0];
			foreach (nint item in plist)
			{
				if (FI(item, "Color") == MyColor)
				{
					obj = item;
					break;
				}
			}
			int num = FI(obj, "Color");
			int[] array = Ints(FP(obj, "BirdCards"));
			int[] array2 = Ints(FP(obj, "BonusCards"));
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("玩家颜色 " + num + "；回合 " + FI(gs, "TurnType") + "；动作 " + FI(gs, "MovesCounter") + "；轮次 " + (FI(gs, "RoundsCounter") + 1));
			stringBuilder.Append("；食物 " + FoodCn(FP(obj, "_pf")));
			stringBuilder.Append("；手牌 " + array.Length + " 张");
			int[] array3 = array;
			for (int i = 0; i < array3.Length; i++)
			{
				int id = array3[i];
				stringBuilder.Append(" [" + id + "]" + BirdZh(id));
			}
			stringBuilder.Append("；奖励卡 " + array2.Length + " 张");
			array3 = array2;
			for (int j = 0; j < array3.Length; j++)
			{
				int id2 = array3[j];
				stringBuilder.Append(" [" + id2 + "]" + BonusZh(id2));
			}
			ActLog("信息读取（手牌/奖励卡）", stringBuilder.ToString());
			StringBuilder stringBuilder2 = new StringBuilder();
			string[] array4 = new string[3] { "_hf", "_hg", "_hw" };
			foreach (string text in array4)
			{
				nint num2 = FP(obj, text);
				if (num2 == IntPtr.Zero)
				{
					continue;
				}
				List<nint> list = Objs(FP(num2, "Birds"));
				stringBuilder2.Append(text + ":" + list.Count + "只 ");
				foreach (nint item2 in list)
				{
					stringBuilder2.Append(BirdZh(FI(item2, "id")) + "(蛋" + ObscF(item2, "eggs") + ") ");
				}
			}
			ActLog("信息读取（栖息地）", stringBuilder2.ToString());
		}
		catch (Exception ex)
		{
			ActLog("信息读取", "失败 " + ex.Message);
		}
	}


	// ===== 栖息地槽位表（与 habitats_base.json / habitats_oe.json 同步）=====
	// [habitat][col-1] ; col 6 = 末位资源槽
	private static readonly int[][] BaseCostBase = {
		new int[] { 0, 1, 1, 2, 2, -1 },   // forest
		new int[] { 0, 1, 1, 2, 2, -1 },   // grass
		new int[] { 0, 1, 1, 2, 2, -1 }    // wetland
	};
	private static readonly int[][] BaseAmtBase = {
		new int[] { 1, 1, 2, 2, 3, 3 },
		new int[] { 2, 2, 3, 3, 4, 4 },
		new int[] { 1, 1, 2, 2, 3, 3 }
	};
	private static readonly int[][] BaseAmtOE = {
		new int[] { 1, 2, 2, 2, 3, 4 },
		new int[] { 1, 2, 2, 2, 3, 4 },
		new int[] { 1, 2, 2, 2, 3, 4 }
	};
	// 交换能力：0=无 1=卡换食 2=食换蛋 3=蛋换卡 4=卡/食换蛋 5=蛋/蜜换卡
	private static readonly int[][] SwapBase = {
		new int[] { 0, 1, 0, 1, 0, 1 },   // forest: c2/c4/c6 = 1卡换1食
		new int[] { 0, 2, 0, 2, 0, 2 },   // grass : c2/c4/c6 = 1食换1蛋
		new int[] { 0, 3, 0, 3, 0, 3 }    // wetland: c2/c4/c6 = 1蛋换1卡
	};
	private static readonly int[][] SwapOE = {
		new int[] { 0, 1, 1, 1, 1, 0 },   // forest: c2..c5
		new int[] { 4, 0, 4, 4, 4, 0 },   // grass: c1/c3/c4(x2)/c5
		new int[] { 5, 0, 5, 5, 5, 5 }    // wetland: c1/c3/c4/c5/c6
	};
	// 交换次数（默认 1；OE 草原 c4 可用两次）
	private static readonly int[][] SwapCountBase = {
		new int[] { 0, 1, 1, 1, 1, 1 },
		new int[] { 0, 1, 1, 1, 1, 1 },
		new int[] { 0, 1, 1, 1, 1, 1 }
	};
	private static readonly int[][] SwapCountOE = {
		new int[] { 0, 1, 1, 1, 1, 0 },
		new int[] { 1, 1, 1, 2, 1, 0 },   // grass c4 = 2 次
		new int[] { 1, 1, 1, 1, 1, 1 }
	};
	// 刷新能力（OE）：非 0 表示该列可用 1 食换刷新
	private static readonly bool[][] RefreshOE = {
		new bool[] { false, true, false, true, false, false },   // forest  c2/c4
		new bool[] { false, false, false, false, false, false }, // grass   无
		new bool[] { false, true, false, true, false, false }    // wetland c2/c4
	};
	private static string SwapText(int code)
	{
		switch (code)
		{
			case 1: return "1卡换1食";
			case 2: return "1食换1蛋";
			case 3: return "1蛋换1卡";
			case 4: return "1卡/1食换1蛋";
			case 5: return "1蛋/1蜜换1卡";
			default: return "";
		}
	}
	private static bool HasOceania()
	{
		try
		{
			int mask = ReadActiveDlcMask();
			return (mask & 0x10) != 0;   // OE = bit 4
		}
		catch { return false; }
	}
	private static int ReadActiveDlcMask()
	{
		nint buf = Marshal.AllocHGlobal(8);
		try
		{
			var starts = new List<nint>();
			nint gs = ClassAny("", "GameStateDriver");
			if (gs != 0) starts.Add(gs);
			foreach (nint s in starts)
			{
				nint cur = s;
				for (int depth = 0; depth < 6 && cur != 0; depth++)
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
						try { il2cpp_field_static_get_value(fld, buf); return Marshal.ReadInt32(buf); } catch { }
					}
					cur = il2cpp_class_get_parent(cur);
				}
			}
		}
		finally { Marshal.FreeHGlobal(buf); }
		return -1;
	}
	// 读三行花蜜花费（仅 OE）：返回 int[3]，失败返回 null
	internal static int[] ReadSpentNectarPub() { try { return ReadSpentNectar() ?? new int[3]; } catch { return new int[3]; } }

	private static int[] ReadSpentNectar()
	{
		try
		{
			nint cls = ClassAny("", "SpentNectarIconsUI");
			if (cls == 0) return null;
			nint ui = 0;
			foreach (nint o in FindAllOf(cls))
			{
				if (!Ok(o) || !InHier(o)) continue;
				nint go = getGoOf(o);
				string gn = SafeName(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0), go) ?? "";
				if (gn == "HabitatsGUI_HUD") { ui = o; break; }
				if (!Ok(ui)) ui = o;
			}
			if (!Ok(ui)) return null;
			string[] fields = { "forestSpentNectar", "grasslandSpentNectar", "wetlandSpentNectar" };
			var res = new int[3];
			for (int i = 0; i < 3; i++)
			{
				int off;
				if (!FieldOff(RP(ui), fields[i], out off)) continue;
				nint icon = P(ui, off);
				if (!Ok(icon)) continue;
				int voff;
				if (!FieldOff(RP(icon), "value", out voff)) continue;
				nint valProp = P(icon, voff);
				if (!Ok(valProp)) continue;
				int soff;
				if (!FieldOff(RP(valProp), "_value", out soff)) continue;
				string s = Str(P(valProp, soff)) ?? "";
				int v;
				res[i] = int.TryParse(s, out v) ? v : 0;
			}
			return res;
		}
		catch { return null; }
	}

	// 【TODO 待删 · wait_turn 完成后处理】
	// 本方法输出的 [全局]/[我方]/[栖息地]/[对手] 与 wait_turn 轮到我方时返回的内容重复。
	// 计划：get_state 改为只返回「界面信息」，本方法整段删除。删除前不要再往这里加新内容。
	private static string RenderMine(nint gs, nint me, List<nint> plist)
	{
		var sb = new StringBuilder();
		int round = FI(gs, "RoundsCounter") + 1;
		int perRound = Math.Max(1, 9 - round);
		int tokens = FI(me, "TokensLeft");
		int act = ((tokens >= 0 && tokens <= perRound) ? (perRound - tokens + 1) : -1);
		int score = FI(me, "_ms");
		bool hasOE = HasOceania();
		// ---- 全局 ----
		// 【修正】目标必须按当前轮次索引取，而不是固定 0/1
		sb.AppendLine("[全局] R" + round + "/4 动作" + (act < 0 ? "?" : act.ToString()) + "/" + perRound + " 分" + score
			+ " | 本轮目标:R" + round + "=" + GoalName(gs, Math.Max(0, round - 1)) + GoalRuleSuffix(gs, Math.Max(0, round - 1))
			+ (round < 4 ? " | 下轮:R" + (round + 1) + "=" + GoalName(gs, round) + GoalRuleSuffix(gs, round) : "（最后一轮）"));
		// 只读投食器计数；不再扫描 DiceUI（能力窗口弹出时 DiceUI 可能在销毁/重建，遍历 Renderer 会 AV 崩溃）
		sb.AppendLine("  投食器:" + FoodCn5(FieldObj(gs, "BirdFeederState")));

		// ---- 我方 ----
		int[] hand = Ints(FP(me, "BirdCards"));
		if (hand.Length == 0 && HandCache.TryGetValue(MyColor, out var hc)) hand = hc;
		int[] bons = Ints(FP(me, "BonusCards"));
		sb.AppendLine("[我方] " + (MyColor + 1) + "号 | 剩余动作" + tokens + " | 蛋" + EggsOnBoard(me));
		sb.AppendLine("  食:" + FoodCn5(FieldObj(me, "_pf")));
		sb.AppendLine("  手" + hand.Length + "[" + IdsBird(hand) + "]");
		sb.AppendLine("  奖励" + bons.Length + "[" + IdsBonus(bons) + "]");
		// ---- 栖息地 ----
		sb.AppendLine("[栖息地]" + (hasOE ? "（大洋洲）" : ""));
		string[] tracks = { "_hf", "_hg", "_hw" };
		string[] names = { "森林", "草原", "湿地" };
		string[] keys = { "forest", "grass", "wetland" };
		int[] spentNectar = hasOE ? ReadSpentNectar() : null;
		for (int i = 0; i < 3; i++)
		{
			nint t = FieldObj(me, tracks[i]);
			var birds = Ok(t) ? Objs(FP(t, "Birds")) : new List<nint>();
			int nextCol = birds.Count + 1;
			int[] amtRow = hasOE ? BaseAmtOE[i] : BaseAmtBase[i];
			int[] swapRow = hasOE ? SwapOE[i] : SwapBase[i];
			// 行动威力 = 下一个要放的位置（0 鸟=第1列，1 鸟=第2列，5 鸟=第6列资源槽）
			int curCol = Math.Max(1, Math.Min(6, birds.Count + 1));
			int baseAmt = amtRow[Math.Min(5, curCol - 1)];
			string[] resUnit = { "食", "蛋", "卡" };
			sb.Append("  " + names[i] + " 鸟" + birds.Count + "/5 基础资源获取量: " + baseAmt + resUnit[i]);
			// 下一格能否再放
			if (nextCol <= 6)
			{
				int cost = BaseCostBase[i][Math.Min(5, nextCol - 1)];
				if (cost >= 0) sb.Append(" 可放c" + nextCol + "(付" + cost + "蛋)");
				else sb.Append(" 末位资源槽");
			}
			if (hasOE && spentNectar != null && spentNectar[i] > 0) sb.Append(" [已花费花蜜:" + spentNectar[i] + "]");
			// 当前列的能力
			int swapCode = swapRow[Math.Min(5, curCol - 1)];
			int swapN = (hasOE ? SwapCountOE : SwapCountBase)[i][Math.Min(5, curCol - 1)];
			var caps = new List<string>();
			if (swapCode != 0) caps.Add(SwapText(swapCode) + (swapN > 1 ? "×" + swapN : ""));
			if (hasOE && RefreshOE[i][Math.Min(5, curCol - 1)]) caps.Add("1食换刷新");
			if (caps.Count > 0) sb.Append(" | " + string.Join(" · ", caps));
			sb.AppendLine();
			// 按槽位输出（空槽标 —）：这样「鸟搬走了但槽没补」能一眼看出来，
			{
				nint lstB = Ok(t) ? FP(t, "Birds") : 0;
				int rawN = Ok(lstB) ? I(lstB, 12) : 0;
				nint ritems = Ok(lstB) ? P(lstB, 8) : 0;
				var bl2 = new StringBuilder("   ");
				if (rawN <= 0) bl2.Append("[0]—");
				else
				{
					for (int si = 0; si < rawN && si < 8; si++)
					{
						nint b = Ok(ritems) ? (nint)Marshal.ReadInt32((nint)(ritems.ToInt32() + 16 + si * 4)) : 0;
						bl2.Append(" [").Append(si).Append("]");
						if (!Ok(b) || !Ok(RP(b))) { bl2.Append("—"); continue; }
						int bid2 = BirdId(b);
						bl2.Append(bid2 > 0 ? (BirdZh(bid2) + "_" + bid2 + "(蛋" + ObscF(b, "eggs") + ")") : "—");
					}
				}
				sb.AppendLine(bl2.ToString());
			}
		}
		// ---- 对手 ----
		var opp = new StringBuilder();
		foreach (nint pl in plist)
		{
			int c = FI(pl, "Color");
			if (c == MyColor) continue;
			opp.Append("  " + (c + 1) + "号 " + FI(pl, "_ms") + "分 鸟" + OnBoard(pl) + " 蛋" + EggsOnBoard(pl) + Environment.NewLine);
		}
		if (opp.Length > 0) sb.Append("[对手]").AppendLine().Append(opp.ToString().TrimEnd());

		// ---- 【可做】暂时注释：动作还没全部验证，后续统一修改 ----
		// var acts = new List<string>();
		// if (hand.Length > 0) acts.Add("出牌");                     // 没手牌就不能出牌
		// acts.Add("取食");                                         // 取食总可做（只要投食器有骰子）
		// int freeSlots = 0;
		// foreach (string tk in tracks) { nint t = FieldObj(me, tk); if (!Ok(t)) continue;
		// foreach (nint b in Objs(FP(t, "Birds"))) { var rec = GetCard(BirdId(b)); if (ObscF(b, "eggs") < rec.Eggs) freeSlots++; } }
		// if (freeSlots > 0) acts.Add("下蛋");                      // 有空蛋槽才能下蛋
		// acts.Add("抽牌");                                         // 抽牌总可做（牌堆非空时）
		// sb.Append("可做: " + string.Join(" / ", acts));

		return sb.ToString();
	}

	// 基础游戏 5 类食物（不含花蜜）

	// 投食器骰子明细（读 DiceUI HUD，含双面）。所有对象访问都做有效性检查，避免 AV
	private static string FeederDiceText()
	{
		try
		{
			nint cls = ClassAny("", "DiceUI");
			if (cls == 0) return "?";
			string[] faceNames = { "虫", "麦", "果", "鱼", "鼠", "虫|麦", "蜜|果", "蜜|麦" };
			int[] faceOffs = { 16, 20, 24, 28, 32, 36, 40, 44 };
			var cnt = new Dictionary<string, int>();
			var order = new List<string>();
			int total = 0;
			foreach (nint o in FindAllOf(cls))
			{
				try
				{
					if (!Ok(o) || !Ok(RP(o)) || !InHier(o)) continue;
					int aoff;
					if (FieldOffDeep(o, "_isActive", out aoff) && I(o, aoff) == 0) continue;
					int roff;
					if (!FieldOffDeep(o, "Renderer", out roff)) continue;
					nint rend = P(o, roff);
					if (!Ok(rend) || !Ok(RP(rend))) continue;
					nint gs = il2cpp_class_get_method_from_name(RP(rend), "get_sprite", 0);
					if (gs == 0) continue;
					nint spr = il2cpp_runtime_invoke(gs, rend, null, out nint eg);
					if (!Ok(spr)) continue;
					total++;
					string face = null;
					for (int k = 0; k < faceOffs.Length; k++)
					{
						nint cand = P(o, faceOffs[k]);
						if (Ok(cand) && cand == spr) { face = faceNames[k]; break; }
					}
					if (face == null) face = "?";
					if (!cnt.ContainsKey(face)) { cnt[face] = 0; order.Add(face); }
					cnt[face]++;
				}
				catch { }
			}
			if (total == 0) return "空";
			var sb = new StringBuilder();
			foreach (string k in order) sb.Append(k).Append(cnt[k]).Append(' ');
			return sb.ToString().Trim();
		}
		catch { return "?"; }
	}

	private static string FoodCn5(nint holder)
	{
		if (!Ok(holder)) return "?";
		string[] fld = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
		string[] zh = { "虫", "麦", "果", "鱼", "鼠", "蜜" };
		var sb = new StringBuilder();
		for (int i = 0; i < fld.Length; i++)
		{
			int off;
			int v = 0;
			if (FieldOff(RP(holder), fld[i], out off))
			{
				v = I(holder, off) ^ I(holder, off + 4);
				if (v < 0 || v > 30) v = I(holder, off + 12);
			}
			if (i > 0) sb.Append(' ');
			sb.Append(v).Append(zh[i]);
		}
		return sb.ToString();
	}

	private static string IdsBird(int[] ids)
	{
		var sb = new StringBuilder();
		for (int i = 0; i < ids.Length; i++) { if (i > 0) sb.Append(','); sb.Append(BirdZh(ids[i])).Append('_').Append(ids[i]); }
		return sb.ToString();
	}

	private static string IdsBonus(int[] ids)
	{
		var sb = new StringBuilder();
		for (int i = 0; i < ids.Length; i++) { if (i > 0) sb.Append(','); sb.Append(BonusZh(ids[i])).Append('_').Append(ids[i]); }
		return sb.ToString();
	}

	private static int EggsOnBoard(nint pl)
	{
		int n = 0;
		foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
		{
			nint t = FieldObj(pl, tk);
			if (!Ok(t)) continue;
			foreach (nint b in Objs(FP(t, "Birds"))) n += ObscF(b, "eggs");
		}
		return n;
	}



	private static string RenderInterjection(nint gs, nint me, int turnType)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = (TurnType.TryGetValue(turnType, out var value) ? value : ("type" + turnType));
		string text2 = (TurnTypeZh.TryGetValue(text, out var value2) ? value2 : CnTurnType(text));
		stringBuilder.AppendLine("[能力窗口]" + text2);
		stringBuilder.AppendLine(" 投食器: " + FoodCn(FP(gs, "BirdFeederState")));
		stringBuilder.AppendLine(" 我现有: " + FoodCn(FP(me, "_pf")));
		List<string> list = new List<string>();
		bool num = text.Contains("Food") || text.Contains("Dice");
		bool flag = text.Contains("Egg");
		bool flag2 = text.Contains("Card") || text.Contains("Draw") || text.Contains("Draft");
		bool flag3 = text.Contains("Tuck");
		if (num)
		{
			List<string> list2 = new List<string>();
			AddPick(list2, FP(gs, "BirdFeederState"), "_invertebrate", "虫");
			AddPick(list2, FP(gs, "BirdFeederState"), "_seed", "种");
			AddPick(list2, FP(gs, "BirdFeederState"), "_fruit", "果");
			AddPick(list2, FP(gs, "BirdFeederState"), "_fish", "鱼");
			AddPick(list2, FP(gs, "BirdFeederState"), "_rodent", "鼠");
			if (list2.Count > 0)
			{
				list.Add("拿[" + string.Join("/", list2) + "]");
			}
			else
			{
				list.Add("供应堆拿[虫/种/果/鱼/鼠]");
			}
		}
		if (flag)
		{
			int num2 = 0;
			string[] array = new string[3] { "_hf", "_hg", "_hw" };
			foreach (string name in array)
			{
				nint num3 = FP(me, name);
				if (num3 == IntPtr.Zero)
				{
					continue;
				}
				foreach (nint item in Objs(FP(num3, "Birds")))
				{
					int id = FI(item, "id");
					int num4 = ObscF(item, "eggs");
					list.Add(BirdZh(id) + "(现" + num4 + "蛋)");
					if (++num2 > 5)
					{
						break;
					}
				}
				if (num2 > 5)
				{
					break;
				}
			}
		}
		if (flag2)
		{
			list.Add("从展示牌选");
			list.Add("从牌堆抽");
		}
		if (flag3)
		{
			list.Add("塞牌");
		}
		if (list.Count == 0)
		{
			list.Add("按界面提示选择");
		}
		list.Add("跳过");
		stringBuilder.Append("目前可做: " + string.Join(" / ", list));
		List<string> list3 = CollectTexts(6, chineseOnly: true);
		if (list3.Count > 0)
		{
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("界面文字: " + string.Join(" | ", list3));
		}
		return stringBuilder.ToString();
	}


	private static void AddPick(List<string> into, nint food, string field, string label)
	{
		if (Ok(food) && FieldOff(ObjClass(food), field, out var off))
		{
			int num = Obsc(food, off);
			if (num < 0)
			{
				num = I(food, off);
			}
			if (num > 0)
			{
				into.Add(label);
			}
		}
	}






	private static (float x, float y, int depth) TextPos(nint comp)
	{
		try
		{
			if (!FieldOff(C_Tmp, "m_RectTransform", out var off))
			{
				return (x: 0f, y: 0f, depth: -1);
			}
			nint num = P(comp, off);
			if (!Ok(num))
			{
				return (x: 0f, y: 0f, depth: -2);
			}
			float num2 = 0f;
			float num3 = 0f;
			int i = 0;
			nint num4 = num;
			nint cTrans = ClassAny("UnityEngine", "Transform");
			bool flag = FieldOff(cTrans, "m_LocalPosition", out var off2);
			bool flag2 = FieldOff(cTrans, "m_Father", out var off3);
			for (; (Ok(num4) && i < 12) & flag; i++)
			{
				num2 += BitConverter.ToSingle(ReadBytes4(num4, off2), 0);
				num3 += BitConverter.ToSingle(ReadBytes4(num4, off2 + 4), 0);
				if (!flag2)
				{
					break;
				}
				num4 = P(num4, off3);
			}
			return (x: num2, y: num3, depth: i);
		}
		catch
		{
			return (x: 0f, y: 0f, depth: -3);
		}
	}

	private static byte[] ReadBytes4(nint o, int off)
	{
		byte[] array = new byte[4];
		nint self = Self;
		nint num = o;
		ReadProcessMemory(self, ((IntPtr)num).ToInt32() + off, array, 4, out var _);
		return array;
	}












	private static (float cx, float cy, bool ok) ReadCorners(nint comp)
	{
		try
		{
			if (!FieldOff(C_Tmp, "m_RectTransformCorners", out var off))
			{
				return (cx: 0f, cy: 0f, ok: false);
			}
			nint num = P(comp, off);
			if (!Ok(num))
			{
				return (cx: 0f, cy: 0f, ok: false);
			}
			if (I(num, 12) < 4)
			{
				return (cx: 0f, cy: 0f, ok: false);
			}
			float num2 = float.MaxValue;
			float num3 = float.MaxValue;
			float num4 = float.MinValue;
			float num5 = float.MinValue;
			int num6 = 0;
			for (int i = 0; i < 4; i++)
			{
				nint num7 = num;
				nint addr = ((IntPtr)num7).ToInt32() + 16 + i * 12;
				byte[] array = new byte[12];
				if (!ReadProcessMemory(Self, addr, array, 12, out var read))
				{
					continue;
				}
				num7 = read;
				if (((IntPtr)num7).ToInt64() == 12)
				{
					float num8 = BitConverter.ToSingle(array, 0);
					float num9 = BitConverter.ToSingle(array, 4);
					if (num8 < num2)
					{
						num2 = num8;
					}
					if (num8 > num4)
					{
						num4 = num8;
					}
					if (num9 < num3)
					{
						num3 = num9;
					}
					if (num9 > num5)
					{
						num5 = num9;
					}
					num6++;
				}
			}
			if (num6 < 4)
			{
				return (cx: 0f, cy: 0f, ok: false);
			}
			float num10 = num4 - num2;
			float num11 = num5 - num3;
			if (num10 > 4000f || num11 > 4000f)
			{
				return (cx: 0f, cy: 0f, ok: false);
			}
			return (cx: (num2 + num4) / 2f, cy: (num3 + num5) / 2f, ok: true);
		}
		catch
		{
			return (cx: 0f, cy: 0f, ok: false);
		}
	}


	private static List<string> CollectTexts(int max, bool chineseOnly)
	{
		List<string> list = new List<string>();
		try
		{
			if (C_Tmp == IntPtr.Zero)
			{
				C_Tmp = ClassAny("TMPro", "TextMeshProUGUI");
			}
			if (C_Tmp == IntPtr.Zero)
			{
				return list;
			}
			nint c_Tmp = C_Tmp;
			int num = ((IntPtr)c_Tmp).ToInt32();
			if (!FieldOff(C_Tmp, "m_text", out var off))
			{
				return list;
			}
			long num2 = 0L;
			byte[] array = new byte[262144];
			while (num2 < 2147418112 && list.Count < max)
			{
				MBI info = default;
				if (VirtualQuery((nint)num2, ref info, Marshal.SizeOf(typeof(MBI))) == 0)
				{
					break;
				}
				c_Tmp = info.BaseAddress;
				long num3 = ((IntPtr)c_Tmp).ToInt64();
				long num4 = info.RegionSize;
				if (num4 <= 0)
				{
					break;
				}
				uint num5 = info.Protect & 0xFF;
				bool flag = num5 == 2 || num5 == 4 || num5 == 8 || num5 == 32 || num5 == 64 || num5 == 128;
				if (((info.State == 4096) & flag) && info.Type == 131072 && num4 >= 4096 && num4 <= 629145600)
				{
					for (long num6 = 0L; num6 < num4; num6 += array.Length)
					{
						int num7 = (int)Math.Min(array.Length, num4 - num6);
						if (!ReadProcessMemory(Self, (nint)(num3 + num6), array, num7, out var read))
						{
							break;
						}
						c_Tmp = read;
						int num8 = (int)((IntPtr)c_Tmp).ToInt64();
						for (int i = 0; i + 4 <= num8; i += 4)
						{
							if (array[i] != num % 256 || array[i + 1] != (num >> 8) % 256 || array[i + 2] != (num >> 16) % 256 || array[i + 3] != (num >> 24) % 256)
							{
								continue;
							}
							nint num9 = (nint)(num3 + num6 + i);
							if (RP(num9) != C_Tmp)
							{
								continue;
							}
							string text = S(num9, off);
							if (!string.IsNullOrEmpty(text) && text.IndexOf('<') >= 0) text = StdPlain(text);   // 含图标的文本不丢弃：先转成文字
							if (!string.IsNullOrEmpty(text) && text.Length <= 120 && (!chineseOnly || HasCjk(text)))
							{
								if (!list.Contains(text))
								{
									list.Add(text);
								}
								if (list.Count >= max)
								{
									break;
								}
							}
						}
					}
				}
				num2 = num3 + num4;
			}
		}
		catch
		{
		}
		return list;
	}

	private static bool HasCjk(string s)
	{
		foreach (char c in s)
		{
			if (c >= '一' && c <= '鿿')
			{
				return true;
			}
		}
		return false;
	}



	private static int PanelFieldOff(nint cls, string contains)
	{
		nint num = cls;
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(num, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if ((CStr(il2cpp_field_get_name(num2)) ?? "").IndexOf(contains, StringComparison.Ordinal) >= 0)
				{
					return il2cpp_field_get_offset(num2);
				}
			}
			num = il2cpp_class_get_parent(num);
		}
		return -1;
	}

	private static nint PanelComp(int idx)
	{
		nint num = FindPanel(idx);
		if (!Ok(num))
		{
			return 0;
		}
		nint num2 = ClassAny("", "CustomGamePlayer_Panel");
		if (num2 == 0)
		{
			return 0;
		}
		nint num3 = il2cpp_type_get_object(il2cpp_class_get_type(num2));
		nint m = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponentsInChildren", 2);
		nint exc = 0;
		nint num4 = il2cpp_runtime_invoke(m, num, new nint[2]
		{
			num3,
			BoxInt(1)
		}, out exc);
		if (!Ok(num4) || I(num4, 12) == 0)
		{
			return 0;
		}
		return Marshal.ReadInt32(((IntPtr)num4).ToInt32() + 16);
	}



	private static string SpriteNameOfComp(nint comp)
	{
		if (!Ok(comp))
		{
			return null;
		}
		nint num = il2cpp_class_get_method_from_name(RP(comp), "get_sprite", 0);
		if (num == 0)
		{
			return null;
		}
		nint num2 = Invoke1(num, comp, 0);
		if (!Ok(num2))
		{
			return null;
		}
		nint num3 = il2cpp_class_get_method_from_name(RP(num2), "get_name", 0);
		if (num3 == 0)
		{
			return null;
		}
		nint num4 = Invoke1(num3, num2, 0);
		if (!Ok(num4))
		{
			return null;
		}
		return Str(num4);
	}

	private static nint CompOfField(nint obj, string fieldName)
	{
		if (!Ok(obj))
		{
			return 0;
		}
		nint num = RP(obj);
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(num, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if (!((CStr(il2cpp_field_get_name(num2)) ?? "") != fieldName))
				{
					return P(obj, il2cpp_field_get_offset(num2));
				}
			}
			num = il2cpp_class_get_parent(num);
		}
		return 0;
	}




	private static string PropString(nint obj, string fieldName)
	{
		if (!Ok(obj))
		{
			return null;
		}
		nint num = RP(obj);
		for (int i = 0; i < 4; i++)
		{
			if (!Ok(num))
			{
				break;
			}
			nint iter = 0;
			while (true)
			{
				nint num2 = il2cpp_class_get_fields(num, ref iter);
				if (num2 == 0)
				{
					break;
				}
				if (!((CStr(il2cpp_field_get_name(num2)) ?? "") != fieldName))
				{
					return Str(P(obj, il2cpp_field_get_offset(num2)));
				}
			}
			num = il2cpp_class_get_parent(num);
		}
		return null;
	}

	private static nint I2Mgr = 0, I2Get = 0;
	private static int I2Argc = 0;
	private static bool I2Tried = false;
	private static nint LangSourceData = 0;
	private static bool LangSourceTried = false;

	// 包含未激活对象的查找（FindObjectsOfType 会漏掉未激活的）
	private static nint[] FindAllOfAll(nint cls)
	{
		var list = new List<nint>();
		if (cls == 0) return list.ToArray();
		try
		{
			nint res = ClassAny("UnityEngine", "Resources");
			nint m = res != 0 ? il2cpp_class_get_method_from_name(res, "FindObjectsOfTypeAll", 1) : 0;
			if (m == 0) return list.ToArray();
			nint arr = InvokeStatic1(m, il2cpp_type_get_object(il2cpp_class_get_type(cls)));
			if (!Ok(arr)) return list.ToArray();
			int n = I(arr, 12);
			for (int i = 0; i < n; i++)
			{
				nint o = Marshal.ReadInt32(arr.ToInt32() + 16 + i * 4);
				if (Ok(o)) list.Add(o);
			}
		}
		catch { }
		return list.ToArray();
	}

	// 优先：从 LanguageSource 组件拿 LanguageSourceData（含未激活实例）
	private static nint GetLangSourceData()
	{
		if (LangSourceTried) return LangSourceData;
		LangSourceTried = true;
		// ① LanguageSource 组件
		nint cls = ClassAny("", "LanguageSource");
		if (cls != 0)
		{
			nint getSrc = il2cpp_class_get_method_from_name(cls, "get_SourceData", 0);
			if (getSrc != 0)
				foreach (nint o in FindAllOfAll(cls))
				{
					if (!Ok(o)) continue;
					try
					{
						nint sd = il2cpp_runtime_invoke(getSrc, o, null, out nint e0);
						if (e0 == 0 && Ok(sd)) { LangSourceData = sd; break; }
					}
					catch { }
				}
		}
		// ② LanguageSourceAsset（ScriptableObject）的 mSource
		if (!Ok(LangSourceData))
		{
			nint lsa = ClassAny("", "LanguageSourceAsset");
			if (lsa != 0)
				foreach (nint a in FindAllOfAll(lsa))
				{
					if (!Ok(a)) continue;
					try { nint sd = P(a, 12); if (Ok(sd)) { LangSourceData = sd; break; } } catch { }
				}
		}
		// ③ 任意类上的静态 LanguageSourceData 字段
		if (!Ok(LangSourceData)) LangSourceData = FindSourceDataStatic();
		Log("lsd: data=" + LangSourceData.ToString("X"));
		return LangSourceData;
	}

	private static nint FindSourceDataStatic()
	{
		try
		{
			EnsureImages();
			foreach (nint img in Images)
			{
				uint cnt = 0;
				try { cnt = il2cpp_image_get_class_count(img); } catch { continue; }
				for (uint i = 0; i < cnt; i++)
				{
					nint k = il2cpp_image_get_class(img, i);
					if (k == 0) continue;
					nint it = 0;
					while (true)
					{
						nint fld = il2cpp_class_get_fields(k, ref it);
						if (fld == 0) break;
						if ((il2cpp_field_get_flags(fld) & 0x10) == 0) continue;
						nint ft = il2cpp_field_get_type(fld);
						string tn = ft != 0 ? (CStr(il2cpp_type_get_name(ft)) ?? "") : "";
						if (tn.IndexOf("LanguageSourceData", StringComparison.Ordinal) < 0) continue;
						nint buf = Marshal.AllocHGlobal(8);
						try
						{
							il2cpp_field_static_get_value(fld, buf);
							nint v = Marshal.ReadInt32(buf);
							if (Ok(v))
							{
								Log("lsd static: " + (SafeClassName(k) ?? "?") + "." + (CStr(il2cpp_field_get_name(fld)) ?? "?"));
								return v;
							}
						}
						catch { }
						finally { Marshal.FreeHGlobal(buf); }
					}
				}
			}
		}
		catch { }
		return 0;
	}

	private static string TranslateViaSourceData(string term)
	{
		nint lsd = GetLangSourceData();
		if (!Ok(lsd)) return null;
		nint m = il2cpp_class_get_method_from_name(RP(lsd), "GetTranslation", 5);
		if (m == 0) return null;
		try
		{
			nint s = Str_Box(term);
			if (s == 0) return null;
			nint r = il2cpp_runtime_invoke(m, lsd, new nint[5] { s, 0, 0, BoxBool(false), BoxBool(false) }, out nint e);
			if (e != 0 || !Ok(r)) return null;
			string t = Str(r);
			if (string.IsNullOrEmpty(t) || t == term) return null;
			return t;
		}
		catch { return null; }
	}

	// 兜底：静态 LocalizationManager（本工程大概率没有，保留以防版本差异）
	private static void ResolveI2()
	{
		if (I2Tried) return;
		I2Tried = true;
		EnsureImages();
		int[] arities = new int[] { 7, 5, 3, 2, 1, 4, 6 };
		foreach (nint img in Images)
		{
			nint c = 0;
			try { c = il2cpp_class_from_name(img, "I2.Loc", "LocalizationManager"); } catch { }
			if (c == 0) continue;
			foreach (int a in arities)
			{
				nint m = il2cpp_class_get_method_from_name(c, "GetTranslation", a);
				if (m == 0) continue;
				I2Mgr = c; I2Get = m; I2Argc = a;
				break;
			}
			if (I2Get != 0) break;
		}
	}

	private static string Translate(string term)
	{
		if (string.IsNullOrEmpty(term)) return null;
		string r1 = TranslateViaSourceData(term);
		if (!string.IsNullOrEmpty(r1)) return r1;
		ResolveI2();
		if (I2Get == 0) return null;
		try
		{
			nint s = Str_Box(term);
			if (s == 0) return null;
			nint[] args;
			switch (I2Argc)
			{
				case 1: args = new nint[1] { s }; break;
				case 2: args = new nint[2] { s, BoxBool(true) }; break;
				case 3: args = new nint[3] { s, BoxBool(true), BoxInt(0) }; break;
				case 5: args = new nint[5] { s, 0, 0, BoxBool(false), BoxBool(false) }; break;
				case 7: args = new nint[7] { s, BoxBool(true), BoxInt(0), BoxBool(true), BoxBool(false), 0, 0 }; break;
				default: return null;
			}
			nint r = il2cpp_runtime_invoke(I2Get, 0, args, out nint exc);
			if (exc != 0 || !Ok(r)) return null;
			string t = Str(r);
			if (string.IsNullOrEmpty(t) || t == term) return null;
			return t;
		}
		catch { return null; }
	}

	private static nint Str_Box(string s)
	{
		if (s == null) return 0;
		try { return il2cpp_string_new(s); }
		catch { return 0; }
	}








	private static Dictionary<string, int> FoodSig(string food)
	{
		var d = new Dictionary<string, int>();
		if (string.IsNullOrEmpty(food)) return d;
		foreach (var part in food.Split('+'))
		{
			foreach (var t in part.Split('/'))
			{
				string tok = t.Trim();
				if (tok.Length == 0) continue;
				int n = 1;
				int xi = tok.LastIndexOf('x');
				if (xi > 0)
				{
					int pv;
					if (int.TryParse(tok.Substring(xi + 1), out pv)) { n = pv; tok = tok.Substring(0, xi); }
				}
				if (d.ContainsKey(tok)) d[tok] += n; else d[tok] = n;
			}
		}
		return d;
	}

	private static string SigStr(Dictionary<string, int> d)
	{
		var keys = new List<string>(d.Keys);
		keys.Sort(StringComparer.Ordinal);
		var parts = new List<string>();
		foreach (var k in keys) parts.Add(k + ":" + d[k]);
		return string.Join(",", parts);
	}

	private static int ParseWingspanText(List<string> texts)
	{
		foreach (var t in texts)
		{
			int p = t.IndexOf("wingspan_left", StringComparison.Ordinal);
			if (p < 0) continue;
			int gt = t.IndexOf('>', p);
			if (gt < 0) continue;
			int end = t.IndexOf("cm", gt, StringComparison.Ordinal);
			if (end < 0) continue;
			int v;
			if (int.TryParse(t.Substring(gt + 1, end - gt - 1).Trim(), out v)) return v;
		}
		return -1;
	}



	private static string NestZhFromSprite(string spr)
	{
		if (string.IsNullOrEmpty(spr)) return "";
		string t = spr.Replace("IconNest", "").Trim();
		switch (t)
		{
			case "Ground": return "地面";
			case "Bowl": return "碗状";
			case "Platform": return "平台";
			case "Cavity": return "树洞";
			case "Joker": return "任意";
			default: return t;
		}
	}



	private static nint BoxDouble(double d)
	{
		nint cls = ClassAny("System", "Double");
		nint o = il2cpp_object_new(cls);
		Marshal.WriteInt64(o.ToInt32() + 8, BitConverter.DoubleToInt64Bits(d));
		return o;
	}


	private static nint FirstCardTransform()
	{
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return 0;
		nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			return InvokeInstance0(getTr, c);
		}
		return 0;
	}



	private static nint FindVisibleScrollRect()
	{
		nint cls = ClassAny("UnityEngine.UI", "ScrollRect");
		if (cls == 0) return 0;
		foreach (nint sr in FindAllOf(cls))
		{
			if (!InHier(sr)) continue;
			return sr;
		}
		return 0;
	}

	private static nint BoxVector2(float x, float y)
	{
		nint cls = ClassAny("UnityEngine", "Vector2");
		nint o = il2cpp_object_new(cls);
		Marshal.WriteInt32(o.ToInt32() + 8, BitConverter.SingleToInt32Bits(x));
		Marshal.WriteInt32(o.ToInt32() + 12, BitConverter.SingleToInt32Bits(y));
		return o;
	}






	private static nint FindCardsHolder(string fieldName)
	{
		nint go = FindGoByName("Cards");
		if (!Ok(go)) return 0;
		nint typeT = il2cpp_type_get_object(il2cpp_class_get_type(ClassAny("UnityEngine", "MonoBehaviour")));
		nint getComps = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
		nint arr = il2cpp_runtime_invoke(getComps, go, new nint[1] { typeT }, out nint e);
		int n = Ok(arr) ? I(arr, 12) : 0;
		for (int i = 0; i < n; i++)
		{
			nint c = (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + i * 4));
			if (!Ok(c)) continue;
			int off;
			if (FieldOff(RP(c), fieldName, out off)) return c;
		}
		return 0;
	}

	// 从卡片视图（可未激活）读卡面数据
	private static void ReadFace(nint view, out string hab, out string nest, out string food, out int ws, out string nm)
	{
		hab = ""; nest = ""; food = null; ws = -1; nm = "";
		nint go = getGoOf(view);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		nm = SafeName(getName, go) ?? "";
		hab = HabitatZhFromSprite(SpriteNameOfComp(CompOfField(view, "Habitat")));
		nest = NestZhFromSprite(SpriteNameOfComp(CompOfField(view, "Nest")));
		var texts = TextsOfGoAny(go);
		ws = ParseWingspanText(texts);
		// 只取 Food_TMP 的文本作为食物成本（能力描述里也有食物图标，不能混用）
		food = null;
		nint foodTmp = FindChildGoByName(go, "Food_TMP");
		if (Ok(foodTmp))
		{
			var ft = new List<string>();
			int off2;
			nint mb2 = ClassAny("UnityEngine", "MonoBehaviour");
			nint typeT2 = il2cpp_type_get_object(il2cpp_class_get_type(mb2));
			nint getComps2 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "GetComponents", 1);
			nint arr2 = il2cpp_runtime_invoke(getComps2, foodTmp, new nint[1] { typeT2 }, out nint e2);
			int n2 = Ok(arr2) ? I(arr2, 12) : 0;
			for (int i2 = 0; i2 < n2; i2++)
			{
				nint c2 = (nint)Marshal.ReadInt32((nint)(arr2.ToInt32() + 16 + i2 * 4));
				if (!Ok(c2)) continue;
				if (FieldOff(RP(c2), "m_text", out off2))
				{
					string t2 = Str(P(c2, off2));
					if (!string.IsNullOrEmpty(t2)) ft.Add(t2);
				}
			}
			food = ParseFoodCost(ft);
		}
	}










	private static nint FindChildGoByName(nint parentGo, string name)
	{
		if (!Ok(parentGo)) return 0;
		nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), 0);
		nint t = 0;
		nint getComp = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "GameObject"), "get_transform", 0);
		if (getComp != 0) t = InvokeInstance0(getComp, parentGo);
		if (!Ok(t)) return 0;
		nint gc = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "get_childCount", 0);
		nint getChild = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Transform"), "GetChild", 1);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = gc != 0 ? Invoke1(gc, t, 0).ToInt32() : 0;
		for (int i = 0; i < n; i++)
		{
			nint ch = il2cpp_runtime_invoke(getChild, t, new nint[1] { BoxInt(i) }, out nint e);
			if (!Ok(ch)) continue;
			nint chGo = getGoOf2(ch);
			string nm = SafeName(getName, chGo) ?? "";
			if (nm == name) return chGo;
			nint deeper = FindChildGoByName(chGo, name);
			if (Ok(deeper)) return deeper;
		}
		return 0;
	}




	private static int AnchorColor = -1;






	private static string SpritePhrase(string nm)
	{
		string t = nm.ToLowerInvariant();
		if (t == "food_invertebrate") return "虫";
		if (t == "food_seed") return "麦";
		if (t == "food_fruit") return "果";
		if (t == "food_fish") return "鱼";
		if (t == "food_rodent") return "鼠";
		if (t == "food_nectar") return "蜜";
		if (t == "food_any" || t == "food_wild" || t == "food_all" || t == "any_food") return "任意";
		if (t == "card") return "卡";
		if (t == "egg") return "蛋";
		if (t == "nest_ground") return "地面巢";
		if (t == "nest_bowl") return "碗状巢";
		if (t == "nest_platform") return "平台巢";
		if (t == "nest_cavity") return "树洞巢";
		if (t == "nest_star" || t == "nest_joker") return "任意巢";
		if (t == "habitat_forest") return "森林";
		if (t == "habitat_grassland" || t == "habitat_grass") return "草原";
		if (t == "habitat_wetland" || t == "habitat_wetlands") return "湿地";
		if (t == "food_birdfeeder") return "食物";
		if (t == "dice") return "骰子";
		if (t == "birdfeeder") return "喂食器";
		if (t == "predator") return "掠食";
		if (t == "flocking") return "群飞";
		if (t == "bonus") return "奖励卡";
		if (t.IndexOf("wingspan") >= 0) return "";
		if (t == "point" || t == "points") return "分";
		return "";
	}

	private static string CleanRich(string s)
	{
		if (string.IsNullOrEmpty(s)) return s;
		var sb = new StringBuilder(s.Length);
		int i = 0;
		while (i < s.Length)
		{
			if (s[i] == '<')
			{
				int gt = s.IndexOf('>', i);
				if (gt < 0) break;
				string tag = s.Substring(i + 1, gt - i - 1);
				if (tag.StartsWith("sprite name=", StringComparison.OrdinalIgnoreCase))
				{
					int q1 = tag.IndexOf('"');
					int q2 = tag.IndexOf('"', q1 + 1);
					if (q1 >= 0 && q2 > q1) sb.Append(SpritePhrase(tag.Substring(q1 + 1, q2 - q1 - 1)));
				}
				i = gt + 1;
				continue;
			}
			sb.Append(s[i]);
			i++;
		}
		return sb.ToString().Replace("\n", " ").Trim();
	}

	private static string AbilityOf(List<string> texts)
	{
		for (int i = 0; i < texts.Count; i++)
		{
			string t = texts[i];
			if (string.IsNullOrEmpty(t)) continue;
			if (t.IndexOf("トリビア") >= 0) continue;
			string c = CleanRich(t);
			if (c.Length < 4) continue;
			if (c.IndexOf("时: ") < 0 && c.IndexOf("时:") < 0) continue;
			// 头部（如"激活时: "）与正文可能分在两个 TMP 里,向后拼接
			for (int j = i + 1; j < texts.Count && j <= i + 2; j++)
			{
				string nt = texts[j];
				if (string.IsNullOrEmpty(nt)) continue;
				if (nt.IndexOf("トリビア") >= 0) break;
				string cc = CleanRich(nt);
				if (cc.Length < 2) continue;
				if (cc.IndexOf("时: ") >= 0) break;
				c = c + " " + cc;
				break;
			}
			return c;
		}
		return null;
	}





	private static string BonusScoreText(int id)
	{
		nint cls = ClassAny("", "BonusCardDatabase");
		if (cls == 0) return null;
		nint arr = StaticObj(cls, "_bonuses");
		if (!Ok(arr)) return null;
		int n = I(arr, 12);
		if (id < 0 || id >= n) return null;
		nint data = (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + id * 4));
		if (!Ok(data)) return null;
		var parts = new List<string>();
		string[] pt = { "Points1", "Points2", "Points3" };
		string[] ct = { "BirdCounts1", "BirdCounts2", "BirdCounts3", "BirdCounts4" };
		for (int i = 0; i < 3; i++)
		{
			string ps = Prop(data, pt[i]);
			int pv;
			if (ps == null || !int.TryParse(ps, out pv) || pv <= 0) continue;
			string cs = Prop(data, ct[i]);
			int cv;
			if (cs == null || !int.TryParse(cs, out cv)) cv = 0;
			parts.Add(cv > 0 ? (cv + "张及以上:" + pv + "分") : ("每张" + pv + "分"));
		}
		if (parts.Count == 0) return null;
		return string.Join(" / ", parts);
	}


	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

	private const uint WM_MOUSEMOVE = 0x0200;
	private const uint WM_LBUTTONDOWN = 0x0201;
	private const uint WM_LBUTTONUP = 0x0202;

	private static bool PostClickRelative(double rx, double ry)
	{
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		if (GameWnd == IntPtr.Zero) return false;
		if (!GetClientRect(GameWnd, out var r)) return false;
		int w = r.Right - r.Left, h = r.Bottom - r.Top;
		if (w <= 0 || h <= 0) return false;
		int x = (int)(w * rx), y = (int)(h * ry);
		IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
		PostMessage(GameWnd, WM_MOUSEMOVE, IntPtr.Zero, lp);
		PostMessage(GameWnd, WM_LBUTTONDOWN, (IntPtr)1, lp);
		System.Threading.Thread.Sleep(40);
		PostMessage(GameWnd, WM_LBUTTONUP, IntPtr.Zero, lp);
		return true;
	}




	private static bool ClickAtCursor()
	{
		// 历史有效做法：移动光标到游戏窗口中心再点击
		return ClickRelative(0.5, 0.5);
	}







	private static bool IsFoodOnly(string s)
	{
		if (string.IsNullOrEmpty(s)) return false;
		bool hasFood = false;
		foreach (char ch in s)
		{
			if (ch == '虫' || ch == '麦' || ch == '果' || ch == '鱼' || ch == '鼠' || ch == '蜜' || ch == '全') { hasFood = true; continue; }
			if (ch == '+' || ch == '/' || ch == 'x' || ch == 'X' || ch == ' ' || (ch >= '0' && ch <= '9')) continue;
			return false;
		}
		return hasFood;
	}

	// 严格版: 只认"纯食物符号"的那一行（能力文本含中文会被排除）
	private static string ParseFoodCostStrict(List<string> texts)
	{
		foreach (var raw in texts)
		{
			if (string.IsNullOrEmpty(raw)) continue;
			if (raw.IndexOf("food_", StringComparison.Ordinal) < 0) continue;
			string cleaned = CleanRich(raw);
			if (!IsFoodOnly(cleaned)) continue;
			var one = new List<string> { raw };
			string parsed = ParseFoodCost(one);
			if (!string.IsNullOrEmpty(parsed)) return parsed;
		}
		return null;
	}


	private static bool CardsSeeded = false;

	private static void SeedCardsFromFiles()
	{
		if (CardsSeeded) return;
		CardsSeeded = true;
		try
		{
			foreach (var f in Directory.GetFiles(OutDir, "birds_*.tsv"))
			{
				var lines = File.ReadAllLines(f, Encoding.UTF8);
				for (int i = 1; i < lines.Length; i++)
				{
					var c = lines[i].Split('\t');
					if (c.Length < 9) continue;
					int id;
					if (!int.TryParse(c[0], out id) || id < 1) continue;
					var r = new CardRec();
					r.Id = id;
					r.Name = c[1];
					r.Dlc = c[2];
					r.Habitats = c[3];
					r.Nest = c[4];
					int tmp;
					if (int.TryParse(c[5], out tmp)) r.Eggs = tmp;
					if (int.TryParse(c[6], out tmp)) r.Points = tmp;
					if (int.TryParse(c[7], out tmp)) r.Wingspan = tmp;
					r.Food = (c[8] == "无") ? "" : c[8];
					CardCache[id] = r;
				}
			}
		}
		catch { }
	}







	private static int DecodeObscuredInt(nint item)
	{
		if (!Ok(item)) return -1;
		int fake = I(item, 20);
		if (fake >= 1 && fake <= 600) return fake;
		int key = I(item, 8);
		int hid = I(item, 12);
		int v = key ^ hid;
		if (v >= 1 && v <= 600) return v;
		return -1;
	}












	// ===== 出牌动作封装 =====
	// 上次出牌切到的栖息地（-1未知 0森 1草 2湿），用于避免重复点栖息地按钮







	// 统计某栖息地里已打出的鸟数（按已生成的 BirdCardView 计算）
	private static int CountBirdsInHabitat(string habitat)
	{
		string area = habitat == "森林" ? "Forest" : (habitat == "草原" ? "Grass" : "Wetland");
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return 0;
		int n = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), c);
			if (AncestorNameContains(tr, area, 5)) n++;
		}
		return n;
	}


	private static nint MyPlayerObj()
	{
		nint gs = DriverState();
		if (!Ok(gs)) return 0;
		nint list = FP(gs, "Players");
		if (!Ok(list)) return 0;
		int n = I(list, 12);
		nint items = P(list, 8);
		for (int i = 0; i < n; i++)
		{
			nint pl = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
			if (!Ok(pl)) continue;
			if (PlayerColor(pl) == MyColor) return pl;
		}
		return 0;
	}

	// 手牌：UI 视图 + 卡牌数据叠加
	private static string UiHandData()
	{
		var sb = new StringBuilder("hand");
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		nint cls = ClassAny("", "BirdCardView");
		if (cls != 0)
		{
			foreach (nint c in FindAllOf(cls))
			{
				if (!InHier(c)) continue;
				nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), c);
				if (!AncestorNameContains(tr, "PlayerHand", 6)) continue;   // 手牌只认 PlayerHand
				string nm = SafeName(getName, getGoOf(c)) ?? "";
				int us = nm.LastIndexOf('_');
				int id = -1;
				if (us > 0) int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id);
				if (id < 1) continue;
				n++;
				var rec = GetCard(id);
				var texts = TextsOfGoAny(getGoOf(c));
				string food = ParseFoodCostStrict(texts) ?? ParseFoodCost(texts);
				if (!string.IsNullOrEmpty(food)) rec.Food = food;
				sb.Append("\n  鸟" + n + " id=" + id + " " + (rec.Name ?? "") + " | 栖息地:" + rec.Habitats
					+ " | 食物:" + CostZh(rec.Food) + " | 巢:" + rec.Nest
					+ " | 蛋容:" + rec.Eggs + " | 分:" + rec.Points);
				string ab = AbilityOf(texts);
				if (!string.IsNullOrEmpty(ab)) sb.Append("\n     能力:" + ab);
			}
		}
		sb.Append("\n 鸟=" + n);
		int nb = 0;
		nint bcls = ClassAny("", "BonusCardView");
		if (bcls != 0)
		{
			foreach (nint c in FindAllOf(bcls))
			{
				if (!InHier(c)) continue;
				string nm = SafeName(getName, getGoOf(c)) ?? "";
				int us = nm.LastIndexOf('_');
				int id = -1;
				if (us > 0) int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id);
				if (id < 1) continue;
				nb++;
				sb.Append("\n  奖" + nb + " id=" + id + " " + (BonusZh(id) ?? ("#" + id)));
				string sc = BonusScoreText(id);
				if (!string.IsNullOrEmpty(sc)) sb.Append(" | 计分:" + sc);
			}
		}
		sb.Append("\n 奖励=" + nb);
		return sb.ToString();
	}

	// 托盘 3 张（排除手牌里已存在的同一张卡）
	private static string UiTray()
	{
		var handIds = new HashSet<int>();
		nint hcls = ClassAny("", "BirdCardView");
		nint hget = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		if (hcls != 0)
		{
			foreach (nint hc in FindAllOf(hcls))
			{
				if (!InHier(hc)) continue;
				nint htr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), hc);
				if (!AncestorNameContains(htr, "PlayerHand", 6)) continue;
				string hn = SafeName(hget, getGoOf(hc)) ?? "";
				int hus = hn.LastIndexOf('_');
				int hid;
				if (hus > 0 && int.TryParse(hn.Substring(hus + 1).Replace("(Clone)", "").Trim(), out hid)) handIds.Add(hid);
			}
		}
		var sb = new StringBuilder("tray");
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return sb.Append(" 无类").ToString();
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		int n = 0;
		foreach (nint c in FindAllOf(cls))
		{
			if (!InHier(c)) continue;
			nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), c);
			// 托盘 = TrayCardSlot 下的卡，且不是手牌里那张
			if (!AncestorNameContains(tr, "TrayCardSlot", 6)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			int us = nm.LastIndexOf('_');
			int id = -1;
			if (us > 0) int.TryParse(nm.Substring(us + 1).Replace("(Clone)", "").Trim(), out id);
			if (id < 1) continue;
			if (handIds.Contains(id)) continue;
			n++;
			var rec = GetCard(id);
			var texts = TextsOfGoAny(getGoOf(c));
			string food = ParseFoodCostStrict(texts) ?? ParseFoodCost(texts);
			if (!string.IsNullOrEmpty(food)) rec.Food = food;
			sb.Append("\n  托盘" + n + " id=" + id + " " + (rec.Name ?? "") + " | 栖息地:" + rec.Habitats
				+ " | 食物:" + CostZh(rec.Food) + " | 巢:" + rec.Nest
				+ " | 蛋容:" + rec.Eggs + " | 分:" + rec.Points);
			string ab = AbilityOf(texts);
			if (!string.IsNullOrEmpty(ab)) sb.Append("\n     能力:" + ab);
		}
		if (n == 0) sb.Append(" 当前无托盘卡");
		return sb.ToString();
	}



	private static int PlayerColor(nint pl)
	{
		if (!Ok(pl)) return -1;
		// 字段优先（getter 的 fakeValue 恒为 0，不可用）
		int off;
		if (FieldOff(RP(pl), "Color", out off))
		{
			int v = I(pl, off);
			if (v >= 0 && v <= 5) return v;
		}
		string cs = Prop(pl, "Color");
		int c;
		if (cs != null && int.TryParse(cs, out c) && c >= 0 && c <= 5) return c;
		return -1;
	}







	// 弹窗检测 + 关闭
	// 遮罩可见性：沿父链找 CanvasGroup，alpha≈0 视为隐藏（避免把模板当成弹窗）
	private static bool TmpVisible(nint comp)
	{
		try
		{
			nint compCls = ClassAny("UnityEngine", "Component");
			nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
			nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
			nint trCls = ClassAny("UnityEngine", "Transform");
			nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
			nint cgCls = ClassAny("UnityEngine", "CanvasGroup");
			if (cgCls == 0) return true;
			nint goCls = ClassAny("UnityEngine", "GameObject");
			nint getComp = il2cpp_class_get_method_from_name(goCls, "GetComponent", 1);
			nint cgType = il2cpp_type_get_object(il2cpp_class_get_type(cgCls));
			nint tr = InvokeInstance0(getTr, comp);
			for (int d = 0; d < 10 && Ok(tr); d++)
			{
				nint go = InvokeInstance0(getGo, tr);
				if (Ok(go))
				{
					nint cg = il2cpp_runtime_invoke(getComp, go, new nint[1] { cgType }, out nint e1);
					if (Ok(cg))
					{
						int off;
						if (FieldOff(RP(cg), "m_Alpha", out off) && F(cg, off) < 0.05f) return false;
					}
				}
				tr = InvokeInstance0(getParent, tr);
			}
		}
		catch { }
		return true;
	}







	// 强制关闭「快速开始」，否则游戏会跳过选牌
	private static string ForceSwiftStartOff()
	{
		try
		{
			nint v = FindActiveVariant(out var _);
			if (v == 0) return "SwiftStart: 无 Variant";
			int off = PanelFieldOff(ClassAny("", "CustomGameMenuSettingsVariant"), "UseSwiftStart");
			if (off < 0) return "SwiftStart: 无字段";
			byte old = Marshal.ReadByte(v.ToInt32() + off);
			Marshal.WriteByte(v.ToInt32() + off, 0);
			return "SwiftStart off=" + off + " " + old + "->0";
		}
		catch (Exception ex) { return "SwiftStart 异常:" + ex.GetType().Name; }
	}

	// ===== 条件等待 =====
	private static string FlowHold;
	private static bool FlowHoldAutoClick;
	private static long FlowHoldNextClickMs;

	private static long FlowHoldDeadlineMs;

	private static bool CondMet(string cond)
	{
		if (cond == "draft")
		{
			// 硬门禁：开局选牌只可能发生在「一步没走、轮次 0」的时候。
			// 对局中残留的选牌实例 / 栖息地里的鸟卡都会让下面的兜底判据误判成“在选牌”。
			nint gsD = DriverState();
			if (Ok(gsD))
			{
				int mvOff;
				if (FieldOff(RP(gsD), "MovesCounter", out mvOff) && I(gsD, mvOff) > 0) return false;
				if (FieldOff(RP(gsD), "RoundsCounter", out mvOff) && I(gsD, mvOff) > 0) return false;
			}
			// 主判据：PlayerResourcesSetup_Decision 实例存在且 IsVisible
			if (DraftWindowUp()) return true;
			// 兜底：候选卡面（排除手牌/托盘）存在，或标题写着「…鸟类卡和食物」
			nint cls = ClassAny("", "BirdCardView");
			if (cls != 0)
			{
				nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
				int cand = 0;
				foreach (nint cv in FindAllOf(cls))
				{
					if (!Ok(cv) || !InHier(cv)) continue;
					try { if (BlockedByAncestor(cv)) continue; } catch { }
					nint tr = InvokeInstance0(getTr, cv);
					if (AncestorNameContains(tr, "PlayerHand", 6)) continue;
					if (AncestorNameContains(tr, "TrayCardSlot", 6)) continue;
					if (AncestorNameContains(tr, "CardTray", 6)) continue;
					cand++;
				}
				if (cand >= 1) return true;
			}
			nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
			if (tmpCls != 0)
				foreach (nint t in FindAllOf(tmpCls))
				{
					if (!Ok(t) || !InHier(t) || !GoActive(t)) continue;
					int moff;
					if (!FieldOff(RP(t), "m_text", out moff)) continue;
					string s2 = Str(P(t, moff)) ?? "";
					if (s2.IndexOf("鸟类卡和食物", StringComparison.Ordinal) >= 0) return true;
				}
			return false;
		}
		if (cond == "match")
		{
			nint gs = DriverState();
			if (!Ok(gs)) return false;
			int off;
			if (!FieldOff(RP(gs), "Players", out off)) return false;
			nint lst = P(gs, off);
			return Ok(lst) && I(lst, 12) > 0;
		}
		if (cond == "popupgone")
		{
			return UiPopupClose().IndexOf("无遮挡", StringComparison.Ordinal) >= 0;
		}
		if (cond == "mainmenu")
		{
			// 主界面: 有"开始"文字,或 CustomGameButton 存在
			if (FindPromptText("开始") != null) return true;
			return Ok(FindGoByName("CustomGameButton"));
		}
		if (cond == "custommenu")
		{
			return FindPromptText("自定义游戏") != null;
		}
		if (cond == "seatscreen")
		{
			nint cls = ClassAny("", "CustomGamePlayer_Panel");
			if (cls == 0) return false;
			foreach (nint o in FindAllOf(cls)) if (Ok(o) && InHier(o)) return true;
			return false;
		}
		if (cond == "hand")
		{
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return false;
			foreach (nint c in FindAllOf(cls))
			{
				if (!InHier(c)) continue;
				nint tr = InvokeInstance0(il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0), c);
				if (AncestorNameContains(tr, "PlayerHand", 6)) return true;
			}
			return false;
		}
		return true;
	}


	// 后台守护：只要存在 Variant，就持续把 UseSwiftStart 写 0
	private static nint CachedVariant;


	private static int TakenCount(nint dec)
	{
		if (!Ok(dec)) return -1;
		int off;
		if (!FieldOff(RP(dec), "_cardsTaken", out off)) return -1;
		nint lst = P(dec, off);
		return Ok(lst) ? I(lst, 12) : -1;
	}


	// 单一状态查询：任何动作前先调它
	// ---- MCP 桥 ----
	internal static string McpRun(string cmd, int timeoutMs)
	{
		if (string.IsNullOrWhiteSpace(cmd)) return "";
		McpJob job = new McpJob { Cmd = cmd.Trim() };
		McpQueue.Enqueue(job);
		try
		{
			if (!job.Done.Wait(timeoutMs)) return "[timeout] 主线程 " + timeoutMs + "ms 未执行命令（游戏未就绪/卡死；先看 state）";
		}
		catch (Exception ex) { return "[error] " + ex.Message; }
		return job.Result ?? "";
	}

	internal static string CaptureExec(string cmd)
	{
		StringBuilder sb = new StringBuilder();
		CaptureSink = sb;
		try { UiExec(cmd); }
		catch (Exception ex) { sb.AppendLine("[error] " + ex.GetType().Name + ": " + ex.Message); }
		finally { CaptureSink = null; }
		return sb.ToString();
	}

	internal static void McpPump()
	{
		while (McpQueue.TryDequeue(out McpJob job))
		{
			try { job.Result = CaptureExec(job.Cmd); }
			catch (Exception ex) { job.Result = "[error] " + ex.Message; }
			finally { job.Done.Set(); }
		}
	}

	// 跨基类查字段偏移（决策对象的关键字段多在基类上）
	private static bool FieldOffDeep(nint obj, string name, out int off)
	{
		off = -1;
		nint k = RP(obj);
		for (int d = 0; k != 0 && d < 8; d++)
		{
			nint iter = 0;
			while (true)
			{
				nint fld = il2cpp_class_get_fields(k, ref iter);
				if (fld == 0) break;
				if ((il2cpp_field_get_flags(fld) & 0x10) != 0) continue;
				if ((CStr(il2cpp_field_get_name(fld)) ?? "") != name) continue;
				off = il2cpp_field_get_offset(fld);
				return true;
			}
			k = il2cpp_class_get_parent(k);
		}
		return false;
	}

	private static int ListLen(nint list)
	{
		if (!Ok(list)) return -1;
		return I(list, 12);
	}

	private static nint ArrItem(nint arr, int i)
	{
		if (!Ok(arr)) return 0;
		int n = I(arr, 12);
		if (i < 0 || i >= n) return 0;
		return (nint)Marshal.ReadInt32((nint)(arr.ToInt32() + 16 + i * 4));
	}

	private static nint ListItem(nint list, int i)
	{
		if (!Ok(list)) return 0;
		int n = I(list, 12);
		if (i < 0 || i >= n) return 0;
		nint items = P(list, 8);
		if (!Ok(items)) return 0;
		return (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
	}

	// 找当前可操作决策（任意 *_Decision，取层级内第一个）
	private static nint FindAnyDecision()
	{
		nint mbCls = ClassAny("UnityEngine", "MonoBehaviour");
		if (mbCls == 0) return 0;
		foreach (nint c in FindAllOf(mbCls))
		{
			if (!Ok(c)) continue;
			string cn = SafeClassName(RP(c)) ?? "";
			if (cn.IndexOf("_Decision", StringComparison.Ordinal) < 0) continue;
			if (!InHier(c)) continue;
			return c;
		}
		return 0;
	}




	// 安全地列出 "Tap*" 对象上的 MonoBehaviour 及无参方法（只读,不 invoke）





	// 只在"光标本来就在窗口内"时点一下；绝不挪光标、绝不抢焦点
	private static string UiClickAtCursorSafe()
	{
		if (!GetCursorPos(out PTS p)) return "读不到光标";
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		if (GameWnd == IntPtr.Zero) return "没找到窗口";
		if (!GetClientRect(GameWnd, out var r)) return "读不到客户区";
		POINT tl = new POINT { X = r.Left, Y = r.Top };
		POINT br = new POINT { X = r.Right, Y = r.Bottom };
		ClientToScreen(GameWnd, ref tl);
		ClientToScreen(GameWnd, ref br);
		if (p.X < tl.X || p.X > br.X || p.Y < tl.Y || p.Y > br.Y) return "光标不在窗口内（跳过,不挪光标）";
		mouse_event(2u, 0u, 0u, 0u, UIntPtr.Zero);
		System.Threading.Thread.Sleep(60);
		mouse_event(4u, 0u, 0u, 0u, UIntPtr.Zero);
		return "已在光标所在位置点击";
	}


	// 屏幕上是否存在包含 needle 的 TMP 文本（只读）
	// 一次性收集所有可见 UI 文本（避免每帧多次遍历）
	private static List<string> CollectPromptTexts()
	{
		var list = new List<string>();
		try
		{
			nint cls = ClassAny("TMPro", "TextMeshProUGUI");
			if (cls == 0) return list;
			int guard = 0;
			foreach (nint c in FindAllOf(cls))
			{
				if (++guard > 400) break;
				if (!Ok(c) || !Ok(RP(c))) continue;
				if (!GoActive(c)) continue;
				if (!InHier(c)) continue;
				int off;
				if (!FieldOff(RP(c), "m_text", out off)) continue;
				string t = Str(P(c, off));
				if (!string.IsNullOrEmpty(t)) list.Add(t);
			}
		}
		catch { }
		return list;
	}

	private static bool TextListContains(List<string> list, string needle)
	{
		if (list == null) return false;
		foreach (string t in list) if (t.IndexOf(needle, StringComparison.Ordinal) >= 0) return true;
		return false;
	}

	private static string FindPromptText(string needle)
	{
		nint cls = ClassAny("TMPro", "TextMeshProUGUI");
		if (cls == 0) return null;
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c) || !Ok(RP(c))) continue;
			if (!GoActive(c)) continue;
			if (!InHier(c)) continue;
			int off;
			if (!FieldOff(RP(c), "m_text", out off)) continue;
			string t = Str(P(c, off));
			if (!string.IsNullOrEmpty(t) && t.IndexOf(needle, StringComparison.Ordinal) >= 0) return t;
		}
		return null;
	}


























	// 空格键 = 关横幅（键盘事件，不是坐标点击）；C 键已全部改为空格，误发影响更小
	// 【等待其他玩家】发空格但不等：Settle.Tick 在主线程，任何 Sleep 都会冻住游戏
	// 发空格（关横幅）。用途只有一个：关回合开始横幅。
	// 这是最笨的手段——必须先把游戏窗口拉到前台，会打断用户当前正在用的前台程序，
	// 所以除了横幅[不要]再用它；所有面板内的“继续”都点右下角绿色箭头按钮（UiClickGo("NEXT")）。

	// 前台判定：完全同一窗口，或同进程的另一个窗口（Unity 有时前台句柄与 GameWnd 不同）
	private static bool ForegroundIsGame(nint gameWnd)
	{
		try
		{
			nint fg = GetForegroundWindow();
			if (fg == gameWnd) return true;
			if (fg == IntPtr.Zero || gameWnd == IntPtr.Zero) return false;
			uint pidA, pidB;
			GetWindowThreadProcessId(fg, out pidA);
			GetWindowThreadProcessId(gameWnd, out pidB);
			return pidA != 0 && pidA == pidB;
		}
		catch { return false; }
	}

	private static string UiAcceptFast()
	{
		if (GameWnd == IntPtr.Zero) GameWnd = FindGameWindow();
		if (GameWnd == IntPtr.Zero) return "找不到游戏窗口";
		// 确保前台后发一次真实空格（关横幅唯一可靠方式）
		for (int attempt = 0; attempt < 2; attempt++)
		{
			if (!ForegroundIsGame(GameWnd))
			{
				try { EnsureForeground(); } catch { }
				System.Threading.Thread.Sleep(350);
			}
			if (ForegroundIsGame(GameWnd))
			{
				keybd_event(0x20, 0, 0, UIntPtr.Zero);
				keybd_event(0x20, 0, 2, UIntPtr.Zero);
				return "已发送 空格(置顶)";
			}
			// 还没抢到焦点：把游戏窗口重新取一次句柄再试
			GameWnd = FindGameWindow();
		}
		return "游戏窗口不在前台(已尝试强制置顶),已取消发送 空格: 请手动点一下游戏窗口后重试";
	}



	// 栖息地镜头：S=下一个 / D=上一个（键盘），模组内记录当前行
	private static int CurHab = -1;


	// 用右下角常驻的动作说明文字判断当前行：0森林/1草原/2湿地/-1未知
	private static int DetectHab()
	{
		if (FindPromptText("抽取鸟类卡") != null) return 2;
		if (FindPromptText("产下鸟蛋") != null) return 1;
		if (FindPromptText("获得食物") != null) return 0;
		return -1;
	}





	// 【简版输出】按栖息地列鸟与剩余蛋容： [森林] [鸭子_23 | 剩余蛋容:2/5] [鸵鸟_155 | 剩余蛋容:0/0]
	// 详细局面统一留给 wait_turn；动作工具只给这一行一行的紧凑信息
	// 继续按钮是否可用（NEXT/MC NEXT 的 MCButton.m_Interactable 且仍在层级里）
	internal static bool NextButtonReady()
	{
		try
		{
			nint mc = ClassAny("", "MCButton");
			if (mc == 0) return false;
			nint gn = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint b in FindAllOf(mc))
			{
				if (!Ok(b) || !InHier(b)) continue;
				nint go = getGoOf(b);
				string nm = Ok(go) ? (SafeName(gn, go) ?? "") : "";
				if (!(nm == "NEXT" || nm == "ButtonNEXT" || nm.EndsWith(" NEXT"))) continue;
				int io;
				if (FieldOffDeep(b, "m_Interactable", out io) && I(b, io) != 0) return true;
			}
			return false;
		}
		catch { return false; }
	}

	// 通用「跳过当前能力」：弹窗已在→点跳过；否则点继续/ToggleNo，若再弹确认窗再点跳过
	// 任意工具设置：一旦 SkipPower 弹窗出现就点「跳过」（由主 tick 处理，避免时序问题）
	internal static bool AutoSkipPopup;
	internal static long AutoSkipAt;   // 点继续后至少等 1s 再点跳过

	internal static string SkipAbility()
	{
		try
		{
			if (SkipPopupVisible()) return SkipPower(true);
			nint d = CurrentDecision();
			if (!Ok(d)) return "没有可跳过的能力窗口";
			string cls = SafeClassName(RP(d)) ?? "";
			if (cls.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0) return "当前是选行动阶段";
			if (cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) >= 0) return "当前是等对手";
			int finOff;
			bool fin = FieldOffDeep(d, "finished", out finOff) && I(d, finOff) != 0;
			int offN;
			bool hasNo = FieldOffDeep(d, "ToggleNo", out offN) || FieldOffDeep(d, "toggleNo", out offN);
			if (hasNo)
			{
				nint tg = P(d, offN);
				if (Ok(tg))
				{
					nint mt = il2cpp_class_get_method_from_name(RP(tg), "OnPointerClick", 1);
					if (mt != 0) il2cpp_runtime_invoke(mt, tg, new nint[1] { MakePointerEventData() }, out _);
				}
			}
			UiClickGo("NEXT");
			string pop = SkipPopupVisible() ? SkipPower(true) : "";
			return "已跳过（" + (cls.Length == 0 ? "窗口" : cls) + (fin ? ",finished" : "") + (pop.Length > 0 ? "," + pop : "") + "）";
		}
		catch (Exception e) { return "跳过异常:" + e.GetType().Name; }
	}

	internal static string HabitatEggLines()
	{
		var sb = new StringBuilder();
		nint me = MyPlayerObj();
		string[] tk = { "_hf", "_hg", "_hw" };
		string[] hn = { "森林", "草原", "湿地" };
		for (int i = 0; i < 3; i++)
		{
			sb.Append("[" + hn[i] + "]");
			nint tr = Ok(me) ? FieldObj(me, tk[i]) : 0;
			if (!Ok(tr)) { sb.AppendLine(" —"); continue; }
			foreach (nint b in Objs(FP(tr, "Birds")))
			{
				int id = BirdId(b);
				if (id <= 0) continue;
				int cur = ObscF(b, "eggs");
				int cap = GetCard(id).Eggs;
				int left = cap > cur ? cap - cur : 0;
				string nest = GetCard(id).Nest; if (nest == "任意") nest = "星形";
				sb.Append(" [" + BirdZh(id) + "_" + id + " | 鸟巢:" + nest + " | 剩余蛋容:" + left + "/" + cap + "]");
			}
			sb.AppendLine();
		}
		return sb.ToString().TrimEnd();
	}







		// skip 发起后记下窗口类名，下一次调用再核对（主线程不能 Sleep 等结果）
	private static string SkipPendingCls = "";

	// skip 的下一次调用进来时，先核对上次是否生效
	private static string SkipVerify(string clsNow)
	{
		if (SkipPendingCls.Length == 0) return "";
		string was = SkipPendingCls;
		SkipPendingCls = "";
		if (clsNow != was) return "上次 skip 已生效: " + was + " → " + clsNow;
		// 窗口没变，但如果游戏侧已经 finished，就说明能力已结束，只是对象还在
		try
		{
			nint d = CurrentDecision();
			int fo;
			if (Ok(d) && FieldOffDeep(d, "finished", out fo) && I(d, fo) != 0)
			{
				UiClickGo("NEXT");
				return "上次 skip: 窗口 " + clsNow + " 的 finished=True（能力已结束）,补了一次 NEXT 关窗";
			}
		}
		catch { }
		return "上次 skip 未生效,窗口仍是 " + clsNow;
	}

private static string UiActHab(string kind)
	{
		string k = (kind ?? "").Trim();
		string want = k == "food" ? "GainFood" : (k == "egg" ? "LayEggs" : (k == "draw" ? "DrawBirds" : ""));
		if (want.Length == 0) return "acthab: 需要 food/egg/draw";
		nint d = CurrentDecision();
		string cls = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
		if (cls.IndexOf(want, StringComparison.Ordinal) >= 0)
			return "acthab: 已处于 " + k + " 动作（" + cls + "）,不点栖息地按钮";
		string btn = k == "food" ? "ButtonForest" : (k == "egg" ? "ButtonGrass" : "ButtonWetland");
		UiClickGo(btn);
		System.Threading.Thread.Sleep(600);
		nint d2 = CurrentDecision();
		string cls2 = Ok(d2) ? (SafeClassName(RP(d2)) ?? "") : "";
		return "acthab: 点 " + btn + " → 决策=" + (cls2.Length == 0 ? "无" : cls2) + (cls2.IndexOf(want, StringComparison.Ordinal) >= 0 ? " ✔" : " ✘");
	}














	// ============================================================================================
	// 回合开始横幅的唯一判据。
	// 为什么不能只看文本：实测横幅收掉、已经在 ChooseAction 里时，bannercheck 仍然报 2 处
	//   「[开始回合]TapText」——TMP 对象一直留在场景里，只是不可见。
	// 为什么不能只看类：NewTurnAnnouncement_Popup 的两个实例 <IsVisible> 恒为 True，也排除不掉。
	// 所以判据 = 文字是「点击开始回合/任意处」 + 真的可见（TmpVisible 且没被 CanvasGroup 压透明/禁用）。
	// 轮到谁【不看横幅】（每个玩家的回合都是同一个横幅），只从 turn 的 当前座位/控制器颜色 判断。
	// ============================================================================================
	// 注意：文本 + CanvasGroup alpha 仍不够——横幅撤掉后 TMP 依然 active、alpha 仍是 1，
	// 实测会出现「已经在喂食器面板里，now 还报横幅在」的情况，于是 C 被连发 3 次：
	// 第 1 次关横幅，第 2 次在选行动界面执行了森林取食，第 3 次把喂食器面板「继续」按出去（弹跳过窗）。
	// 所以再加两条硬约束：有决策窗口 / 有跳过弹窗时，一律不算横幅。
	// 横幅文字是否真的在屏幕上（**不看有没有决策**：实测轮次结束横幅会盖在取食面板上，
	// 那时 CurrentDecision() 仍返回面板，旧判据判成“没横幅”，NEXT 就点穿横幅直接进下一回合）
	// 横幅本体是否真的在弹（读 popup 自己的字段，不看 TMP 文本）
// 实测：屏上常年有可见的 TapText（“点击任意处”），只看文字必然误报，会把正常 NEXT 也拦掉。














	// ============ 决策窗口自动采样：类名变化时写 decisions.jsonl ============
	private static bool _selfCheckDone = false;
	private static string _lastDecCls = "";
	private static long _lastObserveMs = 0;

	private static string JsonEsc(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		var sb = new StringBuilder(s.Length + 8);
		foreach (char ch in s)
		{
			if (ch == '"' || ch == '\\') { sb.Append('\\').Append(ch); }
			else if (ch == '\n') sb.Append("\\n");
			else if (ch == '\r') sb.Append("\\r");
			else if (ch == '\t') sb.Append("\\t");
			else if (ch < ' ') sb.Append(' ');
			else sb.Append(ch);
		}
		return sb.ToString();
	}

	internal static void ObserveDecision()
	{
		long now = NowMs();
		if (now - _lastObserveMs < 250) return;
		_lastObserveMs = now;
		try
		{
			nint d = CurrentDecision();
			// 指针不像对象就直接退出，绝不在残骸上按偏移读字段
			if (!PlausibleObj(d)) { _decCache = 0; return; }
			string cls = SafeClassName(RP(d)) ?? "";
			if (cls == _lastDecCls) return;
			_lastDecCls = cls;
			if (cls.Length == 0 || cls.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0) return;
			nint k = RP(d);
			nint par = il2cpp_class_get_parent(k);
			string baseName = Ok(par) ? (SafeClassName(par) ?? "") : "";
			int need = -1;
			string needName = "";
			var fields = new StringBuilder();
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
					if (tn.IndexOf("Int32", StringComparison.Ordinal) >= 0 && off >= 0)
					{
						int v = Marshal.ReadInt32((nint)(d.ToInt32() + off));
						val = v.ToString();
						string low = fn.ToLowerInvariant();
						if ((low.Contains("amount") || low.Contains("need") || low.Contains("count")) && v >= 0)
							if (need < 0 || v > need) { need = v; needName = fn; }
					}
					else if (tn.IndexOf("Boolean", StringComparison.Ordinal) >= 0 && off >= 0)
						val = (Marshal.ReadByte((nint)(d.ToInt32() + off)) != 0) ? "1" : "0";
					else if (tn.IndexOf("List", StringComparison.Ordinal) >= 0 && off >= 0)
					{
						nint lst = Marshal.ReadInt32((nint)(d.ToInt32() + off));
						if (Ok(lst)) val = "n" + I(lst, 12);
					}
				}
				catch { val = "?"; }
				if (nf > 0) fields.Append(";");
				fields.Append(JsonEsc(fn)).Append(":").Append(JsonEsc(tn)).Append("=").Append(JsonEsc(val));
				nf++;
			}
			string line = "{\"cls\":\"" + JsonEsc(cls) + "\",\"base\":\"" + JsonEsc(baseName)
				+ "\",\"need\":" + need + ",\"needName\":\"" + JsonEsc(needName)
				+ "\",\"fields\":\"" + JsonEsc(fields.ToString()) + "\",\"ts\":" + now + "}";
			Directory.CreateDirectory(OutDir);
			File.AppendAllText(Path.Combine(OutDir, "decisions.jsonl"), line + Environment.NewLine);
		}
		catch { _lastDecCls = ""; }
	}



	// 沿父链找到组件所属 Canvas（0 表示没有）
	private static nint CanvasOf(nint comp)
	{
		try
		{
			nint compCls = ClassAny("UnityEngine", "Component");
			nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
			nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
			nint trCls = ClassAny("UnityEngine", "Transform");
			nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
			nint canvasCls = ClassAny("UnityEngine", "Canvas");
			if (canvasCls == 0) return 0;
			nint goCls = ClassAny("UnityEngine", "GameObject");
			nint getComp = il2cpp_class_get_method_from_name(goCls, "GetComponent", 1);
			nint cType = il2cpp_type_get_object(il2cpp_class_get_type(canvasCls));
			nint tr = InvokeInstance0(getTr, comp);
			for (int d = 0; d < 14 && Ok(tr); d++)
			{
				nint go = InvokeInstance0(getGo, tr);
				if (Ok(go))
				{
					nint cv = il2cpp_runtime_invoke(getComp, go, new nint[1] { cType }, out nint e1);
					if (Ok(cv)) return cv;
				}
				tr = InvokeInstance0(getParent, tr);
			}
		}
		catch { }
		return 0;
	}

	// 只读: 只取"与决策同 Canvas"的可见文本
	private static string VisiblePrompt(nint decComp)
	{
		nint tmpCls = ClassAny("TMPro", "TextMeshProUGUI");
		if (tmpCls == 0) return null;
		nint myCanvas = Ok(decComp) ? CanvasOf(decComp) : 0;
		nint compCls = ClassAny("UnityEngine", "Component");
		nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
		nint trCls = ClassAny("UnityEngine", "Transform");
		nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
		nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		var best = new StringBuilder();
		foreach (nint c in FindAllOf(tmpCls))
		{
			if (!Ok(c) || !InHier(c) || !GoActive(c)) continue;
			if (!TmpVisible(c)) continue;
			int off;
			if (!FieldOff(RP(c), "m_text", out off)) continue;
			string t = Str(P(c, off));
			if (string.IsNullOrEmpty(t)) continue;
			string cl = CleanRich(t).Trim();
			if (cl.Length < 4 || cl.Length > 70) continue;
			if (Ok(myCanvas))
			{
				nint cv2 = CanvasOf(c);
				if (!Ok(cv2) || cv2 != myCanvas) continue;   // 只保留和决策同一个 Canvas 的文本
			}
			bool near = false;
			nint tr = InvokeInstance0(getTr, c);
			for (int d2 = 0; d2 < 6 && Ok(tr); d2++)
			{
				nint go = InvokeInstance0(getGo, tr);
				string nm = Ok(go) ? (SafeName(getName, go) ?? "") : "";
				if (nm.IndexOf("Popup", StringComparison.OrdinalIgnoreCase) >= 0
					|| nm.IndexOf("Panel", StringComparison.OrdinalIgnoreCase) >= 0
					|| nm.IndexOf("Decision", StringComparison.OrdinalIgnoreCase) >= 0)
				{ near = true; break; }
				tr = InvokeInstance0(getParent, tr);
			}
			if (!near) continue;
			if (cl.IndexOf("Song Sparrow", StringComparison.Ordinal) >= 0) continue;
			if (cl.IndexOf("确定要删除", StringComparison.Ordinal) >= 0) continue;
			if (cl.IndexOf("前往商店", StringComparison.Ordinal) >= 0) continue;
			if (cl.IndexOf("点击开始回合", StringComparison.Ordinal) >= 0) continue;
			if (cl.IndexOf("解锁这个教程", StringComparison.Ordinal) >= 0) continue;
			if (cl.IndexOf("输入名字", StringComparison.Ordinal) >= 0) continue;
			if (best.Length > 0) best.Append(" | ");
			best.Append(cl);
			if (best.Length > 200) break;
		}
		return best.Length == 0 ? null : best.ToString();
	}



	// 按类名推断"这一步该做什么"（用于 XxxToYyy 两段式窗口）
	private static string InferStep(string part)
	{
		string p = (part ?? "").ToLowerInvariant();
		if (p.Contains("tuck") && p.Contains("hand")) return "选一张手牌（clickbird:<id>）";
		if (p.Contains("tuck") && (p.Contains("deck") || p.Contains("tray"))) return "dec:OnDeckSelected 或 clickview 选托盘卡";
		if (p.Contains("cache") && (p.Contains("food") || p.Contains("dice"))) return "选食物/骰子（pickdie / pressfield / OnChosenDice）";
		if (p.Contains("discard") && p.Contains("card")) return "选一张手牌弃掉（点两次确认）";
		if (p.Contains("discard") && (p.Contains("food") || p.Contains("dice"))) return "选食物弃掉";
		if (p.Contains("discard") && p.Contains("egg")) return "选一只有蛋的鸟（clickbird）";
		if (p.Contains("discard") && p.Contains("bonus")) return "选一张奖励卡弃掉";
		if (p.Contains("draw")) return "dec:OnDeckSelected（牌堆）或 clickview（托盘）";
		if (p.Contains("layegg")) return "dec:AcceptButtonClicked 或 clickbird:<id>";
		if (p.Contains("gainfood")) return "pickdie 或 pressfield 选食物";
		if (p.Contains("gain") && p.Contains("food")) return "选食物";
		if (p.Contains("movebird")) return "pressfield:ToggleForest|ToggleGrassland|ToggleWetland";
		if (p.Contains("playbird") || p.Contains("playsecondbird")) return "clickbird 选牌位 + 支付";
		if (p.Contains("repeat") || p.Contains("copy")) return "选一只鸟/一张卡";
		if (p.Contains("choose") || p.Contains("genericchoose")) return "从候选里选（clickview/clickbird）";
		return "看 window 的方法表决定";
	}





	// ================= 通用额度检测（Quota）=================
	// 覆盖: 抽牌/下蛋/取食/压牌/弃牌/交换 等所有"需要选 N 个"的窗口
	internal struct QuotaInfo
	{
		public bool Has;        // 是否找到额度要求
		public int Need;        // 需要几个
		public int Done;        // 已完成几个
		public string NeedField;
		public string DoneField;
		public bool Satisfied { get { return !Has || Done >= Need; } }
		public string Describe()
		{
			if (!Has) return "无额度要求";
			return "额度 " + Done + "/" + Need + " (" + NeedField + " / " + DoneField + ")";
		}
	}

	internal static class Quota
	{
		// "需要几个"的字段候选（按优先级）
		internal static readonly string[] NeedFields = new string[]
		{
			"_amountToChoose", "amountToChoose", "amountDiscard", "numberOfEggs",
			"amountToTuck", "amountToCache", "amountToDraw", "numberOfExchanges",
			"amountToLayEgg", "amountToDiscard", "amountToTake", "amount",
			"_eggsToLay", "_amountOfEggsToLay", "_eggsPerEachBird", "amountToLay"   // [R126/P0-4]蛋类额度
		};

		// "已完成几个"的字段候选（List 读 count,int 读值）
		private static readonly string[] DoneFields = new string[]
		{
			"_cardsTakenFromTray", "laidEggs", "cardsDiscarded", "_selectedCards",
			"cardsTaken", "_cardsDrawnFromDeck", "ChosenDice", "chosenCards", "selectedCards"
		};

		// List 对象判断 + 取 _size（元素在 items+16+i*4，别读 list+8+i*4）
		internal static bool IsListObj(nint o, out int count)
		{
			count = -1;
			if (!Ok(o) || !PlausibleObj(o)) return false;
			string tn = SafeClassName(RP(o)) ?? "";
			if (tn.IndexOf("List", StringComparison.Ordinal) < 0) return false;
			int c = I(o, 12);
			if (c < 0 || c > 60) return false;
			count = c; return true;
		}
		
		// Rules.Food 六项求和（progress 字段永远不要用 List.Count 数个数）
		internal static int FoodSum(nint food)
		{
			if (!Ok(food) || !PlausibleObj(food)) return -1;
			string[] fn = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
			int sum = 0, got = 0;
			foreach (string name in fn)
			{
				int o;
				if (!FieldOffDeep(food, name, out o)) continue;
				int v = I(food, o) ^ I(food, o + 4);
				if (v < 0 || v > 30) v = I(food, o + 12);
				if (v < 0 || v > 30) continue;
				sum += v; got++;
			}
			return got > 0 ? sum : -1;
		}

		// 取食面板：已选食物总数（foodChosen = Rules.FoodTake）
		private static int FoodChosenTotal(nint d)
		{
			try
			{
				int off;
				if (!FieldOffDeep(d, "foodChosen", out off)) return -1;
				nint ft = P(d, off);
				if (!PlausibleObj(ft)) return -1;
				int lo;
				if (!FieldOffDeep(ft, "List", out lo)) return -1;
				nint list = P(ft, lo);
				if (!Ok(list)) return 0;
				int n = I(list, 12);
				return (n >= 0 && n <= 30) ? n : -1;
			}
			catch { return -1; }
		}

		internal static QuotaInfo Read(nint d)
		{
			var q = new QuotaInfo();
			if (!Ok(d)) return q;
			int off;
			// Need：取第一个存在的正数字段
			foreach (string f0 in NeedFields)
			{
				if (!FieldOffDeep(d, f0, out off)) continue;
				int v = I(d, off);
				if (v <= 0) continue;
				q.Has = true; q.Need = v; q.NeedField = f0;
				break;
			}
			if (!q.Has) return q;
			// Done: 按窗口类型选字段组,并把"托盘选的"和"牌堆抽的"累加
			string cls = SafeClassName(RP(d)) ?? "";
			// 供应堆取食：chosenFoodButtons 是六个按钮，Count 恒为 6，绝不能当已选数。
			// 正确来源是 foodGain (Rules.Food) 六项之和。
			if (cls.IndexOf("GainFoodFromSupply", StringComparison.Ordinal) >= 0)
			{
				if (FieldOffDeep(d, "foodGain", out off))
				{
					int s = FoodSum(P(d, off));
					if (s >= 0)
					{
						q.Done = s;
						q.DoneField = "foodGain";
						return q;
					}
				}
			}

			// 【取食专用】用 foodChosen(Rules.FoodTake) 的 6 个食物总和，比 _selectedCards / ChosenDice 可靠
			if (cls.IndexOf("GainFood", StringComparison.Ordinal) >= 0)
			{
				int total = FoodChosenTotal(d);
				if (total >= 0)
				{
					q.Done = total;
					q.DoneField = "foodChosen";
					return q;
				}
			}
			// 专用进度字段：这几个窗口的进度不能落到下面的通用兜底里，
			// 兜底会把 laidEggs / cardsDiscarded 之类无关 List 的 Count 累加进来，得出假进度。
			// 取 List.Count 的方式统一按 List 内存布局：_size 在 +12。
			{
				nint lst; int c0;
				// ① 弃食物：discardedFood(List)
				if (FieldOffDeep(d, "discardedFood", out off) && IsListObj(lst = P(d, off), out c0))
				{ q.Done = c0; q.DoneField = "discardedFood"; return q; }
				// ② 塞牌：tuckedCardsAmount(int) 由窗口自己维护
				if (cls.IndexOf("Tuck", StringComparison.Ordinal) >= 0 && FieldOffDeep(d, "tuckedCardsAmount", out off))
				{ int tv = I(d, off); if (tv >= 0 && tv <= 50) { q.Done = tv; q.DoneField = "tuckedCardsAmount"; return q; } }
				// ③ 选牌（保留或塞在下面）：chosenCardViews(List) 就是已选数
				if (FieldOffDeep(d, "cardsToChooseFrom", out off) && FieldOffDeep(d, "chosenCardViews", out off)
				    && IsListObj(lst = P(d, off), out c0))
				{ q.Done = c0; q.DoneField = "chosenCardViews"; return q; }
			}
			
			string[] doneSet;
			if (cls.IndexOf("Draw", StringComparison.Ordinal) >= 0)
				doneSet = new string[] { "_cardsTakenFromTray", "_cardsDrawnFromDeck" };   // 抽牌: 两者都算额度
			// Tuck 要排在 LayEgg 前面：TuckACardFromHandToLayEggOnAnyBird 同时含两个词，
			else if (cls.IndexOf("Tuck", StringComparison.Ordinal) >= 0)
				doneSet = new string[] { "cardsDiscarded", "_selectedCards", "cardsToTuck" };
			else if (cls.IndexOf("LayEgg", StringComparison.Ordinal) >= 0)
				doneSet = new string[] { "laidEggs" };
			else if (cls.IndexOf("Tuck", StringComparison.Ordinal) >= 0 || cls.IndexOf("Discard", StringComparison.Ordinal) >= 0)
				doneSet = new string[] { "cardsDiscarded", "_selectedCards" };
			else
				doneSet = DoneFields;                                                      // 兜底：全试
			int doneSum = 0;
			var used = new StringBuilder();
			// 先看 int 型计数器（如 DrawBirdsFromDeck 的 cardsTakenCount）
			string[] doneInts = new string[] { "cardsTakenCount", "cardsTaken", "takenCount", "eggsTakenCount", "chosenCount" };
			foreach (string f0 in doneInts)
			{
				if (!FieldOffDeep(d, f0, out off)) continue;
				int iv = I(d, off);
				if (iv >= 0 && iv <= 50)
				{
					doneSum += iv;
					if (used.Length > 0) used.Append("+");
					used.Append(f0);
					q.Done = doneSum;
					q.DoneField = used.ToString();
					return q;                 // int 计数器优先，直接用
				}
			}
			foreach (string f0 in doneSet)
			{
				if (!FieldOffDeep(d, f0, out off)) continue;
				nint val = P(d, off);
				if (!Ok(val)) continue;
				string tn = SafeClassName(RP(val)) ?? "";
				if (tn.IndexOf("List", StringComparison.Ordinal) < 0) continue;
				int c0 = I(val, 12);
				if (c0 < 0 || c0 > 50) continue;
				doneSum += c0;
				if (used.Length > 0) used.Append("+");
				used.Append(f0);
			}
			q.Done = doneSum;
			q.DoneField = used.Length > 0 ? used.ToString() : "(无)";
			return q;
		}

		// 额度未满时的统一返回文本（让模型二选一）
		internal static string AskMessage(nint d, string action)
		{
			var q = Read(d);
			if (!q.Has) return null;
			if (q.Satisfied) return null;
			int lack = q.Need - q.Done;
			return "[需要你决定]" + action + "额度未满: " + q.Describe() + "。面板仍打开,我没有点继续。"
				+ Environment.NewLine + "请二选一: "
				+ Environment.NewLine + "  A) 继续补齐 → 再执行一次该动作,补 " + lack + " 个"
				+ Environment.NewLine + "  B) 放弃剩余 → 调 ability_settle(action=skip)（会点\"跳过\",放弃这 " + lack + " 个的收益）";
		}
	}



	// ================= 卡牌能力文本缓存（abilities.json）=================
	private static readonly Dictionary<int, string> AbilityCache = new Dictionary<int, string>();
	private static bool AbilityCacheLoaded = false;

	private static string AbilityCachePath() { return Path.Combine(OutDir, "abilities.json"); }

	private static void LoadAbilityCache()
	{
		if (AbilityCacheLoaded) return;
		AbilityCacheLoaded = true;
		// ① abilities.json（运行时按 id 缓存）② birds.json（全量鸟卡数据，能力文本优先于前者）
		try
		{
			string p = AbilityCachePath();
			if (File.Exists(p))
			{
				string txt = File.ReadAllText(p);
				using (var doc = System.Text.Json.JsonDocument.Parse(txt))
				{
					foreach (var kv in doc.RootElement.EnumerateObject())
					{
						int id;
						if (int.TryParse(kv.Name, out id) && kv.Value.ValueKind == System.Text.Json.JsonValueKind.String)
							AbilityCache[id] = kv.Value.GetString();
					}
				}
			}
		}
		catch { }
		try
		{
			string bp = Path.Combine(OutDir, "birds.json");
			if (!File.Exists(bp)) return;
			string btxt = File.ReadAllText(bp);
			using (var bdoc = System.Text.Json.JsonDocument.Parse(btxt))
			{
				System.Text.Json.JsonElement be;
				if (!bdoc.RootElement.TryGetProperty("birds", out be) || be.ValueKind != System.Text.Json.JsonValueKind.Object) return;
				foreach (var kv in be.EnumerateObject())
				{
					int id;
					if (!int.TryParse(kv.Name, out id)) continue;
					System.Text.Json.JsonElement pe;
					if (kv.Value.ValueKind == System.Text.Json.JsonValueKind.Object && kv.Value.TryGetProperty("powerText", out pe) && pe.ValueKind == System.Text.Json.JsonValueKind.String)
					{
						string t = pe.GetString();
						if (!string.IsNullOrEmpty(t)) AbilityCache[id] = t;
					}
				}
			}
		}
		catch { }
	}

	private static void SaveAbilityCache()
	{
		try
		{
			Directory.CreateDirectory(OutDir);
			var sb = new StringBuilder("{");
			bool first = true;
			foreach (var kv in AbilityCache)
			{
				if (!first) sb.Append(",");
				first = false;
				sb.Append("\"").Append(kv.Key).Append("\":\"").Append(JsonEscSafe(kv.Value)).Append("\"");
			}
			sb.Append("}");
			File.WriteAllText(AbilityCachePath(), sb.ToString());
		}
		catch { }
	}

	private static string JsonEscSafe(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		var sb = new StringBuilder(s.Length + 8);
		foreach (char ch in s)
		{
			if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
			else if (ch == '\n') sb.Append("\\n");
			else if (ch == '\r') sb.Append("");
			else if (ch == '\t') sb.Append(" ");
			else if (ch < ' ') sb.Append(" ");
			else sb.Append(ch);
		}
		return sb.ToString();
	}

	// 拿某张卡的能力文本：先查缓存，没有再扫 UI 并补缓存
	private static string AbilityOf(int id)
	{
		// 实时优先（游戏更新后也能拿到最新文本），缓存只做兜底
		string t = CardAbilityText(id);
		if (!string.IsNullOrEmpty(t))
		{
			LoadAbilityCache();
			AbilityCache[id] = t;
			SaveAbilityCache();
			return t;
		}
		LoadAbilityCache();
		string cached;
		if (AbilityCache.TryGetValue(id, out cached)) return cached + "  (缓存)";
		return "";
	}



		// 读某张卡的"能力描述": 遍历可见 TMP,父链含该卡 GO 名的就是它的文本
	internal static string CardAbilityTextPub(int id) { try { return CardAbilityText(id) ?? ""; } catch { return ""; } }

		private static string CardAbilityText(int id)
		{
			if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
			string en;
			if (!BirdEn.TryGetValue(id, out en) || string.IsNullOrEmpty(en)) return "";
			string goName = en + "(Clone)";
			// 卡牌可能是 World Space 的 TextMeshPro，也可能是 UGUI 版，两种都搜
			var tmpClasses = new List<nint>();
			nint c1 = ClassAny("TMPro", "TextMeshPro");
			if (c1 != 0) tmpClasses.Add(c1);
			nint c2 = ClassAny("TMPro", "TextMeshProUGUI");
			if (c2 != 0) tmpClasses.Add(c2);
			if (tmpClasses.Count == 0) return "";
			nint compCls = ClassAny("UnityEngine", "Component");
			nint getTr = il2cpp_class_get_method_from_name(compCls, "get_transform", 0);
			nint getGo = il2cpp_class_get_method_from_name(compCls, "get_gameObject", 0);
			nint trCls = ClassAny("UnityEngine", "Transform");
			nint getParent = il2cpp_class_get_method_from_name(trCls, "get_parent", 0);
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			// 【首选】从视图组件的 Localize.BirdPower.mTerm 取 term，再翻译（不依赖是否渲染）
			try
			{
				nint vcls = ClassAny("", "BirdCardView");
				if (vcls != 0)
				{
					nint getName0 = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
					foreach (nint v in FindAllOf(vcls))
					{
						if (!Ok(v) || !InHier(v)) continue;
						string vgo = SafeName(getName0, getGoOf(v)) ?? "";
						if (vgo != goName) continue;
						nint pw = CompOfField(v, "BirdPower");
						string term = Ok(pw) ? PropString(pw, "mTerm") : null;
						string head = null;
						nint ph = CompOfField(v, "BirdPowerHeader");
						if (Ok(ph)) head = PropString(ph, "mTerm");
						string body = string.IsNullOrEmpty(term) ? null : Translate(term);
						string hz = string.IsNullOrEmpty(head) ? null : Translate(head);
						if (!string.IsNullOrEmpty(body) || !string.IsNullOrEmpty(hz))
						{
							string res = (string.IsNullOrEmpty(hz) ? "" : "[" + hz + "] ") + (body ?? "");
							res = res.Trim();
							if (res.Length > 0) return res;
						}
						// 次选：已渲染的 TMP
						nint tm = CompOfField(v, "BirdPowerTextMesh");
						if (Ok(tm))
						{
							int off2;
							if (FieldOff(RP(tm), "m_text", out off2))
							{
								string t2 = Str(P(tm, off2));
								if (!string.IsNullOrEmpty(t2))
								{
									string ct2 = CleanRich(t2).Trim();
									if (ct2.Length > 0) return ct2;
								}
							}
						}
						break;
					}
				}
			}
			catch { }
			var parts = new List<string>();
			foreach (nint tmpCls in tmpClasses)
			foreach (nint c in FindAllOf(tmpCls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				int off;
				if (!FieldOff(RP(c), "m_text", out off)) continue;
				string t = Str(P(c, off));
				if (string.IsNullOrEmpty(t)) continue;
				string cl = CleanRich(t).Trim();
				if (cl.Length < 2) continue;
				// 父链里有没有这张卡
				bool hit = false;
				nint tr = InvokeInstance0(getTr, c);
				for (int d = 0; d < 5 && Ok(tr); d++)
				{
					nint go = InvokeInstance0(getGo, tr);
					string nm = Ok(go) ? (SafeName(getName, go) ?? "") : "";
					if (nm == goName) { hit = true; break; }
					tr = InvokeInstance0(getParent, tr);
				}
				if (!hit) continue;
				// 排除: 卡名、翼展、费用、巢、分值这些"卡面元数据"
				string zh = BirdZh(id);
				if (cl == zh) continue;
				if (cl.IndexOf("CM", StringComparison.Ordinal) >= 0 && cl.Length < 12) continue;
				if (cl.IndexOf("分", StringComparison.Ordinal) >= 0 && cl.Length < 6) continue;
				bool isLabel = cl.IndexOf("激活时", StringComparison.Ordinal) >= 0 || cl.IndexOf("打出时", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("回合轮替", StringComparison.Ordinal) >= 0 || cl.IndexOf("轮次结束", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("游戏结束", StringComparison.Ordinal) >= 0 || cl.IndexOf("没有能力", StringComparison.Ordinal) >= 0;
				// 能力标签，或明显是描述正文（含动作词且够长）
				bool isBody = cl.Length >= 8 && (cl.IndexOf("获得", StringComparison.Ordinal) >= 0 || cl.IndexOf("产下", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("抽", StringComparison.Ordinal) >= 0 || cl.IndexOf("塞", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("弃", StringComparison.Ordinal) >= 0 || cl.IndexOf("移动", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("激活", StringComparison.Ordinal) >= 0 || cl.IndexOf("抓", StringComparison.Ordinal) >= 0
					|| cl.IndexOf("缓存", StringComparison.Ordinal) >= 0 || cl.IndexOf("弃除", StringComparison.Ordinal) >= 0);
				if (!isLabel && !isBody) continue;
				if (!parts.Contains(cl)) parts.Add(cl);
				if (parts.Count >= 3) break;
			}
			return parts.Count == 0 ? "" : string.Join(" ", parts.ToArray());
		}






	// 卡牌能力"类型"（来自 lionfish/wingspan_cards.json 的 is_* 标记）
	private static readonly Dictionary<int, string> CardTags = new Dictionary<int, string>();
	private static bool CardTagsLoaded = false;

	private static void LoadCardTags()
	{
		if (CardTagsLoaded) return;
		CardTagsLoaded = true;
		try
		{
			string p = Path.Combine(OutDir, "wingspan_cards.json");
			if (!File.Exists(p)) return;
			using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p)))
			{
				if (!doc.RootElement.TryGetProperty("dlcs", out var dlcs)) return;
				foreach (var dlc in dlcs.EnumerateObject())
				{
					if (!dlc.Value.TryGetProperty("birds", out var birds)) continue;
					foreach (var b in birds.EnumerateArray())
					{
						int id;
						if (!b.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out id)) continue;
						var tags = new List<string>();
						void Tag(string key, string cn)
						{
							if (b.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True) tags.Add(cn);
						}
						// 术语取自游戏卡牌正文原话
						Tag("is_predator", "掠食");      // 官方术语
						Tag("is_tucking", "塞牌");
						Tag("is_flocking", "群飞");
						Tag("is_caching_food", "储存");
						Tag("gives_bonus", "奖励卡");
						Tag("is_flightless", "不会飞");
						CardTags[id] = tags.Count == 0 ? "无类型标记" : string.Join("/", tags.ToArray());
					}
				}
			}
		}
		catch { }
	}

	private static string CardTagsOf(int id)
	{
		LoadCardTags();
		string t;
		return CardTags.TryGetValue(id, out t) ? t : "";
	}






	// 找到某张卡的 BirdCardView（按 GO 名匹配）
	private static nint FindCardView(int id)
	{
		if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
		string en;
		if (!BirdEn.TryGetValue(id, out en) || string.IsNullOrEmpty(en)) return 0;
		string goName = en + "(Clone)";
		nint vcls = ClassAny("", "BirdCardView");
		if (!Ok(vcls)) return 0;
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint v in FindAllOf(vcls))
		{
			if (!Ok(v) || !InHier(v)) continue;
			if ((SafeName(getName, getGoOf(v)) ?? "") != goName) continue;
			return v;
		}
		return 0;
	}

	// 触发时机 term（UI/ActionType/xxx）→ (颜色, 时机中文)
	private static void MapTiming(string term, out string color, out string timing)
	{
		color = ""; timing = "";
		string t = term ?? "";
		if (t.IndexOf("Activated", StringComparison.Ordinal) >= 0) { color = "棕色"; timing = "激活时"; return; }
		if (t.IndexOf("Played", StringComparison.Ordinal) >= 0) { color = "白色"; timing = "打出时"; return; }
		if (t.IndexOf("Between", StringComparison.Ordinal) >= 0 || t.IndexOf("RoundTransition", StringComparison.Ordinal) >= 0 || t.IndexOf("Transition", StringComparison.Ordinal) >= 0)
		{ color = "粉色"; timing = "回合轮替时"; return; }
		if (t.IndexOf("RoundEnd", StringComparison.Ordinal) >= 0 || t.IndexOf("EndOfRound", StringComparison.Ordinal) >= 0
			|| t.IndexOf("RoundScoring", StringComparison.Ordinal) >= 0 || t.IndexOf("Scoring", StringComparison.Ordinal) >= 0)
		{ color = "绿色"; timing = "轮次结束"; return; }
		if (t.IndexOf("GameEnd", StringComparison.Ordinal) >= 0) { color = "黄色"; timing = "游戏结束"; return; }
		if (t.IndexOf("Deck", StringComparison.Ordinal) >= 0 && t.IndexOf("End", StringComparison.Ordinal) >= 0) { color = "绿色"; timing = "轮次结束"; return; }
		// header 为空: 不造"未知/无能力",让调用方只输出类型+正文
		if (t.Length == 0) { color = ""; timing = ""; return; }
		// 兜底：取 term 末段
		int sl = t.LastIndexOf('/');
		color = "未知"; timing = sl >= 0 ? t.Substring(sl + 1) : t;
	}

	// 组合一行能力描述：棕色能力：猛禽|激活时：正文
	internal static string PowerLinePub(int id) { try { return PowerLine(id) ?? ""; } catch { return ""; } }

	private static string PowerLine(int id)
	{
		LoadAbilityCache();
		var tags = CardTagsOf(id);
		string body = "";
		string headerTerm = "";

		nint v = FindCardView(id);
		if (Ok(v))
		{
			nint ph = CompOfField(v, "BirdPowerHeader");
			if (Ok(ph)) headerTerm = PropString(ph, "mTerm") ?? "";
			nint tm = CompOfField(v, "BirdPowerTextMesh");
			if (Ok(tm))
			{
				int off;
				if (FieldOff(RP(tm), "m_text", out off))
				{
					string raw = Str(P(tm, off));
					if (!string.IsNullOrEmpty(raw)) body = CleanRich(raw).Trim();
				}
			}
		}
		if (string.IsNullOrEmpty(body))
		{
			string cached;
			if (AbilityCache.TryGetValue(id, out cached)) body = cached;
		}
		if (string.IsNullOrEmpty(body) && string.IsNullOrEmpty(headerTerm)) return "";

		string color, timing;
		MapTiming(headerTerm, out color, out timing);
		var sb = new StringBuilder();
		bool hasTiming = !string.IsNullOrEmpty(timing);
		if (hasTiming) sb.Append(color).Append("能力: ");
		if (!string.IsNullOrEmpty(tags) && tags != "无类型标记") sb.Append(tags).Append(hasTiming ? "|" : ": ");
		if (hasTiming) sb.Append(timing).Append(": ");
		sb.Append(body);
		return sb.ToString();
	}



	private static string SpriteToFoodSafe(nint die)
	{
		try
		{
			int roff;
			if (!FieldOff(RP(die), "Renderer", out roff)) return "?";
			nint img = P(die, roff);
			if (!Ok(img)) return "?";
			nint gs2 = il2cpp_class_get_method_from_name(RP(img), "get_sprite", 0);
			if (gs2 == 0) return "?";
			nint spr = il2cpp_runtime_invoke(gs2, img, null, out nint e2);
			if (!Ok(spr)) return "?";
			nint sprCls = ClassAny("UnityEngine", "Sprite");
			nint gn = il2cpp_class_get_method_from_name(sprCls, "get_name", 0);
			if (gn == 0) return "?";
			string nm = SafeName(gn, spr) ?? "";
			string t = nm.ToLowerInvariant();
			var faces = new List<string>();
			if (t.IndexOf("vertebrate") >= 0 || t.IndexOf("vrt") >= 0 || t.IndexOf("invert") >= 0 || t.IndexOf("interverb") >= 0)
				faces.Add("虫");
			if (t.IndexOf("seed") >= 0) faces.Add("麦");
			if (t.IndexOf("fruit") >= 0) faces.Add("果");
			if (t.IndexOf("fish") >= 0) faces.Add("鱼");
			if (t.IndexOf("rodent") >= 0) faces.Add("鼠");
			if (t.IndexOf("nectar") >= 0) faces.Add("蜜");
			return faces.Count == 0 ? ("?" + nm) : string.Join("|", faces.ToArray());
		}
		catch { return "?"; }
	}




	// 基础行动撤销: 退出当前动作面板,回到"未花费行动"状态
	private static string UiUndoAction()
	{
		nint d = CurrentDecision();
		string cn = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
		if (cn.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0)
			return "undo: 已经在选行动阶段,无需撤销";
		if (cn.Length == 0)
			return "undo: 当前没有决策（可能在动画/全屏层）,先 wait 或 accept";
		nint me = MyPlayerObj();
		int before = Ok(me) ? FI(me, "TokensLeft") : -1;
		var sb = new StringBuilder("undo: 从 " + cn + " 撤销");
		string r = UiClickGo("BACK");
		sb.Append(Environment.NewLine + "  BACK → " + (r ?? "").Replace(Environment.NewLine, " ").Trim());
		System.Threading.Thread.Sleep(700);
		nint d2 = CurrentDecision();
		string cn2 = Ok(d2) ? (SafeClassName(RP(d2)) ?? "") : "";
		int after = Ok(me) ? FI(me, "TokensLeft") : -1;
		bool okState = cn2.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0;
		bool okTokens = (before < 0 || after < 0 || after == before);
		if (okState && okTokens)
		{
			sb.Append(Environment.NewLine + "  → 已回到选行动（剩余动作 " + before + "→" + after + ",未消耗）");
			// 只输出 L1 全局信息（已包含当前局面和可做行动）
			string l1 = UiL1();
			if (!string.IsNullOrEmpty(l1)) sb.Append(Environment.NewLine + l1);
			return sb.ToString();
		}
		if (okState && !okTokens)
			sb.Append(Environment.NewLine + "  ⚠ 已回选行动,但动作数变化（" + before + "→" + after + "）,可能已被消耗");
		else
			sb.Append(Environment.NewLine + "  ⚠ 撤销后仍在 " + (cn2.Length == 0 ? "无决策" : cn2));
		return sb.ToString();
	}














	private static string Grab(string s, string a, string b)
	{
		int i = s.IndexOf(a);
		if (i < 0) return "";
		i += a.Length;
		int j = s.IndexOf(b, i);
		if (j < 0) return "";
		return s.Substring(i, j - i);
	}






	// 扩展包开关：直接改 CustomGameMenuSettingsVariant 的 Use* 字段（DLCUsageType: 0未购买/1禁用/2启用）
	private static readonly string[][] DlcFields = new string[][]
	{
		new string[] { "base",    "UseBaseGame" },
		new string[] { "ss",      "UseSwiftStart" },
		new string[] { "ee",      "UseEuropeanExpansion" },
		new string[] { "oe",      "UseOceaniaExpansion" },
		new string[] { "asia",    "UseAsiaExpansion" },
		new string[] { "british", "UseBritishBirdsFanPack" },
		new string[] { "aaa",     "UseAdditionalAsianAviansFanPack" },
		new string[] { "bce",     "UseBirdsOfContinentalEuropeFanPack" },
		new string[] { "usa",     "UseBirdsOfUSAFanPack" },
	};

	private static nint FindVariant()
	{
		nint cls = ClassAny("", "CustomGameMenuSettingsVariant");
		if (cls == 0) return 0;
		foreach (nint o in FindAllOf(cls)) if (Ok(o) && InHier(o)) return o;
		return 0;
	}

	// 当前账号实际拥有的扩展（其他非强制不要选）
	private static readonly string[] OwnedDlcs = new string[] { "base", "ss", "ee", "oe" };

	private static readonly string[][] DlcToggles = new string[][]
	{
		new string[] { "base",    "_baseToggle" },
		new string[] { "ss",      "_SSToggle" },
		new string[] { "ee",      "_EEToggle" },
		new string[] { "oe",      "_OEToggle" },
		new string[] { "asia",    "_AEToggle" },
		new string[] { "aaa",     "_AAAToggle" },
		new string[] { "british", "_BBToggle" },
		new string[] { "bce",     "_BoCEToggle" },
		new string[] { "usa",     "_BoUSAToggle" },
	};


	// 读/写 Toggle 的 isOn
	private static bool ToggleGet(nint t)
	{
		if (!Ok(t)) return false;
		int off;
		if (FieldOff(RP(t), "m_IsOn", out off)) return I(t, off) != 0;
		nint g = il2cpp_class_get_method_from_name(RP(t), "get_isOn", 0);
		if (g == 0) return false;
		nint r = il2cpp_runtime_invoke(g, t, null, out nint e);
		return Ok(r) && (r.ToInt32() & 0xFF) != 0;
	}



	// Toggle 是否可交互（未购买的 DLC 通常 interactable=false / 灰色）
	private static bool ToggleInteractable(nint t)
	{
		if (!Ok(t)) return false;
		int off;
		if (FieldOff(RP(t), "m_Interactable", out off)) return I(t, off) != 0;
		return true;   // 读不到就当可交互
	}


















	// 找真正活着的 CustomGameMenu_Screen：优先从 ChooseExpansionsButton.owner 反查
	private static nint FindRealScreen()
	{
		try
		{
			nint cls = ClassAny("", "ChooseExpansionsButton");
			if (cls != 0)
			{
				foreach (nint o in FindAllOf(cls))
				{
					if (!Ok(o) || !InHier(o)) continue;
					int off;
					if (!FieldOff(RP(o), "owner", out off)) continue;
					nint s = P(o, off);
					if (Ok(s) && InHier(s)) return s;
				}
			}
			// 退：FindAllOf
			nint c2 = ClassAny("", "CustomGameMenu_Screen");
			if (c2 != 0)
			{
				foreach (nint o in FindAllOf(c2)) if (Ok(o) && InHier(o)) return o;
			}
		}
		catch { }
		return 0;
	}


	// ============ 对局设置工具（match_setting）：只做座位 ============
	// 流程：检测页面 → 读当前 → 设置座位/颜色 → 刷新UI → 读回验证
	private static readonly string[] SeatTypeNames = new string[] { "空", "真人", "简单AI", "普通AI", "困难AI" };
	private static readonly string[] ColorNames = new string[] { "蓝", "红", "绿", "黄", "紫", "深红", "靛蓝" };


	// 读一个座位的当前类型/颜色（用 getter）

	// 诊断：面板 getter 的返回值解析
	// 从面板的 Image 字段读 sprite 名（UI 显示什么就是什么）
	private static string SpriteOfField(nint panel, string field)
	{
		try
		{
			int off;
			if (!FieldOff(RP(panel), field, out off)) return "(无字段)";
			nint img = P(panel, off);
			if (!Ok(img)) return "(空)";
			nint gs = il2cpp_class_get_method_from_name(RP(img), "get_sprite", 0);
			if (gs == 0) return "(无sprite)";
			nint spr = il2cpp_runtime_invoke(gs, img, null, out nint e);
			if (!Ok(spr)) return "(null)";
			nint gn = il2cpp_class_get_method_from_name(RP(spr), "get_name", 0);
			if (gn == 0) return "(无名)";
			return SafeName(gn, spr) ?? "(?)";
		}
		catch { return "(异常)"; }
	}










	// 我方食物总数（掠食结果判定用：掷骰前后比总量，增了就是抓到并缓存了）
	// 【权威付蛋花费】PlayBird_Decision._currentData(BirdPayment).EggsCost / EggPay.Count
	// 槽位表只是估算；真的应付几颗、已付几颗，以游戏数据为准
	internal static bool ReadBirdPayment(nint d, out int eggsCost, out int eggsPaid)
	{
		eggsCost = -1; eggsPaid = -1;
		try
		{
			int off;
			if (!FieldOffDeep(d, "_currentData", out off)) return false;
			nint pd = P(d, off);
			if (!Ok(pd)) return false;
			nint bp = FieldObj(pd, "BirdPayment");
			if (!Ok(bp)) return false;
			if (FieldOffDeep(bp, "EggsCost", out off)) eggsCost = I(bp, off);
			if (FieldOffDeep(bp, "EggPay", out off))
			{
				nint lst = P(bp, off);
				if (Ok(lst)) eggsPaid = I(lst, 12);
			}
		}
		catch { return false; }
		return eggsCost >= 0;
	}

	private static int MyFoodTotal()
	{
		int sum = 0;
		try
		{
			nint pl = MyPlayerObj();
			if (!Ok(pl)) return 0;
			nint pf = FieldObj(pl, "_pf");
			if (!Ok(pf)) return 0;
			string[] names = { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
			foreach (string nm in names)
			{
				int off;
				if (!FieldOff(RP(pf), nm, out off)) continue;
				int key = I(pf, off);
				int hid = I(pf, off + 4);
				int v = key ^ hid;
				int fake = I(pf, off + 12);
				if (v < 0 || v > 20) v = fake;
				if (v > 0) sum += v;
			}
		}
		catch { }
		return sum;
	}




	private static nint StrBox(string s)
	{
		try { return il2cpp_string_new(s); }
		catch { return 0; }
	}


	// 崩溃取证：把「最后一次正在做什么」写到 last-op.txt（只在变化时写，开销可忽略）。
	// 原生崩溃抓不到托管栈，这个文件就是事后唯一的线索。
	[ThreadStatic] private static string _lastBread;
	internal static void Bread(string s)
	{
		if (s == _lastBread) return;
		_lastBread = s;
		try { System.IO.File.WriteAllText(System.IO.Path.Combine(OutDir, "last-op.txt"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); } catch { }
	}
	
	// 每 250ms 全局扫一遍 MonoBehaviour 是主线程最危险的动作：
	// 存档加载 / 场景切换时对象正在销毁，扫到残骸再 InHier() 就会在原生层崩（UnityPlayer 无符号栈）。
	// 找"当前决策对象": 先验缓存,失效才全量扫。
	[ThreadStatic] private static nint _decCache;

	private static nint CurrentDecision()
	{
		if (Ok(_decCache) && PlausibleObj(_decCache))
		{
			try
			{
				if (InHier(_decCache))
				{
					string cc0 = SafeClassName(RP(_decCache)) ?? "";
					if (cc0.IndexOf("_Decision", StringComparison.Ordinal) >= 0 && !IsStaleDraftDecision(cc0)) return _decCache;
				}
			}
			catch { }
		}
		else _decCache = 0;
		nint mb = ClassAny("UnityEngine", "MonoBehaviour");
		if (mb == 0) return 0;
		foreach (nint c in FindAllOf(mb))
		{
			if (!Ok(c)) continue;
			string cn = SafeClassName(RP(c)) ?? "";
			if (cn.IndexOf("_Decision", StringComparison.Ordinal) < 0) continue;
			if (!InHier(c)) continue;
			if (IsStaleDraftDecision(cn)) continue;
			return c;
		}
		return 0;
	}




















	// 公共版：按 id 点我方鸟卡
	private static string ClickBirdByIdPub(int id)
	{
		// 优先和开局选牌一致：按 <枚举名>(Clone) 找 GO，再走 clickgo 的组件派发
		try
		{
			if (BirdEn.Count == 0) LoadEnum("BirdName", BirdEn);
			string en;
			if (BirdEn.TryGetValue(id, out en) && !string.IsNullOrEmpty(en))
			{
				string r = UiClickGo(en + "(Clone)");
				if (r != null && r.IndexOf("没找到", StringComparison.Ordinal) < 0 && r.IndexOf("失败", StringComparison.Ordinal) < 0)
					return "clickgo " + r.Replace(Environment.NewLine, " ");
			}
		}
		catch { }
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "无 BirdCardView";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c) || !InHier(c)) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
			nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
			if (m == 0) return "无 OnPointerClick";
			il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
			return "click " + nm + " exc=" + e.ToString("X");
		}
		return "没找到 id=" + id;
	}

	// 能力待处理提示（供各动作返回时附带）
	private static string AbilityHint()
	{
		nint d = CurrentDecision();
		if (!Ok(d)) return "";
		string cls = SafeClassName(RP(d)) ?? "";
		if (cls.IndexOf("ChooseAction", StringComparison.Ordinal) >= 0) return "";
		if (cls.IndexOf("WaitForOtherPlayer", StringComparison.Ordinal) >= 0) return "";
		return Environment.NewLine + "[能力待处理] " + cls + " → 先 ability_settle() 看窗口；可 ability_settle(action=settle) 自动处理,或 ability_settle(action=bird:/card:/skip/next) 手动";
	}


	// ================= 激活能力窗口登记表 =================
	internal static class AbilTable
	{
		// 类名 | 类别 | 操作提示
		internal static readonly string[][] Rows = new string[][]
		{
			// 类名 | 类别 | 处理方式 | 建议调用
			new string[] { "AllPlayersDrawABirdFromDeck_Decision", "能力(全量抽)", "所有玩家从牌库抽1张,可选触发/跳过", "触发: pressfield:ToggleYes → clickgo:NEXT；跳过: ability_settle(action=skip)" },
			new string[] { "DrawBirdsFromDeck_Decision", "能力(抽牌)", "从牌堆抽1张", "dec:OnDeckSelected → clickgo:NEXT" },
			new string[] { "Gain1FoodFromSupply_Decision", "能力(拿食)", "从供应堆获得1个指定食物,✓/✗可选", "触发: pressfield:toggleYes → clickgo:NEXT；跳过: ability_settle(action=skip)" },
			new string[] { "BaseYesNo_Decision", "能力(通用对错)", "通用 ✓/✗ 确认基类", "pressfield:toggleYes|toggleNo（小写）或 ToggleYes|ToggleNo（大写）→ clickgo:NEXT" },
			new string[] { "LayEggOnCurrentBird_Decision", "能力(产蛋)", "在当前鸟上产1蛋,目标唯一", "✓默认已选,dec:AcceptButtonClicked() 或 clickgo:NEXT" },
			new string[] { "MoveBirdToOtherHabitat_Decision", "能力(移鸟)", "把最右侧的鸟移到另一栖息地", "pressfield:ToggleForest|ToggleGrassland|ToggleWetland → clickgo:NEXT；移不动就 NEXT" },
			new string[] { "TuckACardFromHandToLayEggOnCurrentBird_Decision", "能力(塞牌+蛋)", "塞1张手牌到鸟下方再产1蛋", "ability_settle(action=hand:<id>) → ability_settle(action=bird:<id>)" },
			new string[] { "TuckACardFromDeckIfSmaller_Decision", "能力(捕猎)", "翻牌堆顶,翼展小于阈值则塞入", "翻面入口未解决（需真实点击）；可先 ability_settle(action=skip)" },
			new string[] { "DiscardBirds_Decision", "支付(弃牌)", "弃1张手牌换收益", "同一张卡点两次（选中+确认）→ clickgo:NEXT" },
			new string[] { "DiscardEggs_Decision", "支付(弃蛋)", "选一只带蛋的鸟支付", "先切到该鸟所在行 → clickbird:<id>" },
			new string[] { "DiscardNectarOrEggToGainCard_Decision", "支付(换卡)", "用蛋/花蜜换1张卡", "默认已选弃蛋,直接 clickgo:NEXT" },
			new string[] { "RequirementNotFulfilled_Decision", "无收益", "能力无法执行", "clickgo:NEXT 关闭" },
			new string[] { "LayEggsOnMats_Decision", "基础(下蛋)", "下蛋面板", "clickbird:<id> 逐只放满 → clickgo:NEXT" },
			new string[] { "LayEggs_Decision", "基础(下蛋)", "下蛋选行", "clickbird:<id> 或 clickgo:NEXT" },
			new string[] { "GainFoodFromBirdFeeder_Decision", "基础(取食)", "取食面板", "pickdie:<i> → clickgo:NEXT" },
			new string[] { "DrawBirds_Decision", "基础(抽牌)", "抽牌面板", "托盘 clickview:<前缀>；牌堆 dec:OnDeckSelected；NEXT" },
			new string[] { "ChooseAction_Decision", "非能力", "选行动阶段", "点对应栖息地动作" },
			new string[] { "WaitForOtherPlayer_Decision", "非能力", "等对手", "无需操作" }
		};

		internal static string[] Lookup(string cls)
		{
			if (string.IsNullOrEmpty(cls)) return null;
			foreach (string[] r in Rows)
				if (cls.IndexOf(r[0], StringComparison.Ordinal) >= 0) return r;
			return null;
		}

	}

	// 供应堆取食窗口摘要（给模型填 foods）
	private static string SupplyFoodSummary(nint d)
	{
		int off;
		bool supply = FieldOffDeep(d, "chosenFoodButtons", out off) || FieldOffDeep(d, "availableFoodTypes", out off);
		if (!supply) return null;
		int amount = -1, chosen = -1;
		if (FieldOffDeep(d, "amount", out off)) amount = I(d, off);
		// chosenFoodButtons 是六个按钮（Count 恒 6），已选数看 foodGain
		if (FieldOffDeep(d, "foodGain", out off)) chosen = Quota.FoodSum(P(d, off));
		var avail = new List<string>();
		if (FieldOffDeep(d, "availableFoodTypes", out off))
		{
			nint arr = P(d, off);
			if (Ok(arr))
			{
				string[] n = { "?", "虫", "麦", "果", "鱼", "鼠", "虫|麦", "蜜", "蜜|果", "蜜|麦" };
				int c = I(arr, 12);
				for (int i = 0; i < c && i < 12; i++)
				{
					int ft = I(arr, 16 + i * 4);
					avail.Add(ft >= 0 && ft < n.Length ? n[ft] : ("?" + ft));
				}
			}
		}
		return "供应堆取食: 已选 " + chosen + "/" + amount + "  可选: " + (avail.Count == 0 ? "—" : string.Join("/", avail.ToArray()))
			+ Environment.NewLine + "  用 ability_settle(action=settle, foods=[\"果\",\"麦\"]) 指定";
	}

	// ================= 激活能力窗口：读取 + 按模型指令操作 =================
	internal static class Ability
	{
		private static readonly string[] Keys = { "产下", "抽取", "抽一张", "抓", "获得", "支付", "选择", "放置", "激活", "弃", "跳过", "蛋", "食物", "卡" };

		internal static string SafePrompt()
		{
			foreach (string k in Keys)
			{
				string t = FindPromptText(k);
				if (t != null) return t.Replace("\n", " ").Trim();
			}
			return "（没读到提示文本）";
		}

		internal static string ListMyBirds()
		{
			nint me = MyPlayerObj();
			if (!Ok(me)) return "?";
			var sb = new StringBuilder();
			string[] tracks = { "_hf", "_hg", "_hw" };
			string[] names = { "森林", "草原", "湿地" };
			for (int i = 0; i < 3; i++)
			{
				nint t = FieldObj(me, tracks[i]);
				if (!Ok(t)) continue;
				foreach (nint b in Objs(FP(t, "Birds")))
				{
					if (!PlausibleObj(b)) continue;   // 野指针直接跳过，别让它进 FieldOff
					int id = BirdId(b);
					if (id <= 0) continue;
					if (sb.Length > 0) sb.Append(" / ");
					sb.Append(names[i]).Append(':').Append(BirdZh(id)).Append('_').Append(id);
				}
			}
			return sb.Length == 0 ? "—" : sb.ToString();
		}

		internal static string Info()
		{
			nint d = CurrentDecision();
			if (!Ok(d)) return "当前没有决策窗口（不在能力结算中）。可以用 wait_turn 等待。";
			string cls = SafeClassName(RP(d)) ?? "?";
			// 窗口分类：出牌流程 / 打出时能力 / 普通能力窗，便于后续把 settle 嵌进 play_bird
			string kind0 = Settle.WindowKind(cls);
			var sb = new StringBuilder("能力窗口: " + cls + (kind0.Length > 0 ? "  [类别: " + kind0 + "]" : ""));
			string sv = SkipVerify(cls);
			if (sv.Length > 0) sb.Append(Environment.NewLine + sv);
			sb.Append(Environment.NewLine + "提示(HUD,可能是上一步残留,仅参考): " + SafePrompt());
			string sup = SupplyFoodSummary(d);
			if (sup != null) sb.Append(Environment.NewLine + sup);
			string egg = Settle.EggSummary(d);
			// 出牌流程：把 _currentState（状态机）的字段也 dump 出来，那里才有「两个选项按钮」
			try
			{
				if (Settle.WindowKind(cls) == "出牌流程" || Settle.WindowKind(cls) == "打出时能力")
				{
					nint st0 = Settle.CurrentPlayBirdStatePublic(d);
					if (Ok(st0))
					{
						sb.Append(Environment.NewLine + "状态机字段(" + (SafeClassName(RP(st0)) ?? "?") + "):");
						AppendFieldsAll(sb, st0, 8);
					}
				}
			}
			catch { }
			if (egg != null) sb.Append(Environment.NewLine + egg);
			sb.Append(Environment.NewLine + "关键字段:");
			AppendFieldsAll(sb, d, 12);
			sb.Append(Environment.NewLine + "可点鸟: " + ListMyBirds());
			nint me = MyPlayerObj();
			int[] hand = Ok(me) ? Ints(FP(me, "BirdCards")) : new int[0];
			if (hand.Length == 0 && HandCache.TryGetValue(MyColor, out var hc)) hand = hc;
			sb.Append(Environment.NewLine + "手牌: " + (hand.Length == 0 ? "—" : IdsBird(hand)));
			var tracks = new StringBuilder();
			if (Ok(me))
			{
				string[] tk = { "_hf", "_hg", "_hw" };
				for (int i = 0; i < 3; i++)
				{
					nint t = FieldObj(me, tk[i]);
					if (!Ok(t)) continue;
					var bl = Objs(FP(t, "Birds"));
					tracks.Append(" 行" + i + "鸟" + bl.Count);
				}
			}
			sb.Append(Environment.NewLine + "栖息地概览:" + tracks);
			if (cls.IndexOf("MoveBirdToOtherHabitat", StringComparison.Ordinal) >= 0)
			{
				sb.Append(Environment.NewLine + "目的地选项:");
				foreach (string fld in new string[] { "ToggleForest", "ToggleGrassland", "ToggleWetland" })
				{
					int off;
					if (!FieldOffDeep(d, fld, out off)) { sb.Append(" " + fld + "=无字段"); continue; }
					nint tg = P(d, off);
					if (!Ok(tg)) { sb.Append(" " + fld + "=空"); continue; }
					int o1, o2;
					bool on = FieldOff(RP(tg), "m_IsOn", out o1) && I(tg, o1) != 0;
					bool inter = FieldOff(RP(tg), "m_Interactable", out o2) ? (I(tg, o2) != 0) : true;
					sb.Append(" " + fld.Replace("Toggle", "") + "[" + (inter ? "可选" : "禁用") + (on ? ",已选" : "") + "]");
				}
			}
			// 通用对错窗口检测（大小写两种命名）
			int tOff;
			string tgName = "";
			if (FieldOffDeep(d, "ToggleYes", out tOff)) tgName = "ToggleYes";
			else if (FieldOffDeep(d, "toggleYes", out tOff)) tgName = "toggleYes";
			if (tgName.Length > 0)
			{
				int sOff;
				string stateName = "";
				if (FieldOffDeep(d, "take", out sOff)) stateName = "take=" + (I(d, sOff) != 0 ? "是" : "否");
				else if (FieldOffDeep(d, "isYesChosen", out sOff)) stateName = "isYesChosen=" + (I(d, sOff) != 0 ? "是" : "否");
				sb.Append(Environment.NewLine + "对错开关: " + tgName + "  " + stateName
					+ Environment.NewLine + "  触发: pressfield:" + tgName + " → clickgo:NEXT；跳过: ability_settle(action=skip)");
			}
			string[] row0 = AbilTable.Lookup(cls);
			if (row0 == null && cls.IndexOf("Decision", StringComparison.Ordinal) >= 0)
			{
				sb.Append(Environment.NewLine + "[结构推断]" + UiDecApi().Replace("decapi[" + cls + "]", "").Replace(Environment.NewLine, Environment.NewLine));
			}
			string[] row = row0;
			sb.Append(Environment.NewLine + "登记表: " + (row == null ? "未登记（新能力,需要确认处理方式）" : "[" + row[1] + "] " + row[2] + "\n建议调用: " + row[3]));
			sb.Append(Environment.NewLine + "操作: ability_settle(action=settle | skip | next | bird:<id> | hand:<id> | card:<序号> | submit)");
			return sb.ToString();
		}

		internal static string Do(string cmd)
		{
			cmd = (cmd ?? "").Trim();
			nint d = CurrentDecision();
			string cls = Ok(d) ? (SafeClassName(RP(d)) ?? "") : "";
			if (cmd.Length == 0) return Info();
			// 按字段按下（field:_rollButton / field:_cacheToggle ...）
			if (cmd.StartsWith("field:", StringComparison.Ordinal))
			{
				string fld = cmd.Substring(6).Trim();
				if (fld.Length == 0) return "field: 需要字段名,如 field:_rollButton";
				string r = Settle.PressFieldOn(d, fld);
				return "按字段 " + fld + " → " + r + Environment.NewLine + Info();
			}
			// 选玩家: ability_settle(action="player:3")
			if (cmd.StartsWith("player:", StringComparison.Ordinal))
			{
				string want = cmd.Substring(7).Trim();
				string r = Settle.SelectPlayer(d, want);
				return "选玩家 " + want + " → " + r + Environment.NewLine + Info();
			}
			// 按索引点蛋槽（LayEggsOnCurrentBird 这类要点 eggs[] 里的 Image，不是点鸟）
			if (cmd.StartsWith("eggslot:", StringComparison.Ordinal))
			{
				int idx;
				if (!int.TryParse(cmd.Substring(8).Trim(), out idx)) return "eggslot: 需要索引,如 eggslot:0";
				string r = Settle.ClickEggSlot(d, idx);
				return "点蛋槽 " + idx + " → " + r + Environment.NewLine + Info();
			}
			// 【一次性二分探针】probe0..probe3 逐个调用，进程死在哪个就是哪个函数
			if (cmd.StartsWith("probe", StringComparison.Ordinal))
			{
				int k = cmd.Length > 5 ? (cmd[5] - '0') : 0;
				switch (k)
				{
					case 0: return "probe0 提示: " + SafePrompt();
					case 1: { var b = new StringBuilder(); AppendFieldsAll(b, d, 20); return "probe1 深层字段:" + b; }
					case 2: return "probe2 可点鸟: " + ListMyBirds();
					case 3: return "probe3 反推:" + UiDecApi();
				}
				return "probe: k 只能是 0/1/2/3";
			}
			try
			{
				if (cmd == "skip") return UiSkipAbility() + Environment.NewLine + Info();
			// 回合/轮次横幅：发空格（和 wait_turn 里 accept 同一条路）
			if (cmd == "space" || cmd == "c" || cmd == "banner" || cmd == "continue")
			{
				string cr = UiAcceptFast();
				return "按 空格 → " + cr + Environment.NewLine + Info();
			}
				if (cmd == "next" || cmd == "accept")
				{
					// 有些面板的确认按钮是 MC AcceptButton 而不是全局 MC NEXT。
					// next 找不到 NEXT 时自动退化到 AcceptButton；accept 直接优先按它。
					string nr = UiClickGo("NEXT") ?? "";
					bool nextOk = nr.IndexOf("没找到", StringComparison.Ordinal) < 0 && nr.IndexOf("not found", StringComparison.OrdinalIgnoreCase) < 0;
					if (cmd == "accept" || !nextOk)
					{
						string ar = UiClickGo("AcceptButton") ?? "";
						if (ar.IndexOf("没找到", StringComparison.Ordinal) < 0)
							return (cmd == "accept" ? "AcceptButton 已点击" : "NEXT 没找到,已改点 AcceptButton") + " → " + ar.Replace(Environment.NewLine, " ") + Environment.NewLine + Info();
						string mr = Settle.PressMethodOn(d, "AcceptButtonClicked");
						return "确认按钮尝试完成: NEXT=" + nr.Replace(Environment.NewLine, " ") + " / AcceptButton=" + ar.Replace(Environment.NewLine, " ") + " / AcceptButtonClicked=" + mr + Environment.NewLine + Info();
					}
					return "NEXT 已点击" + Environment.NewLine + Info();
				}
				if (cmd == "submit") { Cmd("Submit", Ok(d) ? d : 0); System.Threading.Thread.Sleep(600); return "Submit 已调用" + Environment.NewLine + Info(); }
				if (cmd.StartsWith("hand:"))
				{
					int hid;
					if (!int.TryParse(cmd.Substring(5).Trim(), out hid)) return "ability: hand: 需要手牌 id";
					nint meH = MyPlayerObj();
					var handSet = new HashSet<int>();
					if (Ok(meH)) foreach (int x in Ints(FP(meH, "BirdCards"))) handSet.Add(x);
					if (HandCache.TryGetValue(MyColor, out var hc2)) foreach (int x in hc2) handSet.Add(x);
					if (!handSet.Contains(hid)) return "ability: 手牌里没有 id=" + hid + "（现有 " + string.Join(",", new List<int>(handSet).ConvertAll(x => BirdZh(x) + "_" + x).ToArray()) + "）";
					return "点手牌 → " + ClickBirdByIdPub(hid) + Environment.NewLine + Info();
				}
				if (cmd.StartsWith("bird:"))
				{
					int id;
					if (!int.TryParse(cmd.Substring(5).Trim(), out id)) return "ability: bird: 需要 id";
					string viaDec = SelectBirdViaDecision(id);
					if (!viaDec.StartsWith("fail")) return "点鸟 → " + viaDec + Environment.NewLine + Info();
					// 不回退到 UI 点击：在复杂窗口里派发 OnPointerClick 会 AV 崩溃
					return "点鸟失败: " + viaDec + "（已阻止 UI 点击以免崩溃；用 command: meths 看该窗口有哪些选择方法）" + Environment.NewLine + Info();
				}
				if (cmd.StartsWith("card:"))
				{
					int idx;
					if (!int.TryParse(cmd.Substring(5).Trim(), out idx)) return "ability: card: 需要序号";
					return "选卡 → " + SelectCardByIndex(idx) + Environment.NewLine + Info();
				}
				return "ability: 不认识的指令 " + cmd;
			}
			catch (Exception ex) { return "ability 异常: " + ex.GetType().Name + " " + ex.Message; }
		}

		private static void Cmd(string method, nint d)
		{
			if (!Ok(d)) return;
			nint m = il2cpp_class_get_method_from_name(RP(d), method, 0);
			if (m == 0) return;
			il2cpp_runtime_invoke(m, d, null, out nint e);
		}

		// 优先用决策自己的 OnBirdSelected(BirdCardView) 选鸟，避免直接派发 UI 点击
		// 卡名是否对应某个鸟 id: 包含 "_<id>",且该数字后面不是数字
		internal static bool NameMatchesId(string nm, int id)
		{
			if (string.IsNullOrEmpty(nm)) return false;
			string key = "_" + id;
			int at = nm.LastIndexOf(key, StringComparison.Ordinal);
			if (at < 0) return false;
			int next = at + key.Length;
			if (next < nm.Length && char.IsDigit(nm[next])) return false;
			return true;
		}
	
		internal static string SelectBirdViaDecision(int id)
		{
			nint d = CurrentDecision();
			if (!Ok(d)) return "fail: 无决策";
			nint m = 0;
			string used = "";
			foreach (string mn in new string[] { "OnBirdSelected", "OnBirdChosenFromHand", "OnCardSelected", "OnBirdClicked", "OnEggSelected", "SelectBird" })
			{
				nint mm = il2cpp_class_get_method_from_name(RP(d), mn, 1);
				if (mm != 0) { m = mm; used = mn; break; }
			}
			if (m == 0)
			{
				// 出牌流程的选鸟在状态机上（OnPlayOnBirdSelected），Decision 自身没有方法
				string po = Settle.SelectPlayOnBird(d, id);
				if (po != null && po.IndexOf("fail", StringComparison.Ordinal) < 0) return po;
				return "fail: 该窗口没有可用的选鸟方法（OnBirdSelected/OnCardSelected 等都没有）";
			}
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "fail: 无 BirdCardView";
			nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
			foreach (nint c in FindAllOf(cls))
			{
				if (!Ok(c) || !InHier(c)) continue;
				if ((SafeClassName(RP(c)) ?? "").IndexOf("BirdCardView", StringComparison.Ordinal) < 0) continue;
				string nm = SafeName(getName, getGoOf(c)) ?? "";
				if (!NameMatchesId(nm, id)) continue;
				il2cpp_runtime_invoke(m, d, new nint[1] { c }, out nint e);
				return used + "(" + nm + ") exc=" + e.ToString("X");
			}
			return "fail: 没找到 id=" + id + " 的鸟卡";
		}

		// 手牌/牌垫上的卡也编进来，导致 card:0 选到手上的牌。
		private static string SelectCardByIndex(int idx)
		{
			nint d = CurrentDecision();
			if (!Ok(d)) return "无决策";
			nint m = il2cpp_class_get_method_from_name(RP(d), "OnCardSelected", 1);
			if (m == 0) return "该窗口没有 OnCardSelected/1";
			nint cls = ClassAny("", "BirdCardView");
			if (cls == 0) return "无 BirdCardView";
			nint getTr = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Component"), "get_transform", 0);
			var trayViews = new List<nint>();
			foreach (nint c in FindAllOf(cls))
			{
				if (!PlausibleObj(c) || !InHier(c)) continue;
				nint tr = InvokeInstance0(getTr, c);
				if (!Ok(tr) || !AncestorNameContains(tr, "BirdTray", 6)) continue;
				trayViews.Add(c);
			}
			if (idx < 0 || idx >= trayViews.Count) return "场景 BirdTray 下只有 " + trayViews.Count + " 张卡,没有第 " + idx + " 张（若本窗口候选来自 cardsToChooseFrom,请用 picks=[卡id] 而不是 card:序号）";
			il2cpp_runtime_invoke(m, d, new nint[1] { trayViews[idx] }, out nint e);
			return "OnCardSelected(托盘#" + idx + ") exc=" + e.ToString("X");
		}
	}










	// ================= 能力链结算（Settle）=================
	// 从当前能力窗口开始，逐个处理，直到回到 ChooseAction / 无决策 / 回合交出

	// ================= 抽牌 v3：参数化 picks（数字=托盘id，rd=牌堆随机） =================



	// 统一读鸟的 id：明文 @8 为 0 时退混淆字段 idObscured
	// 重入保护：BirdId 里任何一步又走回 BirdId 就立刻返回 0，
	// 不然跨玩家窗口（CopyBrownPower...）会像当年 id 自递归那次一样把栈打爆。
	[ThreadStatic] private static bool InBirdId;
	private static int BirdId(nint bird)
	{
		if (InBirdId) return 0;
		InBirdId = true;
		try
		{
			int id = FI(bird, "id");        // 明文 id；部分鸟这里是 0
			if (id > 0) return id;
			int off;
			if (FieldOffDeep(bird, "idObscured", out off))
			{
				int hv = I(bird, off);
				int key = I(bird, off + 4);
				int v = hv ^ key;
				if (v > 0 && v < 100000) return v;
			}
		}
		catch { }
		finally { InBirdId = false; }
		return 0;
	}

	// 通用：按 id 点击鸟卡（跨动作器复用）
	internal static string ClickBirdGlobalPub(int id) { try { return ClickBirdByIdGlobal(id) ?? ""; } catch { return "异常"; } }

	private static string ClickBirdByIdGlobal(int id)
	{
		nint cls = ClassAny("", "BirdCardView");
		if (cls == 0) return "无 BirdCardView";
		nint getName = il2cpp_class_get_method_from_name(ClassAny("UnityEngine", "Object"), "get_name", 0);
		foreach (nint c in FindAllOf(cls))
		{
			if (!Ok(c) || !InHier(c)) continue;
			if (!Ok(RP(c))) continue;
			if ((SafeClassName(RP(c)) ?? "").IndexOf("CardView", StringComparison.Ordinal) < 0) continue;
			string nm = SafeName(getName, getGoOf(c)) ?? "";
			if (!nm.EndsWith("_" + id + "(Clone)", StringComparison.Ordinal)) continue;
			nint m = il2cpp_class_get_method_from_name(RP(c), "OnPointerClick", 1);
			if (m == 0) return "无 OnPointerClick";
			il2cpp_runtime_invoke(m, c, new nint[1] { MakePointerEventData() }, out nint e);
			return "click " + nm + " exc=" + e.ToString("X");
		}
		return "没找到 id=" + id;
	}


	// ================= 槽位观测：before/after 差分自校准 =================
	// 三类数据里,只有"额外收益"不是字段（印在牌垫上）,只能靠观测记录。
	internal static class SlotObs
	{
		internal struct Snap
		{
			public int[] food;
			public int eggs;
			public int hand;
			public int[] feeder;
		}

		internal static Snap Take()
		{
			var s = new Snap();
			s.food = new int[6];
			s.feeder = new int[6];
			try
			{
				nint me = MyPlayerObj();
				if (Ok(me))
				{
					nint pf = FieldObj(me, "_pf");
					if (Ok(pf))
					{
						string[] fn = new string[] { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
						for (int i = 0; i < 6; i++)
						{
							int off;
							if (!FieldOff(RP(pf), fn[i], out off)) continue;
							int v = I(pf, off) ^ I(pf, off + 4);
							if (v < 0 || v > 20) v = I(pf, off + 12);
							s.food[i] = v;
						}
					}
					nint handList = FP(me, "BirdCards");
					s.hand = Ok(handList) ? Ints(handList).Length : 0;
					int eggs = 0;
					foreach (string tk in new string[] { "_hf", "_hg", "_hw" })
					{
						nint tr = FieldObj(me, tk);
						if (!Ok(tr)) continue;
						foreach (nint b in Objs(FP(tr, "Birds"))) eggs += ObscF(b, "eggs");
					}
					s.eggs = eggs;
				}
				nint gs = DriverState();
				if (Ok(gs))
				{
					nint feed = FieldObj(gs, "BirdFeederState");
					if (Ok(feed))
					{
						string[] fn = new string[] { "_invertebrate", "_seed", "_fruit", "_fish", "_rodent", "_nectar" };
						for (int i = 0; i < 6; i++)
						{
							int off;
							if (!FieldOff(RP(feed), fn[i], out off)) continue;
							int v = I(feed, off) ^ I(feed, off + 4);
							if (v < 0 || v > 30) v = I(feed, off + 12);
							s.feeder[i] = v;
						}
					}
				}
			}
			catch { }
			return s;
		}

		internal static string DiffJson(Snap a, Snap b)
		{
			string[] zh = new string[] { "虫", "麦", "果", "鱼", "鼠", "蜜" };
			var sb = new StringBuilder("{");
			var food = new List<string>();
			for (int i = 0; i < 6; i++) if (b.food[i] != a.food[i]) food.Add("\"" + zh[i] + "\":" + (b.food[i] - a.food[i]));
			if (food.Count > 0) sb.Append("\"food\":{" + string.Join(",", food.ToArray()) + "}");
			if (b.eggs != a.eggs) { if (sb.Length > 1) sb.Append(","); sb.Append("\"eggs\":" + (b.eggs - a.eggs)); }
			if (b.hand != a.hand) { if (sb.Length > 1) sb.Append(","); sb.Append("\"hand\":" + (b.hand - a.hand)); }
			var feed = new List<string>();
			for (int i = 0; i < 6; i++) if (b.feeder[i] != a.feeder[i]) feed.Add("\"" + zh[i] + "\":" + (b.feeder[i] - a.feeder[i]));
			if (feed.Count > 0) { if (sb.Length > 1) sb.Append(","); sb.Append("\"feeder\":{" + string.Join(",", feed.ToArray()) + "}"); }
			sb.Append("}");
			return sb.ToString();
		}

		internal static void Record(string habitat, int birdsInRow, int col, int amount, Snap before)
		{
			try
			{
				Snap after = Take();
				string diff = DiffJson(before, after);
				string line = "{\"t\":\"" + DateTime.UtcNow.ToString("o") + "\""
					+ ",\"habitat\":\"" + habitat + "\""
					+ ",\"birds\":" + birdsInRow
					+ ",\"col\":" + col
					+ ",\"amount\":" + amount
					+ ",\"diff\":" + diff + "}";
				string path = Path.Combine(OutDir, "slot_obs.jsonl");
				File.AppendAllText(path, line + Environment.NewLine);
			}
			catch { }
		}

		internal static void RowInfo(int row, out int birds, out int col)
		{
			birds = 0; col = 0;
			try
			{
				nint me = MyPlayerObj();
				if (!Ok(me)) return;
				string tk = row == 0 ? "_hf" : (row == 1 ? "_hg" : "_hw");
				nint tr = FieldObj(me, tk);
				if (!Ok(tr)) return;
				var ids = new List<int>();
				foreach (nint b in Objs(FP(tr, "Birds"))) if (BirdId(b) > 0) ids.Add(BirdId(b));
				birds = ids.Count;
				col = ids.Count;
			}
			catch { }
		}
	}

	// ================= 取食 v1（复刻抽牌骨架：info → pick → 额度校验 → 收尾） =================
	// 支持：普通骰、双面骰（A|B）、弃牌换额外食物、重置投食器


	// ================= 下蛋 v1（复刻抽牌骨架：info → pick → 额度校验 → 收尾） =================
	// 支持：逐只鸟放蛋、用食物/卡换额外蛋（numberOfExchanges）、全下
	// 误点「当前行」的栖息地按钮时，游戏会弹「点击…来激活这块栖息地」教学框，挡住后面所有点击。
	// 统一识别 + 关掉它，保证切行判断出错时不会把整个动作卡死（之前就是它把出牌流程顶住的）。
	internal static bool HabTutorialUp()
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
				if (s.IndexOf("激活这块栖息地", StringComparison.Ordinal) < 0) continue;
				if (!TmpVisible(t)) continue;   // 弹窗已隐藏但文字还在层级里（alpha=0）→ 不算弹着，别点 ButtonGotIt
				return true;
			}
		}
		catch { }
		return false;
	}

	internal static string DismissHabTutorial()
	{
		if (!HabTutorialUp()) return "";
		string r = "";
		try { r = UiClickGo("ButtonGotIt") ?? ""; } catch { }
		if (HabTutorialUp())
		{
			try { UiClickGo("ButtonGotIt"); } catch { }
			try { UiClickEx("知道了"); } catch { }
		}
		return "关教学框" + (r.Length > 0 ? ": " + r.Replace(Environment.NewLine, " ") : "");
	}

	// 最近一次「出牌」的目标栖息地（能力 PlaySecondBirdInHabitat 必须在同一行出牌，Settle 要读它）
	internal static string LastPlayHab = "";
	// 第二只鸟能力的决策类：PlaySecondBirdInHabitat_Decision / PlaySecondBirdInHabitatOr_Decision
	// 同模子（都在“相同栖息地再打一张”），一律按“类名包含 PlaySecondBirdInHabitat”判定，不再区分有没有 Or。
	internal static bool IsSecondBirdDecision(string cls)
	{
		return !string.IsNullOrEmpty(cls) && cls.IndexOf("PlaySecondBirdInHabitat", StringComparison.Ordinal) >= 0;
	}
	// 能力「在你的 X 里再打出一张鸟」的结果行：Play 结束后写这里，settle 收尾时输出给模型
	internal static string ExtraMoveResult = "";
	internal static int ExtraMoveTrigger = 0;   // 触发这条能力的鸟（settle 记录）



	// ================= 下蛋（lay eggs）状态机 =================

	// ================= 取食（gain food）状态机 =================










	// 读右侧三个小设置：游戏模式 / 目标版块 / 顺序（+ 渡鸦）
	// 从图标 sprite 推断座位类型（0空 1真人 2简单AI 3普通AI 4困难AI）
	private static int SeatTypeOf(nint panel)
	{
		if (!Ok(panel)) return 0;
		string sp = SpriteOfField(panel, "PlayerTypeImage") ?? "";
		if (sp.Contains("aiHard")) return 4;
		if (sp.Contains("aiNormal")) return 3;
		if (sp.Contains("aiEasy") || sp.Contains("temp_icon_ai")) return 2;
		if (sp.Contains("player") || sp.Contains("human")) return 1;
		return 0;
	}
	
	
	










	// ================= 主工具：setup_match =================
	// 参数：key=value;...  支持的键：mode dlc seats colors order goal start dry
	private static readonly string[] DlcKeys = { "base", "ss", "ee", "oe", "ae", "uk", "as", "ec", "us" };
	private static readonly int[] DlcOffs = { 8, 9, 10, 11, 12, 13, 14, 15, 16 };

	private static int ReadStaticMode()
	{
		nint cls = ClassAny("", "CustomGameMenu_Screen");
		if (cls == 0) return -1;
		nint c = cls;
		for (int lv = 0; lv < 4 && c != 0; lv++)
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
				int v = Marshal.ReadInt32(buf);
				Marshal.FreeHGlobal(buf);
				return v;
			}
			c = il2cpp_class_get_parent(c);
		}
		return -1;
	}

	private static int CountVisiblePanels(nint[] panels)
	{
		int n = 0;
		for (int i = 0; i < 5; i++)
		{
			panels[i] = PanelComp(i + 1);
			if (Ok(panels[i]) && InHier(panels[i])) n++;
			else panels[i] = 0;
		}
		return n;
	}



	// 分步引导文案
	private static string GuideStep(int step, int mode, nint[] panels, int vis)
	{
		bool duel = (mode == 5);
		switch (step)
		{
			case 1:
				return "▶ 第 1 步 / 选择游戏模式（mode）\n\n"
					+ "  1 = 标准模式    竞争计分,2~5 位玩家,至少 1 个真人\n"
					+ "  2 = 对决模式    2 位玩家对战,占领栖息地玩法\n\n"
					+ "  当前: " + ModeName(mode) + "\n"
					+ "  回复示例: mode=1";
			case 2:
				return "▶ 第 2 步 / 选择扩展包（dlc）\n\n"
					+ "  玩法扩展: ee 欧洲 / oe 大洋洲 / ae 亚洲\n"
					+ "  卡牌扩展: uk 英国 / as 亚洲 / ec 欧洲 / us 美国\n\n"
					+ "  基础和雨燕默认开启,不用写；想开哪些用逗号连起来。\n"
					+ "  回复示例: dlc=ee,oe";
			case 3:
			{
				var sb2 = new StringBuilder();
				sb2.Append("▶ 第 3 步 / 设置座位与颜色（seats / colors）\n\n");
				sb2.Append("  1 号位固定是你（真人）,只需要安排 2~5 号位。\n");
				sb2.Append("  类型: 0 空位 / 1 真人 / 2 简单 AI / 3 普通 AI / 4 困难 AI\n");
				if (duel)
					sb2.Append("  对决模式只有 2 个座位: seats=1,4  →  你 + 1 个困难 AI\n");
				else
					sb2.Append("  按 1→5 顺序填满 5 个（第 1 个写 1）: \n")
					    .Append("     seats=1,4,4,4,0   →  你 + 3 个困难 AI,最后一位空\n");
				sb2.Append("  颜色可选（不填自动分配）: 0 蓝 / 1 红 / 2 绿 / 3 黄 / 4 紫 / 1000 空位\n");
				sb2.Append("     colors=" + (duel ? "（对决模式不可改）" : "0,1,2,3,1000") + "\n\n");
				sb2.Append("  当前: ");
				int n = vis > 0 ? vis : 5;
				for (int i = 0; i < n; i++)
				{
					int t = Ok(panels[i]) ? I(panels[i], 144) : 0;
					int c = Ok(panels[i]) ? I(panels[i], 148) : 1000;
					sb2.Append((i + 1) + "=" + TypeShort(t) + (t == 0 ? "" : "(" + ColorShort(c) + ")") + (i + 1 < n ? "  " : ""));
				}
				sb2.Append("\n  回复示例: " + (duel ? "seats=1,4" : "seats=1,4,4,4,0"));
				return sb2.ToString();
			}
			case 4:
				return "▶ 第 4 步 / 座位顺序（order）\n\n"
					+ "  0 = 按座位顺序\n"
					+ "  1 = 随机乱序\n\n"
					+ "  回复示例: order=0";
			case 5:
				if (duel) return "✔ 第 5 步 / 目标版块: 对决模式固定为双人目标,无需设置";
				return "▶ 第 5 步 / 目标版块（goal）\n\n"
					+ "  0 = 竞争计分   所有玩家共用一块轮次分数面板,抢轮次目标分,压力大\n"
					+ "  1 = 独立计分   每人一块独立计分板,压力小\n\n"
					+ "  回复示例: goal=0";
			case 6:
				return "▶ 第 6 步 / 开局（start）\n\n"
					+ "  加 start=1 立即开局；不写就停在设置页。";
		}
		return "";
	}

	private static string TypeShort(int t)
	{
		switch (t)
		{
			case 0: return "空";
			case 1: return "真人";
			case 3: return "简单AI";
			case 4: return "普通AI";
			case 5: return "困难AI";
		}
		return "?" + t;
	}

	private static string ColorShort(int c)
	{
		switch (c)
		{
			case 0: return "蓝";
			case 1: return "红";
			case 2: return "绿";
			case 3: return "黄";
			case 4: return "紫";
			case 1000: return "无";
		}
		return "?" + c;
	}




	private static string UiPage(string arg)
	{
		var kv = new Dictionary<string, string>();
		if (!string.IsNullOrEmpty(arg))
		{
			foreach (var seg in arg.Split(';'))
			{
				string t = seg.Trim();
				if (t.Length == 0) continue;
				int eq = t.IndexOf('=');
				if (eq <= 0)
					return "⚠ 参数写法不对: " + t + "\n  用分号分隔 key=value,例如: seats=1,4,4,4,0;order=0";
				kv[t.Substring(0, eq).Trim().ToLowerInvariant()] = t.Substring(eq + 1).Trim();
			}
		}

		// ---------- S0 检测：不在座位页就自动导航过去 ----------
		nint screen = FindRealScreen();
		var panels = new nint[5];
		int vis = 0;
		int curMode = -1;
		string navMsg = "";
		if (!SeatPageReady())
		{
			return "❌ 当前不在「座位设置」页,未写入任何参数（导航请由 setup 驱动）。";
		}
		bool onPage = Ok(screen) && InHier(screen);
		if (onPage)
		{
			vis = CountVisiblePanels(panels);
			curMode = ReadStaticMode();
		}
		bool modeOk = curMode == 0 || curMode == 1 || curMode == 2 || curMode == 5;
		if (!onPage || vis < 2 || !modeOk || !SeatPageReady())
		{
			return "❌ 没能进到「座位设置」页,本次参数一个都没写。" + navMsg.Replace("\n", "\n  ") + "\n"
				+ "  （当前 界面=" + (onPage ? "在" : "不在") + "  座位=" + vis + "  模式=" + (curMode < 0 ? "?" : curMode.ToString()) + "）";
		}
		for (int i = 0; i < 5; i++)
		{
			if (!Ok(panels[i])) continue;
			string pn = Str(il2cpp_class_get_name(RP(panels[i]))) ?? "";
			if (pn.Length > 0 && pn != "CustomGamePlayer_Panel")
				return "界面状态不对（第" + (i + 1) + "个座位格子异常）,先别设置。\n  退回去重新进一次「自定义游戏」页面再试。";
		}

		CachedVariant = 0;   // LoadSetting 可能重建 Variant 对象，每次改设置都重新找，避免写进旧对象
		var done = new List<string>();
		int maxStep = 0;

		// ---------- S1 模式 ----------
		if (kv.ContainsKey("mode"))
		{
			int m;
			if (!int.TryParse(kv["mode"], out m) || (m != 1 && m != 2))
			{
				done.Add("⚠ mode 只认 1 或 2,已按 1（标准模式）处理");
				m = 1;
			}
			int wantMode = (m == 2) ? 5 : 0;
			if (curMode != wantMode)
			{
				string r = UiModeCmd(wantMode.ToString());
				CachedVariant = 0;
				System.Threading.Thread.Sleep(300);
				screen = FindRealScreen();
				if (!Ok(screen)) return "切换模式后找不到界面了,退回去重新进一次「自定义游戏」页面。";
				vis = CountVisiblePanels(panels);
				curMode = ReadStaticMode();
				done.Add("[mode=" + kv["mode"] + "] : 游戏模式: " + (curMode == 0 ? "标准模式" : curMode == 5 ? "对决模式" : ModeName(curMode)) + "（已切换）");
			}
			else done.Add("[mode=" + kv["mode"] + "] : 游戏模式: " + (curMode == 0 ? "标准模式" : curMode == 5 ? "对决模式" : ModeName(curMode)));
			maxStep = 1;
		}
		bool duel = (curMode == 5);

		// ---------- S2 DLC ----------
		if (kv.ContainsKey("dlc"))
		{
			nint v = FindActiveVariant(out int vn);
			if (v == 0) return "读不到对局配置（Variant）,退回去重新进一次页面再试。";
			var want = new HashSet<string>();
			var names = new List<string>();
			foreach (var k in kv["dlc"].Split(','))
			{
				string kk = k.Trim().ToLowerInvariant();
				if (kk.Length == 0) continue;
				if (Array.IndexOf(DlcKeys, kk) < 0)
					return "不认识扩展包「" + kk + "」。\n  玩法扩展: ee 欧洲 / oe 大洋洲 / ae 亚洲\n  卡牌扩展: uk 英国 / as 亚洲 / ec 欧洲 / us 美国";
				want.Add(kk);
				names.Add(kk);
			}
			for (int i = 0; i < DlcKeys.Length; i++)
			{
				int val = (want.Contains(DlcKeys[i]) || i <= 1) ? 2 : 1;
				Marshal.WriteByte(v.ToInt32() + DlcOffs[i], (byte)val);
			}
			UiScreenCall("LoadSetting");
			CachedVariant = 0;
			string[] dlab = { "基础", "雨燕包", "欧洲玩法", "大洋洲玩法", "亚洲玩法", "英国卡包", "亚洲卡包", "欧洲卡包", "美国卡包" };
			var openedSb = new StringBuilder();
			for (int di = 0; di < DlcKeys.Length; di++) { if (di == 0 || di == 1 || want.Contains(DlcKeys[di])) { if (openedSb.Length > 0) openedSb.Append(","); openedSb.Append(DlcKeys[di]).Append(dlab[di]); } }
			done.Add("[dlc=" + kv["dlc"] + "] : 扩展包 : " + openedSb);
			maxStep = 2;
		}

		// ---------- S3 座位 ----------
		if (kv.ContainsKey("seats"))
		{
			string[] raw = kv["seats"].Split(',');
			var ts = new List<string>();
			foreach (var r0 in raw) ts.Add(r0.Trim());
			if (!duel && ts.Count == 4)
			{
				ts.Insert(0, "1");
				done.Add("· 1 号位已自动设为真人");
			}
			if (ts.Count != vis)
				return "座位个数不对: 这个界面有 " + vis + " 个格子,你填了 " + ts.Count + " 个。\n"
					+ (duel ? "  对决模式填 2 个: seats=1,4" : "  按 1→5 填满 5 个（第 1 个是 1）: seats=1,4,4,4,0");
			int[] wt = new int[vis];
			for (int i = 0; i < vis; i++)
			{
				int a2;
				if (!int.TryParse(ts[i], out a2))
					return "第" + (i + 1) + "个座位看不懂: 「" + ts[i] + "」。只能填 0~4 的数字。";
				int t = a2 switch { 0 => 0, 1 => 1, 2 => 3, 3 => 4, 4 => 5, _ => -1 };
				if (t < 0) return "座位类型只能填 0~4: 0 空位 / 1 真人 / 2 简单AI / 3 普通AI / 4 困难AI。";
				wt[i] = t;
			}
			if (wt[0] != 1)
			{
				wt[0] = 1;
				done.Add("· 1 号位固定是真人,已改回 1");
			}
			int humans = 0;
			for (int i = 0; i < vis; i++) if (wt[i] == 1) humans++;
			if (humans < 1) return "至少要留 1 个真人座位（类型 1）,全 AI 开不了局。";

			int[] wc = new int[5];
			bool hasColors = kv.ContainsKey("colors");
			if (hasColors && duel) done.Add("· 对决模式固定配色,colors 已忽略");
			if (hasColors && !duel)
			{
				string[] cs = kv["colors"].Split(',');
				if (cs.Length > 5) return "颜色最多 5 个（每个座位一个）,0 蓝 / 1 红 / 2 绿 / 3 黄 / 4 紫 / 1000 空位。";
				var seen = new Dictionary<int, int>();
				for (int i = 0; i < cs.Length && i < 5; i++)
				{
					int c;
					if (!int.TryParse(cs[i].Trim(), out c)) return "第" + (i + 1) + "个颜色看不懂: 「" + cs[i] + "」。";
					wc[i] = c;
					if (c == 1000 || i >= vis || wt[i] == 0) continue;
					if (seen.ContainsKey(c)) return "颜色重复了: 座位" + (seen[c] + 1) + " 和座位" + (i + 1) + " 用了同一个颜色,换一个。";
					seen[c] = i;
				}
			}
			else for (int i = 0; i < vis; i++) wc[i] = (wt[i] == 0) ? 1000 : i;

			bool seatOk = false;
			string seatGot = "";
			for (int attempt = 0; attempt < 2 && !seatOk; attempt++)
			{
				CachedVariant = 0;   // 座位写之前必须重新找（变化后 LoadSetting 会换对象）
				if (attempt > 0) System.Threading.Thread.Sleep(300);
				nint v = FindActiveVariant(out int vn2);
				if (v == 0) return "读不到对局配置（Variant）,退回去重新进一次页面再试。";
				nint list = P(v, 20);
				nint items = Ok(list) ? P(list, 8) : 0;
				if (!Ok(items)) return "读不到座位列表,退回去重新进一次页面再试。";
				for (int i = 0; i < 5; i++)
				{
					nint st = (nint)Marshal.ReadInt32((nint)(items.ToInt32() + 16 + i * 4));
					if (!Ok(st)) continue;
					Marshal.WriteInt32(st.ToInt32() + 8, (i < vis) ? wt[i] : 0);
					Marshal.WriteInt32(st.ToInt32() + 12, (i < vis) ? wc[i] : 1000);
				}
				for (int i = 0; i < vis; i++)
				{
					Marshal.WriteInt32(panels[i].ToInt32() + 144, wt[i]);
					Marshal.WriteInt32(panels[i].ToInt32() + 148, wc[i]);
				}
				UiScreenCall("LoadSetting");
				UiScreenCall("ValidatePlayersTypes");
				UiScreenCall("ValidatePlayers");
				seatOk = true;
				var gotSb = new StringBuilder();
				for (int i = 0; i < vis; i++)
				{
					int g2 = Ok(panels[i]) ? I(panels[i], 144) : -1;
					gotSb.Append(g2 + (i + 1 < vis ? "," : ""));
					if (g2 != wt[i]) seatOk = false;
				}
				seatGot = gotSb.ToString();
			}
			if (!seatOk)
				return "座位没写进去（界面读到 " + seatGot + ",期望不一致）。\n  退回去重新进一次「自定义游戏」页面,再设一遍。";
			var s2 = new StringBuilder();
			for (int i = 0; i < vis; i++) s2.Append((i + 1) + "=" + TypeShort(wt[i]) + (wt[i] == 0 ? "" : "(" + ColorShort(wc[i]) + ")") + (i + 1 < vis ? " | " : ""));
			done.Add("[seats=" + kv["seats"] + "] : " + s2);
			maxStep = 3;
		}

		// ---------- S4 顺序 ----------
		if (kv.ContainsKey("order"))
		{
			nint v = FindActiveVariant(out int vn3);
			if (v == 0) return "读不到对局配置（Variant）,退回去重新进一次页面再试。";
			int o;
			if (!int.TryParse(kv["order"], out o) || (o != 0 && o != 1)) return "order 只能填 0（按座位顺序）或 1（随机乱序）。";
			Marshal.WriteByte(v.ToInt32() + 36, (byte)o);
			UiScreenCall("LoadSetting");
			CachedVariant = 0;
			done.Add("[order=" + kv["order"] + "] : 回合开始顺序:" + (o == 0 ? "按座位顺序" : "随机乱序"));
			maxStep = 4;
		}

		// ---------- S5 目标版块 ----------
		if (kv.ContainsKey("goal"))
		{
			if (duel) done.Add("· 对决模式无目标版块设置,已跳过");
			else
			{
				nint v = FindActiveVariant(out int vn4);
				if (v == 0) return "读不到对局配置（Variant）,退回去重新进一次页面再试。";
				int g;
				if (!int.TryParse(kv["goal"], out g) || (g != 0 && g != 1)) return "goal 只能填 0（竞争计分）或 1（独立计分）。";
				Marshal.WriteInt32(v.ToInt32() + 32, g);
				UiScreenCall("LoadSetting");
				CachedVariant = 0;
				done.Add("[goal=" + kv["goal"] + "] : 轮次目标计分版块: " + (g == 0 ? "竞争计分" : "独立计分"));
			}
			maxStep = 5;
		}

		// ---------- S6 开局 ----------
		bool startIt = kv.ContainsKey("start") && kv["start"] != "0";
		if (startIt)
		{
			nint mStart = il2cpp_class_get_method_from_name(RP(screen), "OnStartClicked", 0);
			if (mStart != 0) il2cpp_runtime_invoke(mStart, screen, null, out _);
			else UiClickGo("NEXTMENU");
			int expect = 0;
			if (kv.ContainsKey("seats"))
			{
				foreach (var t0 in kv["seats"].Split(','))
				{
					int a3;
					if (int.TryParse(t0.Trim(), out a3) && a3 != 0) expect++;
				}
				if (expect > 0 && !duel && kv["seats"].Split(',').Length == 4) expect++;
			}
			else
			{
				for (int i = 0; i < vis; i++)
					if (Ok(panels[i]) && I(panels[i], 144) != 0) expect++;
			}
			int got = -1;
			for (int k = 0; k < 24; k++)
			{
				System.Threading.Thread.Sleep(500);
				nint gs = DriverState();
				if (!Ok(gs)) continue;
				int off;
				if (!FieldOff(RP(gs), "Players", out off)) continue;
				nint lst = P(gs, off);
				if (!Ok(lst)) continue;
				int c2 = I(lst, 12);
				if (c2 <= 0) continue;
				got = c2;
				if (expect > 0 && c2 == expect) break;
				if (expect == 0 && c2 > 0) break;
				if (k > 12) break;
			}
			done.Add("[start=" + kv["start"] + "] : 已开局,对局人数:" + (got < 0 ? "未确认" : got.ToString()));
			maxStep = 6;
		}

		// ---------- 输出：只回本次改动的结果行（设置块/下一步由调用方 McpHost 组装） ----------
		return string.Join("\n", done);
	}

	private static string ModeName(int m)
	{
		if (m == 0) return "标准(竞争)";
		if (m == 5) return "对决";
		if (m == 1) return "自动鸟";
		if (m == 2) return "自动摄影师";
		return "未知(" + m + ")";
	}



}
