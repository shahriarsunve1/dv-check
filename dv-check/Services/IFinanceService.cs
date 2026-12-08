using dv_check.Contracts;
using dv_check.Finance;

namespace dv_check.Services;

public interface IFinanceService
{
    IReadOnlyList<CategoryOptionResponse> GetCategories();

    Task<IReadOnlyList<TransactionResponse>> GetTransactionsAsync(
        DateOnly month,
        CancellationToken cancellationToken);

    Task<TransactionResponse?> GetTransactionAsync(Guid id, CancellationToken cancellationToken);

    Task<TransactionResponse> CreateTransactionAsync(
        CreateTransactionRequest request,
        CancellationToken cancellationToken);

    Task<TransactionResponse?> UpdateTransactionAsync(
        Guid id,
        UpdateTransactionRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteTransactionAsync(Guid id, CancellationToken cancellationToken);

    Task<FinanceSummaryResponse> GetSummaryAsync(DateOnly month, CancellationToken cancellationToken);

    Task<MonthlyBudgetResponse> SetMonthlyBudgetAsync(
        DateOnly month,
        SetMonthlyBudgetRequest request,
        CancellationToken cancellationToken);
}
