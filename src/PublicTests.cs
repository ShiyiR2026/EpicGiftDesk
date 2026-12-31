using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EpicGift {
internal static partial class Tests {
    static void PublicChecks(string folder){
        var p=Data.Json.Deserialize<Prefs>("{\"Watch\":true,\"WatchFree\":true,\"State\":{\"free:saved-title\":\"pending\"}}");
        p.ApplyPublicDefaults();
        Assert(!p.Monitoring && p.State.Count==1 && p.PublicGuide==0,"old switches opt out, history kept");
        var s=new Dashboard(p);
        s.LocalView();s.ShowGuide(false);
        var main=(Grid)s.Window.FindName("MainArea");
        var online=(Button)s.Window.FindName("All");
        Assert(s.IsLocal && !main.IsEnabled && online.Tag==null,"welcome prevents orders");
        Render(s,folder,"welcome",1030,752);
        Render(s,folder,"welcome-small",810,550);
        Action<Button> click=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        click(s.Guide<Button>("GuideDetails"));
        Assert(s.Guide<StackPanel>("Privacy").Visibility==Visibility.Visible,"privacy page");
        Render(s,folder,"privacy",1020,710);
        click(s.Guide<Button>("GuideOffline"));
        Assert(main.IsEnabled && !((CheckBox)s.Window.FindName("Auto")).IsEnabled &&
            !((CheckBox)s.Window.FindName("AutoFree")).IsEnabled && !((Button)s.Window.FindName("Login")).IsEnabled,"local-only mode");
        Assert(s.IsLocal && !p.Monitoring && p.PublicGuide==0 && online.Tag==null,"offline does not opt in");
        Render(s,folder,"local",1030,752);
        click(online);
        Assert(!main.IsEnabled && s.IsLocal,"reopen before connecting");
        click(s.Guide<Button>("GuideOffline"));
        p.PublicGuide=40;p.Watch=true;
        var loaded=Data.Json.Deserialize<Prefs>(Data.Json.Serialize(p));loaded.ApplyPublicDefaults();
        Assert(loaded.Watch && !loaded.WatchFree,"remember only explicit 4.0 settings");
        var one=StoreWindow.MockGame("mock-public");
        var pending=StoreWindow.MockGame("mock-review");
        p.State[pending.Key]="pending";
        var approval=s.MakeConfirmation(new List<Game>{one,pending},false);
        var autob=s.MakeConfirmation(null,true);
        Assert(((DockPanel)approval.Content).Children.Count==2 && autob.Title=="自动领取设置","order/schedule confirmation");
        foreach(var w in new[]{approval,autob}){
            var root=(FrameworkElement)w.Content;
            root.Measure(new Size(550,640));int h=(int)Math.Ceiling(root.DesiredSize.Height);
            root.Arrange(new Rect(0,0,550,h));root.UpdateLayout();
            var bmp=new RenderTargetBitmap(550,h,96,96,PixelFormats.Pbgra32);
            var bg=new DrawingVisual();using(var d=bg.RenderOpen()){d.DrawRectangle(w.Background,null,new Rect(0,0,550,h));}
            bmp.Render(bg);bmp.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(Path.Combine(folder,w==approval?"confirm.png":"automatic.png")))png.Save(file);
            w.Close();
        }
        s.Window.Close();
        Console.WriteLine("Public 4.0: welcome, no legacy consent, offline mode, privacy and order previews passed.");
    }
}
}
