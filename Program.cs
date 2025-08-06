using ProtoBuf;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
namespace BiliDanmakuCrawler;
public class BiliDanmakuCrawler
{
    static readonly HttpClient client = new();
    static XDocument XML = new();
    static string OutputFileName = "";
    static HashSet<DanmakuElem> danmakus = [];
    static long cid;
    static readonly Random random = new();
    static Config config = Config.LoadConfig();

    static async Task Main(string[] args)
    {
        try
        {
            Console.Title = "B站弹幕爬虫";
            Console.WriteLine("欢迎使用！");

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;

                Task.Run(async () =>
                {
                    WriteXML();
                    await Task.Delay(2000);
                    Environment.Exit(0);
                });
            };

            cid = config.CID;
            OutputFileName = $"{cid}.xml";

            if (string.IsNullOrWhiteSpace(config.StartMonth))
                Console.WriteLine($"StartMonth 已置空，将使用默认值 {DateTime.Today.ToString("yyyy-MM")}");
            if (string.IsNullOrWhiteSpace(config.EndMonth))
                Console.WriteLine("EndMonth 已置空，将获取全弹幕");

            if (config.FastMode)
                Console.WriteLine("FastMode 已启用，将只抓取每个月最后一天的弹幕以加快速度");

            DateTime currentMonth = string.IsNullOrWhiteSpace(config.StartMonth) ? DateTime.Today : DateTime.ParseExact(config.StartMonth, "yyyy-MM", null);
            DateTime? endMonth = string.IsNullOrWhiteSpace(config.EndMonth) ? null : DateTime.ParseExact(config.EndMonth, "yyyy-MM", null);

            if (endMonth.HasValue && currentMonth < endMonth)
            {
                Console.Error.WriteLine("配置错误：StartMonth 应该晚于 EndMonth，用于从未来向过去抓取弹幕");
                return;
            }

            while (true)
            {
                string monthStr = currentMonth.ToString("yyyy-MM");
                List<string> dates;

                if (!config.FastMode)
                {
                    Console.WriteLine($"获取 {monthStr} 有效弹幕日期中...");
                    dates = await GetDanmakuDates(monthStr);

                    if (dates.Count == 0)
                    {

                        int daysInMonth = DateTime.DaysInMonth(currentMonth.Year, currentMonth.Month);
                        dates = Enumerable.Range(1, daysInMonth)
                            .Select(day => new DateTime(currentMonth.Year, currentMonth.Month, day))
                            .Where(date => date <= DateTime.Today)
                            .Select(date => date.ToString("yyyy-MM-dd"))
                            .ToList();

                        Console.WriteLine($"当月有效弹幕日期不可用，将获取本月所有日期弹幕");
                    }
                    else
                    {
                        Console.WriteLine($"即将获取以下日期的弹幕：{string.Join(",", dates)}");
                    }
                }
                else
                {
                    var lastDay = new DateTime(currentMonth.Year, currentMonth.Month, DateTime.DaysInMonth(currentMonth.Year, currentMonth.Month));
                    if (lastDay > DateTime.Today) lastDay = DateTime.Today;

                    dates = [lastDay.ToString("yyyy-MM-dd")];
                }

                foreach (var date in dates)
                {
                    Console.WriteLine($"正在获取 {date} 的弹幕...");
                    var danmakus = await GetDanmakus(date);
                    if (danmakus.Count == 0)
                    {
                        Console.WriteLine("已达到弹幕的边缘辣！停止抓取");
                        return;
                    }

                    BiliDanmakuCrawler.danmakus.UnionWith(danmakus);
                    Console.WriteLine($"获取了 {danmakus.Count} 条，总计 {BiliDanmakuCrawler.danmakus.Count} 条");
                    await Task.Delay(config.DelaySeconds * 1000);
                }

                currentMonth = currentMonth.AddMonths(-1);

                if (endMonth.HasValue && currentMonth < endMonth.Value)
                {
                    Console.WriteLine("已到达配置的终止月份，停止抓取");
                    break;
                }
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("抱歉，似乎出现了一些问题：");
            Console.WriteLine(e);
        }
        finally
        {
            WriteXML();
            Console.ReadKey();
        }
    }


    static async Task<List<string>> GetDanmakuDates(string month)
    {
        var url = "https://api.bilibili.com/x/v2/dm/history/index";
        var query = $"?month={month}&type=1&oid={cid}";

        var request = new HttpRequestMessage(HttpMethod.Get, url + query);
        request.Headers.UserAgent.ParseAdd(GetRandomUserAgent());
        request.Headers.Add("Cookie", $"SESSDATA={GetRandomSessData()}");
        request.Headers.Referrer = new Uri("https://www.bilibili.com/");

        var response = await client.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);


        if (!doc.RootElement.TryGetProperty("data", out var data))
            return [];

