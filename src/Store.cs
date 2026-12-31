using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace EpicGift {
internal sealed partial class StoreWindow : Form {
    readonly Panel area = new Panel { Dock=DockStyle.Fill };
    readonly Label status = new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true, Padding=new Padding(12,0,4,0) };
    readonly Button stop=Make("停止本次"), next=Make("继续核对"), take=Make("领取本页游戏");
    static Button Make(string label){
        var b=new Button{Text=label, Width=126, Dock=DockStyle.Right, FlatStyle=FlatStyle.Flat,
            BackColor=Color.FromArgb(40,52,69), ForeColor=Color.White, Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0; return b;
    }
    CoreWebView2Controller ctrl;
    CoreWebView2 web;
    readonly Dictionary<CoreWebView2Frame,string> frames=new Dictionary<CoreWebView2Frame,string>();
    readonly Action<Game,string,string> note;
    readonly Prefs prefs;
    readonly Action update;
    readonly string guard=Data.Resource("guard.js"), product=Data.Resource("product.js"), regionNotice=Data.Resource("region.js"), launcherNotice=Data.Resource("launcher.js");
    bool blockedClient;
    ulong topNavigation;
    string topProduct, loadedProduct;
    int serial;
    bool paused;
    bool allowSelection;
    public bool Running {get;private set;}
    public bool Completed {get;private set;}
    bool skipOne;
    int productSeconds=24, checkoutSeconds=60;
    public bool Ready {get{return web!=null && !IsDisposed;}}
    public StoreWindow(Prefs p,Action<Game,string,string> record,Action changed) {
        prefs=p; note=record; update=changed;
        Font=new Font("Microsoft YaHei UI",10);
        Text="Epic 游戏商城"; BackColor=Color.FromArgb(17,26,40); ForeColor=Color.White;
        StartPosition=FormStartPosition.CenterScreen;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        Size=new Size(Math.Min(1220,screen.Width-40), Math.Min(880,screen.Height-36));
        MinimumSize=new Size(760,510);
        Icon=Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        var strip=new Panel{Dock=DockStyle.Top,Height=52,Padding=new Padding(0,5,8,5)};
        strip.Controls.Add(status); strip.Controls.Add(take);strip.Controls.Add(next);strip.Controls.Add(stop);
        Controls.Add(area); Controls.Add(strip);
        status.Text="正在启动独立的 Epic 登录窗口…";
        next.Visible=stop.Visible=take.Visible=false;
        area.SizeChanged+=delegate{if(ctrl!=null)ctrl.Bounds=area.ClientRectangle;};
        area.Enter+=delegate{if(ctrl!=null)ctrl.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);};
        Move+=delegate{if(ctrl!=null)ctrl.NotifyParentWindowPositionChanged();};
        stop.Click+=delegate{Abort();};
        next.Click+=delegate{paused=false; next.Visible=false;};
        take.Click+=async delegate{await SelectGame();};
        FormClosing+=delegate{Abort(); if(ctrl!=null){var c=ctrl;ctrl=null;web=null;c.Close();}frames.Clear();};
    }
    public async Task Init(string profile) {
        var env=await CoreWebView2Environment.CreateAsync(null,profile,null);
        if(IsDisposed)return;
        var c=await env.CreateCoreWebView2ControllerAsync(area.Handle);
        if(IsDisposed){c.Close();return;}
        ctrl=c; c.Bounds=area.ClientRectangle; c.IsVisible=true;
        web=c.CoreWebView2;
        web.Settings.IsPasswordAutosaveEnabled=false;
        web.Settings.IsGeneralAutofillEnabled=false;
        web.Settings.AreHostObjectsAllowed=false;
        web.Settings.IsWebMessageEnabled=false;
        web.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(s,e)=>{
            if(ClientTarget(e.Request.Uri)){
                e.Response=env.CreateWebResourceResponse(new MemoryStream(new byte[0]),403,"Blocked","Content-Type: text/plain\r\nCache-Control: no-store");
                BlockClient();
            }
        };
        web.DownloadStarting+=(s,e)=>{e.Cancel=true;e.Handled=true;BlockClient();};
        web.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;if(ClientTarget(e.Uri))BlockClient();};
        web.FrameNavigationStarting+=(s,e)=>{if(ClientTarget(e.Uri)){e.Cancel=true;BlockClient();}};
        web.NavigationStarting+=(s,e)=>{
            if(e.Uri=="about:blank"){topProduct=loadedProduct=null;return;}
            if(ClientTarget(e.Uri)){e.Cancel=true;BlockClient();return;}
            if(!Epic(e.Uri)){
                e.Cancel=true;
                status.Text="此窗口仅打开 Epic 官方页面，请使用 Epic 账号登录。";
                return;
            }
            if(Running && AccountExit(e.Uri)){
                Abort();
                status.Text="检测到退出或切换账号，操作已停止。切换账号前请清除助手的本机记录。";
                return;
            }
            // Only attribute a redirected error page to the product which initiated this navigation.
            if(IsProduct(e.Uri,null))topProduct=new Uri(e.Uri).AbsolutePath.TrimEnd('/').Split('/').Last();
            else if(!IsNoticePage(e.Uri) || (!e.IsRedirected && (e.IsUserInitiated || !IsProduct(web.Source,topProduct))))topProduct=null;
            topNavigation=e.NavigationId;loadedProduct=null;
        };
        web.NavigationCompleted+=(s,e)=>{
            if(e.NavigationId==topNavigation)loadedProduct=topProduct;
        };
        web.SourceChanged+=delegate{
            if(web==null)return;
            Uri u; if(Uri.TryCreate(web.Source,UriKind.Absolute,out u)) Text="Epic 游戏商城    ·    "+u.Host;
        };
        web.NewWindowRequested+=(s,e)=>{
            e.Handled=true;
            if(ClientTarget(e.Uri)){BlockClient();return;}
            if(!Running && e.IsUserInitiated && Epic(e.Uri)) web.Navigate(e.Uri);
            else status.Text="请在当前窗口使用 Epic 账号登录。第三方弹窗未打开。";
        };
        web.FrameCreated+=(s,e)=>{
            var f=e.Frame;
            frames[f]="";
            f.NavigationStarting+=(sender,args)=>{if(ClientTarget(args.Uri)){args.Cancel=true;BlockClient();return;}frames[f]=IsCheckout(args.Uri)?"order":"";};
            f.Destroyed+=delegate{frames.Remove(f);};
        };
        web.ProcessFailed+=delegate{if(!IsDisposed){Abort(); status.Text="商城页面发生错误，请关闭此窗口后重试。";}};
    }
    void BlockClient(){
        if(IsDisposed)return;
        if(Running)blockedClient=true;
        if(!paused)status.Text="只领取，不安装。已拦截下载或启动客户端的请求。";
    }
    internal static bool ClientTarget(string url){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u))return false;
        if(u.Scheme=="com.epicgames.launcher" || u.Scheme=="epicgameslauncher" || u.Scheme=="ms-windows-store" || u.Scheme=="intent")return true;
        if(u.Scheme!="https" && u.Scheme!="http")return false;
        string path=Uri.UnescapeDataString(u.AbsolutePath);
        return Regex.IsMatch(path,@"\.(?:exe|msi|msix|msixbundle|appx|appxbundle|dmg|pkg|apk|appinstaller|msp)/?$",RegexOptions.IgnoreCase) ||
            (Epic(url) && Regex.IsMatch(path,@"^/(?:store/)?(?:[a-z]{2}(?:-[a-z]{2,4})?/)?(?:download|install|launch|download-launcher)(?:/|$)|/installer/download/",RegexOptions.IgnoreCase));
    }
    static bool AccountExit(string url){
        if(!Epic(url) || IsProduct(url,null))return false;
        var path=Uri.UnescapeDataString(new Uri(url).AbsolutePath);
        return Regex.IsMatch(path,@"(?:^|/)(?:log-?out|sign-?out|switch-?accounts?)(?:/|$)",RegexOptions.IgnoreCase);
    }
    static bool Epic(string url){
        Uri u;
        return Uri.TryCreate(url,UriKind.Absolute,out u) && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
           (u.Host=="epicgames.com" || u.Host.EndsWith(".epicgames.com",StringComparison.OrdinalIgnoreCase));
    }
    static bool IsCheckout(string url){
        if(!Epic(url))return false;
        var uri=new Uri(url);
        return (uri.Host=="store.epicgames.com" && Regex.IsMatch(uri.AbsolutePath,@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?purchase/?$",RegexOptions.IgnoreCase)) ||
            (uri.Host=="www.epicgames.com" && Regex.IsMatch(uri.AbsolutePath,@"^/(?:(?:[a-z]{2}(?:-[a-z]{2})?/)?store|store/[a-z]{2}(?:-[a-z]{2})?)/purchase/?$",RegexOptions.IgnoreCase));
    }
    static bool IsProduct(string url,string slug) {
        if(!Epic(url))return false;
        var uri=new Uri(url);
        if(uri.Host!="store.epicgames.com") return false;
        Match path=Regex.Match(uri.AbsolutePath,@"^/(?:[a-z]{2}(?:-[a-z]{2,4})?/)?p/([a-z0-9_-]+)/?$",RegexOptions.IgnoreCase);
        return path.Success && (slug==null || path.Groups[1].Value==slug);
    }
    static bool IsNoticePage(string url){
        if(!Epic(url))return false;
        var u=new Uri(url);
        return u.Host=="store.epicgames.com" && Regex.IsMatch(u.AbsolutePath,@"^/(?:[a-z]{2}(?:-[a-z]{2,4})?/)?(?:error|errors|blocked|unsupported|restricted|region-block(?:ed)?|unavailable|not-available|not-found|403|404)(?:/[a-z0-9_-]+)*/?$",RegexOptions.IgnoreCase);
    }
    public void Raise(){
        if(!Visible)Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
    }
    public void Browse(string url,bool select) {
        Raise(); if(Running || !Ready || !Epic(url))return;
        allowSelection=select; take.Visible=select;
        status.Text=select?"打开一款免费基础游戏的详情，再点右侧按钮。":IsProduct(url,null)?"正在查看游戏详情。已拦截下载和启动客户端。":"请在 Epic 官网页面完成操作。登录后关闭此窗口即可。";
        web.Navigate(url);
    }
    public async Task ClearSession() {
        if(Running || !Ready)return;
        web.Navigate("about:blank");
        await web.Profile.ClearBrowsingDataAsync();
        if(!IsDisposed)Close();
    }
    string Script(string src,object args) {return "("+src+")("+Data.Json.Serialize(args)+","+regionNotice+","+launcherNotice+")";}
    static string Result(string raw){
        try {return Data.Json.Deserialize<string>(raw)??"WAIT";} catch{return "WAIT";}
    }
    async Task SelectGame(){
        if(!Ready||Running)return;
        take.Enabled=false;
        try{
            if(!IsProduct(web.Source,null)){status.Text="请先打开一款基础游戏的详情页。";return;}
            var s=await web.ExecuteScriptAsync(Script(product,new{inspect=true,click=false}));
            if(!Ready||Running)return;
            if(Result(s)=="OWNED"){status.Text="这款游戏已在库中。";return;}
            if(Result(s)=="CLIENT_ONLY" || Result(s)=="LAUNCHER"){status.Text="当前显示客户端入口，助手不会启动或安装。请从主窗口复核入库。";return;}
            if(Result(s)=="REGION"){status.Text="该游戏在当前地区或平台不可用。";return;}
            if(!s.StartsWith("{")){status.Text="未确认是可领取的免费基础游戏。请在商城自行核对。";return;}
            var d=Data.Json.Deserialize<Dictionary<string,string>>(s);
            var slug=d["slug"];var title=d["title"];
            if(!Catalog.ValidSlug(slug)||String.IsNullOrWhiteSpace(title)||title.Length>210||!IsProduct(web.Source,slug))return;
            var game=new Game{Slug=slug,Lang="zh-CN",Title=title,Key="free:"+slug,Active=true,Eligible=true,
                Start=DateTimeOffset.UtcNow.AddMinutes(-1),End=DateTimeOffset.UtcNow.AddMinutes(10)};
            if(prefs.ReadOnlyCheck(game)){await Review(game);return;}
            if(!prefs.Due(game)){status.Text="已在库中或已安排稍后检查，本次不再领取。";return;}
            if(MessageBox.Show(this,"将为当前 Epic 账号核价领取《"+title+"》。\n仅在单款本体总计明确为零时提交订单，不下载或安装。请确认账号和商品正确。",
                "确认本页领取",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(!Ready || Running || !IsProduct(web.Source,slug) || !prefs.Due(game) || prefs.ReadOnlyCheck(game))return;
            await Run(new List<Game>{game},true);
        }catch{if(Ready)status.Text="无法识别当前页面，请手动核对。";}
        finally{if(!IsDisposed)take.Enabled=true;}
    }
    public void Abort(){
        serial++; paused=false; Running=false;
        stop.Visible=next.Visible=false; take.Visible=allowSelection;
        status.Text="自动操作已停止。已提交的订单请在 Epic 核对。";update();
    }
    bool Current(int id){return Ready && id==serial && Running;}
    async Task<bool> Pause(int id,string reason,bool skipReviewed=false,string regionProbe=null) {
        if(!Current(id))return false;
        next.Text=skipReviewed?"已核对，跳过":"继续核对";
        status.Text=reason; paused=true;next.Visible=true;Raise();
        var until=DateTime.UtcNow.AddMinutes(8);
        int tick=0;
        while(Current(id)&&paused&&DateTime.UtcNow<until){
            await Task.Delay(300);
            // A dialog can finish rendering after we have paused. Recheck before any further action.
            if(regionProbe==null || ++tick%5!=0 || !Current(id) || !paused || !IsProduct(web.Source,null) || frames.Values.Contains("order"))continue;
            var location=web.Source;
            var signal=Result(await web.ExecuteScriptAsync(regionProbe));
            if((signal=="REGION" || signal=="LAUNCHER") && Current(id) && location==web.Source)paused=false;
        }
        if(Current(id))next.Visible=false;
        return Current(id)&&!paused;
    }
    public async Task Review(Game game){
        if(Running || !Ready || !Catalog.ValidSlug(game.Slug))return;
        Running=true;int id=++serial;allowSelection=take.Visible=false;stop.Visible=true;update();Raise();
        try{
            status.Text="只核对是否已入库，不会再次提交订单。";
            web.Navigate(game.Url);
            bool client=prefs.Lookup(game)=="client";
            var until=DateTime.UtcNow.AddSeconds(client?12:45);
            var query=Script(product,new{titles=game.Names,slug=game.Slug,click=false,checkOnly=true,behindPrompt=true,endMs=0});
            while(Current(id) && DateTime.UtcNow<until){
                await Task.Delay(950);
                if(!Current(id))return;
                if(!IsProduct(web.Source,game.Slug))continue;
                var nav=topNavigation;
                var answer=Result(await web.ExecuteScriptAsync(query));
                if(!Current(id))return;
                if(nav!=topNavigation || !IsProduct(web.Source,game.Slug) || frames.Values.Contains("order"))continue;
                if(answer=="OWNED"){
                    note(game,"owned","已复核，游戏已在库中");
                    status.Text="已核实入库。可关闭此窗口。";return;
                }
            }
            if(Current(id))status.Text=client?"商品页仍未显示已入库。没有重复领取或下载。":"仍未确认入库，请查看 Epic 交易记录。未重复提交。";
        }catch{if(Current(id))status.Text="未能确认入库。请核对 Epic 交易记录。";}
        finally{if(id==serial){Running=false;stop.Visible=false;update();}}
    }
    public Task Run(List<Game> queue,bool here){return RunCore(queue,here,false);}
    public Task ReviewBatch(List<Game> queue){return RunCore(queue,false,true);}
    public string ProgressText {get{return status.Text;}}
    public Task UpgradeBatch(List<Game> queue){return RunCore(queue,false,true,true);}
    async Task RunCore(List<Game> queue,bool here,bool reviewOnly,bool quiet=false){
        if(Running||!Ready||queue.Count==0)return;
        Running=true;Completed=false; int id=++serial;
        if(!here)allowSelection=false;
        stop.Visible=true;take.Visible=false;update();if(!quiet)Raise();
        try{
            int count=0, index=0, skipped=0;
            foreach(var g in queue){
                index++;
                if(!Current(id))return;
                if(!g.Live)continue;
                var existing=prefs.Lookup(g);
                if(existing=="owned"||existing=="success" || (existing=="region"&&!prefs.Due(g)))continue;
                bool read=reviewOnly || prefs.ReadOnlyCheck(g);
                status.Text=String.Format("{0}   {1} / {2}    ·    {3}",read?"只读查库":"核价领取",index,queue.Count,g.Title);
                if(quiet)update();
                if(!here){
                    web.Navigate(g.Url);
                    await Task.Delay(1100);
                }
                skipOne=false;
                if(!await (read?CheckAgain(g,id,existing,quiet):One(g,id,index<queue.Count))){
                    if(!skipOne || here)return;
                    skipped++;
                }
                else count++;
                await Task.Delay(800);
            }
            if(Current(id)){Completed=true;status.Text="本次核对完成，已在库中 "+count+" 款，跳过 "+skipped+" 款。详细原因见领取记录。";}
        }catch{
            if(Current(id))status.Text=reviewOnly?"查库中断，未下单。请检查网络或登录状态。":"操作已停止，请到 Epic 检查订单和账号状态。";
        }finally{
            if(id==serial){
                Running=paused=false; stop.Visible=next.Visible=false;take.Visible=allowSelection;
                update();
            }
        }
    }
    // A review never calls the acquisition script or checkout guard.
    async Task<bool> CheckAgain(Game g,int id,string previous,bool quiet){
        string probe=Script(product,new{titles=g.Names,slug=g.Slug,review=true,click=false,diagnose=true,endMs=Data.Millis(g.End)});
        string behind=Script(product,new{titles=g.Names,slug=g.Slug,review=true,click=false,checkOnly=true,behindPrompt=true,endMs=0});
        string notice=Script(product,new{noticeOnly=true,click=false});
        var until=DateTime.UtcNow.AddSeconds(13);
        string last=null,priorUrl=null;
        ulong priorNavigation=0;
        int repeats=0;bool retried=false;
        bool locked=previous=="pending" || previous=="client" || previous=="verify" || previous=="manual";
        while(Current(id) && DateTime.UtcNow<until){
            await Task.Delay(620);
            if(!Current(id))return false;
            var location=web.Source;
            var nav=topNavigation;
            if(IsCheckout(location) || frames.Values.Contains("order")){
                status.Text="查库中出现结算页，已停止，未提交订单。";return false;
            }
            if(Epic(location) && Regex.IsMatch(new Uri(location).AbsolutePath,@"/(id/|login|auth|signin|sign-in|account)",RegexOptions.IgnoreCase)){
                if(quiet){status.Text="查库已暂停。请登录 Epic 后点「领取记录」中的「批量查库」。未下单。";return false;}
                if(!await Pause(id,"请完成 Epic 登录，回到商品页后点「继续核对」。只读查库不会下单。"))return false;
                last=null;until=DateTime.UtcNow.AddSeconds(13);continue;
            }
            bool exact=IsProduct(location,g.Slug);
            // Video and other media can postpone NavigationCompleted. On the exact product
            // the script also checks the top-level origin and slug before reading any controls.
            if(exact?topProduct!=g.Slug:loadedProduct!=g.Slug || !IsNoticePage(location)){last=null;continue;}
            string answer=Result(await web.ExecuteScriptAsync(exact?probe:notice));
            if(!Current(id))return false;
            if(nav!=topNavigation || location!=web.Source){last=null;continue;}
            if(answer=="LAUNCHER" && exact){
                var behindState=Result(await web.ExecuteScriptAsync(behind));
                if(!Current(id))return false;
                if(behindState=="OWNED" || behindState=="VERIFY" || behindState=="UNSAFE")answer=behindState;
            }
            if(nav!=topNavigation || location!=web.Source || (exact?topProduct:loadedProduct)!=g.Slug){last=null;continue;}
            if(frames.Values.Contains("order") || answer=="CHECKOUT" || answer=="UNSAFE" || answer=="LIMIT"){
                status.Text="商城出现限制或结算窗口，本轮查库已停止，未下单。";return false;
            }
            repeats=last==answer && priorUrl==location && priorNavigation==nav?repeats+1:1;
            priorNavigation=nav;priorUrl=location;last=answer;
            if(repeats<2)continue;
            if(answer=="VERIFY" || answer=="SIGNIN"){
                // A restriction or launcher dialog may first render as an empty verification shell.
                if(quiet && repeats<6)continue;
                if(quiet){
                    status.Text=answer=="SIGNIN"?"请登录 Epic 后点「领取记录」中的「批量查库」。未下单。":
                        "Epic 需要验证。请点「领取记录」中的「批量查库」继续。未下单。";
                    return false;
                }
                if(!await Pause(id,"请完成商城验证，回到商品页后点「继续核对」。只读查库不会下单。",false,probe))return false;
                last=null;until=DateTime.UtcNow.AddSeconds(13);continue;
            }
            if(answer=="OWNED" && exact){
                note(g,"owned","自动查库，已在库中");return true;
            }
            if(answer=="REGION"){
                if(!locked){
                    note(g,"region","当前地区或平台不可用，已跳过");
                    skipOne=true;return false;
                }
                break;
            }
            if(answer=="READY" && exact){
                if(repeats>=3 && (previous=="legacy" || (previous=="defer" && !prefs.ReadOnlyCheck(g))) && g.Live){
                    note(g,"available","连续三次查到免费本体可领取，本轮仅查库，未下单");
                    skipOne=true;return false;
                }
                if(repeats>=4)break;
            }
            if(repeats>=6 && exact && !retried && (answer=="WAIT_MULTIPLE" || answer=="WAIT_TITLE" ||
                answer=="WAIT_BASE" || answer=="WAIT_BUTTON" || answer=="MISMATCH")){
                retried=true;last=null;repeats=0;
                web.Navigate("https://store.epicgames.com/p/"+g.Slug+"?lang="+(g.Lang=="zh-CN"?"en-US":"zh-CN"));
                until=DateTime.UtcNow.AddSeconds(13);continue;
            }
            if(repeats>=6 && ((ProductWait(answer)!=null && answer!="WAIT_LOADING" && answer!="WAIT") || answer=="PAID" || answer=="CLIENT_ONLY" ||
                answer=="LAUNCHER" || answer=="BLOCKED" || answer=="EXTRA" || answer=="MISMATCH"))break;
        }
        if(!Current(id))return false;
        if(frames.Values.Contains("order") || IsCheckout(web.Source)){status.Text="出现结算页，已停止查库。";return false;}
        if(previous!=""){
            var mode=previous=="manual" || previous=="region"?"verify":previous;
            if(previous=="region" && !prefs.ReadOnlyCheck(g))mode="defer";
            note(g,mode,ReadReason(last)+(mode=="defer"?"，未点获取，已跳过":"，仅查库，未下单"));
        }
        skipOne=true;return false;
    }
    static string ReadReason(string code){
        switch(code){
            case "READY":return "仍显示获取，未确认入库，保留防重复保护";
            case "REGION":return "当前地区或平台不可用，保留原订单状态";
            case "PAID":return "本体显示购买按钮";
            case "CLIENT_ONLY":case "LAUNCHER":return "商城提示启动客户端，未确认入库";
            case "BLOCKED":return "本体按钮显示不可用";
            case "MISMATCH":return "页面标题与目录不符";
            case "EXTRA":return "附加内容、合集或限时试玩";
            case "EXPIRED":return "活动已结束或即将截止";
            default:return ProductWait(code)??"目标商品页未能加载";
        }
    }
    static string ProductWait(string code){
        switch(code){
            case "WAIT_LOADING":case "WAIT":return "商品页加载超时";
            case "WAIT_TITLE": return "未识别到商品主标题";
            case "WAIT_BUTTON": return "未识别到本体获取按钮";
            case "WAIT_MULTIPLE": return "多个商品按钮，无法确定本体";
            case "WAIT_DISABLED": return "获取按钮不可用";
            case "WAIT_BASE": return "未确认是基础游戏";
            case "WAIT_PRICE": return "未确认本体免费";
            default: return null;
        }
    }
    async Task<bool> VisibleOrder(CoreWebView2Frame frame,int id,string location){
        if(!Current(id) || location!=web.Source)return false;
        if(frame==null)return IsCheckout(location) && !frames.Values.Contains("order");
        string visible=await web.ExecuteScriptAsync(@"Array.from(document.querySelectorAll('iframe')).filter(e=>{
            try{const u=new URL(e.src,location.href);
              return (u.origin==='https://store.epicgames.com'||u.origin==='https://www.epicgames.com')
                && /\/purchase\/?$/.test(u.pathname) && e.getClientRects().length
                && e.getBoundingClientRect().width>120 && e.getBoundingClientRect().height>90
                && e.checkVisibility({opacityProperty:true,visibilityProperty:true});}catch{return false;}
        }).length===1");
        return Current(id) && visible=="true" && frames.ContainsKey(frame) && frames[frame]=="order"
            && frames.Values.Count(x=>x=="order")==1 && location==web.Source;
    }
    async Task<bool> ConfirmNotice(int id,string location,string script,CoreWebView2Frame frame,bool checkout,string expected="REGION"){
        // Repeat a read-only check on the same document. Never dismiss an overlay or modify account settings.
        var initial=topNavigation;
        await Task.Delay(450);
        if(!Current(id) || initial!=topNavigation || location!=web.Source)return false;
        if(checkout && !await VisibleOrder(frame,id,location))return false;
        if(!checkout && frames.Values.Contains("order"))return false;
        var again=Result(frame==null?await web.ExecuteScriptAsync(script):await frame.ExecuteScriptAsync(script));
        return Current(id) && again==expected && initial==topNavigation && location==web.Source &&
            (checkout?await VisibleOrder(frame,id,location):!frames.Values.Contains("order"));
    }
    async Task<bool> ClientReview(Game g,int id,bool submitted,bool afterGet){
        // Terminal branch. No path from here can click Get, Place Order, either launcher option
        // or an installation prompt. An offer to launch is never proof of ownership.
        if(!Current(id))return false;
        status.Text="跳过客户端提示，正在只读复核入库状态…";
        var read=Script(product,new{titles=g.Names,slug=g.Slug,click=false,checkOnly=true,behindPrompt=true,endMs=0});
        if(afterGet || submitted){
            var previous=topNavigation;
            string url=IsProduct(web.Source,g.Slug)?web.Source:g.Url;
            // Use the canonical product URL, not a redirect or a launch/download query string.
            if(IsProduct(url,g.Slug) && url!=g.Url){
                string alt="https://store.epicgames.com/p/"+g.Slug+"?lang="+(g.Lang=="zh-CN"?"en-US":"zh-CN");
                url=url==alt?alt:g.Url;
            }
            web.Navigate(url);
            var until=DateTime.UtcNow.AddSeconds(submitted?22:13);
            int stablePage=0;
            string probe=Script(product,new{titles=g.Names,slug=g.Slug,click=false,diagnose=true,endMs=Data.Millis(g.End)});
            while(Current(id) && DateTime.UtcNow<until){
                await Task.Delay(850);
                if(!Current(id))return false;
                if(topNavigation==previous || !IsProduct(web.Source,g.Slug) || topProduct!=g.Slug)continue;
                var here=web.Source;
                var nav=topNavigation;
                var state=Result(await web.ExecuteScriptAsync(probe));
                if(!Current(id))return false;
                if(state=="LAUNCHER")state=Result(await web.ExecuteScriptAsync(read));
                if(!Current(id))return false;
                if(here!=web.Source || nav!=topNavigation || !IsProduct(here,g.Slug))continue;
                if(frames.Values.Contains("order"))state="CHECKOUT";
                if(state=="OWNED"){
                    note(g,submitted?"success":"owned","已核实入库，未下载安装");
                    status.Text=g.Title+"  ·  已在库中，未下载安装";return true;
                }
                if(state=="VERIFY" || state=="LIMIT" || state=="UNSAFE" || state=="CHECKOUT" || frames.Values.Contains("order")){
                    string detail="复核时出现验证、限制或结算页，未下载安装";
                    note(g,submitted?"pending":"manual",detail);status.Text=detail+"。本轮已停止。";return false;
                }
                if(state=="READY" || state=="CLIENT_ONLY" || state=="PAID" || state=="BLOCKED" || state=="WAIT")stablePage++;
                else stablePage=0;
                if(!submitted && stablePage>=4)break;
            }
        }else if(IsProduct(web.Source,g.Slug)){
            var nav=topNavigation;
            string answer=Result(await web.ExecuteScriptAsync(read));
            if(!Current(id))return false;
            if(answer=="OWNED" && nav==topNavigation && IsProduct(web.Source,g.Slug) && !frames.Values.Contains("order")){
                note(g,"owned","已在库中，未下载安装");status.Text="已在库中，未下载安装。";return true;
            }
        }
        if(!Current(id))return false;
        if(submitted){
            note(g,"pending","已提交，入库待核实，未下载安装");
            status.Text="订单已提交，尚未核实入库。请复核，不会重复领取。";return false;
        }
        skipOne=true;
        note(g,"client","已跳过客户端提示，未确认入库");
        status.Text="未确认入库，已安排只读查库，未下载安装。";return false;
    }
    async Task<bool> One(Game g,int id,bool more){
        blockedClient=false;
        bool got=false,sent=false,confirmed=false,afterLogin=false;
        bool attempted=false,canSkipTimeout=false,canReviewTimeout=false;
        var submittedAt=DateTime.MaxValue;
        int stable=0, productReady=0, mismatch=0, multiple=0;
        string ticket=null;
        ulong orderNavigation=0,readyNavigation=0;
        bool retryLanguage=false,regionBlocked=false;
        int verifyPolls=0;
        var until=DateTime.UtcNow.AddSeconds(productSeconds);
        var end=Data.Millis(g.End)-15000;
        string reason="未打开目标商品页";
        while(Current(id) && DateTime.UtcNow<until){
            await Task.Delay(750);
            if(!Current(id))return false;
            canSkipTimeout=canReviewTimeout=false;
            reason=attempted?"已点获取，尚未识别到结算页":"未打开目标商品页";
            if(!g.Live && !sent){reason="活动即将结束或已过期";break;}
            var location=web.Source;
            if(!Epic(location))continue;
            bool isProduct=IsProduct(location,g.Slug);
            bool isOrder=IsCheckout(location);
            if(!isOrder && !isProduct) {
                if(!sent && loadedProduct==g.Slug && IsNoticePage(location)){
                    string notice=Script(product,new{noticeOnly=true,click=false});
                    string result=Result(await web.ExecuteScriptAsync(notice));
                    if(!Current(id))return false;
                    if(result=="REGION" && await ConfirmNotice(id,location,notice,null,false)){
                        regionBlocked=true;break;
                    }
                    if(result=="LIMIT"){reason="商城提示领取或访问受限";break;}
                    if(result=="VERIFY"){reason="商城提示需要本人验证";break;}
                    continue;
                }
                if(!sent && Regex.IsMatch(new Uri(location).AbsolutePath,@"/(id/|login|auth|signin|sign-in|account)",RegexOptions.IgnoreCase)){
                    if(!await Pause(id,"请在 Epic 登录并完成验证，回到商品页后点「继续核对」。")){reason="等待登录超时";break;}
                    afterLogin=got;stable=productReady=0;until=DateTime.UtcNow.AddSeconds(60);
                }
                continue;
            }
            if(sent && isProduct){
                var owned=Script(product,new{titles=g.Names,slug=g.Slug,click=false,checkOnly=true,endMs=Data.Millis(g.End)});
                var checking=topNavigation;
                string result=Result(await web.ExecuteScriptAsync(owned));
                if(!Current(id))return false;
                if(location!=web.Source || checking!=topNavigation)continue;
                if(result=="OWNED"){
                    note(g,"success","已核实入库");status.Text=g.Title+"  ·  已在库中";return true;
                }
                if(result=="LAUNCHER" && !frames.Values.Contains("order") &&
                    await ConfirmNotice(id,location,owned,null,false,"LAUNCHER"))return await ClientReview(g,id,true,true);
                if(confirmed)continue;
            }
            var orders=frames.Where(k=>k.Value=="order").Select(k=>k.Key).ToList();
            if((isOrder?1:0)+orders.Count>1){reason="检测到多个结算页";break;}
            if(!got && !sent && (isOrder || orders.Count!=0)){reason="获取前已存在结算页";break;}
            if(sent && !confirmed && isProduct && orders.Count==0 && submittedAt<DateTime.UtcNow.AddSeconds(-6)){
                // Receipt pages may move off /purchase. Only refresh after an explicit receipt
                // or after the checkout overlay is gone, leaving challenges untouched.
                string gone=await web.ExecuteScriptAsync(@"!Array.from(document.querySelectorAll(
                     '#webPurchaseContainer iframe,[role=dialog],[aria-modal=true],iframe[src*=captcha]'))
                     .some(e=>e.getClientRects().length && e.checkVisibility({opacityProperty:true,visibilityProperty:true}))");
                if(!Current(id))return false;
                if(gone=="true" && location==web.Source){
                    status.Text="结算窗口已关闭，正在核实游戏库…";got=false;submittedAt=DateTime.MaxValue;
                    web.Navigate(g.Url);await Task.Delay(1350);continue;
                }
            }
            if(got && (isOrder || orders.Count==1)) {
                var f=isOrder?null:orders[0];
                reason="无法读取结算窗口";
                if(!sent && stable==0){ticket=Guid.NewGuid().ToString("N");orderNavigation=topNavigation;}
                if(!sent && orderNavigation!=topNavigation){reason="结算页面已改变，未下单";break;}
                string check=Script(guard,new{titles=g.Names,endMs=end,click=false,diagnose=true,ticket,repeat=stable>0});
                string state;
                try{state=Result(f==null?await web.ExecuteScriptAsync(check):await f.ExecuteScriptAsync(check));}
                catch{stable=0;continue;}
                if(!Current(id))return false;
                if(state=="THANKS" && sent && !confirmed){
                    confirmed=true;got=false;status.Text="Epic 已显示订单完成，正在复核入库状态…";
                    await Task.Delay(1200);
                    if(!Current(id))return false;
                    web.Navigate(g.Url); until=DateTime.UtcNow.AddSeconds(24);await Task.Delay(1500);continue;
                }
                if(state=="VERIFY"){
                    if(!await Pause(id,"请亲自处理验证或协议，再点「继续核对」。")){reason="等待验证超时";break;}
                    until=DateTime.UtcNow.AddSeconds(60);stable=0;continue;
                }
                if(state=="LAUNCHER"){
                    stable=0;
                    if(await ConfirmNotice(id,location,check,f,true,"LAUNCHER"))return await ClientReview(g,id,sent,true);
                    continue;
                }
                if(sent)continue;
                if(state=="REGION"){
                    stable=0;
                    if(await ConfirmNotice(id,location,check,f,true)){regionBlocked=true;break;}
                    reason="结算页限制提示尚未核实";continue;
                }
                if(state=="LIMIT"){reason="商城提示领取或访问受限";break;}
                if(state=="UNSAFE"){reason="无法确认单款游戏和零元总计，已停止";break;}
                if(state!="READY"){
                    stable=0;
                    if(state=="WAIT_ORDER_BUTTON")reason="结算页没有显示下单按钮";
                    if(state=="WAIT_ORDER_DISABLED")reason="结算页的下单按钮不可用";
                    if(state=="THANKS")reason="商城已显示完成，请核对交易记录";
                    canReviewTimeout=state=="WAIT_ORDER_BUTTON"||state=="WAIT_ORDER_DISABLED";
                    continue;
                }
                reason="结算页未完成第二次核验";
                if(++stable<2){status.Text="订单总额为零，正在复核游戏名和价格…";continue;}
                if(!g.Live || !Current(id) || web.Source!=location || orderNavigation!=topNavigation)break;
                if(!await VisibleOrder(f,id,location)){
                    reason="未找到当前可见的结算窗口，已停止";break;
                }
                if(!g.Live || !Current(id) || web.Source!=location || orderNavigation!=topNavigation)break;
                // Record intent before calling the page. A crash must never trigger another automatic submission.
                note(g,"pending","正在提交零元订单，请勿重复领取");
                string commit=Script(guard,new{titles=g.Names,endMs=end,click=true,ticket,repeat=true});
                string raw=f==null?await web.ExecuteScriptAsync(commit):await f.ExecuteScriptAsync(commit);
                if(!Current(id))return false;
                if(Result(raw)!="SENT"){
                    if(Result(raw)=="UNSAFE" || Result(raw)=="VERIFY") note(g,"manual","复核未通过，需手动核对");
                    status.Text="未获明确提交结果，请先在 Epic 中核实。";return false;
                }
                sent=true;submittedAt=DateTime.UtcNow;until=DateTime.UtcNow.AddSeconds(65);status.Text="已提交零元订单，等待 Epic 确认…";continue;
            }
            stable=0;
            if(!isProduct)continue;
            var probe=Script(product,new{titles=g.Names,slug=g.Slug,click=false,checkOnly=sent,signed=true,endMs=Data.Millis(g.End),diagnose=true});
            var probeNavigation=topNavigation;
            string stateP=Result(await web.ExecuteScriptAsync(probe));
            if(!Current(id))return false;
            if(location!=web.Source || probeNavigation!=topNavigation || frames.Values.Contains("order")){productReady=0;continue;}
            if(stateP!="WAIT_MULTIPLE")multiple=0;
            if(stateP=="OWNED"){
                note(g,sent?"success":"owned",sent?"已核实入库":"已拥有，跳过领取");
                status.Text=g.Title+"  ·  已在库中";return true;
            }
            if(sent)continue;
            if(stateP!="VERIFY" && stateP!="SIGNIN")verifyPolls=0;
            if(stateP=="UNSAFE"){reason="启动器提示与结算状态冲突";break;}
            if(stateP=="LAUNCHER" || stateP=="CLIENT_ONLY" || (blockedClient && got && stateP=="READY")){
                productReady=0;
                if(await ConfirmNotice(id,location,probe,null,false,stateP))return await ClientReview(g,id,false,attempted);
                continue;
            }
            if(stateP=="REGION"){
                productReady=0;
                if(await ConfirmNotice(id,location,probe,null,false)){regionBlocked=true;break;}
                reason="商品页限制提示尚未核实";continue;
            }
            if(stateP=="LIMIT"){reason="商城提示领取或访问受限，请按页面提示处理";break;}
            if(stateP=="CHECKOUT"){
                if(!got){reason="商品页已有结算窗口";break;}
                reason="已点获取，无法核实结算窗口地址";
                continue;
            }
            if(stateP=="VERIFY" || stateP=="SIGNIN"){
                // Some modals render their shell a moment before the region error text arrives.
                productReady=0;
                if(++verifyPolls<(stateP=="SIGNIN"?5:2))continue;
                string request=stateP=="SIGNIN"?"请先在商城完成登录，确认账号后点「继续核对」。":"请自行处理登录、年龄验证或弹窗，再点「继续核对」。";
                if(!await Pause(id,request,false,probe)){reason="等待本人处理验证或弹窗超时";break;}
                until=DateTime.UtcNow.AddSeconds(55);verifyPolls=0;continue;
            }
            if(stateP=="MISMATCH"){
                if(++mismatch<3)continue;
                if(!got && !retryLanguage){
                    retryLanguage=true;mismatch=0;productReady=0;
                    status.Text="标题暂未匹配，正在同一商品页切换语言复核…";
                    until=DateTime.UtcNow.AddSeconds(productSeconds);
                    web.Navigate("https://store.epicgames.com/p/"+g.Slug+"?lang="+(g.Lang=="zh-CN"?"en-US":"zh-CN"));
                    await Task.Delay(1100);continue;
                }
                reason="商品标题仍不一致";skipOne=!attempted;break;
            }
            mismatch=0;
            if(stateP=="PAID" || stateP=="EXTRA" || stateP=="BLOCKED"){
                reason=stateP=="PAID"?"商品页显示购买按钮":stateP=="EXTRA"?"商品为附加内容、合集或试用":"账号当前无法获取本体";
                skipOne=!attempted;break;
            }
            if(orders.Count>0)continue;
            if(got && afterLogin && stateP=="READY"){
                if(++productReady<4)continue;
                afterLogin=false;got=false;productReady=0;
            }
            if(got){
                canReviewTimeout=stateP=="READY";
                continue;
            }
            if(stateP!="READY"){
                productReady=0;
                string detail=ProductWait(stateP);
                reason=detail??"商品页未完成加载或读取";
                canSkipTimeout=detail!=null && !attempted && location==web.Source;
                if(canSkipTimeout && stateP=="WAIT_MULTIPLE" && ++multiple>=6 && !frames.Values.Contains("order")){
                    skipOne=true;break;
                }
                if(canSkipTimeout)status.Text="正在复核 · "+reason+"    "+g.Title;
                continue;
            }
            reason="获取前未完成第二次核验";
            if(readyNavigation!=topNavigation){readyNavigation=topNavigation;productReady=0;}
            if(++productReady<2)continue;
            if(!Current(id) || !g.Live || location!=web.Source || frames.Values.Contains("order"))break;
            var action=Script(product,new{titles=g.Names,slug=g.Slug,click=true,signed=true,endMs=Data.Millis(g.End)});
            attempted=true;
            string answer=Result(await web.ExecuteScriptAsync(action));
            if(!Current(id))return false;
            if(answer!="GET"){reason="获取按钮状态有变，已停止";break;}
            got=true;status.Text="已点获取，正在等待商城结算页…";until=DateTime.UtcNow.AddSeconds(checkoutSeconds);
        }
        if(!Current(id))return false;
        if(sent){
            reason=confirmed?"已显示订单完成，游戏库状态待核实":"提交状态未确认，请核对交易记录";
            note(g,"pending",reason);
        }else if(regionBlocked){
            skipOne=true;
            reason="当前地区或平台不可用，已跳过";
            note(g,"region",reason+(attempted?"，助手未下单":""));
        }else {
            if(canReviewTimeout && attempted && IsProduct(web.Source,g.Slug) && !frames.Values.Contains("order")){
                var location=web.Source;
                var probe=Script(product,new{titles=g.Names,slug=g.Slug,click=false,diagnose=true,endMs=Data.Millis(g.End)});
                if(await ConfirmNotice(id,location,probe,null,false,"READY"))
                    return await ClientReview(g,id,false,true);
                if(!Current(id))return false;
            }
            if(canSkipTimeout && !attempted && IsProduct(web.Source,g.Slug) && !frames.Values.Contains("order"))skipOne=true;
            if(skipOne)reason+="，未点获取，已跳过";
            else if(attempted)reason+="，助手未下单";
            note(g,"manual",reason);
            if(canReviewTimeout && attempted && more){
                // No order call was made. Don't leave a potentially active checkout without user review.
                if(!await Pause(id,reason+"。请核实并关闭结算页，再跳过此款。",true)){
                    if(Current(id))status.Text=reason+"。等待核对超时，本轮已停止。";
                    return false;
                }
                if(!Current(id))return false;
                if(!IsProduct(web.Source,g.Slug) || frames.Values.Contains("order")){
                    status.Text="仍未回到商品页或结算窗口未关闭，本轮已停止。";return false;
                }
                string check=Script(product,new{titles=g.Names,slug=g.Slug,click=false,endMs=Data.Millis(g.End)});
                string outcome=Result(await web.ExecuteScriptAsync(check));
                if(!Current(id))return false;
                if(outcome=="OWNED"){note(g,"owned","本人核对后已在库中");return true;}
                if(outcome=="READY" && IsProduct(web.Source,g.Slug) && !frames.Values.Contains("order"))skipOne=true;
            }
        }
        status.Text=reason+(skipOne?(more?"。继续核对下一款。":"。详见领取记录。"):"。本轮已停止，请核实。");return false;
    }
}
}
