# 构建与复核 4.0.1.0

本包提供公开版源代码和测试，便于检查程序行为或在本机编译。运行成品请另取 EpicGift401-Windows-x64.zip。第三方组件的许可见 deps 文件夹。

## 构建主程序

在 Windows x64 上完整解压到可写目录，推荐使用不带井号的路径。使用带 WPF 和 C# 编译器的 .NET Framework 4.8，在源码根目录打开 PowerShell。无需安装 Office、Visual Studio、Node.js 或还原 NuGet 包即可编译主程序。

~~~powershell
.\build.ps1
~~~

成品为 bin\EpicGift40.exe 和相邻的 bin\deps 文件夹。启动内置商城需要 Microsoft Edge WebView2 Runtime。普通编译只读取随包的 SDK，按固定 SHA-256 校验两个组件。构建时间、编译器和程序集标识可能不同，本地编译结果的哈希值可能与公开包不同。

可选脚本 restore-webview2.ps1 会复查组件版本和微软签名。只在文件缺失或明确指定 -CompareOnline 时才需要向 NuGet 请求 SDK。也可以指定 -Package 和本地 nupkg 文件路径。脚本只接受固定版本及哈希值，遇到不匹配的文件会停止。请在了解来源和脚本内容后再执行。

## 复核逻辑

- App.cs、Main.xaml、Public.cs、Welcome.xaml 负责主界面、联网选择、定时开关和下单确认。Catalog.cs 和 FollowUp.cs 管理状态与重试。
- Inventory.cs、GraphFeed.cs、HtmlShelf.cs 和 browse.js 负责扫描、合并及筛选。catalog-20261231.json 是公开商品快照。epic-real.json 和 verified.json 仅用于测试。
- Store.cs 管理内置浏览器、页面跳转和下载拦截。product.js 核对商品，guard.js 核对结算，region.js 和 launcher.js 处理受限页与启动器提示。
- build.ps1 分别编译成品和测试程序。测试代码、浏览器资料、测试截图和检查脚本不进入成品 EXE。

## 运行测试

测试另需可执行 node 的 Node.js，使用内置模块，无需 npm install。完整测试和浏览器检查还需 WebView2 Runtime 与交互式 Windows 桌面。建议先关闭正在开发的旧实例。

~~~powershell
.\build.ps1 -Quick
.\build.ps1 -Test
.\checks\package.ps1
.\checks\queue.ps1
.\checks\upgrade.ps1
.\checks\proof.ps1
~~~

- Quick 重新构建，执行目录、状态、界面和 JavaScript 测试。Test 包含上述项目，并在隔离浏览器中运行模拟商品页、结算页和异常分支，需数分钟。
- checks 下的四项检查默认针对 bin\EpicGift40.exe。也可以使用 -App 指定另一份完整解压的 4.0.1 程序。它们依次测试实际成品的启动和缺件处理、队列、旧记录迁移、下载与外部协议拦截。
- 使用模拟网页和合成记录，无需 Epic 账号。测试时不要在测试窗口登录。输出位于 bin、obj 和 checks\isolated-*。请勿将这些测试目录或本机的 EpicGiftDesk 数据目录随源码发布。

本次验证范围和限制见 TESTS.md，使用流程和数据处理方式见 README.md 与 PRIVACY.md。
