using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;

namespace SlineBook.Desktop.ViewModels;

public sealed partial class DeleteDatasetViewModel(
    ICommandHandler<DeleteDatasetCommand, Result> deleteHandler) : ObservableObject
{
    private Guid _datasetId;

    [ObservableProperty]
    private string _companyName = string.Empty;

    [ObservableProperty]
    private string _companyTaxCodeDisplay = string.Empty;

    [ObservableProperty]
    private string _datasetAlias = string.Empty;

    [ObservableProperty]
    private string _databaseName = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private string _confirmationText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public string ConfirmPrompt =>
        string.Format(CultureInfo.CurrentCulture, UiText.DeleteConfirmPromptFormat, DatasetAlias);

    public bool HasError => !string.IsNullOrEmpty(Error);

    public bool Deleted { get; private set; }

    public event EventHandler? Completed;

    public void Initialize(CompanyItem company, DatasetItem dataset)
    {
        _datasetId = dataset.Id;
        CompanyName = company.Name;
        CompanyTaxCodeDisplay = company.TaxCodeDisplay;
        DatasetAlias = dataset.Alias;
        DatabaseName = dataset.DatabaseName;
        OnPropertyChanged(nameof(ConfirmPrompt));
    }

    private bool CanDelete() =>
        !IsBusy
        && !string.IsNullOrWhiteSpace(DatasetAlias)
        && string.Equals(ConfirmationText.Trim(), DatasetAlias, StringComparison.OrdinalIgnoreCase);

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        Error = null;
        IsBusy = true;

        try
        {
            var result = await deleteHandler.HandleAsync(new DeleteDatasetCommand(_datasetId));
            if (result.IsFailure)
            {
                Error = result.Error!.Message;
                return;
            }

            Deleted = true;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
