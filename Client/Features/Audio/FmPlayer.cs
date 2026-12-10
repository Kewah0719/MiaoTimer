using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

// The directory and the stream both use the user's system network settings.
// Keep the decoder in a child process so stopping a stuck station is immediate.
static class FmPlayer {
    public static int Run(){
        Uri source;double volume;
        if(!Uri.TryCreate(Console.ReadLine(),UriKind.Absolute,out source)||(source.Scheme!="http"&&source.Scheme!="https")||!double.TryParse(Console.ReadLine(),NumberStyles.Float,CultureInfo.InvariantCulture,out volume))return 1;
        var app=new Application();var view=new WebView2();var host=new Window{Content=view,Width=2,Height=2,Left=-32000,Top=-32000,WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize};
        string number=volume.ToString("R",CultureInfo.InvariantCulture);
        host.Loaded+=async delegate{try{
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiaoTimer","FMWebView");
            var env=await CoreWebView2Environment.CreateAsync(null,folder,new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));await view.EnsureCoreWebView2Async(env);
            view.CoreWebView2.ProcessFailed+=delegate{app.Shutdown(1);};
            view.CoreWebView2.WebMessageReceived+=(s,e)=>{string msg=e.TryGetWebMessageAsString();if(msg=="playing"){Console.WriteLine("opened");Console.Out.Flush();}else if(msg=="ended")app.Shutdown(0);else app.Shutdown(1);};
            // Treat the URL as data, never as inline script markup.
            var src=new JavaScriptSerializer().Serialize(source.AbsoluteUri).Replace("<","\\u003c");
            view.NavigateToString("<audio id='radio'></audio><script>const a=document.querySelector('audio'),report=s=>chrome.webview.postMessage(s);a.onplaying=()=>report('playing');a.onerror=()=>report('failed');a.onended=()=>report('ended');a.volume="+number+";chrome.webview.addEventListener('message',e=>a.volume=e.data);a.src="+src+";a.play().catch(()=>report('failed'));</script>");
            var reader=new Thread(delegate(){string line;while((line=Console.ReadLine())!=null){double level;if(double.TryParse(line,NumberStyles.Float,CultureInfo.InvariantCulture,out level)&&level>=0&&level<=1){string json=level.ToString("R",CultureInfo.InvariantCulture);host.Dispatcher.BeginInvoke(new Action(delegate{if(view.CoreWebView2!=null)view.CoreWebView2.PostWebMessageAsJson(json);}));}}host.Dispatcher.BeginInvoke(new Action(delegate{app.Shutdown(0);}));});reader.IsBackground=true;reader.Start();
        }catch(Exception){app.Shutdown(1);}};
        try{return app.Run(host);}finally{view.Dispose();}
    }
}
