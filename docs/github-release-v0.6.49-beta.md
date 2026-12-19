# GestureClip v0.6.49 Beta

Windows 本地剪贴板历史、鼠标手势和快捷操作宏。本版重点是 Rust 拼音搜索性能、界面细节和开机自启修复。

- **Rust 拼音搜索**：拼音首字母匹配核心迁入 Rust 原生库。热路径改用固定缓冲区单次扫描，不再为每条文本创建中间序列。本机连续两次 Release 基准分别提速 13.8 倍和 16.1 倍；旧 C# 中位耗时为 1111.944–1181.328 ms，Rust 为 80.807–73.450 ms。
- **界面精修**：设置首页、剪贴板浮层、快捷动作中心和引导页统一颜色、细边、阴影及控件状态，保持浅色和深色主题一致。
- **开机自启修复**：修复 Release 构建被误判为开发运行、自启项登记错误目标的问题。命令现在指向当前 `GestureClip.exe`，带引号的路径也能正确识别。

## 验证结果

- Rust 核心测试：6 / 6 通过。
- .NET 测试：1063 / 1063 通过。
- Release 构建通过，GitHub Actions 同时执行安装包构建和发布资产校验。

## 下载与更新

- `GestureClip-Setup-v0.6.49-beta-win-x64.zip`：解压后运行 `Setup.cmd`。
- `GestureClip-v0.6.49-beta-win-x64.zip`：便携版，解压后运行 `GestureClip.exe`。
- `SHA256SUMS.txt`：校验下载文件。
- 更新前先从托盘退出旧版；剪贴板历史、设置与宏仍保存在 `%LOCALAPPDATA%\GestureClip`。
