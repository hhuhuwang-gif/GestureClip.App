# GestureClip

<p align="center">
  <img src="docs/images/gestureclip-icon.png" alt="GestureClip" width="96" />
</p>

<p align="center">
  <strong>Windows 本地优先</strong>的剪贴板历史、鼠标手势与快捷操作宏
</p>

<p align="center">
  <a href="https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest"><img src="https://img.shields.io/github/v/release/hhuhuwang-gif/GestureClip.App?label=latest&color=0071E3" alt="Latest release" /></a>
  <a href="https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest"><img src="https://img.shields.io/badge/platform-Windows%20x64-lightgrey" alt="Platform" /></a>
  <img src="https://img.shields.io/badge/runtime-self--contained-success" alt="Self-contained" />
  <img src="https://img.shields.io/badge/privacy-local%20first-blue" alt="Local first" />
</p>

<p align="center">
  找回复制过的文字和图片 · 右键一划执行常用操作 · 录制并回放重复操作<br />
  <strong>不登录 · 不上传 · 不云同步</strong>
</p>

<p align="center">
  <a href="https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest"><strong>⬇ 下载最新版（Latest）</strong></a>
  ·
  <a href="https://github.com/hhuhuwang-gif/GestureClip.App/releases/download/v0.6.55-beta/GestureClip-v0.6.55-beta-win-x64.zip"><strong>v0.6.55 Beta zip</strong></a>
  ·
  <a href="https://github.com/hhuhuwang-gif/GestureClip.App/releases/tag/v0.6.55-beta">Release 说明</a>
  ·
  <a href="CHANGELOG.md">更新日志</a>
</p>

![GestureClip 设置首页](docs/images/settings-home.png)

---

## 目录

