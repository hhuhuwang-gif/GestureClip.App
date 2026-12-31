# 界面耗时诊断（--trace-ui）

`--trace-ui` 打开设置窗口的耗时埋点，用来回答“打开慢/切页卡”到底慢在哪一段。
默认关闭：这些行对普通用户只是噪音，只在排查时开启。

```powershell
.\Start-GestureClip.bat --trace-ui
```

日志目录 `%LOCALAPPDATA%\GestureClip\logs`，类别 `UiTiming`，共五类：

| 行 | 含义 |
| --- | --- |
| `SettingsWindow constructed in N ms` | `InitializeComponent` 把 8 个页面一次性读进内存 + DI 解析的耗时 |
| `Settings window ready in N ms (cold/warm)` | 从开始建窗到 `Show()` 返回，`cold` 表示本次进程首次打开 |
| `Page 'x' ready in N ms` | 切到某个页面后，到调度器把布局排完为止的耗时（含首次实例化该页视觉树） |
| `Startup blacklist N ms, theme N ms, main window N ms` | 建窗之前的三步：黑名单刷新、主题资源加载、`MainWindow` 构造 |
| `Tray menu N ms, icon N ms, notify icon N ms` | 托盘初始化三段：`ContextMenuStrip` 创建、ICO 解码、`NotifyIcon` 注册 |

## 实测基线（2026-10-27，Release，`--smoke-exit-after-startup` 采样 4 次）

| 指标 | 冷启动首次 | 热（同一构建连续启动） |
| --- | --- | --- |
| `starting → started` | 1182 ms | 727 ~ 812 ms（中位 **759**） |
| `SettingsWindow XAML load` | 101 ms | 74 ~ 88 ms |
| `SettingsWindow constructed in` | 197 ms | 152 ~ 173 ms（中位 **155**） |
| `Settings window ready in [cold]` | 494 ms | 374 ~ 451 ms（中位 **388**） |
| `Page 'home' ready in` | — | 见 8 月基线 377 ms（smoke 模式采样不到） |

## 启动分阶段实测（中位，单次 759 ms 的那一档）

| 区间 | 耗时 | 内容 |
| --- | --- | --- |
| `starting` → DB migrations | 96 ms | SQLite 迁移 |
| → default data seed | 25 ms | 默认数据播种 |
| → blacklist / theme / MainWindow | 26 ms | 9 黑名单 + 17 主题资源 |
| → tray icon initialized | 78 ms | 21 菜单 + 5 图标 + 8 NotifyIcon，余下是 WinForms 首次初始化 |
| → clipboard listener started | 80 ms | 剪贴板监听 + 历史服务 |
| → hotkeys / edge trigger | 12 ms | 三组热键 + 边缘触发 |
| → SettingsWindow constructed | 155 ms | XAML 74 + 其余 81 |
| → Settings window ready | 233 ms | `Show()` + 231KB 视觉树首次布局 |

合计约 705 ms，与 759 ms 的差值即日志写入与调度抖动。
**结论：启动没有单点巨坑**，最大三块是窗口首次布局 233、建窗 155、DB 96。

`constructed − XAML load ≈ 86 ms`，即 DI 解析 ViewModel、恢复窗口位置、初始化集合的成本。
也就是说：**XAML 内联页面只占建窗的一半，另一半在 ViewModel**。

