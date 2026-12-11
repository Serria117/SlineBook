# SlineBook – Project overview and global rules

**Every agent (and every new contributor) reads this file before starting any task.**
Global rules for the project live here. When the owner adds a new rule that applies to all work, add it to
§4 "Global rules" (newest at the end, with the date), not to a single task or chat.

## 1. What SlineBook is

A desktop accounting application for Vietnamese businesses, built for one owner who keeps the books of many
companies ("đơn vị"). Each company may have several datasets ("bộ dữ liệu"), one PostgreSQL database each,
following an accounting regime: TT133, TT200 or TT99.

- Original brief (requirements, scope, mockups list): [SlineBook_ClaudeCode_Prompt.md](SlineBook_ClaudeCode_Prompt.md)
- Architecture: [ARCHITECTURE.md](ARCHITECTURE.md)
- Decisions log (ADR): [DECISIONS.md](DECISIONS.md)
- Feature handoffs (read before changing that feature): e-invoice import and auto-posting, [handoff/hoa-don-dien-tu.md](handoff/hoa-don-dien-tu.md)
- How to build, run, test and use the dev menu: [../README.md](../README.md)
- UI mockups: [mockups/](mockups/) (layout, density and colours to follow; data is illustrative only)
- Chart-of-accounts source data: `docs/Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx`

## 2. Stack and structure

.NET 10, WPF shell hosting one Blazor Hybrid (`BlazorWebView`) per tab, PostgreSQL with EF Core 10,
clean architecture. Project dependencies point inwards:

| Project | Role |
|---|---|
| `SlineBook.Domain` | Entities, value objects, business rules. No dependencies. |
| `SlineBook.Regimes` | Regime packages (embedded JSON generated from the workbook). Depends on Domain. |
| `SlineBook.Application` | Use cases (hand-written command/query handlers), DTOs, validators, interfaces. |
| `SlineBook.Infrastructure` | EF Core contexts and migrations (master + dataset), PostgreSQL, Excel (ClosedXML), DPAPI. |
| `SlineBook.UI` | Blazor screens and components (Razor class library). Must not reference Infrastructure. |
| `SlineBook.Desktop` | WPF shell, login, dialogs, DI composition root. |
| `tools/SlineBook.DevTool` | Dev setup, regime import, master catalog CSV import. |
| `tests/*` | xUnit v3 (Microsoft.Testing.Platform) + Shouldly; PostgreSQL integration tests. |

Databases: `sline_master` (users, roles, companies, datasets, shared catalogs) and `sline_c_*` (one per dataset).

## 3. Status

Work is delivered in phases P0–P5 (brief §8). At the end of each phase: build clean with warnings as errors,
all tests green, commit and push to `main`, short report to the owner (done / remaining / decisions needed).
The current phase and history are in the git log and in DECISIONS.md.

As of 2026-12-05, P0–P5 of the initial brief are delivered: login and datasets, the shell, regime packages and
chart of accounts, business settings, and the partner catalog. Vouchers and reports are the next modules.

## 4. Global rules

These apply to every task unless the owner says otherwise in that task.

1. **Read this file first**, then the parts of ARCHITECTURE.md and DECISIONS.md that touch your task. Follow the
   existing code style; when unsure, copy the nearest existing pattern.
2. **Language.** Code, identifiers, comments and commit messages in English. All user-facing text in Vietnamese,
   kept in one place per layer (`UiText.cs`, `AppMessages.cs`, `*Texts.cs`). Replies to the owner in Vietnamese
   unless the owner writes in another language.
3. **No invented legal or standard data.** Accounting, tax, legal and reference data (account lists, tax rates,
   administrative units, banks, algorithms such as tax-code checksums) come only from sources the owner supplies or
   confirms. Where a decision is needed, write `// DECISION NEEDED:` in the code, ask the owner, and record the
   answer as an ADR.
4. **Packages.** Central Package Management (`Directory.Packages.props`). Ask before adding any package outside the
   approved list in the brief. No MediatR, no AutoMapper, no commercial UI libraries.
