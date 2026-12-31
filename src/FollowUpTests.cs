using System;
using System.Linq;

namespace EpicGift {
// In-memory only: never call Load, Note or Save, even when checking migration.
internal static class FollowUpTests {
    const string Before = "多个商品按钮，无法确定本体，未点获取，已跳过";
    const string Block = "当前地区或平台不可用，已跳过";
    static int count;
    static void Check(bool ok,string name){
        if(!ok)throw new InvalidOperationException("Follow-up check failed: "+name);
        count++;
    }
    static Game Item(string slug,int source=0){
        return new Game{Slug=slug,Title=slug,Active=true,Eligible=true,Permanent=source==0,
            Key=source==0?"free:"+slug:source==1?"deal:"+slug:slug+"@123",
            Start=DateTimeOffset.MinValue,End=DateTimeOffset.MaxValue};
    }
    static void Legacy(Prefs p,Game g,string code,string detail){
        p.State[g.Key]=code;
        if(detail!=null)p.Entries.Insert(0,new Entry{Key=g.Key,Code=code,Detail=detail,Title=g.Title});
    }
    static Prefs RoundTrip(Prefs p){
        var restored=Data.Json.Deserialize<Prefs>(Data.Json.Serialize(p));
        restored.ImportReviews();
        return restored;
    }
    public static void Run(){
        count=0;
        var now=DateTimeOffset.UtcNow;
        var region=Item("region-test");var missed=Item("lost-detail");
        var defer=Item("two-offers",1);var uncertain=Item("old-error",2);
        var after=Item("blocked-after-get");var paid=Item("pending-order",2);
        var launch=Item("launcher-question");var mixed=Item("conflicting-records");
        var fresh=Item("new-game");var confirmed=Item("confirmed");
        var p=new Prefs{Region="CN",FollowUps=null};
        Legacy(p,region,"manual",Before);
        Legacy(p,region,"manual",Block);
        Legacy(p,missed,"manual",null);
        Legacy(p,defer,"manual",Before);
        Legacy(p,uncertain,"manual","页面未能确认，请手动核对");
        Legacy(p,after,"manual",Block+"，助手未下单");
        Legacy(p,paid,"pending","正在提交零元订单，请勿重复领取");
        Legacy(p,Item(paid.Slug),"manual",Before);
        Legacy(p,launch,"client","已跳过客户端提示，未确认入库");
        Legacy(p,mixed,"manual",Before);
        Legacy(p,Item(mixed.Slug,1),"manual",null);
        Legacy(p,confirmed,"manual",Before);
        Legacy(p,Item(confirmed.Slug,1),"owned","已拥有");
        p.ImportReviews();
        Check(p.Lookup(region)=="region" && !p.Due(region) && !p.InReview(region),"latest detail wins");
        Check(p.Lookup(missed)=="legacy" && p.ReadOnlyCheck(missed) && p.Due(missed),"missing detail only inspects");
        Check(p.Lookup(defer)=="defer" && p.Due(defer) && !p.ReadOnlyCheck(defer),"explicit pre-Get failure");
        Check(p.Lookup(uncertain)=="verify" && p.ReadOnlyCheck(uncertain),"unknown stage only inspects");
        Check(p.Lookup(after)=="region" && p.ReadOnlyCheck(after),"post-Get block remains read-only");
        Check(p.Lookup(confirmed)=="owned" && !p.Due(confirmed) && p.Follow(confirmed)==null,"owned alias wins");
        Check(p.ReadOnlyCheck(mixed),"incomplete alias history cannot authorize Get");
        Check(p.Plan(new[]{fresh,defer,missed,paid},true).Count==0,"automatic claiming disabled");
        long before=p.Follow(region).NextUtc;
        p.ImportReviews();
        Check(p.Follow(region).NextUtc==before,"repeat migration does not move deadline");
        p=RoundTrip(p);
        Check(p.Follow(region).NextUtc==before && p.Follow(region).Region=="CN","region expiry survives restart");
        foreach(var g in new[]{paid,launch,missed,uncertain,mixed,after}){
            var aliases=new[]{Item(g.Slug),Item(g.Slug,1),Item(g.Slug,2)};
            Check(aliases.All(a=>p.ReadOnlyCheck(a) && !a.IsNew(p)),g.Slug+" alias protection");
            Check(p.Plan(aliases,false,true).Count<2,g.Slug+" alias deduplication");
        }
        Check(p.Lookup(Item(paid.Slug))=="pending" && p.Lookup(Item(launch.Slug,2))=="client","protected states beat manual aliases");
        p.Region="US";
        Check(p.Due(region) && p.Due(after) && p.ReadOnlyCheck(after),"region change permits recheck without resubmission");
        p.Region="CN";
        Check(!p.Due(region),"returning to previous region respects cooldown");
        var batch=new[]{fresh,missed,defer,paid,region,launch,confirmed,Item(defer.Slug,2)};
        p.Watch=true;
        Check(p.Plan(batch,true).SequenceEqual(new[]{paid,defer}),"limited-time switch, pending first, alias once");
        p.Watch=false;p.WatchFree=true;
        Check(p.Plan(batch,true).SequenceEqual(new[]{fresh,missed,launch}),"permanent switch and fresh priority");
        var invalid=Item("../bad");var demo=Item("demo-only");demo.Demo=true;
        var cache=Item("offline");cache.ReadOnly=true;
        var stale=Item("expired");stale.End=now.AddHours(-1);
        Check(p.Plan(new[]{invalid,demo,cache,stale},false).Count==0,"invalid, demo, cache and expired excluded");
        var back=new Prefs();
        foreach(int hours in new[]{6,24,72,72}){
            back.Remember(defer,"manual",Before,now);
            Check(!back.Due(defer) && back.Follow(defer).NextUtc==now.AddHours(hours).UtcDateTime.Ticks,"backoff "+hours);
        }
        Check(back.Plan(new[]{defer},false,true).Count==1,"explicit review can inspect a deferred item");
        // Simulate a real pre-Get attempt, not an early read-only check.
        back.Remember(defer,"manual",Before,now.AddDays(-4));
        Check(back.Due(defer),"elapsed cooldown");
        back.Track(region,"region",Block,now);
        Check(back.Follow(region).NextUtc==now.AddDays(7).UtcDateTime.Ticks,"region week");
        back.Track(region,"region",Block,now.AddDays(-8));
        Check(back.Due(region),"expired region block");
        back.Remember(missed,"available","可领取",now);
        Check(back.Due(missed) && !back.Due(missed,true) && !back.InReview(missed),"available requires explicit claim");
        back.Remember(launch,"client","未确认入库",now.AddDays(-8));
        back.Remember(paid,"pending","提交状态未确认",now.AddDays(-8));
        Check(back.Due(launch) && back.Due(paid) && back.ReadOnlyCheck(launch) && back.ReadOnlyCheck(paid),"due does not imply resubmit");
        for(int i=0;i<255;i++)back.Remember(Item("past-"+i),"owned","已拥有",now);
        Check(back.Entries.Count==250 && !back.Entries.Any(e=>e.Key==defer.Key),"history rotates");
        var restored=RoundTrip(back);
        Check(restored.Follow(defer).Checks==back.Follow(defer).Checks && restored.Follow(defer).Reason==Before && restored.Due(defer),"durable retry history");
        Check(restored.ReadOnlyCheck(Item(paid.Slug)) && restored.ReadOnlyCheck(Item(launch.Slug,2)),"protection survives rotation");
        restored.Remember(Item(paid.Slug),"success","已核实入库",now);
        Check(!restored.Due(paid) && !restored.InReview(paid) && restored.Follow(paid)==null && restored.Lookup(paid)!="pending","confirmed ownership clears pending aliases");
        restored.ClearHistory();
        Check(restored.FollowUps.Count==0 && restored.State.Count==0 && restored.Entries.Count==0 && paid.IsNew(restored),"clear account history and indexes");
        var migration=new Prefs();
        var old=Enumerable.Range(0,168).Select(i=>Item("previous-"+i)).ToList();
        for(int i=0;i<old.Count;i++){
            var state=i<7?"defer":i<15?"legacy":i==15?"client":i<165?"region":"owned";
            migration.Remember(old[i],state,"旧记录",now);
            if(i<165)migration.Follow(old[i]).Reader=0;
        }
        migration.Remember(paid,"pending","待确认",now);migration.Follow(paid).Reader=0;
        migration=RoundTrip(migration);
        var upgrade=migration.UpgradePlan(old.Concat(new[]{paid,old[0]}));
        Check(upgrade.Count==16 && upgrade.All(g=>old.IndexOf(g)<16 && old.Contains(g)),"upgrade only the 16 ambiguous items once");
        Check(Inventory.Select(old,0,"",true,migration).Count==16 && !old.Any(x=>migration.Due(x)),"cooling items remain visible");
        foreach(var g in upgrade.Take(5))migration.Remember(g,"owned","已在库中",now);
        migration=RoundTrip(migration);
        Check(migration.UpgradePlan(old).Count==11,"resume incomplete upgrade");
        foreach(var g in migration.UpgradePlan(old))migration.Remember(g,migration.Lookup(g),"保留原因",now);
        migration=RoundTrip(migration);
        Check(migration.UpgradePlan(old).Count==0 && migration.Follow(paid).Reader==0 && migration.Follow(old[20]).Reader==0,"no repeat or reordering");
        Check(migration.Follow(old[6]).Checks==1 && migration.Follow(old[6]).NextUtc==now.AddHours(6).UtcDateTime.Ticks,"read does not lengthen pre-Get cooldown");
        migration.WatchFree=true;
        migration.Remember(old[6],"available","免费",now);
        migration.Remember(old[7],"available","免费",now);
        Check(migration.Plan(old,true).Count==0 && migration.Plan(old,false).Count==2,"read-only result permits user action immediately");
        migration.Follow(old[6]).NextUtc=migration.Follow(old[7]).NextUtc=0;
        migration=RoundTrip(migration);
        Check(migration.Plan(old,true).SequenceEqual(new[]{old[6]}),"only due pre-Get retry resumes when enabled");
        Console.WriteLine("In-memory follow-up migration, backoff, history and duplicate protection: "+count+" passed");
    }
}
}
