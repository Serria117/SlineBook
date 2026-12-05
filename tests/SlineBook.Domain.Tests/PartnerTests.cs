using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Tests;

public class PartnerTests
{
    private static PartnerGroup Group(PartnerRoleType role = PartnerRoleType.Customer, GroupDefaults? defaults = null) =>
        PartnerGroup.Create(role, "DL", "Đại lý", null, defaults ?? new GroupDefaults("1311", 30, 500_000_000m));

    [Theory]
    [InlineData("0100109106", true)]
    [InlineData("0100109106-001", true)]
    [InlineData("001099012345", true)]
    [InlineData("0100109107", false)]
    public void Tax_code_checksum_uses_the_published_weights(string value, bool valid)
    {
        TaxCodeChecksum.IsValid(TaxCode.Parse(value)).ShouldBe(valid);
    }

    [Theory]
    [InlineData("0123456789", true)]
    [InlineData("0123456789-001", true)]
    [InlineData("012345678901", true)]
    [InlineData("01234567", false)]
    [InlineData("0123456789-01", false)]
    [InlineData("0123456789001", false)]
    public void Tax_code_format(string value, bool valid)
    {
        TaxCode.TryParse(value, out _).ShouldBe(valid);
    }

    [Fact]
    public void Code_sequence_formats_and_advances_only_for_matching_codes()
    {
        var sequence = new CodeSequence(CodeSequence.Customer, "KH", 5);
        sequence.Next().ShouldBe("KH00001");

        sequence.Consume("KH00007").ShouldBeTrue();
        sequence.Next().ShouldBe("KH00008");
        sequence.Consume("kh00003").ShouldBeFalse();
        sequence.Consume("KHACH01").ShouldBeFalse();
        sequence.Consume("KH12").ShouldBeFalse();
        sequence.Consume("KH123456").ShouldBeTrue();
        sequence.Next().ShouldBe("KH123457");
    }

    [Fact]
    public void Default_sequences_follow_the_brief()
    {
        CodeSequence.Defaults().Select(s => s.Next()).ShouldBe(["KH00001", "NCC0001", "NV0001"]);
    }

    [Fact]
    public void Role_values_inherit_from_group_then_system_default()
    {
        var group = Group();
        var partner = Partner.Create("KH00001", PartnerKind.Organization, new PartnerInfo("Công ty A"));
        partner.SetRoles(
            [new PartnerRoleSettings(PartnerRoleType.Customer, group.Id, PaymentTermDays: 45), new PartnerRoleSettings(PartnerRoleType.Supplier)],
            new Dictionary<Guid, PartnerGroup> { [group.Id] = group });

        var customer = EffectiveRoleSettings.Of(partner.RoleOf(PartnerRoleType.Customer)!, group);
        customer.AccountCode.ShouldBe("1311");
        customer.AccountInherited.ShouldBeTrue();
        customer.PaymentTermDays.ShouldBe(45);
        customer.TermInherited.ShouldBeFalse();
        customer.CreditLimit.ShouldBe(500_000_000m);

        var supplier = EffectiveRoleSettings.Of(partner.RoleOf(PartnerRoleType.Supplier)!, null);
        supplier.AccountCode.ShouldBe("331");
        supplier.PaymentTermDays.ShouldBeNull();
    }

    [Fact]
    public void Partner_needs_a_role_and_groups_of_the_same_role()
    {
        var partner = Partner.Create("A1", PartnerKind.Individual, new PartnerInfo("Nguyễn Văn A"));
        var supplierGroup = Group(PartnerRoleType.Supplier);

        Should.Throw<DomainException>(() => partner.SetRoles([], new Dictionary<Guid, PartnerGroup>())).Code.ShouldBe("partner.role_required");
        Should.Throw<DomainException>(() => partner.SetRoles(
                [new PartnerRoleSettings(PartnerRoleType.Customer, supplierGroup.Id)],
                new Dictionary<Guid, PartnerGroup> { [supplierGroup.Id] = supplierGroup }))
            .Code.ShouldBe("partner.group_role_mismatch");
    }

    [Theory]
    [InlineData("")]
    [InlineData("KH 001")]
    public void Partner_code_is_required_without_spaces(string code)
    {
        Should.Throw<DomainException>(() => Partner.Create(code, PartnerKind.Organization, new PartnerInfo("A")));
    }

