using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Desktop.Services;

namespace SlineBook.Desktop.ViewModels;

public sealed partial class RestoreDatasetViewModel(
    IQueryHandler<InspectDatasetBackupQuery, Result<DatasetBackupInspection>> inspectHandler,
    ICommandHandler<RestoreDatasetCommand, Result<RestoredDataset>> restoreHandler,
    IDialogService dialogs) : ObservableObject
{
    private Guid _companyId;

    [ObservableProperty]
    private string _targetCompanyName = string.Empty;

    [ObservableProperty]
    private string _targetCompanyTaxCodeDisplay = string.Empty;

    [ObservableProperty]
    private string _backupFilePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInspection), nameof(CanRestoreOptions))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private DatasetBackupInspection? _inspection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverwriteMode))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private bool _isNewMode = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private string _newAlias = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private DatasetItem? _selectedOverwriteDataset;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BrowseFileCommand), nameof(RestoreCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public ObservableCollection<DatasetItem> ExistingDatasets { get; } = [];

    public bool HasExistingDatasets => ExistingDatasets.Count > 0;

    public bool HasInspection => Inspection is not null;

    public bool CanRestoreOptions => Inspection is { IsTaxCodeMatch: true };

    public bool IsOverwriteMode => !IsNewMode;

    public bool HasError => !string.IsNullOrEmpty(Error);

    public string BackupOwnerTaxCodeDisplay =>
        string.IsNullOrWhiteSpace(Inspection?.BackupCompanyTaxCode)
            ? UiText.NoTaxCode
            : Inspection!.BackupCompanyTaxCode!;

    public string BackupRegimeDisplay =>
        Inspection is null
            ? string.Empty
            : $"{Inspection.RegimeCode} (v{Inspection.RegimeVersion}) · {UiText.StartDateLabel} {Inspection.AccountingStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

    public string BackupCreatedAtDisplay =>
        Inspection is null
            ? string.Empty
            : $"{Inspection.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {Inspection.CreatedBy}";

    public RestoredDataset? Restored { get; private set; }

    public Func<string?>? RequestBackupFilePath { get; set; }

    public event EventHandler? Completed;

    public void Initialize(CompanyItem targetCompany, IReadOnlyList<DatasetItem> existingDatasets)
    {
        _companyId = targetCompany.Id;
        TargetCompanyName = targetCompany.Name;
        TargetCompanyTaxCodeDisplay = targetCompany.TaxCodeDisplay;

        ExistingDatasets.Clear();
        foreach (var d in existingDatasets)
        {
            ExistingDatasets.Add(d);
        }

        SelectedOverwriteDataset = ExistingDatasets.FirstOrDefault();
        OnPropertyChanged(nameof(HasExistingDatasets));
    }

    partial void OnInspectionChanged(DatasetBackupInspection? value)
    {
        OnPropertyChanged(nameof(BackupOwnerTaxCodeDisplay));
        OnPropertyChanged(nameof(BackupRegimeDisplay));
        OnPropertyChanged(nameof(BackupCreatedAtDisplay));
    }

    private bool CanBrowse() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseFileAsync()
    {
        var path = RequestBackupFilePath?.Invoke();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        BackupFilePath = path;
        Error = null;
        Inspection = null;
        IsBusy = true;
        StatusMessage = UiText.RestoreInspecting;

        try
        {
            var result = await inspectHandler.HandleAsync(new InspectDatasetBackupQuery(_companyId, path));
            if (result.IsFailure)
            {
                Error = result.Error!.Message;
                return;
            }

            Inspection = result.Value;
            NewAlias = result.Value.SuggestedAlias;
            IsNewMode = true;
        }
        finally
        {
            StatusMessage = null;
            IsBusy = false;
        }
    }

    private bool CanRestore()
    {
        if (IsBusy || Inspection is not { IsTaxCodeMatch: true })
        {
            return false;
        }

        return IsNewMode
            ? !string.IsNullOrWhiteSpace(NewAlias)
            : SelectedOverwriteDataset is not null;
    }

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync()
    {
        if (!IsNewMode && SelectedOverwriteDataset is not null)
        {
            var confirmMsg = string.Format(CultureInfo.CurrentCulture, UiText.RestoreConfirmOverwrite, SelectedOverwriteDataset.Alias);
            if (!dialogs.Confirm(confirmMsg, UiText.RestoreDialogTitle))
            {
                return;
            }
        }

        Error = null;
        IsBusy = true;
        StatusMessage = UiText.RestoringDataset;

        try
        {
            var command = IsNewMode
                ? new RestoreDatasetCommand(_companyId, BackupFilePath, NewAlias.Trim(), OverwriteDatasetId: null)
                : new RestoreDatasetCommand(_companyId, BackupFilePath, NewAlias: null, OverwriteDatasetId: SelectedOverwriteDataset!.Id);

            var result = await restoreHandler.HandleAsync(command);
            if (result.IsFailure)
            {
                Error = result.Error!.Message;
                return;
            }

            Restored = result.Value;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            StatusMessage = null;
            IsBusy = false;
        }
    }
}
