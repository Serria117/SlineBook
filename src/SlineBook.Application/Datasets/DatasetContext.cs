using SlineBook.Application.Connections;

namespace SlineBook.Application.Datasets;

public sealed class DatasetContext(IServerConnection connection) : IDatasetContext
{
    public DatasetSession? Session { get; private set; }

    public bool IsOpen => Session is not null;

    public string ConnectionString =>
        Session is null
            ? throw new InvalidOperationException("No dataset is open in this scope.")
            : connection.BuildConnectionString(Session.DatabaseName);

    public void Open(DatasetSession session)
    {
        if (Session is not null && Session.DatasetId != session.DatasetId)
        {
            throw new InvalidOperationException("A scope can only hold one dataset; create a new scope (tab) instead.");
        }

        Session = session;
    }
}