5. **Architecture.** Permissions are checked in the Application layer, not only by hiding buttons. UI never
   references Infrastructure. Each tab has its own DI scope. Schema changes go through EF migrations of the right
   context (master or dataset); never edit an applied migration.
6. **Secrets.** Never commit or print passwords, connection strings or real company data. `login.json`,
   `appsettings.Development.json` and similar files stay git-ignored. Read `SLINEBOOK_TEST_PG` from the Windows
   User environment; mask `Password=` in any output.
7. **Quality gate.** Before a commit: `dotnet build SlineBook.sln -c Release -warnaserror` is clean. When the
   owner asks to commit, ask whether to run the tests (`dotnet test --solution SlineBook.sln`; integration tests
   need `SLINEBOOK_TEST_PG`) or to skip them, and follow that choice; it is final, so do not re-ask or override it.
   If tests are run, they must be green before committing. Business rules required by the brief get tests.
8. **Git.** Phase work is committed and pushed directly to `main` (ADR-009). Commit messages describe the change;
   never commit generated build output (`bin/`, `obj/`, `artifacts/`, `TestResults/`).
9. **Documentation.** Record non-obvious choices as ADRs in DECISIONS.md, keep ARCHITECTURE.md and README.md in
   step with the code, and add new global rules to this section.
10. **No automatic regression tests** (added 2026-12-06). Do not run regression tests (`dotnet test` or any test
    suite) on your own after a code change. Run them only when the owner specifically asks for it.
11. **Number and date formats** (added 2026-12-06). Everywhere in the UI, in screens, grids, reports, exports and
    messages, as well as in input fields:
    - Numbers use the Vietnamese format: `.` groups thousands and `,` is the decimal separator (`1.039.309`,
      `1.039.309,25`).
    - Number inputs format as the user types (the thousands separators appear while typing and the caret stays
      put); the value is parsed back with the same culture (vi-VN), never with the machine's current culture.
    - Dates are always `dd/MM/yyyy`; date inputs accept and show that format only.
    Use the shared helpers (`SbFormat` and its number/date input components) instead of ad hoc `ToString` formats.
    Existing screens that do not follow this yet are fixed when touched.
12. **Keyword search** (added 2026-12-06, owner decision). Search is case-insensitive, diacritic-insensitive and
    matches parts of words ("da nang", "ĐÀ NẴNG" and "Đà Nẵng" give the same rows). Implementation:
    - Normalize with `SlineBook.Domain.Common.SearchText.Normalize` (lower case, Vietnamese diacritics removed,
      `đ` becomes `d`) and split the query with `SearchText.Terms`. Never write another normalizer.
    - Entities searched in SQL (partners, and any list that may grow large) store a derived `search_text` column
      built from their searchable fields (code, name, short name, tax code, phone…) and refreshed whenever one of
      those fields changes. A query keeps rows where **every term** is contained in `search_text`. Do not search the
      raw columns with `ILIKE`, `lower()` or collations.
    - Small lists held in memory (accounts, banks, modules) are filtered in C# with the same `Normalize`/`Terms`.
    - Code and number fields keep a separate exact-match rule where needed (e.g. an account number typed as digits
      matches by prefix); unique codes use a normalized column (`code_normalized`).
    - No `pg_trgm`, `citext` or custom collation for now; adding any of them needs the owner's approval (ADR).
    Column types stay `varchar(n)`; search behaviour never depends on the database collation.
13. **Add and edit in a modal dialog** (added 2026-12-07, owner decision). Creating or editing a record (voucher,
    partner, catalog item, account, ...) always happens in a modal dialog (`SbDialog`) opened over the list that
    shows the records. Never open a form as a new tab on the tab bar. A form reused in both ways takes
    `IsDialog` / `OnClose` parameters (see `PartnerForm`, `VoucherForm`, `CashBankVoucherForm`); the list reloads
    when the dialog closes. Shell actions that create a record (quick-create menu) open the list and ask it to show
    the dialog (`NewRecordBroker`). Tabs are for lists, reports and workspaces only.

<!-- Add new global rules above this line, numbered, with the date they were added. -->
