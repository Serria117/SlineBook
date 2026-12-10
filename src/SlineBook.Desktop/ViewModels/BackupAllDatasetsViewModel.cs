using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Domain.Master;

namespace SlineBook.Desktop.ViewModels;

public enum BackupBatchItemStatus
{
    None = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
}

public sealed partial class BackupDatasetCheckItem : ObservableObject
{
    private readonly Action _onSelectionChanged;

    public BackupDatasetCheckItem(
        Guid datasetId,
        string companyName,
        string? taxCode,
        string alias,
        string databaseName,
        string regimeCode,
        string startDate,
        bool isReady,
        Action onSelectionChanged)
    {
        DatasetId = datasetId;
        CompanyName = companyName;
        TaxCode = taxCode;
        Alias = alias;
        DatabaseName = databaseName;
        RegimeCode = regimeCode;
        StartDate = startDate;
        IsReady = isReady;
        _isSelected = isReady;
        _onSelectionChanged = onSelectionChanged;
    }

    public Guid DatasetId { get; }
    public string CompanyName { get; }
    public string? TaxCode { get; }
    public string Alias { get; }
    public string DatabaseName { get; }
    public string RegimeCode { get; }
    public string StartDate { get; }
    public bool IsReady { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus), nameof(IsRunning), nameof(IsSucceeded), nameof(IsFailed), nameof(StatusText))]
    private BackupBatchItemStatus _status;

    [ObservableProperty]
    private string? _errorDetail;

    public bool HasStatus => Status != BackupBatchItemStatus.None;
    public bool IsRunning => Status == BackupBatchItemStatus.Running;
    public bool IsSucceeded => Status == BackupBatchItemStatus.Succeeded;
    public bool IsFailed => Status == BackupBatchItemStatus.Failed;

    public string StatusText => Status switch
    {
        BackupBatchItemStatus.Running => UiText.BackupAllItemRunning,
        BackupBatchItemStatus.Succeeded => UiText.BackupAllItemSucceeded,
        BackupBatchItemStatus.Failed => UiText.BackupAllItemFailed,
        _ => string.Empty,
    };

    partial void OnIsSelectedChanged(bool value) => _onSelectionChanged();
}

public sealed partial class BackupCompanyGroupItem : ObservableObject
{
    private readonly Action _onSelectionChanged;
    private bool _syncing;

    public BackupCompanyGroupItem(
        Guid companyId,
        string companyName,
        string? taxCode,
        IEnumerable<DatasetSummary> datasets,
        Action onSelectionChanged)
    {
        CompanyId = companyId;
        CompanyName = companyName;
        TaxCode = taxCode;
        _onSelectionChanged = onSelectionChanged;

        foreach (var d in datasets)
        {
            Datasets.Add(new BackupDatasetCheckItem(
                d.Id,
                companyName,
                taxCode,
                d.Alias,
                d.DatabaseName,
                d.RegimeCode,
                d.AccountingStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                d.Status == DatasetStatus.Ready,
                OnChildSelectionChanged));
        }

        RefreshGroupState();
    }

    public Guid CompanyId { get; }
    public string CompanyName { get; }
    public string? TaxCode { get; }
    public string TaxCodeDisplay => string.IsNullOrWhiteSpace(TaxCode) ? UiText.NoTaxCode : $"MST: {TaxCode}";

    public ObservableCollection<BackupDatasetCheckItem> Datasets { get; } = [];

    [ObservableProperty]
    private bool? _isAllSelected;

