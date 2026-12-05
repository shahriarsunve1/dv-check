using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace dv_check.Data;

public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options) : DbContext(options)
{
    private static readonly ValueConverter<DateTimeOffset, long> UtcMillisecondsConverter = new(
        value => value.ToUniversalTime().ToUnixTimeMilliseconds(),
        value => DateTimeOffset.FromUnixTimeMilliseconds(value));

    public DbSet<FinanceTransactionEntity> Transactions => Set<FinanceTransactionEntity>();

    public DbSet<MonthlyBudgetEntity> MonthlyBudgets => Set<MonthlyBudgetEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FinanceTransactionEntity>(entity =>
        {
            entity.HasKey(transaction => transaction.Id);
            entity.Property(transaction => transaction.Type).HasConversion<string>().HasMaxLength(16);
            entity.Property(transaction => transaction.Amount).HasPrecision(18, 2);
            entity.Property(transaction => transaction.Category).HasMaxLength(40).IsRequired();
            entity.Property(transaction => transaction.Note).HasMaxLength(200);
            entity.Property(transaction => transaction.OccurredAt).HasConversion(UtcMillisecondsConverter);
            entity.Property(transaction => transaction.CreatedAt).HasConversion(UtcMillisecondsConverter);
            entity.HasIndex(transaction => transaction.OccurredAt);
        });

        modelBuilder.Entity<MonthlyBudgetEntity>(entity =>
        {
            entity.HasKey(budget => budget.Month);
            entity.Property(budget => budget.Month).HasMaxLength(7);
            entity.Property(budget => budget.Amount).HasPrecision(18, 2);
            entity.Property(budget => budget.UpdatedAt).HasConversion(UtcMillisecondsConverter);
        });
    }
}
