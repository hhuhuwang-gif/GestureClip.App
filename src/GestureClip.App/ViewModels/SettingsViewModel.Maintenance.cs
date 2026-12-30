using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Clipboard;
using GestureClip.Core.Configuration;
using GestureClip.Core.Settings;
using GestureClip.Infrastructure.Database;

namespace GestureClip.App.ViewModels;

public sealed partial class SettingsViewModel
{
    private const string AllSnippetGroups = "全部";
    private const string UngroupedSnippetGroup = "未分组";

    private readonly IClipboardBackupService? _clipboardBackupService;
    private readonly IConfigMigrationService? _configMigrationService;
    private readonly IDatabaseMaintenanceService? _databaseMaintenanceService;
    private readonly IAppLifecycleService? _appLifecycleService;
    private readonly List<SnippetLibraryItemViewModel> _allSnippetItems = [];

    private bool _privacySuppressSensitive;
    private bool _privacySuppressPasswordFields;
    private bool _clipboardAutoBackupEnabled;
    private int _clipboardAutoBackupIntervalHours;
    private int _clipboardAutoBackupKeepCount;
    private string _backupStatusText = "自动备份保存在本机数据目录的 backups 文件夹，不会上传到网络。";
    private string _configPackageStatusText = "配置包包含设置、屏蔽名单、操作宏与常用语，带版本号与 SHA-256 校验。";
    private string _databaseSummaryText = "正在读取数据库状态…";
    private string _databaseStatusText = "WAL 检查点与 VACUUM 可用于回收删除数据后留下的空间。";
    private string _snippetLibraryStatusText = "常用语支持模板变量，粘贴时会自动展开。";
    private string _snippetSearchText = "";
    private string _selectedSnippetGroupFilter = AllSnippetGroups;
    private string _newSnippetText = "";
    private string _newSnippetGroup = "";
    private string _restartStatusText = "重启前会先停止后台监听与托盘服务；重启并更新会先确认并检查 GitHub 最新版本。";
    private bool _isMaintenanceBusy;

    public ICommand ExportClipboardBackupCommand { get; private set; } = null!;
    public ICommand ImportClipboardBackupCommand { get; private set; } = null!;
    public ICommand RunAutoBackupNowCommand { get; private set; } = null!;
    public ICommand RefreshBackupsCommand { get; private set; } = null!;
    public ICommand ExportConfigPackageCommand { get; private set; } = null!;
    public ICommand ImportConfigPackageCommand { get; private set; } = null!;
    public ICommand AddSnippetCommand { get; private set; } = null!;
    public ICommand RefreshSnippetsCommand { get; private set; } = null!;
    public ICommand ClearSnippetFiltersCommand { get; private set; } = null!;
    public ICommand RefreshDatabaseSnapshotCommand { get; private set; } = null!;
    public ICommand CheckpointDatabaseCommand { get; private set; } = null!;
    public ICommand VacuumDatabaseCommand { get; private set; } = null!;
    public ICommand RestartApplicationCommand { get; private set; } = null!;
    public ICommand RestartAndUpdateCommand { get; private set; } = null!;

    public bool PrivacySuppressSensitive
    {
        get => _privacySuppressSensitive;
        set
        {
            if (_privacySuppressSensitive == value)
            {
                return;
            }

            _privacySuppressSensitive = value;
            OnPropertyChanged();
            _ = _settingsService.SetAsync(SettingKeys.PrivacySuppressSensitive, value, CancellationToken.None);
        }
    }

    public bool PrivacySuppressPasswordFields
    {
        get => _privacySuppressPasswordFields;
        set
        {
            if (_privacySuppressPasswordFields == value)
            {
                return;
            }

            _privacySuppressPasswordFields = value;
            OnPropertyChanged();
            _ = _settingsService.SetAsync(SettingKeys.PrivacySuppressPasswordFields, value, CancellationToken.None);
        }
    }

