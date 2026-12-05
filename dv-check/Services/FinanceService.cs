using System.Globalization;
using dv_check.Contracts;
using dv_check.Data;
using dv_check.Finance;
using Microsoft.EntityFrameworkCore;

namespace dv_check.Services;

public sealed class FinanceService(FinanceDbContext database, FinanceSettings settings) : IFinanceService
{
    public IReadOnlyList<CategoryOptionResponse> GetCategories() =>
        Enum.GetValues<TransactionType>()
            .SelectMany(type => FinanceCategories.For(type)
                .Select(category => new CategoryOptionResponse(type, category)))
            .ToArray();

    public async Task<IReadOnlyList<TransactionResponse>> GetTransactionsAsync(
        DateOnly month,
        CancellationToken cancellationToken)
    {
        var (start, end) = GetMonthRange(month);
        var transactions = await database.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.OccurredAt >= start && transaction.OccurredAt < end)
            .OrderByDescending(transaction => transaction.OccurredAt)
            .ThenByDescending(transaction => transaction.CreatedAt)
            .ToListAsync(cancellationToken);

        return transactions.Select(ToResponse).ToArray();
    }

    public async Task<TransactionResponse?> GetTransactionAsync(Guid id, CancellationToken cancellationToken)
    {
        var transaction = await database.Transactions
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        return transaction is null ? null : ToResponse(transaction);
    }

    public async Task<TransactionResponse> CreateTransactionAsync(
        CreateTransactionRequest request,
        CancellationToken cancellationToken)
    {
        var transaction = new FinanceTransactionEntity
        {
            Id = Guid.NewGuid(),
            Type = request.Type,
            Amount = request.Amount,
            Category = request.Category,
            Note = NormalizeNote(request.Note),
            OccurredAt = request.OccurredAt.ToUniversalTime(),
            CreatedAt = DateTimeOffset.UtcNow
        };

        database.Transactions.Add(transaction);
        await database.SaveChangesAsync(cancellationToken);
        return ToResponse(transaction);
    }

    public async Task<TransactionResponse?> UpdateTransactionAsync(
        Guid id,
        UpdateTransactionRequest request,
        CancellationToken cancellationToken)
    {
        var transaction = await database.Transactions
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (transaction is null)
        {
            return null;
        }

        transaction.Type = request.Type;
        transaction.Amount = request.Amount;
        transaction.Category = request.Category;
        transaction.Note = NormalizeNote(request.Note);
        transaction.OccurredAt = request.OccurredAt.ToUniversalTime();

        await database.SaveChangesAsync(cancellationToken);
        return ToResponse(transaction);
    }

    public async Task<bool> DeleteTransactionAsync(Guid id, CancellationToken cancellationToken)
    {
        var transaction = await database.Transactions
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (transaction is null)
        {
            return false;
        }

        database.Transactions.Remove(transaction);
        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<FinanceSummaryResponse> GetSummaryAsync(
        DateOnly month,
        CancellationToken cancellationToken)
    {
        var (start, end) = GetMonthRange(month);
        var transactions = await database.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.OccurredAt >= start && transaction.OccurredAt < end)
            .ToListAsync(cancellationToken);

        var income = transactions
            .Where(transaction => transaction.Type == TransactionType.Income)
            .Sum(transaction => transaction.Amount);
        var expenseTransactions = transactions
            .Where(transaction => transaction.Type == TransactionType.Expense)
            .ToArray();
        var expenses = expenseTransactions.Sum(transaction => transaction.Amount);
        var budget = await database.MonthlyBudgets
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Month == FormatMonth(month), cancellationToken);
        var expensesByCategory = expenseTransactions
            .GroupBy(transaction => transaction.Category, StringComparer.Ordinal)
            .Select(group => new CategoryExpenseResponse(group.Key, group.Sum(transaction => transaction.Amount)))
            .OrderByDescending(category => category.Amount)
            .ToArray();

        return new FinanceSummaryResponse(
            FormatMonth(month),
            settings.Currency,
            income,
            expenses,
            income - expenses,
            budget?.Amount,
            budget is null ? null : budget.Amount - expenses,
            expensesByCategory);
    }

    public async Task<MonthlyBudgetResponse> SetMonthlyBudgetAsync(
        DateOnly month,
        SetMonthlyBudgetRequest request,
        CancellationToken cancellationToken)
    {
        var monthKey = FormatMonth(month);
        var budget = await database.MonthlyBudgets
            .SingleOrDefaultAsync(item => item.Month == monthKey, cancellationToken);
        if (budget is null)
        {
            budget = new MonthlyBudgetEntity { Month = monthKey };
            database.MonthlyBudgets.Add(budget);
        }

        budget.Amount = request.Amount;
        budget.UpdatedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
        return new MonthlyBudgetResponse(monthKey, budget.Amount, settings.Currency);
    }

    private static TransactionResponse ToResponse(FinanceTransactionEntity transaction) =>
        new(
            transaction.Id,
            transaction.Type,
            transaction.Amount,
            transaction.Category,
            transaction.Note,
            transaction.OccurredAt);

    private static string? NormalizeNote(string? note)
    {
        var normalized = note?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private static (DateTimeOffset Start, DateTimeOffset End) GetMonthRange(DateOnly month)
    {
        var start = new DateTimeOffset(month.Year, month.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return (start, start.AddMonths(1));
    }

    private static string FormatMonth(DateOnly month) =>
        month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
