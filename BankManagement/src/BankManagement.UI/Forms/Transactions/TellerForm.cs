namespace BankManagement.UI.Forms;

/// <summary>Gişe işlemleri: para yatırma, para çekme, havale ve vadeli hesap faiz ödemesi.</summary>
public sealed class TellerForm : BaseForm
{
    /// <summary>IBAN ile bulunan hesabı ve gösterimini tutan küçük yardımcı.</summary>
    private sealed class AccountField
    {
        public TextBox Iban { get; } = Ui.Text(34);
        public Label Info { get; } = Ui.Hint("IBAN girip 'Bul' düğmesine basın.");
        public Account? Account { get; set; }
    }

    private readonly TabControl _tabs = new() { Padding = new Point(14, 6) };

    private readonly AccountField _depositAccount = new();
    private readonly NumericUpDown _depositAmount = Ui.Money(100_000_000m);
    private readonly TextBox _depositNote = Ui.Text(250);

    private readonly AccountField _withdrawAccount = new();
    private readonly NumericUpDown _withdrawAmount = Ui.Money(100_000_000m);
    private readonly TextBox _withdrawNote = Ui.Text(250);

    private readonly AccountField _transferFrom = new();
    private readonly AccountField _transferTo = new();
    private readonly NumericUpDown _transferAmount = Ui.Money(100_000_000m);
    private readonly TextBox _transferNote = Ui.Text(250);

    private readonly AccountField _interestAccount = new();

    public TellerForm()
    {
        Text = "Gişe İşlemleri";

        _tabs.TabPages.Add(Page("Para Yatırma", t =>
        {
            AddAccount(t, "Hesap (IBAN)", _depositAccount);
            t.AddRow("Tutar", _depositAmount);
            t.AddRow("Açıklama", _depositNote);
            t.AddWide(Ui.Button("Para Yatır", (_, _) => Deposit(), ButtonKind.Success));
        }));

        _tabs.TabPages.Add(Page("Para Çekme", t =>
        {
            AddAccount(t, "Hesap (IBAN)", _withdrawAccount);
            t.AddRow("Tutar", _withdrawAmount);
            t.AddRow("Açıklama", _withdrawNote);
            t.AddWide(Ui.Hint($"Günlük para çekme limiti: {BankSettings.DailyWithdrawalLimit:N0} (hesap para birimi). " +
                              "Vadeli hesaptan vade dolmadan para çekilemez."));
            t.AddWide(Ui.Button("Para Çek", (_, _) => Withdraw(), ButtonKind.Danger));
        }));

        _tabs.TabPages.Add(Page("Havale", t =>
        {
            AddAccount(t, "Gönderen hesap", _transferFrom);
            AddAccount(t, "Alıcı hesap", _transferTo);
            t.AddRow("Tutar", _transferAmount);
            t.AddRow("Açıklama", _transferNote);
            t.AddWide(Ui.Hint($"Günlük havale limiti: {BankSettings.DailyTransferLimit:N0}. Hesapların para birimi aynı olmalıdır."));
            t.AddWide(Ui.Button("Havale Yap", (_, _) => Transfer(), ButtonKind.Primary));
        }));

        _tabs.TabPages.Add(Page("Vadeli Hesap Faizi", t =>
        {
            AddAccount(t, "Vadeli hesap", _interestAccount);
            t.AddWide(Ui.Hint("Vadesi dolmuş vadeli hesaba, açılıştan vadeye kadar işlemiş basit faiz ödenir."));
            t.AddWide(Ui.Button("Faizi Öde", (_, _) => PayInterest(), ButtonKind.Success));
        }));

        Ui.Layout(this, _tabs, new Control[] { Ui.Header("Gişe İşlemleri", "Tutarlar hesabın para biriminden işlenir") });
    }

    /// <summary>Müşteri ekranından seçilen hesabı yatırma / çekme / havale alanlarına yerleştirir.</summary>
    public void UseAccount(string iban)
    {
        foreach (var field in new[] { _depositAccount, _withdrawAccount, _transferFrom, _interestAccount })
        {
            field.Iban.Text = Fmt.Iban(iban);
            Find(field, showErrors: false);
        }
    }

    // ------------------------------------------------------------------ işlemler

    private void Deposit()
    {
        if (!Ready(_depositAccount, _depositAmount, out var account)) return;
        if (!Msg.Confirm(this, $"{Fmt.Iban(account.Iban)} hesabına {Fmt.Money(_depositAmount.Value, account.CurrencyCode)} yatırılacak.{Environment.NewLine}Onaylıyor musunuz?"))
            return;

        Execute(() => Get<TransactionService>().Deposit(account.Id, _depositAmount.Value, _depositNote.NullIfEmpty()),
                _depositAmount, _depositNote, _depositAccount);
    }

    private void Withdraw()
    {
        if (!Ready(_withdrawAccount, _withdrawAmount, out var account)) return;
        if (!Msg.Confirm(this, $"{Fmt.Iban(account.Iban)} hesabından {Fmt.Money(_withdrawAmount.Value, account.CurrencyCode)} çekilecek.{Environment.NewLine}Onaylıyor musunuz?"))
            return;

        Execute(() => Get<TransactionService>().Withdraw(account.Id, _withdrawAmount.Value, _withdrawNote.NullIfEmpty()),
                _withdrawAmount, _withdrawNote, _withdrawAccount);
    }

