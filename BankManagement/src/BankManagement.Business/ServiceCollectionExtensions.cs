using BankManagement.Business.Ai;
using BankManagement.Business.Calculators;
using BankManagement.Business.Security;
using BankManagement.Business.Services;
using BankManagement.Business.Validation;
using BankManagement.DataAccess;
using BankManagement.DataAccess.Context;
using BankManagement.Entities;
using BankManagement.Entities.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace BankManagement.Business;

/// <summary>
/// Backend katmanlarını DI kapsayıcısına kaydeder. WinForms tarafında her form için
/// <c>IServiceScopeFactory.CreateScope()</c> ile bir kapsam açılması önerilir:
/// böylece her form kendi DbContext / UnitOfWork örneğiyle çalışır.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBankManagement(this IServiceCollection services, string connectionString,
                                                       AiSettings? aiSettings = null)
    {
        // ---------- Veri erişim ----------
        services.AddSingleton<ICurrentUserAccessor, SessionCurrentUserAccessor>();
        services.AddDbContext<BankDbContext>(options => BankDbContext.ConfigureOptions(options, connectionString));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // ---------- Güvenlik / doğrulama / hesaplama ----------
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IValidator<Customer>, CustomerValidator>();
        services.AddSingleton<IValidator<Branch>, BranchValidator>();
        services.AddSingleton<IValidator<Employee>, EmployeeValidator>();
        services.AddSingleton<IValidator<LoanType>, LoanTypeValidator>();
        services.AddSingleton<IInstallmentCalculator, AnnuityInstallmentCalculator>();

        // ---------- Servisler ----------
        services.AddScoped<AuditService>();
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<BranchService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<LoanTypeService>();
        services.AddScoped<AccountService>();
        services.AddScoped<CardService>();
        services.AddScoped<TransactionService>();
        services.AddScoped<LoanService>();
        services.AddScoped<ReportService>();

        // ---------- Yapay zeka ----------
        if (aiSettings is not null)
        {
            services.AddSingleton(aiSettings);
            services.AddSingleton<IAiClient>(_ => AiClientFactory.Create(aiSettings));
            services.AddSingleton<ILoanRiskScorer>(sp =>
                new LlmLoanRiskScorer(sp.GetRequiredService<IAiClient>(), new RuleBasedLoanRiskScorer()));
            services.AddScoped<AiAssistantService>();
        }
        else
        {
            // Yapay zeka yapılandırılmamışsa kural tabanlı puanlayıcı kullanılır; asistan devre dışıdır.
            services.AddSingleton<ILoanRiskScorer, RuleBasedLoanRiskScorer>();
        }

        return services;
    }
}
