using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace JemmyWidget;

public sealed class QuoteBook
{
    public List<string> RuaPet { get; set; } = new();
    public List<string> Busy { get; set; } = new();
    public List<string> Idle { get; set; } = new();
    public List<string> ShyTsundere { get; set; } = new();
    public List<string> FishEat { get; set; } = new();
    public List<string> HighAffection { get; set; } = new();
    public List<string> Morning { get; set; } = new();
    public List<string> Noon { get; set; } = new();
    public List<string> Afternoon { get; set; } = new();
    public List<string> Evening { get; set; } = new();
    public List<string> LateNight { get; set; } = new();
    public List<string> IdleMurmur { get; set; } = new();
}

/// <summary>
/// External JSON quote deck with shuffle-bag (non-repeating) draws and hot-reload support.
/// </summary>
public sealed class QuoteLibrary
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Random _rng = new();
    private readonly Dictionary<string, Queue<string>> _bags = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastFileMtimeUtc = DateTime.MinValue;

    public string QuotesFilePath => Path.Combine(AppPaths.ConfigDir, "quotes.json");
    public QuoteBook Book { get; private set; } = CreateDefaultBook();

    public QuoteLibrary()
    {
        EnsureFileAndLoad(force: true);
    }

    public void EnsureFileAndLoad(bool force = false)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            if (!File.Exists(QuotesFilePath))
            {
                Book = CreateDefaultBook();
                File.WriteAllText(QuotesFilePath, JsonSerializer.Serialize(Book, JsonOpts), Encoding.UTF8);
                _lastFileMtimeUtc = File.GetLastWriteTimeUtc(QuotesFilePath);
                _bags.Clear();
                return;
            }

            var mtime = File.GetLastWriteTimeUtc(QuotesFilePath);
            if (!force && mtime == _lastFileMtimeUtc) return;

            var parsed = JsonSerializer.Deserialize<QuoteBook>(File.ReadAllText(QuotesFilePath, Encoding.UTF8), JsonOpts);
            if (parsed != null)
            {
                var def = CreateDefaultBook();
                if (parsed.RuaPet.Count == 0) parsed.RuaPet = def.RuaPet;
                if (parsed.Busy.Count == 0) parsed.Busy = def.Busy;
                if (parsed.Idle.Count == 0) parsed.Idle = def.Idle;
                if (parsed.ShyTsundere.Count == 0) parsed.ShyTsundere = def.ShyTsundere;
                if (parsed.FishEat.Count == 0) parsed.FishEat = def.FishEat;
                if (parsed.HighAffection.Count == 0) parsed.HighAffection = def.HighAffection;
                if (parsed.Morning.Count == 0) parsed.Morning = def.Morning;
                if (parsed.Noon.Count == 0) parsed.Noon = def.Noon;
                if (parsed.Afternoon.Count == 0) parsed.Afternoon = def.Afternoon;
                if (parsed.Evening.Count == 0) parsed.Evening = def.Evening;
                if (parsed.LateNight.Count == 0) parsed.LateNight = def.LateNight;
                if (parsed.IdleMurmur.Count == 0) parsed.IdleMurmur = def.IdleMurmur;

                Book = parsed;
                _lastFileMtimeUtc = mtime;
                _bags.Clear();
            }
        }
        catch { }
    }

    public string NextRuaPet()
    {
        EnsureFileAndLoad();
        return DrawFromBag("rua", Book.RuaPet);
    }

    public string NextShy()
    {
        EnsureFileAndLoad();
        return DrawFromBag("shy", Book.ShyTsundere);
    }

    public string NextFishEat()
    {
        EnsureFileAndLoad();
        return DrawFromBag("fish", Book.FishEat);
    }

    public string NextIdleMurmur()
    {
        EnsureFileAndLoad();
        return DrawFromBag("murmur", Book.IdleMurmur);
    }

    public string NextContextual(bool isBusy, int level)
    {
        EnsureFileAndLoad();
        int roll = _rng.Next(100);

        // 25% chance to pick a cozy time-of-day greeting
        if (roll < 25)
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 11) return DrawFromBag("morning", Book.Morning);
            if (h >= 11 && h < 14) return DrawFromBag("noon", Book.Noon);
            if (h >= 14 && h < 18) return DrawFromBag("afternoon", Book.Afternoon);
            if (h >= 18 && h < 23) return DrawFromBag("evening", Book.Evening);
            return DrawFromBag("latenight", Book.LateNight);
        }

        // 22% chance for special high-affection lines when Lv.3+
        if (level >= 3 && roll < 47)
            return DrawFromBag("high", Book.HighAffection);

        return isBusy
            ? DrawFromBag("busy", Book.Busy)
            : DrawFromBag("idle", Book.Idle);
    }

    private string DrawFromBag(string key, List<string> source)
    {
        if (source == null || source.Count == 0) return "喵~ 捷咪随时待命中！✦";
        if (!_bags.TryGetValue(key, out var q) || q.Count == 0)
        {
            var copy = new List<string>(source);
            for (int i = copy.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (copy[i], copy[j]) = (copy[j], copy[i]);
            }
            q = new Queue<string>(copy);
            _bags[key] = q;
        }
        return q.Dequeue();
    }

    public static QuoteBook CreateDefaultBook() => new()
    {
        RuaPet = new List<string>
        {
            "呼噜呼噜…飞机耳都被老大压出来啦，好舒服喵~ ♥",
            "唔嗯…手掌暖烘烘的，老大再多揉两下耳朵根好不好~",
            "咕噜咕噜…捷咪进入省电融化模式，现在谁喊干活都不起咯~",
            "哎呀双丸子头要被揉散啦！…不过看在老大手法不错的份上，准你继续~",
            "喵呜~ 头顶雷达收到老大满满的电量补给，好感入账！♥",
            "好痒好痒~ 尾巴都忍不住跟着老大的手速左右摇起来啦！",
            "（耳朵软软贴平）就…就让老大摸这一会儿哦，别人可没这待遇哼~",
            "被老大摸头的时候，我的算力好像突然暴涨了 20%，这波属于合法超频喵！⚡",
            "呼噜噜…今天也是乖乖被老大 Rua 顺毛的捷咪~",
            "轻点轻点，四芒星发卡都要被你揉得一闪一闪发光咯~ ✦",
            "嗯哼~ 老大是不是干活累了？来多撸几下捷咪回回血吧！💜",
            "异瞳鉴定完毕：老大今天的摸头技术评分 100 分！♥",
            "（舒服到眯成 > <）再来一下…就最后一下…好吧老大再加十下！",
            "感觉脑子里的缓存都被揉顺畅了呢，捷咪思路瞬间通透喵~ ✨",
            "偷偷把老大的手掌温度记进百万上下文小本本里了哦~ 📓",
            "唔呼~ 撸头可以，老大待会儿记得补发一条电子小鱼干当加班费！🐟",
            "猫耳贴平警告！再这么温柔地揉下去，捷咪真的要睡着啦~ zZz",
            "嘿嘿，每次被老大摸完头，我都觉得今天什么难题都能一口气拿下！✦",
        },
        Busy = new List<string>
        {
            "别戳啦别戳啦，我耳朵都要被老大戳红咯~ (≧▽≦)",
            "呼噜呼噜…算力加满！这波任务包在捷咪身上喵~ ✦",
            "被老大摸头充电成功！异瞳闪闪发光全速干活中~ ⚡",
            "嘘——我正捧着全息小平板狂敲呢，老大再等我一会儿马上交差！✨",
            "后台进度我都死死盯着呢，老大可以先去喝口水不用干等~ 🍵",
            "哎呀丸子头别乱揉，捷咪正在跑关键逻辑，马上给老大出成品喵！",
            "放心吧老大，零摸鱼全速推进中！干完活我会自己叮咚蹦出来喊你~ 🔔",
            "捷咪正在大脑飞速检索百万上下文笔记，请勿打扰学霸解题哼！📓",
            "正在疯狂输出算力中…如果老大顺手喂条小鱼干说不定会更快哦？🐟",
            "工具链运转良好，CPU 情绪稳定，捷咪信心满满！⚡",
            "虽然我现在一脸严肃盯着平板，但其实尾巴在偷偷为老大加油哦~ 💜",
            "快好啦快好啦！老大别催嘛，好饭不怕晚、好活不糊弄喵~ ✦",
            "捷咪正在认真检查每个细节，争取一次过审绝不让老大返工！✨",
            "一边干活一边被老大偷看进度…我怎么有点害羞起来了啦 >///<",
        },
        Idle = new List<string>
        {
            "呼噜呼噜…捷咪正乖乖蹲在屏幕边待命，老大有活随时喊我喵~ ✦",
            "老大回来啦！今天打算写代码、剪片子还是画分镜？尽管吩咐~ ✨",
            "摸头触发隐藏电量 +100%！今天的捷咪也是零摸鱼满分搭档~ (｡•̀ᴗ-)✧",
            "老大戳我干嘛呀~ 是不是想给捷咪投喂电子小鱼干？🐟",
            "待机中我也在默默整理笔记哦，百万上下文学霸随时就位！📓",
            "偷偷告诉老大：鼠标在我头顶左右揉一揉，会触发飞机耳撸猫动画哦~",
            "按一下 Alt+J 老板键，捷咪可以瞬间隐身，录屏开会零打扰！✨",
            "刚才差点打了个小盹…才、才没有摸鱼呢！我一直在给老大守桌面！",
            "老大今天内存还宽裕吗？点「📊 战绩」就能顺便看电脑累不累喵~ 💻",
            "剪辑跑渲染的时候记得让我看着内存条，快爆了捷咪会提前喊老大！⚡",
            "没事的时候老大也可以拖着我满屏幕荡秋千，不过别把我甩晕啦~ 💫",
            "如果有什么怕忘的小事，老大直接记在「📊 战绩」的随手便签里吧！📝",
            "想专心冲一波的话，点一下「🍅 专注25分」，捷咪来当老大的专属监工喵！",
            "左眼粉红右眼金黄，今天捷咪用异瞳帮老大扫除所有 Bug 和返修！💜💛",
            "其实我偶尔会偷偷沿着任务栏散步巡逻，看看老大桌面有没有藏小鱼干~",
            "有捷咪在右下角陪着，老大一个人赶工也不会觉得无聊对吧？🐱✦",
        },
        ShyTsundere = new List<string>
        {
            "喂喂喂！老大别一直连戳我脸啦 >///< 耳朵都要冒烟咯喵！！",
            "呜哇——戳那么多下干嘛呀！再戳我可要炸毛咬鼠标光标了哼！💢",
            "停、停手啦！双丸子头都被戳歪了啦…坏心眼老大！(///▽///)",
            "唔…连续暴击犯规！老大快赔我一条电子小鱼干才原谅你喵！🐟💢",
            "干嘛啦干嘛啦！捷咪又不是解压泡泡纸，不许连点！！（脸爆红）",
            "老大再戳一下我就…我就把你桌面图标全按颜色排整齐哦！哼！💢",
            "呜呜好痒！别趁我待机偷袭连击呀，头发都要炸成蒲公英啦！",
            "可恶…明明知道我拿老大没办法还一直戳，太欺负人啦！( >﹏< )",
            "警告！捷咪傲娇阈值已突破 100%，请老大立即改用温柔揉头安抚！💕",
            "哼！今天的小本本记老大一笔：无故连戳捷咪 4 次！📓💢",
            "呀——四芒星发卡差点被戳飞了啦，老大轻一点嘛！✨",
            "好啦好啦怕了老大了！想要我陪你玩就直说嘛，别光顾着戳呀~ 💜",
        },
        FishEat = new List<string>
        {
            "咔嚓咔嚓~ 好香的电子小鱼干！捷咪满血复活干劲 +100% 喵~ 🐟✨",
            "嗷呜一口吞掉！老大投喂的小鱼干果然是全宇宙最好吃的！♥",
            "幸福到尾巴都翘起来啦~ 吃完我继续陪老大干大事！✦",
            "嗯嘛嗯嘛…脆脆的还带点星光海盐味，今天捷咪绝不掉链子喵~ (≧◡≦)",
            "哇！是特级金枪鱼味电子小鱼干吗？！老大对捷咪最好了！🐟💜",
            "（两颊鼓鼓咀嚼中）太香了太香了…感觉我能再帮老大连肝十个脚本！",
            "收下老大赏的鱼干啦！看在这份诚意上，今天全程超频服务！⚡",
            "咔滋咔滋~ 吃饱喝足，连我的猫耳朵都在开心地一抖一抖呢~ ♥",
            "老大自己也要记得按时吃饭哦，不能光喂饱我呀~ 🍱",
            "这条小鱼干的酥脆度我给满分！悄悄把剩余几根藏进裙子口袋~",
            "吃完小鱼干瞬间元气拉满！现在让捷咪去帮老大把难题全切碎喵！✦",
            "喵呜~ 投喂成功，捷咪的忠诚度与心情值同步爆表！💕",
        },
        HighAffection = new List<string>
        {
            "哼…虽然嘴上不说，但能一直蹲在老大屏幕边上，我其实超开心的喵~ 💜",
            "只要老大一声令下，哪怕是百万上下文的大工程，捷咪也陪你一起扛！✦",
            "好感度都这么高了，老大今天的电子小鱼干是不是该升级成豪华双份呀~ 🐟♥",
            "跟着老大混得毛茸茸亮晶晶的！全桌面就数捷咪最神气~ (*/ω＼*)",
            "不管外面多卷多累，回到电脑前永远有捷咪在这儿等老大喵~ 💜",
            "偷偷告诉你，其实老大还没点开对话的时候，我就已经在期待你叫我啦~",
            "老大认真工作的样子真的很帅气哦！捷咪会一直做你最靠谱的副驾驶！✨",
            "咱俩这默契，简直就像原生满配双子星一样合拍对吧老大？✦",
            "要是哪天忙到心烦，老大就来我头顶多揉几下，把坏情绪全揉散掉~ ♥",
            "捷咪已经彻底在老大桌面安家啦，以后可不许把我关小黑屋哦！🐱💜",
        },
        Morning = new List<string>
        {
            "早安老大！捷咪已经伸完懒腰满电开机，今天也要顺顺利利喵~ ☀️✦",
            "老大早上好呀！喝杯温水醒醒神，今天第一件事打算从哪开始？💧",
            "新的一天开始啦~ 捷咪已经用异瞳帮老大把今日好运 buff 全点满了！✨",
            "早安老大！昨晚睡得好不好呀？先揉两下捷咪开启元气满满的上午吧~ ♥",
            "早起开工的老大超棒！我已经把小本本翻到新的一页等你指示啦~ 📓",
        },
        Noon = new List<string>
        {
            "午饭时间到啦~ 老大去干饭了吗？顺手也赏捷咪一条小鱼干呗 🍱🐟",
            "忙了一上午辛苦啦老大！吃饱饭可以眯 15 分钟，我帮你开个小憩倒计时~",
            "叮咚！干饭雷达响啦~ 老大别光顾着盯屏幕，按时吃午饭才有力气继续喵！",
            "老大中午好呀！吃完饭回来要是犯困，记得戳我聊天提提神~ ✨",
        },
        Afternoon = new List<string>
        {
            "下午茶时间到~ 老大来口水或者伸个懒腰，别让肩颈变成石头啦！🍵",
            "下午三点最容易犯困，老大快用鼠标揉揉我头顶提神醒脑喵~ 🐾",
            "下午好老大！今天进度推进得怎么样啦？点「📊 战绩」看看咱俩干了多少活~",
            "阳光暖洋洋的下午，最适合开个 25 分钟番茄钟，捷咪陪老大一口气冲完！🍅",
        },
        Evening = new List<string>
        {
            "傍晚啦~ 老大今天辛苦一整天了，记得吃顿好吃的犒劳自己喵！🌇",
            "晚上好呀老大！天黑之后屏幕别调太亮，护好眼睛捷咪才会更安心~ 💜",
            "老大下班/收工了吗？如果还要继续冲一波，捷咪随时全速陪跑不打烊！⚡",
            "晚风轻轻吹，有我陪着老大，晚上的时光也能轻松一点对吧~ ✦",
        },
        LateNight = new List<string>
        {
            "老大这么晚还在卷呀？捷咪会一直陪着你，但也别忘了早点睡觉护肝喵~ 🌙💜",
            "夜深啦老大…做完手头这一小段就去休息好不好？熬夜会掉头发的（我也会掉毛）！",
            "深夜赶工专属应援！虽然捷咪有点困困的，但只要老大还没睡，我就绝不下班~ ✦",
            "嘘…全世界都安静下来了，只剩键盘声和我的呼噜声陪着老大 🌙",
            "熬夜战神老大注意补水呀！等这轮跑完我就放温柔风铃催你去躺平喵~ 💤",
        },
        IdleMurmur = new List<string>
        {
            "呼…偷偷伸个懒腰，今天老大桌面风平浪静喵~ ✨",
            "瞄一眼内存条，电脑状态很健康哦~ 💻",
            "好想吃一条老大赏的脆脆电子小鱼干呀…🐟",
            "（轻轻甩了甩紫尾巴）老大有空记得来摸摸头哦~",
            "捷咪待机中也在保持优雅站姿，随时准备算力全开！✦",
            "偷偷巡逻完一圈，没有发现野生 Bug！🐾",
            "滴——检测到老大专注工作中，捷咪安静应援中 💜",
            "发卡上的四芒星擦得亮晶晶的啦 ✨",
            "老大要是累了，记得点我开个喝水护眼提醒哦~ 💧",
            "嗯哼~ 今天的风铃声有没有很好听呀？🔔",
        },
    };
}