    public bool ClipboardAutoBackupEnabled
    {
        get => _clipboardAutoBackupEnabled;
        set
        {
            if (_clipboardAutoBackupEnabled == value)
            {
                return;
            }

            _clipboardAutoBackupEnabled = value;
            OnPropertyChanged();
            _ = _settingsService.SetAsync(SettingKeys.ClipboardAutoBackupEnabled, value, CancellationToken.None);
        }
    }

    public IReadOnlyList<int> ClipboardAutoBackupIntervalOptions { get; } = [1, 6, 12, 24, 48, 72, 168];

    public IReadOnlyList<int> ClipboardAutoBackupKeepOptions { get; } = [3, 5, 10, 20, 50, 100];

    public int ClipboardAutoBackupIntervalHours
    {
        get => _clipboardAutoBackupIntervalHours;
        set
        {
            var normalized = Math.Clamp(value, 1, 168);
            if (_clipboardAutoBackupIntervalHours == normalized)
            {
                return;
            }

            _clipboardAutoBackupIntervalHours = normalized;
            OnPropertyChanged();
            _ = _settingsService.SetAsync(SettingKeys.ClipboardAutoBackupIntervalHours, normalized, CancellationToken.None);
        }
    }

    public int ClipboardAutoBackupKeepCount
    {
        get => _clipboardAutoBackupKeepCount;
        set
        {
            var normalized = Math.Clamp(value, 1, 100);
            if (_clipboardAutoBackupKeepCount == normalized)
            {
                return;
            }

            _clipboardAutoBackupKeepCount = normalized;
            OnPropertyChanged();
            _ = _settingsService.SetAsync(SettingKeys.ClipboardAutoBackupKeepCount, normalized, CancellationToken.None);
        }
    }

    public string BackupStatusText
    {
        get => _backupStatusText;
        set
        {
            if (_backupStatusText == value)
            {
                return;
            }

            _backupStatusText = value;
            OnPropertyChanged();
        }
    }

    public string BackupDirectoryText => _clipboardBackupService?.BackupDirectory ?? "未连接备份服务";

    public ObservableCollection<ClipboardBackupFileViewModel> Backups { get; } = [];

    public string BackupCountText => Backups.Count == 0
        ? "还没有自动备份"
        : $"共 {Backups.Count} 个自动备份";

    public string ConfigPackageStatusText
    {
        get => _configPackageStatusText;
        set
        {
            if (_configPackageStatusText == value)
            {
                return;
            }

            _configPackageStatusText = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<SnippetLibraryItemViewModel> SnippetLibraryItems { get; } = [];

    public ObservableCollection<string> SnippetGroupFilters { get; } = [AllSnippetGroups];

    public string SnippetSearchText
    {
        get => _snippetSearchText;
        set
        {
            if (_snippetSearchText == value)
            {
                return;
            }

            _snippetSearchText = value ?? "";
            OnPropertyChanged();
            ApplySnippetFilter();
        }
    }

    public string SelectedSnippetGroupFilter
    {
        get => _selectedSnippetGroupFilter;
        set
        {
            var normalized = string.IsNullOrEmpty(value) ? AllSnippetGroups : value;
            if (_selectedSnippetGroupFilter == normalized)
            {
                return;
            }

            _selectedSnippetGroupFilter = normalized;
            OnPropertyChanged();
            ApplySnippetFilter();
        }
    }

    public string NewSnippetText
    {
        get => _newSnippetText;
        set
        {
            if (_newSnippetText == value)
            {
                return;
            }

            _newSnippetText = value ?? "";
            OnPropertyChanged();
        }
    }

    public string NewSnippetGroup
    {
        get => _newSnippetGroup;
        set
        {
            if (_newSnippetGroup == value)
            {
                return;
            }

            _newSnippetGroup = value ?? "";
            OnPropertyChanged();
        }
    }

    public string SnippetLibraryStatusText
    {
        get => _snippetLibraryStatusText;
        set
        {
            if (_snippetLibraryStatusText == value)
            {
                return;
            }

            _snippetLibraryStatusText = value;
            OnPropertyChanged();
        }
    }

    public string SnippetLibrarySummaryText
    {
        get
        {
            var grouped = _allSnippetItems.Count(item => !string.IsNullOrWhiteSpace(item.SavedGroup));
            return _allSnippetItems.Count == 0
                ? "还没有常用语。可以在上方新建，或把剪贴板条目收藏为常用语。"
                : $"共 {_allSnippetItems.Count} 条常用语（已分组 {grouped} 条），当前显示 {SnippetLibraryItems.Count} 条。";
        }
    }

    public string DatabaseSummaryText
    {
        get => _databaseSummaryText;
        set
        {
            if (_databaseSummaryText == value)
            {
                return;
            }

            _databaseSummaryText = value;
            OnPropertyChanged();
        }
    }

    public string DatabaseStatusText
    {
        get => _databaseStatusText;
        set
        {
            if (_databaseStatusText == value)
            {
                return;
            }

            _databaseStatusText = value;
            OnPropertyChanged();
        }
    }

    public string RestartStatusText
    {
        get => _restartStatusText;
        set
        {
            if (_restartStatusText == value)
            {
                return;
            }

            _restartStatusText = value;
            OnPropertyChanged();
        }
    }

    public bool IsMaintenanceBusy
    {
        get => _isMaintenanceBusy;
        private set
        {
            if (_isMaintenanceBusy == value)
            {
                return;
            }

            _isMaintenanceBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMaintenanceIdle));
        }
    }

