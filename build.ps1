$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
    $pkg = 'packages\Microsoft.Web.WebView2.1.0.2903.40'
    if (!(Test-Path "$pkg\lib\net462\Microsoft.Web.WebView2.Wpf.dll")) {
        $zip = Join-Path $env:TEMP ('MiaoWebView-'+[guid]::NewGuid()+'.zip')
        try { Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg' -OutFile $zip; Expand-Archive $zip $pkg -Force } finally { Remove-Item $zip -ErrorAction SilentlyContinue }
    }
    & "$fw\MSBuild.exe" MiaoTimer.csproj /nologo /v:minimal /p:Configuration=Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    foreach($file in 'MiaoTimer.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.Wpf.dll') { Copy-Item "bin\Release\$file" . -Force }
    Copy-Item bin\Release\runtimes . -Recurse -Force
} finally { Pop-Location }
