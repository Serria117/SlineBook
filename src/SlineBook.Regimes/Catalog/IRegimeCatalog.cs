namespace SlineBook.Regimes.Catalog;

/// <summary>Lists the regime packages the user can choose when creating a dataset.</summary>
public interface IRegimeCatalog
{
    IReadOnlyList<RegimeDescriptor> GetAvailable();

    RegimeDescriptor? Find(string code);
}
