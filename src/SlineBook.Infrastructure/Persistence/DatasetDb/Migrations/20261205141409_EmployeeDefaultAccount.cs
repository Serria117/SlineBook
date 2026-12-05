using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    /// <summary>Employee role defaults to account 334 (ADR-028); keep in step with EffectiveRoleSettings.</summary>
    public partial class EmployeeDefaultAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create or replace view v_partner_role_effective as
                select r.id, r.partner_id, r.role, r.group_id,
                       coalesce(r.account_code, g.default_account_code,
                                case r.role when 'Customer' then '131' when 'Supplier' then '331' when 'Employee' then '334' end) as account_code,
                       r.account_code is null as account_inherited,
                       coalesce(r.payment_term_days, g.default_payment_term_days) as payment_term_days,
                       r.payment_term_days is null as term_inherited,
                       coalesce(r.credit_limit, g.default_credit_limit) as credit_limit,
                       r.credit_limit is null as limit_inherited
                from partner_role r
                left join partner_group g on g.id = r.group_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create or replace view v_partner_role_effective as
                select r.id, r.partner_id, r.role, r.group_id,
                       coalesce(r.account_code, g.default_account_code,
                                case r.role when 'Customer' then '131' when 'Supplier' then '331' end) as account_code,
                       r.account_code is null as account_inherited,
                       coalesce(r.payment_term_days, g.default_payment_term_days) as payment_term_days,
                       r.payment_term_days is null as term_inherited,
                       coalesce(r.credit_limit, g.default_credit_limit) as credit_limit,
                       r.credit_limit is null as limit_inherited
                from partner_role r
                left join partner_group g on g.id = r.group_id;
                """);
        }
    }
}
