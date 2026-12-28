using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using GestureClip.Core.Privacy;

namespace GestureClip.App.ViewModels;

public sealed class AppWorkspaceRuleViewModel : INotifyPropertyChanged
{
    private string _filter;
    private string _keyword;
    private readonly Func<AppWorkspaceRuleViewModel, Task> _updateAsync;

    public AppWorkspaceRuleViewModel(
        AppWorkspaceRule rule,
        Func<AppWorkspaceRuleViewModel, Task> updateAsync,
        Func<AppWorkspaceRuleViewModel, Task> deleteAsync)
    {
        ProcessName = rule.ProcessName;
        Note = rule.Note;
        _filter = rule.Filter;
        _keyword = rule.Keyword ?? "";
        _updateAsync = updateAsync;
        DeleteCommand = new AsyncRelayCommand(_ => deleteAsync(this));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ProcessName { get; }

    public string? Note { get; }

    public string Filter
    {
        get => _filter;
        set
        {
            if (_filter == value)
            {
                return;
            }

            _filter = value;
            OnPropertyChanged();
            _ = _updateAsync(this);
        }
    }

    public string Keyword
    {
        get => _keyword;
        set
        {
            if (_keyword == value)
            {
                return;
            }

            _keyword = value;
            OnPropertyChanged();
            _ = _updateAsync(this);
        }
    }

    public ICommand DeleteCommand { get; }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
