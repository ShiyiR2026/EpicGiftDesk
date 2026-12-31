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
internal static class QueueProbe {
    static Assembly assembly;
    static string root;
    static readonly List<string> outcomes=new List<string>();
    static readonly HashSet<string> inLibrary=new HashSet<string>();
    static readonly List<string> calls=new List<string>();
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
        var record=Delegate.CreateDelegate(cb,typeof(QueueProbe).GetMethod("Note",BindingFlags.NonPublic|BindingFlags.Static));
        using(var form=(Form)Activator.CreateInstance(type,new object[]{prefs,record,(Action)delegate{}})){
            form.ShowInTaskbar=false;form.Opacity=0;
            form.Shown+=async delegate{
                try{
                    var run=Test(form,type);
                    if(await Task.WhenAny(run,Task.Delay(85000))!=run)throw new TimeoutException("queue timeout");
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
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS","--disable-background-networking --disable-component-update --disable-sync --no-first-run");
        await (Task)type.GetMethod("Init").Invoke(form,new object[]{profile});
        var web=(CoreWebView2)type.GetField("web",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);
        Check(web.Profile.ProfilePath.StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase),"isolated browser profile");
        int download=0,protocol=0,unwanted=0,checkout=0;
        web.DownloadStarting+=(s,e)=>{download++;e.Cancel=true;e.Handled=true;};
        web.LaunchingExternalUriScheme+=(s,e)=>{protocol++;e.Cancel=true;};
        web.WebResourceRequested+=(s,e)=>{
            if(e.Response!=null)return;
            var u=new Uri(e.Request.Uri);string path=u.AbsolutePath;
            string page="<!DOCTYPE html><meta charset='utf-8'>";
            if(path.StartsWith("/p/")){
                string slug=path.Substring(3);
                if(slug=="restricted")unwanted++;
                page+="<h1>Test "+slug+"</h1><main><div>Base Game</div><div>Free</div><button data-testid='purchase-cta-button' onclick='ask()'>"+(inLibrary.Contains(slug)?"In Library":"Get")+"</button></main>";
                page+="<div id='webPurchaseContainer'></div><script>function ask(){const f=document.createElement('iframe');f.width=660;f.height=430;f.src='/purchase?offers=1-group-"+slug+"&id="+slug+"';document.getElementById('webPurchaseContainer').appendChild(f);}</script>";
                if(slug=="alpha")page+="<section><div>Bundle</div><div>Free</div><button data-testid='purchase-cta-button' onclick=\"location.href='/unwanted'\">Get</button></section>";
            }else if(path=="/purchase"){
                string slug=u.Query.Split('=').Last();
                if(u.Query.StartsWith("?receipt=")){
                    calls.Add(slug);inLibrary.Add(slug);
                    page+="<div role='dialog'><h2>是否下载了 Epic 客户端？</h2><button onclick=\"location.href='/unwanted'\">已下载</button><button onclick=\"location.href='/unwanted'\">下载 Epic 客户端</button></div>";
                }else{
                    checkout++;
                    page+="<div id='purchase-app'><div class='payment-item'><span class='payment-item__title'>Test "+slug+"</span></div>"+
                        "<div><span>Total</span> <span class='payment-price__value'>"+(slug=="paid"?"$4.99":"$0.00")+"</span></div>"+
                        "<button class='payment-order-confirm__btn' onclick=\"location.href='/purchase?receipt="+slug+"'\">Place Order</button></div>";
                }
            }else if(path=="/unwanted")unwanted++;
            e.Response=web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(page)),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        var gameType=assembly.GetType("EpicGift.Game");
        var batch=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(gameType));
        foreach(string slug in new[]{"alpha","beta","paid","after","restricted","forgotten","client","pending"}){
            var g=Activator.CreateInstance(gameType);
            Action<string,object> field=(name,v)=>gameType.GetField(name).SetValue(g,v);
            field("Title","Test "+slug);field("Slug",slug);field("Key","free:"+slug);field("Lang","en-US");
            field("Eligible",true);field("Active",true);field("Start",DateTimeOffset.MinValue);field("End",DateTimeOffset.MaxValue);batch.Add(g);
        }
        Type pt=prefs.GetType();
        Type entry=assembly.GetType("EpicGift.Entry");
        var states=(IDictionary)pt.GetField("State").GetValue(prefs);
        var history=(IList)pt.GetField("Entries").GetValue(prefs);
        Action<string,string> seed=(slug,msg)=>{
            var row=Activator.CreateInstance(entry);
            states["free:"+slug]="manual";
            entry.GetField("Key").SetValue(row,"free:"+slug);
            entry.GetField("Code").SetValue(row,"manual");
            entry.GetField("Detail").SetValue(row,msg);
            history.Add(row);
        };
        seed("alpha","多个商品按钮，无法确定本体，未点获取，已跳过");
        seed("restricted","当前地区或平台不可用，已跳过");
        states["free:forgotten"]="manual";states["free:client"]="client";states["free:pending"]="pending";
        pt.GetField("Watch").SetValue(prefs,true);
        pt.GetMethod("ImportReviews").Invoke(prefs,null);
        Func<bool,bool,IList> plan=(auto,review)=>(IList)pt.GetMethod("Plan").Invoke(prefs,new object[]{batch,auto,review});
        Func<IList,string[]> names=list=>list.Cast<object>().Select(g=>(string)gameType.GetField("Slug").GetValue(g)).ToArray();
        var read=plan(false,true);
        Check(names(read).SequenceEqual(new[]{"pending","alpha","forgotten","client"}),"history queue excludes restricted and new titles");
        inLibrary.Add("client");
        await (Task)type.GetMethod("ReviewBatch").Invoke(form,new object[]{read});
        Check(checkout==0 && calls.Count==0 && unwanted==0 &&
            outcomes.SequenceEqual(new[]{"pending/pending","alpha/available","forgotten/available","client/owned"}),"batch review: no Get, launch or checkout");
        Check(names(plan(true,false)).SequenceEqual(new[]{"alpha","beta","paid","after"}),"only known due pre-Get retries keep automatic eligibility");
        Check(names(plan(false,false)).SequenceEqual(new[]{"alpha","beta","paid","after","forgotten"}),"explicit batch may claim clearly available legacy item");
        outcomes.Clear();
        pt.GetMethod("Remember",BindingFlags.NonPublic|BindingFlags.Instance)
            .Invoke(prefs,new object[]{batch[0],"defer","test",DateTimeOffset.UtcNow.AddDays(-4)});
        var ready=plan(true,false);
        Check(names(ready).SequenceEqual(new[]{"alpha","beta","paid","after"}),"expired pre-click retry is automatically scheduled");
        await (Task)type.GetMethod("Run").Invoke(form,new object[]{ready,false});
        Console.WriteLine("Observed "+String.Join(",",outcomes));
        Check(calls.SequenceEqual(new[]{"alpha","beta"}),"each of two distinct zero orders submitted once");
        Check(outcomes.SequenceEqual(new[]{"alpha/pending","alpha/success","beta/pending","beta/success","paid/manual"}),"individual ownership verified, paid order and subsequent queue stopped");
        Check(download==0 && protocol==0 && unwanted==0,"no launcher choice clicked, no file download, no external URI");
        Check(checkout==3 && names(plan(true,false)).SequenceEqual(new[]{"after"}),"no duplicate orders on replan");
    }
}