    partial void OnIsAllSelectedChanged(bool? value)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            var target = value == true;
            foreach (var item in Datasets.Where(d => d.IsReady))
            {
                item.IsSelected = target;
            }
        }
        finally
        {
            _syncing = false;
        }

        _onSelectionChanged();
    }

    public void SetAllReady(bool selected)
    {
        _syncing = true;
        try
        {
            foreach (var item in Datasets.Where(d => d.IsReady))
            {
                item.IsSelected = selected;
            }

            RefreshGroupState();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnChildSelectionChanged()
    {
        if (_syncing)
        {
            return;
        }

        RefreshGroupState();
        _onSelectionChanged();
    }

    private void RefreshGroupState()
    {
        var ready = Datasets.Where(d => d.IsReady).ToList();
        if (ready.Count == 0)
        {
            _syncing = true;
            IsAllSelected = false;
            _syncing = false;
            return;
        }

        var selectedCount = ready.Count(d => d.IsSelected);
        _syncing = true;
        IsAllSelected = selectedCount == 0
            ? false
            : (selectedCount == ready.Count ? true : null);
        _syncing = false;
    }
}

public sealed partial class BackupAllDatasetsViewModel(
    IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>> listDatasets,
    ICommandHandler<BackupDatasetCommand, Result<BackupDatasetResult>> backupDataset,
    IClock clock) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _cts;

    [ObservableProperty]
    private string _destinationFolder = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedCommand))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionCancelText))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand), nameof(UnselectAllCommand), nameof(BrowseFolderCommand), nameof(BackupSelectedCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private int _progressCurrent;

    [ObservableProperty]
    private int _progressTotal = 1;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSummary))]
    private string? _summaryMessage;

    [ObservableProperty]
    private bool _summaryIsError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCountDisplay))]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedCommand))]
    private int _selectedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCountDisplay))]
    private int _totalReadyCount;

    public ObservableCollection<BackupCompanyGroupItem> Groups { get; } = [];

    public bool HasGroups => Groups.Count > 0;

    public bool HasSummary => !string.IsNullOrEmpty(SummaryMessage);

    public string SelectedCountDisplay =>
        string.Format(CultureInfo.CurrentCulture, UiText.BackupAllSelectedCountFormat, SelectedCount, TotalReadyCount);

    public string ActionCancelText => IsBusy ? UiText.Cancel : UiText.Close;

    public Func<string?>? RequestDestinationFolder { get; set; }

    public async Task LoadAsync()
    {
        IsLoading = true;
        SummaryMessage = null;
        SummaryIsError = false;
        Groups.Clear();
        OnPropertyChanged(nameof(HasGroups));

        try
        {
            var result = await listDatasets.HandleAsync(new ListDatasetsQuery(CompanyId: null));
            if (result.IsFailure)
            {
                SummaryMessage = result.Error!.Message;
                SummaryIsError = true;
                return;
            }

            foreach (var company in result.Value.Where(c => c.Datasets.Count > 0))
            {
                Groups.Add(new BackupCompanyGroupItem(
                    company.CompanyId,
                    company.CompanyName,
                    company.TaxCode,
                    company.Datasets,
                    UpdateCounts));
            }

            OnPropertyChanged(nameof(HasGroups));
            UpdateCounts();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void UpdateCounts()
    {
        var all = Groups.SelectMany(g => g.Datasets).ToList();
        TotalReadyCount = all.Count(d => d.IsReady);
        SelectedCount = all.Count(d => d.IsReady && d.IsSelected);
    }

    private bool CanChangeSelection() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private void SelectAll()
    {
        foreach (var group in Groups)
        {
            group.SetAllReady(true);
        }

        UpdateCounts();
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private void UnselectAll()
    {
        foreach (var group in Groups)
        {
            group.SetAllReady(false);
        }

        UpdateCounts();
    }

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private void BrowseFolder()
    {
        if (RequestDestinationFolder?.Invoke() is { } folder && !string.IsNullOrWhiteSpace(folder))
        {
            DestinationFolder = folder;
        }
    }

    private bool CanBackupSelected() => !IsBusy && !IsLoading && SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(CanBackupSelected))]
    private async Task BackupSelectedAsync()
    {
        if (string.IsNullOrWhiteSpace(DestinationFolder))
        {
            BrowseFolder();
            if (string.IsNullOrWhiteSpace(DestinationFolder))
            {
                return;
            }
        }

        var selectedItems = Groups
            .SelectMany(g => g.Datasets)
            .Where(d => d.IsReady && d.IsSelected)
            .ToList();

        if (selectedItems.Count == 0)
        {
            return;
        }

        foreach (var item in Groups.SelectMany(g => g.Datasets))
        {
            item.Status = BackupBatchItemStatus.None;
            item.ErrorDetail = null;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        SummaryMessage = null;
        SummaryIsError = false;
        ProgressCurrent = 0;
        ProgressTotal = selectedItems.Count;
        IsBusy = true;

        var succeeded = 0;
        var failed = 0;

        try
        {
            for (var i = 0; i < selectedItems.Count; i++)
            {
                token.ThrowIfCancellationRequested();

                var item = selectedItems[i];
                StatusMessage = string.Format(
                    CultureInfo.CurrentCulture,
                    UiText.BackupAllProgressFormat,
                    i + 1,
                    selectedItems.Count,
                    item.Alias);
                item.Status = BackupBatchItemStatus.Running;

                var fileName = DatasetBackupFileName.Build(item.TaxCode, item.Alias, clock.Now);
                var destinationPath = Path.Combine(DestinationFolder, fileName);

                var result = await backupDataset.HandleAsync(new BackupDatasetCommand(item.DatasetId, destinationPath), token);
                if (result.IsSuccess)
                {
                    item.Status = BackupBatchItemStatus.Succeeded;
                    succeeded++;
                }
                else
                {
                    item.Status = BackupBatchItemStatus.Failed;
                    item.ErrorDetail = result.Error!.Message;
                    failed++;
                }

                ProgressCurrent = i + 1;
            }

            if (failed == 0)
            {
                SummaryMessage = string.Format(CultureInfo.CurrentCulture, UiText.BackupAllDoneSuccessFormat, succeeded, selectedItems.Count);
                SummaryIsError = false;
            }
            else
            {
                SummaryMessage = string.Format(CultureInfo.CurrentCulture, UiText.BackupAllDonePartialFormat, succeeded, selectedItems.Count, failed);
                SummaryIsError = true;
            }
        }
        catch (OperationCanceledException)
        {
            foreach (var item in selectedItems.Where(d => d.Status == BackupBatchItemStatus.Running))
            {
                item.Status = BackupBatchItemStatus.None;
            }

            SummaryMessage = UiText.BackupAllCancelled;
            SummaryIsError = true;
        }
        finally
        {
            StatusMessage = null;
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    public void CancelIfBusy() => _cts?.Cancel();

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }
}