- [30 秒上手](#30-秒上手)
- [当前版本](#当前版本v0655-beta)
- [核心功能](#核心功能)
- [数据与隐私](#数据与隐私)
- [安装与更新](#安装与更新)
- [常见问题](#常见问题)
- [开发与发布](#开发与发布)
- [截图](#截图)

---

## 30 秒上手

更完整的图文导览见 [docs/DEMO_30S.md](docs/DEMO_30S.md)。代码签名说明见 [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md)。

| 你想做的事 | 怎么做 |
| --- | --- |
| 打开剪贴板历史 | `Ctrl + \`` |
| 找回刚复制过的文字 / 图片 | 历史里搜索 → 双击复制，或 Enter 粘贴 |
| 右键手势 | **按住右键**上划复制、下划粘贴、左划后退、右划前进 |
| 录制操作宏 | 按住右键画 `<` 开始或停止，画 `>` 回放或中止。也可用 `F8` / `F9` |
| 本地文本处理 | `Ctrl + Shift + Q` 打开快捷动作 |
| 区域 / 窗口截图 | `Ctrl + Shift + PrintScreen` 框选区域；窗口截图与滚动长截图在设置页、托盘菜单或手势动作中触发 |
| 工位小熊（可选） | 托盘 → 工位小熊 → 填月薪与上下班时间 |

推荐下载 **Setup zip**，解压后双击 `Setup.cmd` 安装到当前用户目录；也可解压便携 zip 后直接双击 `GestureClip.exe`（Windows x64 self-contained，一般**无需**安装 .NET）。

---

## 当前版本：v0.6.55 Beta

| 资源 | 链接 |
| --- | --- |
| **推荐下载（Latest）** | [Releases / latest](https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest) |
| 安装包 | [GestureClip-Setup-v0.6.55-beta-win-x64.zip](https://github.com/hhuhuwang-gif/GestureClip.App/releases/download/v0.6.55-beta/GestureClip-Setup-v0.6.55-beta-win-x64.zip) |
| 便携包 | [GestureClip-v0.6.55-beta-win-x64.zip](https://github.com/hhuhuwang-gif/GestureClip.App/releases/download/v0.6.55-beta/GestureClip-v0.6.55-beta-win-x64.zip) |
| 校验文件 | [SHA256SUMS.txt](https://github.com/hhuhuwang-gif/GestureClip.App/releases/download/v0.6.55-beta/SHA256SUMS.txt) |
| 历史版本 | 旧版在 Releases 里标记为 **Pre-release**，默认请用 Latest |

### 本版亮点（v0.6.55）

- **长截图完成反馈**：长截图结束后右下角弹出不抢焦点的完成提示（置顶、自动淡出、底部进度条），成功时显示是否已到页面底部 / 达到最大高度、输出尺寸、帧数与「已复制到剪贴板」；失败时给出重试、手动分段或 `Win + Shift + S` 建议，主动取消不提示；热键、手势、托盘、设置页与覆盖层入口统一生效，托盘重复气泡已移除。
- **高缩放显示下截图不再被放大**：125% / 150% 显示缩放下仍按物理像素采集，写入剪贴板前按系统缩放（`GetDpiForSystem()/96`）高质量降采样为逻辑像素（96 DPI），粘贴到浏览器、聊天窗口保持屏幕实际大小；100% 缩放输出原图不变。
- **修复任务栏默认图标**：「文本差异对比」与长截图滚动提示窗口补齐应用图标，任务栏不再显示 Windows 默认图标。
- **启动构造去阻塞**：设置页维护数据改为后台线程读取后再回 UI 线程更新，ViewModel 构造内部耗时 241–369 ms → 66–86 ms，命令与加载时序不变。
- **表格与时间戳本地转换**：快捷动作新增「CSV 转 Markdown 表格」「Markdown 表格转 CSV」「时间戳转日期时间」，支持 RFC 4180 引号字段与 10/13 位时间戳，纯本机处理。
- **多选一键整理流水线**：多选记录右键新增「一键整理并复制（清洗+去重+JSON 格式化）」与「一键整理并导出 Markdown（清洗+去重+JSON 格式化）」，操作步数（选中后）约 20 → 2 步。
- **大历史拼音搜索数量级提速**：新增拼音首字母覆盖索引（迁移 12）与旧数据运行时回退；10k 文本 + 1k 图片首搜中位 298.4 → 28.7–33.8 ms，50k + 5k 1359.3 → 161.5–178.1 ms。

v0.6.54 引入的图片 OCR 取字、多选合并/文本差异、Markdown 汇总、快捷动作收藏与最近使用、拼音首字母搜索与启动/搜索提速全部保留。

详见 [v0.6.55 Release 说明](docs/github-release-v0.6.55-beta.md)。

### 延续功能（v0.6.45）

- **滚动真正顺滑**：设置窗口改为 DWM 合成窗口，不再被 WPF 强制软件渲染；平均帧间隔从 18~20ms 降到 16~17ms，滚轮按下立即响应。
- **手势提示更好看**：HUD 改为数码方块流动渐变，方块内青→靛→紫→品红缓慢流动，配斜向副数据流与扫描光柱。
- **最大化不再挡任务栏**：最大化尺寸约束在显示器工作区内。详见 [v0.6.45 Release 说明](docs/github-release-v0.6.45-beta.md)。

### 延续功能（v0.6.43）

- **粘贴更快更稳**：纯文本粘贴改为等待真实目标焦点和按键释放，移除固定延迟，失败直接报错，避免重复粘贴。
- **快捷动作中心**：新的双栏预览界面，支持 Shift+Enter 预览、Ctrl+Enter 处理并粘贴、F5 刷新。
- **应用手势与深色主题**：可复制应用配置、快速录入方向，并完成应用配置、粘贴队列、休息提醒的浅深主题统一。详见 [v0.6.43 Release 说明](docs/github-release-v0.6.43-beta.md)。

### 更早版本延续功能

- **手势响应专项优化**：全局鼠标钩子迁到独立线程，UI 忙碌时仍能及时接收手势
- **高频轨迹合帧**：HUD 约 24ms 刷新一次，只绘制最新帧，快速拖动不再淹没 UI 队列
- **轻量轨迹渲染**：移除全屏实时模糊阴影，保留双层发光效果并降低 GPU / 软件渲染压力
- **剪贴板稳定性增强**：快速连续复制按顺序处理，图片与瞬时读取失败不再容易丢失
- **滚轮手势**：按住右键滚滚轮切标签（动作可改、可连发、不弹菜单）
- **剪贴板增强**：以文件形式复制（.txt/.png）、F2 就地编辑、二维码扫码带走、**图片贴图置顶**
- **小熊迷你挂件**：桌面常驻已赚 + 倒计时小胶囊，可换自定义桌宠 GIF
- **小熊升级**：节假日倒计时、收益秒级跳动、活动驱动休息判断、加班统计
- **Hub 液态玻璃视觉升级**：镜面高光描边、内部光泽、环境色晕（亮 / 暗双主题）
- 修复暗色主题无 Mica 回退时窗口背景误用浅色
- **含 0.6.38**：剪贴板搜索修复与增强（拼音首字母、`re:` 正则、链接筛选）、文本工具

---

## 适合谁？

- 每天大量复制粘贴的办公、客服、运营、开发、写作用户
- 想用鼠标手势提速，但不想装臃肿软件
- 需要**本机**剪贴板历史，拒绝内容上云
- 想要轻量、可关闭的打工状态反馈（工位小熊）

---

## 核心功能

### 1. 剪贴板历史

- 文本 + 图片 / 截图，支持搜索（拼音首字母 / `re:` 正则 / 链接筛选）、固定、收藏、多选合并复制
- 条目从历史里成功复制或粘贴后，左侧色条变绿，并显示「已复制」。还没再次使用的记录保留类型颜色：蓝色为普通文本、紫色为图片、橙色为置顶。绿色在重启后重置。
- **F2 就地编辑**：选中历史直接改内容，覆盖原记录不新建
- **以文件形式复制**：文本变 .txt、图片变 .png，直接 Ctrl+V 粘贴到资源管理器
- **生成二维码**：文本条目本机生成二维码，手机扫码带走，不上传
- **贴图置顶**：历史图片一键贴到桌面变置顶参考图（拖动 / 滚轮缩放 / 双击关闭，可贴多张）
- **图片 OCR 取字**：复制/截图进来的图片会在本机自动识别文字（Windows 自带 OCR，不上传）；图片行直接显示 OCR 摘要，右键「复制图片中的文字（OCR）」即可把文字作为纯文本复制，多选可合并；没有识别到文字时会给出提示
- **多选合并为新记录**：多选至少两条文本记录，右键「合并为新记录（按顺序，保留原记录）」按顺序用换行生成一条新的普通文本历史记录，原记录不变，可继续编辑、置顶、收藏或导出；只支持文本、本机处理
- **文本差异对比**：多选恰好两条文本记录，右键「对比文本差异（恰好两条文本）」，打开本机差异窗口按行查看新增/删除/相同内容与行号，并统计行数；可「复制差异结果」到剪贴板。只读对比、不修改原记录、不上传
- **多选导出 Markdown 汇总**：多选几条文本或图片记录，右键「导出选中为 Markdown 汇总」，生成一个本机 `.md` 文件（按所选顺序包含时间、来源、文本内容或图片 OCR 文字），同时把文件复制到剪贴板，可直接粘贴到文件夹/邮件；整理会议纪要、资料摘录不用再逐条导出
- **一键整理并复制 / 导出 Markdown**：多选记录右键「一键整理并复制（清洗+去重+JSON 格式化）」或「一键整理并导出 Markdown（清洗+去重+JSON 格式化）」，自动清洗行尾空白与多余空行、把有效 JSON 格式化为缩进文本、按整理后内容去重并保留首次出现顺序；复制版合并成一段进剪贴板，导出版生成单个 `.md` 并复制文件，图片使用清洗后的本机 OCR 文字；只读原记录、纯本机处理
- **CSV ↔ Markdown 表格与时间戳转日期时间**：快捷动作面板新增「CSV 转 Markdown 表格」（支持引号字段、引号内逗号/换行）、「Markdown 表格转 CSV」（按需加引号）与「时间戳转日期时间」（10 位秒/13 位毫秒 → 本地 `yyyy-MM-dd HH:mm:ss`，非法输入提示失败）；搜索「CSV」「时间戳」即可找到，纯本机处理、不上传
- 可暂停记录；数据在本机 SQLite

![紧凑剪贴板历史，选中项右侧显示快捷操作](docs/images/clipboard-history.png)

### 2. 快捷键

| 默认快捷键 | 作用 |
| --- | --- |
| `Ctrl + \`` | 打开 / 关闭剪贴板历史 |
| `Ctrl + Shift + Q` | 快捷动作面板（本地文本助手） |
| `Ctrl + Shift + V` | 纯文本粘贴（可在设置中改） |
| `Ctrl + Shift + PrintScreen` | 区域截图（被占用时回退 `Ctrl + Alt + PrintScreen`） |

均可在设置中修改。

### 桌面截图与滚动长截图

- **区域截图**：按 `Ctrl + Shift + PrintScreen` 进入全屏冻结覆盖层，拖拽框选区域后选区下方显示操作条：可选「完成」立即截图（`Enter`）、「长截图」以该选区开始滚动拼接、「重选区域」或「窗口截图」；鼠标悬停会自动高亮鼠标下方窗口并提示尺寸，单击（或 `Enter`）即可捕获该窗口，`Esc` 或右键取消。结果写入剪贴板并进入历史。
- **窗口截图 / 滚动长截图**：设置页「剪贴板 → 截图」或托盘菜单可直接触发；也可在鼠标手势动作中绑定「区域截图 / 窗口截图 / 滚动长截图」。
- **滚动长截图**：自动向下滚动并拼接（按选区高度自动决定每帧滚动步数，等待页面滚动稳定后截帧；匹配时忽略固定页头/页脚与滚动条区域，并容忍亚像素文字渲染噪点），最多 30 帧、最大高度 16000 px。自动滚动失败时会切入手动回退，按提示选择「继续截图 / 完成保存 / 取消」，取消不会写入剪贴板。
- **限制**：滚动长截图尽力而为，硬件加速窗口、DRM 内容、无限滚动或动态内容可能无法正确拼接；失败时请改用手动分段截图或 Windows 系统截图工具。

### 3. 快捷动作（本地助手）

对当前剪贴板文本做**纯本地**处理：去空格、大小写、JSON 美化/压缩、URL 编解码、HTML→纯文本、链接去追踪参数等。  
搜索框支持动作名、分类、用途和拼音首字母（如 `qcsw` 命中「去除首尾空格」）。

结果可预览、写回剪贴板或直接粘贴。每个动作可点 ☆ 收藏/取消收藏（收藏置顶），执行成功的动作自动记为「最近使用」并按最近顺序靠前（最多 8 条）；收藏与最近记录只保存在本机设置。**不登录、不上传。**

### 4. 鼠标右键手势

按住右键划出轨迹，松开执行。

| 手势 | 默认动作 |
| --- | --- |
| 上划 | 复制 `Ctrl+C` |
| 下划 | 粘贴 `Ctrl+V`（智能粘贴默认保留原格式，仅按显式应用规则转换） |
| 上下 / 下上 | 回车 / Esc |
| 左 / 右 | 后退 / 前进 |
| 左右 / 右左 | 全选 / 撤销 |
| 下左 | 粘贴并回车 |
| **按住右键 + 滚轮** | 上 / 下一个标签页（可改任意动作，滚一格触发一次） |

可在设置中自定义绑定；支持左键增强、摇杆手势、屏幕边缘角落触发等高级手势。

![手势设置](docs/images/settings-gestures.png)

![动作绑定](docs/images/gesture-bindings.png)

### 5. 快捷操作宏

在设置左侧打开「录制」。切换到目标应用后，按 `F8` 或按住右键画 `<` 开始录制鼠标、键盘和滚轮，再操作一次停止并保存。选中已保存的宏后，按 `F9` 或画 `>` 回放。回放右上角显示进度，用 `Esc` 或再画一次 `>` 中止。

![按住右键画小于号录制或停止，画大于号回放或中止](docs/images/macro-gestures.png)

### 6. 手势 HUD + 工位小熊（可选）

划手势时，浮层显示方向、动作和快捷键，底色随工作时段切换。工位小熊可查看今日收益估算、下班倒计时、复制和粘贴统计。两项都可在设置中关闭。

- **今日已赚每秒跳动** + 距周末 / 法定节假日倒计时（本地内置假日表）
- **活动驱动休息判断**：离开电脑 5 分钟自动算休息，人在休息不弹提醒（只看键鼠空闲，不识别应用）
- 过了下班点显示**加班账**：已加班时长 ≈ 白送老板多少钱
- **迷你挂件**：桌面常驻置顶小胶囊（已赚 + 倒计时），可拖动、可换自定义桌宠图（GIF 会动）

![下午暖红色手势浮层：上划复制](docs/images/gesture-hud-workbear.png)

![工位小熊](docs/images/workbear-panel.png)

---

## 数据与隐私

| 原则 | 说明 |
| --- | --- |
| 本地优先 | 不需要账号，不云同步 |
| 不上云 | 不上传剪贴板正文、图片、工资与统计 |
| 最小权限 | 不读浏览器正文、密码、Token、Cookie |
| 可关可清 | 可暂停剪贴板 / 手势；可清空历史；可设应用黑名单 |
| 安全导出 | 诊断包仅含状态报告与日志清单，不含数据库、图片原图或原始日志正文；日志不记录剪贴板正文 |

```text
数据：%LOCALAPPDATA%\GestureClip\gestureclip.db
日志：%LOCALAPPDATA%\GestureClip\logs\
```

**覆盖更新程序不会删除**历史与设置。更多：[PRIVACY.md](PRIVACY.md) · [KNOWN_ISSUES.md](KNOWN_ISSUES.md) · [ROADMAP.md](ROADMAP.md)

---

## 安装与更新

1. 打开 [最新 Release（Latest）](https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest)
2. 下载 `GestureClip-v*-win-x64.zip`（可对照 `SHA256SUMS.txt`）
3. 若已在运行：先退出，任务管理器确认无 `GestureClip.exe`
4. 解压覆盖旧目录（或新目录首次使用）
5. 双击 `GestureClip.exe`

应用内：**设置 / 托盘 → 检查更新** 可读取 GitHub 官方 Release、断点续传下载并校验 SHA-256 后安装。

用户数据始终在 `%LOCALAPPDATA%\GestureClip\`。详见 [UPDATE.md](UPDATE.md)。

> 当前 Beta **默认可能未代码签名**（需配置签名证书后才会签名），SmartScreen 可能提示「未知发布者」，属预期现象。
> Releases 列表里旧版本标为 **Pre-release**，请优先下载带 **Latest** 的版本。

---

## 常见问题

**管理员窗口里手势 / 粘贴不生效？**  
普通权限进程通常无法控制管理员窗口。需要时请以管理员身份运行 GestureClip。

**图片搜不到？**  
清空搜索框，或切到「图片」筛选。

**从历史复制网页 / ChatGPT 内容再贴不完整？**  
v0.6.37 起历史再复制会统一写成纯文本；也可用「复制为纯文本」或 `Ctrl+Shift+C`。

**剪贴板图片粘到别的软件无效？**  
复制图片时会同时写入 Bitmap / PNG / DIB。

**检查更新失败？**  
程序会分别提示网络错误与 SHA-256 完整性错误；网络不可用时仍可到 [Latest](https://github.com/hhuhuwang-gif/GestureClip.App/releases/latest) 手动下载。

**为什么 GitHub 上还有很多旧版本？**  
历史包仍保留下载；已标为 Pre-release。日常请只用 **Latest = v0.6.55 Beta**。

---

## 开发与发布

连续复制、纯文本粘贴、附件导出和键盘分类操作见 [办公快捷操作](docs/OFFICE_WORKFLOW.md)。

安装 .NET 8 SDK，双击 `build-exe.bat` 完成测试和便携版构建，双击 `Start-GestureClip.bat` 启动。

`Start-GestureClip.bat` 是**一键启动**：双击即可。它会先比对源码与可执行文件的时间戳——
产物是新的就直接启动（约 1 秒），源码更新过就静默做一次增量 Release 编译（约 10 秒）再启动，
不弹菜单、不用按键，也不会静默跑旧代码。

```powershell
.\Start-GestureClip.bat                 # 一键启动：需要时先增量编译 Release，再启动
.\Start-GestureClip.bat --quick         # 改用 Debug 增量编译，改 UI 时最快
.\Start-GestureClip.bat --packaged      # 启动 artifacts\release 里的便携版（不编译）
.\Start-GestureClip.bat --publish       # 完整出包：restore + 全部测试 + publish（分钟级）
.\Start-GestureClip.bat --rebuild       # 无条件重建当前目标后启动
.\Start-GestureClip.bat --no-build      # 不检查不编译，直接启动现有产物
.\Start-GestureClip.bat --ask           # 仅在产物陈旧时显示旧的三选一菜单
.\Start-GestureClip.bat --trace-scroll  # 其余参数原样转发给 GestureClip.exe
.\Start-GestureClip.bat --trace-ui      # 记录设置窗口构造、XAML 载入与切页耗时
.\Start-GestureClip.bat --trace-mem     # 每 15 秒输出一次内存构成（工作集/私有/托管堆/位图缓存/窗口数）
```

```powershell
# 构建便携版 + 安装包（包含测试；每次测试限时 60 秒）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
# 正式发版：本机缺 Inno Setup 时直接失败，避免产出没有 Setup.exe 的 release
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1 -RequireSetup
# 校验 SHA256、包内程序一致性与本地数据排除
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-release.ps1 -RequireSetup
# UI 性能护栏：启动/建窗/显示耗时超预算即返回非零（需先退出正在运行的实例）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-ui-performance.ps1
```

产物统一在 `artifacts\release\`，可执行文件为 `GestureClip\GestureClip.exe`。开发命令、目录职责见 [开发指南](docs/DEVELOPMENT.md)。

---

## 截图

以下界面使用示例数据。剪贴板截图展示当前开发版的使用状态。

| 首页 | 剪贴板设置 |
| --- | --- |
| ![首页](docs/images/settings-home.png) | ![剪贴板](docs/images/settings-clipboard.png) |

| 手势 | 动作绑定 |
| --- | --- |
| ![手势](docs/images/settings-gestures.png) | ![绑定](docs/images/gesture-bindings.png) |

| 手势浮层 | 工位小熊 |
| --- | --- |
| ![HUD](docs/images/gesture-hud-workbear.png) | ![小熊](docs/images/workbear-panel.png) |

---

<p align="center">
  Made for Windows · Local first · <a href="https://github.com/hhuhuwang-gif/GestureClip.App/issues">反馈 Issue</a>
</p>
