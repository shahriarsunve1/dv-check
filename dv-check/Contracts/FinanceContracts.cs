using System.ComponentModel.DataAnnotations;
using dv_check.Finance;

namespace dv_check.Contracts;

/// <summary>Credentials for the single configured finance account.</summary>
public sealed record LoginRequest
{
    [Required, StringLength(100)]
    public required string Username { get; init; }

    [Required, StringLength(200)]
    public required string Password { get; init; }
}

/// <summary>Confirms the authenticated account.</summary>
public sealed record AuthenticationResponse(string Username);

/// <summary>Provides a request token for antiforgery-protected API calls.</summary>
public sealed record AntiforgeryTokenResponse(string Token);

/// <summary>Payload for creating a finance transaction.</summary>
public sealed record CreateTransactionRequest : IValidatableObject
{
    [Required]
    public required TransactionType Type { get; init; }

    [Range(typeof(decimal), "0.01", "1000000000")]
    public decimal Amount { get; init; }

    [Required, StringLength(40)]
    public required string Category { get; init; }

    [StringLength(200)]
    public string? Note { get; init; }

    [Required]
    public DateTimeOffset OccurredAt { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Amount != decimal.Round(Amount, 2))
        {
            yield return new ValidationResult("Amount must have at most two decimal places.", [nameof(Amount)]);
        }

        if (!FinanceCategories.Contains(Type, Category))
        {
            yield return new ValidationResult("Choose a category valid for this transaction type.", [nameof(Category)]);
        }

        if (OccurredAt == default)
        {
            yield return new ValidationResult("A transaction date is required.", [nameof(OccurredAt)]);
        }
    }
}

/// <summary>Payload for replacing a finance transaction.</summary>
public sealed record UpdateTransactionRequest : IValidatableObject
{
    [Required]
    public required TransactionType Type { get; init; }

    [Range(typeof(decimal), "0.01", "1000000000")]
    public decimal Amount { get; init; }

    [Required, StringLength(40)]
    public required string Category { get; init; }

    [StringLength(200)]
    public string? Note { get; init; }

    [Required]
    public DateTimeOffset OccurredAt { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Amount != decimal.Round(Amount, 2))
        {
            yield return new ValidationResult("Amount must have at most two decimal places.", [nameof(Amount)]);
        }

        if (!FinanceCategories.Contains(Type, Category))
        {
            yield return new ValidationResult("Choose a category valid for this transaction type.", [nameof(Category)]);
        }

        if (OccurredAt == default)
        {
            yield return new ValidationResult("A transaction date is required.", [nameof(OccurredAt)]);
        }
    }
}

/// <summary>Transaction returned by the finance API.</summary>
public sealed record TransactionResponse(
    Guid Id,
    TransactionType Type,
    decimal Amount,
    string Category,
    string? Note,
    DateTimeOffset OccurredAt);

/// <summary>Payload for setting a monthly spending budget.</summary>
public sealed record SetMonthlyBudgetRequest : IValidatableObject
{
    [Range(typeof(decimal), "0.01", "1000000000")]
    public decimal Amount { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Amount != decimal.Round(Amount, 2))
        {
            yield return new ValidationResult("Budget must have at most two decimal places.", [nameof(Amount)]);
        }
    }
}

/// <summary>Monthly spending budget returned by the finance API.</summary>
public sealed record MonthlyBudgetResponse(string Month, decimal Amount, string Currency);

/// <summary>Expenses grouped by category for one month.</summary>
public sealed record CategoryExpenseResponse(string Category, decimal Amount);

/// <summary>Income, spending, and budget totals for one month.</summary>
public sealed record FinanceSummaryResponse(
    string Month,
    string Currency,
    decimal Income,
    decimal Expenses,
    decimal Net,
    decimal? Budget,
    decimal? BudgetRemaining,
    IReadOnlyList<CategoryExpenseResponse> ExpensesByCategory);

/// <summary>Transaction category available for a transaction type.</summary>
public sealed record CategoryOptionResponse(TransactionType Type, string Name);
