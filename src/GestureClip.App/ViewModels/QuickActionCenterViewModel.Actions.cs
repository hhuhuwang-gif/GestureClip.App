using System.Text.Json;
using GestureClip.Core.Assistant;
using GestureClip.Core.Settings;
using GestureClip.Features.Clipboard;

namespace GestureClip.App.ViewModels;

public sealed partial class QuickActionCenterViewModel
{
    public const int RecentActionLimit = 8;

    public void ToggleFavorite(QuickActionCenterItem item)
    {
        if (IsBusy || item is null) return;
        var id = item.Id;
        var removed = RemoveId(_favoriteIds, id);
        if (!removed)
        {
            _favoriteIds.Add(id);
        }

        UpdateItemStates();
        ApplyFilter();
        StatusText = removed
            ? $"已取消收藏「{item.DisplayName}」"
            : $"已收藏「{item.DisplayName}」并置顶";
        _ = PersistIdsAsync(SettingKeys.AssistantFavoriteActionIdsJson, _favoriteIds);
    }

    private void LoadActionState()
    {
        var knownIds = AllActions.Select(action => action.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ReadIds(SettingKeys.AssistantFavoriteActionIdsJson))
        {
            if (knownIds.Contains(id) && !_favoriteIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                _favoriteIds.Add(id);
            }
        }

        foreach (var id in ReadIds(SettingKeys.AssistantRecentActionIdsJson))
        {
            if (knownIds.Contains(id) && !_recentIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                _recentIds.Add(id);
            }
        }

        if (_recentIds.Count > RecentActionLimit)
        {
            _recentIds.RemoveRange(RecentActionLimit, _recentIds.Count - RecentActionLimit);
        }

        UpdateItemStates();
    }

    private List<string> ReadIds(string key)
    {
        if (_settings is null) return [];
        var json = _settings.Get<string>(key, "");
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(json)?
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private async Task PersistIdsAsync(string key, IReadOnlyList<string> ids)
    {
        if (_settings is null) return;
        try
        {
            await _settings.SetAsync(key, JsonSerializer.Serialize(ids), CancellationToken.None);
        }
        catch (Exception)
        {
            // Persistence is best-effort; the panel keeps working in memory.
        }
    }

    private static bool RemoveId(List<string> ids, string id)
    {
        var index = ids.FindIndex(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        ids.RemoveAt(index);
        return true;
    }

    private void UpdateItemStates()
    {
        var recentIds = _recentIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var favoriteIds = _favoriteIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in AllActions)
        {
            item.SetState(favoriteIds.Contains(item.Id), recentIds.Contains(item.Id));
        }
    }

    private void RecordRecent(QuickActionCenterItem action)
    {
        RemoveId(_recentIds, action.Id);
        _recentIds.Insert(0, action.Id);
        if (_recentIds.Count > RecentActionLimit)
        {
            _recentIds.RemoveRange(RecentActionLimit, _recentIds.Count - RecentActionLimit);
        }

        UpdateItemStates();
        ApplyFilter();
        _ = PersistIdsAsync(SettingKeys.AssistantRecentActionIdsJson, _recentIds);
    }

    private void ApplyFilter()
    {
        var keyword = SearchText.Trim();
        var recentRank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _recentIds.Count; index++)
        {
            recentRank[_recentIds[index]] = index;
        }

        IEnumerable<QuickActionCenterItem> matches = string.IsNullOrEmpty(keyword)
            ? AllActions
            : AllActions.Where(action => Matches(action, keyword));
        var ordered = matches
            .OrderBy(action => action.IsFavorite ? 0 : 1)
            .ThenBy(action => recentRank.TryGetValue(action.Id, out var rank) ? rank : int.MaxValue)
            .ThenBy(action => _actionOrder.TryGetValue(action.Id, out var order) ? order : int.MaxValue)
            .ToList();
        FilteredActions.Clear();
        foreach (var action in ordered)
        {
            FilteredActions.Add(action);
        }

        if (SelectedAction is null || !FilteredActions.Contains(SelectedAction))
        {
            SelectedAction = FilteredActions.FirstOrDefault();
        }
        OnPropertyChanged(nameof(HasFilteredActions));
    }

    private static bool Matches(QuickActionCenterItem action, string keyword) =>
        action.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
        action.Category.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
        action.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
        action.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
        PinyinInitialMatcher.Matches(action.DisplayName, keyword) ||
        PinyinInitialMatcher.Matches(action.Category, keyword);

    private void RefreshInputHint()
    {
        var text = _clipboardTextReader.TryReadText();
        if (string.IsNullOrEmpty(text))
        {
            InputHint = "当前剪贴板：无文本";
            return;
        }

        var oneLine = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (oneLine.Length > 80) oneLine = oneLine[..80] + "…";
        InputHint = $"当前剪贴板：{text.Length} 字 · {oneLine}";
    }

    private async Task RunSelectedAsync(AssistantOutputKind outputKind)
    {
        var action = SelectedAction;
        if (action is null || IsBusy) return;
        try
        {
            IsBusy = true;
            StatusText = "执行中…";
            RefreshInputHint();
            var request = new AssistantActionRequest(action.Id, OutputOverride: outputKind);
            var result = await _executor.ExecuteAsync(request, CancellationToken.None);
            ApplyResult(action, result);
            if (result.Success)
            {
                RecordRecent(action);
            }
            RefreshInputHint();
        }
        catch (Exception)
        {
            StatusText = "执行失败，请重试。";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyResult(QuickActionCenterItem action, AssistantActionResult result)
    {
        var message = result.Message ?? (result.Success ? "完成" : "失败");
        StatusText = $"{action.DisplayName}：{message}";
        if (!ReferenceEquals(SelectedAction, action))
        {
            return;
        }

        PreviewText = result.PreviewText ?? "";
    }
}
