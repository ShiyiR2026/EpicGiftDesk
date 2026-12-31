using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EpicGift {
// Optional read-only reader for the public, server-rendered browse listing.
// It has no account session and never executes store markup or follows product links.
internal static class HtmlShelf {
    const int MaxLength=7000000;
    static readonly Uri Store=new Uri("https://store.epicgames.com/browse");
    static readonly HttpClient Client=NewClient();
    static HttpClient NewClient(){
        var client=new HttpClient(new HttpClientHandler{
            AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,
            AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
        });
        client.MaxResponseContentBufferSize=MaxLength;
        client.Timeout=TimeSpan.FromSeconds(12);
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("EpicGiftDesk/4.0");
        return client;
    }
    static InvalidDataException Bad(){return new InvalidDataException("Public store listing was unavailable or ambiguous.");}
    static void Offset(int n){if(n<0 || n>100000 || n%40!=0)throw new ArgumentOutOfRangeException("offset");}
    public static async Task<BrowsePage> Read(bool deals,int offset,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        Offset(offset);
        Uri address=Official(ShelfView.Address(deals,offset));
        if(address==null || PageNumber(address,deals)!=offset)throw Bad();
        for(int hops=0;hops<=2;hops++){
            using(var reply=await Client.GetAsync(address,cancel).ConfigureAwait(false)){
                int status=(int)reply.StatusCode;
                if(status==301 || status==302 || status==303 || status==307 || status==308){
                    address=Redirect(address,reply.Headers.Location,deals,offset);
                    continue;
                }
                if(reply.StatusCode!=HttpStatusCode.OK || reply.Content.Headers.ContentType==null ||
                   !String.Equals(reply.Content.Headers.ContentType.MediaType,"text/html",StringComparison.OrdinalIgnoreCase))throw Bad();
                var source=await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
                var parsed=Parse(source,deals,offset);
                cancel.ThrowIfCancellationRequested();return parsed;
            }
        }
        throw Bad();
    }
    internal static Uri Redirect(Uri from,Uri location,bool deals,int offset){
        // Allow locale canonicalization, but never follow a tracking hop or a different shelf.
        Uri to;
        if(from==null || !from.IsAbsoluteUri || Official(from.AbsoluteUri)==null || from.Fragment!="" ||
           offset<0 || PageNumber(from,deals)!=offset || location==null ||
           location.OriginalString.IndexOf('\\')>=0 || !Uri.TryCreate(from,location,out to) || Official(to.AbsoluteUri)==null ||
           to==from || to.Fragment!="" || PageNumber(to,deals)!=offset ||
           !from.Query.Substring(1).Split('&').OrderBy(x=>x,StringComparer.Ordinal)
            .SequenceEqual(to.Query.Substring(1).Split('&').OrderBy(x=>x,StringComparer.Ordinal),StringComparer.Ordinal))throw Bad();
        return to;
    }
    static Uri Official(string url){
        Uri uri;
        if(String.IsNullOrWhiteSpace(url) || url.Length>4096 || url.IndexOf('\\')>=0 || url.Any(Char.IsControl) ||
           !Uri.TryCreate(Store,url,out uri) || uri.Scheme!="https" || uri.Host!=Store.Host ||
           !uri.IsDefaultPort || uri.UserInfo.Length!=0)return null;
        return uri;
    }
    static int PageNumber(Uri uri,bool deals){
        if(!Regex.IsMatch(uri.AbsolutePath,@"^/(?:(?:en-US|zh-CN)/)?browse/?$",RegexOptions.IgnoreCase))return -1;
        var args=new Dictionary<string,string>();
        foreach(var piece in uri.Query.TrimStart('?').Split('&')){
            var parts=piece.Split(new[]{'='},2);
            if(parts.Length!=2)return -1;
            var key=WebUtility.UrlDecode(parts[0]);
            if(args.ContainsKey(key) || !Regex.IsMatch(key,@"\A(?:category|priceTier|count|start|sortBy|sortDir|lang)\z"))return -1;
            args[key]=WebUtility.UrlDecode(parts[1]);
        }
        Func<string,string> get=k=>args.ContainsKey(k)?args[k]:"";
        int start;
        if(get("category")!="Game" || get("priceTier")!=(deals?"tierDiscouted":"tierFree") ||
           (args.ContainsKey("lang") && get("lang")!="en-US" && get("lang")!="zh-CN") ||
           (args.ContainsKey("count") && get("count")!="40") ||
           (args.ContainsKey("sortBy") && get("sortBy")!=(deals?"currentPrice":"releaseDate")) ||
           (args.ContainsKey("sortDir") && get("sortDir")!=(deals?"ASC":"DESC")) ||
           !Int32.TryParse(get("start"),NumberStyles.None,CultureInfo.InvariantCulture,out start) ||
           start>100000 || start%40!=0)return -1;
        return start;
    }
    static readonly Regex Product=new Regex(@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?p/([a-z0-9][a-z0-9_-]{0,149})/?$",RegexOptions.IgnoreCase);
    static readonly Regex Excluded=new Regex(@"\b(demo|dlc|add-on|subscription|trial|playtest|starter pack|free weekend|free week|weekend pass|bundle|beta test|soundtrack|pre-register|pre-purchase|coming soon|limited[- ]time access)\b|试玩|试用|限时畅玩|订阅|预注册|附加内容|捆绑包",RegexOptions.IgnoreCase);
    static readonly Regex Base=new Regex(@"(?:^|\s)(?:base\s+game|基础游戏|主游戏|本体游戏)(?=\s|$)",RegexOptions.IgnoreCase);
    static readonly Regex Free=new Regex(@"(?:^|[\s*%0-9])(?:Free|免费)\*?(?:\s+VAT Incl\.?)?\s*$",RegexOptions.IgnoreCase);
    static readonly Regex Full=new Regex(@"[-−–]\s*100\s*%");
    static readonly Regex Partial=new Regex(@"[-−–]\s*\d{1,2}\s*%");
    static readonly Regex SaleLabel=new Regex(@"\A免费,\s*原价为\s*¥\s*(?<price>[0-9]{1,8}(?:\.[0-9]{1,2})?),\s*[-−–]100%[。.]\s*优惠截止于\s*(?<date>[0-9]{4}/[0-9]{1,2}/[0-9]{1,2})\s+GMT\+0?8\s+(?<time>[0-9]{1,2}:[0-9]{2})[。.]?\z");
    static readonly Regex Money=new Regex(@"(?:[$€£¥￥₹₽₩]|\b(?:USD|CNY|EUR|GBP|CAD|HKD|AUD|NZD|RMB|BRL))\s*[\d.,]+|[\d.,]+\s*(?:€|£|元|\b(?:USD|EUR|CNY|GBP)\b)",RegexOptions.IgnoreCase);
    static readonly Regex Hidden=new Regex(@"(?:^|;)\s*(?:(?:display\s*:\s*none|visibility\s*:\s*(?:hidden|collapse)|opacity\s*:\s*0(?:\.0*)?))\s*(?:!important)?\s*(?:;|$)",RegexOptions.IgnoreCase);
    static readonly Regex Name=new Regex(@"^(/?)\s*([a-zA-Z][a-zA-Z0-9:_-]*)");
    static readonly Regex Attribute=new Regex(@"([a-zA-Z_:][\w:.-]*)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s'""><=]+)))?");
    static readonly HashSet<string> VoidTags=new HashSet<string>("area base br col embed hr img input link meta param source track wbr".Split(' '));
    static readonly HashSet<string> IgnoreTags=new HashSet<string>("script style template noscript textarea title iframe svg".Split(' '));
    static string Plain(string s){return Regex.Replace(s,@"\s+"," ").Trim();}
    sealed class Card {
        public readonly HashSet<string> Slugs=new HashSet<string>();
        public readonly List<string> Text=new List<string>(), Titles=new List<string>();
        public string Image,Heading,EndUtc;
        public bool Invalid;
        public void ReadLabel(string label){
            if(label.Length==0 || label.Length>220)return;
            var text=Plain(label.Normalize(NormalizationForm.FormKC));
            if(!text.StartsWith("免费,",StringComparison.Ordinal))return;
            var m=SaleLabel.Match(text);
            DateTimeOffset end;
            if(!m.Success || !Regex.IsMatch(m.Groups["price"].Value,"[1-9]") ||
               !DateTimeOffset.TryParseExact(m.Groups["date"].Value+" "+m.Groups["time"].Value+" +08:00",
                   "yyyy/M/d H:mm zzz",CultureInfo.InvariantCulture,DateTimeStyles.None,out end)){
                Invalid=true;return;
            }
            var utc=end.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
            if(EndUtc!=null && EndUtc!=utc)Invalid=true;
            EndUtc=utc;
        }
    }
    sealed class Tag {
        public string Name;
        public bool Invisible,Own,IsTitle,IsHeading;
        public int Start;
        public Card Box;
    }
    sealed class Listing {
        public bool Later,Earlier,Paid;
        public readonly HashSet<string> Seen=new HashSet<string>();
        public readonly BrowsePage Result=new BrowsePage();
        public void Close(Card box,bool deals){
            if(box.Invalid || box.Slugs.Count!=1 || box.Text.Count==0)return;
            var slug=box.Slugs.First();
            string text=Plain(String.Join(" ",box.Text));
            if(text.Length>1300 || text.Length==0 || !Base.IsMatch(text) || Excluded.IsMatch(text))return;
            if(!Seen.Add(slug))return;
            string norm=text.Normalize(NormalizationForm.FormKC);
            bool full=Full.IsMatch(norm),partial=Partial.IsMatch(norm);
            var amounts=Money.Matches(norm).Cast<Match>().Where(m=>Regex.IsMatch(m.Value,@"[1-9]")).ToArray();
            if(box.EndUtc!=null && (partial || (!full && amounts.Length>0)))return;
            if(!full && (partial || amounts.Length>0)){Paid=true;return;}
            if(partial || amounts.Length>1)return;
            full|=box.EndUtc!=null;
            if(deals && !full)return;
            // A separate game title followed by an explicit price is required.
            var marker=Base.Match(text);
            string tail=text.Substring(marker.Index+marker.Length).Trim();
            // Some storefront cards put the linked heading before the base-game label.
            // Only a separate price, or a fully matched accessible offer, can complete it.
            if(box.Heading!=null && text.Substring(0,marker.Index).Trim()==box.Heading &&
               (Regex.IsMatch(tail,@"\A(?:免费|Free)\*?\z",RegexOptions.IgnoreCase) ||
                (tail.Length==0 && box.EndUtc!=null) || Full.IsMatch(tail)))
                tail=box.Heading+" "+(tail.Length==0?"免费":tail);
            else if(box.EndUtc!=null && box.Heading!=null && tail==box.Heading)tail+=" 免费";
            if(tail.Length==0 || !Free.IsMatch(tail))return;
            int price=Free.Match(tail).Index;
            if(full && Full.IsMatch(tail))price=Math.Min(price,Full.Match(tail).Index);
            if(Money.IsMatch(tail))price=Math.Min(price,Money.Match(tail).Index);
            string candidate=Regex.Replace(tail.Substring(0,price).Trim(),@"(?:\s+(?:First Run|Now On Epic|Early Access|New Release))+$","",RegexOptions.IgnoreCase).Trim();
            if(candidate.Length==0 || candidate.Length>210 || Base.IsMatch(candidate) || candidate.Any(Char.IsControl) ||
               Regex.IsMatch(candidate,@"^(?:Free|免费|Now On Epic|First Run)$",RegexOptions.IgnoreCase))return;
            // Do not reinterpret the end of an unpriced link such as “Break Free” as a price.
            if(box.Titles.Any(x=>String.Equals(x,tail,StringComparison.OrdinalIgnoreCase)) &&
               !String.Equals(box.Text.Last(),"Free",StringComparison.OrdinalIgnoreCase) && !full)return;
            string title=box.Titles.FirstOrDefault(x=>String.Equals(x,candidate,StringComparison.OrdinalIgnoreCase));
            if(title==null && box.Titles.Count>0 && !box.Titles.Any(x=>Base.IsMatch(x) || x==tail ||
                x.Contains(candidate) || candidate.StartsWith(x+" ",StringComparison.OrdinalIgnoreCase)))return;
            Result.Items.Add(new BrowseItem{Title=title??candidate,Slug=slug,Discount=full,Image=box.Image,EndUtc=box.EndUtc,
                Lang=marker.Value.Contains("游戏")?"zh-CN":"en-US"});
        }
    }
    static void CloseTop(List<Tag> stack,Listing list,bool deals){
        var entry=stack[stack.Count-1];stack.RemoveAt(stack.Count-1);
        var b=entry.Box;
        if(b==null || b.Invalid || entry.Invisible)return;
        if(entry.IsTitle && entry.Start<b.Text.Count){
            string caption=Plain(String.Join(" ",b.Text.Skip(entry.Start)));
            if(caption.Length>0 && caption.Length<=210){
                b.Titles.Add(caption);
                if(entry.IsHeading){
                    if(b.Heading!=null && b.Heading!=caption)b.Invalid=true;
                    b.Heading=caption;
                }
            }
        }
        if(entry.Own)list.Close(b,deals);
    }
    static int EndOfTag(string s,int start){
        char quote='\0';
        for(int i=start;i<s.Length && i-start<120000;i++){
            char c=s[i];
            if(quote!='\0'){if(quote==c)quote='\0';}
            else if(c=='\'' || c=='"')quote=c;
            else if(c=='>')return i;
        }
        throw Bad();
    }
    public static BrowsePage Parse(string html,bool deals,int offset){
        Offset(offset);
        if(String.IsNullOrWhiteSpace(html) || html.Length>MaxLength)throw Bad();
        var list=new Listing();
        var stack=new List<Tag>();
        int pos=0;
        while(pos<html.Length){
            var parent=stack.Count==0?null:stack[stack.Count-1];
            int open=html.IndexOf('<',pos);
            if(open<0)break;
            if(open>pos && parent!=null && parent.Box!=null && !parent.Invisible){
                var b=parent.Box;
                if(open-pos>3000 || b.Text.Count>180)b.Invalid=true;
                else {
                    var part=Plain(WebUtility.HtmlDecode(html.Substring(pos,open-pos)));
                    if(part.Length>0)b.Text.Add(part);
                }
            }
            if(html.IndexOf("<!--",open,Math.Min(4,html.Length-open),StringComparison.Ordinal)==open){
                int stop=html.IndexOf("-->",open+4,StringComparison.Ordinal);if(stop<0)throw Bad();
                pos=stop+3;continue;
            }
            int close=EndOfTag(html,open+1);
            var raw=html.Substring(open+1,close-open-1);pos=close+1;
            var token=Name.Match(raw);if(!token.Success)continue;
            string name=token.Groups[2].Value.ToLowerInvariant();
            if(token.Groups[1].Value=="/"){
                int index=stack.FindLastIndex(x=>x.Name==name);
                if(index>=0)while(stack.Count>index)CloseTop(stack,list,deals);
                continue;
            }
            if(IgnoreTags.Contains(name)){
                if(!raw.EndsWith("/",StringComparison.Ordinal)){
                    int end=html.IndexOf("</"+name,pos,StringComparison.OrdinalIgnoreCase);
                    if(end<0)throw Bad();
                    pos=EndOfTag(html,end+2)+1;
                }
                continue;
            }
            bool tagless=VoidTags.Contains(name) || raw.EndsWith("/",StringComparison.Ordinal);
            var tag=new Tag{Name=name,Invisible=parent!=null && parent.Invisible,Box=parent==null?null:parent.Box};
            if(!tag.Invisible){
                var attrs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(Match a in Attribute.Matches(raw,token.Length)){
                    string key=a.Groups[1].Value;
                    string val=a.Groups[2].Success?a.Groups[2].Value:a.Groups[3].Success?a.Groups[3].Value:a.Groups[4].Value;
                    attrs[key]=WebUtility.HtmlDecode(val);
                }
                Func<string,string> attr=k=>attrs.ContainsKey(k)?attrs[k]:"";
                tag.Invisible=attrs.ContainsKey("hidden") || attrs.ContainsKey("inert") ||
                     String.Equals(attr("aria-hidden"),"true",StringComparison.OrdinalIgnoreCase) || Hidden.IsMatch(attr("style"));
                if(!tag.Invisible){
                    if((name=="li" || name=="article" || attr("data-testid")=="offer-card") && tag.Box==null){
                        tag.Own=true;tag.Box=new Card();
                    }
                    var box=tag.Box;
                    if(name=="a"){
                        string url=attr("href");
                        var u=Official(url);
                        if(u!=null){
                            int n=PageNumber(u,deals);
                            if(n>=0){list.Later|=n>offset;list.Earlier|=n<offset;}
                            var match=Product.Match(u.AbsolutePath);
                            if(box!=null && match.Success){
                                box.Slugs.Add(match.Groups[1].Value.ToLowerInvariant());tag.IsTitle=true;
                                foreach(var k in new[]{"aria-label","title"}){
                                    string caption=Plain(attr(k));
                                    if(caption.Length>0 && caption.Length<=210)box.Titles.Add(caption);
                                }
                            }else if(box!=null && url.Contains("/p/"))box.Invalid=true;
                        }else if(box!=null && url.Contains("/p/"))box.Invalid=true;
                    }
                    if(box!=null){
                        tag.Start=box.Text.Count;
                        tag.IsHeading=name=="h2" || name=="h3" || name=="h4" || attr("role")=="heading" ||
                            attr("data-testid")=="offer-title" || attr("data-testid")=="offer-card-title";
                        tag.IsTitle|=tag.IsHeading;
                        box.ReadLabel(attr("aria-label"));
                        if(name=="img" && box.Image==null){
                            foreach(var k in new[]{"src","data-src"}){
                                Uri image;string src=attr(k);
                                if(src.Length<=2048 && Uri.TryCreate(src,UriKind.Absolute,out image) &&
                                   image.Scheme=="https" && image.IsDefaultPort && image.UserInfo=="" &&
                                   Regex.IsMatch(image.Host,@"^cdn[0-9]?\.(epicgames|unrealengine)\.com$")){box.Image=image.AbsoluteUri;break;}
                            }
                        }
                    }
                }
            }
            if(!tagless){if(stack.Count>=200)throw Bad();stack.Add(tag);}
        }
        if(stack.Any(x=>x.Own) || list.Seen.Count==0 || (list.Result.Items.Count==0 && !(deals && list.Paid)))throw Bad();
        list.Result.Count=list.Seen.Count;
        // Inventory.Pages also follows known offsets across short intermediate pages.
        // Do not probe another page after a short final page with no pagination links.
        list.Result.More=!(deals && list.Paid) && (list.Later || (!list.Earlier && (offset==0 || list.Seen.Count>=38)));
        return list.Result;
    }
}
}
