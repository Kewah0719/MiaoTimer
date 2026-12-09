using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

sealed class ChatTray : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Flash {public uint size;public IntPtr hwnd;public uint flags,count,timeout;}
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref Flash f);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    readonly Forms.NotifyIcon tray; readonly Icon normal,lit; readonly ImageSource highlight;
    readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(650)};
    bool bright,disposed;Window marked;ImageSource original;string text;
    // Explorer chooses the last window overlay for a combined taskbar button.
    // Apply the same phase to every visible member, including windows opened after a message.
    sealed class GroupMark {public TaskbarItemInfo info;public ImageSource previous;public bool created;}
    readonly Dictionary<Window,GroupMark> group=new Dictionary<Window,GroupMark>();
    void PaintGroup(){var app=Application.Current;if(app==null)return;
        var windows=app.Windows.Cast<Window>().Where(x=>x.ShowInTaskbar&&x.IsVisible).ToArray();
        foreach(var old in group.Keys.Except(windows).ToArray())ClearMark(old);
        foreach(var window in windows){GroupMark mark;if(!group.TryGetValue(window,out mark)){var info=window.TaskbarItemInfo;mark=new GroupMark{created=info==null,info=info??new TaskbarItemInfo(),previous=info==null?null:info.Overlay};if(mark.created)window.TaskbarItemInfo=mark.info;group.Add(window,mark);}mark.info.Overlay=bright?highlight:mark.previous;}}
    void ClearMark(Window window){var mark=group[window];mark.info.Overlay=mark.previous;if(mark.created&&window.TaskbarItemInfo==mark.info)window.TaskbarItemInfo=null;group.Remove(window);}
    public ChatTray(Action open){using(var stream=typeof(ChatTray).Assembly.GetManifestResourceStream("MiaoTray.ico"))using(var icon=new Icon(stream,Forms.SystemInformation.SmallIconSize))normal=(Icon)icon.Clone();using(var image=new Bitmap(32,32)){
        using(var g=Graphics.FromImage(image)){g.Clear(System.Drawing.Color.FromArgb(91,199,140));g.DrawIcon(normal,new Rectangle(0,0,32,32));}
        var h=image.GetHicon();try{using(var borrowed=Icon.FromHandle(h))lit=(Icon)borrowed.Clone();}finally{DestroyIcon(h);}}
        highlight=Imaging.CreateBitmapSourceFromHIcon(lit.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());highlight.Freeze();
        tray=new Forms.NotifyIcon{Icon=normal,Text="秒秒喵 · 喵喵聊天",Visible=true};tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)open();};pulse.Tick+=delegate{bright=!bright;tray.Icon=bright?lit:normal;PaintGroup();};}
    static void Signal(Window w,uint flags){var h=new WindowInteropHelper(w).Handle;if(h==IntPtr.Zero)return;var f=new Flash{size=(uint)Marshal.SizeOf(typeof(Flash)),hwnd=h,flags=flags,count=uint.MaxValue};FlashWindowEx(ref f);}
    public void Update(Window w,string names){if(disposed)return;var tip=names.Length==0?"秒秒喵 · 喵喵聊天":"新消息："+names;if(tip!=text){text=tip;tray.Text=tip.Length<=63?tip:tip.Substring(0,62)+"…";}
        if(names.Length!=0){if(w!=null){if(marked==null){marked=w;original=w.Icon;w.Icon=highlight;w.TaskbarItemInfo=new TaskbarItemInfo();if(w.IsVisible&&!w.IsActive)Signal(w,14);}w.TaskbarItemInfo.Description=tip;}if(!pulse.IsEnabled){bright=true;tray.Icon=lit;PaintGroup();pulse.Start();}return;}
        if(pulse.IsEnabled){pulse.Stop();tray.Icon=normal;}foreach(var window in group.Keys.ToArray())ClearMark(window);if(marked!=null){Signal(marked,0);marked.Icon=original;marked.TaskbarItemInfo=null;marked=null;}}
    public void Dispose(){Update(null,"");disposed=true;pulse.Stop();tray.Visible=false;tray.Dispose();lit.Dispose();normal.Dispose();}
}
