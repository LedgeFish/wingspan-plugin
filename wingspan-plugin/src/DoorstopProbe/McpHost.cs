using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Doorstop;

// 内置 MCP 服务（streamable-http）：游戏侧唯一入口。
// 所有触碰 Unity / 游戏对象的工作都通过 Entrypoint.McpRun 投递到主线程执行。
internal static partial class McpHost
{
    public const int DefaultPort = 18081;
    private static TcpListener _listener;
    private static volatile bool _started;
    private static readonly object _gameGate = new object();
    private static string _logPath;

    public static void Start(int port)
    {
        if (_started) return;
        _started = true;
        try
        {
            _logPath = Path.Combine(Path.GetDirectoryName(typeof(McpHost).Assembly.Location) ?? ".", "lionfish");
            Directory.CreateDirectory(_logPath);
            _logPath = Path.Combine(_logPath, "mcp.log");
        }
        catch { _logPath = null; }
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            var t = new Thread(AcceptLoop) { IsBackground = true, Name = "wingspan-mcp" };
            t.Start();
            Log("MCP listening 127.0.0.1:" + port);
        }
        catch (Exception e)
        {
            Log("MCP start failed: " + e.Message);
            _started = false;
        }
    }

    private static void Log(string s)
    {
        try { if (_logPath != null) File.AppendAllText(_logPath, "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + s + Environment.NewLine, new UTF8Encoding(false)); } catch { }
    }

    private static void AcceptLoop()
    {
        while (true)
        {
            try
            {
                var client = _listener.AcceptTcpClient();
                var t = new Thread(() => { try { Serve(client); } catch (Exception e) { Log("serve: " + e.Message); } }) { IsBackground = true };
                t.Start();
            }
            catch
            {
                Thread.Sleep(200);
            }
        }
    }

    private static void Serve(TcpClient client)
    {
        using (client)
        {
            client.ReceiveTimeout = 180000;
            client.SendTimeout = 180000;
            var stream = client.GetStream();
            var headBuf = new MemoryStream();
            var buf = new byte[8192];
            int headerEnd = -1;
            while (headerEnd < 0)
            {
                int n = stream.Read(buf, 0, buf.Length);
                if (n <= 0) return;
                headBuf.Write(buf, 0, n);
                headerEnd = FindHeaderEnd(headBuf.GetBuffer(), (int)headBuf.Length);
                if (headBuf.Length > 1 << 20) return;
            }
            byte[] all = headBuf.ToArray();
            string head = Encoding.ASCII.GetString(all, 0, headerEnd);
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] requestLine = (lines.Length > 0 ? lines[0] : "").Split(' ');
            string method = requestLine.Length > 0 ? requestLine[0].ToUpperInvariant() : "GET";
            string path = requestLine.Length > 1 ? requestLine[1] : "/";
            int contentLength = 0;
            string accept = "";
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c <= 0) continue;
                string k = lines[i].Substring(0, c).Trim().ToLowerInvariant();
                string v = lines[i].Substring(c + 1).Trim();
                if (k == "content-length") int.TryParse(v, out contentLength);
                else if (k == "accept") accept = v;
            }
            var body = new MemoryStream();
            int already = all.Length - headerEnd - 4;
            if (already > 0) body.Write(all, headerEnd + 4, already);
            while (body.Length < contentLength)
            {
                int want = (int)Math.Min(buf.Length, contentLength - body.Length);
                int n = stream.Read(buf, 0, want);
                if (n <= 0) break;
                body.Write(buf, 0, n);
            }
            string payload = Encoding.UTF8.GetString(body.ToArray());

            if (method == "OPTIONS")
            {
                WriteRaw(stream, 204, "text/plain", "");
                return;
            }
            if (method == "GET" && (path.StartsWith("/health") || path == "/"))
            {
                WriteRaw(stream, 200, "application/json", "{\"ok\":true,\"server\":\"wingspan\",\"port\":18081,\"tools\":" + ToolNamesJson() + "}");
                return;
            }
            if (method == "GET")
            {
                WriteRaw(stream, 405, "text/plain", "POST /mcp only");
                return;
            }
            if (method != "POST")
            {
                WriteRaw(stream, 405, "text/plain", "method not allowed");
                return;
            }
            if (path != "/mcp" && path != "/" && !path.StartsWith("/mcp?"))
            {
                WriteRaw(stream, 404, "text/plain", "not found");
                return;
            }
            string response;
            try
            {
                response = HandleRpc(payload);
            }
            catch (Exception e)
            {
                Log("rpc: " + e.Message);
                response = JsonRpcError(null, -32603, "internal error: " + e.Message);
            }
            if (response == null)
            {
                WriteRaw(stream, 202, "application/json", "");
                return;
            }
            WriteRaw(stream, 200, "application/json", response);
        }
    }

    private static int FindHeaderEnd(byte[] b, int len)
    {
        for (int i = 0; i + 3 < len; i++)
            if (b[i] == 13 && b[i + 1] == 10 && b[i + 2] == 13 && b[i + 3] == 10) return i;
        return -1;
    }

    private static void WriteRaw(NetworkStream stream, int code, string contentType, string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body ?? "");
        string head = "HTTP/1.1 " + code + " " + (code == 200 ? "OK" : code == 202 ? "Accepted" : code == 204 ? "No Content" : code == 404 ? "Not Found" : code == 405 ? "Method Not Allowed" : "Error") + "\r\n" +
                      "Content-Type: " + contentType + "\r\n" +
                      "Content-Length: " + bytes.Length + "\r\n" +
                      "Connection: close\r\n" +
                      "Access-Control-Allow-Origin: *\r\n" +
                      "Access-Control-Allow-Headers: *\r\n" +
                      "\r\n";
        byte[] h = Encoding.ASCII.GetBytes(head);
        stream.Write(h, 0, h.Length);
        if (bytes.Length > 0) stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    private static string ToolNamesJson()
    {
        var sb = new StringBuilder("[");
        bool first = true;
        for (int i = 0; i < Tools.Length; i++)
        {
            if (!DevMode && HiddenInProd(Tools[i].Name)) continue;
            if (!first) sb.Append(',');
            first = false;
            sb.Append('"').Append(Tools[i].Name).Append('"');
        }
        return sb.Append(']').ToString();
    }

    // ---------------- JSON-RPC ----------------

    private static string HandleRpc(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            foreach (var item in root.EnumerateArray())
            {
                var r = HandleOne(item, out bool isNotification);
                if (!isNotification && r != null) parts.Add(r);
            }
            return "[" + string.Join(",", parts) + "]";
        }
        return HandleOne(root, out bool note) is string s ? s : null;
    }

    private static string HandleOne(JsonElement root, out bool isNotification)
    {
        isNotification = false;
        if (root.ValueKind != JsonValueKind.Object) return JsonRpcError(null, -32600, "invalid request");
        string idRaw = root.TryGetProperty("id", out var idEl) ? idEl.GetRawText() : null;
        string method = root.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
        if (method == null) return idRaw == null ? null : JsonRpcError(idRaw, -32600, "missing method");
        if (idRaw == null) { isNotification = true; return null; }
        JsonElement p = root.TryGetProperty("params", out var pe) ? pe : default;
        try
        {
            switch (method)
            {
                case "initialize":
                {
                    string version = "2024-11-05";
                    if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty("protocolVersion", out var pv) && pv.ValueKind == JsonValueKind.String) version = pv.GetString();
                    return JsonRpcResult(idRaw, "{\"protocolVersion\":\"" + Esc(version) + "\",\"capabilities\":{\"tools\":{}},\"serverInfo\":{\"name\":\"wingspan\",\"version\":\"0.1.0\"}}");
                }
                case "ping":
                    return JsonRpcResult(idRaw, "{}");
                case "tools/list":
                    return JsonRpcResult(idRaw, "{\"tools\":" + ToolsJson() + "}");
                case "tools/call":
                {
                    string name = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("name", out var ne) ? ne.GetString() : null;
                    JsonElement args = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("arguments", out var ae) ? ae : default;
                    string text = CallTool(name, args);
                    bool err = text != null && text.StartsWith("[error]");
                    string content = "[{\"type\":\"text\",\"text\":" + Quote(text ?? "") + "}]";
                    return JsonRpcResult(idRaw, "{\"content\":" + content + ",\"isError\":" + (err ? "true" : "false") + "}");
                }
                default:
                    return JsonRpcError(idRaw, -32601, "method not found: " + method);
            }
        }
        catch (Exception e)
        {
            return JsonRpcError(idRaw, -32603, e.Message);
        }
    }

    private static string JsonRpcResult(string idRaw, string resultJson)
        => "{\"jsonrpc\":\"2.0\",\"id\":" + idRaw + ",\"result\":" + resultJson + "}";

    private static string JsonRpcError(string idRaw, int code, string message)
        => "{\"jsonrpc\":\"2.0\",\"id\":" + (idRaw ?? "null") + ",\"error\":{\"code\":" + code + ",\"message\":" + Quote(message) + "}}";

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string Quote(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    // ---------------- tools ----------------

    private sealed class ToolDef
    {
        public string Name;
        public string Description;
        public string Schema; // JSON object text
    }

    // ===== 开发/生产两档 =====
    // lionfish\mode.txt 写 prod → 隐藏 command（调试命令台），模型只能看到语义工具
    private static bool? _devMode;
    private static bool DevMode
    {
        get
        {
            if (_devMode.HasValue) return _devMode.Value;
            bool dev = true;
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lionfish", "mode.txt");
                if (File.Exists(p))
                {
                    string t = File.ReadAllText(p).Trim().ToLowerInvariant();
                    if (t.StartsWith("prod")) dev = false;
                }
            }
            catch { }
            _devMode = dev;
            return dev;
        }
    }
    // 生产模式下不暴露的工具
    private static bool HiddenInProd(string name)
    {
        return name == "command";
    }

    private static readonly ToolDef[] Tools = new[]
    {
        new ToolDef
        {
            Name = "get_state",
            Description = "读取局面: 默认=全部信息（轮次/动作、三行鸟与蛋、我方食物/手牌/奖励卡、对手、界面）；只查单卡时传 bird=<鸟卡id>（或 card/id）,返回该卡详情（栖息地/巢/蛋容/分/翼展/费用/能力）。",
            Schema = "{\"type\":\"object\",\"properties\":{\"bird\":{\"type\":\"integer\",\"description\":\"鸟卡 id（只查这张卡）\"},\"card\":{\"type\":\"integer\",\"description\":\"同 bird\"},\"id\":{\"type\":\"integer\",\"description\":\"同 bird\"},\"all\":{\"type\":\"boolean\",\"description\":\"true=全部局面信息（默认）\"}}}"
        },
        new ToolDef
        {
            Name = "pick_draft",
            Description = "开局选牌（一工具两用）: 不传参 → 列候选（鸟卡 id+名+栖息地/食/巢/蛋/分/翼展/能力,奖励卡 id+名+档位）；传 picks 提交。填参格式: picks=\"鸟,鸟|食物,食物|奖励卡\",例如 picks=\"465,39,52|虫,麦|47\"。鸟卡+食物必须合计 5 份,额外再选 1 张奖励卡。只能从 [鸟类卡] 里选；[托盘预览] 的卡只作决策参考,不可选。食物每种只能选一次。",
            Schema = "{\"type\":\"object\",\"properties\":{\"picks\":{\"type\":\"string\",\"description\":\"统一填参: 鸟卡id(逗号分隔) | 食物(虫/麦/果/鱼/鼠 或 1-5) | 奖励卡id,三段用竖线分隔,如 465,39,52|虫,麦|47\"},\"birds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"（旧）要保留的鸟卡 id 列表\"},\"food\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"（旧）要保留的食物 1=虫 2=麦 3=果 4=鱼 5=鼠\"},\"bonus\":{\"type\":\"integer\",\"description\":\"（旧）要保留的奖励卡 id\"}},\"additionalProperties\":false}",
        },
        new ToolDef
        {
            Name = "gain_foods",
            Description = "森林取食（一整个动作,自动跑完）。用 picks 精确到双面骰的面: 流程: 打开取食面板 → [可选]刷新投食器 → [可选]弃1手牌换1食物 → 逐个选骰（双面骰自动选面）→ 继续 → 校验食物增量。",
            Schema = "{\"type\":\"object\",\"properties\":{\"picks\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"逐个骰子的选择,格式: '鼠'=单面骰；'蜜|果'=双面骰默认后面；'蜜|果:蜜'=双面骰指定蜜面。如 [\\\"蜜|果:蜜\\\",\\\"鼠\\\"]\"},\"count\":{\"type\":\"integer\",\"description\":\"取几个骰子（默认按面板额度）\"},\"foods\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"优先取的食物类型,如 [鱼,果]（picks 未填时使用）\"},\"face\":{\"type\":\"string\",\"description\":\"双面骰默认选哪一面（虫/麦/果/鱼/鼠/蜜）,不填取第一面\"},\"reroll\":{\"type\":\"boolean\",\"description\":\"先刷新投食器（仅槽位有该能力时生效）\"},\"use_card\":{\"type\":\"boolean\",\"description\":\"先弃1张手牌换1食物（仅槽位有该能力时生效）\"},\"discard_card\":{\"type\":\"integer\",\"description\":\"弃哪张手牌（卡id）；不填=第一张\"}},\"additionalProperties\":false}"
        },
        new ToolDef
        {
            Name = "draw_cards",
            Description = "湿地抽牌。无参=只读（额度/托盘候选卡）。带 picks=按顺序抽: 字符串 \"rd\"=牌堆随机,数字=托盘该 id。严格按填写顺序执行,填几个抽几个。可用 exchange 先用 1蛋/1蜜换 1 张额度。",
            Schema = "{\"type\":\"object\",\"properties\":{\"picks\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"如 [\\\"79\\\",\\\"rd\\\"]\"},\"exchange\":{\"type\":\"integer\",\"description\":\"先用 1蛋/1蜜换几次额外卡（湿地能力,仅槽位有该能力时生效）\"},\"refresh\":{\"type\":\"boolean\",\"description\":\"先弃食物刷新托盘\"}},\"required\":[\"picks\"]}"
        },

        new ToolDef
        {
            Name = "play_bird",
            Description = "打出手牌。无参=只读: 列出手牌每张卡的栖息地/费用/巢/蛋容/分数,以及三个栖息地当前鸟数和应付蛋数。带 card=执行: 切栖息地 → 点鸟类卡 → 食物面板(可选 foods 改支付) → 按槽位表付蛋（c1=0 c2=1 c3=2...）→ 完成。eggs 指定付蛋用哪几只鸟。foods 仅在需要改变系统默认支付时使用：值只能是 虫/麦/果/鱼/鼠/蜜，必须恰好等于费用，禁止多选（多选会累加成 1.5 份，游戏提示选中了太多食物且不出现继续按钮）；不传则沿用默认支付。",
            Schema = "{\"type\":\"object\",\"properties\":{\"card\":{\"type\":\"integer\",\"description\":\"鸟卡 id\"},\"habitat\":{\"type\":\"string\",\"description\":\"森林/草原/湿地（可选）\"},\"eggs\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"}},\"foods\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"discount\":{\"type\":\"string\",\"description\":\"第二只鸟折扣(沙雀类卡): 麦=少付1麦, 蛋=少付1蛋。可不带 card 单独调用,表示只选折扣\"},\"skip\":{\"type\":\"boolean\",\"description\":\"true=主动跳过该能力\"}}}",
        },
        new ToolDef
        {
            Name = "lay_eggs",
            Description = "草原下蛋（整条动作）。无参 = 只读: 输出额度/蛋槽/有空蛋槽的鸟卡列表（#序号 栖息地 鸟名_id 蛋容N 空蛋槽数M）。带 picks = 按鸟 id 顺序放蛋: 同一只可重复（[115,115,12]）；不在列表或蛋槽满的自动跳过；放完点继续,若有余额会弹窗并让你决定跳过还是继续。",
            Schema = "{\"type\":\"object\",\"properties\":{\"picks\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"要放蛋的鸟 id 列表,如 [115,115,12]\"},\"count\":{\"type\":\"integer\",\"description\":\"旧用法: 只给数量,自动挑有空蛋槽的鸟\"},\"exchange\":{\"type\":\"integer\",\"description\":\"先用资源交换几次额外蛋（1食或1卡换1蛋,仅槽位有该能力时生效）\"},\"discard\":{\"type\":\"string\",\"description\":\"交换时弃什么: food=弃食物 card=弃手牌 不填=有食弃食\"}},\"additionalProperties\":false}"
        },
        new ToolDef
        {
            Name = "ability_settle",
            Description = "处理当前激活的能力窗口。无 action: 只读窗口（类名/提示/可点鸟/手牌/栖息地）。action=settle: 自动处理（最多 budget 个窗口）。action=skip/next/bird:<id>/hand:<id>/card:<序号>/submit: 手动单步。field 参数: 直接按下该字段（如 _rollButton 掷骰、Or 窗口的另一个 Toggle）。",
            Schema = "{\"type\":\"object\",\"properties\":{\"action\":{\"type\":\"string\",\"description\":\"settle=自动处理能力链；skip/next/accept/bird:<id>/hand:<id>/card:<序号>/submit=手动单步（accept=按 AcceptButton 提交）\"},\"field\":{\"type\":\"string\",\"description\":\"直接按下的字段名,如 _rollButton\"},\"foods\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"供应堆取食窗口要拿的食物,按顺序,如 果/麦；可重复\"},\"eggs\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"蛋操作（下蛋/弃蛋）要点的鸟 id,按顺序,如 [75,63]\"},\"picks\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"选卡: 按 id 点卡,托盘走 OnCardSelected、手牌点两次。如 [79,92]\"},\"birds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"选鸟: 候选多于一只时用,如 [144,63]\"},\"give\":{\"type\":\"string\",\"description\":\"交易: 给出的食物,虫/麦/果/鱼/鼠/蜜\"},\"receive\":{\"type\":\"string\",\"description\":\"交易: 收取的食物,虫/麦/果/鱼/鼠/蜜\"},\"branch\":{\"type\":\"string\",\"description\":\"Or/单选分支窗口: 指定按哪个 Toggle 字段（如 ToggleForest）；不填会把可选分支列出来让你选\"},\"bonus\":{\"type\":\"string\",\"description\":\"抽奖励卡窗: keep=收下这张奖励卡,discard=弃掉它换 N 个食物存到鸟上（不填会列出两个选项让你选）\"},\"player\":{\"type\":\"string\",\"description\":\"复制能力窗: 目标玩家编号（不会自动替你选,不填会列出可选玩家；如果就是自己这一条会被跳过）\"},\"toward\":{\"type\":\"string\",\"description\":\"移鸟目的地: 森林/草原/湿地。不填会告诉你这只鸟现在在哪个栖息地、并把可选目的地（已排除出发地）列出来；填成出发地会被拒绝\"},\"keep\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"保留哪些卡（卡id列表）: 选卡→按keep开关→NEXT\"},\"stage\":{\"type\":\"string\",\"description\":\"无阶段位窗口兜底: 动作名指定当前段（产蛋/塞牌/抽卡/储食/取食/弃）\"},\"budget\":{\"type\":\"integer\",\"description\":\"settle 最多处理几个窗口,默认 8\"},\"timeout_ms\":{\"type\":\"integer\",\"description\":\"settle 总超时,默认 25000\"}},\"additionalProperties\":false}"
        },
        new ToolDef
        {
            Name = "wait_turn",
            Description = "等我方回合（一条命令搞定）: 检测是否轮到我 → 有弹窗自动点掉（横幅用真实点击中心）→ 轮到我时返回 L1（栖息地/手牌/食物/对手）+ 投食器 + 我方食物 + 界面。拿到结果后由你决定做哪个动作（gain_foods / lay_eggs / play_bird）。timeout_ms 默认 60000、上限 120000。",
            Schema = "{\"type\":\"object\",\"properties\":{\"timeout_ms\":{\"type\":\"integer\",\"description\":\"最多等多久（毫秒）,默认 60000\"}},\"additionalProperties\":false}"
        },
        new ToolDef
        {
            Name = "command",
            Description = "只读调试命令（仅排查用）: sigfields:<类名> / classfields:<类名> / fields:<类名> / classes:<关键词> / sig:<类名> / nectar / state / l1 / hand / feeder。任何写操作都会被拒绝。",
            Schema = "{\"type\":\"object\",\"properties\":{\"cmd\":{\"type\":\"string\"}},\"required\":[\"cmd\"],\"additionalProperties\":false}"
        },
        new ToolDef
        {
            Name = "setup_match",
            Description = "自定义游戏设置页的唯一入口（分步或一次完成）: 检测界面 → 选模式(1标准/2对决) → 选DLC → 设座位 → 设顺序/目标 → 验证 → 开局。参数用 key=value;... 任意省略: mode=1|2  dlc=base,ss,ee,oe,ae,uk,as,ec,us  seats=类型csv(0空1真人2简单AI3普通AI4困难AI)  colors=颜色csv(仅标准模式)  order=0顺序|1乱序  goal=0竞争计分|1独立计分  start=1开局。无参调用返回当前状态与下一步提示。当前处于测试阶段,对决模式未适配,仅能选择标准模式。*标准模式*: 2-5个位置,至少1真人+1人机,1号位固定为真人,是你自己的玩家位置；*对决模式*: 只有2个位置,1号位固定为真人,是你自己的玩家位置,2号位自己根据喜好填。",
            Schema = "{\"type\":\"object\",\"properties\":{\"args\":{\"type\":\"string\",\"description\":\"如 mode=1;dlc=base,ss;seats=1,4,4,4,0;order=0;goal=0;start=1\"}},\"additionalProperties\":false}"
        },
    };

    private static string ToolsJson()
    {
        var sb = new StringBuilder("[");
        bool first = true;
        for (int i = 0; i < Tools.Length; i++)
        {
            if (!DevMode && HiddenInProd(Tools[i].Name)) continue;
            if (!first) sb.Append(',');
            first = false;
            sb.Append("{\"name\":").Append(Quote(Tools[i].Name))
              .Append(",\"description\":").Append(Quote(Tools[i].Description))
              .Append(",\"inputSchema\":").Append(Tools[i].Schema).Append('}');
        }
        return sb.Append(']').ToString();
    }

    private static string CallTool(string name, JsonElement args)
    {
        if (name == null) return "[error] 缺少工具名";
        try
        {
            switch (name)
            {
                case "get_state":
                    return GetState(args);
                    // 与 wait_turn 轮到我方时返回的内容重复；届时只保留界面信息（见 Entrypoint.RenderMine 顶部注释）。
                case "pick_draft":
                {
                    bool hasBirds = args.ValueKind == JsonValueKind.Object && ((args.TryGetProperty("birds", out var bv) && bv.ValueKind == JsonValueKind.Array && bv.GetArrayLength() > 0) || args.TryGetProperty("picks", out var pv) && pv.ValueKind == JsonValueKind.String);
                    if (!hasBirds) return DraftInfo();
                    return DraftPick(args);
                }
                case "gain_foods":
                {
                    // 优先用 picks 格式（深度版 FoodPick）: 每项 "面" 或 "面|面" 或 "面|面:选面"
                    var dpicks = new List<string>();
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("picks", out var pka) && pka.ValueKind == JsonValueKind.Array)
                        foreach (var it in pka.EnumerateArray()) dpicks.Add(it.ToString());
                    if (dpicks.Count > 0)
                    {
                        bool rr = false, uc = false;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("reroll", out var r2) && r2.ValueKind == JsonValueKind.True) rr = true;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("use_card", out var u2) && u2.ValueKind == JsonValueKind.True) uc = true;
                        int dc = 0;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("discard_card", out var d2)) int.TryParse(d2.ToString(), out dc);
                        return Entrypoint.FoodPick.Run(dpicks.ToArray(), rr, uc, 40000, false, dc);
                    }
                    // 无参 = 只读看面板（额度/可用骰子/可选食物），不做任何点击
                    return Entrypoint.FoodPick.RunInfo(20000);
                }

                case "draw_cards":
                {
                    // 无参 = 只读面板信息
                    if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("picks", out _))
                        return Entrypoint.DrawPick.RunInfo(30000);
                    var picks = new List<string>();
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("picks", out var pa) && pa.ValueKind == JsonValueKind.Array)
                        foreach (var it in pa.EnumerateArray()) picks.Add(it.ToString());
                    if (picks.Count == 0) return "[error] draw_cards 需要 picks 数组";
                    bool refreshD = false;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("refresh", out var rf) && rf.ValueKind == JsonValueKind.True) refreshD = true;
                    int exchD = 0;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("exchange", out var exD))
                        int.TryParse(exD.ToString(), out exchD);
                    return Entrypoint.DrawPick.Run(picks.ToArray(), refreshD, 90000, exchD);
                }
                case "play_bird":
                {
                    // 无参 = 只读：检查手牌可打情况
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("skip", out var sk0) && sk0.ValueKind == JsonValueKind.True)
                        return Entrypoint.Play.Run(0, null, 60000, null, null, true);
                    string discount = null;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("discount", out var dsc) && dsc.ValueKind == JsonValueKind.String)
                        discount = dsc.GetString();
                    // 只带 discount = 只处理折扣选择（不进入出牌流程）
                    if (!string.IsNullOrEmpty(discount) && (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("card", out _)))
                        return Entrypoint.Play.Run(0, null, 60000, null, null, false, discount);
                    if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("card", out _))
                        return Entrypoint.Play.RunInfo(30000);
                    int? card = GetInt(args, "card");
                    if (!card.HasValue) return "[error] play_bird 需要 card（鸟卡 id）";
                    string hab = null;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("habitat", out var h) && h.ValueKind == JsonValueKind.String) hab = h.GetString();
                    var eggArr = new List<int>();
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("eggs", out var eg) && eg.ValueKind == JsonValueKind.Array)
                        foreach (var it in eg.EnumerateArray()) { int v2; if (int.TryParse(it.ToString(), out v2) && v2 > 0) eggArr.Add(v2); }
                    var foodArr = new List<string>();
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("foods", out var fd) && fd.ValueKind == JsonValueKind.Array)
                        foreach (var it in fd.EnumerateArray()) { string s2 = it.ToString(); if (!string.IsNullOrWhiteSpace(s2)) foodArr.Add(s2.Trim()); }
                    return Entrypoint.Play.Run(card.Value, hab, 60000, eggArr.Count > 0 ? eggArr.ToArray() : null, foodArr.Count > 0 ? foodArr.ToArray() : null, args.ValueKind == JsonValueKind.Object && args.TryGetProperty("skip", out var sk) && sk.ValueKind == JsonValueKind.True, discount);
                }
                case "lay_eggs":
                {
                    // 无参 = 只读面板信息
                    bool hasArg = false;
                    if (args.ValueKind == JsonValueKind.Object)
                        foreach (var pr in args.EnumerateObject())
                            if (pr.Name == "count" || pr.Name == "picks" || pr.Name == "decision") hasArg = true;
                    if (!hasArg) return Entrypoint.Eggs.RunInfo(30000);
                    int? eDec = GetInt(args, "decision");
                    if (eDec.HasValue && eDec.Value > 0)
                        return Entrypoint.Eggs.Resume(eDec.Value, 30000);
                    var eggPicks = new List<int>();
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("picks", out var ep) && ep.ValueKind == JsonValueKind.Array)
                        foreach (var it in ep.EnumerateArray()) { int v2; if (int.TryParse(it.ToString(), out v2) && v2 > 0) eggPicks.Add(v2); }
                    int exch = 0;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("exchange", out var exv))
                        int.TryParse(exv.ToString(), out exch);
                    int dmode = 0;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("discard", out var dcv))
                    {
                        string ds = dcv.ToString();
                        if (ds == "food") dmode = 1; else if (ds == "card") dmode = 2;
                    }
                    if (eggPicks.Count > 0)
                        return Entrypoint.Eggs.Run(eggPicks.ToArray(), 90000, exch, dmode);
                    // 旧的 count 写法已删除：只保留 picks（按鸟 id 逐个放蛋，同一只可重复）
                    return "[error] lay_eggs 需要 picks: 要放蛋的鸟 id 列表,如 [115,115,12]（先无参调用看有空蛋槽的鸟）";
                }
                case "ability_settle":
                {
                    string act = null;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("action", out var ab) && ab.ValueKind == JsonValueKind.String) act = ab.GetString();
                    // 【B7】field= 直接按字段按下（_rollButton / _cacheToggle / Or 分支 Toggle ...）
                    string fld = null;
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("field", out var fv) && fv.ValueKind == JsonValueKind.String) fld = fv.GetString();
                    if (!string.IsNullOrEmpty(fld)) return Game("ability:field:" + fld, 20000);
                    if (act == "settle" || act == "auto")
                    {
                        int budget = GetInt(args, "budget") ?? 8;
                        int settleTimeout = GetInt(args, "timeout_ms") ?? 25000;
                        var foods = new System.Collections.Generic.List<string>();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("foods", out var fa) && fa.ValueKind == JsonValueKind.Array)
                            foreach (var it in fa.EnumerateArray()) if (it.ValueKind == JsonValueKind.String) foods.Add(it.GetString());
                        var eggs = new System.Collections.Generic.List<int>();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("eggs", out var ea) && ea.ValueKind == JsonValueKind.Array)
                            foreach (var it in ea.EnumerateArray()) { int ev; if (it.ValueKind == JsonValueKind.Number && it.TryGetInt32(out ev) && ev > 0) eggs.Add(ev); }
                        // 【选卡】picks=[卡id...]：只做一件事，按 id 点卡（托盘 OnCardSelected / 手牌点两次）
                        var picks = new System.Collections.Generic.List<int>();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("picks", out var pa) && pa.ValueKind == JsonValueKind.Array)
                            foreach (var it in pa.EnumerateArray()) { int pv; if (it.ValueKind == JsonValueKind.Number && it.TryGetInt32(out pv) && pv > 0) picks.Add(pv); }
                        // 【选鸟】birds=[鸟id...]：只在候选多于一只时需要
                        var birds = new System.Collections.Generic.List<int>();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("birds", out var ba) && ba.ValueKind == JsonValueKind.Array)
                            foreach (var it in ba.EnumerateArray()) { int bv; if (it.ValueKind == JsonValueKind.Number && it.TryGetInt32(out bv) && bv > 0) birds.Add(bv); }
                        string give = null, receive = null;
                        // 【A5】Or 分支字段名 / 【A4】移鸟目的地（森林·草原·湿地）
                        string branch = null, toward = null;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("branch", out var brv) && brv.ValueKind == JsonValueKind.String) branch = brv.GetString();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("toward", out var twv) && twv.ValueKind == JsonValueKind.String) toward = twv.GetString();
                        // 【R66】复制能力：目标玩家
                        string player = null;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("player", out var plv) && plv.ValueKind == JsonValueKind.String) player = plv.GetString();
                        // 【R92】抽奖励卡窗：keep=收下 / discard=弃掉换食物
                        string bonus = null;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("bonus", out var bnv) && bnv.ValueKind == JsonValueKind.String) bonus = bnv.GetString();
                        // 【P1】keep=[卡id...]：保留哪些卡（先选卡→按 keep 开关→NEXT）
                        var keep = new System.Collections.Generic.List<int>();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("keep", out var ka) && ka.ValueKind == JsonValueKind.Array)
                            foreach (var it in ka.EnumerateArray()) { int kv; if (it.ValueKind == JsonValueKind.Number && it.TryGetInt32(out kv) && kv > 0) keep.Add(kv); }
                        // 【P1】stage=动作名：无阶段位窗口的兜底（产蛋/塞牌/抽卡/储食/取食/弃）
                        string stage = null;
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("stage", out var sgv) && sgv.ValueKind == JsonValueKind.String) stage = sgv.GetString();

                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("give", out var gv) && gv.ValueKind == JsonValueKind.String) give = gv.GetString();
                        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("receive", out var rv) && rv.ValueKind == JsonValueKind.String) receive = rv.GetString();
                        lock (_gameGate) { return Entrypoint.Settle.Run(budget, settleTimeout, foods.Count > 0 ? foods.ToArray() : null, eggs.Count > 0 ? eggs.ToArray() : null, picks.Count > 0 ? picks.ToArray() : null, birds.Count > 0 ? birds.ToArray() : null, give, receive, branch, toward, player, bonus, keep.Count > 0 ? keep.ToArray() : null, stage); }
                    }
                    return Game("ability" + (string.IsNullOrEmpty(act) ? "" : ":" + act), 20000);
                }
                case "wait_turn":
                    return WaitTurn(args);
                case "command":
                    if (!DevMode) return "[error] 生产模式不提供调试命令（command）";
                    return Command(args);
                case "setup_match":
                {
                    string a = "";
                    if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("args", out var av) && av.ValueKind == JsonValueKind.String)
                        a = av.GetString() ?? "";
                    if (!DevMode && a.IndexOf("start=1", StringComparison.Ordinal) >= 0)
                        return "[error] 生产模式不允许通过 setup 直接开局；请进入游戏菜单手动开始。";
                    // 【R118】固定导航流程（用户指定，只点一次）：
                    //   等主界面 → 2s → 点「开始」→ 1s → 点「自定义游戏」→ 1s → 写参数
                    if (!string.IsNullOrEmpty(a))
                    {
                        string sr0 = (Game("seatready", 8000) ?? "").Trim();
                        if (!sr0.Contains("是"))
                        {
                            // 不在座位页：只有在主界面才允许走导航，避免在对局里傻等 60s
                            string st0 = (Game("state", 8000) ?? "").Trim();
                            if (st0.Contains("对局=进行中") || st0.Contains("选牌=是"))
                                return "❌ 当前在对局/选牌中,setup 只能在主界面或座位设置页调用。当前: " + st0;
                            string waitLog = "";
                            for (int i = 0; i < 30; i++)
                            {
                                string mm = (Game("mainmenu", 8000) ?? "").Trim();
                                if (mm.Contains("mainmenu 是")) { waitLog = "主界面已就绪(" + i + "s)"; break; }
                                Thread.Sleep(1000);
                            }
                            if (waitLog.Length == 0) return "❌ 30 秒内没等到主界面（开始按钮）,未做任何点击。";
                            Thread.Sleep(2000);
                            Game("clickstart", 8000);
                            Thread.Sleep(1000);
                            Game("clickcustom", 8000);
                            Thread.Sleep(1000);
                        }
                        string ready = (Game("seatready", 8000) ?? "").Trim();
                        if (!ready.Contains("是")) return "❌ 已按固定流程点击（开始→自定义）,但没到座位设置页: " + ready;
                    }
                    if (string.IsNullOrEmpty(a))
                    {
                        // 无参 = 「进设置页 → 报当前配置 → 让模型选直接开始还是自己设」
                        string sr = (Game("seatready", 8000) ?? "").Trim();
                        if (!sr.Contains("是"))
                        {
                            string wl = "";
                            for (int i = 0; i < 30; i++)
                            {
                                string mm = (Game("mainmenu", 8000) ?? "").Trim();
                                if (mm.Contains("mainmenu 是")) { wl = "ok"; break; }
                                Thread.Sleep(1000);
                            }
                            if (wl.Length == 0) return "❌ 30 秒内没等到主界面（开始按钮）,未做任何点击。";
                            Thread.Sleep(2000);
                            Game("clickstart", 8000);
                            Thread.Sleep(1000);
                            Game("clickcustom", 8000);
                            Thread.Sleep(1000);
                            string rdy = (Game("seatready", 8000) ?? "").Trim();
                            if (!rdy.Contains("是")) return "❌ 没能进入「座位设置」页: " + rdy;
                        }
                        string fmt = (Game("cfgfmt", 12000) ?? "").Trim();
                        return fmt + "\n\n" + SetupChoiceHint();
                    }
                    // 到页后逐项写参数：每项先读当前设置（cfgnow），值相同就跳过
                    var segs2 = a.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    var log2 = new StringBuilder();
                    string[] dlcKeys = { "base", "ss", "ee", "oe", "ae", "uk", "as", "ec", "us" };
                    int applied2 = 0;
                    foreach (string raw2 in segs2)
                    {
                        string seg2 = raw2.Trim();
                        if (seg2.Length == 0) continue;
                        int eq2 = seg2.IndexOf('=');
                        string k2 = eq2 > 0 ? seg2.Substring(0, eq2).Trim().ToLowerInvariant() : "";
                        string v2 = eq2 > 0 ? seg2.Substring(eq2 + 1).Trim() : "";
                        string cfg2 = (Game("cfgnow", 8000) ?? "").Trim();
                        int curMode2 = -1, curOrder = -1, curGoal = -1;
                        var curSeat2 = new int[5];
                        var curDlc = new int[dlcKeys.Length];
                        for (int i = 0; i < 5; i++) curSeat2[i] = -1;
                        try
                        {
                            int mi = cfg2.IndexOf("mode=");
                            if (mi >= 0) int.TryParse(cfg2.Substring(mi + 5).Split(' ')[0], out curMode2);
                            int oi = cfg2.IndexOf(" order=");
                            if (oi >= 0) int.TryParse(cfg2.Substring(oi + 7).Split(' ')[0], out curOrder);
                            int gi = cfg2.IndexOf(" goal=");
                            if (gi >= 0) int.TryParse(cfg2.Substring(gi + 6).Split(' ')[0], out curGoal);
                            int di = cfg2.IndexOf(" dlc=");
                            if (di >= 0)
                            {
                                var dv = cfg2.Substring(di + 5).Trim().Split(',');
                                for (int i = 0; i < dlcKeys.Length && i < dv.Length; i++) int.TryParse(dv[i], out curDlc[i]);
                            }
                            for (int i = 0; i < 5; i++)
                            {
                                int si = cfg2.IndexOf(" s" + (i + 1) + "=");
                                if (si < 0) continue;
                                string vv = cfg2.Substring(si + (" s" + (i + 1) + "=").Length);
                                int end = vv.IndexOfAny(new[] { '/', '(' });
                                if (end > 0) int.TryParse(vv.Substring(0, end), out curSeat2[i]);
                            }
                        }
                        catch { }
                        bool same2 = false;
                        if (k2 == "mode") { int mm; if (int.TryParse(v2, out mm)) same2 = curMode2 == (mm == 2 ? 5 : 0); }
                        else if (k2 == "seats")
                        {
                            var ps = v2.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            if (ps.Length == 5)
                            {
                                same2 = true;
                                for (int i = 0; i < 5; i++)
                                {
                                    int want;
                                    if (!int.TryParse(ps[i].Trim(), out want) || curSeat2[i] != want) { same2 = false; break; }
                                }
                            }
                        }
                        else if (k2 == "order") { int oo; if (int.TryParse(v2, out oo)) same2 = curOrder == oo; }
                        else if (k2 == "goal")
                        {
                            int gg;
                            if (int.TryParse(v2, out gg)) same2 = (curMode2 == 5) || curGoal == gg;   // 对决模式无目标版块
                        }
                        else if (k2 == "dlc")
                        {
                            var want = new System.Collections.Generic.HashSet<string>();
                            foreach (var kk in v2.Split(',')) { string t = kk.Trim().ToLowerInvariant(); if (t.Length > 0) want.Add(t); }
                            same2 = true;
                            for (int i = 0; i < dlcKeys.Length; i++)
                            {
                                int expect = (want.Contains(dlcKeys[i]) || i <= 1) ? 1 : 0;
                                if (curDlc[i] != expect) { same2 = false; break; }
                            }
                        }
                        if (same2) { log2.AppendLine("[" + seg2 + "] : 与当前设置相同,已跳过"); continue; }
                        if (applied2 > 0) Thread.Sleep(2000);
                        string rr = (Game("setup:" + seg2, 120000) ?? "").Trim();
                        applied2++;
                        log2.AppendLine(rr);
                    }
                    // 开局后只等 3s 让转场开始，真正的等待交给 draft（它会等 5 张候选）
                    if (a.IndexOf("start=1", StringComparison.Ordinal) >= 0)
                    {
                        return (log2.ToString().Trim() + "\n[下一步] : 调用 pick_draft(无参)来等待并选择起始资源").Trim();
                    }
                    string fmt2 = (Game("cfgfmt", 12000) ?? "").Trim();
                    if (applied2 == 0)
                        return log2.ToString().Trim() + "\n" + fmt2 + "\n[下一步] : 可继续填写未填写的参数,如果当前设置已满意,可填写start=1开始游戏";
                    return log2.ToString().Trim() + "\n" + fmt2 + "\n[下一步] : 可继续填写未填写的参数,如果当前设置已满意,可填写start=1开始游戏";
                }
                default:
                    return "[error] 未知工具 " + name + "；可用: " + string.Join(",", Array.ConvertAll(Tools, t => t.Name));
            }
        }
        catch (Exception e)
        {
            return "[error] " + e.GetType().Name + ": " + e.Message;
        }
    }

        private static string SetupChoiceHint()
    {
        return string.Join("\n", new[]
        {
            "[参数提示] : 只写想改的键即可,用分号分隔,和当前相同的项会自动跳过",
            "[mode] : 1=标准模式  2=对决模式(测试阶段未适配)",
            "[seats] : 5 个座位按 1→5 填: 0=空位,1=真人(1号位始终保持真人),2=简单AI,3=普通AI,4=困难AI",
            "[order] : 0=按座位顺序开始回合,1=随机乱序开始回合",
            "[goal] : 0=竞争计分(共用轮次面板抢分数),1=独立计分(各自面板独立计分)",
            "[默认已选dlc] : 默认基础+ss雨燕包；",
            "[可选dlc] : ee欧洲玩法,oe大洋洲玩法,ae亚洲玩法,uk英国卡包,as亚洲卡包,ec欧洲卡包,us美国卡包",
            "[start] 1=立即开局（其余键都不写时就是「按当前设置直接开始」）",
            "",
            "[下一步] : 2选1",
            " · 直接按当前比赛设置开局 → setup_match(args=\"start=1\")",
            " · 先改设置再开局 → setup_match(args=\"seats=1,2,3,4,0;start=1\")",
        });
    }

    private static string Game(string cmd, int timeoutMs = 15000)
    {
        lock (_gameGate)
        {
            // 【R161】scores：先等 2s → 按空格跳过结算进度条 → 等 1s → 只读一次（避免轮询卡顿）
            if (cmd == "scores")
            {
                System.Threading.Thread.Sleep(2000);
                try { Entrypoint.McpRun("acceptfast", 6000); } catch { }
                System.Threading.Thread.Sleep(1000);
            }
            string r = Entrypoint.McpRun(cmd, timeoutMs);
            Log("cmd> " + cmd + " => " + (r == null ? "null" : r.Length > 300 ? r.Substring(0, 300) + "…" : r));
            return r ?? "";
        }
    }

    private static string RequireMatch(string what)
    {
        return "[error] " + what + " 只在游戏对局中可用。当前不在对局: 先用 setup_match（args 形如 mode=1;dlc=base;seats=1,4;start=1）开局,或确认游戏窗口已经进入牌桌。";
    }

    private static string GetState(JsonElement args)
        {
            int? one = GetInt(args, "bird");
            if (!one.HasValue) one = GetInt(args, "card");
            if (!one.HasValue) one = GetInt(args, "id");
            if (one.HasValue) return GetCardDetail(one.Value);
            return GetStateAll();
        }

        private static string GetStateAll()
        {
        string l1 = Game("l1");
        string bad = null;
        if (l1.Contains("未开始对局") || l1.Contains("找不到我方")) bad = l1.Trim();
        string state = Game("state");
        if (bad != null)
            return "不在对局中（" + bad + "）。用 setup_match 开局（args 里带 start=1）,或先 wingspan_launch。\n界面: " + state;
        var sb = new StringBuilder();
        sb.Append(l1.TrimEnd()).Append('\n');
        sb.Append("界面 ").Append(state.Trim());
        return sb.ToString();
    }

    private static readonly string[] ReadOnlyPrefixes = new string[]
    {
        "sprites:", "sigfields:", "classfields:", "fields:", "classes:", "sig:", "wins", "nectar", "state", "l1",
        "hand", "feeder", "foodcount", "habread", "hslots", "dlcinfo", "seatraw", "variants",
        "ui_settings", "allbuttons", "ancestors:", "parent:", "classparent:", "inst:", "meths:", "enumdump:", "quota", "scores",
        "beakdump", "card_fields:", "cardstd:", "bonusstd:", "info:", "tr:", "i2find", "draftsummary", "draftbonus", "trayinfo", "draftcard:", "bannercheck", "btndump", "scdump", "goaldump", "rscore", "forcebanner", "skip", "bmdig", "hi", "hl", "hlall", "who", "interj", "rscoreui", "mainmenu", "uitexts", "pageprobe", "screenprobe", "turn", "now", "carddump", "cfgnow", "cfgfmt", "postclick:", "gos:", "children:", "clickgo:", "treedump:",
    };

    // ===== 【仅测试用途】=====
    // 下面这个 command 工具（含 ReadOnlyPrefixes 白名单）只给开发/测试用，模型正式对局不需要。
    // 插件正式上线时: 把 case "command" 分支与本方法、ReadOnlyPrefixes 一起注释掉；
    // 下次开发需要排查时再注释回来。
    // =====

    private static string Command(JsonElement args)
    {
        string cmd = GetString(args, "cmd");
        if (string.IsNullOrWhiteSpace(cmd)) return "[error] command 需要 cmd 参数,例如 {\"cmd\":\"sigfields:CardSlot\"}";
        string c = cmd.Trim();
        bool allowed = false;
        foreach (var p in ReadOnlyPrefixes)
            if (c.Equals(p, StringComparison.OrdinalIgnoreCase) || c.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { allowed = true; break; }
        if (!allowed) return "[error] 只读命令白名单,拒绝执行: " + c + "\n  允许的前缀: " + string.Join(" / ", ReadOnlyPrefixes);
        string r = Game(c, 20000);
        return string.IsNullOrWhiteSpace(r) ? "(" + c + " 无输出)" : r.Trim();
    }

    private static string Act(JsonElement args)
    {
        string kind = GetString(args, "kind");
        if (kind == null) return "[error] act 需要 kind=food|egg|draw|play";
        kind = kind.Trim().ToLowerInvariant();
        if (kind != "food" && kind != "egg" && kind != "draw" && kind != "play")
            return "[error] kind 只能是 food/egg/draw/play";
        string r = Game("act:" + kind, 20000);
        return "act:" + kind + " →\n" + r.Trim() + (DevMode ? "\n（用 command: decstate / btnsof:<决策类名> 看当前可选按钮,或直接 decide）" : "");
    }

    private static string Decide(JsonElement args)
    {
        string method = GetString(args, "method");
        if (string.IsNullOrWhiteSpace(method)) return "[error] decide 需要 method,例如 OnGainAllButtonClicked";
        method = method.Trim();
        int? index = GetInt(args, "index");
        string cmd = index.HasValue ? "dec1:" + method + ":" + index.Value : "dec:" + method;
        string r = Game(cmd, 20000);
        return r.Trim();
    }

    // 【R99】横幅（回合/轮次/开局过场）必须按 空格 关掉，否则进不去选牌界面
    private static void DismissBannerAndPopups(int times = 1)
    {
        // 横幅只能靠真实空格推进（实测：OnPointerClick 只消外观、PostMessage 无效）
        for (int i = 0; i < times; i++)
        {
            string st = (Game("state", 6000) ?? "").Trim();
            if (!st.Contains("弹窗=有")) return;
            Game("space", 8000);   // 置顶 + 真实空格
            Thread.Sleep(800);
        }
    }

        private static DateTime _lastPickAt = DateTime.MinValue;
    private static DateTime _bonusCachedAt = DateTime.MinValue;
    private static string _bonusCachedLines = "";
        private static string _lastPickSpec = "";

        private static string DraftInfo()
        {
            // 快速退出：对局已开始且不在选牌 → 不必轮询
            string st0 = (Game("state", 8000) ?? "").Trim();
            if (st0.Contains("选牌=否") && st0.Contains("对局=进行中"))
                return "选牌阶段已结束（对局进行中）。当前界面: " + st0;

            var t0 = DateTime.UtcNow;
            string cand = "";
            int lastCnt = -1;
            int accepts = 0;
            bool loggedFirst = false;
            for (int i = 0; i < 120; i++)
            {
                cand = (Game("draft_info", 15000) ?? "").Trim();
                int cnt = cand.Split(new[] { "\n  #" }, StringSplitOptions.None).Length - 1;
                if (cnt > 0 && !loggedFirst) { loggedFirst = true; Log("draft: 首批候选 " + cnt + " 张, 用时 " + (int)(DateTime.UtcNow - t0).TotalMilliseconds + "ms"); }
                if (cnt >= 5) break;
                if (cnt == lastCnt && cnt > 0) break;
                lastCnt = cnt;
                // 面板没铺好：最多点 2 次「接受」（NEXT/AcceptButton，可能是横幅自己的确认键），其余时间只等
                if (cnt == 0 && accepts < 2)
                {
                    string st = (Game("state", 8000) ?? "").Trim();
                    if (st.Contains("弹窗=有"))
                    {
                        accepts++;
                        Log("draft: 候选 0 张且弹窗=有 → accept#" + accepts);
                    Game("space", 8000);   // 所有横幅统一用真实空格（置顶）
                    }
                }
                Thread.Sleep(3000);   // 3s 轮询：最多 120 次（6 分钟）
            }
            Log("draft: 读候选结束 " + lastCnt + " 张, 用时 " + (int)(DateTime.UtcNow - t0).TotalMilliseconds + "ms");
            if (cand != null && cand.Contains("[奖励卡] 0 张"))
            {
                if (_bonusCachedLines.Length > 0 && (DateTime.UtcNow - _bonusCachedAt).TotalSeconds < 60)
                {
                    cand = SpliceBonus(cand, _bonusCachedLines);
                }
                else if (TryReadBonusLines(out string blines))
                {
                    _bonusCachedLines = blines;
                    _bonusCachedAt = DateTime.UtcNow;
                    cand = SpliceBonus(cand, blines);
                }
            }
            if (!cand.Contains("[鸟类卡]") && st0.Contains("选牌=否") && st0.Contains("对局=进行中"))
                return "选牌阶段已结束（对局已开始,手牌为空说明已经选过）。当前界面: " + st0;
            if (cand != null && !cand.Contains("E31")) return cand.Trim();
            string st2 = (Game("state", 8000) ?? "").Trim();
            string nowInfo = (Game("now", 6000) ?? "").Trim();
            return "还没到选牌界面。（" + st2 + "）" + Environment.NewLine + nowInfo + Environment.NewLine + "提示: 若卡面未生成(BirdCardView=0)请等 2 秒再调 pick_draft；不要发键或点 accept。";
        }

    private static int FoodToInt(string nm)
    {
        string s2 = (nm ?? "").Trim().ToLowerInvariant();
        if (s2.Length == 0) return 0;
        int v;
        if (int.TryParse(s2, out v)) return v;
        if (s2.Contains("虫") || s2.Contains("invert")) return 1;
        if (s2.Contains("麦") || s2.Contains("seed") || s2.Contains("grain")) return 2;
        if (s2.Contains("果") || s2.Contains("fruit") || s2.Contains("樱桃")) return 3;
        if (s2.Contains("鱼") || s2.Contains("fish")) return 4;
        if (s2.Contains("鼠") || s2.Contains("rodent")) return 5;
        if (s2.Contains("蜜") || s2.Contains("nectar")) return 6;
        return 0;
    }

    private static string DraftPick(JsonElement args)
    {
        // 统一填参: picks="鸟卡|食物|奖励卡"
        //   数字|数字        → 没选食物（鸟卡 + 奖励卡）
        //   中文|数字        → 没选鸟卡（食物 + 奖励卡）
        //   数字|中文|数字   → 正常（鸟卡|食物|奖励卡）
        // 唯一硬性规则：鸟卡数 + 食物数 = 5；食物只认中文名。
        var birds = new List<string>();
        var foods = new List<string>();
        var bonusIds = new List<string>();
        string spec = GetString(args, "picks");
        if (string.IsNullOrWhiteSpace(spec)) spec = GetString(args, "args");
        bool IsNumList(string s)
        {
            foreach (var x in s.Split(new[] { ',', ' ', '，' }, StringSplitOptions.RemoveEmptyEntries))
                if (!int.TryParse(x.Trim(), out _)) return false;
            return s.Split(new[] { ',', ' ', '，' }, StringSplitOptions.RemoveEmptyEntries).Length > 0;
        }
        void Fill(List<string> into, string s)
        {
            foreach (var x in s.Split(new[] { ',', ' ', '，' }, StringSplitOptions.RemoveEmptyEntries)) into.Add(x.Replace("(Clone)", "").Trim());
        }
        if (!string.IsNullOrWhiteSpace(spec))
        {
            var groups = spec.Split('|');
            if (groups.Length >= 3)
            {
                Fill(birds, groups[0]); Fill(foods, groups[1]); Fill(bonusIds, groups[2]);
            }
            else if (groups.Length == 2)
            {
                string g0 = groups[0].Trim(), g1 = groups[1].Trim();
                bool n0 = IsNumList(g0), n1 = IsNumList(g1);
                if (n0 && n1) { Fill(birds, g0); Fill(bonusIds, g1); }              // 数字|数字 → 没选食物
                else if (!n0 && n1) { Fill(foods, g0); Fill(bonusIds, g1); }         // 中文|数字 → 没选鸟卡
                else if (n0 && !n1) { Fill(birds, g0); Fill(foods, g1); }            // 数字|中文 → 没选奖励卡
                else return "[error] picks 两段格式认不出: 用 数字|数字 或 中文|数字";
            }
            else if (groups.Length == 1)
            {
                if (IsNumList(groups[0])) Fill(birds, groups[0]);
                else Fill(foods, groups[0]);
            }
        }
        // 食物只能填中文名
        foreach (var f in foods)
            if (int.TryParse(f, out _)) return "[error] 食物只认中文名（虫/麦/果/鱼/鼠/蜜）,不要写数字：" + f;
        // 食物不能重复（界面点同种食物第二次会取消）
        if (foods.Count > 0)
        {
            var seenFood = new HashSet<string>();
            foreach (var f in foods)
                if (!seenFood.Add(f)) return "[error] 食物「" + f + "」重复了：同种食物只能选 1 份（点第二次会取消）";
        }
        if (bonusIds.Count > 0 && !int.TryParse(bonusIds[0], out _))
            return "[error] 奖励卡 id 不是数字: \"" + bonusIds[0] + "\"（本次未对界面做任何操作）";
        bool bonusOnly = birds.Count == 0 && foods.Count == 0;
        if (!bonusOnly)
        {
            if (birds.Count + foods.Count != 5)
                return "鸟卡 " + birds.Count + " + 食物 " + foods.Count + " = " + (birds.Count + foods.Count) + ",规则要求合计 5 份。格式: 鸟卡|食物|奖励卡（数字|数字=没选食物；中文|数字=没选鸟卡）";
            foreach (var f in foods)
                if (FoodToInt(f) <= 0) return "[error] 认不出食物 \"" + f + "\",可用: 虫/麦/果/鱼/鼠/蜜。请改好参数重新提交（本次未对界面做任何操作）。";
        }
        else if (bonusIds.Count == 0)
            return "[error] 空提交: 要么给 鸟卡+食物（合计 5 份）,要么只给奖励卡 id（picks=\"||14\"）";
        var foodNums = new List<string>();
        foreach (var f in foods) foodNums.Add(FoodToInt(f).ToString());
        string specKey = (bonusOnly ? "BONUS|" : "CARDS|") + string.Join(",", birds) + "|" + (bonusIds.Count > 0 ? bonusIds[0] : "") + "|" + string.Join(",", foodNums);
        if (_lastPickSpec == specKey && (DateTime.UtcNow - _lastPickAt).TotalSeconds < 15)
            return "刚提交过完全相同的参数（" + (int)(DateTime.UtcNow - _lastPickAt).TotalSeconds + " 秒前）,可能还在跑。\n请先 pick_draft（无参）或 get_state 看结果；重复提交同一张卡会把它取消掉。";

        // ===== 只提交奖励卡（起始资源窗的 Bonus 页）=====
        if (bonusOnly)
        {
            string rb = (Game("draft_bonus_pick:" + bonusIds[0], 20000) ?? "").Trim();
            if (rb.Contains("E") && rb.StartsWith("E")) return rb;
            string stB = "";
            for (int i = 0; i < 8; i++)
            {
                Thread.Sleep(700);
                stB = (Game("state", 8000) ?? "").Trim();
                if (!stB.Contains("弹窗=有")) break;
            }
            // 奖励卡必须在当前候选里，否则 bonus: 会失败且流程已点过 NEXT（会卡坏界面）
        if (bonusIds.Count > 0 && !bonusOnly)
        {
            string probeB = (Game("draft_info", 12000) ?? "").Trim();
            if (!probeB.Contains("id=" + bonusIds[0]))
                return "[error] 奖励卡 id=" + bonusIds[0] + " 不在当前候选里。本次未对界面做任何操作；重新调 pick_draft() 看 B# 列表再提交。";
        }

        _lastPickSpec = specKey; _lastPickAt = DateTime.UtcNow;
            return rb + "\n✔ 已选奖励卡 id=" + bonusIds[0] + "\n" + (Game("draftsummary", 12000) ?? "").Trim();
        }

        _lastPickSpec = specKey; _lastPickAt = DateTime.UtcNow;
        string bonusArg = bonusIds.Count > 0 ? bonusIds[0] : "";
        string cmd = "draft_pick:" + string.Join(",", birds) + "|" + bonusArg + "|" + string.Join(",", foodNums);
        string r = Game(cmd, 25000);
        if (r != null && r.TrimStart().StartsWith("E")) return r.Trim();   // 参数/流程错误直接返回，不要当成成功

        // ===== 判定完成：看流程队列是否跑完、最后一步是不是 pickcheck 成功 =====
        //   成功标准（用户口径）：奖励卡选完、点过「继续」即算完成，不再报“没确认”。
        string fs = "";
        bool finished = false;
        for (int i = 0; i < 15; i++)
        {
            Thread.Sleep(2000);
            fs = (Game("flowstate", 10000) ?? "").Trim();
            if (fs.Contains("剩余=0")) { finished = true; break; }
        }
        string verdict;
        if (fs.Contains("中止="))
            verdict = "⚠ 选牌流程中止: " + fs.Substring(fs.IndexOf("中止=") + 3).Trim();
        else if (finished)
            verdict = "✔ 选牌流程已完成（点过继续）";
        else
            verdict = "⏳ 选牌流程仍在跑（" + fs + "）";
        string summary = (Game("draftsummary", 12000) ?? "").Trim();
        // 选牌刚结束：对手还没开始选牌，不存在有意义的对手信息，统一不输出
        int oppIdx = summary.IndexOf("[对手]", StringComparison.Ordinal);
        if (oppIdx >= 0) summary = summary.Substring(0, oppIdx).TrimEnd();
        // 没给奖励卡 → 翻到 Bonus 页把候选读出来，让模型再补一次
        string bonusTip = "";
        if (bonusIds.Count == 0) bonusTip = TryReadBonusCandidates();
        if (finished && !fs.Contains("中止="))
            return summary + "\n[提示] 使用 wait_turn 等待其他玩家完成选牌并进入自己的回合。";
        return (r ?? "").Trim() + "\n" + verdict + (bonusTip.Length > 0 ? "\n" + bonusTip : "") + "\n" + summary;
    }

    // 翻到 Bonus 页读卡面，读完翻回；成功返回 true
    private static bool TryReadBonusLines(out string lines)
    {
        lines = "";
        string clk = (Game("clickgo:ToggleBonus", 8000) ?? "").Trim();
        if (!clk.Contains("OnPointerClick")) return false;
        string b = null;
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (true)
        {
            b = (Game("draftbonus", 15000) ?? "").Trim();
            if (!b.StartsWith("draftbonus 0")) break;
            if (DateTime.UtcNow > deadline) break;
            Thread.Sleep(200);
        }
        Game("clickgo:ToggleFood", 8000);
        Thread.Sleep(200);
        string[] bl = b.Split('\n');
        int n = 0;
        if (bl.Length > 0 && bl[0].StartsWith("draftbonus ")) int.TryParse(bl[0].Substring(11).Trim(), out n);
        if (n <= 0) return false;
        var sb = new StringBuilder();
        for (int i = 1; i < bl.Length; i++) if (bl[i].Trim().Length > 0) sb.AppendLine(bl[i].TrimEnd());
        lines = sb.ToString();
        Log("draft: 翻页读到奖励卡 " + n + " 张");
        return true;
    }

    // 把 "B#..." 行拼进 cand 的 [奖励卡] 段（第 0 行是头）
    private static string SpliceBonus(string cand, string bonusLines)
    {
        int n = 0;
        foreach (string l in bonusLines.Split('\n')) if (l.TrimStart().StartsWith("B#")) n++;
        var sb = new StringBuilder();
        foreach (string line in cand.Split('\n'))
        {
            if (line.StartsWith("[奖励卡]"))
            {
                sb.AppendLine("[奖励卡] " + n + " 张");
                sb.Append(bonusLines.EndsWith("\n") ? bonusLines : bonusLines + "\n");
            }
            else sb.AppendLine(line);
        }
        return sb.ToString();
    }

    // 起始资源窗：ToggleBonus 翻到奖励卡页 → 读卡面 → 翻回；读不到返回空串
    private static string TryReadBonusCandidates()
    {
        try
        {
            string clk = (Game("clickgo:ToggleBonus", 8000) ?? "").Trim();
            if (!clk.Contains("OnPointerClick")) return "";
                Thread.Sleep(1500);
            string b = (Game("draftbonus", 15000) ?? "").Trim();
            Game("clickgo:ToggleFood", 8000);
            Thread.Sleep(300);
            string[] bl = b.Split('\n');
            int nb = 0;
            if (bl.Length > 0 && bl[0].StartsWith("draftbonus ")) int.TryParse(bl[0].Substring(11).Trim(), out nb);
            if (nb <= 0) return "";
            var sb = new StringBuilder("当前奖励卡候选（选 1 张）: ");
            for (int i = 1; i < bl.Length; i++) if (bl[i].Trim().Length > 0) sb.Append("\n" + bl[i].TrimEnd());
            sb.Append("\n下一步: pick_draft(picks=\"||<id>\")");
            return sb.ToString();
        }
        catch { return ""; }
    }

    private static string WaitTurn(JsonElement args)
    {
        int timeout = GetInt(args, "timeout_ms") ?? 120000;
        // 单次上限 4 分钟：客户端 HTTP（undici）默认 bodyTimeout 300s，超过会被掐断
        if (timeout > 240000) timeout = 240000;
        if (timeout < 2000) timeout = 2000;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string lastTurn = "", lastNow = "", lastNote = "";
        int settleTries = 0;
        bool roundScoreReported = false;   // 每轮只读一次分
        int scoreClicks = 0;                // 每轮最多点 2 次继续（跳过动画 + 关面板）
        string roundScoreText = "";   // 本轮计分面板读到的分数（附在最终返回里）
        bool bannerSent = false;   // 一次 wait_turn 只发一次空格（发第二次会触发栖息地动作）
        string lastSig = ""; int sameCount = 0; string lastBranch = ""; int bannerWait = 0;
        while (sw.ElapsedMilliseconds < timeout)
        {
            lastTurn = (Game("turn", 8000) ?? "").Trim();
            string bannerNow = (Game("bannercheck", 8000) ?? "").Trim();   // 只取“有没有横幅文字”,不看可见性
            string nowPre = (Game("now", 6000) ?? "").Trim();
            lastNow = nowPre;

            string slot = "";
            var mSlot = System.Text.RegularExpressions.Regex.Match(lastTurn, @"当前座位=(-?\d+)");
            if (mSlot.Success) slot = mSlot.Groups[1].Value;
            // 轮转制：当前座位号会变，唯一可靠的是“控制器颜色 == 我的颜色”
            bool mine = Entrypoint.IsMyTurnById();
            string dcls = Entrypoint.DecisionClass();
            bool decisionUp = nowPre.IndexOf("_Decision", StringComparison.Ordinal) >= 0 || (dcls.Length > 0 && dcls.IndexOf("_Decision", StringComparison.Ordinal) >= 0);
            string sig = nowPre + "|" + bannerNow + "|" + dcls + "|" + (mine ? "M" : "N");
            if (sig == lastSig) sameCount++; else { sameCount = 0; lastSig = sig; }
            if (sameCount >= 12) return "卡住: 状态连续 12 次未变（分支=" + lastBranch + "）" + Environment.NewLine + lastNow + Environment.NewLine + lastTurn + Environment.NewLine + "横幅: " + bannerNow + Environment.NewLine + (lastNote.Length > 0 ? "最近动作: " + lastNote : "");


            // ① 已经在选行动：轮到我了，直接交还（绝不再按任何键，C 在这里等于执行当前栖息地动作）
            // 判据：我的玩家ID == 当前行动玩家ID（轮转制下座位号会变，不能用座位 0）
            if (nowPre.Contains("ChooseAction") && mine)
            {
                string l1 = Game("l1", 8000);
                string tmpTurn = (!lastTurn.Contains("是我的回合=True") && mine) ? "[临时回合] 被其他玩家能力影响，需要我方响应" + Environment.NewLine : "";
                return tmpTurn + (roundScoreText.Length > 0 ? "[本轮计分]" + Environment.NewLine + roundScoreText + Environment.NewLine : "") + "轮到你了\n" + nowPre + "\n" + lastTurn + "\n" + (l1 ?? "").Trim();
            }

            // ② 跳过弹窗：点它自己的 Skip/Continue（发 C 会被它当成确认吃掉）
            if (Entrypoint.SkipPopupVisible())
            {
                try { lastNote = Entrypoint.SkipPopupDismiss(); } catch (Exception ex) { lastNote = "跳过窗异常: " + ex.Message; }
                Thread.Sleep(1500);
                continue;
            }

            bool bannerText = bannerNow.Contains("[开始回合]") || bannerNow.Contains("[任意处]") || bannerNow.Contains("[继续]");

            // ③-0 回合结束计分面板（优先于决策/能力窗口，否则会被 settle 点掉）
                lastBranch = "计分面板";
if (!bannerText && Entrypoint.RoundGoalPanelUp() && (Game("l1", 8000) ?? "").Contains("剩余动作0"))
            {
                string l1s = (Game("l1", 8000) ?? "");
                if (scoreClicks < 2)
                {
                    string sc = (roundScoreReported ? "" : (Game("rscore", 12000) ?? "").Trim());
                    if (sc.Length > 0) roundScoreText = sc;
                    roundScoreReported = true; scoreClicks++;
                    Game("go:NEXT", 8000);
                }
                Thread.Sleep(1200);
                continue;
            }

            // ③ 决策/能力窗口：交给 settle，绝不发 C
                lastBranch = "决策窗口";
            if (decisionUp)
            {
                if (nowPre.Contains("WaitForOtherPlayer")) { Thread.Sleep(1500); continue; }
                if (settleTries < 6)
                {
                    if (sw.ElapsedMilliseconds > timeout - 3000) return "等待超时（还有能力窗口未处理完）\n" + lastTurn;
                    settleTries++;
                    try { lastNote = Entrypoint.Settle.Run(8, Math.Max(3000, Math.Min(8000, (int)(timeout - sw.ElapsedMilliseconds))))  ?? ""; }
                    catch (Exception ex) { lastNote = "settle 异常: " + ex.Message; }
                    Thread.Sleep(800);
                    continue;
                }
                Thread.Sleep(1500);
                continue;
            }


            // ④ 回合开始横幅：唯一允许发 C 的地方，一次 wait_turn 只发一次。
            // 走到这里说明 ①②③ 全没命中 = 当前【没有任何决策窗口】，所以“横幅文字”判据不会误伤面板
            //（面板一定会被 ③ 拦掉）。不依赖 TMP 可见性：横幅撤掉后它仍判“可见”，实测不可信。
            lastBranch = "横幅";
            if (bannerText || Entrypoint.TurnBannerUp())
            {
                // 只关自己的回合开始横幅；别人的横幅绝不点（会替别人开始回合）
                if (!Entrypoint.BannerIsMine()) { Thread.Sleep(2000); continue; }   // 只处理自己的回合横幅/影响我的能力横幅
                if (bannerSent) { bannerWait++; if (bannerWait >= 3) return "横幅已发空格但仍未关闭（分支=横幅）" + Environment.NewLine + lastNow + Environment.NewLine + lastTurn + Environment.NewLine + "最近动作: " + lastNote; Thread.Sleep(1500); continue; }
                Thread.Sleep(1000);
                lastNote = (Game("acceptfast", 15000) ?? "").Trim();
                if (lastNote.Contains("不在前台") || lastNote.Contains("找不到游戏窗口"))
                    return "横幅在,但游戏窗口无法置顶,已停止(未发送按键)。请手动点一下游戏窗口后重试。\n" + lastTurn + "\n" + bannerNow;
                bannerSent = true;
                lastNow = (Game("now", 8000) ?? "").Trim();
                if (lastNow.Contains("ChooseAction"))
                {
                    string l1 = Game("l1", 8000);
return (roundScoreText.Length > 0 ? "[本轮计分]" + Environment.NewLine + roundScoreText + Environment.NewLine : "") + "轮到你了\n" + lastNow + "\n" + lastTurn + "\n" + (l1 ?? "").Trim();
                }
                continue;
            }

            // ⑤ 其它（对手回合/公告/动画/过渡）：干等，不发任何键
            Thread.Sleep(1500);
        }
        lastTurn = (Game("turn", 8000) ?? "").Trim();
        lastNow = (Game("now", 8000) ?? "").Trim();
        string bn = (Game("bannercheck", 8000) ?? "").Trim();
        if (lastNow.Contains("ChooseAction"))
        {
            string l1 = Game("l1", 8000);
return (roundScoreText.Length > 0 ? "[本轮计分]" + Environment.NewLine + roundScoreText + Environment.NewLine : "") + "轮到你了\n" + lastNow + "\n" + lastTurn + "\n" + (l1 ?? "").Trim();
        }
                string who = "";
        var s2 = System.Text.RegularExpressions.Regex.Match(lastTurn, @"当前座位=(-?\d+)");
        if (s2.Success && s2.Groups[1].Value != "-1") who = "当前是 " + (int.Parse(s2.Groups[1].Value) + 1) + " 号玩家在操作";
        var c2 = System.Text.RegularExpressions.Regex.Match(lastTurn, @"控制器颜色=c(\d+)");
        if (c2.Success) who += "（颜色 c" + c2.Groups[1].Value + "）";
        return "超时: " + timeout + "ms 内没轮到我。" + (who.Length > 0 ? who + "。" : "")
            + "\n" + lastNow + "\n" + lastTurn + "\n横幅: " + bn
            + (lastNote.Length > 0 ? "\n最近动作: " + lastNote : "")
            + "\n（若仍在等对手,可直接再调一次 wait_turn 继续等）";
    }
        // 【R98】能力文本：lionfish\abilities.json（id -> 中文能力描述）
        private static string AbilityOf(int id)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lionfish", "abilities.json");
                if (!File.Exists(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "abilities.json");
                if (!File.Exists(path)) return "";
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                JsonElement v;
                if (doc.RootElement.TryGetProperty(id.ToString(), out v) && v.ValueKind == JsonValueKind.String) return v.GetString() ?? "";
            }
            catch { }
            return "";
        }

    private static string GetCardDetail(int id)
    {
        // 走游戏侧唯一实现：Entrypoint.UiCardStd（格式见 wingspan-开局信息输出标准.md）
        string r = Game("cardstd:" + id, 15000);
        if (string.IsNullOrWhiteSpace(r)) return "[error] get_state(bird) 没有输出（游戏未就绪？）";
        return r.Trim();
    }

    private static string JStr(JsonElement el, string key)
    {
        if (!el.TryGetProperty(key, out var v)) return "?";
        if (v.ValueKind == JsonValueKind.String) return v.GetString();
        if (v.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            foreach (var x in v.EnumerateArray()) parts.Add(x.ValueKind == JsonValueKind.String ? x.GetString() : x.GetRawText());
            return string.Join("/", parts);
        }
        return v.GetRawText();
    }
    private static string JNum(JsonElement el, string key) => el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetRawText() : "?";
    private static bool JBool(JsonElement el, string key) => el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;

    private static string GetString(JsonElement args, string key)
        => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement args, string key)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i)) return i;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int j)) return j;
        return null;
    }
}
