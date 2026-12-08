using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Wpf;

sealed class CatNovels {
    const string Key=@"HKEY_CURRENT_USER\Software\MiaoTimer\Novels";
    readonly Window owner; Window w; WebView2 web;
    public CatNovels(Window owner,ContextMenu menu){this.owner=owner;var item=new MenuItem{Header="喵喵小说"};menu.Items.Add(item);item.Click+=delegate{Open();};owner.Closed+=delegate{if(w!=null)w.Close();};}
    T Get<T>(string name) where T:FrameworkElement{return (T)w.FindName(name);}
    static bool Allowed(string address){Uri u;return Uri.TryCreate(address,UriKind.Absolute,out u)&&u.Scheme=="https"&&(u.Host=="qidian.com"||u.Host.EndsWith(".qidian.com",StringComparison.OrdinalIgnoreCase));}
    async void Open(){if(w!=null){w.WindowState=WindowState.Normal;w.Activate();return;}using(var xml=typeof(CatNovels).Assembly.GetManifestResourceStream("NovelWindow.xaml"))w=(Window)System.Windows.Markup.XamlReader.Load(xml);
        w.AllowsTransparency=false;w.Background=Brushes.FloralWhite;System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome{CornerRadius=new CornerRadius(18),GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(0),CaptionHeight=0,UseAeroCaptionButtons=false});
        w.FontFamily=owner.FontFamily;w.MaxHeight=SystemParameters.WorkArea.Height-8;Get<System.Windows.Shapes.Rectangle>("Mascot").Fill=new VisualBrush((Visual)owner.FindName("Cat")){Stretch=Stretch.Uniform};Get<FrameworkElement>("Handle").MouseLeftButtonDown+=delegate{w.DragMove();};Get<Button>("Mini").Click+=delegate{w.WindowState=WindowState.Minimized;};Get<Button>("Dismiss").Click+=delegate{w.Close();};
        var status=Get<TextBlock>("Status");var term=Get<TextBox>("Term");var shelf=Get<ListBox>("Books");var host=Get<ContentControl>("Reader");var back=Get<Button>("Back");var resume=Get<Button>("Resume");var saved=Registry.GetValue(Key,"LastWebChapter",null) as string;resume.IsEnabled=Allowed(saved);shelf.ItemsSource=new[]{"斗罗大陆","斗破苍穹","凡人修仙传","诡秘之主","全职高手"};shelf.SelectedIndex=0;
        WebView2 view=null;Action<string> visit=async address=>{if(!Allowed(address))return;shelf.Visibility=Visibility.Collapsed;host.Visibility=back.Visibility=Visibility.Visible;status.Text="正在打开起点中文网…";
            if(view==null){web=view=new WebView2();view.CreationProperties=new CoreWebView2CreationProperties{UserDataFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiaoTimer","NovelWeb")};host.Content=view;}
            var current=view;try{await current.EnsureCoreWebView2Async();if(web!=current)return;if(current.Tag==null){current.Tag=true;current.CoreWebView2.NewWindowRequested+=(s,e)=>{e.Handled=true;if(Allowed(e.Uri))current.Source=new Uri(e.Uri);};current.NavigationCompleted+=(s,e)=>{if(web!=current)return;status.Text=e.IsSuccess?"起点中文网 · 章节开放情况以官网为准":"页面未能加载，请检查网络后重新搜索。";if(e.IsSuccess&&current.Source!=null&&Allowed(current.Source.AbsoluteUri)&&current.Source.AbsolutePath.StartsWith("/chapter/")){saved=current.Source.AbsoluteUri;Registry.SetValue(Key,"LastWebChapter",saved);resume.IsEnabled=true;}};}current.Source=new Uri(address);}catch(Exception ex){if(web==current)status.Text="内置阅读页暂不可用："+ex.GetBaseException().Message;}};
        Action<string> search=q=>{if(string.IsNullOrWhiteSpace(q)){status.Text="请输入书名或作者，或双击推荐作品。";return;}q=q.Trim();term.Text=q;visit(q=="斗罗大陆"?"https://www.qidian.com/book/1115277/":"https://www.qidian.com/so/"+Uri.EscapeDataString(q)+".html");};Get<Button>("Search").Click+=delegate{search(term.Text);};term.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;search(term.Text);}};shelf.MouseDoubleClick+=delegate{search(shelf.SelectedItem as string);};Get<Button>("Read").Click+=delegate{search(shelf.SelectedItem as string);};resume.Click+=delegate{visit(saved);};back.Click+=delegate{host.Visibility=back.Visibility=Visibility.Collapsed;shelf.Visibility=Visibility.Visible;status.Text="双击推荐作品，或输入书名搜索。";};w.Closed+=delegate{web=null;if(view!=null)view.Dispose();w=null;};w.Show();}
}
