namespace BankManagement.UI.Forms;

/// <summary>Müşteri kartı: hesaplar, kartlar ve krediler tek ekranda.</summary>
public sealed class CustomerDetailForm : BaseForm
{
    private readonly long _customerId;
    private readonly Label _header = Ui.Header("Müşteri");
    private readonly Label _info = new()
    {
        AutoSize = false,
        Height = 54,
        Padding = new Padding(14, 6, 6, 6),
        BackColor = Theme.PrimaryLight
    };

    private readonly EntityGrid<Account> _accounts = new() { Key = a => a.Id };
    private readonly EntityGrid<Card> _cards = new() { Key = c => c.Id };
    private readonly EntityGrid<Loan> _loans = new() { Key = l => l.Id };

    private Customer? _customer;

    public CustomerDetailForm(long customerId)
    {
        _customerId = customerId;
        Text = "Müşteri Detayı";

        var tabs = new TabControl { Padding = new Point(14, 6) };
        tabs.TabPages.Add(BuildAccountsTab());
        tabs.TabPages.Add(BuildCardsTab());
        tabs.TabPages.Add(BuildLoansTab());

        var toolbar = Ui.Toolbar(Ui.Button("Yenile", (_, _) => RefreshData()));
        if (SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager))
            toolbar.Controls.Add(Ui.Button("Müşteri Bilgilerini Düzenle", (_, _) => EditCustomer()));

