using System.ComponentModel;

namespace BankManagement.UI.Components;

/// <summary>
/// Nesne listesini gösteren, sütunları kodla tanımlanan genel (generic) tablo.
/// Her satırın <see cref="DataGridViewRow.Tag"/> değeri ilgili nesnedir; sıralama ve metin filtresi destekler.
/// </summary>
public class EntityGrid<T> : DataGridView where T : class
{
    private readonly List<Func<T, object?>> _getters = new();
    private readonly List<T> _items = new();
    private string _filter = string.Empty;

    public EntityGrid()
    {
        Dock = DockStyle.Fill;
        ReadOnly = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        MultiSelect = false;
        RowHeadersVisible = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        BackgroundColor = Color.White;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        GridColor = Color.FromArgb(230, 232, 236);
        DoubleBuffered = true;

        EnableHeadersVisualStyles = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = 34;
        ColumnHeadersDefaultCellStyle.BackColor = Theme.Primary;
        ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Primary;
        ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
        ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);

        RowTemplate.Height = 28;
        DefaultCellStyle.SelectionBackColor = Color.FromArgb(204, 226, 247);
        DefaultCellStyle.SelectionForeColor = Color.Black;
        DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
    }

    /// <summary>Yenilemeden sonra seçili satırı korumak için anahtar (ör. Id).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<T, object>? Key { get; set; }

    /// <summary>Satır yazı rengi (ör. pasif kayıtlar gri).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<T, Color?>? RowColor { get; set; }

    /// <summary>Çift tıklama veya Enter ile satır seçildiğinde.</summary>
    public event EventHandler<T>? ItemActivated;

    public IReadOnlyList<T> Items => _items;

    public T? SelectedItem => CurrentRow?.Tag as T;

    public IEnumerable<T> VisibleItems =>
        Rows.Cast<DataGridViewRow>().Where(r => r.Visible).Select(r => (T)r.Tag!);

    public EntityGrid<T> Col(string header, Func<T, object?> value, int weight = 100, string? format = null,
                             DataGridViewContentAlignment? align = null)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = weight,
            MinimumWidth = 40
        };
        if (format is not null) column.DefaultCellStyle.Format = format;
        if (align is not null) column.DefaultCellStyle.Alignment = align.Value;

        Columns.Add(column);
        _getters.Add(value);
        return this;
    }

    public EntityGrid<T> Money(string header, Func<T, decimal?> value, int weight = 90) =>
        Col(header, t => value(t), weight, "N2", DataGridViewContentAlignment.MiddleRight);

    public EntityGrid<T> Number(string header, Func<T, object?> value, int weight = 60) =>
        Col(header, value, weight, null, DataGridViewContentAlignment.MiddleRight);

    public EntityGrid<T> Date(string header, Func<T, DateTime?> value, bool withTime = true, int weight = 90) =>
        Col(header, t => value(t), weight, withTime ? "dd.MM.yyyy HH:mm" : "dd.MM.yyyy");

    public void SetItems(IEnumerable<T> items)
    {
        var selectedKey = SelectedItem is { } selected && Key is not null ? Key(selected) : null;

        _items.Clear();
        _items.AddRange(items);

        SuspendLayout();
        CurrentCell = null;
        Rows.Clear();
        foreach (var item in _items)
        {
            var index = Rows.Add((object[])_getters.Select(g => g(item)).ToArray());
            var row = Rows[index];
            row.Tag = item;
            if (RowColor?.Invoke(item) is { } color)
                row.DefaultCellStyle.ForeColor = color;
        }
        ResumeLayout();

        ApplyFilter();
        if (selectedKey is not null && Key is not null)
            SelectWhere(item => Equals(Key(item), selectedKey));
    }

    /// <summary>Görünen hücrelerde metin araması yapar (Türkçe büyük/küçük harf duyarsız).</summary>
    public void SetFilter(string? text)
    {
        _filter = text?.Trim() ?? string.Empty;
        ApplyFilter();
    }

    public void SelectWhere(Func<T, bool> predicate)
    {
        foreach (DataGridViewRow row in Rows)
        {
            if (row.Visible && row.Tag is T item && predicate(item))
            {
                CurrentCell = row.Cells[0];
                return;
            }
        }
    }

    private void ApplyFilter()
    {
        CurrentCell = null;
        foreach (DataGridViewRow row in Rows)
        {
            row.Visible = _filter.Length == 0 || row.Cells.Cast<DataGridViewCell>().Any(c =>
                c.FormattedValue?.ToString()?.Contains(_filter, StringComparison.CurrentCultureIgnoreCase) == true);
        }

        var first = Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible);
        if (first is not null && Columns.Count > 0)
            CurrentCell = first.Cells[0];
    }

    protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
    {
        base.OnCellDoubleClick(e);
        if (e.RowIndex >= 0 && SelectedItem is { } item)
            ItemActivated?.Invoke(this, item);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && SelectedItem is { } item)
        {
            e.Handled = true;
            ItemActivated?.Invoke(this, item);
            return;
        }
        base.OnKeyDown(e);
    }
}