一键复测：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-ui-performance.ps1
```

## 第二轮实测（2026-12-30，Release，`check-ui-performance.ps1 -Runs 3`，真实 252 MB 历史库）

| 指标（3 次中位） | 优化前 | 优化后 | 变化 |
| --- | --- | --- | --- |
| `starting → started` | 2451 ms | **1697 ms** | -754 ms（-30.8%） |
| `SettingsWindow constructed in` | 996 ms | **449 ms** | -547 ms |
| `Settings window ready in [cold]` | 1717 ms | **1141 ms** | -576 ms |

- 新增 `--trace-ui` 临时分段埋点显示：`SettingsViewModel` 构造里 `InitializeMaintenance()`
  同步执行了 `LoadMaintenanceStateAsync()`，其中 `LoadSnippetLibraryAsync()` 调用的
  `IClipboardService.GetAllAsync()` 在 UI 线程同步读出全部历史（含全文与缩略图），
  在 252 MB 数据库上实测占 **1083 ms**；其余构造步骤合计约 75 ms，设置读取仅 9 ms。
- 修复：维护页的数据读取（`GetAllAsync` 与数据库快照）放入 `Task.Run` 后台线程，
  `await` 后回到捕获的 UI 线程再更新集合与属性；构造返回后维护数据仍会自动加载，
  启动顺序与服务依赖不变。复测 `commands+maintenance` 分段 1083 ms → 4 ms。
- 回归测试：`SettingsViewModelTests.Maintenance_load_reads_clipboard_history_off_constructing_thread`
  记录 `GetAllAsync` 调用线程，断言不在构造线程上执行；`--filter SettingsViewModelTests` 59 通过。

## 第二轮大历史实测（2026-12-30，Release，临时真实 SQLite 基准：10000 条文本 + 1000 张带缩略图/OCR 图片，迁移 1–11，经 `ClipboardOverlayViewModel`，预热后 9 次，每次新 VM）

| 指标（9 次中位） | 优化前 | 优化后 | 变化 |
| --- | --- | --- | --- |
| 拼音首字母首次搜索 `fp`（约 220 条命中） | 141.1 ms / P95 162.6 ms | **80.8 ms / P95 113.6 ms** | -42.7% / -30.1% |
| 首屏空查询 | 0.5 ms / P95 1.2 ms | 0.5 ms / P95 0.9 ms | 持平 |
| 中文首次搜索「发票」 | 5.6 ms / P95 9.1 ms | 5.6 ms / P95 10.1 ms | 持平 |
| 图片分类首屏 | 0.5 ms / P95 0.9 ms | 0.5 ms / P95 1.0 ms | 持平 |

- 剖面（单次首次搜索）：优化前 total 121.5 ms，其中 search 25.5 ms、搜索池分页读取 80.6 ms、命中详情回读 6.9 ms；
  优化后 total 76.9 ms，其中 search 18.6 ms、搜索池分页读取 36.2 ms、命中详情回读 4.8 ms。
- 优化：`ClipboardSearchIndexPage` 新增 `IncludeTextContent`（默认 true）；拼音搜索的搜索池只读取
  `PinyinInitials`（不再为 1.1 万行搬运完整正文），旧数据缺少 `PinyinInitials` 时仍回退读取正文；
  正则搜索保留完整正文；索引读取改为 `SqliteDataReader` 直接流式构造条目，移除 Dapper 中间对象；
  字面重复过滤移到命中详情回读之后，状态按过滤后数量计数。
- 回归测试：仓库 lean/旧数据回退、VM 回读后去重、fake 断言拼音搜索请求 `IncludeTextContent == false`；
  定向筛选 `ClipboardRepositoryTests|ClipboardOverlaySmartSearchTests|ClipboardOverlayViewModelTests|ClipboardOverlayResponsivenessTests` 113 通过。

## 第三轮实测（2026-12-31，Release，`--trace-ui` 分段 + 同会话 A/B）

环境说明：当时机器负载偏高（CPU ~54%、空闲内存约 1.8 GB），绝对耗时比 2026-12-30 第二轮整体上浮
（同口径 startup 2.0–2.9 s、construct 428–676 ms、show 1.2–1.9 s），因此只看同一会话内 before/after 的分段对照。

| `--trace-ui` 分段 | 优化前 | 优化后 |
| --- | --- | --- |
| `SettingsViewModel construct` 内部总耗时 | 241–369 ms | **66–86 ms** |
| 其中 `worker` 同步前缀（`RefreshWorkerLevelAsync`） | 179–226 ms | **1 ms** |
| 其中 fire-and-forget 同步前缀 | 24–33 ms | 8–26 ms |
| XAML load（285 KB、11 个 TabItem） | 294–445 ms | 294–445 ms（未改） |
| `SettingsWindow Show` | 900–1000 ms | 591–1111 ms（随负载波动） |

- 根因：`RefreshWorkerLevelAsync` 首次调用 `WorkerLevelService.GetSnapshotAsync` 时，在调用线程上经
  `OpenConnectionAsync().GetAwaiter().GetResult()` + PRAGMA 打开连接，并同步读取 3 个未缓存设置键
  （`WorkerLevelTotalXp` / `WorkerLevelCurrentLevel` / `WorkerLevelTotalActionCount`），与并发 SQLite 访问争抢；
  另外 `LoadBlacklistAsync` / `LoadSmartPasteRulesAsync` / `LoadWorkspaceRulesAsync` / `RefreshDiagnosticsAsync` /
  `RefreshClipboardStatsAsync` 在首次 await 前也同步跑了一段。
- 修复：上述 6 个服务调用包进 `Task.Run(...)`，await 后回到 UI 线程更新属性/集合；命令与加载时序不变。
  回归测试 `SettingsViewModelTests.Construct_loads_settings_data_off_constructing_thread` 断言构造期间
  这 5 类 fake 服务的调用线程不是构造线程（`SettingsViewModelTests|Stage10UiThreadGuardTests` 61 通过）。
- `Show()` 剩余开销剖析（临时 `GC_DIAG_HIDE` 实验，已移除）：整个窗口内容 `Collapsed` 后 `Show()` 仍
  591–759 ms；折叠 `MainBodyGrid` 后 722–988 ms；仅折叠 `TabControl` 基本无下降 → `Show()` 主体是 WPF
  首个真实 HWND + DWM + 渲染管线初始化，设置页内容布局贡献约 250–400 ms。`OnSourceInitialized` 约 43–69 ms，
  `Loaded` 在 source init 后约 23–26 ms 触发，`ContentRendered` 在 `Show()` 返回后再约 400–790 ms（异步渲染）。
- 结论：ViewModel 构造的同步阻塞已基本清除（241–369 ms → 66–86 ms，约 3–5×）；剩下的大头是 285 KB XAML 解析
  （294–445 ms）与 WPF 首个真实窗口的 Show 基础开销（590–760 ms）。进一步压缩需要拆 XAML/懒加载
  （牵动 49 处 `x:Name`、收益上限约 300 ms，风险高）或减少首窗（此前 A/B 已证明删 `MainWindow` 预热更慢），
  本轮不做。`UiTrace` 的 `SettingsWindow Loaded` / `ContentRendered` / `OnSourceInitialized` 埋点保留，
  仅 `--trace-ui` 时输出。

## 第四轮大历史搜索实测（2026-12-31，C1，Release，临时真实 SQLite 基准，经 `ClipboardOverlayViewModel`，预热后 9 次，每次新 VM）

口径：10k 文本 + 1k 图片、50k 文本 + 5k 图片；每条文本约 1.6 KB（≈520 汉字），每 50 张图片含「发票」；迁移 1–12 + WAL。机器负载偏高且有波动（CPU ~50%+、空闲内存 2 GB 左右），下表 after 为 3 轮同数据集会话的中位区间（每轮内部 9 次中位）。before 用同一数据集、同一 1.6 KB 文本口径实测。

| 指标（9 次中位） | 10k+1k before | 10k+1k after | 50k+5k before | 50k+5k after |
| --- | --- | --- | --- | --- |
| 拼音首字母首次搜索 `fp` | 298.4 ms / P95 434 ms | **28.7–33.8 ms** / P95 36–46 ms | 1359.3 ms / P95 1561 ms | **161.5–178.1 ms** / P95 196–333 ms |
| 命中条数 | 220 | 220 | 1100 | 1100 |
| 中文首次搜索「发票」 | 30.2 ms | 22.1–24.0 ms | 23.3 ms | 19.8–23.5 ms |
| 首屏空查询 | 1.6 ms | 1.5–1.7 ms | 1.0 ms | 1.0–1.3 ms |
| 图片分类首屏 | 72.5 ms | 50.7–59.7 ms | 270.8 ms | 242.4–288.3 ms（既有路径，随负载波动） |

- 剖面（单次首次搜索）：before 10k primarySearch 135.7 + poolPages 205.9（3 页 1.1 万条）+ buildIndex 31.2 + findMatches 10.5 + displayReadback 18.1 ms；50k primarySearch 405.6 + poolPages 829.1（12 页 5.5 万条）+ buildIndex 101.1 + findMatches 32.9 + displayReadback 54.5 ms。after 新快路径 10k findIds 35.3–42.0 + display 9.4–12.2 ms；50k findIds 100.2–105.2 + display 45.5–49.0 ms（合计 145.7–154.3 ms）。
- 全表 SQL 下推探针（未建索引）：10k `instr` count 73–76 ms、ids 67–92 ms；50k count 284 ms、ids 285–318 ms（表 261–287 MB 全表扫描是下限），因此单纯 WHERE 下推无法达到目标。
- 覆盖索引探针（`(PinyinInitials, Id)`）：10k orderedJoin 32.5–44.3 ms + display 10.3–16.3 ms；50k orderedJoin 86.8–95.6 ms + display 37.1–47.2 ms。
- 实现：
  1. 迁移 12 `ClipboardPinyinIndexMigration` 建 `IX_ClipboardItems_PinyinInitials`（覆盖索引，扫描只读索引不读 261 MB 主表）；
     `ClipboardRepository.FindPinyinMatchesAsync` 在同一读事务内：主查询 `INDEXED BY` 覆盖索引 `instr(PinyinInitials,@Keyword)>0 OR length(PinyinInitials)>=2048`，
     超长行用字面量 LIKE 补偿（>2048 首字母窗口后的匹配不丢）；`PinyinInitials IS NULL` 的旧数据行运行时用
     `PinyinSearchIndex.Build/FindMatches` 回退；两侧合并后按 `IsPinned DESC, COALESCE(LastUsedAt,CreatedAt) DESC, CreatedAt DESC` 排序。
  2. `PinyinInitialMatcher.BuildCombinedInitials`：preview 是 text 前缀时不再重复存 preview 段首字母（匹配语义不变，文本索引值约小 19%）。
  3. 启动后台回填：`ClipboardService.StartAsync` 启动 `BackfillPinyinInitialsAsync`（每批 200，`WHERE PinyinInitials IS NULL` 防覆盖），
     `StopAsync` 1 秒超时等待。真实历史库 `%LOCALAPPDATA%\GestureClip\gestureclip.db`（2322 条）只读检查：2233 条 `PinyinInitials IS NULL`、51 条 `length>=2048`，因此 NULL 回退与超长补偿必须保留。
  4. VM 快路径：`ShouldAugmentWithPinyin` 时先调 `FindPinyinMatchesAsync`，非 null 直接回读展示项并按 `MatchesLiteralKeyword` 拆分，
     literal 取前 `PageSize`(50) 个、非 literal 全部追加，`PrimaryCount=min(literal,50)`、`HasMore=literal>=50`，状态「已搜索全部历史 · 含 N 条拼音首字母匹配」；
     返回 null 的 fake/旧实现回退原 pool 路径（现有 fake 默认返回 null，测试兼容）。
- 回归测试：仓库 `FindPinyinMatches` 排序/筛选、NULL 旧行回退与后台回填不覆盖已有值、超长窗口外字面量补偿；
  VM 快路径 literal 前 50 优先 + 非 literal 追加 + 状态/不分页池；`PinyinInitialMatcherTests` 前缀省略段。
  定向筛选 `GestureClip.Tests.Clipboard|ClipboardOverlay|Stage10UiThreadGuard` 335 通过，`git diff --check` 0 错误。
- 下限与未达成：50k 快路径实测下限 ≈ 145–155 ms（索引扫描 100–125 ms + 回读 1100 条展示项 45–50 ms），其中 50k `≤200 ms` 硬目标与本轮 10k `≤40 ms` 硬目标达成；
  10k `≤20 ms` 冲刺目标未达（覆盖索引扫描/排序/回读已 >20 ms，除非改为前缀匹配或引入 n-gram 索引——前者改变语义、后者在 50k 上索引膨胀且 2 字母查询仍无收益，本轮不做）。
  50k `fp` 首搜较 before 约 7.7–8.4×（10k 约 8.8–10.4×），受高负载 P95 波动（196–333 ms），文档如实保留区间。

## 已知结论

- 8 个 `TabItem` 的内容是内联 XAML，**全部在 `InitializeComponent` 时构造**，只有被选中的那个参与布局。
- 但实测 XAML 载入只有 82~88 ms（热）——**拆页面的收益上限约 90 ms**，且要牵动 49 处代码引用的
  `x:Name`，收益与风险不成比例。**结论：不做这项重构**；除非将来页面继续膨胀到 XAML 明显超过
  ViewModel 成本，再用 `check-ui-performance.ps1` 重测。
- 切页时不再有任何数据重载：`MainSettingsTabControl_SelectionChanged` 只同步左侧导航选中态；
  切页开销来自新页面首次进视觉树后的测量。
- `MainWindow` 从不 `Show()`、也没有任何地方读 `Application.MainWindow`，看上去是纯浪费，
  但 **A/B 实测结论相反**：保留它启动 759 ms（建窗 155 / 显示 388），删掉后 835 ms
  （建窗 207 / 显示 514）——它其实是最便宜的一次 WPF「首次建窗」预热，删掉等于让 231KB 的
  设置窗自己付这笔钱。**结论：保留，并继续单独计时**，防止以后被当成冗余再删一次。
- 托盘菜单原来在 `Initialize` 里预建一遍，而 `ContextMenuStrip.Opening` 每次都会 `RebuildMenu()`，
  那次预建是纯重复。已移除，首次右键时按当时的设置快照生成；顺带清空启动路径上的菜单项构建。
  实测菜单项构建只占 20~25 ms，**它不是托盘 78 ms 的大头**，大头是 WinForms 首次初始化。
- 启动的大头已经定位清楚（见上表），没有「单点巨坑」。此前预计的「重排启动顺序」并非
  最大热点；2026-12-30 第二轮实测发现最大单点是设置窗 ViewModel 构造时同步读取整库剪贴板历史
  （1083 ms），已改为后台线程读取（见上节），启动中位从 2451 ms 降到 1697 ms。
  如需继续压缩，可在 `--trace-ui` 下复查各分段后再决定是否重排 DB/播种/监听顺序。
