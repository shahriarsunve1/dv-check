namespace dv_check.Finance;

public sealed record FinanceSettings(string Currency);

public sealed record ConfiguredFinanceAccount(string Username, string PasswordHash);
