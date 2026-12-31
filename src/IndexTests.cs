using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Controls;
namespace EpicGift {
internal static class IndexTests {
    static int count;
    static void Check(bool b,string key){if(!b)throw new Exception("Index: "+key);count++;}
    public static Feed Fixture(){
        foreach(var returnUrl in new[]{"https://store.epicgames.com/auth/login","https://www.epicgames.com/id/api/login","https://store.epicgames.com/auth/callback"}){
            var address=new Uri(returnUrl);
            Check(ShelfView.CatalogRoute(address,true) && !ShelfView.CatalogRoute(address,false),"public check is never a catalog document");
        }
        foreach(var invalid in new[]{"http://store.epicgames.com/browse","https://unrelated.invalid/auth/login","https://www.epicgames.com/account","https://store.epicgames.com/purchase","https://store.epicgames.com/download","https://store.epicgames.com/auth/logout","https://store.epicgames.com:8800/browse","https://store.epicgames.com@unrelated.invalid/browse","https://store.epicgames.com/p/fixture","https://www.epicgames.com/id/api/login/password"}){
            Check(!ShelfView.CatalogRoute(new Uri(invalid),true),"deny unexpected catalog route");
        }
        Check(ShelfView.CatalogRoute(new Uri(Catalog.Free),false) && ShelfView.CatalogRoute(new Uri(ShelfView.Address(true,0)),false),"allowed listing URLs");
        var source=Inventory.reference.Values.ToList();
        var clock=Inventory.Snapshot.AddMinutes(1);
        Check(source.Count==681 && source.Select(x=>x.Title).Distinct().Count()==681,"681 unique titles");
        Check(source.All(x=>Catalog.ValidSlug(x.Slug)) && source.Select(x=>x.Slug).Distinct().Count()==681,"681 unique links");
        Check(source.Count(x=>x.Discount)==7,"all seven giveaways");
        Check(source.Count(x=>x.Page==1)==39 && source.Count(x=>x.Page==7)==39 && source.Count(x=>x.Page==18)==3,"short pages");
        var inv=new Inventory("CN");var feed=inv.Preload(clock,false);
        Check(feed.Games.Count==681 && feed.Games.All(g=>g.Indexed),"full view on cold start");
        Check(feed.Games.Count(g=>g.Permanent)==670 && feed.Games.Count(g=>g.Demo)==4,"ordinary and Demo");
        Check(feed.Games.Count(g=>g.Eligible && !g.Demo)==677 && !feed.Games.Any(g=>g.Demo && g.Live),"only eligible candidates");
        Check(feed.Games.All(g=>g.Url.StartsWith("https://store.epicgames.com/p/")),"product links");
        var p=new Prefs();
        Check(Inventory.Select(feed.Games,0,"原神",false,p).Single().Slug=="genshin-impact","local search");
        Check(Inventory.Select(feed.Games,5,"",false,p).Count==4,"demo filter");
        Check(Inventory.Select(feed.Games,2,"",true,p).Count==670,"permanent view");
        Check(Inventory.Select(feed.Games,2,"fortnite",false,p).Count==1,"last public page");
        Check(Inventory.Scheduled(feed.Games,new Prefs{WatchFree=true}).Count==0,"stale shelf cannot initiate scheduled purchases");
        Check(p.Plan(feed.Games.Where(g=>g.Permanent),false).Count==670,"manual recheck still allowed");
        Check(Inventory.Scheduled(feed.Games,new Prefs{Watch=true,WatchFree=true}).All(g=>!g.Demo),"never queue demos");
        var inv2=new Inventory("CN");inv2.Preload(clock,false);
        inv2.AddPage(source.Where(x=>x.Page==1),false,clock);
        var mixed=inv2.Publish(null);
        Check(mixed.Games.Count==681,"partial scan did not erase others");
        Check(mixed.Games.Count(g=>!g.Indexed)==source.Count(x=>x.Page==1 && !x.Title.ToLowerInvariant().Contains("demo")),"live page replaced matching entries");
        var scheduled=Inventory.Scheduled(mixed.Games,new Prefs{Watch=true,WatchFree=true});
        Check(scheduled.Count>0 && scheduled.All(g=>!g.Indexed && !g.ReadOnly && g.Live),"only current online items scheduled");
        Check(inv2.Offline(false).Games.Count==681,"failure after first page");
        var after=new Inventory("CN").Preload(clock.AddDays(14),false);
        Check(after.Games.Count==674,"all seven promotions expire");
        var parsed=new HashSet<string>();
        foreach(var page in source.GroupBy(x=>x.Page)){
            var html="<main><ul>"+String.Join("",page.Select(x=>"<li><a href='/p/"+x.Slug+"'>"+WebUtility.HtmlEncode(x.Title)+
                "</a><div>Base Game</div><h2>"+WebUtility.HtmlEncode(x.Title)+"</h2>"+
                (x.Discount?"<span>-100%</span><s>$19.99</s>":"")+"<span>Free</span></li>"))+"</ul>";
            if(page.Key<18)html+="<a href='"+WebUtility.HtmlEncode(ShelfView.Address(false,page.Key*40))+"'>Next</a>";
            if(page.Key>1)html+="<a href='"+WebUtility.HtmlEncode(ShelfView.Address(false,(page.Key-2)*40))+"'>Previous</a>";
            var result=HtmlShelf.Parse(html+"</main>",false,(page.Key-1)*40);
            foreach(var i in result.Items)parsed.Add(i.Slug);
            Check(result.More==(page.Key<18),"next page "+page.Key);
        }
        Check(parsed.Count==677,"18-page HTML candidate parser, actual "+parsed.Count);
        Console.WriteLine("Real index: "+count+" checks. 681 product URLs, 677 reviewable, 4 demos; 18 pages.");
        return feed;
    }
    public static async Task Recovery(){
        var sample=Inventory.reference.Values.GroupBy(x=>x.Page).OrderBy(x=>x.Key).Select(g=>new BrowsePage{
            Count=g.Count(),Items=g.ToList(),More=g.Key!=1&&g.Key!=7&&g.Key!=18
        }).ToList();
        var valid=new HashSet<string>();
        bool complete=await Inventory.Pages(false,sample[0],i=>Task.FromResult(sample[i/40]),
            (pg,n)=>{foreach(var x in pg.Items)valid.Add(x.Slug);},CancellationToken.None,18);
        Check(complete && valid.Count==681,"short pages did not stop scan");
        int last=0;
        bool full=await Inventory.Pages(false,sample[0],i=>Task.FromResult(i==40?null:sample[17]),
            (pg,n)=>last=n,CancellationToken.None,3);
        Check(!full && last==3,"missing page flagged and traversal resumes");
        Console.WriteLine("Page traversal: 681 reached despite two short pages; missing intermediary detected.");
    }
}
}
