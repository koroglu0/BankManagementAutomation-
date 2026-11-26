namespace BankManagement.UI.Forms;

/// <summary>Kullanıcı hesapları (yalnızca Admin): oluşturma, rol, parola sıfırlama, aktif/pasif, kilit açma.</summary>
public sealed class UserListForm : BaseForm
{
    private readonly EntityGrid<User> _grid = new() { Key = u => u.Id };

    public UserListForm()
    {
        Text = "Kullanıcılar";

        _grid.Col("Kullanıcı Adı", u => u.Username, 90)
             .Col("Personel", u => u.Employee?.FullName, 130)
             .Col("Şube", u => u.Employee?.Branch?.Name, 120)
             .Col("Rol", u => Fmt.Role(u.Role?.Name), 110)
             .Col("Aktif", u => Fmt.YesNo(u.IsActive), 40)
             .Col("Kilitli", u => u.IsLocked ? $"Evet ({Fmt.Local(u.LockedUntil):HH:mm}'e kadar)" : "Hayır", 90)
             .Number("Hatalı Deneme", u => u.FailedLoginCount, 60)
             .Date("Son Giriş", u => Fmt.Local(u.LastLoginAt), true, 90);
        _grid.RowColor = u => !u.IsActive ? Theme.Muted : u.IsLocked ? Theme.Danger : null;

        var toolbar = Ui.Toolbar(
            Ui.Button("+ Yeni Kullanıcı", (_, _) => Create(), ButtonKind.Success),
            Ui.Button("Rol Değiştir", (_, _) => ChangeRole()),
            Ui.Button("Parola Sıfırla", (_, _) => ResetPassword()),
            Ui.Button("Aktif / Pasif", (_, _) => ToggleActive()),
            Ui.Button("Kilidi Aç", (_, _) => Unlock()),
            Ui.Separator(),
            Ui.Button("Yenile", (_, _) => RefreshData()));

        Ui.Layout(this, _grid, new Control[] { Ui.Header("Kullanıcılar"), toolbar });
    }

    protected override void LoadData() => _grid.SetItems(Get<UserService>().GetAll());

    private User? Selected()
    {
        var user = _grid.SelectedItem;
        if (user is null) Msg.Warn(this, "Lütfen bir kullanıcı seçin.");
        return user;
    }

    private void Create()
    {
        using var form = new UserCreateForm();
        if (form.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void ChangeRole()
    {
        if (Selected() is not { } user) return;
        IReadOnlyList<Role> roles = Array.Empty<Role>();
        if (!Safe(() => roles = Get<UserService>().GetRoles())) return;
        if (!Prompt.Choice(this, "Rol Değiştir", "Yeni rol", roles, r => Fmt.Role(r.Name), out var role,
                           hint: $"{user.Username} kullanıcısının mevcut rolü: {Fmt.Role(user.Role?.Name)}"))
            return;
        if (Safe(() => Get<UserService>().ChangeRole(user.Id, role.Id))) RefreshData();
    }

    private void ResetPassword()
    {
        if (Selected() is not { } user) return;
        var password = Prompt.Text(this, "Parola Sıfırla", "Yeni parola", password: true, maxLength: 128,
                                   hint: $"{user.Username} için yeni parola. En az {BankSettings.MinPasswordLength} karakter, harf ve rakam içermeli. Kilit de kaldırılır.");
        if (password is null) return;
        if (Safe(() => Get<UserService>().ResetPassword(user.Id, password)))
        {
            Msg.Info(this, "Parola sıfırlandı. Yeni parolayı kullanıcıya güvenli bir yoldan iletin.");
            RefreshData();
        }
    }

    private void ToggleActive()
    {
        if (Selected() is not { } user) return;
        var verb = user.IsActive ? "pasife alınacak (giriş yapamaz)" : "aktifleştirilecek";
        if (!Msg.Confirm(this, $"{user.Username} kullanıcısı {verb}. Onaylıyor musunuz?")) return;
        if (Safe(() => Get<UserService>().SetActive(user.Id, !user.IsActive))) RefreshData();
    }

    private void Unlock()
    {
        if (Selected() is not { } user) return;
        if (Safe(() => Get<UserService>().Unlock(user.Id))) RefreshData();
    }
}

public sealed class UserCreateForm : BaseForm
{
    private readonly ComboBox _employee = Ui.Combo();
    private readonly ComboBox _role = Ui.Combo();
    private readonly TextBox _username = Ui.Text(50);
    private readonly TextBox _password = Ui.Text(128, password: true);
    private readonly TextBox _confirm = Ui.Text(128, password: true);
    private readonly TableLayoutPanel _fields = Ui.Fields();
    private readonly FlowLayoutPanel _buttons;

    public UserCreateForm()
    {
        MakeDialog("Yeni Kullanıcı");
        _fields.AddRow("Personel *", _employee);
        _fields.AddRow("Rol *", _role);
        _fields.AddRow("Kullanıcı adı *", _username);
        _fields.AddRow("Parola *", _password);
        _fields.AddRow("Parola (tekrar) *", _confirm);
        _fields.AddWide(Ui.Hint("Listede yalnızca aktif ve henüz kullanıcı hesabı olmayan personel görünür. " +
                                "Kullanıcı adı 3-50 karakter; harf, rakam, '.', '_' ve '-' içerebilir."));
        _buttons = Ui.DialogButtons(this, "Oluştur", (_, _) => Save(), out _);
        Ui.Layout(this, null, new Control[] { _fields }, _buttons);
    }

    protected override void LoadData()
    {
        var withAccount = Get<UserService>().GetAll().Select(u => u.EmployeeId).ToHashSet();
        _ = Get<BranchService>().GetAll();
        var employees = Get<EmployeeService>().GetAll().Where(e => e.IsActive && !withAccount.Contains(e.Id));
        _employee.SetOptions(employees, e => $"{e.FullName} - {e.Title} ({e.Branch?.Name})");
        _role.SetOptions(Get<UserService>().GetRoles(), r => Fmt.Role(r.Name));
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitDialog(560, _fields, _buttons);
    }

    private void Save()
    {
        var saved = Safe(() =>
        {
            if (_password.Text != _confirm.Text)
                throw new ValidationException("Parolalar eşleşmiyor.");
            Get<UserService>().Create(_employee.GetSelected<Employee>("Personel").Id,
                                      _role.GetSelected<Role>("Rol").Id,
                                      _username.Text, _password.Text);
        });
        if (!saved) return;
        DialogResult = DialogResult.OK;
        Close();
    }
}