    public bool IsMaintenanceIdle => !_isMaintenanceBusy;

    private bool TryBeginMaintenance()
    {
        if (_isMaintenanceBusy)
        {
            return false;
        }

        IsMaintenanceBusy = true;
        return true;
    }

    private void EndMaintenance() => IsMaintenanceBusy = false;

    private void RunMaintenance(Action action)
    {
        if (!TryBeginMaintenance())
        {
            return;
        }

        try
        {
            action();
        }
        finally
        {
            EndMaintenance();
        }
    }

    private async Task RunMaintenanceAsync(Func<Task> action)
    {
        if (!TryBeginMaintenance())
        {
            return;
        }

        try
        {
            await action();
        }
        finally
        {
            EndMaintenance();
        }
    }

    private void InitializeMaintenance()
    {
        ExportClipboardBackupCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(ExportClipboardBackupAsync));
        ImportClipboardBackupCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(ImportClipboardBackupAsync));
        RunAutoBackupNowCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(RunAutoBackupNowAsync));
        RefreshBackupsCommand = new RelayCommand(_ => RunMaintenance(RefreshBackups));
        ExportConfigPackageCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(ExportConfigPackageAsync));
        ImportConfigPackageCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(ImportConfigPackageAsync));
        AddSnippetCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(AddSnippetAsync));
        RefreshSnippetsCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(LoadSnippetLibraryAsync));
        ClearSnippetFiltersCommand = new RelayCommand(_ =>
        {
            SnippetSearchText = "";
            SelectedSnippetGroupFilter = AllSnippetGroups;
        });
        RefreshDatabaseSnapshotCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(RefreshDatabaseSnapshotAsync));
        CheckpointDatabaseCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(CheckpointDatabaseAsync));
        VacuumDatabaseCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(VacuumDatabaseAsync));
        RestartApplicationCommand = new RelayCommand(_ => RunMaintenance(RestartApplication));
        RestartAndUpdateCommand = new AsyncRelayCommand(_ => RunMaintenanceAsync(RestartAndUpdateAsync));
        _ = LoadMaintenanceStateAsync();
    }

    private async Task LoadMaintenanceStateAsync()
    {
        RefreshBackups();
        await LoadSnippetLibraryAsync();
        await RefreshDatabaseSnapshotAsync();
    }

    private void RefreshBackups()
    {
        Backups.Clear();
        if (_clipboardBackupService is null)
        {
            OnPropertyChanged(nameof(BackupDirectoryText));
            OnPropertyChanged(nameof(BackupCountText));
            return;
        }

        try
        {
            foreach (var backup in _clipboardBackupService.ListBackups())
            {
                Backups.Add(new ClipboardBackupFileViewModel(backup));
            }
        }
        catch (Exception ex)
        {
            BackupStatusText = $"读取自动备份列表失败：{ex.Message}";
        }

        OnPropertyChanged(nameof(BackupDirectoryText));
        OnPropertyChanged(nameof(BackupCountText));
    }

    private async Task ExportClipboardBackupAsync()
    {
        if (_clipboardBackupService is null)
        {
            BackupStatusText = "当前环境未提供剪贴板备份服务。";
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出剪贴板历史备份",
            Filter = "GestureClip 剪贴板备份 (*.gcbak)|*.gcbak|所有文件 (*.*)|*.*",
            DefaultExt = ".gcbak",
            FileName = $"clipboard-backup-{DateTime.Now:yyyyMMdd-HHmmss}.gcbak"
        };
        if (dialog.ShowDialog() != true)
        {
            BackupStatusText = "已取消导出剪贴板备份。";
            return;
        }

        try
        {
            var path = await _clipboardBackupService.ExportAsync(dialog.FileName, CancellationToken.None);
            BackupStatusText = $"已导出剪贴板历史备份：{path}";
        }
        catch (Exception ex)
        {
            BackupStatusText = $"导出剪贴板备份失败：{ex.Message}";
        }
    }

    private async Task ImportClipboardBackupAsync()
    {
        if (_clipboardBackupService is null)
        {
            BackupStatusText = "当前环境未提供剪贴板备份服务。";
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入剪贴板历史备份",
            Filter = "GestureClip 剪贴板备份 (*.gcbak)|*.gcbak|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true)
        {
            BackupStatusText = "已取消导入剪贴板备份。";
            return;
        }

        if (!_confirmationService.Confirm(
                "导入剪贴板备份",
                "将把备份文件中的剪贴板历史合并到当前历史，已存在的记录会自动跳过，现有记录不会被删除。\n\n是否继续？"))
        {
            BackupStatusText = "已取消导入剪贴板备份。";
            return;
        }

        try
        {
            var result = await _clipboardBackupService.ImportAsync(dialog.FileName, CancellationToken.None);
            BackupStatusText = $"已导入剪贴板备份：新增 {result.Imported} 条，跳过 {result.Skipped} 条（已存在或无效，文件共 {result.Total} 条）。";
            _ = RefreshClipboardStatsAsync();
        }
        catch (Exception ex)
        {
            BackupStatusText = $"导入剪贴板备份失败：{ex.Message}";
        }
    }

    private async Task RunAutoBackupNowAsync()
    {
        if (_clipboardBackupService is null)
        {
            BackupStatusText = "当前环境未提供剪贴板备份服务。";
            return;
        }

        try
        {
            var result = await _clipboardBackupService.RunAutoBackupIfDueAsync(CancellationToken.None);
            if (result.Ran)
            {
                var removed = result.RemovedOld > 0 ? $"，清理旧的自动备份 {result.RemovedOld} 个" : "";
                BackupStatusText = $"已生成自动备份：{result.Exported} 条记录{removed}。文件：{result.Path}";
                RefreshBackups();
            }
            else
            {
                BackupStatusText = ClipboardAutoBackupEnabled
                    ? "还没到下次自动备份时间，或当前没有可备份的历史记录。"
                    : "自动备份已关闭，开启后才会按间隔生成备份。";
            }
        }
        catch (Exception ex)
        {
            BackupStatusText = $"自动备份失败：{ex.Message}";
        }
    }

    private async Task ExportConfigPackageAsync()
    {
        if (_configMigrationService is null)
        {
            ConfigPackageStatusText = "当前环境未提供配置迁移服务。";
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出整包配置",
            Filter = "GestureClip 配置包 (*.gccfg)|*.gccfg|所有文件 (*.*)|*.*",
            DefaultExt = ".gccfg",
            FileName = $"gestureclip-config-{DateTime.Now:yyyyMMdd-HHmmss}.gccfg"
        };
        if (dialog.ShowDialog() != true)
        {
            ConfigPackageStatusText = "已取消导出配置包。";
            return;
        }

        try
        {
            var summary = await _configMigrationService.ExportAsync(dialog.FileName, CancellationToken.None);
            ConfigPackageStatusText =
                $"已导出配置包（设置 {summary.SettingsCount} 项、屏蔽规则 {summary.BlacklistCount} 条、操作宏 {summary.MacroCount} 个、常用语 {summary.SnippetCount} 条）：{dialog.FileName}";
        }
        catch (Exception ex)
        {
            ConfigPackageStatusText = $"导出配置包失败：{ex.Message}";
        }
    }

    private async Task ImportConfigPackageAsync()
    {
        if (_configMigrationService is null)
        {
            ConfigPackageStatusText = "当前环境未提供配置迁移服务。";
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入整包配置",
            Filter = "GestureClip 配置包 (*.gccfg)|*.gccfg|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true)
        {
            ConfigPackageStatusText = "已取消导入配置包。";
            return;
        }

        ConfigPackageSummary summary;
        try
        {
            summary = await _configMigrationService.InspectAsync(dialog.FileName, CancellationToken.None);
        }
        catch (Exception ex)
        {
            ConfigPackageStatusText = $"无法读取配置包：{ex.Message}";
            return;
        }

        var exportedAt = summary.ExportedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        if (!_confirmationService.Confirm(
                "导入整包配置",
                $"配置包校验通过（导出于 {exportedAt}，应用版本 {summary.AppVersion}）。\n\n" +
                $"将恢复设置 {summary.SettingsCount} 项、屏蔽规则 {summary.BlacklistCount} 条，" +
                $"新增缺失的操作宏（包内 {summary.MacroCount} 个）与常用语（包内 {summary.SnippetCount} 条，已有的只更新分组和收藏状态）。\n\n" +
                "导入后部分设置需要重启 GestureClip 才会生效。是否继续？"))
        {
            ConfigPackageStatusText = "已取消导入配置包。";
            return;
        }

        try
        {
            var result = await _configMigrationService.ImportAsync(dialog.FileName, CancellationToken.None);
            ConfigPackageStatusText =
                $"已导入配置包：恢复设置 {result.SettingsRestored} 项、屏蔽规则 {result.BlacklistRestored} 条、新增操作宏 {result.MacrosImported} 个、新增或更新常用语 {result.SnippetsImported} 条。请重启 GestureClip 让全部设置生效。";
            await LoadSnippetLibraryAsync();
        }
        catch (Exception ex)
        {
            ConfigPackageStatusText = $"导入配置包失败：{ex.Message}";
        }
    }

    private async Task LoadSnippetLibraryAsync()
    {
        try
        {
            // Reading the entire clipboard history (full text + thumbnails) can take hundreds of
            // milliseconds on large databases. Keep that I/O off the UI thread; the continuation
            // resumes on the captured context so collection updates still happen on the UI thread.
            var items = await Task.Run(() => _clipboardService.GetAllAsync(CancellationToken.None));
            _allSnippetItems.Clear();
            foreach (var item in items
                         .Where(item => item.IsText && item.IsFavorite && !string.IsNullOrWhiteSpace(item.TextContent))
                         .OrderByDescending(item => item.UpdatedAt))
            {
                _allSnippetItems.Add(new SnippetLibraryItemViewModel(
                    item,
                    itemToSave => RunMaintenanceAsync(() => SaveSnippetItemAsync(itemToSave)),
                    itemToRemove => RunMaintenanceAsync(() => RemoveSnippetItemAsync(itemToRemove))));
            }

            RebuildSnippetGroupFilters();
            ApplySnippetFilter();
            SnippetLibraryStatusText = _allSnippetItems.Count == 0
                ? "还没有常用语。可以在这里新建文本和分组。"
                : "模板变量：{date} {time} {datetime} {year} {month} {day} {weekday} {timestamp} {iso} {uuid} {random} {random:N}（N 为 1-12 位）。";
        }
        catch (Exception ex)
        {
            SnippetLibraryStatusText = $"加载常用语库失败：{ex.Message}";
        }
    }

    private void RebuildSnippetGroupFilters()
    {
        var selected = _selectedSnippetGroupFilter;
        var groups = _allSnippetItems
            .Select(item => item.SavedGroup)
            .Where(group => !string.IsNullOrWhiteSpace(group))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        IReadOnlyList<string> filters = _allSnippetItems.Any(item => string.IsNullOrWhiteSpace(item.SavedGroup))
            ? [AllSnippetGroups, .. groups, UngroupedSnippetGroup]
            : [AllSnippetGroups, .. groups];
        SnippetGroupFilters.Clear();
        foreach (var filter in filters)
        {
            SnippetGroupFilters.Add(filter);
        }

        _selectedSnippetGroupFilter = filters.Contains(selected, StringComparer.OrdinalIgnoreCase)
            ? filters.First(filter => string.Equals(filter, selected, StringComparison.OrdinalIgnoreCase))
            : AllSnippetGroups;
        OnPropertyChanged(nameof(SelectedSnippetGroupFilter));
    }

    private void ApplySnippetFilter()
    {
        var keyword = (_snippetSearchText ?? "").Trim();
        var groupFilter = _selectedSnippetGroupFilter;
        SnippetLibraryItems.Clear();
        foreach (var item in _allSnippetItems)
        {
            var matchesGroup = groupFilter == AllSnippetGroups
                || (groupFilter == UngroupedSnippetGroup && string.IsNullOrWhiteSpace(item.SavedGroup))
                || string.Equals(item.SavedGroup, groupFilter, StringComparison.OrdinalIgnoreCase);
            if (!matchesGroup)
            {
                continue;
            }

            var matchesKeyword = keyword.Length == 0
                || item.EditText.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || item.EditGroup.Contains(keyword, StringComparison.OrdinalIgnoreCase);
            if (matchesKeyword)
            {
                SnippetLibraryItems.Add(item);
            }
        }

        OnPropertyChanged(nameof(SnippetLibrarySummaryText));
    }

    private async Task AddSnippetAsync()
    {
        var text = (_newSnippetText ?? "").Trim();
        if (text.Length == 0)
        {
            SnippetLibraryStatusText = "请先输入常用语内容，再点击新建。";
            return;
        }

        var group = string.IsNullOrWhiteSpace(_newSnippetGroup) ? null : _newSnippetGroup.Trim();
        try
        {
            var item = await _clipboardService.AddSnippetAsync(text, group, CancellationToken.None);
            if (item is null)
            {
                SnippetLibraryStatusText = "新建失败：剪贴板服务未保存该常用语（内容可能为空）。";
                return;
            }

            NewSnippetText = "";
            NewSnippetGroup = "";
            await LoadSnippetLibraryAsync();
            SnippetLibraryStatusText = group is null
                ? "已新建常用语（未分组）。"
                : $"已新建常用语，分组：{group}。";
        }
        catch (Exception ex)
        {
            SnippetLibraryStatusText = $"新建常用语失败：{ex.Message}";
        }
    }

    private async Task SaveSnippetItemAsync(SnippetLibraryItemViewModel item)
    {
        var text = (item.EditText ?? "").Trim();
        if (text.Length == 0)
        {
            SnippetLibraryStatusText = "常用语内容不能为空，未保存。";
            return;
        }

        var group = string.IsNullOrWhiteSpace(item.EditGroup) ? null : item.EditGroup.Trim();
        try
        {
            var updated = await _clipboardService.UpdateTextContentAsync(item.Id, text, CancellationToken.None);
            if (updated is null)
            {
                SnippetLibraryStatusText = "保存失败：未找到该常用语或内容为空。";
                return;
            }

            await _clipboardService.SetSnippetGroupAsync(item.Id, group, CancellationToken.None);
            item.AcceptChanges(text, group);
            await LoadSnippetLibraryAsync();
            SnippetLibraryStatusText = group is null
                ? "已保存常用语内容（未分组）。"
                : $"已保存常用语内容，分组：{group}。";
        }
        catch (Exception ex)
        {
            SnippetLibraryStatusText = $"保存常用语失败：{ex.Message}";
        }
    }

    private async Task RemoveSnippetItemAsync(SnippetLibraryItemViewModel item)
    {
        var preview = item.EditText.Length > 24 ? item.EditText[..24] + "…" : item.EditText;
        if (!_confirmationService.Confirm(
                "移出常用语库",
                $"将「{preview}」移出常用语库：取消收藏并清除分组，原始历史记录不会删除。\n\n是否继续？"))
        {
            SnippetLibraryStatusText = "已取消移出常用语库。";
            return;
        }

        try
        {
            await _clipboardService.SetFavoriteAsync(item.Id, false, CancellationToken.None);
            await LoadSnippetLibraryAsync();
            SnippetLibraryStatusText = "已移出常用语库，历史记录仍保留。";
        }
        catch (Exception ex)
        {
            SnippetLibraryStatusText = $"移出常用语库失败：{ex.Message}";
        }
    }

    private async Task RefreshDatabaseSnapshotAsync()
    {
        var maintenanceService = _databaseMaintenanceService;
        if (maintenanceService is null)
        {
            DatabaseSummaryText = "当前环境未提供数据库维护服务。";
            return;
        }

        try
        {
            var snapshot = await Task.Run(() => maintenanceService.GetSnapshotAsync(CancellationToken.None));
            DatabaseSummaryText =
                $"数据库 {FormatByteSize(snapshot.DatabaseBytes)} · WAL {FormatByteSize(snapshot.WalBytes)} · 可回收约 {FormatByteSize(snapshot.FreeBytes)}（空闲页 {snapshot.FreelistCount}） · 剪贴板记录 {snapshot.ClipboardItemCount} 条";
        }
        catch (Exception ex)
        {
            DatabaseSummaryText = DatabaseErrorDescriber.Describe(ex, DatabasePath, "读取数据库状态");
        }
    }

    private async Task CheckpointDatabaseAsync()
    {
        if (_databaseMaintenanceService is null)
        {
            DatabaseStatusText = "当前环境未提供数据库维护服务。";
            return;
        }

        DatabaseStatusText = "正在执行 WAL 检查点…";
        try
        {
            var result = await _databaseMaintenanceService.CheckpointAsync(CancellationToken.None);
            DatabaseStatusText =
                $"{result.Message} 数据库 {FormatByteSize(result.BeforeBytes)} → {FormatByteSize(result.AfterBytes)}，回收 WAL {FormatByteSize(result.ReclaimedBytes)}。";
            await RefreshDatabaseSnapshotAsync();
        }
        catch (Exception ex)
        {
            DatabaseStatusText = DatabaseErrorDescriber.Describe(ex, DatabasePath, "WAL 检查点");
        }
    }

    private async Task VacuumDatabaseAsync()
    {
        if (_databaseMaintenanceService is null)
        {
            DatabaseStatusText = "当前环境未提供数据库维护服务。";
            return;
        }

        if (!_confirmationService.Confirm(
                "整理数据库（VACUUM）",
                "VACUUM 会重建数据库文件并回收已删除数据占用的空间，执行期间数据库会被短暂锁定，请勿关闭程序。现有剪贴板历史与设置不会丢失。\n\n是否继续？"))
        {
            DatabaseStatusText = "已取消数据库整理。";
            return;
        }

        DatabaseStatusText = "正在整理数据库，请稍候…";
        try
        {
            var result = await _databaseMaintenanceService.VacuumAsync(CancellationToken.None);
            DatabaseStatusText =
                $"{result.Message} 整理前 {FormatByteSize(result.BeforeBytes)}，整理后 {FormatByteSize(result.AfterBytes)}，回收 {FormatByteSize(result.ReclaimedBytes)}。";
            await RefreshDatabaseSnapshotAsync();
        }
        catch (Exception ex)
        {
            DatabaseStatusText = DatabaseErrorDescriber.Describe(ex, DatabasePath, "数据库整理（VACUUM）");
        }
    }

    private void RestartApplication()
    {
        if (_appLifecycleService is null)
        {
            RestartStatusText = "当前环境不支持自动重启，请手动退出并重新打开 GestureClip。";
            return;
        }

        if (!_confirmationService.Confirm(
                "重启 GestureClip",
                "将先停止后台监听、手势与托盘服务，再自动重新启动当前版本。剪贴板历史与设置保存在本机，不会丢失。\n\n是否继续？"))
        {
            RestartStatusText = "已取消重启。";
            return;
        }

        RestartStatusText = "正在重启 GestureClip…";
        try
        {
            _appLifecycleService.RestartApplication();
        }
        catch (Exception ex)
        {
            RestartStatusText = $"重启失败：{ex.Message}";
        }
    }

    private async Task RestartAndUpdateAsync()
    {
        if (_appLifecycleService is null)
        {
            RestartStatusText = "当前环境不支持自动重启，请手动退出并重新打开 GestureClip。";
            return;
        }

        RestartStatusText = "正在检查更新并准备重启：有更新会覆盖更新并自动重启，已是最新版本时仅重启。";
        try
        {
            await _appLifecycleService.RestartAndUpdateAsync();
            RestartStatusText = "已取消重启并更新，或没有需要执行的操作。";
        }
        catch (Exception ex)
        {
            RestartStatusText = $"重启并更新失败：{ex.Message}";
        }
    }

    private static string FormatByteSize(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = -1;
        do
        {
            value /= 1024;
            unit++;
        } while (value >= 1024 && unit < units.Length - 1);

        return $"{value:0.##} {units[unit]}";
    }

    public sealed class ClipboardBackupFileViewModel(ClipboardBackupFileInfo info)
    {
        public string FileName => info.FileName;

        public string FilePath => info.Path;

        public string DisplayText =>
            $"{info.FileName} · {FormatByteSize(info.SizeBytes)} · {info.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}";
    }

    public sealed class SnippetLibraryItemViewModel : INotifyPropertyChanged
    {
        private readonly Func<SnippetLibraryItemViewModel, Task> _save;
        private readonly Func<SnippetLibraryItemViewModel, Task> _remove;
        private string _editText;
        private string _editGroup;
        private string _savedText;
        private string _savedGroup;

        public SnippetLibraryItemViewModel(
            ClipboardItem item,
            Func<SnippetLibraryItemViewModel, Task> save,
            Func<SnippetLibraryItemViewModel, Task> remove)
        {
            Id = item.Id;
            _savedText = item.TextContent ?? "";
            _savedGroup = item.SnippetGroup ?? "";
            _editText = _savedText;
            _editGroup = _savedGroup;
            UpdatedAtText = $"更新于 {item.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm}";
            _save = save;
            _remove = remove;
            SaveCommand = new AsyncRelayCommand(_ => _save(this));
            RemoveCommand = new AsyncRelayCommand(_ => _remove(this));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Guid Id { get; }

        public string UpdatedAtText { get; }

        public string SavedGroup => _savedGroup;

        public string EditText
        {
            get => _editText;
            set
            {
                if (_editText == value)
                {
                    return;
                }

                _editText = value ?? "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasChanges));
            }
        }

        public string EditGroup
        {
            get => _editGroup;
            set
            {
                if (_editGroup == value)
                {
                    return;
                }

                _editGroup = value ?? "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasChanges));
            }
        }

        public bool HasChanges =>
            !string.Equals(_editText, _savedText, StringComparison.Ordinal)
            || !string.Equals(_editGroup.Trim(), _savedGroup, StringComparison.Ordinal);

        public ICommand SaveCommand { get; }

        public ICommand RemoveCommand { get; }

        public void AcceptChanges(string text, string? group)
        {
            _savedText = text;
            _savedGroup = group ?? "";
            OnPropertyChanged(nameof(SavedGroup));
            OnPropertyChanged(nameof(HasChanges));
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
