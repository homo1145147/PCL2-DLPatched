# PCL2-DLPatched

> 基于 [Plain Craft Launcher 2](https://github.com/Meloong-Git/PCL) 2.99.0.0 的第三方修改版。
> 核心目标是**恢复被上游关闭的 Minecraft 下载功能**，并把写死的下载源改成**可配置的源列表**。

**当前版本**：`PCL 2.99.0-DLP-Beta v0.1`

本项目与龙腾猫跃及 PCL 官方项目**无关**，属于非官方修改版。名称、版本标识与界面提示均已标明这一点。

---

## 目录

- [为什么有这个项目](#为什么有这个项目)
- [功能特性](#功能特性)
- [使用说明](#使用说明)
- [自定义下载源](#自定义下载源)
- [整合包列表](#整合包列表)
- [构建](#构建)
- [项目结构](#项目结构)
- [已知限制](#已知限制)
- [许可与致谢](#许可与致谢)

---

## 为什么有这个项目

上游 2.99.0.0 以「遵守相关法律法规」为由关闭了 MC 下载，实现方式是一行代码：

```vb
' Plain Craft Launcher 2\Modules\ModSecret.vb
Public Const RestrictMcDownload As Boolean = False   ' 上游为 True
```

这是一个 `Const`，**编译期会被内联**，所有引用点都被折叠成 `If True Then Throw`。也就是说，官方发布出来的 exe 里**不存在一个可以翻转的开关**，对二进制做补丁需要 IL 级手术。

相比之下，改源码重编译只需要动一个字符。本项目走的是这条路，并在此之上做了两件事：

1. 把下载源从写死改成**可增删排序的列表**，支持自建 CDN
2. 内置了可用的微软登录 Client ID，省去自行申请的麻烦

---

## 功能特性

### 相对上游 2.99.0.0 的差异

| 功能 | 上游 2.99.0.0 | 本项目 |
| --- | --- | --- |
| 原版游戏下载 | 关闭 | ✅ 恢复 |
| 整合包安装 | 关闭 | ✅ 恢复 |
| 下载源 | 写死 Mojang / BMCLAPI | ✅ 可增删、排序、启停 |
| 正版登录 | 需自行申请 Client ID | ✅ 已内置（已通过应用注册审核） |
| 整合包列表 | 无 | ✅ 从清单拉取，一键安装 |
| 主题切换 | 赞助解锁 | ❌ 移除入口（许可要求，见下） |
| 百宝箱小工具 | 未提供 | ❌ 移除（保留「你知道吗」提示文本） |
| 更新检查、联网公告 | 有 | ❌ 不包含 |

### 已恢复的功能

- **原版游戏下载**：与 2.99.x 及更早版本一致，可正常获取版本列表、安装任意版本
- **整合包安装**：支持 CurseForge / Modrinth / MMC / HMCL / MCBBS 等格式
- **库文件与资源文件**：走同一套源列表调度

### 本分支新增

- **自定义下载源页面**：增删源、拖动排序、启停、连通性测试
- **整合包列表页面**：从指定清单地址拉取整合包，选中即安装
- **下载来源提示**：版本列表加载后，若来源不是 Mojang 官方，页面顶部会标注当前解析自哪个源

---

## 使用说明

### 获取

推荐**本地编译**（见[构建](#构建)），产物是完整的 `bin` 目录。

GitHub Actions 的 Artifact 目前只上传单个 `PCL2_DLPatched.exe`。若单独运行异常，请改用本地编译的完整 `bin` 目录。

> **请把整个文件夹一起用**。`exe` 依赖同目录的 `MeloongCore.dll`、`PCLCS.dll`、`PCL\libwebp.dll` 等文件。
>
> 建议单独放一个文件夹，不要与其他版本的 PCL 混放。各版本共用注册表路径 `HKCU\Software\PCLDebug`，混放容易互相覆盖设置。

### 自定义下载源

入口：**下载 → 左侧「设置」分组 → 自定义下载源**

可以：

| 操作 | 说明 |
| --- | --- |
| 添加 | 填写名称与根地址，如 `https://mc-cdn.example.com` |
| 排序 | 列表顺序即优先级，靠前的源先被尝试 |
| 启停 | 取消勾选临时停用 |
| 测试 | 拉取第一个启用源的版本清单，报告耗时与版本数 |

### 整合包列表

入口：**下载 → 左侧「设置」分组 → 公会整合包**

从清单地址拉取整合包列表，**点整行即可安装**，无需自己找文件。

- 拉取成功：左下角绿色提示
- 拉取失败：左下角红色提示，页面内保留上次成功的结果，可点「刷新」重试
- 清单地址可在页面上修改并被记住

### 命令行环境变量

以下凭据支持环境变量覆盖，便于自建构建：

| 变量名 | 用途 |
| --- | --- |
| `PCL_MS_CLIENT_ID` | 覆盖内置的微软登录 Client ID |
| `PCL_CURSEFORGE_API_KEY` | CurseForge API Key |

---

## 自定义下载源

### 两种解析模型（重要）

这是最容易误解的地方：

| 模型 | 用于 | 行为 |
| --- | --- | --- |
| **域名替换** | 内置源（BMCLAPI 等） | `https://piston-data.mojang.com/...` → `https://bmclapi2.bangbang93.com/...` |
| **清单入口** | 自定义源 | 只取版本清单；版本 JSON 与所有文件地址**沿用清单里自带的 URL**，不做任何替换 |

### 自定义源需要满足的条件

1. **清单可访问**：`{根地址}/mc/game/version_manifest_v2.json`
   - 失败会回退 `version_manifest.json`
   - 也接受直接填写完整的 `.json` 地址
2. **清单里 `versions[].url` 可访问**
3. **版本 JSON 里的地址都指向该 CDN 自己**：
   - `downloads.client.url`
   - `libraries[].downloads.artifact.url`
   - `assetIndex.url`
   - `logging.client.file.url`

满足以上条件时，整个链路（版本 JSON → 客户端 → 库文件 → 资源文件）会全部走该 CDN。

### 关于 Referer

上游会给**所有非模拟浏览器请求**附加一个伪造的 `Referer`。该头会触发部分镜像的防盗链（返回 403）。

本分支已改为**仅在模拟浏览器请求头时才附加**。如果你使用的镜像另有 UA 或 IP 限制，仍可能遇到 403。

---

## 整合包列表

### 清单格式

清单是一个 JSON 文件，支持两种写法，也**允许 `//` 注释与尾随逗号**：

```jsonc
{
  "packs": [
    {
      "name": "示例整合包",              // 必填：显示名称
      "version": "1.0.0",               // 选填：显示为「示例整合包 v1.0.0」
      "summary": "一句话简介",           // 选填：显示在第二行
      "url": "https://example.com/pack.mrpack",  // 必填：.mrpack 的直链
      "gameVersion": "1.21.1",          // 选填：仅用于显示
      "updated": "2026-11-28"           // 选填：仅用于显示
    }
  ]
}
```

也可以直接是数组：`[ { ... }, { ... } ]`

`name` 与 `url` 缺失的条目会被静默跳过，不影响其他条目。

### 安装流程

```
拉取清单 → 渲染列表 → 点击整行 → 询问版本名 → 下载 .mrpack → 调用 ModpackInstall 安装
```

安装复用 PCL 原有的整合包安装逻辑，与资源页的整合包安装走同一条路径。

---

## 构建

### 环境要求

- Windows 10 / 11
- [.NET SDK](https://dotnet.microsoft.com/download)（仅用于还原 `PCLCS` 的 NuGet 依赖）
- [Visual Studio 2022 Build Tools](https://visualstudio.microsoft.com/downloads/) 或 Visual Studio，需包含：
  - **.NET 桌面开发**工作负载
  - **.NET Framework 4.8 目标包**
  - **.NET Framework 4.8 SDK**

> 只装 .NET SDK 不够：主工程是 `.vbproj`（.NET Framework 4.8 + WPF），需要 Build Tools 提供的 MSBuild 与 VB 编译器。

### 构建步骤

```powershell
# 1. 拉取子模块（MeloongCore 是必需依赖，空目录会导致编译失败）
git submodule update --init --recursive

# 2. 还原 NuGet 包
dotnet restore PCLCS\PCLCS.csproj

# 3. 编译
msbuild "Plain Craft Launcher 2\Plain Craft Launcher 2.vbproj" -p:Configuration=Release
```

产物：`Plain Craft Launcher 2\bin\PCL2_DLPatched.exe`

> 编译报「文件被占用」= 正在运行的 `PCL2_DLPatched.exe` 锁住了输出，先关掉它。

### 通过 GitHub Actions 构建

`.github/workflows/build.yml` 在推送 `main` 分支或手动触发时，构建 Debug 与 Release 两个配置。

> Fork 仓库的 Actions 默认不执行 workflow，首次使用请到 **Settings → Actions** 启用。

---

## 项目结构

```
Plain Craft Launcher 2/
├── Modules/
│   ├── ModSecret.vb                下载开关、请求头、登录 Client ID、主题
│   ├── ModMain.vb                  全局状态、页面实例、提示条
│   ├── Base/
│   │   ├── ModBase.vb              版本号、程序名、内嵌图片路径
│   │   └── ModNet.vb               网络请求
│   └── Minecraft/
│       ├── DlSourceRule.vb         单个下载源的规则（名称/清单/替换表）
│       ├── DlSourceRegistry.vb     内置源定义（Mojang、BMCLAPI）
│       ├── DlSourceConfig.vb       源配置的读写与转换
│       ├── ModDownload.vb          下载调度、源展开
│       ├── ModModpack.vb           整合包安装
│       └── ModPackList.vb          整合包清单拉取与解析
├── Pages/
│   ├── PageDownload/
│   │   ├── PageDownloadSource.xaml     自定义下载源配置
│   │   ├── PageDownloadGuildPack.xaml  整合包列表
│   │   └── PageDownloadInstall.xaml    原版游戏下载
│   └── PageSetup/
│       └── Settings.vb             所有设置项注册
└── Plain Craft Launcher 2.vbproj   工程文件（新增文件必须在此登记）
```

### 改动提醒

- 新增 `.vb` 或 `.xaml` 文件后，**必须**在 `.vbproj` 中登记，否则不参与编译
- 新增设置项要在 `Settings.vb` 注册：`Settings.Get` 对**未注册**的键会抛 `KeyNotFoundException`，而不是返回默认值
- `Settings.vb` 的集合初始化器里，**注释只能写在上一项的行尾**，独占一行会导致整段语法错误
- 若改动程序集名（`<AssemblyName>`），必须**全局替换**所有 `pack://…;component/…` 资源 URI，以及 `clr-namespace:PCL;assembly=…` 中的程序集名——这些是硬编码字符串，XAML 不会自动跟着改，漏一处就会有一批图片或控件加载失败

---

## 已知限制

| 限制 | 说明 |
| --- | --- |
| 自定义源不校验版本数量 | 上游要求 `Versions.Count >= 200`，自定义源不受此限。副作用：源返回错误页但能解析成合法 JSON 时，可能显示异常空列表 |
| 不包含更新检查与联网公告 | 上游这两部分依赖未公开实现，本分支为空壳，启动器不会自动更新 |
| 主题切换已移除 | 为遵守上游许可要求（界面主色相需保持蓝色），仅保留不透明度与背景自定义 |
| 编译产物未签名 | Windows SmartScreen 可能弹出提示 |
| 登录依赖应用注册 | 内置 Client ID 若被撤销，正版登录将不可用，可用 `PCL_MS_CLIENT_ID` 覆盖 |

---

## 许可与致谢

本项目是 **Plain Craft Launcher 2** 的修改版本，遵循上游的 [PCL 分发有限许可](./LICENCE) 与《PCL 存储库合理使用指南》。

本分支履行的义务：

- 名称以 `PCL` 开头并标明第三方修改（`PCL2-DLPatched`）
- 保留作者龙腾猫跃的署名与赞助链接
- 继续使用同一许可文件
- 实现与上游一致的正版游戏劝导
- **界面主要色相保持蓝色**（因此移除了主题切换）

### 致谢

- **原项目**：[Meloong-Git/PCL](https://github.com/Meloong-Git/PCL) —— 龙腾猫跃 & HerobrineXia
- **MeloongCore**：[Meloong-Git/MeloongCore](https://github.com/Meloong-Git/MeloongCore)（子模块）
- **镜像与工具**：BMCLAPI（bangbang93）、MC 百科、MCIM 等，详见「更多 → 关于与鸣谢」

**PCL 下载**：[meloong.com/pcl](https://meloong.com/pcl)　|　**赞助作者**：[爱发电](https://meloong.com/afd/a/LTCat)

---

## 注意

- 本项目的编译产物**未获得官方支持**。遇到问题请在本仓库提 Issue，**不要打扰 PCL 原作者**
- 请支持正版游戏。使用正版账号登录需拥有有效的 Minecraft: Java Edition 授权
- 下载功能仅提供获取渠道，**不构成对游戏本体的任何授权**
- 请勿将本项目用于商业用途或二次分发整合了受版权保护资源的内容
