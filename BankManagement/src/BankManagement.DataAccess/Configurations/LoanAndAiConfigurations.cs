using BankManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BankManagement.DataAccess.Configurations;

public class LoanTypeConfiguration : IEntityTypeConfiguration<LoanType>
{
    public void Configure(EntityTypeBuilder<LoanType> builder)
    {
        builder.ToTable("loan_types");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Name).HasMaxLength(60).IsRequired();
        builder.Property(l => l.MinAmount).HasPrecision(18, 2);
        builder.Property(l => l.MaxAmount).HasPrecision(18, 2);
        builder.Property(l => l.MinTermMonths).HasConversion<short>();
        builder.Property(l => l.MaxTermMonths).HasConversion<short>();
        builder.Property(l => l.MonthlyInterestRate).HasPrecision(6, 3);
        builder.HasIndex(l => l.Name).IsUnique();
    }
}

public class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public void Configure(EntityTypeBuilder<Loan> builder)
    {
        builder.ToTable("loans");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.LoanNo)
               .HasMaxLength(12)
               .HasDefaultValueSql("('L' || nextval('bank.loan_no_seq')::text)")
               .ValueGeneratedOnAdd();
        builder.HasIndex(l => l.LoanNo).IsUnique();

        builder.Property(l => l.PrincipalAmount).HasPrecision(18, 2);
        builder.Property(l => l.MonthlyInterestRate).HasPrecision(6, 3);
        builder.Property(l => l.TermMonths).HasConversion<short>();
        builder.Property(l => l.MonthlyPayment).HasPrecision(18, 2);
        builder.Property(l => l.TotalRepayment).HasPrecision(18, 2);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(l => l.RejectionReason).HasMaxLength(250);

        builder.Property<uint>("Version").IsRowVersion().HasColumnName("xmin").HasColumnType("xid");

        builder.HasOne(l => l.Customer)
               .WithMany(c => c.Loans)
               .HasForeignKey(l => l.CustomerId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.LoanType)
               .WithMany()
               .HasForeignKey(l => l.LoanTypeId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.DisbursementAccount)
               .WithMany()
               .HasForeignKey(l => l.DisbursementAccountId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.CreatedBy)
               .WithMany()
               .HasForeignKey(l => l.CreatedByUserId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.DecidedBy)
               .WithMany()
               .HasForeignKey(l => l.DecidedByUserId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(l => l.Installments)
               .WithOne(i => i.Loan)
               .HasForeignKey(i => i.LoanId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(l => l.RiskAssessments)
               .WithOne(r => r.Loan)
               .HasForeignKey(r => r.LoanId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LoanInstallmentConfiguration : IEntityTypeConfiguration<LoanInstallment>
{
    public void Configure(EntityTypeBuilder<LoanInstallment> builder)
    {
        builder.ToTable("loan_installments");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.InstallmentNo).HasConversion<short>();
        builder.Property(i => i.PrincipalPart).HasPrecision(18, 2);
        builder.Property(i => i.InterestPart).HasPrecision(18, 2);
        builder.Property(i => i.TotalAmount).HasPrecision(18, 2);
        builder.HasIndex(i => new { i.LoanId, i.InstallmentNo }).IsUnique();

        // Aynı taksidin eşzamanlı iki kez ödenmesini engeller.
        builder.Property<uint>("Version").IsRowVersion().HasColumnName("xmin").HasColumnType("xid");

        builder.HasOne(i => i.PaymentTransaction)
               .WithMany()
               .HasForeignKey(i => i.PaymentTransactionId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => i.PaymentTransactionId).IsUnique();
    }
}

public class LoanRiskAssessmentConfiguration : IEntityTypeConfiguration<LoanRiskAssessment>
{
    public void Configure(EntityTypeBuilder<LoanRiskAssessment> builder)
    {
        builder.ToTable("loan_risk_assessments");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.RiskScore).HasPrecision(5, 2);
        builder.Property(r => r.RiskLevel).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Recommendation).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.ModelName).HasMaxLength(100).IsRequired();
        builder.Property(r => r.InputSnapshot).HasColumnType("jsonb");

        builder.HasOne(r => r.RequestedBy)
               .WithMany()
               .HasForeignKey(r => r.RequestedByUserId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class AiConversationConfiguration : IEntityTypeConfiguration<AiConversation>
{
    public void Configure(EntityTypeBuilder<AiConversation> builder)
    {
        builder.ToTable("ai_conversations");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Title).HasMaxLength(150).IsRequired();

        builder.HasOne(c => c.User)
               .WithMany()
               .HasForeignKey(c => c.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(c => c.Messages)
               .WithOne(m => m.Conversation)
               .HasForeignKey(m => m.ConversationId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

public class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("ai_messages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(10);
        builder.Property(m => m.Content).IsRequired();
    }
}
