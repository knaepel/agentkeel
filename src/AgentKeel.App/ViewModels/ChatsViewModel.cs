using System.ComponentModel;
using AgentKeel.Core.Chats;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;

namespace AgentKeel.App.ViewModels;

public sealed partial class ChatsViewModel(ChatHandoffs handoffs) : ObservableObject
{
    private IReadOnlyList<ChatSession> _allSessions = [];

    [ObservableProperty] private string? _search;
    [ObservableProperty] private IReadOnlyList<ChatSession> _sessions = [];
    [ObservableProperty] private ChatSession? _selectedSession;
    [ObservableProperty] private IReadOnlyList<ChatAgent> _targets = [];
    [ObservableProperty] private ChatAgent? _selectedTarget;
    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private string _errors = string.Empty;
    [ObservableProperty] private bool _busy;

    public bool CanLaunch => handoffs.CanLaunch;

    public void Open()
    {
        if (_allSessions.Count == 0 && RefreshCommand.CanExecute(null))
        {
            RefreshCommand.Execute(null);
        }
    }

    partial void OnSearchChanged(string? value)
    {
        Filter();
        if (!Busy)
        {
            Status = Sessions.Count == 0 ? L.NoChats : string.Empty;
        }
    }

    partial void OnSelectedSessionChanged(ChatSession? value)
    {
        var target = SelectedTarget;
        Targets = value is null ? [] : ChatHandoffs.Agents.Where(agent => agent != value.Agent).ToList();
        SelectedTarget = target is not null && Targets.Contains(target) ? target : null;
        ContinueCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedTargetChanged(ChatAgent? value) => ContinueCommand.NotifyCanExecuteChanged();

    partial void OnBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ContinueCommand.NotifyCanExecuteChanged();
    }

    private void Filter()
    {
        var selected = SelectedSession;
        var search = Search?.Trim();
        Sessions = string.IsNullOrEmpty(search) ? _allSessions : _allSessions.Where(session =>
            session.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || session.ProjectFolder.Contains(search, StringComparison.OrdinalIgnoreCase)
            || session.Agent.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        SelectedSession = selected is not null && Sessions.Contains(selected) ? selected : null;
    }

    private bool CanRefresh() => !Busy;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        Busy = true;
        Status = L.LoadingChats;
        Errors = string.Empty;
        try
        {
            var result = await Task.Run(handoffs.List);
            _allSessions = result.Sessions;
            Filter();
            Errors = string.Join(System.Environment.NewLine, result.Errors);
            Status = Sessions.Count == 0 ? L.NoChats : string.Empty;
        }
        finally
        {
            Busy = false;
        }
    }

    private bool CanContinue() => CanLaunch && !Busy && SelectedSession is not null && SelectedTarget is not null;

    [RelayCommand(CanExecute = nameof(CanContinue))]
    private async Task ContinueAsync()
    {
        if (SelectedSession is not { } session || SelectedTarget is not { } target)
        {
            return;
        }
        Busy = true;
        Status = L.StartingChat;
        try
        {
            await Task.Run(() => handoffs.ContinueAsync(session, target));
            Status = L.ChatStarted(target.Name);
        }
        catch (DirectoryNotFoundException)
        {
            Status = L.ChatProjectMissing(session.ProjectFolder);
        }
        catch (InvalidDataException)
        {
            Status = L.ChatNoText;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or SqliteException)
        {
            Status = L.ChatStartFailed(e.Message);
        }
        finally
        {
            Busy = false;
        }
    }
}
