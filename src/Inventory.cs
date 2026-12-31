using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;

namespace EpicGift {
internal class BrowseItem {
    public string Slug,Title,Image,Lang,EndUtc;
    public string Local=null;
    public int Page=0;
    public bool Discount;
}
internal class BrowsePage {
    public int Count;
    public bool More;
    public List<BrowseItem> Items=new List<BrowseItem>();
}

// A separate anonymous profile follows Epic's store session check. Only browse pages are read.
internal sealed partial class ShelfView : IDisposable {
    CoreWebView2Controller controller;
    CoreWebView2 web;
    readonly IntPtr parent;
    readonly string profile;
    public string LastStatus="idle";
    bool reading;
    int redirects;
    internal static bool CatalogRoute(Uri u,bool allowReturn){
        if(u==null || !u.IsAbsoluteUri || u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo!="" ||
            StoreWindow.ClientTarget(u.AbsoluteUri))return false;
        if(u.Host=="store.epicgames.com"){
            if(Regex.IsMatch(u.AbsolutePath,@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?browse/?$",RegexOptions.IgnoreCase))return true;
            return allowReturn && Regex.IsMatch(u.AbsolutePath,@"^/auth/(?:login|callback)/?$",RegexOptions.IgnoreCase);
        }
        return allowReturn && u.Host=="www.epicgames.com" &&
            Regex.IsMatch(u.AbsolutePath,@"^/id/api/login/?$",RegexOptions.IgnoreCase);
    }
    static bool IsList(string address){
        Uri u;
        return Uri.TryCreate(address,UriKind.Absolute,out u) && CatalogRoute(u,false);
    }
    readonly string js=Data.Resource("browse.js");
    public ShelfView(IntPtr owner,string directory){parent=owner;profile=directory;}
    public static string Address(bool discounts,int offset){
        return "https://store.epicgames.com/browse?category=Game&count=40&lang=en-US&priceTier="+
            (discounts?"tierDiscouted&sortBy=currentPrice&sortDir=ASC":"tierFree&sortBy=releaseDate&sortDir=DESC")+
            "&start="+offset.ToString(CultureInfo.InvariantCulture);
    }
    public async Task Init(){
        if(web!=null)return;
        Boot.Prepare();
        var env=await CoreWebView2Environment.CreateAsync(null,profile,null);
        controller=await env.CreateCoreWebView2ControllerAsync(parent);
        controller.IsVisible=false;
        controller.Bounds=new System.Drawing.Rectangle(0,0,1250,900);
        web=controller.CoreWebView2;
        web.Settings.IsPasswordAutosaveEnabled=false;
        web.Settings.IsGeneralAutofillEnabled=false;
        web.Settings.IsWebMessageEnabled=false;
        web.Settings.AreHostObjectsAllowed=false;
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(s,e)=>{
            if(StoreWindow.ClientTarget(e.Request.Uri))
                e.Response=env.CreateWebResourceResponse(new MemoryStream(new byte[0]),403,"Blocked","Content-Type: text/plain\r\nCache-Control: no-store");
        };
        web.DownloadStarting+=(s,e)=>{e.Cancel=true;e.Handled=true;};
        web.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
        web.FrameNavigationStarting+=(s,e)=>{if(StoreWindow.ClientTarget(e.Uri))e.Cancel=true;};
        web.NewWindowRequested+=(s,e)=>e.Handled=true;
        web.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
        web.NavigationStarting+=(s,e)=>{
            Uri u;
            if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out u) || !reading || ++redirects>12 || !CatalogRoute(u,true))
            {
                LastStatus+=" blocked";e.Cancel=true;
            }
            else if(!CatalogRoute(u,false))LastStatus+=" redirect";
        };
    }
    public async Task<BrowsePage> Read(bool deals,int offset,CancellationToken cancel){
        LastStatus="init";
        await Init();cancel.ThrowIfCancellationRequested();
        string query="("+js+")("+Data.Json.Serialize(new{deals=deals,offset=offset})+")";
        var end=DateTime.UtcNow.AddSeconds(17);
        var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        string target=deals?Address(true,offset).Replace("lang=en-US","lang=zh-CN"):
            Catalog.Free.Replace("&start=0&","&start="+offset.ToString(CultureInfo.InvariantCulture)+"&");
        LastStatus="navigation";
        ulong? navigation=null;
        // An unfinished media request on the previous page can be canceled by Navigate.
        // Do not let its late failure terminate the new page.
        EventHandler<CoreWebView2NavigationStartingEventArgs> start=(s,e)=>{
            if(!e.Cancel && (navigation.HasValue || e.Uri==target))navigation=e.NavigationId;
        };
        EventHandler<CoreWebView2NavigationCompletedEventArgs> check=(s,e)=>{
            if(navigation!=e.NavigationId)return;
            LastStatus+=" "+e.HttpStatusCode.ToString();
            if(!e.IsSuccess){LastStatus+=" "+e.WebErrorStatus.ToString();ready.TrySetResult(false);}
        };
        EventHandler<CoreWebView2DOMContentLoadedEventArgs> dom=(s,e)=>{if(navigation==e.NavigationId && IsList(web.Source))ready.TrySetResult(true);};
        web.NavigationStarting+=start;web.DOMContentLoaded+=dom;web.NavigationCompleted+=check;
        try{
            reading=true;redirects=0;web.Navigate(target);
            if(await Task.WhenAny(ready.Task,Task.Delay(12000,cancel))!=ready.Task || !await ready.Task)throw new IOException("Shelf unavailable");
            string previous=null;
            LastStatus+=" dom";
            while(DateTime.UtcNow<end){
                await Task.Delay(380,cancel);
                if(!IsList(web.Source))continue;
                string raw=await web.ExecuteScriptAsync(query);
                if(String.IsNullOrEmpty(raw) || raw=="null")continue;
                var page=Data.Json.Deserialize<BrowsePage>(raw);
                if(page==null || page.Items==null || page.Count<1)continue;
                var signature=String.Join("|",page.Items.Select(x=>x.Slug))+"#"+page.Count+"#"+page.More;
                if(previous==signature)return page;
                previous=signature;
            }
            if(!IsList(web.Source))throw new IOException("No catalog");
            // Aggregate, public listing counts only. Do not store page text, account data or URLs.
            var counts=await web.ExecuteScriptAsync(@"[document.querySelectorAll('main').length,document.querySelectorAll('a[href*=""/p/""]').length,document.querySelectorAll('li').length,document.querySelectorAll('main a[href*=""/p/""]').length,document.body && document.body.innerText.length,document.querySelectorAll('iframe').length,document.hidden?1:0]");
            if(Regex.IsMatch(counts??"", @"^\[[0-9,]{1,65}\]$"))LastStatus+=counts;
            var error=await web.ExecuteScriptAsync(@"(()=>{const t=document.body.innerText;return /captcha|challenge|verify you|checking your|human|验证|just a moment/i.test(t)?1:/denied|blocked|forbidden|access|restricted|禁止|拒绝/i.test(t)?2:/too many|rate limit|频繁/i.test(t)?3:/error|unavailable|出错|不再可用|错误/i.test(t)?4:/javascript|enable|browser|cookie/i.test(t)?5:0;})()");
            if(Regex.IsMatch(error??"", "^[0-5]$"))LastStatus+=" notice-"+error;
            throw new InvalidDataException("Unrecognized catalog");
        }finally{reading=false;web.NavigationStarting-=start;web.DOMContentLoaded-=dom;web.NavigationCompleted-=check;}
    }
    public void Dispose(){if(controller!=null)controller.Close();controller=null;web=null;}
}

internal class Inventory {
    readonly Dictionary<string,Game> games=new Dictionary<string,Game>(StringComparer.OrdinalIgnoreCase);
    readonly List<Game> future=new List<Game>();
    internal static readonly Dictionary<string,BrowseItem> reference=Data.Json.Deserialize<BrowseItem[]>(Data.Resource("catalog-20261231.json")).ToDictionary(x=>x.Slug);
    internal static readonly DateTimeOffset Snapshot=DateTimeOffset.Parse("2026-12-31T04:36:00Z",CultureInfo.InvariantCulture);
    static readonly Regex other=new Regex(@"\b(dlc|demo|trial|free weekend|weekend pass|playtest|beta test|starter pack|subscription|soundtrack|pre-register)\b|试玩|试用|礼包|订阅|原声带|附加内容|限时畅玩|免费周末|预注册",RegexOptions.IgnoreCase);
    public Feed View=new Feed{Games=new List<Game>(),Checked=DateTimeOffset.Now};
    string region;
    public Inventory(string code){region=code;View.Region=code;}
    public Feed Preload(DateTimeOffset now,bool cache=true){
        foreach(var entry in reference.Values){
            if(!Catalog.ValidSlug(entry.Slug) || String.IsNullOrWhiteSpace(entry.Title))continue;
            var end=DateTimeOffset.MaxValue;
            if(entry.Discount && (!DateTimeOffset.TryParse(entry.EndUtc,CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal,out end) || end<=now))continue;
            var preview=other.IsMatch(entry.Title);
            // Index entries are only candidates. Each is opened on the official site to recheck
            // eligibility, Get and Free for the exact title before the independent checkout tests.
            Add(new Game{Slug=entry.Slug,Title=entry.Title,Local=entry.Local,Lang="en-US",
                Key=(entry.Discount?"deal:":"free:")+entry.Slug,Start=DateTimeOffset.MinValue,
                End=end,Indexed=true,FromBrowse=true,Active=true,Demo=preview,Permanent=!entry.Discount && !preview,
                Eligible=!preview,ReadOnly=preview});
        }
        if(cache){LoadCache(false,now);LoadCache(true,now);}
        View.Checked=Snapshot;
        return Publish("正在刷新公开商城目录");
    }
    public void MergeWeekly(Feed weekly){
        if(weekly==null)return;
        foreach(var g in weekly.Games){
            if(g.Active && !g.Eligible)continue;
            if(!Catalog.ValidSlug(g.Slug) && g.Active)continue;
            if(other.IsMatch(g.Title))continue;
            if(!weekly.Online)g.ReadOnly=true;
            if(!g.Active){if(!future.Any(x=>x.Key==g.Key))future.Add(g);continue;}
            Add(g);
        }
    }
    void Add(Game g){
        Game old;
        if(!games.TryGetValue(g.Slug,out old)){games.Add(g.Slug,g);return;}
        if(old.Demo)return;
        if(old.Indexed && !g.Indexed && !g.ReadOnly){
            if(String.IsNullOrEmpty(g.Local))g.Local=old.Local;
            if(g.Title!=old.Title)g.AltTitle=old.Title;
            if(!old.Permanent && !g.Permanent && old.End<g.End)g.End=old.End;
            if(!old.Permanent && g.Permanent && old.End>DateTimeOffset.UtcNow){
                g.Permanent=false;g.Key=old.Key;g.End=old.End;
            }
            games[g.Slug]=g;return;
        }
        if(g.Indexed && !old.Indexed)return;
        if(!old.ReadOnly && g.ReadOnly)return;
        if(old.ReadOnly && !g.ReadOnly){games[g.Slug]=g;return;}
        // Timed giveaways take precedence over free-to-play, then prefer the regional/weekly record.
        bool replace=(old.Permanent && !g.Permanent) || (old.Permanent==g.Permanent && old.FromBrowse && !g.FromBrowse);
        var keep=replace?g:old;
        var second=replace?old:g;
        if(!keep.Permanent && !second.Permanent && second.End<keep.End)keep.End=second.End;
        if(String.IsNullOrWhiteSpace(keep.Image))keep.Image=second.Image;
        if(String.IsNullOrEmpty(keep.Local))keep.Local=second.Local;
        if(!String.Equals(second.Title,keep.Title,StringComparison.OrdinalIgnoreCase))keep.AltTitle=second.Title;
        games[g.Slug]=keep;
    }
    public void AddPage(IEnumerable<BrowseItem> items,bool offline,DateTimeOffset now){
        foreach(var item in items){
            if(item==null || !Catalog.ValidSlug(item.Slug) || String.IsNullOrWhiteSpace(item.Title) || item.Title.Length>210 ||
               other.IsMatch(item.Title) || item.Title.Any(c=>Char.IsControl(c))) continue;
            var end=DateTimeOffset.MaxValue;
            if(item.Discount){
                if(!String.IsNullOrEmpty(item.EndUtc)){
                    if(!DateTimeOffset.TryParse(item.EndUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out end) || end<=now)continue;
                }else{
                    // Only enrich an already-live matching card. A snapshot never authorizes an order.
                    BrowseItem same;DateTimeOffset known;
                    if(reference.TryGetValue(item.Slug,out same) && same.Discount && now>=Snapshot &&
                       DateTimeOffset.TryParse(same.EndUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out known) && known>now)end=known;
                }
            }
            Add(new Game{Title=item.Title.Trim(),Slug=item.Slug,Key=(item.Discount?"deal:":"free:")+item.Slug,
                Image=item.Image,Lang=item.Lang=="zh-CN"?"zh-CN":"en-US",Active=true,Eligible=!offline,ReadOnly=offline,
                FromBrowse=true,Permanent=!item.Discount,Start=DateTimeOffset.MinValue,End=end});
        }
    }
    public Feed Publish(string progress){
        View.Progress=progress;
        View.Games=games.Values.OrderBy(g=>g.Demo?2:g.Permanent?1:0).ThenBy(g=>g.End)
            .ThenBy(g=>!g.Indexed?0:1).ThenBy(g=>g.Title,StringComparer.OrdinalIgnoreCase)
            .Concat(future.OrderBy(g=>g.Start)).ToList();
        return View;
    }
    public static List<Game> Select(IEnumerable<Game> all,int tab,string search,bool onlyNew,Prefs p){
        var now=DateTimeOffset.UtcNow;
        var s=(search??"").Trim();
        return all.Where(g=>tab==3?(!g.Active && g.Start>now):
                (g.Active && g.End>now && (tab==0 || (tab==1 && !g.Permanent && !g.Demo) ||
                   (tab==2 && g.Permanent && !g.Demo) || (tab==5 && g.Demo))))
            .Where(g=>!onlyNew || (g.Active && (p.Due(g) || p.InReview(g))))
            .Where(g=>s.Length==0 || g.Names.Any(n=>n.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0)
                  || (g.Slug??"").IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0).ToList();
    }
    public static List<Game> Scheduled(IEnumerable<Game> all,Prefs prefs){
        // A single online weekly feed must not promote the entire bundled snapshot to a scheduled order queue.
        return prefs.Plan(all.Where(g=>!g.Indexed && !g.ReadOnly),true);
    }
    class Cache {public string region,time;public List<BrowseItem> items;}
    string CacheName(bool deals){return "shelf-3-"+(deals?"sale-":"free-")+region+".json";}
    readonly Dictionary<string,BrowseItem> recent=new Dictionary<string,BrowseItem>();
    void LoadCache(bool deals,DateTimeOffset now){
        try{
            var cache=Data.Json.Deserialize<Cache>(Data.Read(CacheName(deals)));
            var t=DateTimeOffset.Parse(cache.time,CultureInfo.InvariantCulture);
            if(cache.region!=region || t>now.AddMinutes(1) || t<now.AddDays(-14) || cache.items==null)return;
            AddPage(cache.items,true,now);
            foreach(var item in cache.items)if(item!=null && Catalog.ValidSlug(item.Slug) && item.Discount==deals)
                recent[item.Slug]=item;
        }catch{}
    }
    void Remember(bool deals,bool complete=false){
        try{
            // A partial run must not replace a larger prior cache.
            var entries=games.Values.Where(g=>g.FromBrowse && !g.Demo && !g.Indexed && !g.ReadOnly && g.Permanent!=deals)
                .Select(g=>new BrowseItem{Title=g.Title,Slug=g.Slug,Image=g.Image,Lang=g.Lang,Discount=deals,
                    EndUtc=g.End==DateTimeOffset.MaxValue?null:g.End.ToString("o")}).ToList();
            var ids=new HashSet<string>(entries.Select(x=>x.Slug));
            if(!complete)entries.AddRange(recent.Values.Where(x=>x.Discount==deals && !ids.Contains(x.Slug)));
            if(entries.Count>0 || complete)Data.Write(CacheName(deals),Data.Json.Serialize(new Cache{
                region=region,time=DateTimeOffset.UtcNow.ToString("o"),items=entries}));
        }catch{}
    }
    public Feed Offline(bool useCache){
        if(games.Count==0)Preload(DateTimeOffset.UtcNow,useCache);
        View.Partial=true;
        View.Warning="折扣区和长期免费区未能刷新。保留 2026 年 12 月 31 日的内置目录，目录条目仅支持手动核价。";
        return Publish(null);
    }
    readonly List<string> traces=new List<string>();
    void Trace(string channel,bool deals,int offset,string result){
        // Fixed labels, page numbers and counts. Keep only the latest diagnostic.
        traces.Add(channel=="promo"?"weekly "+result:channel+" "+(deals?"sale":"free")+" "+(1+offset/40)+" "+result);
        if(traces.Count>160)traces.RemoveAt(0);
        try{Data.Write("catalog-status.txt",String.Join(Environment.NewLine,traces));}catch{}
    }
    static string Failure(Exception e){
        if(e is OperationCanceledException)return "timeout";
        if(e is InvalidDataException)return "format";
        var w=e.GetBaseException() as System.Net.WebException;
        return w==null?e.GetType().Name:w.Status.ToString();
    }
    async Task<BrowsePage> TryGraph(bool deals,int start,string code,CancellationToken stop){
        try{
            var page=await GraphFeed.Load(deals,start,code,stop);
            Trace("graph",deals,start,page==null?"empty":"ok "+page.Items.Count);
            return page;
        }catch(Exception e){stop.ThrowIfCancellationRequested();Trace("graph",deals,start,Failure(e));return null;}
    }
    bool preferBrowser;
    async Task<BrowsePage> TryHtml(bool deals,int start,CancellationToken stop){
        try{
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop)){
                timeout.CancelAfter(TimeSpan.FromSeconds(6));
                var page=await HtmlShelf.Read(deals,start,timeout.Token);
                if(page==null || (!deals && page.Items.Count==0))throw new InvalidDataException();
                Trace("html",deals,start,"ok "+page.Items.Count);
                return page;
            }
        }catch(Exception e){stop.ThrowIfCancellationRequested();Trace("html",deals,start,Failure(e));return null;}
    }
    async Task<BrowsePage> TryWeb(ShelfView browser,bool deals,int start,CancellationToken stop,Task<BrowsePage> preload=null){
        if(preload!=null || !preferBrowser){
            var page=await (preload??TryHtml(deals,start,stop));
            if(page!=null){preferBrowser=false;return page;}
        }
        try{
            var page=await browser.Read(deals,start,stop);
            Trace("web",deals,start,"ok "+page.Items.Count+" of "+page.Count+" "+browser.LastStatus);
            preferBrowser=true;return page;
        }catch(Exception e){
            stop.ThrowIfCancellationRequested();
            Trace("web",deals,start,browser.LastStatus+" "+Failure(e));
        }
        if(preload!=null || !preferBrowser)return null;
        var fallback=await TryHtml(deals,start,stop);
        if(fallback!=null)preferBrowser=false;
        return fallback;
    }
    internal static async Task<bool> Pages(bool deals,BrowsePage page,Func<int,Task<BrowsePage>> more,
        Action<BrowsePage,int> add,CancellationToken stop,int knownPages=1){
        var signatures=new HashSet<string>();
        int offset=0,gaps=0;bool missing=false;
        if(page==null)return false;
        while(true){
            stop.ThrowIfCancellationRequested();
            int n=offset/40+1;
            if(page==null){
                missing=true;
                if(++gaps>=2 || deals || n>=knownPages)return false;
            }else{
                gaps=0;
                var signature=String.Join("\n",page.Items.Select(x=>x.Slug).OrderBy(x=>x));
                if(!signatures.Add(signature))return false;
                add(page,n);
                if(!page.More && (deals || n>=knownPages))return !missing;
            }
            offset+=40;
            await Task.Delay(400,stop);
            page=await more(offset);
        }
    }
    public async Task<Feed> Scan(IntPtr owner,Action<Feed> announce,CancellationToken stop){
        var now=DateTimeOffset.UtcNow;
        bool discounted=false,permanent=false,publicUsed=false,anyStore=false;
        using(var weekStop=CancellationTokenSource.CreateLinkedTokenSource(stop))
        using(var shelf=new ShelfView(owner,Path.Combine(Data.Root,"PublicCatalog"))){
            weekStop.CancelAfter(TimeSpan.FromSeconds(18));
            var weeklyTask=Catalog.Fetch(region,weekStop.Token);
            var priceTask=TryGraph(true,0,region,stop);
            var freeTask=TryGraph(false,0,region,stop);
            var saleHtml=TryHtml(true,0,stop);
            var freeHtml=TryHtml(false,0,stop);
            Action<BrowsePage,int> sales=(pg,n)=>{
                anyStore=true;View.Online=true;
                AddPage(pg.Items,false,now);Remember(true);announce(Publish("正在核对折扣区第 "+n+" 页"));
            };
            Action<BrowsePage,int> ordinary=(pg,n)=>{
                anyStore=true;View.Online=true;AddPage(pg.Items,false,now);
                Remember(false);announce(Publish("正在扫描长期免费目录第 "+n+" 页"));
            };
            announce(Publish("正在核对周免活动及商城目录"));
            Feed weekly=null;
            try{weekly=await weeklyTask;}catch(OperationCanceledException){stop.ThrowIfCancellationRequested();}
            stop.ThrowIfCancellationRequested();
            bool weekOK=weekly!=null && weekly.Online;
            if(weekly!=null){
                MergeWeekly(weekly);
                View.Online|=weekOK;
                if(weekOK && weekly.Region=="DEFAULT")publicUsed=true;
            }
            Trace("promo",true,0,weekOK?"ok "+weekly.Games.Count:"unavailable");
            announce(Publish("正在读取折扣区与长期免费区"));
            var free=await freeTask;
            var best=await priceTask;
            stop.ThrowIfCancellationRequested();
            if(best!=null)discounted=await Pages(true,best,x=>TryGraph(true,x,region,stop),sales,stop);
            if(!discounted){
                var listing=await TryWeb(shelf,true,0,stop,saleHtml);
                if(listing!=null){
                    publicUsed=true;
                    discounted=await Pages(true,listing,x=>TryWeb(shelf,true,x,stop),sales,stop);
                }
            }
            if(discounted)Remember(true,true);
            announce(Publish("正在扫描长期免费目录"));
            if(free!=null){
                permanent=await Pages(false,free,x=>TryGraph(false,x,region,stop),ordinary,stop);
                if(games.Values.Count(x=>!x.Indexed && !x.ReadOnly && x.Permanent)<reference.Count*0.9)permanent=false;
            }
            if(!permanent){
                var first=await TryWeb(shelf,false,0,stop,freeHtml);
                if(first!=null){
                    publicUsed=true;
                    int indexedPages=reference.Values.Max(x=>x.Page);
                    permanent=await Pages(false,first,x=>TryWeb(shelf,false,x,stop),ordinary,stop,indexedPages);
                }
            }
            stop.ThrowIfCancellationRequested();
            View.Partial=!discounted || !permanent || !weekOK;
            if(!anyStore && !weekOK)return Offline(true);
            if(permanent)Remember(false,true);
            int live=games.Values.Count(g=>!g.Indexed && !g.ReadOnly);
            View.Warning="周免"+(weekOK?"已刷新":"未查完")+"  ·  折扣区"+(discounted?"已刷新":"未查完")+"  ·  长期免费"+(permanent?"已刷新":"未查完")
                +"  ·  在线 "+live+" 款"+(View.Partial?"，保留目录供手动核价。":"，其余为目录或缓存。");
            if(publicUsed)View.Region="MIXED";
            View.Checked=DateTimeOffset.UtcNow;
            return Publish(null);
        }
    }
}
}