    [Fact]
    public void Invalid_tax_code_and_email_are_refused()
    {
        Should.Throw<DomainException>(() => Partner.Create("A", PartnerKind.Organization, new PartnerInfo("A", TaxCode: "12345"))).Code.ShouldBe("partner.tax_code_format");
        Should.Throw<DomainException>(() => Partner.Create("A", PartnerKind.Organization, new PartnerInfo("A", InvoiceEmail: "a@b.vn; khong-hop-le"))).Code.ShouldBe("partner.email_invalid");
        Partner.Create("A", PartnerKind.Organization, new PartnerInfo("A", InvoiceEmail: "a@b.vn; c@d.vn")).InvoiceEmail.ShouldBe("a@b.vn; c@d.vn");
    }

    [Fact]
    public void Search_text_ignores_diacritics()
    {
        Partner.Create("KH00012", PartnerKind.Organization, new PartnerInfo("Công ty Phú Thịnh", TaxCode: "0105678912")).SearchText
            .ShouldBe("kh00012 cong ty phu thinh 0105678912");
    }

    [Fact]
    public void Only_one_default_bank_account_is_kept()
    {
        var partner = Partner.Create("A", PartnerKind.Organization, new PartnerInfo("A"));
        partner.ReplaceBankAccounts([new PartnerBankAccount("1", null, "VCB", isDefault: true), new PartnerBankAccount("2", null, "BIDV", isDefault: true)]);

        partner.BankAccounts.Count(a => a.IsDefault).ShouldBe(1);
        partner.BankAccounts[0].IsDefault.ShouldBeTrue();
    }

    [Fact]
    public void Group_default_change_for_new_partners_only_pins_the_old_value_on_inheriting_members()
    {
        var group = Group();
        var inheriting = Role(group, term: null);
        var own = Role(group, term: 60);

        PartnerGroup.CountAffected(group.Defaults, group.Defaults with { PaymentTermDays = 45 }, [inheriting, own]).ShouldBe((2, 1));
        group.ChangeDefaults(group.Defaults with { PaymentTermDays = 45 }, GroupDefaultsApplyMode.NewPartnersOnly, [inheriting, own]);

        group.DefaultPaymentTermDays.ShouldBe(45);
        inheriting.PaymentTermDays.ShouldBe(30);
        inheriting.AccountCode.ShouldBeNull();
        own.PaymentTermDays.ShouldBe(60);
    }

    [Fact]
    public void Group_default_change_for_all_keeps_members_inheriting()
    {
        var group = Group();
        var inheriting = Role(group, term: null);

        group.ChangeDefaults(group.Defaults with { PaymentTermDays = 45 }, GroupDefaultsApplyMode.AllInheriting, [inheriting]);

        inheriting.PaymentTermDays.ShouldBeNull();
        EffectiveRoleSettings.Of(inheriting, group).PaymentTermDays.ShouldBe(45);
    }

    [Fact]
    public void Groups_have_at_most_three_levels_and_one_role_type()
    {
        var level1 = Group();
        var level2 = PartnerGroup.Create(PartnerRoleType.Customer, "MB", "Miền Bắc", level1, new GroupDefaults());
        var level3 = PartnerGroup.Create(PartnerRoleType.Customer, "HN", "Hà Nội", level2, new GroupDefaults());

        level3.Level.ShouldBe(3);
        Should.Throw<DomainException>(() => PartnerGroup.Create(PartnerRoleType.Customer, "X", "X", level3, new GroupDefaults())).Code.ShouldBe("group.too_deep");
        Should.Throw<DomainException>(() => PartnerGroup.Create(PartnerRoleType.Supplier, "X", "X", level1, new GroupDefaults())).Code.ShouldBe("group.parent_role");
        Should.Throw<DomainException>(() => PartnerGroup.Create(PartnerRoleType.Employee, "X", "X", null, new GroupDefaults())).Code.ShouldBe("group.role_invalid");
    }

    private static PartnerRole Role(PartnerGroup group, int? term)
    {
        var partner = Partner.Create("P" + Guid.NewGuid().ToString("N")[..6], PartnerKind.Organization, new PartnerInfo("P"));
        partner.SetRoles([new PartnerRoleSettings(PartnerRoleType.Customer, group.Id, PaymentTermDays: term)], new Dictionary<Guid, PartnerGroup> { [group.Id] = group });
        return partner.Roles[0];
    }
}
