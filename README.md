# OMEN Audio Control · Web

把 HP OMEN Audio Control 的 DTS 音频设置做成一个本地网页控制台。

![screenshot](screenshot.png)

## 原理

```
浏览器 (page.html)
   │  HTTP 127.0.0.1:17890
   ▼
dtsbridge.exe
   │  加载 lib\DTSApo4xWinRTComponent.dll（本机已安装的原厂组件）
   │  DllGetActivationFactory → DtsRpcInterface
   ▼
ncalrpc:DtsApoControllerRpcEndpoint
   ▼
DtsApo4Service.exe (LocalSystem)
   ▼
DTS APO (audiodg) → 实际音频
```

原应用是 UWP，其 WinRT 组件放在 `C:\Program Files\WindowsApps\...`，
普通进程直接加载会被 ACL 拒绝。桥把 DLL 复制到本地目录后加载，
对象内部自己完成 MSRPC 调用。

不需要管理员权限，也不需要 UWP 包身份。

## 快速开始

```powershell
git clone https://github.com/HXHGTS/omen-audio-web.git
cd omen-audio-web
powershell -ExecutionPolicy Bypass -File .\setup.ps1
dotnet publish -c Release -o publish
powershell -ExecutionPolicy Bypass -File .\setup.ps1 -Target .\publish\lib
.\publish\dtsbridge.exe 17890
```

浏览器打开 <http://127.0.0.1:17890/>。

开发调试也可以用 `dotnet build`，从 `bin\Release\net10.0\dtsbridge.exe` 启动，
此时 `setup.ps1` 默认的 `.\lib` 已经够用。

`setup.ps1` 会从本机复制：

- `DTSApo4xWinRTComponent.dll`（来自 OMEN Audio Control 包）
- `*_app.dll`（来自 Microsoft.VCLibs.140.00 x64）

这两个组件不在仓库里。

## GitHub Pages

页面同时发布在 <https://ikunattackerz.uk/omen-audio-web/>
（GitHub 默认地址 `HXHGTS.github.io/omen-audio-web` 会跳转到这个自定义域名）。

Pages 只能托管静态页面，真正的控制仍然由你本机的桥完成：

1. 本机启动 `dtsbridge.exe`
2. 打开 Pages 地址

页面检测到自己不在 `127.0.0.1` 时，会自动请求 `http://127.0.0.1:17890`。
Chrome 可能弹出“访问本地网络”的授权提示，允许即可。

## API

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/state` | 当前模式 + 19 个控件的值/范围，走内存缓存 |
| POST | `/api/control` | `{"id":13,"value":25}` |
| POST | `/api/mode` | `{"mode":1}` |

模式：`0 音乐 / 2 声音 / 1 影片 / 3 战略 / 4 RPG / 5 射击游戏 / 6 自定义 / 7 关闭`

网页使用的控件 ID：

| ID | 含义 |
|---|---|
| 2 / 3 | I3DA 启用 / 场景 |
| 4 / 5 | 对白增强启用 / 强度 |
| 8 / 9 | 响度启用 / 响度 |
| 12 / 13 | 低音(TBHDX)启用 / 强度 |
| 78 | EFX GEQ 启用 |
| 80–89 | EFX GEQ Band0–9 |

## 开机自启

`dtsbridge.exe` 是 Windows GUI 子系统程序，启动后没有控制台窗口。

在启动文件夹放一个快捷方式即可随登录启动：

```powershell
$exe = "$PWD\publish\dtsbridge.exe"
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'DTS Audio Web Bridge.lnk'
$ws = New-Object -ComObject WScript.Shell
$s = $ws.CreateShortcut($lnk)
$s.TargetPath = $exe
$s.Arguments = '17890'
$s.WorkingDirectory = Split-Path $exe
$s.WindowStyle = 7
$s.Save()
```

- 启动时如果音频服务还没就绪，桥会每 2 秒重试，最多 60 秒。
- 日志写在 exe 同目录的 `bridge.log`。
- 删除 `DTS Audio Web Bridge.lnk` 即可取消自启。

## 已知限制

- 控件值最多约 1–2 秒延迟（桥内 250ms 后台刷新 + 网页 1 秒轮询）。
- 字符串类控件（耳机名称、听力测试）未暴露。
- 官方 App 在耳机模式下禁用均衡器 UI，本桥不受此限制。
- 端口固定 17890，只监听 `127.0.0.1`。

## 目录

| 文件 | 说明 |
|---|---|
| `Program.cs` | 桥接主体：WinRT 激活 + RPC + HTTP |
| `page.html` | 网页 UI |
| `setup.ps1` | 复制本机原厂组件到 `lib/` |
| `dtsbridge.csproj` | 项目文件 |
| `.github/workflows/pages.yml` | GitHub Pages 部署 |

## 说明

- `lib/` 不包含在仓库中，由 `setup.ps1` 从本机已安装的 HP 组件复制。
- 厂商 DLL 版权归 HP / Realtek / DTS 所有，仅限本机运行使用，请勿分发。
- 本项目只做本机互操作，不修改系统文件。