        return data.ValueKind == JsonValueKind.Null
            ? []
            : JsonSerializer.Deserialize<List<string>>(data.GetRawText()) ?? [];
    }

    static async Task<List<DanmakuElem>> GetDanmakus(string date)
    {
        var url = "https://api.bilibili.com/x/v2/dm/web/history/seg.so";
        var query = $"?type=1&oid={cid}&date={date}";

        var request = new HttpRequestMessage(HttpMethod.Get, url + query);
        request.Headers.UserAgent.ParseAdd(GetRandomUserAgent());
        request.Headers.Add("Cookie", $"SESSDATA={GetRandomSessData()}");
        request.Headers.Referrer = new Uri("https://www.bilibili.com/");
        HttpResponseMessage? response;
        while (true)
        {
            response = await client.SendAsync(request);
            if (response.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
            {
                Console.WriteLine($"检测到IP被风控，将在 {config.DelaySeconds} 秒后重试...");
                await Task.Delay(config.DelaySeconds * 1000);
                continue;
            }
            response.EnsureSuccessStatusCode();

            try
            {
                var bytes = await response.Content.ReadAsByteArrayAsync();
                var jsonString = System.Text.Encoding.UTF8.GetString(bytes);
                using var doc = JsonDocument.Parse(jsonString);

                var root = doc.RootElement;

                if (root.TryGetProperty("code", out var codeProp))
                {
                    int code = codeProp.GetInt32();
                    string msg = root.GetProperty("message").GetString();
                    Console.WriteLine($"弹幕请求返回错误：{root}");
                    if (code == -702)
                    {
                        Console.WriteLine($"将在 {config.DelaySeconds} 秒后重试...");
                        await Task.Delay(config.DelaySeconds * 1000);
                        continue;
                    }
                    else
                        return [];
                }
            }
            catch (JsonException)
            {
                break;
            }
        }

        var stream = await response.Content.ReadAsStreamAsync();
        var danmakuSeg = Serializer.Deserialize<DmSegMobileReply>(stream);

        return danmakuSeg.elems ?? [];
    }


    static void WriteXML()
    {
        try
        {
            Console.WriteLine("正在保存...");
            AddDanmakusToXML();
            using var fs = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write);
            using var writer = XmlWriter.Create(fs, new XmlWriterSettings { CheckCharacters = false });
            XML.Save(writer);
            Console.WriteLine($"已保存弹幕：总计 {danmakus.Count} 条");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("保存时出现问题（部分弹幕可能缺失）：");
            Console.Error.WriteLine(e);
        }

        void AddDanmakusToXML()
        {
            XML = new(
                new XElement("i",
                    new XElement("chatserver", "chat.bilibili.com"),
                    new XElement("chatid", cid),
                    new XElement("mission", "0"),
                    new XElement("maxlimit", danmakus.Count),
                    new XElement("state", "0"),
                    new XElement("real_name", "0"),
                    new XElement("source", "k-v")
                ));
            XML.Root!.Add
            (
            from danmaku in danmakus
            select new XElement("d",
                new XAttribute("p",
                $"{danmaku.progress / 1000f:F5},{danmaku.mode},{danmaku.fontsize},{danmaku.color},{danmaku.ctime},{danmaku.pool},{danmaku.midHash},{danmaku.id},{danmaku.weight}"),
             danmaku.content));
        }
    }
    static string GetRandomSessData()
    {
        int index = config.SessData.Count > 1 ? random.Next(config.SessData.Count) : 0;
        return config.SessData[index];
    }
    static string GetRandomUserAgent()
    {
        int index = config.UserAgents.Count > 1 ? random.Next(config.UserAgents.Count) : 0;
        return config.UserAgents[index];
    }
}

[ProtoContract]
public class DmSegMobileReply
{
    [ProtoMember(1)]
    public List<DanmakuElem>? elems { get; set; }
}

/// <summary>
/// https://socialsisteryi.github.io/bilibili-API-collect/docs/danmaku/danmaku_proto.html
/// </summary>
[ProtoContract]

public class DanmakuElem
{
    [ProtoMember(1)] public long id { get; set; }
    [ProtoMember(2)] public int progress { get; set; }
    [ProtoMember(3)] public int mode { get; set; }
    [ProtoMember(4)] public int fontsize { get; set; }
    [ProtoMember(5)] public uint color { get; set; }
    [ProtoMember(6)] public string midHash { get; set; }
    [ProtoMember(7)] public string content { get; set; }
    [ProtoMember(8)] public long ctime { get; set; }
    [ProtoMember(9)] public int weight { get; set; }
    [ProtoMember(10)] public string action { get; set; }
    [ProtoMember(11)] public int pool { get; set; }
    [ProtoMember(12)] public string idStr { get; set; }

    public override bool Equals(object? obj) => obj is DanmakuElem other && id == other.id;

    public override int GetHashCode() => id.GetHashCode();
}

public class Config
{
    public List<string> SessData { get; set; } = [""];
    public long CID { get; set; } = default;
    public string StartMonth { get; set; } = string.Empty;
    public string EndMonth { get; set; } = string.Empty;
    public int DelaySeconds { get; set; } = 5;
    public bool FastMode { get; set; } = false;
    public List<string> UserAgents { get; set; } = ["Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/138.0.0.0 Safari/537.36"];
    private const string ConfigFilePath = "BiliDanmakuCrawler.Config.json";

    public static Config LoadConfig()
    {
        if (!File.Exists(ConfigFilePath))
        {
            var defaultConfig = new Config();

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(defaultConfig, options));

            Console.WriteLine($"配置文件不存在，已生成默认配置文件：{ConfigFilePath}。请填写后重新运行");
            Console.ReadKey();
            Environment.Exit(0);
        }

        try
        {
            var json = File.ReadAllText(ConfigFilePath);
            var config = JsonSerializer.Deserialize<Config>(json, new JsonSerializerOptions { });
            if (config == null)
                throw new Exception("配置文件内容为空");
            return config;
        }
        catch (JsonException e)
        {
            throw new Exception("配置文件格式错误", e);
        }
    }
}