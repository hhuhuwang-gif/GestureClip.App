using System.ComponentModel;
using System.Runtime.CompilerServices;
using GestureClip.Core.Assistant;

namespace GestureClip.App.ViewModels;

/// <summary>
/// UI row for the quick action list. Favorite/recent flags are view state only and never leave this machine.
/// </summary>
public sealed class QuickActionCenterItem : INotifyPropertyChanged
{
    private bool _isFavorite;
    private bool _isRecent;

    public QuickActionCenterItem(AssistantActionDefinition action)
    {
        Action = action;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AssistantActionDefinition Action { get; }

    public string Id => Action.Id;
    public string DisplayName => Action.DisplayName;
    public string Category => Action.Category;
    public string Description => Action.Description;
    public AssistantInputKind RequiredInput => Action.RequiredInput;

    public bool IsFavorite
    {
        get => _isFavorite;
        private set
        {
            if (_isFavorite == value) return;
            _isFavorite = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FavoriteGlyph));
            OnPropertyChanged(nameof(FavoriteButtonToolTip));
        }
    }

    public bool IsRecent
    {
        get => _isRecent;
        private set
        {
            if (_isRecent == value) return;
            _isRecent = value;
            OnPropertyChanged();
        }
    }

    public string FavoriteGlyph => IsFavorite ? "★" : "☆";

    public string FavoriteButtonToolTip => IsFavorite ? "取消收藏" : "收藏并置顶";

    internal void SetState(bool isFavorite, bool isRecent)
    {
        IsFavorite = isFavorite;
        IsRecent = isRecent;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
