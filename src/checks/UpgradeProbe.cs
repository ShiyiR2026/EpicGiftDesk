using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// Exercise the actual shipping executable. Every page, including the checkouts, lives in memory.
internal static class UpgradeProbe {
    static Assembly assembly;
    static string root;
    static readonly List<string> outcomes=new List<string>();


    static object prefs;
    static void Note(object g,string code,string detail){
        outcomes.Add(g.GetType().GetField("Slug").GetValue(g)+"/"+code);
        // Keep state transitions identical to the app without saving to the user's profile.
        prefs.GetType().GetMethod("Remember",BindingFlags.NonPublic|BindingFlags.Instance)
            .Invoke(prefs,new object[]{g,code,detail,DateTimeOffset.UtcNow});
    }
    static void Check(bool condition,string message){
        if(!condition)throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    [STAThread] public static int Main(string[] args){
        assembly=Assembly.LoadFrom(args[0]);root=args[1];
        Type boot=assembly.GetType("EpicGift.Boot");
        boot.GetMethod("LoadSdk").Invoke(null,null);boot.GetMethod("Prepare").Invoke(null,null);
        return Run();
    }
    static int Run(){
        int rc=1;
        Type type=assembly.GetType("EpicGift.StoreWindow");
        prefs=Activator.CreateInstance(assembly.GetType("EpicGift.Prefs"));
        Type cb=type.GetConstructors()[0].GetParameters()[1].ParameterType;
        var record=Delegate.CreateDelegate(cb,typeof(UpgradeProbe).GetMethod("Note",BindingFlags.NonPublic|BindingFlags.Static));
        using(var form=(Form)Activator.CreateInstance(type,new object[]{prefs,record,(Action)delegate{}})){
            form.ShowInTaskbar=false;form.Opacity=0;
            form.Shown+=async delegate{
                try{
                    var run=Test(form,type);
                    if(await Task.WhenAny(run,Task.Delay(145000))!=run)throw new TimeoutException("queue timeout");
                    await run;rc=0;
                }catch(Exception e){Console.Error.WriteLine(e);}
                finally{form.Close();}
            };
            Application.Run(form);
        }
        return rc;
    }
    static async Task Test(Form form,Type type){
        var profile=Path.Combine(root,"profile");
        form.Hide();
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS","--disable-background-networking --disable-component-update --disable-sync --no-first-run");
        await (Task)type.GetMethod("Init").Invoke(form,new object[]{profile});
        var web=(CoreWebView2)type.GetField("web",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);
        Check(web.Profile.ProfilePath.StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase),"isolated browser profile");
        var visited=new HashSet<int>();int clicks=0,unexpected=0;
        web.DownloadStarting+=(s,e)=>{unexpected++;e.Cancel=true;e.Handled=true;};
        web.LaunchingExternalUriScheme+=(s,e)=>{unexpected++;e.Cancel=true;};
        web.WebResourceRequested+=(s,e)=>{
            if(e.Response!=null)return;
            var u=new Uri(e.Request.Uri);string path=u.AbsolutePath;
            string page="<!doctype html><meta charset='utf-8'>";
            int i;
            if(path.StartsWith("/p/upgrade-") && int.TryParse(path.Split('-').Last(),out i)){
                visited.Add(i);
                var owned="<button data-testid='purchase-cta-button' disabled>In Library</button>";
                var get="<button data-testid='purchase-cta-button'>Get</button>";
                page+="<main><h1>Fixture "+i+"</h1><aside><div>Base Game</div><div>Free</div>"+(i<6?owned:get)+"</aside>";
                if(i<6)page+="<ul><li><article><a href='"+path+"'>Fixture "+i+"</a><div>Free</div>"+owned+"</article></li></ul>";
                if(i==10)page+="<div>"+get+"</div>";
                if(i==11)page=page.Replace("<div>Free</div>","<div>$29.99</div>");
                if(i==12)page=page.Replace(">Get<",">Buy Now<");
                if(i==13)page=page.Replace(">Get<",">Unavailable<");
                if(i==14)page="<div>当前地区该内容不可用</div><div>返回商城</div>";
                if(i==15)page+="<div role='dialog'>您是否已安装 Epic 游戏启动器？<button>我已安装</button><button>下载 Epic 游戏启动器</button></div>";
                page+="</main><script>document.addEventListener('click',e=>{e.preventDefault();fetch('/clicked')},true)</script>";
            }else if(path=="/clicked")clicks++;
            else if(path!="/favicon.ico")unexpected++;
            e.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(page)),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        var gt=assembly.GetType("EpicGift.Game");
        var items=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(gt));
        var pt=prefs.GetType();
        var plans=(IDictionary)pt.GetField("FollowUps").GetValue(prefs);
        var now=DateTimeOffset.UtcNow;
        for(int i=0;i<168;i++){
            var g=Activator.CreateInstance(gt);
            Action<string,object> set=(name,v)=>gt.GetField(name).SetValue(g,v);
            var slug="upgrade-"+i;
            set("Slug",slug);set("Title","Fixture "+i);set("Key","free:"+slug);set("Lang","en-US");
            set("Active",true);set("Eligible",true);set("Permanent",true);set("End",DateTimeOffset.MaxValue);
            var code=i<7?"defer":i<15?"legacy":i==15?"client":i<165?"region":"owned";
            pt.GetMethod("Remember",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(prefs,new object[]{g,code,"old",now});
            if(i<165)plans[slug].GetType().GetField("Reader").SetValue(plans[slug],0);
            items.Add(g);
        }
        Func<IList> plan=()=>(IList)pt.GetMethod("UpgradePlan").Invoke(prefs,new object[]{items});
        var q=plan();
        Check(q.Count==16,"168 synthetic records, 149 restricted and 3 owned excluded");
        var first=(Task)type.GetMethod("UpgradeBatch").Invoke(form,new object[]{q});
        while(!first.IsCompleted && outcomes.Count<5)await Task.Delay(100);
        type.GetMethod("Abort").Invoke(form,null);
        await first;
        var remaining=plan();
        Check(!form.Visible && outcomes.Count==5 && remaining.Count==11,"interrupt after five records, eleven still eligible to resume");
        await (Task)type.GetMethod("UpgradeBatch").Invoke(form,new object[]{remaining});
        Check((bool)type.GetProperty("Completed").GetValue(form,null) && !form.Visible,"hidden upgrade reached end of queue");
        Check(visited.SetEquals(Enumerable.Range(0,16)) && outcomes.Count==16,"only sixteen intended slugs opened");
        Check(clicks==0 && unexpected==0,"no clicks, checkout, downloads or protocol calls");
        Check(outcomes.Count(x=>x.EndsWith("/owned"))==6 && outcomes.Count(x=>x.EndsWith("/available"))==4,"six repeated ownership controls verified and four synthetic offers left for user");
        Check(outcomes.Contains("upgrade-14/region") && outcomes.Contains("upgrade-15/client"),"region and client stay separate");
        var unresolved=new HashSet<string>();
        for(int i=10;i<=13;i++){
            var entry=plans["upgrade-"+i];unresolved.Add((string)entry.GetType().GetField("Reason").GetValue(entry));
        }
        Check(unresolved.Count==4,"four distinct reasons retained for ambiguous, price, paid and blocked offers");
        Check(plan().Count==0,"no automatic repeat on next startup");
    }
}
