using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using GestureClip.Core.Abstractions;
using GestureClip.Core.Assistant;

namespace GestureClip.App.ViewModels;

public sealed partial class QuickActionCenterViewModel : INotifyPropertyChanged
{
    private readonly IAssistantActionCatalog _catalog;
    private readonly IAssistantActionExecutor _executor;
    private readonly IClipboardTextReader _clipboardTextReader;
    private readonly ISettingsService? _settings;
    private readonly Dictionary<string, int> _actionOrder = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _favoriteIds = [];
    private readonly List<string> _recentIds = [];
    private string _searchText = "";
    private string _statusText = "复制一段文字，选择动作后回车执行。";
    private string _previewText = "";
    private string _inputHint = "";
    private QuickActionCenterItem? _selectedAction;
    private bool _isBusy;
    private readonly AsyncRelayCommand _runSelectedCommand;
    private readonly AsyncRelayCommand _runAndPasteCommand;
    private readonly AsyncRelayCommand _previewSelectedCommand;

    public QuickActionCenterViewModel(
        IAssistantActionCatalog catalog,
        IAssistantActionExecutor executor,
        IClipboardTextReader clipboardTextReader,
        ISettingsService? settings = null)
    {
        _catalog = catalog;
        _executor = executor;
        _clipboardTextReader = clipboardTextReader;
        _settings = settings;

        AllActions = catalog.GetActions()
            .Where(x => x.PrivacyLevel == AssistantPrivacyLevel.LocalOnly)
            .Select(x => new QuickActionCenterItem(x))
            .ToList();
        for (var index = 0; index < AllActions.Count; index++)
        {
            _actionOrder[AllActions[index].Id] = index;
        }

        LoadActionState();
        FilteredActions = new ObservableCollection<QuickActionCenterItem>();
        _runSelectedCommand = new AsyncRelayCommand(
            _ => RunSelectedAsync(AssistantOutputKind.Clipboard), _ => CanRun());
        _runAndPasteCommand = new AsyncRelayCommand(
            _ => RunSelectedAsync(AssistantOutputKind.Paste), _ => CanRunSelectedTextAction());
        _previewSelectedCommand = new AsyncRelayCommand(
            _ => RunSelectedAsync(AssistantOutputKind.Preview), _ => CanRunSelectedTextAction());
        RefreshInputCommand = new RelayCommand(_ => RefreshInputHint());
        ApplyFilter();
        SelectedAction = FilteredActions.FirstOrDefault();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<QuickActionCenterItem> AllActions { get; }

    public ObservableCollection<QuickActionCenterItem> FilteredActions { get; }

    public ICommand RunSelectedCommand => _runSelectedCommand;

    public ICommand RunAndPasteCommand => _runAndPasteCommand;

    public ICommand PreviewSelectedCommand => _previewSelectedCommand;

    public ICommand RefreshInputCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value)
            {
                return;
            }

            _searchText = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public QuickActionCenterItem? SelectedAction
    {
        get => _selectedAction;
        set
        {
            if (ReferenceEquals(_selectedAction, value))
            {
                return;
            }

            _selectedAction = value;
            PreviewText = "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedDescription));
            OnPropertyChanged(nameof(CanPasteSelected));
            NotifyCommandAvailability();
        }
    }

    public string SelectedDescription =>
        SelectedAction?.Description ?? "选择一个本地动作。不会上传内容。";

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (_statusText == value)
            {
                return;
            }

            _statusText = value;
            OnPropertyChanged();
        }
    }

    public string PreviewText
    {
        get => _previewText;
        private set
        {
            if (_previewText == value)
            {
                return;
            }

            _previewText = value;
            OnPropertyChanged();
        }
    }

    public string InputHint
    {
        get => _inputHint;
        private set
        {
            if (_inputHint == value)
            {
                return;
            }

            _inputHint = value;
            OnPropertyChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value)
            {
                return;
            }

            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSelectAction));
            NotifyCommandAvailability();
        }
    }

    public bool CanPasteSelected =>
        SelectedAction is { RequiredInput: AssistantInputKind.ClipboardText or AssistantInputKind.SelectedText };

    public bool CanSelectAction => !IsBusy;

    public bool HasFilteredActions => FilteredActions.Count > 0;

    public string OpenQuickActionHotkeyHint { get; private set; } = "Ctrl + Shift + Q";

    public void OnOpened(string? hotkeyHint = null)
    {
        if (!string.IsNullOrWhiteSpace(hotkeyHint))
        {
            OpenQuickActionHotkeyHint = hotkeyHint;
            OnPropertyChanged(nameof(OpenQuickActionHotkeyHint));
        }

        SearchText = "";
        ApplyFilter();
        SelectedAction = FilteredActions.FirstOrDefault();
        RefreshInputHint();
        StatusText = $"本地动作面板 · 不上传 · {OpenQuickActionHotkeyHint} 开关";
        PreviewText = "";
    }

    public void MoveSelection(int delta)
    {
        if (IsBusy || FilteredActions.Count == 0)
        {
            return;
        }

        var index = SelectedAction is null ? 0 : FilteredActions.IndexOf(SelectedAction);
        if (index < 0)
        {
            index = 0;
        }

        index = Math.Clamp(index + delta, 0, FilteredActions.Count - 1);
        SelectedAction = FilteredActions[index];
    }

    public Task RunDefaultAsync()
    {
        if (SelectedAction is null)
        {
            return Task.CompletedTask;
        }

        return SelectedAction.RequiredInput == AssistantInputKind.None
            ? RunSelectedAsync(AssistantOutputKind.None)
            : RunSelectedAsync(AssistantOutputKind.Clipboard);
    }

    private bool CanRun() => !IsBusy && SelectedAction is not null;

    private bool CanRunSelectedTextAction() =>
        CanRun() && SelectedAction is { RequiredInput: AssistantInputKind.ClipboardText or AssistantInputKind.SelectedText };

    private void NotifyCommandAvailability()
    {
        _runSelectedCommand.RaiseCanExecuteChanged();
        _runAndPasteCommand.RaiseCanExecuteChanged();
        _previewSelectedCommand.RaiseCanExecuteChanged();
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
