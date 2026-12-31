# EpicGiftDesk · 免费游戏助手

在 Windows 上查看 Epic 游戏商城的每周赠送、其他限时免费和长期免费游戏。可以只浏览，也可以登录自己的 Epic 账号，核对清单后把符合条件的游戏加入游戏库。**无需下载游戏或安装 Epic 启动器。**

**[下载 Windows x64 程序包 · v4.0.1](https://github.com/ShiyiR2026/EpicGiftDesk/releases/download/v4.0.1/EpicGift401-Windows-x64.zip)**　·　[发行说明与源码包](https://github.com/ShiyiR2026/EpicGiftDesk/releases/tag/v4.0.1)　·　[SHA-256 校验值](./EpicGift401-SHA256.txt)

## 从手机看到这个项目？

把本页链接发到电脑，或者在电脑上打开 **github.com/ShiyiR2026/EpicGiftDesk**。点击上面的 Windows x64 程序包。GitHub 的绿色 Code 按钮下载的是源代码。

## 开始使用

1. 请使用 Windows x64，需 [.NET Framework 4.8](https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48) 和 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/zh-cn/microsoft-edge/webview2/)。
2. 核对压缩包后选择「全部解压」，保留 `deps` 文件夹，双击 `EpicGift40.exe`。主程序未签名，遇到安全警告时请先核实来源，勿关闭安全防护。
3. 点「联网刷新目录」，选择「限时免费」或「长期免费」。浏览目录无需登录。试玩单独列出。
4. 如需入库，先阅读[隐私与风险说明](src/PRIVACY.md)，在 Epic 页面登录，检查账号和勾选范围，再确认领取。只想查库可用「批量查库」。

助手仅尝试提交目标游戏本体匹配且应付总额明确为零的订单。**新用户的两项定时领取默认关闭**，从 4.0 升级会保留原设置。遇到验证、协议或无法确认的订单时需要本人处理。出现启动器询问时，无需点击任一选项。

## 4.0.1 更新与限制

修复商城会话检查跳转被误拦截导致的刷新超时，并改进免费目录分页读取。可分别查看周免、折扣区和长期免费区的刷新结果。商品、价格和可领取范围会随时间、平台、地区和账号变化，请以 Epic 商城为准。

这是个人开发的非官方工具，与 Epic Games 无隶属或合作关系。自动操作可能导致误判、漏领或账号受限。本版已测试模拟结算和下载拦截，未用真实订单验证下单成功率。

[完整使用说明](src/README.md) · [构建方法](src/BUILD.md) · [测试范围](src/TESTS.md) · [第三方组件](src/deps/SDK-NOTICE.md)

## 反馈问题

可以在 [Issues](https://github.com/ShiyiR2026/EpicGiftDesk/issues) 中说明版本、故障步骤及可公开的提示文字。请勿提交账号、验证码、Cookie、订单号、浏览器数据或未打码的截图。
