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

## 下载与安装

### 方式一：发布包（推荐，不需要 .NET SDK）

直接下载：<https://github.com/HXHGTS/omen-audio-web/releases/latest/download/omen-audio-web-win-x64.zip>

1. 打开 [Releases](https://github.com/HXHGTS/omen-audio-web/releases/latest)
2. 下载 **`omen-audio-web-win-x64.zip`** 并解压
3. 双击 **`install.bat`**

安装脚本会请求 UAC 提权，然后自动：

- 复制程序到 `%LOCALAPPDATA%\DtsBridge`
- 从本机 OMEN Audio Control 包复制 DTS 运行库到 `lib\`
- 注册计划任务 `DTS Audio Web Bridge`（当前用户登录后 15 秒启动）
- 立即激活任务，并检查接口是否响应
- 清理旧版本留下的启动文件夹快捷方式

然后浏览器打开 <http://127.0.0.1:17890/>。

卸载：解压目录里双击 **`uninstall.bat`**（同样需要 UAC），会停止进程、删除计划任务和安装目录。

### 方式二：源码 ZIP

下载 <https://github.com/HXHGTS/omen-audio-web/archive/refs/heads/main.zip>，
解压后运行 `install.bat`。需要本机有 .NET 10 SDK（脚本会自动 `dotnet publish`）。

### 方式三：git clone

```powershell
git clone https://github.com/HXHGTS/omen-audio-web.git
cd omen-audio-web
.\install.bat
```

## 命令行安装

```powershell
# 默认安装到 %LOCALAPPDATA%\DtsBridge，端口 17890
.\install.bat

# 自定义目录和端口；-NoStart 只安装不启动
.\install.bat -InstallDir "D:\Tools\DtsBridge" -Port 17890 -NoStart

# 卸载（目录要和安装时一致）
.\uninstall.bat -InstallDir "D:\Tools\DtsBridge"
```

## 开机自启（计划任务）

`install.bat` 会注册并激活计划任务 `DTS Audio Web Bridge`：

| 项 | 值 |
|---|---|
| 触发 | 当前用户登录时，延迟 15 秒 |
| 身份 | 当前用户，交互式登录，普通权限 |
| 动作 | `%LOCALAPPDATA%\DtsBridge\dtsbridge.exe 17890` |
| 安装后 | 立即 `Start-ScheduledTask` 激活 |

安装/卸载需要临时管理员权限（UAC），因为任务写在任务计划程序根目录。

```powershell
Get-ScheduledTask -TaskName 'DTS Audio Web Bridge'
Start-ScheduledTask -TaskName 'DTS Audio Web Bridge'
Stop-ScheduledTask -TaskName 'DTS Audio Web Bridge'
Unregister-ScheduledTask -TaskName 'DTS Audio Web Bridge' -Confirm:$false
```

- 启动时如果音频服务还没就绪，桥会每 2 秒重试，最多 60 秒。
- 日志写在安装目录的 `bridge.log`。
- 卸载脚本会停止任务、删除任务和安装目录。

## GitHub Pages

页面同时发布在 <https://ikunattackerz.uk/omen-audio-web/>
（GitHub 默认地址 `HXHGTS.github.io/omen-audio-web` 会跳转到这个自定义域名）。

Pages 只能托管静态页面，真正的控制仍然由你本机的桥完成：

1. 本机启动 `dtsbridge.exe`（安装后会自动启动）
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

## 已知限制

- 控件值最多约 1–2 秒延迟（桥内 250ms 后台刷新 + 网页 1 秒轮询）。
- 字符串类控件（耳机名称、听力测试）未暴露。
- 官方 App 在耳机模式下禁用均衡器 UI，本桥不受此限制。
- 端口默认 17890，只监听 `127.0.0.1`。

## 目录

| 文件 | 说明 |
|---|---|
| `Program.cs` | 桥接主体：WinRT 激活 + RPC + HTTP |
| `page.html` | 网页 UI |
| `install.bat` / `install.ps1` | 安装：复制程序、运行库、写入自启、启动 |
| `uninstall.bat` / `uninstall.ps1` | 卸载：停止进程、删除自启与安装目录 |
| `setup.ps1` | 从本机 OMEN 包复制原厂组件到 `lib/` |
| `dtsbridge.csproj` | 项目文件 |
| `.github/workflows/pages.yml` | GitHub Pages 部署 |
| `.github/workflows/release.yml` | 打 tag 时生成 win-x64 发布包 |

## 说明

- `lib/` 不包含在仓库和发布包里，`setup.ps1` 会从本机已安装的 HP 组件复制。
- 厂商 DLL 版权归 HP / Realtek / DTS 所有，仅限本机运行使用，请勿分发。
- 本项目只做本机互操作，不修改系统文件。
