namespace dv_check.Finance;

public enum TransactionType
{
    Income,
    Expense
}

public static class FinanceCategories
{
    private static readonly IReadOnlyDictionary<TransactionType, string[]> Values =
        new Dictionary<TransactionType, string[]>
        {
            [TransactionType.Income] = ["Salary", "Freelance", "Investment", "Gift", "Other"],
            [TransactionType.Expense] =
            [
                "Housing",
                "Food",
                "Transport",
                "Utilities",
                "Health",
                "Shopping",
                "Entertainment",
                "Education",
                "Other"
            ]
        };

    public static IReadOnlyList<string> For(TransactionType type) =>
        Values.TryGetValue(type, out var categories) ? categories : [];

    public static bool Contains(TransactionType type, string category) =>
        For(type).Contains(category, StringComparer.Ordinal);
}
