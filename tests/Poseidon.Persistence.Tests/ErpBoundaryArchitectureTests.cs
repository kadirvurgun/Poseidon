using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Poseidon.Persistence.Tests;

public sealed class ErpBoundaryArchitectureTests
{
    [Fact]
    public void Actual_relational_model_has_invoices_payments_and_payroll_statements_but_no_ledger_journal_tax_or_social_security_tables() {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=synthetic_contract_model;Username=synthetic").Options;
        using var db = new PoseidonDbContext(options, Guid.NewGuid(), new ActorContext("synthetic-contract-model", "User", "synthetic-contract-model"));
        // NP-12, NP-13 and NP-14 (user decision 15.12.2026, docs/analysis/nozzle-parity-plan-20261215.md: "Bordro ve ekip masrafı" -> NP-14, payroll put in
        // scope by the user): purchasing, budgets, invoices, payment records, wage scales, monthly payroll statements (MLC Std A2.2.2), crew expense claims and
        // allotments are in scope. A general ledger, journal entries, a chart of accounts, a payroll ledger and tax or social security computation are not:
        // POSEIDON is no legal ledger and calculates no statutory deduction.
        var forbidden = new[] { "GENERALLEDGER", "FINANCELEDGER", "FINANCIALLEDGER", "LEDGERACCOUNT", "LEDGERENTR", "JOURNALENTR", "JOURNALLINE", "PAYROLLLEDGER", "PAYROLLJOURNAL",
            "CHARTOFACCOUNT", "ACCOUNTINGENTR", "ACCOUNTINGPERIOD", "TRIALBALANCE", "TAXRATE", "TAXBRACKET", "TAXCALC", "WITHHOLDING", "SOCIALSECURITY", "PAYROLLTAX", "CHARTERPARTY" };
        var tables = db.Model.GetEntityTypes().Select(t => t.GetTableName()).Where(t => t != null).Select(t => t!.Replace("_", "", StringComparison.Ordinal).ToUpperInvariant()).Distinct().ToArray();
        Assert.NotEmpty(tables);
        Assert.DoesNotContain(tables, table => forbidden.Any(prefix => table.StartsWith(prefix, StringComparison.Ordinal)));
        Assert.Contains("INVOICES", tables); Assert.Contains("PAYMENTS", tables); Assert.Contains("BUDGETS", tables);
        // The finance tables live in their own schema and none of them is an account or journal of a ledger.
        var finance = db.Model.GetEntityTypes().Where(t => t.GetSchema() == "finance").Select(t => t.GetTableName()!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["BudgetLines", "Budgets", "FinanceEvents", "FinanceSettingSets", "InvoiceLines", "Invoices", "Payments", "SupplierPortalLinks", "SupplierPortalSubmissions"], finance);
        // The payroll tables live in their own schema: scales, statements and their lines, claims, allotments and their history; no ledger or tax table.
        var payroll = db.Model.GetEntityTypes().Where(t => t.GetSchema() == "payroll").Select(t => t.GetTableName()!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["Allotments", "ExpenseClaims", "PayrollEvents", "PayrollStatementLines", "PayrollStatements", "WageScaleLines", "WageScales"], payroll);
        Assert.Empty(db.ChangeTracker.Entries());
        // Model metadata only; never connects, creates or modifies a database.
        // This catches canonical aliases; independent semantic schema review remains required.
    }
}
