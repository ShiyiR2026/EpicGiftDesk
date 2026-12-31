using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;

internal static class Proof {
    static Assembly app;
    static string root;
    static void Require(bool passed,string name){
        if(!passed)throw new InvalidOperationException(name);
        Console.WriteLine("PASS "+name);
    }
    [STAThread] public static int Main(string[] args){
        try{
            app=Assembly.LoadFrom(args[0]);
            root=args[1];
            var boot=app.GetType("EpicGift.Boot",true);
            boot.GetMethod("LoadSdk").Invoke(null,null);
            boot.GetMethod("Prepare").Invoke(null,null);
            return Run();
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static int Run(){
        int result=1;
        var type=app.GetType("EpicGift.StoreWindow",true);
        var prefs=Activator.CreateInstance(app.GetType("EpicGift.Prefs",true));
        var form=(Form)Activator.CreateInstance(type,new object[]{prefs,null,(Action)delegate{}});
        form.ShowInTaskbar=false;
        form.Opacity=0;
        form.Shown+=async delegate {
            try{
                var flow=Check(form,type);
                if(await Task.WhenAny(flow,Task.Delay(32000))!=flow)throw new TimeoutException();
                await flow;
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{form.Close();}
        };
        Application.Run(form);
        return result;
    }
    static async Task Check(Form form,Type type){
        string profile=Path.Combine(root,"profile"),folder=Path.Combine(root,"download-area");
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS","--disable-background-networking --disable-component-update --disable-sync --no-first-run");
        await (Task)type.GetMethod("Init").Invoke(form,new object[]{profile});
        var web=(CoreWebView2)type.GetField("web",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);
        Console.WriteLine("Runtime "+web.Environment.BrowserVersionString);
        Require(web.Profile.ProfilePath.StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase),"isolated browser profile");
        try{
            web.Profile.DefaultDownloadFolderPath=folder;
            Require(web.Profile.DefaultDownloadFolderPath.TrimEnd('\\').Equals(folder,StringComparison.OrdinalIgnoreCase),"isolated download directory");
        }catch(System.Runtime.InteropServices.COMException e){
            if(e.ErrorCode!=unchecked((int)0x8007109C))throw;
            Console.WriteLine("AppContainer denies profile-wide folder setting. Test will set per-event path after observing the production cancellation.");
        }
        string protocol="epicgift-proof-"+Guid.NewGuid().ToString("N");
        using(var key=Registry.ClassesRoot.OpenSubKey(protocol)){
            Require(key==null,"new mock URI scheme unregistered");
        }
        string origin="https://store.epicgames.com";
        int intercepted=0,speculative=0,networkBlocked=0,downloads=0,blocked=0,top=0,frame=0,popups=0,custom=0,deniedCustom=0;
        ulong mainId=0,frameId=0;
        bool mainStopped=false,frameStopped=false;
        var clientTarget=type.GetMethod("ClientTarget", BindingFlags.Static|BindingFlags.NonPublic);
        foreach(string address in new[]{"com.epicgames.launcher://store","epicgameslauncher://apps/demo","ms-windows-store://test","intent://test"})
            Require((bool)clientTarget.Invoke(null,new object[]{address}),"classification only: "+new Uri(address).Scheme);
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(s,e)=>{
            var uri=new Uri(e.Request.Uri);
            Console.WriteLine("Offline interception: "+uri.AbsolutePath+" type="+e.ResourceContext);
            intercepted++;
            if(uri.AbsolutePath.EndsWith(".msi") || uri.AbsolutePath.EndsWith("/download")){
                speculative++;
                if(e.Response!=null && e.Response.StatusCode>=400){
                    networkBlocked++;
                    Console.WriteLine("Pre-existing block response "+e.Response.StatusCode);
                    return;
                }
            }
            bool body=uri.AbsolutePath=="/p/proof";
            bool file=uri.AbsolutePath=="/harmless-attachment";
            string payload=body?"<!doctype html><meta charset='utf-8'><h1>Offline test</h1>":file?"offline text fixture":"<!doctype html><h1>Mock forbidden URL was rendered</h1><script>window.parent.mockRendered=true</script>";
            string headers=file?"Content-Type: text/plain\r\nContent-Disposition: attachment; filename=\"proof.txt\"\r\n":"Content-Type: text/html; charset=utf-8\r\n";
            var stream=new MemoryStream(Encoding.UTF8.GetBytes(payload));
            e.Response=web.Environment.CreateWebResourceResponse(stream,200,"OK",headers+"Cache-Control: no-store");
        };
        web.DownloadStarting+=(s,e)=>{
            downloads++;
            bool original=e.Cancel && e.Handled;
            if(original)blocked++;
            Console.WriteLine("Attachment #"+downloads+": production Cancel="+e.Cancel+", Handled="+e.Handled+" scheme="+new Uri(e.DownloadOperation.Uri).Scheme);
            // Observe the production event first. Refuse unconditionally if the production handler ever fails.
            e.Cancel=true;e.Handled=true;
            e.ResultFilePath=Path.Combine(folder,"proof-"+downloads+".txt");
        };
        web.NavigationStarting+=(s,e)=>{
            Console.WriteLine("NavigationStarting "+new Uri(e.Uri).AbsolutePath+" Cancel="+e.Cancel);
            if(e.Uri==origin+"/download" && e.Cancel){top++;mainId=e.NavigationId;}
            if(e.Uri.StartsWith(protocol+":")){custom++;if(e.Cancel)deniedCustom++;e.Cancel=true;}
            if(e.Uri==origin+"/download" && !e.Cancel)e.Cancel=true;
        };
        web.FrameNavigationStarting+=(s,e)=>{
            Console.WriteLine("FrameNavigationStarting "+new Uri(e.Uri).AbsolutePath+" Cancel="+e.Cancel);
            if(e.Uri.Contains("mock.msi")){if(e.Cancel){frame++;frameId=e.NavigationId;}else e.Cancel=true;}
        };
        web.NewWindowRequested+=(s,e)=>{
            Console.WriteLine("NewWindowRequested "+new Uri(e.Uri).AbsolutePath+" Handled="+e.Handled);
            if(e.Uri.Contains("mock.msi")){if(e.Handled)popups++;e.Handled=true;}
        };
        web.LaunchingExternalUriScheme+=(s,e)=>{
            Console.WriteLine("LaunchingExternalUriScheme mock Cancel="+e.Cancel);
            if(e.Uri.StartsWith(protocol+":")){custom++;if(e.Cancel)deniedCustom++;}
            e.Cancel=true;
        };
        var ready=new TaskCompletionSource<bool>();
        web.NavigationCompleted+=(s,e)=>{
            if(mainId!=0 && e.NavigationId==mainId){
                mainStopped=!e.IsSuccess;
                Console.WriteLine("Main page navigation result "+e.WebErrorStatus);
            }
        };
        web.FrameNavigationCompleted+=(s,e)=>{
            if(frameId!=0 && e.NavigationId==frameId){
                frameStopped=!e.IsSuccess;
                Console.WriteLine("Frame navigation result "+e.WebErrorStatus+" IsSuccess="+e.IsSuccess);
            }
        };
        web.NavigationCompleted+=(s,e)=>{if(e.IsSuccess && web.Source==origin+"/p/proof")ready.TrySetResult(true);};
        web.Navigate(origin+"/p/proof");
        await ready.Task;
        await Task.Delay(250);
        Require(intercepted>0 && (await web.ExecuteScriptAsync("document.querySelector('h1').innerText"))=="\"Offline test\"","only in-memory page loaded");
        web.Navigate(origin+"/harmless-attachment");
        await Task.Delay(1200);
        await web.ExecuteScriptAsync("(()=>{const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['test'],{type:'text/plain'}));a.download='mockproof.txt';document.body.append(a);a.click()})()");
        await Task.Delay(1200);
        await web.ExecuteScriptAsync("(()=>{const i=document.createElement('iframe');i.src='/mock.msi';document.body.append(i);})()");
        await Task.Delay(400);
        await web.ExecuteScriptAsync("window.open('/mock.msi','_blank')");
        await Task.Delay(400);
        web.Navigate(origin+"/download");
        await Task.Delay(500);
        await web.ExecuteScriptAsync("location.href='"+protocol+"://noop'");
        await Task.Delay(1200);
        Console.WriteLine("Document URL "+web.Source+" mainStopped="+mainStopped+" frameStopped="+frameStopped);
        Console.WriteLine("Iframe URL "+await web.ExecuteScriptAsync("document.querySelector('iframe')?.contentWindow?.location?.href"));
        string noRender=await web.ExecuteScriptAsync("!window.mockRendered");
        Console.WriteLine("Installer iframe payload suppressed="+noRender);
        Console.WriteLine("Events: attachments="+downloads+", blocked="+blocked+", main="+top+", frame="+frame+", popup="+popups+", custom="+custom+", custom canceled="+deniedCustom+", speculative intercepted events="+speculative+", production network blocks="+networkBlocked);
        Require(downloads==2 && blocked==downloads,"all actual DownloadStarting events canceled before test fallback");
        Require(Directory.GetFileSystemEntries(folder).Length==0,"no files in isolated download directory");
        Require(top>=1 && frame>=1 && mainStopped && web.Source==origin+"/p/proof","download navigation canceled, original page retained");
        Require(noRender=="true" && (frameStopped || networkBlocked>0),"installer iframe rendered no payload");
        Require(speculative==networkBlocked,"all observed speculative installer requests intercepted by production code");
        if(popups>0)Console.WriteLine("PASS installer pop-up handled");
        else Console.WriteLine("No popup event observed.");
        Require(custom>=1 && custom==deniedCustom,"mock external protocol canceled");
        if(custom==0)Console.WriteLine("No mock protocol event observed. Classification verified only.");
    }
}
