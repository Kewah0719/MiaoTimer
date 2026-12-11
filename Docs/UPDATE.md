# 发布客户端更新

1. 在 `Client/App/ClientUpdate.cs` 递增 `AssemblyVersion`（例如 `1.0.1.0`），运行 `build.ps1`。
2. 在 `Kewah0719/MiaoTimer` 创建公开的正式 GitHub Release，标签与程序版本对应（例如 `v1.0.1`），上传生成的 **MiaoTimer.exe** 同名资产。普通 push、草稿和预发布不会触发更新。
3. 已有更新功能的客户端启动时以及每 12 小时检查一次，也可右键「检查更新」。客户端下载正式版资产，比对 GitHub API 返回的 SHA-256、文件大小及程序集版本，确认后替换并重启。

当前渠道仅替换客户端 EXE。若变更 WebView2 依赖，请单独分发完整安装目录；聊天服务仍由服务机更新。替换前的程序保存在同目录的 `MiaoTimer.exe.previous`。本机目录须可写。
