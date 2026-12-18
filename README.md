# 秒秒喵 · 项目结构

用 Visual Studio 打开根目录的 `MiaoTimer.csproj`。客户端源文件按职责组织，功能模块的 C# 与 XAML 放在同一目录：

```text
Client/
  App/         程序入口、模块注册、全局设置
  Desktop/     悬浮窗、装扮、贴边、专注和计时气泡
  Features/
    Audio/     FM 与歌曲点播，共用播放器界面
    Chat/      聊天、登录和个人资料
    Games/     游戏大厅、五子棋与围棋（支持好友联机）
    Memos/     备忘录与提醒
    Novels/    小说阅读
  Resources/   共享菜单主题、应用图标
Server/        Python 聊天服务、局域网启动与联机对局服务
Docs/          部署文档
```

新增功能放在 `Client/Features/<模块名>/`，在 `MiaoTimer.csproj` 登记源码和嵌入资源，在 `Client/App/Cat.cs` 注册入口。脚本构建与 Visual Studio 使用同一份项目文件。

根目录 `build.ps1` 构建发布版；`start-chat.cmd`、`start-lan-chat.cmd` 分别启动本机和局域网服务。这三个入口在 VS 的 **Scripts** 分组中。部署细节见 [聊天服务说明](Docs/CHAT.md)。

## 聊天服务器配置

当前局域网邀请地址：`https://10.30.145.253:8766#649250fd4cba63438a7494d2bf24b2ba4406541e6b31e3ac900bc56b200edc1f`

同一局域网内，右键 → 喵喵聊天 → 连接设置，粘贴完整地址（含 `#` 后的指纹），再注册或登录。
