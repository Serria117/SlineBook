namespace SlineBook.Application.Abstractions;

/// <summary>
/// Handles one command (a change). Handlers are registered in DI and injected directly where needed;
/// there is no mediator (decision ADR-001).
/// </summary>
public interface ICommandHandler<in TCommand, TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

/// <summary>Handles one query (a read).</summary>
public interface IQueryHandler<in TQuery, TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}
