using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace EpicGift {
internal static class Data {
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EpicGiftDesk");
    public static readonly Encoding Utf8 = new UTF8Encoding(false);
    public static JavaScriptSerializer Json { get { return new JavaScriptSerializer {MaxJsonLength = 4000000, RecursionLimit = 65}; } }
    public static string Resource(string name) {
        using(var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var sr = new StreamReader(s, Utf8)) return sr.ReadToEnd();
    }
    public static void Write(string name, string s) {
        Directory.CreateDirectory(Root);
        var dst = Path.Combine(Root,name); var temp = dst + ".new";
        File.WriteAllText(temp, s, Utf8);
        if(File.Exists(dst)) File.Replace(temp,dst,null); else File.Move(temp,dst);
    }
    public static string Read(string name) {
        var p = Path.Combine(Root,name);
        return File.Exists(p) ? File.ReadAllText(p, Utf8) : null;
    }
    public static string LocalTime(DateTimeOffset t) {return t.ToOffset(TimeSpan.FromHours(8)).ToString("MM 月 dd 日  HH:mm");}
    public static long Millis(DateTimeOffset t) {return (long)(t.UtcDateTime-new DateTime(1970,1,1)).TotalMilliseconds;}
}
internal class Entry {
    public string Key, Title, Detail, When, Code;
}
internal partial class Prefs {
    public int PublicGuide;
    public void ApplyPublicDefaults(){
        if(PublicGuide!=40)Watch=WatchFree=false;
    }
    public string Region = "CN";
    public bool Watch = false;
    public bool WatchFree = false;
    public bool Monitoring { get{return Watch || WatchFree;} }
    public List<Entry> Entries = new List<Entry>();
    public Dictionary<string,string> State = new Dictionary<string,string>();
    int indexed=-1;
    readonly Dictionary<string,string> weekly=new Dictionary<string,string>();
    void IndexWeekly(){
        if(indexed==State.Count)return;
        weekly.Clear();
        foreach(var kv in State){
            int pos=kv.Key.IndexOf('@');
            if(pos<=0 || (kv.Value!="pending" && kv.Value!="success" && kv.Value!="owned" && kv.Value!="client"))continue;
            var slug=kv.Key.Substring(0,pos);
            if(!weekly.ContainsKey(slug) || kv.Value=="pending" || weekly[slug]=="client")weekly[slug]=kv.Value;
        }
        indexed=State.Count;
    }
    public string Lookup(Game g) {
        if(g.Slug!=null){
            string permanent="free:"+g.Slug, deal="deal:"+g.Slug;
            string saved;
            if(State.TryGetValue(permanent,out saved) && saved=="pending" ||
               State.TryGetValue(deal,out saved) && saved=="pending")return "pending";
            IndexWeekly();
            string fromWeek;
            if(weekly.TryGetValue(g.Slug,out fromWeek) && fromWeek!="client")return fromWeek;
            if(State.TryGetValue(permanent,out saved) && (saved=="success" || saved=="owned"))return saved;
            if(State.TryGetValue(deal,out saved) && (saved=="success" || saved=="owned"))return saved;
            if(fromWeek=="client" || State.TryGetValue(permanent,out saved) && saved=="client" ||
                State.TryGetValue(deal,out saved) && saved=="client")return "client";
            FollowUp item;
            if(FollowUps.TryGetValue(g.Slug,out item))return item.Mode;
        }
        string s; return State.TryGetValue(g.Key,out s) ? s : "";
    }
    public void Save() {Data.Write("settings.json", Data.Json.Serialize(this));}
    public static Prefs Load() {
        var raw=Data.Read("settings.json");
        if(raw==null) return new Prefs();
        var p=Data.Json.Deserialize<Prefs>(raw);
        if(p==null || p.State==null || p.Entries==null) throw new InvalidDataException();
        if(!Catalog.Regions.Contains(p.Region)) p.Region="CN";
        p.ApplyPublicDefaults();
        p.ImportReviews();
        return p;
    }
    public void Note(Game g, string code, string detail) {
        Remember(g,code,detail,DateTimeOffset.UtcNow);
        Save();
    }
    internal void Remember(Game g,string code,string detail,DateTimeOffset now){
        indexed=-1;
        if(g.Slug!=null && code!="success" && code!="owned"){
            var current=Lookup(g);
            if(current=="pending" || (current=="client" && code!="pending"))code=current;
        }
        if(g.Slug!=null)Track(g,code,detail,now);
        if(Entries.Count>0 && Entries[0].Key==g.Key && Entries[0].Code=="pending" && Entries[0].Detail.StartsWith("正在提交"))
            Entries.RemoveAt(0);
        var e=new Entry{Key=g.Key,Title=g.Title,Code=code,Detail=detail,When=DateTime.Now.ToString("yyyy-MM-dd  HH:mm")};
        Entries.Insert(0,e); if(Entries.Count>250) Entries.RemoveRange(250,Entries.Count-250);
        if((code=="owned" || code=="success") && g.Slug!=null){
            foreach(var key in State.Keys.Where(k=>k=="free:"+g.Slug || k=="deal:"+g.Slug || k.StartsWith(g.Slug+"@",StringComparison.Ordinal)).ToList())
                if(State[key]=="pending")State[key]="owned";
            State["free:"+g.Slug]=code;
        }
        if(code=="owned" || code=="success" || code=="pending" || code=="manual" || code=="client") State[g.Key]=code;
        else if(FollowUp.Known(code) && code!="retry")State[g.Key]="manual";
        else if(code=="retry") State.Remove(g.Key);
    }
}
internal class Game {
    public string Slug,Title,Image,Key,Lang;
    public bool Active,Eligible,Permanent,FromBrowse,ReadOnly,Indexed,Demo;
    public string AltTitle,Local;
    public DateTimeOffset Start,End;
    public string Url {get {return String.IsNullOrEmpty(Slug) ? Catalog.Home : "https://store.epicgames.com/p/"+Slug+"?lang="+(Lang=="zh-CN"?"zh-CN":"en-US");}}
    public bool Live {get {var now=DateTimeOffset.UtcNow; return Active && Eligible && !Demo && !ReadOnly && Start<=now && End>now.AddSeconds(15);}}
    public bool IsNew(Prefs pref) {return Live && String.IsNullOrEmpty(pref.Lookup(this));}
    public string[] Names {get {return new[]{Title,AltTitle,Local}.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().ToArray();}}
}
internal class Feed {
    public string Region,Lang,Raw;
    public List<Game> Games;
    public DateTimeOffset Checked;
    public bool Online;
    public string Warning,Progress;
    public bool Partial;
}
internal static class Catalog {
    public const string Home="https://store.epicgames.com/free-games?lang=zh-CN";
    public const string Free="https://store.epicgames.com/browse?category=Game&count=40&priceTier=tierFree&sortBy=releaseDate&sortDir=DESC&start=0&lang=zh-CN";
    public const string Login="https://www.epicgames.com/id/login?lang=zh-CN&redirectUrl=https%3A%2F%2Fstore.epicgames.com%2Ffree-games%3Flang%3Dzh-CN";
    public static readonly string[] Regions={"CN","HK","TW","US","NZ","AU","JP","SG","CA","GB","DE","FR","KR"};
    static readonly HttpClient Http=BuildClient();
    static HttpClient BuildClient(){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var client = new HttpClient(new HttpClientHandler {AllowAutoRedirect=false, UseCookies=false,
            AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
        client.Timeout=TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize=6000000;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("EpicGiftDesk/4.0");
        return client;
    }
    static bool ValidImage(string u) {
        Uri uri;
        return Uri.TryCreate(u,UriKind.Absolute,out uri) && uri.Scheme=="https" && uri.IsDefaultPort &&
            String.IsNullOrEmpty(uri.UserInfo) && Regex.IsMatch(uri.Host,@"^cdn[0-9]?\.(epicgames|unrealengine)\.com$");
    }
    public static async Task<byte[]> Cover(string url){
        if(!ValidImage(url)) return null;
        try {
            using(var r=await Http.GetAsync(url).ConfigureAwait(false)){
                if(!r.IsSuccessStatusCode || r.Content.Headers.ContentType==null || !r.Content.Headers.ContentType.MediaType.StartsWith("image/")) return null;
                return await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }catch{return null;}
    }
    public static bool ValidSlug(string s){return s!=null && Regex.IsMatch(s,@"\A[a-z0-9][a-z0-9_-]{0,149}\z");}
    static string Slug(Item item){
        var values=new List<string>();
        if(item.offerMappings!=null) values.AddRange(item.offerMappings.Where(x=>x!=null && (x.pageType==null || x.pageType=="productHome")).Select(x=>x.pageSlug));
        values.Add(item.productSlug);
        if(item.catalogNs!=null && item.catalogNs.mappings!=null) values.AddRange(item.catalogNs.mappings.Where(x=>x!=null && x.pageType=="productHome").Select(x=>x.pageSlug));
        foreach(var s in values) {
            if(String.IsNullOrWhiteSpace(s)) continue;
            var c=Regex.Replace(s.Trim().Trim('/').ToLowerInvariant(),"/(home|producthome)$","");
            if(ValidSlug(c)) return c;
        }
        return null;
    }
    public static List<Game> Parse(string raw,string lang,DateTimeOffset now) {
        var root=Data.Json.Deserialize<Root>(raw);
        if(root==null||root.data==null||root.data.Catalog==null||root.data.Catalog.searchStore==null||
           root.data.Catalog.searchStore.elements==null) throw new InvalidDataException();
        var items=root.data.Catalog.searchStore.elements;
        var games=new List<Game>();
        foreach(var x in items){
            if(x==null || x.promotions==null || String.IsNullOrWhiteSpace(x.title) || x.title.Length>210 || (x.status!=null && x.status!="ACTIVE")) continue;
            var title=x.title.Trim(); var slug=Slug(x);
            var cats=(x.categories??new Category[0]).Where(c=>c!=null).Select(c=>c.path??"").ToArray();
            bool baseGame=(x.offerType=="BASE_GAME" || (x.offerType=="OTHERS" && cats.Contains("games") && cats.Any(z=>z.StartsWith("freegames"))));
            bool extra=cats.Any(z=>Regex.IsMatch(z,"(^|/)(addons?|dlc|demos?|trials?|bundles?|subscriptions?|editors?|mods?)(/|$)",RegexOptions.IgnoreCase)) ||
                Regex.IsMatch(title,@"\b(dlc|demo|trial|free weekend|starter pack|subscription|soundtrack)\b|试玩|试用|礼包|订阅|原声带|附加内容",RegexOptions.IgnoreCase);
            bool zero=x.price!=null && x.price.totalPrice!=null && x.price.totalPrice.discountPrice==0 && !(x.price.totalPrice.voucherDiscount>0);
            var img=(x.keyImages??new Picture[0]).Where(p=>p!=null && ValidImage(p.url))
                .OrderBy(p=>p.type=="OfferImageWide"?0:p.type=="DieselStoreFrontWide"?1:p.type=="VaultClosed"?2:3).FirstOrDefault();
            for(int i=0;i<2;i++){
                var groups=i==0?x.promotions.promotionalOffers:x.promotions.upcomingPromotionalOffers;
                foreach(var group in groups??new Group[0]){
                    if(group==null) continue;
                    foreach(var w in group.promotionalOffers??new WindowOffer[0]){
                        DateTimeOffset a,b;
                        if(w==null || w.discountSetting==null || w.discountSetting.discountType!="PERCENTAGE" || w.discountSetting.discountPercentage!=0 ||
                           !DateTimeOffset.TryParse(w.startDate,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out a) ||
                           !DateTimeOffset.TryParse(w.endDate,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out b) ||
                            b<=a || b<=now || (i==0 && a>now) || (i==1 && a<=now) || (i==0 && !zero)) continue;
                        string key=(slug??x.id??title)+"@"+Data.Millis(a);
                        if(games.Any(z=>z.Key==key)) continue;
                        games.Add(new Game{Slug=slug,Lang=lang,Key=key,Title=Regex.IsMatch(title,"^Mystery Game",RegexOptions.IgnoreCase)?"神秘游戏":title,
                            Start=a,End=b,Active=i==0,Eligible=slug!=null && baseGame && !extra && x.status=="ACTIVE" && zero && i==0,
                            Image=img==null?null:img.url});
                    }
                }
            }
        }
        return games.OrderBy(x=>x.Active?0:1).ThenBy(x=>x.Active?x.End:x.Start).ToList();
    }
    public static async Task<Feed> Fetch(string region, System.Threading.CancellationToken stop=default(System.Threading.CancellationToken)) {
        if(!Regions.Contains(region)) throw new ArgumentException();
        string suffix="?locale=zh-CN&country="+region+"&allowCountries="+region;
        const string host="https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions";
        const string ipv4="https://store-site-backend-static-ipv4.ak.epicgames.com/freeGamesPromotions";
        foreach(var u in new[]{host+suffix,ipv4+suffix,host}){
            try{
                using(var r=await Http.GetAsync(u,stop).ConfigureAwait(false)){
                    r.EnsureSuccessStatusCode();
                    var raw=await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var t=DateTimeOffset.UtcNow;
                    string lang=u==host?"en-US":"zh-CN";
                    var list=Parse(raw,lang,t);
                    var f=new Feed{Raw=raw,Games=list,Region=u==host?"DEFAULT":region,Lang=lang,Checked=t,Online=true};
                    try{Data.Write("feed-"+region+".json",Data.Json.Serialize(new Cached{raw=raw,lang=lang,region=f.Region,time=t.ToString("o")}));}catch{}
                    return f;
                }
            }catch{stop.ThrowIfCancellationRequested();}
        }
        return CachedFeed(region);
    }
    static Feed CachedFeed(string region){
        try{
            var c=Data.Json.Deserialize<Cached>(Data.Read("feed-"+region+".json"));
            var t=DateTimeOffset.Parse(c.time,CultureInfo.InvariantCulture);
            if(t<=DateTimeOffset.UtcNow.AddMinutes(5) && t>DateTimeOffset.UtcNow.AddDays(-14))
                return new Feed{Checked=t,Games=Parse(c.raw,c.lang,DateTimeOffset.UtcNow),Region=c.region,Lang=c.lang};
        }catch{}
        return null;
    }
    #pragma warning disable 0649
    class Cached {public string raw,lang,region,time;}
    class Root {public Payload data;}
    class Payload {public Store Catalog;}
    class Store {public Search searchStore;}
    class Search {public Item[] elements;}
    class Item {
        public string id,title,productSlug,offerType,status;
        public Category[] categories; public Map[] offerMappings; public Ns catalogNs;
        public Picture[] keyImages; public Price price; public Promo promotions;
    }
    class Category {public string path;}
    class Map {public string pageSlug,pageType;}
    class Ns {public Map[] mappings;}
    class Picture {public string type,url;}
    class Price {public Total totalPrice;}
    class Total {public decimal? discountPrice,voucherDiscount;}
    class Promo {public Group[] promotionalOffers,upcomingPromotionalOffers;}
    class Group {public WindowOffer[] promotionalOffers;}
    class WindowOffer {public string startDate,endDate;public Discount discountSetting;}
    class Discount {public string discountType; public decimal? discountPercentage;}
    #pragma warning restore 0649
}
}
