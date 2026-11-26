using System.Text.Json;
using System.Text.Json.Serialization;
using BankManagement.Business.Security;
using BankManagement.DataAccess;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;
using BankManagement.Entities.Interfaces;

namespace BankManagement.Business.Services;

/// <summary>
/// Açık denetim kayıtları (giriş, onay, ret, dışa aktarma, AI sorgusu...).
/// Ekle/güncelle/sil kayıtları BankDbContext tarafından otomatik tutulur.
/// </summary>
public class AuditService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };

    private readonly IUnitOfWork _uow;

    public AuditService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public void Log(AuditAction action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
    {
        Write(SessionContext.CurrentUser?.Id, action, entityName, entityId, oldValues, newValues);
    }

    /// <summary>Oturum henüz açılmamışken (ör. hatalı giriş) belirli bir kullanıcı adına kayıt.</summary>
    internal void LogFor(long? userId, AuditAction action, string entityName, string? entityId, object? newValues = null)
    {
        Write(userId, action, entityName, entityId, null, newValues);
    }

    public IReadOnlyList<AuditLog> GetRecent(int count = 500)
    {
        SessionContext.EnsureRole(RoleNames.BranchManager);
        return _uow.Repository<AuditLog>().Query()
                   .OrderByDescending(a => a.CreatedAt)
                   .Take(count)
                   .ToList();
    }

    private void Write(long? userId, AuditAction action, string entityName, string? entityId, object? oldValues, object? newValues)
    {
        _uow.Repository<AuditLog>().Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityName = Truncate(entityName, 60),
            EntityId = Truncate(entityId, 40),
            OldValues = oldValues is null ? null : JsonSerializer.Serialize(oldValues, JsonOptions),
            NewValues = newValues is null ? null : JsonSerializer.Serialize(newValues, JsonOptions),
            MachineName = Truncate(Environment.MachineName, 100),
            CreatedAt = DateTime.UtcNow
        });
        _uow.SaveChanges();
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}

/// <summary>Giriş / çıkış / parola değişikliği.</summary>
public class AuthService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _hasher;
    private readonly AuditService _audit;

    public AuthService(IUnitOfWork uow, IPasswordHasher hasher, AuditService audit)
    {
        _uow = uow;
        _hasher = hasher;
        _audit = audit;
    }

    public User Login(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            throw new AuthenticationException("Kullanıcı adı ve parola zorunludur.");

        var user = _uow.Users.GetByUsername(username);
        if (user is null)
        {
            _audit.LogFor(null, AuditAction.LoginFailed, nameof(User), null, new { Username = username.Trim() });
            throw new AuthenticationException();
        }

        if (user.IsLocked)
            throw new AccountLockedException(user.LockedUntil!.Value);

        if (!_hasher.Verify(password, user.PasswordHash))
        {
            user.RegisterFailedLogin(BankSettings.MaxFailedLoginAttempts, BankSettings.LockoutDuration);
            _uow.SaveChanges();
            _audit.LogFor(user.Id, AuditAction.LoginFailed, nameof(User), user.Id.ToString());

            if (user.IsLocked)
                throw new AccountLockedException(user.LockedUntil!.Value);
            throw new AuthenticationException();
        }

        if (!user.IsActive || !user.Employee.IsActive)
            throw new AuthenticationException("Kullanıcı hesabı pasif durumda. Lütfen yöneticinize başvurun.");

        user.RegisterSuccessfulLogin();
        _uow.SaveChanges();

        SessionContext.CurrentUser = user;
        _audit.Log(AuditAction.Login, nameof(User), user.Id.ToString());
        return user;
    }

    public void Logout()
    {
        var user = SessionContext.CurrentUser;
        if (user is null) return;
        _audit.Log(AuditAction.Logout, nameof(User), user.Id.ToString());
        SessionContext.CurrentUser = null;
    }

    public void ChangePassword(string oldPassword, string newPassword)
    {
        var user = SessionContext.CurrentUserIn(_uow);
        if (!_hasher.Verify(oldPassword, user.PasswordHash))
            throw new AuthenticationException("Mevcut parola hatalı.");
        if (oldPassword == newPassword)
            throw new ValidationException("Yeni parola eskisiyle aynı olamaz.");
        PasswordPolicy.Validate(newPassword);

        user.PasswordHash = _hasher.Hash(newPassword);
        _uow.SaveChanges();
    }
}

