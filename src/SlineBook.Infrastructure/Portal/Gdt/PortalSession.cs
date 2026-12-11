using SlineBook.Application.Portal;

namespace SlineBook.Infrastructure.Portal.Gdt;

/// <summary>Builds one portal conversation per fetch, so each company keeps its own cookies and token (ADR-062).</summary>
public sealed class PortalSessionFactory(IPortalCaptchaSolver solver) : IPortalSessionFactory
{
    public IPortalSession Create(ICaptchaAnswerPrompter? prompter) =>
        new PortalSession(new GdtPortalClient(solver, prompter: prompter));
}

/// <summary>Keeps the token of one sign-in and forwards the calls to the client.</summary>
internal sealed class PortalSession(GdtPortalClient client) : IPortalSession
{
    private string _token = string.Empty;

    public async Task<PortalAuthOutcome> SignInAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        var outcome = await client.AuthenticateAsync(username, password, cancellationToken);
        if (outcome.Success)
        {
            _token = outcome.Token;
        }

        return outcome;
    }

    public Task<PortalQueryOutcome> QueryAsync(PortalInvoiceQuery query, CancellationToken cancellationToken = default) =>
        client.QueryAsync(query, _token, cancellationToken);

    public Task<PortalDetailOutcome> GetDetailAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default) =>
        client.GetDetailAsync(invoice, _token, cancellationToken);

    public Task<PortalXmlOutcome> GetOriginalXmlAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default) =>
        client.GetOriginalXmlAsync(invoice, _token, cancellationToken);

    public void Dispose() => client.Dispose();
}