        Ui.Layout(this, tabs, new Control[] { _header, _info, toolbar });
    }

    protected override void LoadData()
    {
        _customer = Get<CustomerService>().GetById(_customerId);
        var c = _customer;
        Text = $"Müşteri: {c.DisplayName}";
        _header.Text = $"{c.CustomerNo} · {c.DisplayName}";

        var extra = c switch
        {
            IndividualCustomer i => $"TCKN: {i.NationalId} · Yaş: {i.Age} · Meslek: {i.Occupation ?? "-"} · Aylık gelir: {(i.MonthlyIncome is { } m ? Fmt.Money(m) : "-")}",
            CorporateCustomer k => $"VKN: {k.TaxNo} · Vergi dairesi: {k.TaxOffice} · Yetkili: {k.ContactPerson ?? "-"}",
            _ => string.Empty
        };
        _info.Text = $"{c.CustomerType.Tr()} müşteri · Durum: {c.Status.Tr()} · Şube: {c.Branch?.Name}{Environment.NewLine}" +
                     $"{extra} · Tel: {c.Phone} · E-posta: {c.Email ?? "-"}";
        _info.ForeColor = c.Status == CustomerStatus.Active ? Color.Black : Theme.Danger;

        _accounts.SetItems(Get<AccountService>().GetByCustomer(_customerId));
        _cards.SetItems(Get<CardService>().GetByCustomer(_customerId).OrderBy(x => x.Status).ThenByDescending(x => x.Id));
        _loans.SetItems(Get<LoanService>().GetByCustomer(_customerId));
    }

    // ------------------------------------------------------------------ hesaplar

    private TabPage BuildAccountsTab()
    {
        _accounts.Col("IBAN", a => Fmt.Iban(a.Iban), 190)
                 .Col("Tür", a => Fmt.AccountKind(a), 60)
                 .Col("PB", a => a.CurrencyCode, 40)
                 .Money("Bakiye", a => a.Balance)
                 .Money("Kullanılabilir", a => a.AvailableBalance)
                 .Money("Ek Hesap Limiti", a => a is CheckingAccount ch ? ch.OverdraftLimit : null)
                 .Col("Faiz %", a => a is SavingsAccount s ? s.InterestRate : null, 50, "N2", DataGridViewContentAlignment.MiddleRight)
                 .Date("Vade", a => a is SavingsAccount s ? Fmt.Day(s.MaturityDate) : null, false, 70)
                 .Col("Durum", a => a.Status.Tr(), 70)
                 .Date("Açılış", a => Fmt.Local(a.CreatedAt), false, 70);
        _accounts.RowColor = a => a.Status switch
        {
            AccountStatus.Closed => Theme.Muted,
            AccountStatus.Frozen => Theme.Warning,
            _ => null
        };
        _accounts.ItemActivated += (_, a) => OpenStatement(a);

        var rep = SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager);
        var teller = SessionContext.IsInRole(RoleNames.Teller, RoleNames.BranchManager);
        var manager = SessionContext.IsInRole(RoleNames.BranchManager);

        var toolbar = Ui.Toolbar(Ui.Button("Hesap Ekstresi", (_, _) => { if (SelectedAccount() is { } a) OpenStatement(a); }));
        if (rep) toolbar.Controls.Add(Ui.Button("+ Yeni Hesap", (_, _) => OpenAccount(), ButtonKind.Success));
        if (teller)
        {
            toolbar.Controls.Add(Ui.Button("Gişe İşlemi", (_, _) => OpenTeller()));
            toolbar.Controls.Add(Ui.Button("Faiz Öde", (_, _) => PayInterest()));
        }
        if (manager)
        {
            toolbar.Controls.Add(Ui.Separator());
            toolbar.Controls.Add(Ui.Button("Ek Hesap Limiti", (_, _) => SetOverdraft()));
            toolbar.Controls.Add(Ui.Button("Dondur", (_, _) => AccountAction("dondurulacak", id => Get<AccountService>().Freeze(id))));
            toolbar.Controls.Add(Ui.Button("Dondurmayı Kaldır", (_, _) => AccountAction("yeniden işleme açılacak", id => Get<AccountService>().Unfreeze(id))));
        }
        if (rep) toolbar.Controls.Add(Ui.Button("Hesabı Kapat", (_, _) => AccountAction("kapatılacak (bağlı banka kartları iptal edilir)", id => Get<AccountService>().Close(id)), ButtonKind.Danger));
        toolbar.Controls.Add(Ui.Button("IBAN Kopyala", (_, _) => { if (SelectedAccount() is { } a) Clipboard.SetText(a.Iban); }));

        return Tab("Hesaplar", _accounts, toolbar);
    }

    private Account? SelectedAccount()
    {
        var account = _accounts.SelectedItem;
        if (account is null) Msg.Warn(this, "Lütfen bir hesap seçin.");
        return account;
    }

    private void OpenStatement(Account account) =>
        Nav.Open($"statement:{account.Id}", () => new StatementForm(account.Id));

    private void OpenAccount()
    {
        using var form = new OpenAccountForm(_customerId);
        if (form.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void OpenTeller()
    {
        if (SelectedAccount() is not { } account) return;
        Nav.Open("teller", () => new TellerForm());
        foreach (var teller in (Nav.Main?.MdiChildren ?? Array.Empty<Form>()).OfType<TellerForm>())
            teller.UseAccount(account.Iban);
    }

    private void PayInterest()
    {
        if (SelectedAccount() is not { } account) return;
        if (account is not SavingsAccount savings)
        {
            Msg.Warn(this, "Faiz ödemesi yalnızca vadeli hesaplara yapılır.");
            return;
        }

        var interest = savings.CalculateInterest(DateOnly.FromDateTime(DateTime.Today));
        if (!Msg.Confirm(this, $"{Fmt.Iban(savings.Iban)} hesabına {Fmt.Money(interest, savings.CurrencyCode)} faiz ödenecek. Onaylıyor musunuz?"))
            return;

        Transaction? tx = null;
        if (Safe(() => tx = Get<TransactionService>().PayoutInterest(savings.Id)))
        {
            Msg.Info(this, $"Faiz ödendi.{Environment.NewLine}Referans: {tx!.ReferenceNo}{Environment.NewLine}Tutar: {Fmt.Money(tx.Amount, tx.CurrencyCode)}");
            RefreshData();
        }
    }

    private void SetOverdraft()
    {
        if (SelectedAccount() is not { } account) return;
        if (account is not CheckingAccount checking)
        {
            Msg.Warn(this, "Ek hesap limiti yalnızca vadesiz hesaplarda tanımlanabilir.");
            return;
        }

        var limit = Prompt.Decimal(this, "Ek Hesap Limiti", "Yeni limit", checking.OverdraftLimit, 0, 10_000_000m,
                                   hint: "Hesabın eksiye düşebileceği azami tutar. 0 girilirse ek hesap kapatılır.");
        if (limit is null) return;
        if (Safe(() => Get<AccountService>().SetOverdraftLimit(checking.Id, limit.Value))) RefreshData();
    }

    private void AccountAction(string verb, Action<long> action)
    {
        if (SelectedAccount() is not { } account) return;
        if (!Msg.Confirm(this, $"{Fmt.Iban(account.Iban)} hesabı {verb}. Onaylıyor musunuz?")) return;
        if (Safe(() => action(account.Id))) RefreshData();
    }

    // ------------------------------------------------------------------ kartlar

    private TabPage BuildCardsTab()
    {
        _cards.Col("Kart No", c => c.MaskedNumber, 140)
              .Col("Tür", c => Fmt.CardKind(c), 80)
              .Col("Kart Sahibi", c => c.HolderName, 140)
              .Col("Bağlı Hesap", c => c is DebitCard d ? Fmt.Iban(_accounts.Items.FirstOrDefault(a => a.Id == d.AccountId)?.Iban) : null, 190)
              .Money("Günlük Limit / Kart Limiti", c => c switch { DebitCard d => d.DailyLimit, CreditCard k => k.CreditLimit, _ => null }, 110)
              .Money("Borç", c => c is CreditCard k ? k.CurrentDebt : null, 70)
              .Money("Kullanılabilir Limit", c => c is CreditCard k ? k.AvailableLimit : null, 90)
              .Col("Son Kullanma", c => c.ExpiryDate.ToString("MM/yy"), 60)
              .Col("Durum", c => c.Status.Tr(), 70);
        _cards.RowColor = c => c.Status switch
        {
            CardStatus.Cancelled or CardStatus.Expired => Theme.Muted,
            CardStatus.Blocked => Theme.Danger,
            _ => null
        };

        var toolbar = Ui.Toolbar();
        if (SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager))
        {
            toolbar.Controls.Add(Ui.Button("+ Banka Kartı", (_, _) => IssueDebit(), ButtonKind.Success));
            toolbar.Controls.Add(Ui.Button("+ Kredi Kartı", (_, _) => IssueCredit(), ButtonKind.Success));
            toolbar.Controls.Add(Ui.Button("Limit Değiştir", (_, _) => ChangeCardLimit()));
            toolbar.Controls.Add(Ui.Button("Aktifleştir", (_, _) => CardAction("aktifleştirilecek", id => Get<CardService>().Activate(id))));
        }
        if (SessionContext.IsInRole(RoleNames.Teller, RoleNames.CustomerRep, RoleNames.BranchManager))
            toolbar.Controls.Add(Ui.Button("Bloke Et", (_, _) => CardAction("bloke edilecek", id => Get<CardService>().Block(id))));
        if (SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager))
            toolbar.Controls.Add(Ui.Button("Kartı İptal Et", (_, _) => CardAction("kalıcı olarak iptal edilecek", id => Get<CardService>().Cancel(id)), ButtonKind.Danger));
        toolbar.Controls.Add(Ui.Hint("Güvenlik gereği kart numarası maskeli gösterilir; CVV / PIN saklanmaz."));

        return Tab("Kartlar", _cards, toolbar);
    }

    private void IssueDebit()
    {
        var accounts = _accounts.Items.OfType<CheckingAccount>().Where(a => a.Status == AccountStatus.Active).ToList();
        if (accounts.Count == 0)
        {
            Msg.Warn(this, "Banka kartı için müşterinin aktif bir vadesiz hesabı olmalıdır.");
            return;
        }
        if (!Prompt.Choice(this, "Banka Kartı", "Bağlanacak hesap", accounts, a => $"{Fmt.Iban(a.Iban)} ({a.CurrencyCode})", out var account))
            return;

        var limit = Prompt.Decimal(this, "Banka Kartı", "Günlük harcama limiti", 10_000m, 1, BankSettings.MaxDebitCardDailyLimit,
                                   hint: $"En fazla {BankSettings.MaxDebitCardDailyLimit:N0} TL.");
        if (limit is null) return;

        DebitCard? card = null;
        if (Safe(() => card = Get<CardService>().IssueDebit(account.Id, limit.Value)))
        {
            Msg.Info(this, $"Banka kartı oluşturuldu: {card!.MaskedNumber}{Environment.NewLine}Son kullanma: {card.ExpiryDate:MM/yy}");
            RefreshData();
        }
    }

    private void IssueCredit()
    {
        var hint = _customer is IndividualCustomer { MonthlyIncome: { } income }
            ? $"Aylık gelirin {BankSettings.CreditLimitIncomeMultiplier} katına kadar ({income * BankSettings.CreditLimitIncomeMultiplier:N0} TL) temsilci tanımlayabilir; üzeri şube müdürü onayı gerektirir."
            : "Geliri bilinmeyen bireysel müşteriye yalnızca şube müdürü kredi kartı tanımlayabilir.";
        var limit = Prompt.Decimal(this, "Kredi Kartı", "Kart limiti", 20_000m, 1, 10_000_000m, hint: hint);
        if (limit is null) return;

        CreditCard? card = null;
        if (Safe(() => card = Get<CardService>().IssueCredit(_customerId, limit.Value)))
        {
            Msg.Info(this, $"Kredi kartı oluşturuldu: {card!.MaskedNumber}{Environment.NewLine}Limit: {Fmt.Money(card.CreditLimit)}");
            RefreshData();
        }
    }

    private void ChangeCardLimit()
    {
        if (SelectedCard() is not { } card) return;
        var (label, current, max) = card switch
        {
            CreditCard k => ("Yeni kart limiti", k.CreditLimit, 10_000_000m),
            DebitCard d => ("Yeni günlük limit", d.DailyLimit, BankSettings.MaxDebitCardDailyLimit),
            _ => ("Limit", 0m, 0m)
        };
        var limit = Prompt.Decimal(this, "Limit Değiştir", label, current, 1, max);
        if (limit is null) return;
        if (Safe(() => Get<CardService>().ChangeLimit(card.Id, limit.Value))) RefreshData();
    }

    private Card? SelectedCard()
    {
        var card = _cards.SelectedItem;
        if (card is null) Msg.Warn(this, "Lütfen bir kart seçin.");
        return card;
    }

    private void CardAction(string verb, Action<long> action)
    {
        if (SelectedCard() is not { } card) return;
        if (!Msg.Confirm(this, $"{card.MaskedNumber} numaralı kart {verb}. Onaylıyor musunuz?")) return;
        if (Safe(() => action(card.Id))) RefreshData();
    }

    // ------------------------------------------------------------------ krediler

    private TabPage BuildLoansTab()
    {
        _loans.Col("Kredi No", l => l.LoanNo, 80)
              .Col("Kredi Türü", l => l.LoanType?.Name, 110)
              .Money("Anapara", l => l.PrincipalAmount)
              .Number("Vade (ay)", l => l.TermMonths)
              .Col("Aylık Faiz %", l => l.MonthlyInterestRate, 60, "N3", DataGridViewContentAlignment.MiddleRight)
              .Money("Aylık Taksit", l => l.MonthlyPayment)
              .Money("Toplam Geri Ödeme", l => l.TotalRepayment, 100)
              .Money("Kalan Borç", l => l.Status == LoanStatus.Active ? l.RemainingDebt : null)
              .Col("Durum", l => l.Status.Tr(), 80)
              .Date("Başvuru", l => Fmt.Local(l.CreatedAt), false, 70);
        _loans.RowColor = l => l.Status switch
        {
            LoanStatus.Pending => Theme.Warning,
            LoanStatus.Rejected or LoanStatus.Closed => Theme.Muted,
            _ => null
        };
        _loans.ItemActivated += (_, l) => OpenLoan(l);

        var toolbar = Ui.Toolbar(Ui.Button("Kredi Detayı", (_, _) =>
        {
            if (_loans.SelectedItem is { } l) OpenLoan(l);
            else Msg.Warn(this, "Lütfen bir kredi seçin.");
        }));
        if (SessionContext.IsInRole(RoleNames.CustomerRep, RoleNames.BranchManager))
            toolbar.Controls.Add(Ui.Button("+ Kredi Başvurusu", (_, _) => ApplyLoan(), ButtonKind.Success));

        return Tab("Krediler", _loans, toolbar);
    }

    private void OpenLoan(Loan loan) => Nav.Open($"loan:{loan.Id}", () => new LoanDetailForm(loan.Id));

    private void ApplyLoan()
    {
        using var form = new LoanApplicationForm(_customerId);
        if (form.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    // ------------------------------------------------------------------ ortak

    private void EditCustomer()
    {
        if (_customer is null) return;
        using var editor = new CustomerEditForm(_customerId, _customer.CustomerType);
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private static TabPage Tab(string title, Control grid, Control toolbar)
    {
        var page = new TabPage(title) { BackColor = Color.White };
        Ui.Layout(page, grid, new[] { toolbar });
        return page;
    }
}
