namespace SlineBook.Application.Portal;

/// <summary>
/// One signed-in conversation with the portal. It keeps the token and the cookies, so a caller must create one per
/// fetch and dispose it; sharing one between companies would mix their sessions.
/// </summary>
public interface IPortalSession : IDisposable
{
    Task<PortalAuthOutcome> SignInAsync(string username, string password, CancellationToken cancellationToken = default);

    Task<PortalQueryOutcome> QueryAsync(PortalInvoiceQuery query, CancellationToken cancellationToken = default);

    Task<PortalDetailOutcome> GetDetailAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default);

    Task<PortalXmlOutcome> GetOriginalXmlAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default);
}

public interface IPortalSessionFactory
{
    IPortalSession Create(ICaptchaAnswerPrompter? prompter);
}
