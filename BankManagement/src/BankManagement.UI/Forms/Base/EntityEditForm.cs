namespace BankManagement.UI.Forms;

/// <summary>
/// Tek bir kaydı ekleyen / düzenleyen diyalogların ortak şablonu (Template Method):
/// yükle → kontrollere yaz → (Kaydet) → kontrollerden oku → servis Create / Update.
/// Doğrulama ve yetki kontrolü backend servislerinde yapılır; hata olursa diyalog açık kalır.
/// </summary>
public abstract class EntityEditForm<T> : BaseForm where T : BaseEntity
{
    private readonly FlowLayoutPanel _buttons;

    protected EntityEditForm(long? id, string entityName, int width = 560)
    {
        EntityId = id;
        DialogWidth = width;
        MakeDialog(id is null ? $"Yeni {entityName}" : $"{entityName} Düzenle");

        Fields = Ui.Fields();
        _buttons = Ui.DialogButtons(this, "Kaydet", (_, _) => Save(), out _);
        Ui.Layout(this, null, new Control[] { Fields }, _buttons);
    }

    protected long? EntityId { get; }

    protected bool IsNew => EntityId is null;

    protected TableLayoutPanel Fields { get; }

    private int DialogWidth { get; }

    protected abstract ICrudService<T> Service { get; }

    protected abstract T CreateNew();

    protected abstract void WriteToControls(T entity);

    protected abstract void ReadFromControls(T entity);

    /// <summary>Combo listeleri gibi yardımcı verileri yükler (kaydı yazmadan önce çağrılır).</summary>
    protected virtual void LoadLookups() { }

    protected override void LoadData()
    {
        LoadLookups();
        WriteToControls(EntityId is long id ? Service.GetById(id) : CreateNew());
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitDialog(DialogWidth, Fields, _buttons);
    }

    private void Save()
    {
        var saved = Safe(() =>
        {
            // Her denemede kayıt taze okunur: önceki başarısız denemenin değişiklikleri taşınmaz.
            var entity = EntityId is long id ? Service.GetById(id) : CreateNew();
            ReadFromControls(entity);
            if (IsNew) Service.Create(entity);
            else Service.Update(entity);
        });

        if (saved)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
