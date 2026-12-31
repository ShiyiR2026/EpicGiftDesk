using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace EpicGift {
// Test-only. Exercise the embedded detector against Chromium's real DOM, visibility
// and innerText rules. The pages are synthetic and all requests stay in memory.
internal sealed partial class StoreWindow {
    const string OfferButton="<button data-testid='purchase-cta-button' ";
    const string OfferOwned=OfferButton+"disabled>In Library</button>";
    const string OfferGet=OfferButton+">Get</button>";
    const string OfferPrimary="<aside><div>Base Game</div><div>May include in-app purchases</div><div>Free</div>";
    const string OfferExtras="<article><div>Add-On</div><a href='/p/mock35-soundtrack'>Soundtrack</a>"+
        "<div>$4.99</div>"+OfferButton+">Add to Cart</button></article>";
    const string OfferPrompt="<div role='dialog'><h2>您是否已安装 Epic 游戏启动器？</h2>"+
        "<button>我已安装</button><button>下载 Epic 游戏启动器</button></div>";

    static string OfferEdition(string button,string label){
        return "<section><h2>@NAME Editions</h2><ul><li><article><a href='/p/@SLUG'>@NAME</a>"+
            label+"<div>Free</div>"+button+"</article></li></ul></section>";
    }

    async Task OpenOfferFixture(string url){
        var done=new TaskCompletionSource<bool>();
        EventHandler<CoreWebView2NavigationCompletedEventArgs> finished=(s,e)=>{
            if(web.Source==url)done.TrySetResult(e.IsSuccess);
        };
        web.NavigationCompleted+=finished;
        try{
            web.Navigate(url);
            if(await Task.WhenAny(done.Task,Task.Delay(8000))!=done.Task || !await done.Task)
                throw new Exception("Offer test navigation failed: "+url);
        }finally{web.NavigationCompleted-=finished;}
    }

    internal async Task TestOfferPages(){
        foreach(var target in new[]{"/dl/setup.appx","/dl/setup.appxbundle","/dl/setup.msixbundle","/%64ownload"})
            if(!ClientTarget("https://store.epicgames.com"+target))throw new Exception("Installer route was not blocked");
        foreach(var target in new[]{"/id/logout","/zh-CN/sign-out","/id/switch-account","/id/logout?redirect=/store"})
            if(!AccountExit("https://www.epicgames.com"+target))throw new Exception("Account exit was not detected");
        foreach(var target in new[]{"/p/logout","/id/login","/id/login?next=logout","/p/signout"})
            if(AccountExit("https://store.epicgames.com"+target))throw new Exception("Unrelated path misclassified as logout");
        Console.WriteLine("Account navigation and installer routes: 12 checks passed.");
        string path="",html="";
        int index=0,served=0,unexpected=0;
        // Init() already registered a wildcard filter. Do not remove it or modify
        // the application's download and external protocol guards.
        EventHandler<CoreWebView2WebResourceRequestedEventArgs> respond=(s,e)=>{
            if(e.Response!=null)return;
            string current=new Uri(e.Request.Uri).AbsolutePath;
            bool match=current==path && e.ResourceContext==CoreWebView2WebResourceContext.Document;
            if(match)served++;
            else if(current!="/favicon.ico")unexpected++;
            var bytes=Data.Utf8.GetBytes(match?html:"");
            e.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(bytes),
                match?200:404,match?"OK":"Not Found","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        web.WebResourceRequested+=respond;
        try{
            Func<string,string,string,Task> check=async (name,body,expected)=>{
                string slug="mock35-offer-"+(++index);
                path="/p/"+slug;
                html="<!doctype html><meta charset='utf-8'><main><h1>"+System.Net.WebUtility.HtmlEncode(name)+"</h1>"+
                    body.Replace("@SLUG",slug).Replace("@NAME",System.Net.WebUtility.HtmlEncode(name))+"</main>"+
                    "<script>window.hits=[];document.addEventListener('click',e=>{e.preventDefault();"+
                    "hits.push(e.target.id || 'unexpected')},true);</script>";
                await OpenOfferFixture("https://store.epicgames.com"+path);
                long end=Data.Millis(DateTimeOffset.UtcNow.AddMinutes(5));
                var titles=new[]{name};
                string seen=Result(await web.ExecuteScriptAsync(Script(product,new{slug,titles,click=false,diagnose=true,endMs=end})));
                string read=Result(await web.ExecuteScriptAsync(Script(product,new{slug,titles,click=false,checkOnly=true,behindPrompt=true,endMs=end})));
                string before=await web.ExecuteScriptAsync("JSON.stringify(window.hits)");
                string action=Result(await web.ExecuteScriptAsync(Script(product,new{slug,titles,click=true,diagnose=true,endMs=end})));
                string after=await web.ExecuteScriptAsync("JSON.stringify(window.hits)");
                bool ok=expected=="BLOCK"
                    ? (seen=="EXTRA" || seen.StartsWith("WAIT") || seen=="PAID") && action==seen
                    : seen==expected && action==(expected=="READY"?"GET":expected);
                if(!ok || (read=="OWNED")!=(expected=="OWNED" || expected=="LAUNCHER") ||
                    Result(before)!="[]" || Result(after)!=(expected=="READY"?"[\"base-get\"]":"[]"))
                    throw new Exception("Offer fixture "+index+" "+name+" expected="+expected+" probe="+seen+
                        " read="+read+" action="+action+" clicks="+before+" -> "+after);
            };
            string owned=OfferPrimary+OfferOwned+"</aside>";
            string duplicate=OfferEdition(OfferOwned,"");
            string ready=OfferPrimary+OfferButton+"id='base-get'>Get</button></aside>";
            await check("Pinball FX Midnight",owned+duplicate+
                "<article><a href='/p/mock35-pack'>Death Save Bundle</a><div>CN¥31.00</div>"+
                OfferButton+">Add to Cart</button></article>"+OfferExtras,"OWNED");
            await check("Poppy Playtime",OfferEdition(OfferOwned,"<div>Base Game</div>")+owned+OfferExtras,"OWNED");
            await check("SOF: Enemy from the future",owned+
                OfferEdition("<button disabled>In Library</button>","")+OfferExtras,"OWNED");
            await check("Wildgate",owned+duplicate+"<article><a href='/p/mock35-deluxe'>Deluxe</a>"+
                "<div>Edition</div>"+OfferOwned+"</article>","OWNED");
            await check("Shardbound",owned.Replace("<div>Free</div>","<a href='#early'>Early Access</a><div>Free</div>")+
                duplicate+OfferExtras,"OWNED");
            await check("Sphere Guider",owned+duplicate+OfferPrompt,"LAUNCHER");
            await check("The Sims™ 4",ready+OfferExtras+"<article><div>Bundle</div><div>Free</div>"+
                OfferGet+"</article>","READY");
            await check("Single Free Game",ready,"READY");
            await check("External link",OfferPrimary+"<a data-testid='purchase-cta-button' href='https://example.invalid/get'>Get</a></aside>","CLIENT_ONLY");
            await check("Installer form",OfferPrimary+"<form action='/dl/setup.msixbundle'>"+OfferGet+"</form></aside>","CLIENT_ONLY");
            await check("Auto billing",OfferPrimary+"<div>Renews automatically</div>"+OfferGet+"</aside>","BLOCK");
            await check("Two Editions",ready+OfferPrimary+OfferGet+"</aside>","BLOCK");
            await check("Unidentified Control",ready+"<div>"+OfferGet+"</div>","BLOCK");
            await check("Conflicting Controls",owned+OfferPrimary+OfferGet+"</aside>","BLOCK");
            await check("Owned Add-on Only","<article><div>DLC</div>"+OfferOwned+"</article>","BLOCK");
            await check("Paid Base Game","<aside><div>Base Game</div><div>CN¥39.99</div>"+OfferButton+
                ">Buy Now</button></aside><article><div>Add-On</div>"+OfferOwned+"</article>","BLOCK");
            await check("Other Product","<aside><a href='/p/mock35-wrong'>Other</a><div>Base Game</div>"+
                "<div>Free</div>"+OfferOwned+"</aside>","BLOCK");
            if(served!=index || unexpected!=0)throw new Exception("Offer page interception mismatch");
            await OpenOfferFixture("about:blank");
            Console.WriteLine("Offline WebView2 multi-offer pages: "+index+" passed, zero unintended clicks.");
        }finally{web.WebResourceRequested-=respond;}
    }
}
}
