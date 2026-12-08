using dv_check.Finance;

namespace dv_check.Data;

public sealed class FinanceTransactionEntity
{
    public Guid Id { get; set; }

    public TransactionType Type { get; set; }

    public decimal Amount { get; set; }

    public string Category { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MonthlyBudgetEntity
{
    public string Month { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
