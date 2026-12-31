using System;
using System.IO;
using System.Linq;
using System.Threading;
namespace EpicGift {
internal static class HtmlShelfTests {
    static int checks;
    static void Check(bool ok,string reason){
        if(!ok)throw new Exception("HTML listing: "+reason);
        checks++;
    }
    static void Reject(string fragment,bool deals=false){
        try{HtmlShelf.Parse(fragment,deals,0);}catch(InvalidDataException){checks++;return;}
        throw new Exception("HTML unexpectedly accepted: "+fragment);
    }
    static string Card(string slug,string title,string price="Free"){
        return "<li><a href='/en-US/p/"+slug+"'><span>"+title+"</span></a><div>Base Game</div><h2>"+title+"</h2><span>"+price+"</span></li>";
    }
    static string Page(bool deals,int start){
        return "<a href=\""+ShelfView.Address(deals,start).Replace("&","&amp;")+"\">Next</a>";
    }
    public static void Run(){
        checks=0;
        var a=Card("alpha","Alpha &amp; Co");
        var b="<article><a href='/p/bravo'><img src='https://cdn1.epicgames.com/offer/cover.jpg'><span>Base Game</span><div>Bravo</div><span>First Run</span><span>-100%</span><s>$19.99</s>*<strong>Free</strong></a></article>";
        var paid=Card("paid","Paid","-90% <s>$9.99</s> $0.99");
        var p=HtmlShelf.Parse(a+b+a+Page(false,40),false,0);
        Check(p.Count==2 && p.More,"dedupe");
        Check(p.Items.First().Title=="Alpha & Co" && p.Items.First().Slug=="alpha","entities");
        Check(p.Items[1].Title=="Bravo" && p.Items[1].Discount,"discount");
        Check(p.Items[1].Image=="https://cdn1.epicgames.com/offer/cover.jpg","cover");
        var origin=new Uri(ShelfView.Address(false,40));
        var localized=new Uri("/en-US"+origin.PathAndQuery,UriKind.Relative);
        Check(HtmlShelf.Redirect(origin,localized,false,40).AbsolutePath=="/en-US/browse","official locale redirect");
        var reordered=new Uri("https://store.epicgames.com/zh-CN/browse?"+String.Join("&",origin.Query.Substring(1).Split('&').Reverse()));
        Check(HtmlShelf.Redirect(origin,reordered,false,40)==reordered,"canonical parameter order");
        try{HtmlShelf.Redirect(new Uri(origin.AbsoluteUri.Replace("store.epicgames.com","other.invalid")),reordered,false,40);
            throw new Exception("Foreign source accepted");}catch(InvalidDataException){checks++;}
        foreach(var target in new[]{origin.AbsoluteUri.Replace("store.epicgames.com","other.invalid"),
           origin.AbsoluteUri.Replace("/browse","/id/login"),origin.AbsoluteUri.Replace("start=40","start=0"),
           reordered.AbsoluteUri+"&tag=other",reordered.AbsoluteUri+"&start=40",reordered.AbsoluteUri+"#other",
           reordered.AbsoluteUri.Replace("lang=en-US","lang=zh-CN"),reordered.AbsoluteUri.Replace("count=40","count=80"),
           origin.AbsoluteUri.Replace("tierFree","tierDiscouted"),origin.AbsoluteUri.Replace("https:","http:"),origin.AbsoluteUri}){
            try{HtmlShelf.Redirect(origin,new Uri(target),false,40);throw new Exception("Invalid redirect accepted");}
            catch(InvalidDataException){checks++;}
        }
        var d=HtmlShelf.Parse(b+paid+Page(true,40),true,0);
        Check(!d.More && d.Items.Count==1 && d.Items[0].Slug=="bravo","ascending current price");
        Check(HtmlShelf.Parse(paid,true,0).Items.Count==0,"first paid card");
        Check(HtmlShelf.Parse(a,false,0).More,"short unknown page");
        Check(!HtmlShelf.Parse(a,false,680).More,"terminal short page without pager");
        Check(!HtmlShelf.Parse(a+Page(false,720).Replace("start=720","start=720&amp;tag=extra"),false,680).More,"unexpected filter");
        Check(HtmlShelf.Parse(a+Page(false,720),false,680).More,"short page with explicit next");
        Check(HtmlShelf.Parse(a+Page(false,40),false,80).More==false,"terminal page with previous link");
        Check(!HtmlShelf.Parse(a+Page(false,40)+Page(true,120),false,80).More,"wrong filter");
        Check(HtmlShelf.Parse(a+Page(false,40)+Page(false,120),false,80).More,"valid pagination");
        var many=String.Join("",Enumerable.Range(0,39).Select(n=>Card("game-"+n,"Title "+n)));
        Check(HtmlShelf.Parse(many+Page(false,40),false,0).Items.Count==39,"39 cards");
        Check(HtmlShelf.Parse(many+Page(false,40),false,0).More,"continue pages");
        Check(HtmlShelf.Parse(many,false,40).More,"near-full page without pager");
        string prefix="<li><a href='/zh-CN/p/river'><h3>River</h3></a><div>基础游戏</div>";
        string sale="<span aria-label='免费，原价为 ¥98.00，-100%。优惠截止于2027/1/1 GMT+8 00:00。'></span>";
        var cn=HtmlShelf.Parse(prefix+"<span>免费</span></li>",false,0).Items.Single();
        Check(cn.Title=="River" && cn.Lang=="zh-CN" && !cn.Discount,"Chinese linked title before price");
        cn=HtmlShelf.Parse(prefix+sale+"</li>",true,0).Items.Single();
        Check(cn.Title=="River" && cn.Discount && cn.EndUtc.StartsWith("2026-12-31T16:00:00"),"accessible timed offer");
        Reject(prefix+"</li>");
        Reject(prefix+sale.Replace("-100%","-10%")+"</li>",true);
        Reject(prefix+sale.Replace("2027/1/1","2027/2/30")+"</li>",true);
        Reject(prefix+sale.Replace("<span ","<span hidden ")+"</li>",true);
        Reject(prefix+sale+"<span>¥9.99</span></li>",true);
        Reject(prefix+sale+"<a href='/p/unrelated'>Other</a></li>",true);
        Check(HtmlShelf.Parse("<li><a href='/p/xyz'>Base Game Echo Free</a></li>",false,0).Items[0].Title=="Echo","inline offer");
        Check(HtmlShelf.Parse("<li><a href='/p/xyz'>Base Game Echo-100%€9.95*Free VAT Incl.</a></li>",true,0).Items[0].Title=="Echo","localized VAT");
        Check(HtmlShelf.Parse("<li><a href='/p/xyz' aria-label='Echo'></a><div>Base Game Echo</div><div>Now On Epic</div>Free</li>",false,0).Items[0].Title=="Echo","separate title");
        Check(HtmlShelf.Parse("<li><a href='/p/xyz' aria-label='Free Runner'></a><div>Base Game Free Runner</div>Free</li>",false,0).Items[0].Title=="Free Runner","free in name");
        string trapped="<script type='application/json'>"+b+"</script><style>li:after{content:'Free'}</style><!--"+a+"--><template>"+b+"</template>";
        Check(HtmlShelf.Parse(trapped+a,false,0).Items.Count==1,"ignore inert markup");
        Check(HtmlShelf.Parse("<ul hidden>"+b+"</ul>"+a,false,0).Items.Count==1,"ignore hidden parent");
        Check(HtmlShelf.Parse("<ul style='DISPLAY: none !important;'>"+b+"</ul>"+a,false,0).Items.Count==1,"inline CSS");
        Check(HtmlShelf.Parse("<li><a href='/p/one'>One</a><a href='/p/two'>Two</a>Base Game One Free</li>"+a,false,0).Items.Count==1,"ambiguous card");
        foreach(var name in new[]{"Alpha Demo","Alpha DLC","Alpha Trial","Alpha Playtest","Alpha Free Weekend","Alpha Subscription","Beta 试玩"}){
            Check(HtmlShelf.Parse(a+Card("nope",name),false,0).Items.Count==1,"excluded "+name);
        }
        Reject("<html><title>Checking your browser</title></html>");
        Reject(a,true);
        Reject(trapped);
        Reject(a.Replace("href='/","href='https://other.invalid/"));
        Reject(a.Replace("href='/","href='http://store.epicgames.com/"));
        Reject(a.Replace("href='/","href='https://store.epicgames.com@unrelated.invalid/"));
        Reject(a.Replace("Base Game","Add-on"));
        Reject(a.Replace("<span>Free</span>","<span aria-hidden='true'>Free</span>"));
        Reject(a.Replace("<span>Free</span>","<span style='visibility:hidden'>Free</span>"));
        Reject(a.Replace("<span>Free</span>","<del>$2.00</del><span>Free</span>"));
        Reject(Card("bad","Break Free","$1.00"));
        Reject(Card("bad","Break Free",""));
        Reject(Card("bad","Break Free","-50% Free"));
        Reject(Card("bad","Bad","-100% <s>$19.99</s> $1.00 Free"));
        try{HtmlShelf.Parse(a,false,12);throw new Exception("Invalid offset");}catch(ArgumentOutOfRangeException){checks++;}
        try{HtmlShelf.Read(false,0,new CancellationToken(true)).GetAwaiter().GetResult();throw new Exception("Cancellation");}catch(OperationCanceledException){checks++;}
        Console.WriteLine("HTML storefront fixtures: "+checks+" checks passed");
    }
}
}
