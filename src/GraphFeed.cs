using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EpicGift {
// Public storefront metadata only. Epic may rotate its persisted query identifier.
// Failure here is reported to the caller, which can use the normal browse page.
internal static class GraphFeed {
    const string Endpoint="https://store.epicgames.com/graphql?operationName=searchStoreQuery";
    const string QueryId="7d58e12d9dd8cb14c84a3ff18d360bf9f0caa96bf218f2c5fda68ba88d68a437";
    const int Size=40;
    static readonly HttpClient Client=NewClient();
    static HttpClient NewClient(){
        var http=new HttpClient(new HttpClientHandler {
            UseCookies=false, UseDefaultCredentials=false, AllowAutoRedirect=false,
            AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
        });
        http.Timeout=TimeSpan.FromSeconds(12);
        http.MaxResponseContentBufferSize=4000000;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("EpicGiftDesk/4.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return http;
    }
    internal static string Query(bool deals,int offset,string region){
        if(!Catalog.Regions.Contains(region))throw new ArgumentException("region");
        if(offset<0 || offset>100000)throw new ArgumentOutOfRangeException("offset");
        var args=new Dictionary<string,object>{
            {"allowCountries",region},{"country",region},{"locale","zh-CN"},
            {"category","games/edition/base"},{"tag","9547"},{"comingSoon",false},
            {"count",Size},{"start",offset},{"withPrice",true},{"withPromotions",true},
            {"sortBy",deals?"currentPrice":"releaseDate"},{"sortDir",deals?"ASC":"DESC"},
            {deals?"onSale":"freeGame",true}
        };
        var ext=new{persistedQuery=new{version=1,sha256Hash=QueryId}};
        return Endpoint+"&variables="+Uri.EscapeDataString(Data.Json.Serialize(args))+
            "&extensions="+Uri.EscapeDataString(Data.Json.Serialize(ext));
    }
    public static async Task<BrowsePage> Load(bool deals,int offset,string region,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        using(var r=await Client.GetAsync(Query(deals,offset,region),cancel).ConfigureAwait(false)){
            r.EnsureSuccessStatusCode();
            var text=await r.Content.ReadAsStringAsync().ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            return Parse(text,deals,offset);
        }
    }
    static InvalidDataException Invalid(){return new InvalidDataException("未能核实 Epic 商城目录或筛选结果。");}
    static int Amount(object value){
        // A missing amount, false, a formatted string or a fractional value is not a confirmed zero.
        if(!(value is int) || (int)value<0)throw Invalid();
        return (int)value;
    }
    static bool AllowedImage(string url){
        Uri u;
        return !String.IsNullOrWhiteSpace(url) && url.Length<=2048 && Uri.TryCreate(url,UriKind.Absolute,out u) &&
            u.Scheme==Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length==0 &&
            Regex.IsMatch(u.Host,@"\Acdn[0-9]?\.(epicgames|unrealengine)\.com\z");
    }
    static IEnumerable<string> Slugs(Map[] maps){
        if(maps==null)yield break;
        foreach(var m in maps)
            if(m!=null && (m.pageType=="productHome" || String.IsNullOrEmpty(m.pageType)))yield return m.pageSlug;
    }
    static string Slug(Offer x){
        var candidates=Slugs(x.offerMappings).Concat(new[]{x.productSlug}).Concat(Slugs(x.catalogNs==null?null:x.catalogNs.mappings));
        foreach(var s in candidates){
            if(String.IsNullOrEmpty(s) || s.Length>175)continue;
            var slug=Regex.Replace(s.Trim().ToLowerInvariant(),@"/(?:home|producthome)\z","");
            if(Catalog.ValidSlug(slug))return slug;
        }
        return null;
    }
    static DateTimeOffset Date(string value){
        DateTimeOffset t;
        if(!DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,out t))throw Invalid();
        return t;
    }
    static bool Window(Offer x,DateTimeOffset now,bool discount,out string end){
        end=null;
        if(!String.IsNullOrEmpty(x.effectiveDate) && Date(x.effectiveDate)>now)return false;
        if(!String.IsNullOrEmpty(x.expiryDate) && Date(x.expiryDate)<=now)return false;
        if(!discount)return true;
        var times=new List<DateTimeOffset>();
        foreach(var line in x.price.lineOffers??new Line[0]){
            if(line==null)continue;
            foreach(var rule in line.appliedRules??new Rule[0])
                if(rule!=null && !String.IsNullOrEmpty(rule.endDate))times.Add(Date(rule.endDate));
        }
        if(x.promotions!=null){
            foreach(var group in x.promotions.promotionalOffers??new Group[0]){
                if(group==null)continue;
                foreach(var p in group.promotionalOffers??new Rule[0]){
                    if(p==null || String.IsNullOrEmpty(p.endDate) || p.discountSetting==null ||
                       p.discountSetting.discountType!="PERCENTAGE" || p.discountSetting.discountPercentage!=0)continue;
                    if(!String.IsNullOrEmpty(p.startDate) && Date(p.startDate)>now)return false;
                    times.Add(Date(p.endDate));
                }
            }
        }
        if(times.Count==0)return true; // Explicit zero price, no published end date.
        var expiry=times.Min();
        if(expiry<=now)return false;
        end=expiry.ToString("o",CultureInfo.InvariantCulture);
        return true;
    }
    static bool BaseGame(Offer x){
        if(x.categories==null || x.tags==null)throw Invalid();
        var paths=x.categories.Where(c=>c!=null && !String.IsNullOrEmpty(c.path)).Select(c=>c.path).ToArray();
        if(!paths.Contains("games/edition/base") || (x.offerType!=null && x.offerType!="BASE_GAME"))return false;
        if(!x.tags.Any(t=>t!=null && (t.id=="9547" || String.Equals(t.name,"Windows",StringComparison.OrdinalIgnoreCase))))return false;
        return !paths.Any(p=>Regex.IsMatch(p,@"(^|/)(addons?|dlc|demos?|trials?|bundles?|subscriptions?|editors?|mods?|software|digitalextras|experience)(/|$)",RegexOptions.IgnoreCase));
    }
    static readonly Regex Excluded=new Regex(@"\b(dlc|demo|trial|playtest|open beta|closed beta|test server|free weekend|free week|limited[- ]time access|starter pack|subscription|soundtrack|add-on)\b|试玩|试用|试打|免费周末|限时畅玩|封测|测试服|礼包|订阅|原声带|附加内容|試玩|試用",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    public static BrowsePage Parse(string raw,bool deals,int offset){
        if(offset<0 || offset>100000 || String.IsNullOrWhiteSpace(raw))throw Invalid();
        Root root;
        try{root=Data.Json.Deserialize<Root>(raw);}
        catch(ArgumentException){throw Invalid();}
        catch(InvalidOperationException){throw Invalid();}
        if(root==null || (root.errors!=null && root.errors.Length!=0) || root.data==null ||
           root.data.Catalog==null || root.data.Catalog.searchStore==null)throw Invalid();
        var search=root.data.Catalog.searchStore;
        if(search.elements==null || search.paging==null)throw Invalid();
        int count=search.elements.Length,total=Amount(search.paging.total),pageSize=Amount(search.paging.count);
        // Epic may omit a small number of unavailable cards from a 40-slot page.
        // Follow the server's page boundary, never the number of visible cards.
        bool shortShelf=!deals && count>=38 && pageSize==Size && total>offset+Size;
        if(count==0 || count>Size || pageSize<count || pageSize>Size || total<offset+count ||
           (offset+count<total && count!=Size && !shortShelf))throw Invalid();
        var result=new BrowsePage{Count=count};
        var seen=new HashSet<string>(StringComparer.Ordinal);
        int previous=0;
        bool hasBase=false,hasMatchingPrice=false,paid=false;
        var now=DateTimeOffset.UtcNow;
        foreach(var x in search.elements){
            if(x==null || String.IsNullOrWhiteSpace(x.title) || x.price==null || x.price.totalPrice==null)throw Invalid();
            var price=x.price.totalPrice;
            int current=Amount(price.discountPrice),original=Amount(price.originalPrice);
            int voucher=price.voucherDiscount==null?0:Amount(price.voucherDiscount);
            if(current>original || (deals && current<previous))throw Invalid();
            previous=current;
            if(current>0)paid=true;
            if(!BaseGame(x))continue;
            hasBase=true;
            if(deals?original>current:current==0)hasMatchingPrice=true;
            if(current!=0 || voucher!=0 || (x.status!=null && x.status!="ACTIVE") || x.isCodeRedemptionOnly==true)continue;
            string title=x.title.Trim();
            if(title.Length>210 || title.Any(Char.IsControl) || Excluded.IsMatch(title))continue;
            string slug=Slug(x),end;
            if(slug==null || !Window(x,now,original>0,out end) || !seen.Add(slug))continue;
            var image=(x.keyImages??new Picture[0]).Where(im=>im!=null && AllowedImage(im.url))
                .OrderBy(im=>im.type=="OfferImageWide"?0:im.type=="DieselStoreFrontWide"?1:2).Select(im=>im.url).FirstOrDefault();
            result.Items.Add(new BrowseItem{Title=title,Slug=slug,Lang="zh-CN",Image=image,Discount=original>0,EndUtc=end});
        }
        if(!hasBase || !hasMatchingPrice || (!deals && paid) || (result.Items.Count==0 && !(deals && paid)))throw Invalid();
        result.More=offset+count<total && !(deals && paid);
        return result;
    }
    #pragma warning disable 0649
    class Root {public object[] errors;public Payload data;}
    class Payload {public Store Catalog;}
    class Store {public Search searchStore;}
    class Search {public Offer[] elements;public Paging paging;}
    class Paging {public object count,total;}
    class Offer {
        public string title,offerType,status,productSlug,effectiveDate,expiryDate;
        public bool? isCodeRedemptionOnly;
        public Category[] categories; public Tag[] tags; public Map[] offerMappings; public Ns catalogNs;
        public Picture[] keyImages; public Price price; public Promo promotions;
    }
    class Category {public string path;}
    class Tag {public string id,name;}
    class Map {public string pageSlug,pageType;}
    class Ns {public Map[] mappings;}
    class Picture {public string type,url;}
    class Price {public Total totalPrice; public Line[] lineOffers;}
    class Total {public object discountPrice,originalPrice,voucherDiscount;}
    class Line {public Rule[] appliedRules;}
    class Promo {public Group[] promotionalOffers;}
    class Group {public Rule[] promotionalOffers;}
    class Rule {public string startDate,endDate;public Discount discountSetting;}
    class Discount {public string discountType;public decimal? discountPercentage;}
    #pragma warning restore 0649
}
}
