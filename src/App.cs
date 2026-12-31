using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Web.WebView2.Core;

[assembly: AssemblyVersion("4.0.1.0")]
[assembly: AssemblyFileVersion("4.0.1.0")]
[assembly: AssemblyProduct("免费游戏助手")]
[assembly: AssemblyTitle("免费游戏助手 4.0.1 · 非官方工具")]

namespace EpicGift {
internal static class Boot {
    static string sdk;
    static void Verify(string name,string sha){
        var file=Path.Combine(sdk,name);
        if(!File.Exists(file))throw new InvalidDataException("缺少 deps 中的 "+name+"。请完整解压公开版 ZIP，保留原目录结构。");
        using(var input=File.OpenRead(file))
        using(var hash=System.Security.Cryptography.SHA256.Create()){
            if(BitConverter.ToString(hash.ComputeHash(input)).Replace("-","")!=sha)
                throw new InvalidDataException(name+" 校验不一致。请退出并核验压缩包，勿替换单个组件。");
        }
    }
    public static void LoadSdk(){
        sdk=Path.Combine(Path.GetDirectoryName(typeof(Boot).Assembly.Location),"deps");
        Verify("Microsoft.Web.WebView2.Core.dll","98FE2F435D4A3AAAC4B96F4EF11915F12AAAC5BA702214ECA2154F575E3D9D10");
        Verify("WebView2Loader.dll","95A001A77B41C642B63D2D5A583CD868C9782C806F9CC03FF55EE95E46601A23");
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            var id=new AssemblyName(e.Name);
            if(id.Name!="Microsoft.Web.WebView2.Core" || !File.Exists(Path.Combine(sdk,id.Name+".dll")))return null;
            var path=Path.Combine(sdk,id.Name+".dll");
            if(BitConverter.ToString(AssemblyName.GetAssemblyName(path).GetPublicKeyToken())!="2A-8A-B4-80-44-D2-60-1E")return null;
            return Assembly.LoadFrom(path);
        };
    }
    static bool loaderReady;
    public static void Prepare() {
        if(loaderReady)return;
        CoreWebView2Environment.SetLoaderDllFolderPath(sdk);
        loaderReady=true;
    }
    [STAThread] public static void Main(){
        bool created;
        using(var single=new Mutex(true,@"Local\EpicGiftDesk.1",out created)){
            if(!created){MessageBox.Show("限免助手已在运行，请从任务栏打开。");return;}
            try{
                LoadSdk();
                RunDesktop();
            }catch(Exception e){
                MessageBox.Show("免费游戏助手无法启动。\n"+e.GetBaseException().Message,"免费游戏助手 4.0.1");
            }
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void RunDesktop(){
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var model=new Dashboard(Prefs.Load());
                model.Connect();
                app.Run(model.Window);
                GC.KeepAlive(model);
    }
}
internal partial class Dashboard {
    sealed class BatchChoice {
        public List<Game> Items;
        public bool OnlyRead;
    }
    readonly Prefs prefs;
    public readonly Window Window;
    readonly StackPanel cards;
    readonly CheckBox auto, autoFree;
    readonly TextBox search;
    const int PerPage=12;
    int pageIndex;
    bool onlyNew,runAfterScan,automaticRun;
    int toggleVersion;
    CancellationTokenSource scan;
    void Page(int index){
        pageIndex=Math.Max(0,index);Find<ScrollViewer>("Scroll").ScrollToTop();Draw();
    }
    readonly Button[] tabs;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};
    static readonly string[] Names={"中国大陆","中国香港","中国台湾","美国","新西兰","澳大利亚","日本","新加坡","加拿大","英国","德国","法国","韩国"};
    Feed feed;
    StoreWindow store;
    DateTimeOffset due=DateTimeOffset.MaxValue;
    bool refreshing,opening,closing,sample,upgrading,stoppedUpgrade;
    int tab;
    string info="";
    bool Busy {get{return upgrading || opening || (store!=null&&store.Running);}}
    bool Live {get{return feed!=null && feed.Online;}}
    T Find<T>(string name) where T:class {return (T)Window.FindName(name);}
    Button B(string name){return Find<Button>(name);}
    static Brush Color(string hex){
        var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);brush.Freeze();return brush;
    }
    static readonly Brush Dim=Color("#A5B3C6"), Mint=Color("#78EAC3"), White=Color("#F3F7FC"), Gold=Color("#FFCA83");
    static TextBlock Text(string value,double size,Brush color,bool bold=false){
        return new TextBlock{Text=value,FontSize=size,Foreground=color,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    Button Btn(string label,Action onClick,bool primary=false){
        var b=new Button{Content=label,Margin=new Thickness(0,0,9,0),Padding=new Thickness(15,8,15,8)};
        if(primary)b.Style=(Style)Window.FindResource("Accent");
        b.Click+=delegate{onClick();};return b;
    }
    static Border PanelBox(UIElement content){
        return new Border{CornerRadius=new CornerRadius(13),Background=Color("#172230"),BorderBrush=Color("#283749"),
            BorderThickness=new Thickness(1),Padding=new Thickness(18),Margin=new Thickness(0,0,0,14),Child=content};
    }
    public Dashboard(Prefs p){
        prefs=p;prefs.ApplyPublicDefaults();
        Window=(Window)XamlReader.Parse(Data.Resource("Main.xaml"));
        Window.MaxHeight=SystemParameters.WorkArea.Height;
        Window.MinWidth=Math.Min(Window.MinWidth,SystemParameters.WorkArea.Width);
        Window.MinHeight=Math.Min(Window.MinHeight,SystemParameters.WorkArea.Height);
        Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width);
        Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height);
        if(SystemParameters.WorkArea.Width<825 || SystemParameters.WorkArea.Height<550) {
            double factor=Math.Min(SystemParameters.WorkArea.Width/830,(SystemParameters.WorkArea.Height-32)/520);
            ((Grid)Window.Content).LayoutTransform=new ScaleTransform(factor,factor);
        }
        cards=Find<StackPanel>("Cards");auto=Find<CheckBox>("Auto");
        autoFree=Find<CheckBox>("AutoFree");search=Find<TextBox>("Search");
        tabs=new[]{B("Current"),B("Deals"),B("Forever"),B("Upcoming"),B("History"),B("Demos")};
        auto.IsChecked=prefs.Watch;autoFree.IsChecked=prefs.WatchFree;
        for(int i=0;i<tabs.Length;i++){
            int k=i; tabs[i].Click+=delegate{tab=k;Page(0);};
        }
        B("Prev").Click+=delegate{Page(pageIndex-1);};
        B("Next").Click+=delegate{Page(pageIndex+1);};
        B("First").Click+=delegate{Page(0);};
        B("Last").Click+=delegate{Page(Math.Max(0,Filtered().Count-1)/PerPage);};
        B("Pending").Click+=delegate{onlyNew=!onlyNew;Page(0);};
        search.TextChanged+=delegate{Page(0);};
        B("ClearSearch").Click+=delegate{search.Clear();search.Focus();};
        B("Help").Click+=delegate{ShowGuide(true);};
        B("Refresh").Click+=async delegate{
            if(localOnly){ShowGuide(false);return;}
            if(refreshing){if(scan!=null)scan.Cancel();return;}
            await Refresh(false);
        };
        B("All").Click+=async delegate{
            if(localOnly){ShowGuide(false);return;}
            if(upgrading){stoppedUpgrade=true;if(store!=null)store.Abort();return;}
            if(Busy){if(store!=null && store.Ready)store.Raise();return;}
            // Use the exact action and queue shown, even if a cooldown expires before the click.
            var choice=B("All").Tag as BatchChoice;
            if(choice!=null)await Start(null,false,choice);
        };
        B("Site").Click+=async delegate{await Browse(tab==1?ShelfView.Address(true,0):Catalog.Free,true);};
        B("Login").Click+=async delegate{await Browse(Catalog.Login,false);};
        B("Region").Click+=delegate{RegionMenu();};
        B("More").Click+=delegate{Extras();};
        auto.Click+=ToggleAuto;autoFree.Click+=ToggleAuto;
        Window.Closed+=delegate{closing=true;timer.Stop();if(scan!=null)scan.Cancel();if(store!=null && !store.IsDisposed)store.Close();};
        timer.Tick+=async delegate{
            if(closing||Busy||refreshing||Blocked||localOnly)return;
            if(prefs.Monitoring && DateTimeOffset.UtcNow>=due){
                if(store!=null && store.Ready && store.Visible){info="商城窗口仍在使用。关闭该窗口后自动检查将继续。";Draw();return;}
                await Refresh(true);
            }else if(!prefs.Monitoring && feed!=null && feed.Online && (DateTimeOffset.UtcNow-feed.Checked)>TimeSpan.FromHours(6)
                && Window.WindowState!=WindowState.Minimized && Window.IsActive)await Refresh(false);
            else Draw();
        };
    }
    async void ToggleAuto(object sender,RoutedEventArgs args){
        var choice=(CheckBox)sender;
        if(choice.IsChecked==true && !Confirm(null,choice==autoFree)){choice.IsChecked=false;return;}
        int version=++toggleVersion;
        prefs.Watch=auto.IsChecked==true;prefs.WatchFree=autoFree.IsChecked==true;
        if(!Save()){prefs.Watch=prefs.WatchFree=false;auto.IsChecked=autoFree.IsChecked=false;}
        if(automaticRun && store!=null && store.Running && ((CheckBox)sender).IsChecked!=true)store.Abort();
        if(!prefs.Monitoring){
            due=DateTimeOffset.MaxValue;runAfterScan=false;
            if(store!=null && store.Running)store.Abort();Draw();return;
        }
        if(refreshing){runAfterScan=true;Draw();return;}
        await Task.Delay(900);
        if(version!=toggleVersion || !prefs.Monitoring || closing)return;
        if(Busy){due=DateTimeOffset.UtcNow.AddMinutes(1);Draw();return;}
        if(Live && (DateTimeOffset.UtcNow-feed.Checked).Duration()<TimeSpan.FromMinutes(5)){
            Reschedule();Draw();await Start(null,true);
        }else await Refresh(true);
    }
    public void Connect(){
        bool started=false;
        Window.Loaded+=async delegate{if(started)return;started=true;await BeginPublic();};
    }
    async Task<bool> Upgrade(){
        if(!prefs.FollowUps.Values.Any(f=>f.Reader<35))return true;
        feed=new Inventory(prefs.Region).Preload(DateTimeOffset.UtcNow);
        var queue=prefs.UpgradePlan(feed.Games);
        if(queue.Count==0)return true;
        upgrading=true;stoppedUpgrade=false;
        try{
            if(!await Ensure(true) || closing)return false;
            await store.UpgradeBatch(queue);
            if(closing)return false;
            if(stoppedUpgrade){info="已停止升级查库，未下单。下次打开会继续查剩余记录。";return false;}
            if(!store.Completed){
                if(String.IsNullOrEmpty(info))info=store.ProgressText;
                return false;
            }
            info=Summary(queue,true);
            return true;
        }catch{info="升级查库中断，未下单。下次打开会继续查剩余记录。";return false;}
        finally{
            if(store!=null && !store.IsDisposed)store.Close();
            store=null;upgrading=false;stoppedUpgrade=false;Draw();
        }
    }
    string Summary(List<Game> queue,bool read){
        int owned=queue.Count(g=>prefs.Lookup(g)=="owned"), added=queue.Count(g=>prefs.Lookup(g)=="success");
        int region=queue.Count(g=>prefs.Lookup(g)=="region"), available=queue.Count(g=>prefs.Lookup(g)=="available");
        int later=queue.Count-owned-added-region-available;
        return (read?"查库完成，未下单。":"本轮新领 "+added+" 款。")+"已拥有 "+owned+" 款"+
            (region>0?"，地区或平台受限 "+region+" 款":"")+(later>0?"，待复查 "+later+" 款":"")+
            (available>0?"，另有 "+available+" 款可点「一键处理」领取":"")+"。";
    }
    public void Preview(Feed f,int t) {sample=true;feed=f;tab=t;Draw();}
    bool Save(){
        try{prefs.Save();return true;}catch{info="无法保存本地设置，请检查文件夹写入权限。";return false;}
    }
    void Open(string url){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u) || u.Scheme!="https" || u.Host!="store.epicgames.com" || StoreWindow.ClientTarget(url))return;
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch{info="无法打开链接，请检查默认浏览器。";Draw();}
    }
    void RegionMenu(){
        var menu=new ContextMenu();
        for(int i=0;i<Names.Length;i++){
            var code=Catalog.Regions[i];
            var item=new MenuItem{Header=Names[i]+"   "+code,IsChecked=prefs.Region==code};
            item.Click+=async delegate{
                if(refreshing||Busy||prefs.Region==code)return;
                prefs.Region=code;Save();feed=null;tab=0;await Refresh(false);
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget=B("Region");menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
    }
    void Extras(){
        var menu=new ContextMenu();
        var tx=new MenuItem{Header="打开 Epic 交易记录",IsEnabled=!localOnly};
        tx.Click+=async delegate{await Browse("https://www.epicgames.com/account/transactions?lang=zh-CN",false);};
        var reset=new MenuItem{Header="清除助手登录状态与本地记录",IsEnabled=!Busy && !refreshing && !localOnly};
        reset.Click+=async delegate{
            if(MessageBox.Show(Window,"将退出助手中的 Epic 账号、停止定时领取并清除本地领取记录。Epic 游戏库不受影响。要继续吗？",
                "清除本机数据",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            prefs.Watch=prefs.WatchFree=false;auto.IsChecked=autoFree.IsChecked=false;
            if(!Save()){Draw();return;}
            if(!await Ensure())return;
            try{await store.ClearSession();prefs.ClearHistory();if(Save())info="已清除助手登录和领取记录。公开目录缓存保留在本机。";}
            catch{info="未能完全清除，请在 Epic 官网页面退出登录。";} Draw();
        };
        var help=new MenuItem{Header="使用说明与隐私"};
        help.Click+=delegate{ShowGuide(true);};
        menu.Items.Add(tx);menu.Items.Add(reset);menu.Items.Add(new Separator());menu.Items.Add(help);
        menu.PlacementTarget=B("More");menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
    }
    async Task<bool> Ensure(bool quiet=false){
        if(opening||closing||localOnly||Blocked)return false;
        if(store!=null && store.Ready)return true;
        opening=true;Draw();
        try{
            Boot.Prepare();
            store=new StoreWindow(prefs,Note,Draw);
            if(quiet){var handle=store.Handle;store.PerformLayout();}
            else store.Show();
            await store.Init(Path.Combine(Data.Root,"WebView2"));
            return store.Ready;
        }catch{
            if(store!=null && !store.IsDisposed)store.Close();
            info="内置浏览器未能启动。请检查 Edge WebView2 Runtime 和本机数据目录写入权限。";
            return false;
        }finally{opening=false;Draw();}
    }
    async Task Browse(string url,bool select){
        if(Busy){if(store!=null && store.Ready)store.Raise();return;}
        if(await Ensure())store.Browse(url,select);
    }
    void Note(Game g,string code,string detail){
        try{prefs.Note(g,code,detail);}catch{
            prefs.Watch=prefs.WatchFree=false;auto.IsChecked=autoFree.IsChecked=false;
            info="本地记录写入失败，已停止自动操作。";Draw();throw;
        }
        if(code=="pending" || (code=="manual" && prefs.ReadOnlyCheck(g)))info=g.Title+"  ·  "+detail;
        else if(code=="success" || code=="owned")info="";
        Draw();
    }
    List<Game> Filtered(){
        if(feed==null)return new List<Game>();
        return Inventory.Select(feed.Games,tab,search.Text,onlyNew && tab<3,prefs);
    }
    async Task Start(string key,bool automatic=false,BatchChoice choice=null){
        if(Busy||Blocked||localOnly||closing||feed==null || (automatic && !Live))return;
        if(automatic && (refreshing || (store!=null && store.Ready && store.Visible))){
            info="商城窗口仍在使用，关闭后将继续自动领取。";due=DateTimeOffset.UtcNow.AddMinutes(1);Draw();return;
        }
        bool readAll=choice!=null && choice.OnlyRead;
        var queue=automatic?Inventory.Scheduled(feed.Games,prefs):
          choice!=null?choice.Items:
          feed.Games.Where(g=>g.Key==key && prefs.Due(g)).Take(1).ToList();
        if(queue.Count==0){if(!automatic)info="当前筛选结果中没有待处理的游戏。";Draw();return;}
        if(!automatic && !readAll && queue.Any(g=>!prefs.ReadOnlyCheck(g)) && !Confirm(queue))return;
        if(!await Ensure() || closing)return;
        if(automatic){
            queue=Inventory.Scheduled(feed.Games,prefs);
            if(!prefs.Monitoring || queue.Count==0){store.Close();return;}
        }
        info="";automaticRun=automatic;
        try{if(readAll)await store.ReviewBatch(queue);else await store.Run(queue,false);}finally{automaticRun=false;}
        if(!closing && store!=null && store.Ready && !store.Running){
            int total=queue.Count(g=>prefs.Lookup(g)=="owned" || prefs.Lookup(g)=="success");
            if(total==queue.Count || store.Completed){
                store.Close();info=Summary(queue,readAll);
            }
        }
        Draw();
    }
    void Reschedule(){
        if(!prefs.Monitoring){due=DateTimeOffset.MaxValue;return;}
        var now=DateTimeOffset.UtcNow;
        due=now.AddHours(6);
        if(feed==null || !feed.Online)due=now.AddMinutes(30);
        else if(prefs.Watch)foreach(var g in feed.Games){
            if(g.Permanent || g.End==DateTimeOffset.MaxValue)continue;
            var change=(g.Active?g.End:g.Start).AddMinutes(3);
            if(change>now && change<due)due=change;
        }
    }
    async Task Refresh(bool run,bool keepInfo=false){
        if(refreshing||Busy||closing||localOnly||Blocked)return;
        refreshing=true;runAfterScan=run;if(!keepInfo)info="";scan=new CancellationTokenSource();
        var loader=new Inventory(prefs.Region);
        feed=loader.Preload(DateTimeOffset.UtcNow);Draw();
        try{
            feed=await loader.Scan(new System.Windows.Interop.WindowInteropHelper(Window).Handle,
                f=>{if(!closing){feed=f;Draw();}},scan.Token);
        }catch(OperationCanceledException){
            feed=loader.Publish(null);
            feed.Partial=true;feed.Warning="已停止刷新。内置目录仍可浏览，领取前会逐款联网核价。";runAfterScan=false;
        }catch{
            feed=loader.Publish(null);
            if(feed.Games.Count==0)feed=loader.Offline(true);
            else feed.Warning="部分目录未能连接，已保留内置目录。领取前会重新核价。";
        }finally{scan.Dispose();scan=null;refreshing=false;}
        if(closing)return;
        Reschedule();Draw();
        if(runAfterScan && prefs.Monitoring && Live){
            if(Busy||Blocked)due=DateTimeOffset.UtcNow.AddMinutes(1);
            else await Start(null,true);
        }
    }
    static readonly Dictionary<string,ImageSource> covers=new Dictionary<string,ImageSource>();
    async void LoadCover(Image im,string url) {
        if(sample || localOnly || refreshing || String.IsNullOrEmpty(url))return;
        ImageSource cached;
        if(covers.TryGetValue(url,out cached)){im.Source=cached;return;}
        try{
            var bytes=await Catalog.Cover(url);
            if(bytes==null||closing)return;
            using(var ms=new MemoryStream(bytes)){
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth=650;bmp.StreamSource=ms;bmp.EndInit();bmp.Freeze();
                if(covers.Count>30)covers.Clear();covers[url]=bmp;im.Source=bmp;
            }
        }catch{}
    }
    FrameworkElement Art(Game game){
        var p=new Grid{Width=122,Height=69,Margin=new Thickness(0,0,17,0)};
        p.Clip=new RectangleGeometry(new Rect(0,0,122,69),7,7);
        var palette=new[]{"#245487","#523767","#19625F","#8B462F","#7B345A","#37556A","#454C91"};
        int hue=game.Title.Aggregate(0,(a,c)=>(a*31+c)%palette.Length);
        var toned=game.Permanent?palette[hue]:game.Active?"#155449":"#493B6C";
        p.Background=new LinearGradientBrush(((SolidColorBrush)Color(toned)).Color,((SolidColorBrush)Color("#132137")).Color,38);
        for(int i=0;i<3;i++){
            p.Children.Add(new System.Windows.Shapes.Ellipse{Width=50+34*i,Height=50+34*i,Stroke=White,Opacity=.14,StrokeThickness=1});
        }
        var initials=String.Concat(game.Title.Split(new[]{' ','-',':'},StringSplitOptions.RemoveEmptyEntries)
            .Where(w=>Char.IsLetterOrDigit(w[0])).Take(3).Select(w=>Char.ToUpperInvariant(w[0])));
        var mark=Text(game.Demo?"DEMO":game.Permanent?(initials.Length==0?"FREE":initials):game.Active?"−100%":"?",game.Active?20:28,game.Permanent?White:Mint,true);
        mark.HorizontalAlignment=HorizontalAlignment.Center;mark.FontFamily=new FontFamily("Segoe UI");p.Children.Add(mark);
        var im=new Image{Stretch=Stretch.UniformToFill,IsHitTestVisible=false};p.Children.Add(im);LoadCover(im,game.Image);
        return p;
    }
    static string Left(DateTimeOffset end){
        var delta=end-DateTimeOffset.UtcNow;
        if(delta.TotalMinutes<1)return "即将结束";
        if(delta.TotalDays>=1)return "剩 "+(int)delta.TotalDays+" 天";
        return "剩 "+(int)delta.TotalHours+" 小时 "+delta.Minutes+" 分";
    }
    FrameworkElement Card(Game g){
        var dock=new DockPanel();
        dock.Children.Add(Art(g));
        string state=prefs.Lookup(g);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        if(!localOnly && g.Live && (feed.Online || g.Indexed) && (state=="" || state=="available")){
            var claim=Btn(state=="available"?"领取":g.Indexed?"核价领取":"领取",async ()=>await Start(g.Key),true);
            claim.IsEnabled=!Busy;actions.Children.Add(claim);
        }else if(!localOnly && g.Active && state=="pending"){
            actions.Children.Add(Btn("复核入库",async ()=>{if(!Busy && await Ensure())await store.Review(g);},true));
        }else if(state=="owned" || state=="success"){
            var badge=Text("已在库中",13,Mint);badge.Margin=new Thickness(0,0,14,0);actions.Children.Add(badge);
        }else if(g.Active && (state=="manual" || FollowUp.Known(state))){
            var badge=Text(state=="region"?"已跳过":state=="defer"?"待重试":"待查库",13,Dim);
            badge.Margin=new Thickness(0,0,14,0);actions.Children.Add(badge);
        }
        var details=Btn(g.Slug==null?"活动页":"详情",async ()=>await Browse(g.Url,false));
        details.IsEnabled=!Busy && !localOnly;
        details.Margin=new Thickness(0);details.ToolTip=g.Url;if(!localOnly)actions.Children.Add(details);
        DockPanel.SetDock(actions,Dock.Right);dock.Children.Add(actions);
        var column=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};
        var title=Text(String.IsNullOrWhiteSpace(g.Local)||g.Title==g.Local?g.Title:g.Local+"   ·   "+g.Title,17,White,true);title.ToolTip=String.Join("   /   ",g.Names);column.Children.Add(title);
        var group=new DockPanel{Margin=new Thickness(0,8,0,0)};
        string tag=!g.Active?"即将开放":g.Permanent?"长期免费":g.FromBrowse?"限时免费":"官方赠送";
        if(g.Demo)tag="试玩版";
        else if(g.Indexed)tag+=" · 目录";
        else if(g.ReadOnly)tag+=" · 缓存";
        group.Children.Add(new Border{Child=Text(tag,12,g.Permanent?Color("#BBD8FF"):g.Active?Mint:White,true),
            Background=Color(g.Permanent?"#243A58":g.Active?"#1D3C3D":"#42375F"),Padding=new Thickness(7,3,7,3),CornerRadius=new CornerRadius(4)});
        string note=g.Demo?"仅供查看，不自动领取":!g.Active?(Data.LocalTime(g.Start)+" 开放"):g.Permanent?(g.Indexed?"以当前账号的商品页为准":"免费基础游戏"):
            g.End==DateTimeOffset.MaxValue?"截止时间以商店为准":Data.LocalTime(g.End)+" 截止    "+Left(g.End);
        if(state=="pending")note="提交结果待核实，不会重复下单";
        else if(state=="region")note="当前地区或平台不可用";
        else if(state=="defer")note="上次未点获取，将重新核价";
        else if(state=="available")note="可领取，已通过只读检查";
        else if(state=="client")note="已跳过客户端提示，仅查库";
        else if(state=="legacy")note="旧记录缺少详情，仅查库";
        else if(state=="verify" || state=="manual")note="暂未确认入库，仅查库";
        var follow=prefs.Follow(g);
        if(follow!=null && state!="pending" && state!="available" && state!="region" && !String.IsNullOrWhiteSpace(follow.Reason))
            note=follow.Reason;
        if(follow!=null && follow.NextUtc>DateTime.UtcNow.Ticks && !prefs.Due(g))
            note+=" · "+new DateTime(follow.NextUtc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm")+" 后再查";
        var sub=Text(note,12,state=="pending"||(!g.Permanent && g.Active && g.End-DateTimeOffset.UtcNow<TimeSpan.FromHours(12))?Gold:Dim);
        sub.ToolTip=note;sub.Margin=new Thickness(10,0,0,0);group.Children.Add(sub);column.Children.Add(group);
        dock.Children.Add(column);
        var box=PanelBox(dock);box.Padding=new Thickness(11,10,15,10);box.Margin=new Thickness(0,0,0,8);return box;
    }
    void Empty(string title,string hint,bool official){
        var inner=new StackPanel{Margin=new Thickness(5,30,5,30),HorizontalAlignment=HorizontalAlignment.Center};
        var a=Text(title,19,White,true);a.HorizontalAlignment=HorizontalAlignment.Center;inner.Children.Add(a);
        var b=Text(hint,14,Dim);b.Margin=new Thickness(0,10,0,16);b.HorizontalAlignment=HorizontalAlignment.Center;inner.Children.Add(b);
        if(official){var button=Btn("在商城查看",()=>Open(Catalog.Home));button.HorizontalAlignment=HorizontalAlignment.Center;inner.Children.Add(button);}
        cards.Children.Add(PanelBox(inner));
    }
    void LogRows(){
        if(prefs.Entries.Count==0){Empty("还没有领取记录","领取后，游戏名、处理时间和结果会保存在本机。",false);return;}
        foreach(var e in prefs.Entries){
            var row=new DockPanel();
            var when=Text(e.When,13,Dim);when.Width=154;row.Children.Add(when);
            var note=Text(e.Detail,13,e.Code=="owned"||e.Code=="success"?Mint:e.Code=="pending"?Gold:Dim);
            note.MaxWidth=310;note.ToolTip=e.Detail;DockPanel.SetDock(note,Dock.Right);row.Children.Add(note);
            var title=Text(e.Title,15,White,true);title.Margin=new Thickness(5,0,16,0);title.ToolTip=e.Title;row.Children.Add(title);
            cards.Children.Add(PanelBox(row));
        }
    }
    void Draw(){
        if(closing)return;
        string region=Names[Array.IndexOf(Catalog.Regions,prefs.Region)];
        var now=DateTimeOffset.UtcNow;
        var games=feed==null?new List<Game>():feed.Games.Where(x=>x.Active?x.End>now:x.Start>now).ToList();
        var list=Filtered();
        var plan=tab==4?prefs.Plan(games,false,true):prefs.Plan(list,false);
        int available=plan.Count;
        int checks=tab==4?available:plan.Count(g=>prefs.ReadOnlyCheck(g));
        var cooling=tab<3?list.Where(g=>prefs.InReview(g) && !prefs.Due(g)).ToList():new List<Game>();
        bool retry=available==0 && cooling.Count>0;
        B("All").Tag=Busy?null:new BatchChoice{Items=retry?cooling:plan,OnlyRead=tab==4 || retry || checks==available};
        bool offline=feed==null || !feed.Online;
        B("Region").Content=region+"   ▾";B("Region").IsEnabled=!refreshing&&!Busy && !localOnly;
        B("Refresh").Content=refreshing?"停止扫描":"刷新";B("Refresh").IsEnabled=!Busy;
        B("All").Content=upgrading?"停止查库":Busy?"查看进度":tab==4?"批量查库  "+available:retry?"重新查库  "+cooling.Count:available==0?"暂无待处理":"一键处理  "+available;
        B("All").ToolTip=upgrading?"停止查库，下次启动会继续。":tab==4 || retry?"只查入库状态，不点击获取，不下单。":"处理筛选结果的所有页。核价领取 "+(available-checks)+" 款，只读查库 "+checks+" 款。";
        B("All").Visibility=(tab==3 || tab==5)&&!Busy?Visibility.Collapsed:Visibility.Visible;
        B("All").IsEnabled=Busy?!opening && !stoppedUpgrade:retry || (available>0 && (Live || plan.Any(g=>g.Indexed && g.Live)));
        B("Login").IsEnabled=B("Site").IsEnabled=!Busy && !localOnly;
        B("Help").IsEnabled=B("More").IsEnabled=!Busy;
        auto.IsEnabled=!localOnly && !upgrading && (!Busy || prefs.Watch);
        autoFree.IsEnabled=!localOnly && !upgrading && (!Busy || prefs.WatchFree);
        Find<TextBlock>("Mode").Text=localOnly?"离线浏览":prefs.Monitoring?"自动领取已开启":"只领取 · 不安装";
        if(localOnly){
            B("All").Content="联网刷新目录";B("All").ToolTip="查看联网说明并连接 Epic 商城";
            B("All").Visibility=Visibility.Visible;B("All").IsEnabled=true;B("All").Tag=null;
        }
        B("Refresh").Visibility=localOnly?Visibility.Collapsed:Visibility.Visible;
        B("ClearSearch").Visibility=search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        int demos=games.Count(g=>g.Demo),deals=games.Count(g=>g.Active && !g.Demo && !g.Permanent),free=games.Count(g=>g.Active && g.Permanent);
        tabs[0].Content="全部  "+(free+deals+demos);
        tabs[1].Content="限时免费  "+deals;
        tabs[2].Content="长期免费  "+free;
        tabs[3].Content="下期预告";
        tabs[5].Content="试玩  "+demos;
        for(int i=0;i<tabs.Length;i++){
            tabs[i].Foreground=i==tab?Mint:Dim;
            tabs[i].Background=i==tab?Color("#1A3636"):Brushes.Transparent;
        }
        var title=Find<TextBlock>("Heading");
        title.Text=new[]{"免费游戏目录","限时免费","长期免费","下期预告","领取记录","试玩版"}[tab];
        var subtitle=Find<TextBlock>("Stamp");subtitle.MaxWidth=467;subtitle.TextTrimming=TextTrimming.CharacterEllipsis;
        int fresh=games.Count(g=>g.Active&&!g.Indexed&&!g.ReadOnly);
        subtitle.Text=tab==4?"最近 250 条记录 · 批量查库只读，不会提交订单":refreshing?
            (feed==null?"正在连接商城…":(feed.Progress??"正在合并目录")+"   ·   本次已查到 "+fresh+" 款"):
            feed==null?"暂时无法连接 Epic 商城":
            tab<3?"已在库中 "+list.Count(g=>prefs.Lookup(g)=="owned"||prefs.Lookup(g)=="success")+"   ·   核价领取 "+(available-checks)+"   ·   查库 "+checks+(cooling.Count>0?"   ·   待复查 "+cooling.Count:"")+"   ·   地区受限 "+list.Count(g=>prefs.Lookup(g)=="region"):
            "本次查到 "+fresh+" 款   ·   "+games.Count(g=>g.Active && (g.Indexed||g.ReadOnly))+" 款来自目录或缓存   ·   北京时间";
        if(localOnly && tab!=4)subtitle.Text="本地快照   ·   当前分类 "+list.Count+" 款   ·   时间均为北京时间";
        if(tab<3 && !localOnly && !refreshing && Live)subtitle.Text="在线 "+fresh+"   ·   "+subtitle.Text;
        subtitle.ToolTip="公开目录可能与账号地区不同。实际领取前会在账号所在商城再次核价。";
        string message=String.IsNullOrEmpty(info)?(feed==null?null:feed.Warning):info;
        if(tab==4)message=String.IsNullOrEmpty(info)?null:info;
        if(upgrading)message=stoppedUpgrade?"正在停止查库…":opening || store==null || !store.Running?"正在准备复查旧记录，不会下单。":store.ProgressText+"   ·   不会下单或下载安装";
        Find<Border>("Notice").Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        Find<TextBlock>("Message").Text=message;
        Find<TextBlock>("Schedule").Text=localOnly?"离线模式不访问商城。联网后可自行开启自动领取。":prefs.Monitoring?
          (refreshing||due==DateTimeOffset.MaxValue?"正在检查活动":("下次检查  "+due.ToLocalTime().ToString("MM-dd HH:mm")))+"    ·    可最小化，退出程序即停止。":
          "自动领取已关闭。手动领取前会显示本次清单。";
        Find<DockPanel>("Tools").Visibility=tab==4?Visibility.Collapsed:Visibility.Visible;
        B("Pending").Visibility=tab>=3?Visibility.Collapsed:Visibility.Visible;
        B("Pending").Background=onlyNew?Color("#1A3636"):Brushes.Transparent;
        B("Pending").Foreground=onlyNew?Mint:Dim;
        Find<TextBlock>("Hint").Visibility=search.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
        int pages=Math.Max(1,(list.Count+PerPage-1)/PerPage);
        pageIndex=Math.Min(pageIndex,pages-1);
        Find<TextBlock>("Page").Text=list.Count+" 款    "+(pageIndex+1)+" / "+pages;
        B("Prev").IsEnabled=pageIndex>0;B("Next").IsEnabled=pageIndex+1<pages;
        cards.Children.Clear();
        if(tab==4){LogRows();return;}
        foreach(var g in list.Skip(pageIndex*PerPage).Take(PerPage))cards.Children.Add(Card(g));
        if(list.Count>0)return;
        if(refreshing)Empty("正在扫描商城","找到符合条件的游戏后将自动显示。",false);
        else if(!String.IsNullOrWhiteSpace(search.Text) || (onlyNew && tab<3))Empty("没有匹配的游戏","可清空搜索或关闭「只看待处理」。",false);
        else if(tab==3)Empty("下期尚未公布","预告发布后将在这里显示。",false);
        else if(localOnly)Empty("离线目录中没有匹配项目","可以清空搜索或联网刷新。",false);
        else if(offline)Empty("未能连接商城","请检查网络后重新扫描。",true);
        else Empty("暂未查到符合条件的游戏","可以通过「浏览商城」核对账号所在地区的商品。",false);
    }
}
}
