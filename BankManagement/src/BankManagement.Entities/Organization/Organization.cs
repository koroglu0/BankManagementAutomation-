using BankManagement.Entities.Enums;

namespace BankManagement.Entities;

public class Branch : AuditableEntity
{
    public string BranchCode { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string City { get; set; } = null!;
    public string? District { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Şubenin çalışanları (aggregation).</summary>
    public ICollection<Employee> Employees { get; set; } = new List<Employee>();

    public override string ToString() => $"{BranchCode} - {Name}";
}

public class Role : BaseEntity
{
    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    public override string ToString() => Name;
}

public class Employee : AuditableEntity
{
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    public string NationalId { get; set; } = null!;
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string? Phone { get; set; }
    public string Title { get; set; } = null!;
    public DateOnly HireDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public bool IsActive { get; set; } = true;

    /// <summary>Giriş hesabı (0..1).</summary>
    public User? User { get; set; }

    public string FullName => $"{FirstName} {LastName}";

    public override string ToString() => FullName;
}

public class User : AuditableEntity
{
    public long EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public long RoleId { get; set; }
    public Role Role { get; set; } = null!;

    public string Username { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? LastLoginAt { get; set; }

    public bool IsLocked => LockedUntil.HasValue && LockedUntil.Value > DateTime.UtcNow;

    /// <summary>Hatalı girişi sayar; eşik aşılınca hesabı belirtilen süre kilitler.</summary>
    public void RegisterFailedLogin(int maxAttempts, TimeSpan lockFor)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= maxAttempts)
        {
            LockedUntil = DateTime.UtcNow.Add(lockFor);
            FailedLoginCount = 0;
        }
    }

    public void RegisterSuccessfulLogin()
    {
        FailedLoginCount = 0;
        LockedUntil = null;
        LastLoginAt = DateTime.UtcNow;
    }

    public bool IsInRole(string roleName) =>
        Role is not null && string.Equals(Role.Name, roleName, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Username;
}

public class AuditLog : BaseEntity
{
    public long? UserId { get; set; }
    public User? User { get; set; }

    public AuditAction Action { get; set; }
    public string? EntityName { get; set; }
    public string? EntityId { get; set; }

    /// <summary>JSON (jsonb).</summary>
    public string? OldValues { get; set; }

    /// <summary>JSON (jsonb).</summary>
    public string? NewValues { get; set; }

    public string? MachineName { get; set; }
}
