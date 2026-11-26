namespace BankManagement.UI.Forms;

/// <summary>
/// Tüm formların atası.
/// <list type="bullet">
/// <item>Her form kendi DI kapsamını (dolayısıyla kendi DbContext / UnitOfWork örneğini) kullanır.</item>
/// <item><see cref="Safe"/> / <see cref="SafeAsync"/>: <see cref="BankException"/> yakalanıp kullanıcıya Türkçe mesajı gösterilir;
/// beklenmeyen hatalar günlüğe yazılır. Hata sonrası kapsam yenilenir ki yarım kalan değişiklikler sonraki kayda karışmasın.</item>
/// <item><see cref="LoadData"/>: form açılırken ve <see cref="RefreshData"/> çağrıldığında çalışır (Template Method).</item>
/// </list>
/// </summary>
public class BaseForm : Form
{
    private IServiceScope? _scope;

    public BaseForm()
    {
        Font = Theme.Base;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        ShowIcon = false;
    }

    protected IServiceProvider Services => (_scope ??= AppHost.CreateScope()).ServiceProvider;

    protected T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Mevcut kapsamı (ve içindeki DbContext'i) atıp bir sonraki erişimde yenisini açar.</summary>
    protected void RenewScope()
    {
        _scope?.Dispose();
        _scope = null;
    }

    /// <summary>Ekrandaki verileri yükler. Alt sınıflar doldurur.</summary>
    protected virtual void LoadData() { }

    /// <summary>Taze bir kapsamla verileri yeniden yükler.</summary>
    public void RefreshData()
    {
        RenewScope();
        Safe(LoadData);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!DesignMode)
            Safe(LoadData);
    }

    /// <summary>İşlemi hata yönetimiyle çalıştırır; başarılıysa true döner.</summary>
    protected bool Safe(Action action)
    {
        var previous = Cursor.Current;
        try
        {
            Cursor.Current = Cursors.WaitCursor;
            action();
            return true;
        }
        catch (BankException ex)
        {
            RenewScope();
            Cursor.Current = previous;
            Msg.Warn(this, ex.UserMessage);
            return false;
        }
        catch (Exception ex)
        {
            RenewScope();
            Cursor.Current = previous;
            ErrorLog.Write(ex);
            Msg.Error(this, ErrorLog.Describe(ex));
            return false;
        }
        finally
        {
            Cursor.Current = previous;
        }
    }

    /// <summary>Uzun süren (ör. yapay zeka) işlemler için: süre boyunca verilen kontroller pasif kalır.</summary>
    protected async Task<bool> SafeAsync(Func<Task> action, params Control[] disable)
    {
        foreach (var control in disable) control.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await action();
            return true;
        }
        catch (OperationCanceledException)
        {
            RenewScope();
            return false;
        }
        catch (BankException ex)
        {
            RenewScope();
            UseWaitCursor = false;
            Msg.Warn(this, ex.UserMessage);
            return false;
        }
        catch (Exception ex)
        {
            RenewScope();
            UseWaitCursor = false;
            ErrorLog.Write(ex);
            Msg.Error(this, ErrorLog.Describe(ex));
            return false;
        }
        finally
        {
            UseWaitCursor = false;
            foreach (var control in disable) control.Enabled = true;
        }
    }

    /// <summary>Diyalog boyutunu içeriğe göre ayarlar.</summary>
    protected void FitDialog(int width, params Control[] parts)
    {
        var height = parts.Sum(p => p.PreferredSize.Height) + 8;
        ClientSize = new Size(width, Math.Min(height, Screen.FromControl(this).WorkingArea.Height - 80));
    }

    protected void MakeDialog(string title)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) RenewScope();
        base.Dispose(disposing);
    }
}
