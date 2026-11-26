using BankManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BankManagement.DataAccess.Configurations;

public class CurrencyConfiguration : IEntityTypeConfiguration<Currency>
{
    public void Configure(EntityTypeBuilder<Currency> builder)
    {
        builder.ToTable("currencies");
        builder.HasKey(c => c.Code);
        builder.Property(c => c.Code).HasMaxLength(3).IsFixedLength();
        builder.Property(c => c.Name).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Symbol).HasMaxLength(5).IsRequired();
    }
}

/// <summary>Hesap kalıtımı: Table-Per-Hierarchy, ayırıcı sütun account_type.</summary>
public class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public const string Discriminator = "AccountType";

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");
        builder.HasKey(a => a.Id);

        builder.HasDiscriminator<string>(Discriminator)
               .HasValue<CheckingAccount>("Checking")
               .HasValue<SavingsAccount>("Savings");
        builder.Property<string>(Discriminator).HasColumnName("account_type").HasMaxLength(10);

        builder.Property(a => a.AccountNo).HasMaxLength(16).IsFixedLength().IsRequired();
        builder.Property(a => a.Iban).HasMaxLength(26).IsFixedLength().IsRequired();
        builder.Property(a => a.CurrencyCode).HasMaxLength(3).IsFixedLength();
        builder.Property(a => a.Balance).HasPrecision(18, 2);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(a => a.AccountNo).IsUnique();
        builder.HasIndex(a => a.Iban).IsUnique();

        // PostgreSQL sistem sütunu xmin ile iyimser eşzamanlılık kontrolü.
        builder.Property<uint>("Version").IsRowVersion().HasColumnName("xmin").HasColumnType("xid");

        builder.HasOne(a => a.Customer)
               .WithMany(c => c.Accounts)
               .HasForeignKey(a => a.CustomerId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Branch)
               .WithMany()
               .HasForeignKey(a => a.BranchId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Currency)
               .WithMany()
               .HasForeignKey(a => a.CurrencyCode)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.OpenedBy)
               .WithMany()
               .HasForeignKey(a => a.OpenedByUserId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CheckingAccountConfiguration : IEntityTypeConfiguration<CheckingAccount>
{
    public void Configure(EntityTypeBuilder<CheckingAccount> builder)
    {
        builder.Property(a => a.OverdraftLimit).HasPrecision(18, 2).HasDefaultValue(0m);
    }
}

public class SavingsAccountConfiguration : IEntityTypeConfiguration<SavingsAccount>
{
    public void Configure(EntityTypeBuilder<SavingsAccount> builder)
    {
        builder.Property(a => a.InterestRate).HasPrecision(6, 3);
    }
}

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("transactions");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.ReferenceNo)
               .HasMaxLength(20)
               .HasDefaultValueSql("('TX' || to_char(now(), 'YYYYMMDD') || lpad(nextval('bank.transaction_ref_seq')::text, 8, '0'))")
               .ValueGeneratedOnAdd();
        builder.HasIndex(t => t.ReferenceNo).IsUnique();

        builder.Property(t => t.TransactionType).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Amount).HasPrecision(18, 2);
        builder.Property(t => t.CurrencyCode).HasMaxLength(3).IsFixedLength();
        builder.Property(t => t.Description).HasMaxLength(250);
        builder.Property(t => t.Channel).HasConversion<string>().HasMaxLength(10);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(10);

        builder.HasOne<Currency>()
               .WithMany()
               .HasForeignKey(t => t.CurrencyCode)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.ReversalOf)
               .WithMany()
               .HasForeignKey(t => t.ReversalOfTransactionId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => t.ReversalOfTransactionId).IsUnique();

        builder.HasOne(t => t.PerformedBy)
               .WithMany()
               .HasForeignKey(t => t.PerformedByUserId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Movements)
               .WithOne(m => m.Transaction)
               .HasForeignKey(m => m.TransactionId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AccountMovementConfiguration : IEntityTypeConfiguration<AccountMovement>
{
    public void Configure(EntityTypeBuilder<AccountMovement> builder)
    {
        builder.ToTable("account_movements");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Direction).HasConversion<string>().HasMaxLength(6);
        builder.Property(m => m.Amount).HasPrecision(18, 2);
        builder.Property(m => m.BalanceAfter).HasPrecision(18, 2);
        builder.HasIndex(m => new { m.TransactionId, m.AccountId }).IsUnique();

        builder.HasOne(m => m.Account)
               .WithMany(a => a.Movements)
               .HasForeignKey(m => m.AccountId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Kart kalıtımı: Table-Per-Hierarchy, ayırıcı sütun card_type.</summary>
public class CardConfiguration : IEntityTypeConfiguration<Card>
{
    public const string Discriminator = "CardType";

    public void Configure(EntityTypeBuilder<Card> builder)
    {
        builder.ToTable("cards");
        builder.HasKey(c => c.Id);

        builder.HasDiscriminator<string>(Discriminator)
               .HasValue<DebitCard>("Debit")
               .HasValue<CreditCard>("Credit");
        builder.Property<string>(Discriminator).HasColumnName("card_type").HasMaxLength(6);

        builder.Property(c => c.CardNo).HasMaxLength(16).IsFixedLength().IsRequired();
        builder.Property(c => c.HolderName).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(c => c.CardNo).IsUnique();

        builder.HasOne(c => c.Customer)
               .WithMany(cu => cu.Cards)
               .HasForeignKey(c => c.CustomerId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class DebitCardConfiguration : IEntityTypeConfiguration<DebitCard>
{
    public void Configure(EntityTypeBuilder<DebitCard> builder)
    {
        builder.Property(c => c.DailyLimit).HasPrecision(18, 2);
        builder.HasOne(c => c.Account)
               .WithMany()
               .HasForeignKey(c => c.AccountId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CreditCardConfiguration : IEntityTypeConfiguration<CreditCard>
{
    public void Configure(EntityTypeBuilder<CreditCard> builder)
    {
        builder.Property(c => c.CreditLimit).HasPrecision(18, 2);
        builder.Property(c => c.CurrentDebt).HasPrecision(18, 2);
    }
}
