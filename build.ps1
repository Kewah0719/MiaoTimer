$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
    $transport = @('/r:System.Net.Http.WebRequest.dll','/r:System.Security.dll','/win32icon:MiaoTimer.ico','/resource:MusicWindow.xaml,MusicWindow.xaml','CatMusic.cs')
    $pkg = 'packages\Microsoft.Web.WebView2.1.0.2903.40'
    $transport += @('/resource:GameWindow.xaml,GameWindow.xaml','CatGames.cs')
    $transport += @('/resource:NovelWindow.xaml,NovelWindow.xaml','/resource:NovelCatalog.json,NovelCatalog.json','CatNovels.cs')
    if (!(Test-Path "$pkg\lib\net462\Microsoft.Web.WebView2.Wpf.dll")) {
        $zip = Join-Path $env:TEMP ('MiaoWebView-'+[guid]::NewGuid()+'.zip')
        try { Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg' -OutFile $zip; Expand-Archive $zip $pkg -Force } finally { Remove-Item $zip -ErrorAction SilentlyContinue }
    }
    foreach($part in 'Core','Wpf') { $dll="Microsoft.Web.WebView2.$part.dll";Copy-Item "$pkg\lib\net462\$dll" . -Force;$transport+="/r:$dll" }
    foreach($arch in 'win-x64','win-x86','win-arm64'){ $dir="runtimes\$arch\native";New-Item $dir -ItemType Directory -Force | Out-Null;Copy-Item "$pkg\$dir\WebView2Loader.dll" $dir -Force }
    & "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /out:MiaoTimer.exe $transport /resource:Cat.xaml,Cat.xaml /resource:MenuTheme.xaml,MenuTheme.xaml /resource:ChatWindow.xaml,ChatWindow.xaml "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll Cat.cs MemoBook.cs CatExtras.cs CatChat.cs Wardrobe.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
} finally { Pop-Location }
