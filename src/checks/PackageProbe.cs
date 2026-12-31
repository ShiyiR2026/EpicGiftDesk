using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// Operate on synthetic settings. Never call the release program's Main, Save or Load.
internal static class PackageProbe {
    static void Check(bool condition,string message){
        if(!condition)throw new InvalidOperationException(message);
        Console.WriteLine("PASS "+message);
    }
    [STAThread] public static int Main(string[] args){
        try{
            var path=Path.GetFullPath(args[0]);
            var asm=Assembly.LoadFrom(path);
            var boot=asm.GetType("EpicGift.Boot",true);
            try{
                boot.GetMethod("LoadSdk").Invoke(null,null);
            }catch(TargetInvocationException exc){
                var ex=exc.GetBaseException() as InvalidDataException;
                if(args[1]=="valid" || ex==null)throw;
                Check(ex.Message.Contains(args[1]),"rejected "+args[1]);
                return 0;
            }
            Check(args[1]=="valid" && asm.GetName().Version.ToString()=="4.0.1.0","version and DLL hashes");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var pt=asm.GetType("EpicGift.Prefs",true);
            var prefs=Activator.CreateInstance(pt);
            foreach(var k in new[]{"Watch","WatchFree"})pt.GetField(k).SetValue(prefs,true);
            var dt=asm.GetType("EpicGift.Dashboard",true);
            var d=Activator.CreateInstance(dt,new[]{prefs});
            var w=(Window)dt.GetField("Window").GetValue(d);
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            ((Task)dt.GetMethod("BeginPublic",flags).Invoke(d,null)).GetAwaiter().GetResult();
            var main=(Grid)w.FindName("MainArea");
            var guide=(Grid)dt.GetField("guide",flags).GetValue(d);
            Check(!main.IsEnabled && guide!=null && !(bool)pt.GetProperty("Monitoring").GetValue(prefs,null),"legacy automation off and guide open");
            var button=(Button)guide.FindName("GuideOffline");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            Check(main.IsEnabled && !((Button)w.FindName("Login")).IsEnabled && !((CheckBox)w.FindName("AutoFree")).IsEnabled
                  && !((CheckBox)w.FindName("Auto")).IsEnabled && ((StackPanel)w.FindName("Cards")).Children.Count>0,"offline catalog and controls");
            w.Close();
            boot.GetMethod("Prepare").Invoke(null,null);
            var sdk=AppDomain.CurrentDomain.GetAssemblies().Single(x=>x.GetName().Name=="Microsoft.Web.WebView2.Core");
            Check(string.Equals(sdk.Location,Path.Combine(Path.GetDirectoryName(path),"deps","Microsoft.Web.WebView2.Core.dll"),StringComparison.OrdinalIgnoreCase),"bundled SDK resolved from app folder");
            app.Shutdown();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
