using dv_check.Contracts;
using dv_check.Data;
using dv_check.Finance;
using dv_check.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace dv_check.Tests;

public sealed class FinanceServiceTests
{
    [Fact]
    public async Task MonthlySummaryFiltersTransactionsAndCalculatesBudgetAndCategories()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var database = new FinanceDbContext(options);
        await database.Database.EnsureCreatedAsync();

        database.Transactions.AddRange(
            Transaction(TransactionType.Income, 1200m, "Salary", new DateTimeOffset(2025, 2, 1, 0, 0, 0, TimeSpan.Zero)),
            Transaction(TransactionType.Expense, 125.50m, "Food", new DateTimeOffset(2025, 2, 3, 0, 0, 0, TimeSpan.Zero)),
            Transaction(TransactionType.Expense, 40m, "Food", new DateTimeOffset(2025, 2, 8, 0, 0, 0, TimeSpan.Zero)),
            Transaction(TransactionType.Expense, 300m, "Housing", new DateTimeOffset(2025, 1, 31, 23, 59, 0, TimeSpan.Zero)));
        await database.SaveChangesAsync();

        var service = new FinanceService(database, new FinanceSettings("BDT"));
        await service.SetMonthlyBudgetAsync(
            new DateOnly(2025, 2, 1),
            new SetMonthlyBudgetRequest { Amount = 500m },
            CancellationToken.None);

        var summary = await service.GetSummaryAsync(new DateOnly(2025, 2, 1), CancellationToken.None);

        Assert.Equal("2025-02", summary.Month);
        Assert.Equal("BDT", summary.Currency);
        Assert.Equal(1200m, summary.Income);
        Assert.Equal(165.50m, summary.Expenses);
        Assert.Equal(1034.50m, summary.Net);
        Assert.Equal(500m, summary.Budget);
        Assert.Equal(334.50m, summary.BudgetRemaining);
        var food = Assert.Single(summary.ExpensesByCategory);
        Assert.Equal("Food", food.Category);
        Assert.Equal(165.50m, food.Amount);
    }

    [Fact]
    public async Task SettingBudgetAgainUpdatesTheExistingMonth()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var database = new FinanceDbContext(options);
        await database.Database.EnsureCreatedAsync();
        var service = new FinanceService(database, new FinanceSettings("BDT"));

        await service.SetMonthlyBudgetAsync(
            new DateOnly(2025, 4, 1),
            new SetMonthlyBudgetRequest { Amount = 700m },
            CancellationToken.None);
        var updated = await service.SetMonthlyBudgetAsync(
            new DateOnly(2025, 4, 1),
            new SetMonthlyBudgetRequest { Amount = 850m },
            CancellationToken.None);

        Assert.Equal(850m, updated.Amount);
        Assert.Equal(1, await database.MonthlyBudgets.CountAsync());
    }

    private static FinanceTransactionEntity Transaction(
        TransactionType type,
        decimal amount,
        string category,
        DateTimeOffset occurredAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = type,
            Amount = amount,
            Category = category,
            OccurredAt = occurredAt,
            CreatedAt = occurredAt
        };
}
