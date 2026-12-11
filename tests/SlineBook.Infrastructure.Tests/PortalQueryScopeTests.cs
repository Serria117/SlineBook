using SlineBook.Application.Portal;

namespace SlineBook.Infrastructure.Tests;

/// <summary>The list runs the portal needs; each one costs its own CAPTCHA (ADR-062).</summary>
public sealed class PortalQueryScopeTests
{
    [Fact]
    public void Everything_means_the_two_purchase_groups_and_both_cash_register_lists()
    {
        PortalQueryScope.For(PortalInvoiceDirection.Purchase).ShouldBe([
            new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.Coded),
            new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.CodeLessAccepted),
            new PortalListScope(PortalInvoiceSubsystem.Pos, null),
        ]);

        PortalQueryScope.For(PortalInvoiceDirection.Sale).ShouldBe([
            new PortalListScope(PortalInvoiceSubsystem.Standard, null),
            new PortalListScope(PortalInvoiceSubsystem.Pos, null),
        ]);
    }

    [Fact]
    public void Ordinary_invoices_leave_the_cash_register_out_in_both_directions()
    {
        PortalQueryScope.For(PortalInvoiceDirection.Purchase, PortalListGroups.Standard).ShouldBe([
            new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.Coded),
            new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.CodeLessAccepted),
        ]);

        PortalQueryScope.For(PortalInvoiceDirection.Sale, PortalListGroups.Standard).ShouldBe([
            new PortalListScope(PortalInvoiceSubsystem.Standard, null),
        ]);
    }

    [Fact]
    public void The_cash_register_can_be_fetched_on_its_own()
    {
        PortalQueryScope.For(PortalInvoiceDirection.Purchase, PortalListGroups.CashRegister)
            .ShouldBe([new PortalListScope(PortalInvoiceSubsystem.Pos, null)]);
        PortalQueryScope.For(PortalInvoiceDirection.Sale, PortalListGroups.CashRegister)
            .ShouldBe([new PortalListScope(PortalInvoiceSubsystem.Pos, null)]);
    }

    [Fact]
    public void A_single_purchase_group_can_be_taken_alone_and_sales_have_none()
    {
        PortalQueryScope.For(PortalInvoiceDirection.Purchase, PortalListGroups.Coded)
            .ShouldBe([new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.Coded)]);
        PortalQueryScope.For(PortalInvoiceDirection.Purchase, PortalListGroups.CodeLess)
            .ShouldBe([new PortalListScope(PortalInvoiceSubsystem.Standard, PortalQueryScope.CodeLessAccepted)]);

        PortalQueryScope.For(PortalInvoiceDirection.Sale, PortalListGroups.Coded).ShouldBeEmpty();
        PortalQueryScope.For(PortalInvoiceDirection.Sale, PortalListGroups.CodeLess).ShouldBeEmpty();
    }
}