/// <summary>Kullanıcı hesabı yönetimi (yalnızca Admin).</summary>
public class UserService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _hasher;

    public UserService(IUnitOfWork uow, IPasswordHasher hasher)
    {
        _uow = uow;
        _hasher = hasher;
    }

    public IReadOnlyList<User> GetAll()
    {
        SessionContext.EnsureRole(RoleNames.Admin);
        return _uow.Users.GetAll();
    }

    public IReadOnlyList<Role> GetRoles()
    {
        SessionContext.RequireUser();
        return _uow.Repository<Role>().GetAll();
    }

    public User Create(long employeeId, long roleId, string username, string password)
    {
        SessionContext.EnsureRole(RoleNames.Admin);

        username = username?.Trim() ?? string.Empty;
        if (username.Length is < 3 or > 50 || !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new ValidationException("Kullanıcı adı 3-50 karakter olmalı; yalnızca harf, rakam, '.', '_' ve '-' içerebilir.");
        PasswordPolicy.Validate(password);

        var employee = _uow.Repository<Employee>().GetById(employeeId) ?? throw new EntityNotFoundException("Personel", employeeId);
        if (!employee.IsActive)
            throw new InvalidStateException("Passive", "Pasif personele kullanıcı hesabı açılamaz.");
        if (_uow.Users.Any(u => u.EmployeeId == employeeId))
            throw new DuplicateRecordException("personel", "Bu personelin zaten bir kullanıcı hesabı var.");
        if (_uow.Users.GetByUsername(username) is not null)
            throw new DuplicateRecordException("kullanıcı adı");
        _ = _uow.Repository<Role>().GetById(roleId) ?? throw new EntityNotFoundException("Rol", roleId);

        var user = new User
        {
            EmployeeId = employeeId,
            RoleId = roleId,
            Username = username,
            PasswordHash = _hasher.Hash(password),
            IsActive = true
        };
        _uow.Users.Add(user);
        _uow.SaveChanges();
        return user;
    }

    public void ChangeRole(long userId, long roleId)
    {
        SessionContext.EnsureRole(RoleNames.Admin);
        var user = Get(userId);
        _ = _uow.Repository<Role>().GetById(roleId) ?? throw new EntityNotFoundException("Rol", roleId);
        if (user.Id == SessionContext.RequireUser().Id)
            throw new InvalidStateException("Self", "Kendi rolünüzü değiştiremezsiniz.");
        user.RoleId = roleId;
        _uow.SaveChanges();
    }

    public void ResetPassword(long userId, string newPassword)
    {
        SessionContext.EnsureRole(RoleNames.Admin);
        PasswordPolicy.Validate(newPassword);
        var user = Get(userId);
        user.PasswordHash = _hasher.Hash(newPassword);
        user.RegisterSuccessfulLogin(); // kilidi ve hatalı deneme sayacını sıfırlar
        user.LastLoginAt = null;
        _uow.SaveChanges();
    }

    public void SetActive(long userId, bool isActive)
    {
        SessionContext.EnsureRole(RoleNames.Admin);
        var user = Get(userId);
        if (!isActive && user.Id == SessionContext.RequireUser().Id)
            throw new InvalidStateException("Self", "Kendi hesabınızı pasife alamazsınız.");
        user.IsActive = isActive;
        _uow.SaveChanges();
    }

    public void Unlock(long userId)
    {
        SessionContext.EnsureRole(RoleNames.Admin);
        var user = Get(userId);
        user.LockedUntil = null;
        user.FailedLoginCount = 0;
        _uow.SaveChanges();
    }

    private User Get(long userId) => _uow.Users.GetById(userId) ?? throw new EntityNotFoundException("Kullanıcı", userId);
}
