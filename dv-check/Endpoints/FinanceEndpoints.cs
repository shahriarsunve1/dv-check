using System.Globalization;
using dv_check.Contracts;
using dv_check.Finance;
using dv_check.Security;
using dv_check.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace dv_check.Endpoints;

public static class FinanceEndpoints
{
    public static IEndpointRouteBuilder MapFinanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/finance")
            .WithTags("Finance")
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapGet("/categories", (IFinanceService service, CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return TypedResults.Ok(service.GetCategories());
            })
            .WithName("GetFinanceCategories")
            .WithSummary("List available income and expense categories");

        group.MapGet("/transactions", async Task<Results<Ok<IReadOnlyList<TransactionResponse>>, ValidationProblem>> (
                string? month,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryParseMonth(month, out var monthStart))
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["month"] = ["Use the yyyy-MM format."]
                    });
                }

                var transactions = await service.GetTransactionsAsync(monthStart, cancellationToken);
                return TypedResults.Ok(transactions);
            })
            .WithName("GetFinanceTransactions")
            .WithSummary("List transactions for a month")
            .WithDescription("Returns the signed-in user's transactions, ordered by date, for the selected month.")
            .Produces<IReadOnlyList<TransactionResponse>>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/transactions/{id:guid}", async Task<Results<Ok<TransactionResponse>, NotFound>> (
                Guid id,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                var transaction = await service.GetTransactionAsync(id, cancellationToken);
                return transaction is null
                    ? TypedResults.NotFound()
                    : TypedResults.Ok(transaction);
            })
            .WithName("GetFinanceTransaction")
            .WithSummary("Get one transaction")
            .Produces<TransactionResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost("/transactions", async (
                CreateTransactionRequest request,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                var transaction = await service.CreateTransactionAsync(request, cancellationToken);
                return TypedResults.Created($"/api/finance/transactions/{transaction.Id}", transaction);
            })
            .WithName("CreateFinanceTransaction")
            .WithSummary("Record income or an expense")
            .Produces<TransactionResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/transactions/{id:guid}", async Task<Results<Ok<TransactionResponse>, NotFound>> (
                Guid id,
                UpdateTransactionRequest request,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                var transaction = await service.UpdateTransactionAsync(id, request, cancellationToken);
                return transaction is null
                    ? TypedResults.NotFound()
                    : TypedResults.Ok(transaction);
            })
            .WithName("UpdateFinanceTransaction")
            .WithSummary("Update a transaction")
            .Produces<TransactionResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/transactions/{id:guid}", async Task<Results<NoContent, NotFound>> (
                Guid id,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                var deleted = await service.DeleteTransactionAsync(id, cancellationToken);
                return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
            })
            .WithName("DeleteFinanceTransaction")
            .WithSummary("Delete a transaction")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/summary", async Task<Results<Ok<FinanceSummaryResponse>, ValidationProblem>> (
                string? month,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryParseMonth(month, out var monthStart))
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["month"] = ["Use the yyyy-MM format."]
                    });
                }

                var summary = await service.GetSummaryAsync(monthStart, cancellationToken);
                return TypedResults.Ok(summary);
            })
            .WithName("GetFinanceSummary")
            .WithSummary("Get monthly totals and spending by category")
            .Produces<FinanceSummaryResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPut("/budgets/{month}", async Task<Results<Ok<MonthlyBudgetResponse>, ValidationProblem>> (
                string month,
                SetMonthlyBudgetRequest request,
                IFinanceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryParseMonth(month, out var monthStart))
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["month"] = ["Use the yyyy-MM format."]
                    });
                }

                var budget = await service.SetMonthlyBudgetAsync(monthStart, request, cancellationToken);
                return TypedResults.Ok(budget);
            })
            .WithName("SetMonthlyBudget")
            .WithSummary("Set the spending budget for a month")
            .Produces<MonthlyBudgetResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        return endpoints;
    }

    private static bool TryParseMonth(string? value, out DateOnly monthStart)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            monthStart = new DateOnly(today.Year, today.Month, 1);
            return true;
        }

        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            monthStart = new DateOnly(parsed.Year, parsed.Month, 1);
            return true;
        }

        monthStart = default;
        return false;
    }
}
