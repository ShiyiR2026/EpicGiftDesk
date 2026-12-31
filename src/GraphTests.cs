using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace EpicGift {
internal static class GraphTests {
    static int checks;
    static void Check(bool ok,string why){
        if(!ok)throw new Exception("Store graph fixture: "+why);
        checks++;
    }
    static void Reject(string raw,bool deals,string why){
        try{GraphFeed.Parse(raw,deals,0);}
        catch(InvalidDataException){checks++;return;}
        throw new Exception("Unexpected catalog acceptance: "+why);
    }
    static string Item(string slug,int list,int price){
        return Data.Json.Serialize(new{title="Game "+slug,offerType="BASE_GAME",productSlug=slug,status="ACTIVE",
            tags=new[]{new{id="9547"}},categories=new[]{new{path="games/edition/base"}},
            keyImages=new[]{new{type="OfferImageWide",url="https://cdn1.epicgames.com/image.jpg"}},
            price=new{totalPrice=new{originalPrice=list,discountPrice=price,voucherDiscount=0}}});
    }
    static string Page(int total,params string[] items){
        return "{\"data\":{\"Catalog\":{\"searchStore\":{\"elements\":["+String.Join(",",items)+
            "],\"paging\":{\"count\":40,\"total\":"+total+"}}}}}";
    }
    public static void Run(){
        checks=0;
        var gift=Item("gift",2900,0);var permanent=Item("free",0,0);var paid=Item("sale",4900,199);
        var f=GraphFeed.Parse(Page(2,permanent,gift),false,0);
        Check(f.Count==2 && !f.More && f.Items.Count==2,"mixed zero-price list");
        Check(!f.Items[0].Discount && f.Items[0].Lang=="zh-CN","permanent game");
        Check(f.Items[1].Discount && f.Items[1].EndUtc==null,"discount, missing end");
        var d=GraphFeed.Parse(Page(2,gift,paid),true,0);
        Check(d.Items.Count==1 && d.Items[0].Slug=="gift" && !d.More,"deals stop at paid");
        Check(GraphFeed.Parse(Page(1,paid),true,0).Items.Count==0,"ordinary sale is not free");
        var many=Enumerable.Range(0,40).Select(i=>Item("gift-"+i,1200,0)).ToArray();
        var shortPage=GraphFeed.Parse(Page(81,many.Take(39).ToArray()),false,0);
        Check(shortPage.More && shortPage.Items.Count==39,"39 cards from a 40-slot shelf allow next offset");
        Reject(Page(81,many.Take(39).ToArray()),true,"short sale page requires a fallback");
        Reject(Page(81,many.Take(39).ToArray()).Replace("\"count\":40","\"count\":39"),false,"mismatched page width");
        Check(GraphFeed.Parse(Page(41,many),true,0).More,"next page");
        many[39]=paid;
        Check(!GraphFeed.Parse(Page(41,many),true,0).More,"no next page past paid");
        Check(!GraphFeed.Parse(Page(41,permanent),false,40).More,"final page");
        var end=DateTimeOffset.UtcNow.AddDays(1).ToString("o",CultureInfo.InvariantCulture);
        var rule=gift.Replace("\"totalPrice\"","\"lineOffers\":[{\"appliedRules\":[{\"endDate\":\""+end+"\"}]}],\"totalPrice\"");
        Check(GraphFeed.Parse(Page(1,rule),true,0).Items[0].EndUtc==end,"deal end from applied rule");
        var promo=gift.Replace("\"title\"","\"promotions\":{\"promotionalOffers\":[{\"promotionalOffers\":[{\"endDate\":\""+end+"\",\"discountSetting\":{\"discountType\":\"PERCENTAGE\",\"discountPercentage\":0}}]}]},\"title\"");
        Check(GraphFeed.Parse(Page(1,promo),true,0).Items[0].EndUtc==end,"promotional window");
        var junk=new[]{
            gift.Replace("9547","39071"),gift.Replace("BASE_GAME","DLC"),gift.Replace("Game gift","Demo Edition"),
            gift.Replace("Game gift","免费试玩"),gift.Replace("Game gift","Free Weekend"),gift.Replace("Game gift","Gift - Trial"),
            gift.Replace("ACTIVE","INACTIVE"),gift.Replace("games/edition/base","games/demo"),
            gift.Replace("\"voucherDiscount\":0","\"voucherDiscount\":1"),gift.Replace("\"gift\"","\"//host\""),
            gift.Replace("\"gift\"","\"../../other\""),gift.Replace("\"title\"","\"isCodeRedemptionOnly\":true,\"title\""),
            rule.Replace(end,"2020-01-01T00:00:00Z"),gift.Replace("\"title\"","\"effectiveDate\":\""+end+"\",\"title\"")
        };
        var filtered=GraphFeed.Parse(Page(junk.Length+2,junk.Concat(new[]{gift,gift}).ToArray()),true,0);
        Check(filtered.Items.Count==1 && filtered.Items[0].Title=="Game gift" && filtered.Count==junk.Length+2,"unsafe or repeated entries excluded");
        var badImage=permanent.Replace("cdn1.epicgames.com","cdn1.epicgames.com.example.test");
        Check(GraphFeed.Parse(Page(1,badImage),false,0).Items[0].Image==null,"untrusted image host");
        var mapped=permanent.Replace("\"title\"","\"offerMappings\":[{\"pageType\":\"productHome\",\"pageSlug\":\"mapped\"}],\"title\"");
        Check(GraphFeed.Parse(Page(1,mapped),false,0).Items[0].Slug=="mapped","product page mapping");
        Reject(Page(1,permanent.Replace("9547","39071")),false,"wrong platform");
        Reject(Page(1,permanent.Replace("games/edition/base","addons")),false,"non-game category");
        Reject(Page(1,permanent),true,"ignored discount filter");
        Reject(Page(1,paid),false,"ignored free filter");
        Reject(Page(2,paid,gift),true,"unsorted deals");
        Reject(Page(0),false,"ambiguous empty");
        Reject(Page(2,permanent),false,"short intermediate page");
        Reject(Page(1,permanent).Replace("\"data\"","\"errors\":[{}],\"data\""),false,"partial query error");
        Reject(Page(1,permanent).Replace("\"paging\"","\"unknown\""),false,"missing paging");
        Reject("{}",false,"missing payload");
        Reject("not-json",true,"invalid format");
        foreach(var value in new[]{"false","null","-1","0.5","\"0\""})
            Reject(Page(1,permanent.Replace("\"discountPrice\":0","\"discountPrice\":"+value)),false,"invalid amount "+value);
        var q=Uri.UnescapeDataString(GraphFeed.Query(true,40,"CN"));
        Check(q.Contains("\"start\":40") && q.Contains("\"onSale\":true") && q.Contains("\"currentPrice\"") && !q.Contains("freeGame"),"price query");
        var q2=Uri.UnescapeDataString(GraphFeed.Query(false,0,"US"));
        Check(q2.Contains("\"freeGame\":true") && q2.Contains("\"releaseDate\"") && q2.Contains("\"allowCountries\":\"US\"") && !q2.Contains("onSale"),"free query");
        var cancelled=GraphFeed.Load(false,0,"CN",new CancellationToken(true));
        Check(cancelled.IsCanceled,"cancel before HTTP");
        Console.WriteLine("Graph storefront fixtures: "+checks+" checks passed.");
    }
}
}
