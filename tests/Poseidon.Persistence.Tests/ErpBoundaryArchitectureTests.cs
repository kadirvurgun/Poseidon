using Microsoft.EntityFrameworkCore;
using Xunit;
namespace Poseidon.Persistence.Tests;

public sealed class ErpBoundaryArchitectureTests
{
    [Fact]
    public void Actual_relational_model_has_invoices_and_payments_but_no_ledger_journal_or_payroll_tables() {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=synthetic_contract_model;Username=synthetic").Options;
        using var db = new PoseidonDbContext(options, Guid.NewGuid(), new ActorContext("synthetic-contract-model", "User", "synthetic-contract-model"));
        // NP-12 and NP-13 (user decision 15.12.2026, docs/analysis/nozzle-parity-plan-20261215.md): purchasing, budgets, purchase and sales invoices and
        // payment records are in scope. A general ledger, journal entries, a chart of accounts and payroll are not: POSEIDON is no legal ledger (NP-14 owns payroll).
        var forbidden = new[] { "PAYROLL", "GENERALLEDGER", "FINANCELEDGER", "FINANCIALLEDGER", "LEDGERACCOUNT", "LEDGERENTR", "JOURNALENTR", "JOURNALLINE",
            "CHARTOFACCOUNT", "ACCOUNTINGENTR", "ACCOUNTINGPERIOD", "TRIALBALANCE", "CHARTERPARTY" };
        var tables = db.Model.GetEntityTypes().Select(t => t.GetTableName()).Where(t => t != null).Select(t => t!.Replace("_", "", StringComparison.Ordinal).ToUpperInvariant()).Distinct().ToArray();
        Assert.NotEmpty(tables);
        Assert.DoesNotContain(tables, table => forbidden.Any(prefix => table.StartsWith(prefix, StringComparison.Ordinal)));
        Assert.Contains("INVOICES", tables); Assert.Contains("PAYMENTS", tables); Assert.Contains("BUDGETS", tables);
        // The finance tables live in their own schema and none of them is an account or journal of a ledger.
        var finance = db.Model.GetEntityTypes().Where(t => t.GetSchema() == "finance").Select(t => t.GetTableName()!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["BudgetLines", "Budgets", "FinanceEvents", "FinanceSettingSets", "InvoiceLines", "Invoices", "Payments", "SupplierPortalLinks", "SupplierPortalSubmissions"], finance);
        Assert.Empty(db.ChangeTracker.Entries());
        // Model metadata only; never connects, creates or modifies a database.
        // This catches canonical aliases; independent semantic schema review remains required.
    }
}
