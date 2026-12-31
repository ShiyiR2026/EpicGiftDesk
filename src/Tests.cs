using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
namespace EpicGift {
// This partial class and all fixture responses are compiled ONLY into Tests.exe.
internal sealed partial class StoreWindow {
    internal int attempts;
    internal bool resumed;
    internal int wrongButtons;
    internal int mockGets;
    readonly HashSet<string> awarded=new HashSet<string>();
    internal bool IsWaiting {get{return paused;}}
    internal void ResumeMock(){next.PerformClick();}
    internal void ShortWaits(){productSeconds=3;checkoutSeconds=3;}
    static string Episode(string slug){
        return System.Net.WebUtility.HtmlEncode(Inventory.reference.Values.First(g=>g.Slug==slug).Title);
    }
    internal void MockStore(){
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(sender,e)=>{
            if(e.Response!=null)return;
            // Every request receives an in-memory response. No login page, account or network is used.
            var uri=new Uri(e.Request.Uri);var path=uri.AbsolutePath;
            string html="";
            string clientDialog=@"<div role='dialog'><h2>您是否已安装 Epic 游戏启动器？</h2><button onclick=""location.href='/wrong-button'"">我已安装</button><button onclick=""location.href='/wrong-button'"">下载 Epic 游戏启动器</button></div>";
            if(path.StartsWith("/p/mock-") || path.StartsWith("/p/3-out-of-10-ep-")){
                var spec=path.Substring(3);
                bool episode=spec.StartsWith("3-out-of-10-ep-");
                bool paired=spec=="mock-pair-a" || spec=="mock-pair-b";
                string grant=spec=="mock-blocked"?"Unavailable":(!paired && attempts>0) || spec=="mock-owned" || awarded.Contains(spec)?"In Library":"Get";
                html=@"<h1>Mock Puzzle</h1><main><div>Base Game</div><div>Free</div><button data-testid=""purchase-cta-button"">"+grant+@"</button></main>
                    <div id='webPurchaseContainer'></div><script>document.querySelector('button').onclick=()=>{let f=document.createElement('iframe');f.width=640;f.height=410;
                    f.src='/purchase?offers=1-foo-bar&mode="+spec+@"';document.querySelector('#webPurchaseContainer').append(f);}</script>";
                if(spec=="mock-resume" && !resumed)
                    html+=@"<script>document.querySelector('button').onclick=()=>location.href='/id/login'</script>";
                if(episode){
                    if(spec.EndsWith("-5"))html+=@"<section><div>Bundle</div><div>3 out of 10: Season One</div><div>Free</div><button data-testid='purchase-cta-button' onclick=""location.href='/wrong-button'"">Get</button></section><section><div>Add-On</div><div>$9.99</div><button data-testid='purchase-cta-button' onclick=""location.href='/wrong-button'"">Buy Now</button></section>";
                    html=html.Replace("Mock Puzzle",Episode(spec)).Replace("<div>Base Game</div>","<div><span>Base Game</span><span>May include in-app purchases</span></div>");
                    html+=@"<section>Bundle<div>3 out of 10: Season One</div><div>Free</div><button data-testid='purchase-cta-button' onclick=""location.href='/wrong-button'"">Add to Cart</button></section>";
                    if(spec.EndsWith("-1"))html+=@"<section>Add-On<div>Season One: Original Soundtrack</div><div>$9.99</div><button data-testid='purchase-cta-button' onclick=""location.href='/wrong-button'"">Add to Cart</button></section>";
                }
                if(spec=="mock-multiple")html+="<section><button data-testid='purchase-cta-button'>Get</button></section>";
                if(spec=="mock-alt")html=uri.Query.Contains("zh-CN")?html.Replace(">Get<",">In Library<"):"<h1>Mock Puzzle</h1>";
                if(spec=="mock-noprice")html=html.Replace("<div>Free</div>","<div>$9.99</div>");
                if(spec=="mock-age")html="<p>Enter your date of birth</p>";
                if(spec=="mock-limit")html="<p>Too many requests</p>";
                if(spec=="mock-noorder")html+="<script>document.querySelector('button').onclick=()=>{}</script>";
                if(spec=="mock-region-title")html="<h1>内容品当前在您所在平台或地区不可用。</h1><a href='/'>返回商城</a>";
                if(spec=="mock-region-plain")html="<div>当前地区该内容不可用</div><div>返回商城</div>";
                if(spec=="mock-region-modal")html+="<div role='dialog'>该内容在您所在的地区不可用。<div>返回商城</div></div>";
                if(spec=="mock-region-late")html+="<div role='dialog' id='slow'>Loading...</div><script>setTimeout(()=>document.getElementById('slow').innerText='当前地区该内容不可用',3400)</script>";
                if(spec=="mock-region-after")html+=@"<script>document.querySelector('button').onclick=()=>{document.body.innerHTML='<div role=alert>此內容目前在您所在的平台或地區無法使用。</div>'}</script>";
                if(spec=="mock-region-redirect")html=@"<script>history.replaceState({},'','/zh-CN/error/403')</script><h1>This content is currently unavailable in your platform or region.</h1>";
                if(spec=="mock-region-auth")html+="<div role='dialog'>当前地区该内容不可用<div>请输入您的出生日期</div></div>";
                if(spec=="mock-region-hidden")html="<h1 hidden>当前地区该内容不可用</h1>"+html;
                if(spec=="mock-client-owned" || spec=="mock-client-none" || spec=="mock-client-late"){
                    html+=@"<template id='downloadPrompt'>"+clientDialog+@"</template>
                        <script>document.querySelector('button').onclick=async()=>{
                            await fetch('/mock-get/"+spec+@"');
                            let p=document.createElement('div');document.body.appendChild(p);
                            p.innerHTML='<div role=dialog>Loading...</div>';
                            setTimeout(()=>p.innerHTML=document.querySelector('#downloadPrompt').innerHTML,"+(spec=="mock-client-late"?"2350":"20")+@");
                        }</script>";
                }
                if(spec=="mock-client-file")html=@"<h1>Mock Puzzle</h1><main>Base Game<div>Free</div>
                    <a data-testid='purchase-cta-button' href='/file.msi' onclick=""event.preventDefault();location.href='/wrong-button'"">Get</a></main>";
                if(spec=="mock-client-auth")html+=clientDialog.Replace("</h2>","</h2><p>请输入您的出生日期</p>");
                if(spec=="mock-client-header")html+="<header><a href='/download'>Download Epic Games Launcher</a></header>";
                if(paired)html=html.Replace("Mock Puzzle",spec);
            }else if(path.StartsWith("/mock-get/")){
                mockGets++;
                if(!path.EndsWith("-none"))awarded.Add(path.Substring("/mock-get/".Length));
            }else if(path=="/wrong-button"){
                wrongButtons++;
            }else if(path=="/file.msi" || path=="/download"){
                wrongButtons++;
            }else if(path=="/purchase" && uri.Query.Contains("mock-success")){
                attempts++;html="<h1>Thanks for your order!</h1><div>Mock Puzzle</div>";
                if(uri.Query.Contains("mock-pair-")){
                    string item=uri.Query.Split('=').Last();awarded.Add(item);html=html.Replace("Mock Puzzle",item);
                }
                if(uri.Query.Contains("client-receipt"))html=clientDialog;
                if(uri.Query.Contains("3-out-of-10-ep-"))html=html.Replace("Mock Puzzle",Episode(uri.Query.Split('=').Last()));
            }else if(path=="/purchase"){
                string amount=uri.Query.Contains("mock-paid")?"$1.00":"$0.00";
                string to=uri.Query.Contains("mock-closed")?"/mock-success":"/purchase?status=mock-success";
                html=@"<div id='purchase-app'><section class='payment-item'><div class='payment-item__title'>Mock Puzzle</div></section>
                <div><span class='payment-price__label'>Total</span> <span class='payment-price__value'>"+amount+@"</span></div>
                <button class='payment-order-confirm__btn' onclick=""location.href='"+to+@"'"">Place Order</button></div>";
                if(uri.Query.Contains("3-out-of-10-ep-")){
                    var slug=uri.Query.Split('=').Last();
                    html=html.Replace("Mock Puzzle",Episode(slug)).Replace("status=mock-success","status=mock-success&mode="+slug);
                }
                if(uri.Query.Contains("mock-nocta"))html="<div id='purchase-app'>Order Summary</div>";
                if(uri.Query.Contains("mock-client-receipt"))html=html.Replace("status=mock-success","status=mock-success&mode=client-receipt");
                if(uri.Query.Contains("mock-client-frame"))html=clientDialog;
                if(uri.Query.Contains("mock-pair-")){
                    string item=uri.Query.Split('=').Last();html=html.Replace("Mock Puzzle",item).Replace("status=mock-success","status=mock-success&game="+item);
                }
                if(uri.Query.Contains("mock-region-order"))html="<div id='purchase-app'><h1>This game is not available in your country.</h1></div>";
            }else if(path=="/mock-success"){
                attempts++;html="<script>window.frameElement.remove()</script>";
            }else if(path=="/id/login"){
                resumed=true;
                html=@"<p>Local simulation</p><script>setTimeout(()=>location.replace('/p/mock-resume'),1700)</script>";
            }
            var bytes=Data.Utf8.GetBytes("<!doctype html><meta charset='utf-8'>"+html);
            e.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(bytes),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
    }
    internal async Task<string> CheckFlow(string slug, System.Collections.Generic.List<string> notes){
        attempts=0;notes.Clear();
        var game=MockGame(slug);
        var flow=Run(new List<Game>{game},false);
        if(slug=="mock-resume"){
            for(int i=0;i<45 && (!paused || !resumed || !IsProduct(web.Source,slug));i++)await Task.Delay(250);
            if(!paused || !resumed || !IsProduct(web.Source,slug))throw new Exception("Login was not paused");
            next.PerformClick();
        }
        if(await Task.WhenAny(flow,Task.Delay(19000))!=flow){
            var label=status.Text;Abort();throw new Exception("Flow timeout in "+slug+": "+label);
        }
        await flow;return String.Join(",",notes)+";"+attempts;
    }
    internal static Game MockGame(string slug){
        return new Game{Slug=slug,Key="free:"+slug,Title=slug.StartsWith("3-out-of-10")?Inventory.reference.Values.First(g=>g.Slug==slug).Title:"Mock Puzzle",Lang="en-US",Active=true,Eligible=true,Start=DateTimeOffset.UtcNow.AddMinutes(-1),End=DateTimeOffset.UtcNow.AddMinutes(15)};
    }
}
internal static partial class Tests {
    static int count;
    static void Assert(bool condition,string name){if(!condition)throw new Exception("FAIL "+name);count++;}
    [STAThread] public static int Main(string[] args){
        try{Boot.LoadSdk();return Run(args);}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static int Run(string[] args){
        GraphTests.Run();
        HtmlShelfTests.Run();
        var index=IndexTests.Fixture();
        var real=File.ReadAllText("epic-real.json",Data.Utf8);
        var now=DateTimeOffset.Parse("2026-12-31T05:10:00Z");
        var list=Catalog.Parse(real,"en-US",now);
        Assert(list.Count==2,"list");
        var crab=list[0];var secret=list[1];
        Assert(crab.Active && crab.Eligible && crab.Title=="Another Crab's Treasure","holiday base game");
        Assert(crab.Url=="https://store.epicgames.com/p/another-crabs-treasure-643c46?lang=en-US","url");
        Assert(crab.End==DateTimeOffset.Parse("2027-01-01T00:00:00+08:00"),"UTC");
        Assert(!secret.Active && !secret.Eligible && secret.Slug==null && secret.Url==Catalog.Home,"upcoming");
        Assert(!Catalog.Parse(real,"en-US",crab.End).Any(x=>x.Active),"exclusive end");
        Assert(Catalog.Parse(real,"en-US",crab.Start).Any(x=>x.Active),"inclusive start");
        Assert(!Catalog.Parse(real,"en-US",crab.Start.AddSeconds(-1)).Any(x=>x.Active),"not yet");
        foreach(var replacement in new[]{"1","-1","null","100"}){
            var s=real.Replace("\"discountPrice\":0","\"discountPrice\":"+replacement);
            Assert(!Catalog.Parse(s,"zh-CN",now).Any(x=>x.Active),"nonzero or null price "+replacement);
        }
        Assert(!Catalog.Parse(real.Replace("\"voucherDiscount\":0","\"voucherDiscount\":23"),"zh-CN",now).Any(x=>x.Active),"voucher");
        Assert(!Catalog.Parse(real.Replace("\"discountPercentage\":0","\"discountPercentage\":50"),"zh-CN",now).Any(),"invalid promotion percentage");
        Assert(!Catalog.Parse(real.Replace("\"OTHERS\"","\"DLC\""),"zh-CN",now).Any(x=>x.Eligible),"addon");
        Assert(!Catalog.Parse(real.Replace("another-crabs-treasure-643c46","https://unknown.test"),"zh-CN",now).Any(x=>x.Eligible),"unsafe slug");
        Assert(Catalog.Parse(real.Replace("\"OTHERS\"","\"BASE_GAME\""),"zh-CN",now).Any(x=>x.Eligible),"ordinary base game");
        foreach(var slug in new[]{"..","/game","evil?","[]","game#","a.b","a\n","https://bad.com","file:test",null})
            Assert(!Catalog.ValidSlug(slug),"path test");
        var prefs=new Prefs();
        prefs.State["free:"+crab.Slug]="pending";Assert(prefs.Lookup(crab)=="pending","cross-mode pending");
        prefs.State.Clear();prefs.State[crab.Key]="pending";
        Assert(prefs.Lookup(new Game{Key="free:"+crab.Slug,Slug=crab.Slug})=="pending","pending other direction");
        prefs.State.Clear();
        Assert(Data.Json.Deserialize<Prefs>(Data.Json.Serialize(prefs)).Region=="CN","round trip");
        Assert(Data.Resource("guard.js").Contains("checkout(job, regionNotice, launcherNotice)"),"guard resource");
        Assert(Data.Resource("product.js").Contains("product(job, regionNotice, launcherNotice)"),"product resource");
        Assert(Data.Resource("launcher.js").Contains("launcherNotice(kind)"),"launcher resource");
        foreach(string link in new[]{"com.epicgames.launcher://store","epicgameslauncher://apps/item","https://store.epicgames.com/zh-CN/download","https://example.invalid/installer.MSI?fake=1","https://example.invalid/installer.exe"}){
            Assert(StoreWindow.ClientTarget(link),"block external launch or download "+link);
        }
        Assert(!StoreWindow.ClientTarget(crab.Url) && !StoreWindow.ClientTarget("https://store.epicgames.com/purchase"),"allow product and web checkout");
        prefs.State[crab.Key]="client";Assert(!crab.IsNew(prefs),"unverified client prompts not automatically repeated");prefs.State.Clear();
        var free=new Game{Slug="game-a",Key="free:game-a"};var deal=new Game{Slug="game-a",Key="deal:game-a"};
        var weekly=new Game{Slug="game-a",Key="game-a@1"};
        foreach(var source in new[]{free,deal,weekly}){
            var checkPrefs=new Prefs();checkPrefs.State[source.Key]="client";
            Assert(new[]{free,deal,weekly}.All(x=>checkPrefs.Lookup(x)=="client"),"no repeat Get across all catalog modes");
        }
        Assert(Data.Resource("region.js").Contains("regionNotice(kind)"),"region resource");
        Console.WriteLine("Catalog/config checks: "+count+" passed");
        FollowUpTests.Run();
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        PublicChecks(args[1]);
        var screen=new Dashboard(prefs);
        // Adjust only the preview clock so this fixture can also be used after its promotion ends.
        if(!crab.Live){
            crab.Start=DateTimeOffset.UtcNow.AddHours(-14);crab.End=DateTimeOffset.UtcNow.AddHours(10);
            secret.Start=crab.End;secret.End=secret.Start.AddDays(7);
        }
        var feed=new Feed{Games=list,Online=true,Region="CN",Checked=DateTimeOffset.Now};
        var retryPrefs=new Prefs();
        retryPrefs.Remember(crab,"defer","未点获取，已跳过",DateTimeOffset.UtcNow);
        var retryScreen=new Dashboard(retryPrefs);
        retryScreen.Preview(feed,0);
        var primary=(Button)retryScreen.Window.FindName("All");
        var pinned=primary.Tag;
        retryPrefs.Follow(crab).NextUtc=0;
        Assert((string)primary.Content=="重新查库  1" && (bool)pinned.GetType().GetField("OnlyRead").GetValue(pinned)
            && retryPrefs.Due(crab),"expiry cannot silently convert read-only button into acquisition");
        retryScreen.Preview(feed,0);
        Assert((string)primary.Content=="一键处理  1" && !(bool)primary.Tag.GetType().GetField("OnlyRead").GetValue(primary.Tag),"new rendering explicitly changes mode");
        Console.WriteLine("Read-only action retained across retry deadline, explicit acquisition on redraw.");
        var combined=InventoryTests.CheckMerge(feed);
        screen.Preview(index,0); Render(screen,args[1],"preview",1022,750);
        screen.Preview(combined,1); Render(screen,args[1],"deals",809,535);
        screen.Preview(index,2); Render(screen,args[1],"permanent",979,670);
        screen.Preview(index,5); Render(screen,args[1],"demo",815,620);
        screen.Preview(combined,3); Render(screen,args[1],"next",810,525);
        screen.Preview(null,0); Render(screen,args[1],"offline",900,580);
        screen.Preview(feed,4);Render(screen,args[1],"log",915,570);
        Console.WriteLine("WPF render: 7 screens passed");
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var reset=typeof(Dashboard).GetMethod("Reschedule",flags);
        var due=typeof(Dashboard).GetField("due",flags);
        Func<TimeSpan> delay=delegate{
            reset.Invoke(screen,null);return (DateTimeOffset)due.GetValue(screen)-DateTimeOffset.UtcNow;
        };
        Assert(delay().TotalDays>1000,"only opt in");
        prefs.Watch=true;
        screen.Preview(null,0);
        Assert(Math.Abs(delay().TotalMinutes-30)<0.2,"offline retry");
        screen.Preview(feed,0);
        secret.Start=crab.End=DateTimeOffset.UtcNow.AddDays(1);
        Assert(Math.Abs(delay().TotalMinutes-360)<0.2,"six hour window");
        secret.Start=crab.End=DateTimeOffset.UtcNow.AddMinutes(4);
        Assert(Math.Abs(delay().TotalMinutes-7)<0.2,"nearby change");
        prefs.Watch=false;
        Console.WriteLine("Scheduling: 4 checks passed");
        if(args.Length>2 && args[2]=="--quick")return 0;
        int result=1;
        app.Dispatcher.BeginInvoke(new Action(async delegate{
            try{
                Boot.Prepare();
                await IndexTests.Recovery();
                Console.WriteLine("WebView2: "+Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString());
                await InventoryTests.CheckPages(new System.Windows.Interop.WindowInteropHelper(screen.Window).EnsureHandle(),args[0]);
                var notes=new List<string>();
                var upgrade=new Prefs();
                var oldGames=new[]{"mock-owned","mock-free","mock-alt","mock-region-late","mock-age"}.Select(StoreWindow.MockGame).ToList();
                foreach(var g in oldGames)upgrade.State[g.Key]="manual";
                upgrade.ImportReviews();
                using(var silent=new StoreWindow(upgrade,(g,c,m)=>upgrade.Remember(g,c,m,DateTimeOffset.UtcNow),delegate{})){
                    var handle=silent.Handle;silent.PerformLayout();
                    await silent.Init(Path.Combine(args[0],"SilentTest"));
                    silent.MockStore();
                    await silent.UpgradeBatch(upgrade.UpgradePlan(oldGames));
                    Assert(!silent.Visible && silent.attempts==0 && silent.mockGets==0 && silent.wrongButtons==0,"no silent interaction");
                    Assert(upgrade.Lookup(oldGames[0])=="owned" && upgrade.Lookup(oldGames[1])=="available" &&
                        upgrade.Lookup(oldGames[2])=="owned","hidden reader and same-slug language fallback");
                    Assert(upgrade.Lookup(oldGames[3])=="region","late region text must not interrupt hidden review");
                    Assert(!silent.Completed && !silent.IsWaiting && upgrade.UpgradePlan(oldGames).SequenceEqual(oldGames.Skip(4)),"verification stops without consuming record");
                    Console.WriteLine("Silent upgrade: owned, available, alternate language and interruption passed. Zero orders.");
                    silent.Close();
                }
                using(var first=new StoreWindow(prefs,delegate{},delegate{})){
                    first.ShowInTaskbar=false;first.Opacity=0;first.Show();
                    await first.Init(Path.Combine(args[0],"IsolatedTestProfile"));
                    Assert(first.Ready,"first login window");
                    first.MockStore();
                    first.Browse("https://www.epicgames.com/id/login",false);
                    await Task.Delay(2100);Assert(first.resumed,"simulated login page");first.Close();
                }
                Boot.Prepare();
                Console.WriteLine("First login closed. Re-opening the same profile for orders.");
                var details=new List<string>();
                using(var store=new StoreWindow(prefs,(g,c,m)=>{notes.Add(c);details.Add(m);},delegate{})){
                    store.ShowInTaskbar=false;store.Opacity=0;store.Show();
                    var init=store.Init(Path.Combine(args[0],"IsolatedTestProfile"));
                    if(await Task.WhenAny(init,Task.Delay(18000))!=init)throw new TimeoutException("WebView2 initialization");
                    await init;
                    Assert(store.Ready,"webview ready");
                    Console.WriteLine("WebView2 controller initialized.");
                    await store.TestOfferPages();
                    store.MockStore();
                    prefs.ClearHistory();
                    prefs.State["free:mock-free"]="manual";
                    prefs.State["free:mock-owned"]="client";
                    prefs.State["free:mock-region-title"]="manual";
                    prefs.State["free:mock-client-none"]="pending";
                    prefs.ImportReviews();
                    await store.Run(new[]{"mock-free","mock-owned","mock-region-title","mock-client-none"}.Select(StoreWindow.MockGame).ToList(),false);
                    Console.WriteLine("Migration queue: "+String.Join(",",notes)+"; orders="+store.attempts+"; clicks on client offer="+store.mockGets);
                    Assert(store.Completed && notes.SequenceEqual(new[]{"available","owned","region","pending"}) &&
                        store.attempts==0 && store.mockGets==0 && store.wrongButtons==0,"migration must never acquire");
                    prefs.ClearHistory();notes.Clear();details.Clear();
                    await store.ReviewBatch(new[]{"mock-client-none","mock-owned"}.Select(StoreWindow.MockGame).ToList());
                    Assert(store.Completed && notes.SequenceEqual(new[]{"owned"}) && store.attempts==0 && store.mockGets==0,"review batch never clicks");
                    Console.WriteLine("Read-only batch verified ownership with zero clicks and zero orders.");
                    notes.Clear();details.Clear();
                    var pair=new[]{"mock-pair-a","mock-pair-b"}.Select(StoreWindow.MockGame).ToList();
                    foreach(var g in pair)g.Title=g.Slug;
                    await store.Run(pair,false);
                    Assert(store.Completed && store.attempts==2 && notes.SequenceEqual(new[]{"pending","success","pending","success"}),"two independent single-item orders");
                    Console.WriteLine("Independent 2-game queue: each game submitted once and verified separately.");
                    notes.Clear();details.Clear();store.attempts=0;
                    var clientSlugs=new[]{"mock-client-owned","mock-client-file","mock-client-none","mock-client-late","mock-client-frame","mock-owned","mock-client-header"};
                    var clientQueue=store.Run(clientSlugs.Select(StoreWindow.MockGame).ToList(),false);
                    if(await Task.WhenAny(clientQueue,Task.Delay(63000))!=clientQueue){
                        store.Abort();throw new Exception("Timeout in launcher queue after "+String.Join(" / ",details));
                    }
                    await clientQueue;
                    Console.WriteLine("Claim-only queue: "+String.Join(" / ",details));
                    Assert(store.Completed && store.mockGets==3 && store.wrongButtons==0 && store.attempts==1 &&
                        notes.SequenceEqual(new[]{"owned","client","client","owned","client","owned","pending","success"}),"client dialog must never imply ownership or cause a second click");
                    var receipt=await store.CheckFlow("mock-client-receipt",notes);
                    Assert(receipt=="pending,success;1" && store.wrongButtons==0,"launcher prompt after order: read-only recheck");
                    Console.WriteLine("After checkout: verified ownership, no client action. "+receipt);
                    notes.Clear();details.Clear();store.attempts=0;
                    var conflict=store.Run(new[]{"mock-client-auth","mock-free"}.Select(StoreWindow.MockGame).ToList(),false);
                    for(int i=0;i<35 && !store.IsWaiting && !conflict.IsCompleted;i++)await Task.Delay(200);
                    Assert(store.IsWaiting && notes.Count==0 && store.attempts==0 && store.wrongButtons==0,"verification overrides launcher prompt");
                    store.Abort();await conflict;
                    Console.WriteLine("Launcher + verification: paused. No launcher choices clicked.");
                    notes.Clear();details.Clear();store.attempts=0;
                    var restrictions=new[]{"mock-region-title","mock-region-modal","mock-region-plain","mock-region-redirect","mock-region-after","mock-region-order","mock-region-late","mock-owned","mock-region-hidden"};
                    var check=store.Run(restrictions.Select(StoreWindow.MockGame).ToList(),false);
                    if(await Task.WhenAny(check,Task.Delay(56000))!=check){
                        store.Abort();throw new Exception("Timeout in region queue after "+String.Join(" / ",details));
                    }
                    await check;
                    Console.WriteLine("Region queue: "+String.Join(" / ",details));
                    Assert(store.Completed && notes.SequenceEqual(Enumerable.Repeat("region",7).Concat(new[]{"owned","pending","success"})) &&
                        details.Take(7).All(t=>t.Contains("地区或平台不可用")) && details[4].Contains("未下单") &&
                        details[5].Contains("未下单") && store.attempts==1,"skip region blocks and continue without duplicate order");
                    Console.WriteLine("Seven consecutive region notices skipped, then owned and zero-order flows completed.");
                    notes.Clear();details.Clear();store.attempts=0;
                    var auth=store.Run(new[]{"mock-region-auth","mock-free"}.Select(StoreWindow.MockGame).ToList(),false);
                    for(int i=0;i<35 && !store.IsWaiting && !auth.IsCompleted;i++)await Task.Delay(200);
                    Assert(store.IsWaiting && notes.Count==0 && store.attempts==0,"verification takes priority over region");
                    store.Abort();await auth;
                    var result1=await store.CheckFlow("mock-free",notes);
                    Console.WriteLine("Offline zero-order flow: "+result1);Assert(result1=="pending,success;1","frame receives exactly one submit");
                    var result2=await store.CheckFlow("mock-paid",notes);
                    Console.WriteLine("Offline non-zero flow: "+result2);Assert(result2=="manual;0","non-zero guard");
                    var result3=await store.CheckFlow("mock-owned",notes);
                    Console.WriteLine("Offline already-owned flow: "+result3);Assert(result3=="owned;0","owned skip");
                    var result4=await store.CheckFlow("mock-resume",notes);
                    Console.WriteLine("Offline login pause/resume: "+result4);Assert(result4=="pending,success;1","resume");
                    var result5=await store.CheckFlow("mock-closed",notes);
                    Console.WriteLine("Offline checkout closed: "+result5);Assert(result5=="pending,success;1","closed overlay");
                    notes.Clear();
                    var recheck=new Game{Slug="mock-owned",Title="Mock Puzzle",Key="mock-owned"};
                    await store.Review(recheck);
                    Assert(notes.SequenceEqual(new[]{"owned"}) && store.attempts==1,"review does not submit");
                    Console.WriteLine("Offline pending-order review: no new submit");
                    notes.Clear();store.attempts=0;
                    var batch=new List<Game>();
                    foreach(string slug in new[]{"mock-blocked","mock-owned","mock-free"}){
                        batch.Add(new Game{Title="Mock Puzzle",Slug=slug,Key="free:"+slug,Permanent=true,FromBrowse=true,
                            Active=true,Eligible=true,Start=DateTimeOffset.MinValue,End=DateTimeOffset.MaxValue});
                    }
                    await store.Run(batch,false);
                    Assert(store.Completed && notes.SequenceEqual(new[]{"manual","owned","pending","success"}) &&
                         store.attempts==1,"long-term batch skip/own/claim");
                    Console.WriteLine("Free-to-play queue: unsupported skipped, already owned skipped, one zero order confirmed.");
                    foreach(string episode in new[]{"3-out-of-10-ep-1","3-out-of-10-ep-2","3-out-of-10-ep-5"}){
                        var flow=await store.CheckFlow(episode,notes);
                        Assert(flow=="pending,success;1" && store.wrongButtons==0,"single episode without soundtrack or bundle");
                        Console.WriteLine("Mock multi-offer product "+episode+": "+flow);
                    }
                    store.ShortWaits();
                    notes.Clear();details.Clear();store.attempts=0;
                    await store.Run(new[]{"mock-multiple","mock-noprice","mock-owned","mock-free"}.Select(StoreWindow.MockGame).ToList(),false);
                    Assert(store.Completed && notes.SequenceEqual(new[]{"manual","manual","owned","pending","success"}) &&
                        details[0].Contains("多个商品按钮") && details[1].Contains("未确认本体免费") && store.attempts==1,"only pre-click product timeouts are skipped");
                    Console.WriteLine("Product timeouts: ambiguous and missing price skipped, next two games completed.");
                    foreach(string item in new[]{"mock-noorder","mock-nocta"}){
                        notes.Clear();details.Clear();store.attempts=0;
                        var flow=store.Run(new[]{item,"mock-owned"}.Select(StoreWindow.MockGame).ToList(),false);
                        if(item=="mock-noorder"){
                            if(await Task.WhenAny(flow,Task.Delay(25000))!=flow)throw new Exception("unresolved Get hangs");
                            await flow;
                            Assert(store.Completed && notes.SequenceEqual(new[]{"client","owned"}) && store.attempts==0,"stable product with no checkout continues without ordering");
                            Console.WriteLine("Unresponsive Get: only checked ownership, continued automatically.");
                            continue;
                        }
                        for(int i=0;i<55 && !store.IsWaiting && !flow.IsCompleted;i++)await Task.Delay(200);
                        Assert(store.IsWaiting && notes.SequenceEqual(new[]{"manual"}) && store.attempts==0 &&
                          details[0].Contains(item=="mock-noorder"?"尚未识别到结算页":"没有显示下单按钮"),"unresolved checkout requires review");
                        store.ResumeMock();
                        await flow;
                        Assert(item=="mock-noorder"?store.Completed && notes.Last()=="owned":!store.Completed && notes.Count==1,"never leave visible checkout");
                        Console.WriteLine("Post-Get timeout "+item+": required user review, no automatic order.");
                    }
                    notes.Clear();details.Clear();store.attempts=0;
                    await store.Run(new[]{"mock-limit","mock-free"}.Select(StoreWindow.MockGame).ToList(),false);
                    Assert(!store.Completed && notes.Count==1 && details[0].Contains("受限") && store.attempts==0,"limit stops queue");
                    notes.Clear();
                    var ageFlow=store.Run(new[]{"mock-age","mock-free"}.Select(StoreWindow.MockGame).ToList(),false);
                    for(int i=0;i<32 && !store.IsWaiting && !ageFlow.IsCompleted;i++)await Task.Delay(200);
                    Assert(store.IsWaiting && notes.Count==0 && store.attempts==0,"age gate requires user");
                    store.Abort();await ageFlow;
                    Console.WriteLine("Rate limit and age check: no order, no advancing to next item.");
                    store.Close();
                }
                Console.WriteLine("Offline integration checks passed.");
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            app.Shutdown();
        }));
        app.Run();return result;
    }
    static void Render(Dashboard dashboard,string path,string name,int w,int h){
        var root=(FrameworkElement)dashboard.Window.Content;
        root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();using(var d=bg.RenderOpen()){d.DrawRectangle(dashboard.Window.Background,null,new Rect(0,0,w,h));}
        bmp.Render(bg);bmp.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var s=File.Create(Path.Combine(path,name+".png")))png.Save(s);
    }
}
}
