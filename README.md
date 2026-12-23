# 网络信息查看器（NetInfo）

![Platform](https://img.shields.io/badge/platform-Windows-blue)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-blue)
![Version](https://img.shields.io/badge/version-v2.6.1-blue)
![License](https://img.shields.io/badge/license-MIT-green)

Windows 桌面工具，用于查看本机网络适配器（网卡）的详细信息，并支持一键把网卡的 IP 地址与 DNS 还原为 DHCP 自动获取。

## 预览

正常状态：

![主界面](screenshots/主界面.png)

异常状态：

![异常状态](screenshots/异常状态.png)

## 交付物

| 文件 | 说明 |
| --- | --- |
| `dist/网络信息查看器.exe` | 可直接运行的绿色版程序（单个 exe，约 531 KB，无需安装） |
| `screenshots/主界面.png` | 正常状态界面 |
| `screenshots/异常状态.png` | 异常状态界面 |
| `src/*.cs` | 源码 |
| `res/` | 图标、程序清单（DPI 感知 / Win7–Win11 兼容声明） |
| `build.ps1` / `build_icon.ps1` | 编译脚本 / 图标生成脚本 |

## 兼容性

- 目标框架 **.NET Framework 4.8**（Windows 10 1903 及以上、Windows 11 均系统自带，无需安装任何运行时）。
- 32/64 位通用（AnyCPU），支持 100%–300% 缩放（按系统 DPI 自动等比布局）。
- 程序清单声明了 Win7 / 8 / 8.1 / 10 / 11 supportedOS，并开启系统级 DPI 感知，避免高分屏文字发虚。

## 界面与功能

左侧：网卡列表，只列出 **有线网卡（以太网）与无线网卡（Wi-Fi）**，每项显示 **连接名称 + 网卡型号 + 状态**（绿色正常 / 红色异常·已禁用·未连接），已连接的网卡排在前面；左下角固定显示版权文字 `Copyright © 2026 YZCC.NET`（纯文字，不可点击）。

> 蓝牙 PAN（蓝牙网络连接）、Wi-Fi Direct 虚拟网卡、VMware/VirtualBox/Hyper-V 等虚拟网卡、隧道与回环网卡一律不列出。被系统禁用的有线/无线网卡仍会列出，状态显示「已禁用」。

右侧上部：网卡信息，标题「网卡信息」右侧带一个链路状态标签（绿色「已连接」／粉红色「未连接」「已禁用」），分组展示

- 基本信息：网卡型号、制造商、MAC 地址、连接速度
- IP 配置：IPv4 地址、子网掩码、默认网关、IP 获取方式
- DNS 配置：首选 DNS、备用 DNS、DNS 获取方式
- DHCP 信息：DHCP 服务器、租约获取时间、租约到期时间
- 其他：IPv6 地址、接口 GUID

信息区支持双击或右键菜单复制单项的值。

右侧下部：**网络状态**（绿色「正常」/ 红色「异常」+ 原因），其右侧为 **刷新** 与 **网络还原** 两个按钮。

### 状态判定规则

一张网卡同时满足以下条件才显示绿色「正常」，否则红色「异常」并给出原因：

1. 网卡已在系统中启用（未禁用）；
2. 网卡已连接（链路处于 Up）；
3. IPv4 地址由 DHCP 自动获取（不是静态配置）；
4. DNS 服务器由 DHCP 自动获取（不是静态配置），且已获取到 DNS。

原因示例：`网卡已禁用（「网络还原」会自动启用）`、`网卡未连接`、`IP 地址为静态配置`、`DNS 为静态配置；未获取到 IPv4 地址`。

### 刷新

重新读取所有适配器信息（也可按 `F5`）。点击后会保留当前选中的网卡。

### 网络还原

把选中网卡的设置恢复为「自动获取」，具体步骤：

1. 先确保网卡处于启用状态：被禁用（含在「设备管理器」里被停用）时自动启用
2. `netsh interface ipv4 set address name="网卡" source=dhcp`（IP 与网关改为 DHCP）
3. `netsh interface ipv4 set dnsservers name="网卡" source=dhcp`（DNS 改为 DHCP）
4. IPv6 DNS 一并改为 DHCP（失败不影响结果）
5. 禁用并重新启用该网卡，使配置立即生效；`netsh` 启不回来时改用设备管理器方式（`CM_Disable/Enable_DevNode`）重启
6. `ipconfig /flushdns` 刷新 DNS 缓存，随后自动重新读取信息

点击后先弹出确认框；确认后程序会以管理员权限重新拉起自身执行还原（**会弹出一次 UAC 提示，需要点「是」**），执行期间网络会短暂中断（约 3–5 秒）。执行结果成功或失败都有明确提示。

> 成败以**实际配置状态**为准：命令执行完后重新读取该网卡的 DHCP 开关与注册表 DNS 设置来核对，而不是只看 `netsh` 的返回码——接口本来就是 DHCP 时 `netsh` 会返回 1 并提示"已在此接口上启用 DHCP"，这种情况不会误报失败。

> 说明：程序本身以普通权限运行，只有点「网络还原」时才提权，避免每次启动都要过 UAC。

## 数据来源

- WMI `Win32_NetworkAdapter` / `Win32_NetworkAdapterConfiguration`：型号、MAC、速率、DHCP 开关、DHCP 服务器、租约时间、IP/掩码/网关/DNS
- `System.Net.NetworkInformation`：链路状态、IPv6 地址（WMI 不可用时的兜底数据源）
- 注册表 `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{GUID}` 的 `NameServer` 值：判断 DNS 是否为手工静态配置（不依赖系统语言，比解析 netsh 文本更可靠）

## 从源码构建

```powershell
# 在项目根目录执行（Windows 自带 .NET Framework 4.8 编译器，无需安装 VS/SDK）
.\build.ps1
```

输出：`dist\网络信息查看器.exe`。

如需重新生成图标：

```powershell
.\build_icon.ps1   # 由 res\icon.png 生成多尺寸 res\icon.ico
```

## 目录结构

```text
.
├── dist/                   # 绿色版成品
│   └── 网络信息查看器.exe
├── res/                    # 图标与应用清单
│   ├── app.manifest
│   ├── icon.ico
│   ├── icon.png
│   └── logo.png
├── screenshots/            # 界面截图
│   ├── 主界面.png
│   └── 异常状态.png
├── src/                    # C# 源码
│   ├── AssemblyInfo.cs
│   ├── Controls.cs
│   ├── MainForm.cs
│   ├── NetInfo.cs
│   ├── Program.cs
│   ├── Restore.cs
│   └── Theme.cs
├── build.ps1               # 编译脚本
├── build_icon.ps1          # 图标生成脚本
├── LICENSE                 # MIT 许可
└── README.md
```

## 版本历史

- v2.6：左侧网卡列表 / 右侧详细信息与网络状态；按「IP 与 DNS 均为 DHCP」判定正常/异常；新增刷新与网络还原（提权执行、重启网卡）。
- v2.6：列表只显示有线网卡与无线网卡，不再显示蓝牙 PAN 与虚拟/隧道网卡；新增「网卡类型」行；被禁用的网卡也会列出并标注「已禁用」，网络还原会自动启用它。
- v2.60：版本号显示改为 v2.60（文件版本 2.60.0.0）；网络还原改为按实际配置状态判定成败（修掉「已启用 DHCP」被误报为失败）；图标统一为网络拓扑样式并重绘小尺寸。
- v2.61：修复在「网卡原本被禁用」的电脑上网络还原报「网卡仍处于禁用状态」——现在会先用配置管理器启用设备、等待网卡恢复（最长约 10 秒）再核对，`netsh` 启不回来时改用设备管理器方式重启网卡；`netsh` 的「已在此接口上启用 DHCP」提示不再当作错误显示；失败提示改为给出具体处理办法。
- v2.6.1（当前）：统一版本号为 v2.6.1（文件版本 2.6.1.0）；按 GitHub 规范整理仓库并采用 MIT 许可。

## 版权与许可

Copyright © 2026 YZCC.NET

本项目采用 [MIT License](LICENSE) 授权，详见 `LICENSE` 文件。
