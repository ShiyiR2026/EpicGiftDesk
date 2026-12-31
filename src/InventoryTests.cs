using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace EpicGift {
// Only in the test executable. Public browsing and checkout use separate, temporary profiles.
internal sealed partial class ShelfView {
    public void UseFixture(){
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(sender,e)=>{
            var u=new Uri(e.Request.Uri);
            string html="";
            if(u.AbsolutePath=="/browse"){
                bool deals=u.Query.Contains("tierDiscouted"), next=u.Query.Contains("start=40");
                var rows=Data.Json.Deserialize<BrowseItem[]>(File.ReadAllText("verified.json",Data.Utf8));
                var items=deals?rows.Where(x=>x.Discount):
                          next?rows.Where(x=>!x.Discount).Skip(5):rows.Where(x=>!x.Discount).Take(5);
                html="<!doctype html><meta charset=utf-8><main><ul>";
                foreach(var x in items){
                    var safe=System.Net.WebUtility.HtmlEncode(x.Title);
                    html+="<li><a href='/p/"+x.Slug+"'>"+safe+"</a><div>Base Game "+safe+"</div><div>"+
                       (x.Discount?"-100%<s>$19.99</s>*":"")+"<span>Free</span></div></li>";
                }
                html+="<li><a href='/p/demo'>Test Demo</a><div>Demo</div><span>Free</span></li>";
                if(deals)html+="<li><a href='/p/fee'>Paid</a><div>Base Game Paid</div><div>-90%<s>$0.99</s>$0.09</div></li>";
                html+="</ul>";
                if(!deals)html+="<a href='"+Address(false,next?0:40)+"'>Page</a>";
                html+="</main>";
            }
            e.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Data.Utf8.GetBytes(html)),200,"OK",
                 "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
    }
}
internal static class InventoryTests {
    static int count;
    static void Check(bool ok,string why){if(!ok)throw new Exception("Inventory test: "+why);count++;}
    public static Feed CheckMerge(Feed weekly){
        var data=Data.Json.Deserialize<BrowseItem[]>(File.ReadAllText("verified.json",Data.Utf8));
        var fixtureTime=Inventory.Snapshot.AddMinutes(1);
        var inv=new Inventory("CN");
        inv.MergeWeekly(weekly);
        inv.AddPage(data,false,fixtureTime);
        inv.AddPage(data,false,fixtureTime);
        var f=inv.Publish(null);
        f.Online=true;f.Region="MIXED";
        var games=f.Games;
        Check(games.Count(x=>x.Active && !x.Permanent)==7,"seven deals");
        Check(games.Count(x=>x.Permanent)==7,"free-to-play");
        Check(games.Count(x=>!x.Active)==1,"upcoming");
        Check(games.Count(x=>x.Slug=="another-crabs-treasure-643c46")==1,"duplicate removed");
        Check(games.Count(x=>x.FromBrowse && !x.Permanent)==6,"non-weekly");
        Check(games.Count(x=>x.Active && !x.FromBrowse)==1,"weekly retained");
        Check(games.All(x=>!x.Permanent || x.End==DateTimeOffset.MaxValue),"no fake permanent deadlines");
        var expired=new Inventory("CN");expired.AddPage(data,false,fixtureTime.AddDays(16));
        Check(expired.Publish(null).Games.Count==7,"all dated giveaways expire");
        var offline=new Inventory("CN");offline.AddPage(data,true,fixtureTime);
        Check(!offline.Publish(null).Games.Any(x=>x.Live),"offline cannot submit");
        var trials=new[]{new BrowseItem{Title="Free Weekend",Slug="trial"},new BrowseItem{Title="试玩版",Slug="demo"},
            new BrowseItem{Title="Path",Slug="https://example.org"},new BrowseItem{Title="Expired",Slug="ended",Discount=true,EndUtc="invalid"}};
        inv.AddPage(trials,false,fixtureTime);Check(inv.Publish(null).Games.Count==15,"unusable offers excluded");
        var p=new Prefs();
        foreach(var game in games.Where(g=>g.Active && g.End<DateTimeOffset.UtcNow.AddSeconds(30)))
            game.End=DateTimeOffset.UtcNow.AddHours(8);
        Check(Inventory.Select(games,0,"",false,p).Count==14,"all active");
        Check(Inventory.Select(games,1,"",false,p).Count==7,"deals tab");
        Check(Inventory.Select(games,2,"",false,p).Count==7,"permanent tab");
        Check(Inventory.Select(games,2,"genShIn",false,p).Count==1,"search");
        Check(Inventory.Scheduled(games,p).Count==0,"both off");
        p.WatchFree=true;
        Check(Inventory.Scheduled(games,p).Count==7,"only free");
        p.Watch=true;Check(Inventory.Scheduled(games,p).Count==14,"both on");
        p.State["deal:bunnyhop-a179fb"]="pending";p.State["free:fortnite"]="owned";
        Check(Inventory.Scheduled(games,p).Count==12,"no repeats");
        p.WatchFree=false;
        Check(Inventory.Scheduled(games,p).Count==6,"only deals");
        Check(Inventory.Select(games,2,"",true,p).Count==6,"pending filter");
        Check(!Inventory.Scheduled(games,p).Any(x=>!x.Active),"not upcoming");
        Console.WriteLine("Inventory merge, classification, search, scheduling: "+count+" passed");
        return f;
    }
    public static async Task CheckPages(IntPtr h,string temp){
        using(var reader=new ShelfView(h,Path.Combine(temp,"TestShelf"))){
            await reader.Init();reader.UseFixture();
            var stop=CancellationToken.None;
            var sales=await reader.Read(true,0,stop);
            Check(!sales.More && sales.Items.Count==7 && sales.Items.All(x=>x.Discount),"all 7 from normal web checkout listing");
            var first=await reader.Read(false,0,stop);Check(first.More && first.Items.Count==5,"first page");
            var list=new List<BrowseItem>();
            bool complete=await Inventory.Pages(false,first,x=>reader.Read(false,x,stop),(page,n)=>list.AddRange(page.Items),stop);
            Check(complete && list.Count==7 && list.All(x=>!x.Discount),"2 pages");
            Check(!await Inventory.Pages(false,first,x=>Task.FromResult(first),(page,n)=>{},stop),"repeat page rejected");
            Console.WriteLine("WebView2 catalog: 7 full-discount, 7 permanent across 2 pages, repeated page rejected.");
        }
    }
}
}
