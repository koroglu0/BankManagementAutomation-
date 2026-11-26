namespace BankManagement.Entities.Enums;

// Not: Tüm enum'lar veritabanında aynı adla metin (varchar) olarak saklanır.
// Üye adları SQL şemasındaki CHECK kısıtlarıyla birebir aynıdır; yeniden adlandırmayın.

// ---------- Müşteri ----------
public enum CustomerType { Individual, Corporate }

public enum CustomerStatus { Active, Passive, Blocked }

// ---------- Hesap ve işlem ----------
public enum AccountStatus { Active, Frozen, Closed }

public enum TransactionType
{
    Deposit,
    Withdrawal,
    Transfer,
    LoanDisbursement,
    LoanPayment,
    Interest,
    Reversal
}

public enum TransactionChannel { Branch, Atm, Online, System }

public enum TransactionStatus { Completed, Reversed }

/// <summary>Debit = hesaptan çıkış, Credit = hesaba giriş.</summary>
public enum MovementDirection { Debit, Credit }

// ---------- Kart ----------
public enum CardStatus { Active, Blocked, Expired, Cancelled }

// ---------- Kredi ----------
public enum LoanStatus { Pending, Rejected, Active, Closed }

// ---------- Yapay zeka ----------
public enum AiMessageRole { User, Assistant }

public enum RiskLevel { Low, Medium, High }

public enum AiRecommendation { Approve, Review, Reject }

// ---------- Denetim ----------
public enum AuditAction
{
    Login,
    LoginFailed,
    Logout,
    Create,
    Update,
    Delete,
    Approve,
    Reject,
    Export,
    AiQuery
}
