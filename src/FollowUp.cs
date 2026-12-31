using System;
using System.Linq;
using System.Collections.Generic;

namespace EpicGift {
// One durable decision per product. The rotating activity list is only a display history.
internal sealed class FollowUp {
    public string Mode,Region,Reason;
    public long NextUtc;
    public int Checks,Reader;
    public bool ReadOnly,ResumeRetry;
    public static bool Known(string code){
        return new[]{"region","defer","legacy","verify","client","pending","available"}.Contains(code);
    }
}
internal partial class Prefs {
    public Dictionary<string,FollowUp> FollowUps=new Dictionary<string,FollowUp>();
    static string SlugFor(string key){
        int at=key.IndexOf('@');
        string slug=key.StartsWith("free:") || key.StartsWith("deal:")?key.Substring(5):at>0?key.Substring(0,at):null;
        return Catalog.ValidSlug(slug)?slug:null;
    }
    internal void ClearHistory(){
        Entries.Clear();State.Clear();FollowUps.Clear();weekly.Clear();indexed=-1;
    }
    public void ImportReviews(){
        if(FollowUps==null)FollowUps=new Dictionary<string,FollowUp>();
        foreach(var t in FollowUps.Values){
            if(t==null || !FollowUp.Known(t.Mode))throw new InvalidOperationException("无法识别已有复查记录。");
        }
        var recent=Entries.Where(e=>e!=null && !String.IsNullOrEmpty(e.Key)).GroupBy(e=>e.Key)
            .ToDictionary(b=>b.Key,b=>b.First());
        foreach(var group in State.Where(x=>x.Value=="manual" || x.Value=="pending" || x.Value=="client")
            .GroupBy(x=>SlugFor(x.Key))){
            var slug=group.Key;
            if(slug==null || FollowUps.ContainsKey(slug))continue;
            var state=Lookup(new Game{Slug=slug,Key=group.First().Key});
            if(state=="owned" || state=="success")continue;
            bool allBefore=true,allRegion=true,noDetails=true;
            string reason="";
            foreach(var kv in group){
                Entry e;
                string msg=recent.TryGetValue(kv.Key,out e) && e.Code==kv.Value?e.Detail??"":"";
                if(msg.Length!=0){noDetails=false;if(reason.Length==0)reason=msg;}
                bool region=msg.StartsWith("当前地区或平台不可用，已跳过");
                allBefore &= msg.EndsWith("未点获取，已跳过") || msg=="当前地区或平台不可用，已跳过";
                allRegion &= region;
            }
            string mode=state=="pending" || state=="client"?state:allRegion?"region":allBefore?"defer":noDetails?"legacy":"verify";
            FollowUps[slug]=new FollowUp{Mode=mode,Region=Region,Reason=reason,ReadOnly=!allBefore,
                NextUtc=mode=="region"?DateTime.UtcNow.AddDays(7).Ticks:0};
        }
    }
    internal void Track(Game g,string code,string detail,DateTimeOffset now){
        if(code=="owned" || code=="success" || code=="retry"){FollowUps.Remove(g.Slug);return;}
        FollowUp old;
        FollowUps.TryGetValue(g.Slug,out old);
        string mode=code;
        if(code=="manual")mode=detail.EndsWith("未点获取，已跳过")?"defer":"verify";
        if(!FollowUp.Known(mode))return;
        bool read=mode=="verify" || mode=="pending" || mode=="client" || mode=="legacy" ||
            (mode=="region" && (detail.Contains("助手未下单") || (old!=null && old.ReadOnly)));
        int tries=old!=null && old.Mode==mode?Math.Min(12,old.Checks+1):1;
        int hours=mode=="region"?168:mode=="available"?0:tries==1?6:tries==2?24:72;
        var next=new FollowUp{Mode=mode,Reason=detail,Region=Region,Checks=tries,ReadOnly=read,Reader=35,
            NextUtc=now.UtcDateTime.AddHours(hours).Ticks};
        // Only a known pre-Get retry can keep its existing scheduled acquisition.
        // Reading an inconclusive page during cooldown should not delay that retry.
        if(old!=null && old.Mode=="defer" && !old.ReadOnly){
            if(mode=="available"){next.ResumeRetry=true;next.NextUtc=old.NextUtc;}
            if(code=="defer" && old.NextUtc>now.UtcDateTime.Ticks){
                next.NextUtc=old.NextUtc;next.Checks=old.Checks;
            }
        }
        FollowUps[g.Slug]=next;
    }
    public FollowUp Follow(Game g){
        FollowUp plan;return g.Slug!=null && FollowUps.TryGetValue(g.Slug,out plan)?plan:null;
    }
    public bool ReadOnlyCheck(Game g){
        var state=Lookup(g);var plan=Follow(g);
        return state=="pending" || state=="client" || state=="legacy" || state=="verify" || state=="manual" ||
            (plan!=null && plan.ReadOnly);
    }
    public bool Due(Game g,bool automatic=false){
        if(!g.Live || !Catalog.ValidSlug(g.Slug))return false;
        var s=Lookup(g);
        if(s=="")return true;
        if(s=="owned" || s=="success")return false;
        var plan=Follow(g);
        if(s=="available")return !automatic || (plan!=null && !plan.ReadOnly && plan.ResumeRetry && plan.NextUtc<=DateTime.UtcNow.Ticks);
        if(plan==null)return false;
        return plan.NextUtc<=DateTime.UtcNow.Ticks || (s=="region" && plan.Region!=Region);
    }
    public bool InReview(Game g){
        var s=Lookup(g);
        return g.Live && Catalog.ValidSlug(g.Slug) && s!="" && s!="owned" && s!="success" && s!="available"
            && (s!="region" || Due(g));
    }
    public List<Game> Plan(IEnumerable<Game> all,bool auto,bool readAll=false){
        return all.Where(g=>(!auto || (g.Permanent?WatchFree:Watch)) && (readAll?InReview(g):Due(g,auto)))
            .GroupBy(g=>g.Slug).Select(x=>x.First())
            .OrderBy(g=>Lookup(g)=="pending"?0:!g.Permanent?1:g.IsNew(this)?2:ReadOnlyCheck(g)?4:3).ToList();
    }
    // A new parser can retry inconclusive pages once, without changing acquisition deadlines.
    public List<Game> UpgradePlan(IEnumerable<Game> all){
        return Plan(all,false,true).Where(g=>{
            var f=Follow(g);var code=Lookup(g);
            return f!=null && f.Reader<35 && (code=="legacy" || code=="defer" || code=="client" || code=="verify");
        }).ToList();
    }
}
}
