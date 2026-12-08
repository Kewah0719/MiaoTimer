$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
    $transport = @('/r:System.Net.Http.WebRequest.dll','/r:System.Security.dll','/win32icon:MiaoTimer.ico','/resource:MusicWindow.xaml,MusicWindow.xaml','CatMusic.cs')
    & "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /out:MiaoTimer.exe $transport /resource:Cat.xaml,Cat.xaml /resource:MenuTheme.xaml,MenuTheme.xaml /resource:ChatWindow.xaml,ChatWindow.xaml "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll Cat.cs MemoBook.cs CatExtras.cs CatChat.cs Wardrobe.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
} finally { Pop-Location }
