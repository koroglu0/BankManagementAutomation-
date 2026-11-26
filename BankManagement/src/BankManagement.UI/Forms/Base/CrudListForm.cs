namespace BankManagement.UI.Forms;

/// <summary>
/// Tanım tablolarının (şube, personel, kredi türü) ortak liste ekranı:
/// Yeni / Düzenle / Sil / Yenile / Dışa aktar + arama. Alt sınıf yalnızca sütunları ve düzenleme formunu verir.
/// </summary>
public abstract class CrudListForm<T> : BaseForm where T : BaseEntity
{
    protected CrudListForm(string title)
    {
        Text = title;
        Grid = new EntityGrid<T> { Key = e => e.Id };
        Grid.ItemActivated += (_, item) => Edit(item);

        var search = Ui.Text(50);
        search.Width = 200;
        search.PlaceholderText = "Tabloda ara...";
        search.TextChanged += (_, _) => Grid.SetFilter(search.Text);

        Toolbar = Ui.Toolbar(
            Ui.Button("Yeni", (_, _) => Create(), ButtonKind.Primary),
            Ui.Button("Düzenle", (_, _) => { if (Selected() is { } item) Edit(item); }),
            Ui.Button("Sil", (_, _) => Delete(), ButtonKind.Danger),
            Ui.Separator(),
            Ui.Button("Yenile", (_, _) => RefreshData()),
            Ui.Button("Dışa Aktar", (_, _) => Exporter.ExportCsv(this, Grid, $"{title}.csv")),
            Ui.Separator(),
            search);

        Ui.Layout(this, Grid, new Control[] { Ui.Header(title), Toolbar });
    }

    protected EntityGrid<T> Grid { get; }

    protected FlowLayoutPanel Toolbar { get; }

    protected abstract ICrudService<T> Service { get; }

    protected abstract Form CreateEditor(long? id);

    protected virtual IEnumerable<T> LoadItems() => Service.GetAll();

    protected override void LoadData() => Grid.SetItems(LoadItems());

    protected T? Selected()
    {
        var item = Grid.SelectedItem;
        if (item is null) Msg.Warn(this, "Lütfen listeden bir kayıt seçin.");
        return item;
    }

    private void Create()
    {
        using var editor = CreateEditor(null);
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void Edit(T item)
    {
        using var editor = CreateEditor(item.Id);
        if (editor.ShowDialog(this) == DialogResult.OK) RefreshData();
    }

    private void Delete()
    {
        if (Selected() is not { } item) return;
        if (!Msg.Confirm(this, $"'{item}' kaydı silinecek. Emin misiniz?")) return;
        if (Safe(() => Service.Delete(item.Id)))
            RefreshData();
    }
}