    private void Transfer()
    {
        if (!Ready(_transferFrom, _transferAmount, out var source)) return;
        var targetIban = _transferTo.Iban.Text;
        if (string.IsNullOrWhiteSpace(targetIban))
        {
            Msg.Warn(this, "Alıcı IBAN girilmelidir.");
            return;
        }

        var receiver = _transferTo.Account?.Customer?.DisplayName ?? "(doğrulanmadı)";
        if (!Msg.Confirm(this, $"{Fmt.Iban(source.Iban)} hesabından{Environment.NewLine}{Fmt.Iban(targetIban.Replace(" ", ""))} - {receiver}{Environment.NewLine}" +
                               $"hesabına {Fmt.Money(_transferAmount.Value, source.CurrencyCode)} havale yapılacak. Onaylıyor musunuz?"))
            return;

        Execute(() => Get<TransactionService>().Transfer(source.Id, targetIban, _transferAmount.Value, _transferNote.NullIfEmpty()),
                _transferAmount, _transferNote, _transferFrom, _transferTo);
    }

    private void PayInterest()
    {
        if (_interestAccount.Account is not { } account)
        {
            Msg.Warn(this, "Önce hesabı bulun.");
            return;
        }
        if (!Msg.Confirm(this, $"{Fmt.Iban(account.Iban)} vadeli hesabının faizi ödenecek. Onaylıyor musunuz?")) return;

        Execute(() => Get<TransactionService>().PayoutInterest(account.Id), null, null, _interestAccount);
    }

    private void Execute(Func<Transaction> action, NumericUpDown? amount, TextBox? note, params AccountField[] refresh)
    {
        Transaction? tx = null;
        if (!Safe(() => tx = action())) return;

        Msg.Info(this, "İşlem tamamlandı." + Environment.NewLine + Environment.NewLine +
                       $"Referans no : {tx!.ReferenceNo}{Environment.NewLine}" +
                       $"İşlem       : {tx.TransactionType.Tr()}{Environment.NewLine}" +
                       $"Tutar       : {Fmt.Money(tx.Amount, tx.CurrencyCode)}{Environment.NewLine}" +
                       $"Tarih       : {Fmt.Local(tx.CreatedAt):dd.MM.yyyy HH:mm}");

        if (amount is not null) amount.Value = 0;
        note?.Clear();

        // Bakiyeleri veritabanından tazele.
        RenewScope();
        foreach (var field in refresh) Find(field, showErrors: false);
    }

    private bool Ready(AccountField field, NumericUpDown amount, out Account account)
    {
        account = field.Account!;
        if (field.Account is null)
        {
            Msg.Warn(this, "Önce hesabı IBAN ile bulun.");
            return false;
        }
        if (amount.Value <= 0)
        {
            Msg.Warn(this, "Tutar sıfırdan büyük olmalıdır.");
            amount.Focus();
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ hesap bulma

    private void AddAccount(TableLayoutPanel table, string label, AccountField field)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        field.Iban.Width = 300;
        field.Iban.PlaceholderText = "TR.. .... .... .... .... .... ..";
        field.Iban.TextChanged += (_, _) => field.Account = null;
        field.Iban.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Find(field, showErrors: true);
        };
        row.Controls.Add(field.Iban);
        row.Controls.Add(Ui.Button("Bul", (_, _) => Find(field, showErrors: true)));

        table.AddRow(label, row);
        table.AddRow(string.Empty, field.Info);
    }

    private void Find(AccountField field, bool showErrors)
    {
        field.Account = null;
        field.Info.ForeColor = Theme.Muted;
        if (string.IsNullOrWhiteSpace(field.Iban.Text))
        {
            field.Info.Text = "IBAN girip 'Bul' düğmesine basın.";
            return;
        }

        Account? found = null;
        bool ok;
        if (showErrors)
        {
            ok = Safe(() => found = Get<AccountService>().GetByIban(field.Iban.Text));
        }
        else
        {
            try { found = Get<AccountService>().GetByIban(field.Iban.Text); ok = true; }
            catch (BankException) { RenewScope(); ok = false; }
        }

        if (!ok || found is null)
        {
            field.Info.Text = "Hesap bulunamadı.";
            field.Info.ForeColor = Theme.Danger;
            return;
        }

        field.Account = found;
        var extra = found switch
        {
            CheckingAccount c when c.OverdraftLimit > 0 => $" · Ek hesap: {c.OverdraftLimit:N2}",
            SavingsAccount s => $" · Vade: {s.MaturityDate:dd.MM.yyyy} ({(s.IsMatured ? "doldu" : "dolmadı")}) · Faiz %{s.InterestRate:N2}" +
                                $" · Ödenecek faiz: {s.CalculateInterest(DateOnly.FromDateTime(DateTime.Today)):N2}",
            _ => string.Empty
        };
        field.Info.Text = $"{found.Customer?.DisplayName} ({found.Customer?.CustomerNo}) · {Fmt.AccountKind(found)} · {found.Status.Tr()}{Environment.NewLine}" +
                          $"Bakiye: {Fmt.Money(found.Balance, found.CurrencyCode)} · Kullanılabilir: {found.AvailableBalance:N2}{extra}";
        field.Info.ForeColor = found.Status == AccountStatus.Active ? Theme.Success : Theme.Danger;
    }

    private static TabPage Page(string title, Action<TableLayoutPanel> build)
    {
        var page = new TabPage(title) { BackColor = Color.White, AutoScroll = true };
        var table = Ui.Fields(150);
        table.Padding = new Padding(16, 14, 40, 6);
        build(table);
        page.Controls.Add(table);
        return page;
    }
}
