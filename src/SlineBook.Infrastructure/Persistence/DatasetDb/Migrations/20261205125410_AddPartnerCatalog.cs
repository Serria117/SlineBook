using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddPartnerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "code_sequence",
                columns: table => new
                {
                    entity_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    next_number = table.Column<long>(type: "bigint", nullable: false),
                    padding = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_code_sequence", x => x.entity_type);
                });

            migrationBuilder.CreateTable(
                name: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    code_normalized = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    short_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tax_code = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    budget_unit_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    province_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ward_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    invoice_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    website = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    search_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "partner_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code_normalized = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    level = table.Column<int>(type: "integer", nullable: false),
                    default_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    default_payment_term_days = table.Column<int>(type: "integer", nullable: true),
                    default_credit_limit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_group", x => x.id);
                    table.CheckConstraint("ck_partner_group_level", "level between 1 and 3");
                    table.ForeignKey(
                        name: "fk_partner_group_partner_group_parent_id",
                        column: x => x.parent_id,
                        principalTable: "partner_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "saved_filter",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    screen = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    owner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saved_filter", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "partner_bank_account",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bank_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    bank_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    account_holder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_bank_account", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_bank_account_partners_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "partner_contact",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    position = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    receives_invoice = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_contact", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_contact_partners_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "partner_delivery_address",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    province_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ward_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    recipient = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_delivery_address", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_delivery_address_partners_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "partner_role",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    payment_term_days = table.Column<int>(type: "integer", nullable: true),
                    credit_limit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    employee_in_charge_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_role", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_role_partner_employee_in_charge_id",
                        column: x => x.employee_in_charge_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_partner_role_partner_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "partner_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_partner_role_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[,]
                {
                    { "partner.customer", 1L, 5, "KH" },
                    { "partner.employee", 1L, 4, "NV" },
                    { "partner.supplier", 1L, 4, "NCC" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_partner_code_normalized",
                table: "partner",
                column: "code_normalized",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_tax_code",
                table: "partner",
                column: "tax_code");

            migrationBuilder.CreateIndex(
                name: "ix_partner_bank_account_partner_id",
                table: "partner_bank_account",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_contact_partner_id",
                table: "partner_contact",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_delivery_address_partner_id",
                table: "partner_delivery_address",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_group_parent_id",
                table: "partner_group",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_group_role_type_code_normalized",
                table: "partner_group",
                columns: new[] { "role_type", "code_normalized" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_role_employee_in_charge_id",
                table: "partner_role",
                column: "employee_in_charge_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_role_group_id",
                table: "partner_role",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_role_partner_id_role",
                table: "partner_role",
                columns: new[] { "partner_id", "role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_saved_filter_screen_owner_name",
                table: "saved_filter",
                columns: new[] { "screen", "owner", "name" },
                unique: true);

            // Values of each role in force (brief §7.2): own value, else group default, else system default account.
            // Keep in step with EffectiveRoleSettings (a test compares both).
            migrationBuilder.Sql("""
                create view v_partner_role_effective as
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view if exists v_partner_role_effective;");
            migrationBuilder.DropTable(
                name: "code_sequence");

            migrationBuilder.DropTable(
                name: "partner_bank_account");

            migrationBuilder.DropTable(
                name: "partner_contact");

            migrationBuilder.DropTable(
                name: "partner_delivery_address");

            migrationBuilder.DropTable(
                name: "partner_role");

            migrationBuilder.DropTable(
                name: "saved_filter");

            migrationBuilder.DropTable(
                name: "partner");

            migrationBuilder.DropTable(
                name: "partner_group");
        }
    }
}
