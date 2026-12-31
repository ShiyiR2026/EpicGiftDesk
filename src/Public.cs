using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;

namespace EpicGift {
internal partial class Dashboard {
    Grid guide;
    bool localOnly,confirming;
    bool Blocked {get{return guide!=null || confirming;}}
    internal bool IsLocal {get{return localOnly;}}
    internal T Guide<T>(string name) where T:class {return (T)guide.FindName(name);}
    internal void LocalView(){
        localOnly=true;
        prefs.Watch=prefs.WatchFree=false;
        auto.IsChecked=autoFree.IsChecked=false;
        feed=new Inventory(prefs.Region).Preload(DateTimeOffset.UtcNow,false);
        info="离线浏览  ·  目录快照来自 2026 年 12 月 31 日。联网后可刷新活动、登录和核价。";
        Draw();
    }
    static bool RuntimeAvailable(){
        try{
            Boot.Prepare();
            return !String.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }catch{return false;}
    }
    const string RuntimeMessage="未检测到 Microsoft Edge WebView2 Runtime，可先离线浏览。请通过微软官网获取 x64 运行时，再重新打开助手。";
    async Task GoOnline(){
        localOnly=false;info="";
        bool proceed=await Upgrade();
        if(closing)return;
        timer.Start();await Refresh(proceed && prefs.Monitoring,true);
    }
    async Task BeginPublic(){
        prefs.ApplyPublicDefaults();
        if(prefs.PublicGuide!=40){
            LocalView();ShowGuide(false);return;
        }
        if(!RuntimeAvailable()){
            LocalView();info=RuntimeMessage;Draw();return;
        }
        await GoOnline();
    }
    void CloseGuide(){
        if(guide==null)return;
        Find<Grid>("Stage").Children.Remove(guide);guide=null;
        Find<Grid>("MainArea").IsEnabled=true;
        Draw();
    }
    internal void ShowGuide(bool help){
        if(guide!=null || Busy)return;
        guide=(Grid)XamlReader.Parse(Data.Resource("Welcome.xaml"));
        Find<Grid>("Stage").Children.Add(guide);
        Find<Grid>("MainArea").IsEnabled=false;
        var details=Guide<Button>("GuideDetails");
        var online=Guide<Button>("GuideOnline");
        var offline=Guide<Button>("GuideOffline");
        Action<bool> flip=privacy=>{
            Guide<TextBlock>("GuideTitle").Text=privacy?"隐私与风险说明":"先浏览，再决定是否领取";
            Guide<StackPanel>("Basics").Visibility=privacy?Visibility.Collapsed:Visibility.Visible;
            Guide<StackPanel>("Privacy").Visibility=privacy?Visibility.Visible:Visibility.Collapsed;
            details.Content=privacy?"返回使用指南":"隐私与风险说明";
            Guide<ScrollViewer>("GuideScroll").ScrollToTop();
        };
        flip(help);
        details.Click+=delegate{flip(Guide<StackPanel>("Privacy").Visibility!=Visibility.Visible);};
        offline.Click+=delegate{CloseGuide();};
        if(help){online.Content="知道了";offline.Visibility=Visibility.Collapsed;}
        online.Click+=async delegate{
            if(help){CloseGuide();return;}
            var error=Guide<TextBlock>("GuideError");
            if(!RuntimeAvailable()){
                error.Text=RuntimeMessage;error.Visibility=Visibility.Visible;
                Guide<ScrollViewer>("GuideScroll").ScrollToBottom();return;
            }
            prefs.Watch=prefs.WatchFree=false;prefs.PublicGuide=40;
            if(!Save()){
                prefs.PublicGuide=0;error.Text=info;error.Visibility=Visibility.Visible;
                Guide<ScrollViewer>("GuideScroll").ScrollToBottom();return;
            }
            CloseGuide();await GoOnline();
        };
        if(help)online.Focus();else offline.Focus();
    }
    // Bind all descriptions and actions to the same displayed list, not to a later refresh.
    internal Window MakeConfirmation(List<Game> games,bool permanent){
        bool schedule=games==null;
        string group=permanent?"长期免费":"限时免费";
        int count=schedule?0:games.Count(g=>!prefs.ReadOnlyCheck(g));
        var w=new Window{Title=schedule?"自动领取设置":"核对本次领取",ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
            Width=Math.Min(564,SystemParameters.WorkArea.Width),SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Color("#131D2A"),Foreground=White,FontFamily=Window.FontFamily,FontSize=14};
        var root=new DockPanel{Margin=new Thickness(24,20,24,21)};
        var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        var cancel=new Button{Content="取消",IsCancel=true,Style=(Style)Window.FindResource(typeof(Button)),Margin=new Thickness(0,0,10,0)};
        var confirm=new Button{Content=schedule?"开启并检查":"确认核价领取",Style=(Style)Window.FindResource("Accent")};
        confirm.Click+=delegate{w.DialogResult=true;};
        controls.Children.Add(cancel);controls.Children.Add(confirm);
        DockPanel.SetDock(controls,Dock.Bottom);root.Children.Add(controls);
        var body=new StackPanel();
        body.Children.Add(Text(schedule?"开启「自动领取"+group+"」？":"核价领取 "+count+" 款，查库 "+(games.Count-count)+" 款",21,White,true));
        Action<string,Brush> line=(s,b)=>{
            var t=Text(s,14,b);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=22;t.Margin=new Thickness(0,10,0,0);body.Children.Add(t);
        };
        line(schedule?"开启后立即检查，以后在启动时及运行期间约每 6 小时检查。覆盖本轮联网查到的全部"+group+"游戏，不受当前搜索或分页限制。":
            "本次仅处理下列游戏。会在已登录的 Epic 账号上逐款核对名称、本体和结算总额。",Dim);
        if(!schedule){
            var list=new ListBox{Margin=new Thickness(0,13,0,0),Background=Color("#0C1420"),BorderThickness=new Thickness(0),MaxHeight=176,Padding=new Thickness(6)};
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            foreach(var g in games){
                bool read=prefs.ReadOnlyCheck(g);
                var name=Text((read?"只查库     ":"核价领取  ")+g.Title,13,read?Dim:Mint);
                name.ToolTip=g.Title;name.MaxWidth=445;name.Margin=new Thickness(3,3,0,3);
                list.Items.Add(name);
            }
            body.Children.Add(list);
        }
        line("确认后，助手可自动提交总额为零的单款订单，不下载或安装游戏。请确认当前账号正确。遇到验证码或协议，请本人处理。",White);
        line(schedule?"存在误判和账号受限风险。关闭开关或退出可停止后续操作，已提交订单无法撤回。":"第三方工具可能误判或触发商城限制。已提交的订单无法由助手撤回。",Gold);
        root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(120,SystemParameters.WorkArea.Height-155)});
        w.Content=root;
        w.ContentRendered+=delegate{cancel.Focus();};return w;
    }
    bool Confirm(List<Game> games,bool permanent=false){
        if(localOnly || Blocked || closing || Busy)return false;
        confirming=true;
        try{var d=MakeConfirmation(games,permanent);d.Owner=Window;return d.ShowDialog()==true;}
        finally{confirming=false;}
    }
}
}
