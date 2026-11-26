namespace BankManagement.UI.Infrastructure;

public enum ButtonKind { Normal, Primary, Success, Danger }

/// <summary>Uygulama genelindeki renk ve yazı tipleri.</summary>
public static class Theme
{
    public static readonly Color Primary = Color.FromArgb(31, 78, 121);
    public static readonly Color PrimaryLight = Color.FromArgb(225, 236, 247);
    public static readonly Color Success = Color.FromArgb(46, 125, 50);
    public static readonly Color Danger = Color.FromArgb(198, 40, 40);
    public static readonly Color Warning = Color.FromArgb(230, 108, 0);
    public static readonly Color Muted = Color.FromArgb(115, 115, 115);
    public static readonly Color Surface = Color.FromArgb(245, 247, 250);
    public static readonly Color Border = Color.FromArgb(200, 205, 212);

    public static readonly Font Base = new("Segoe UI", 9.5f);
    public static readonly Font Bold = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font Title = new("Segoe UI Semibold", 13f);
    public static readonly Font Big = new("Segoe UI Semibold", 20f);
    public static readonly Font Mono = new("Consolas", 9.5f);
}

/// <summary>ComboBox öğesi: değer + görünen metin.</summary>
public sealed record Option<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Kodla form oluştururken tekrar eden kontrol kalıpları.</summary>
public static class Ui
{
    public static Button Button(string text, EventHandler onClick, ButtonKind kind = ButtonKind.Normal)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(92, 32),
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(3),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };

        (button.BackColor, button.ForeColor) = kind switch
        {
            ButtonKind.Primary => (Theme.Primary, Color.White),
            ButtonKind.Success => (Theme.Success, Color.White),
            ButtonKind.Danger => (Theme.Danger, Color.White),
            _ => (Color.White, Color.FromArgb(40, 40, 40))
        };
        button.FlatAppearance.BorderColor = kind == ButtonKind.Normal ? Theme.Border : button.BackColor;
        button.Click += onClick;
        return button;
    }

    /// <summary>Üstte duran buton çubuğu.</summary>
    public static FlowLayoutPanel Toolbar(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(6, 6, 6, 4),
            WrapContents = true,
            BackColor = Theme.Surface
        };
        panel.Controls.AddRange(controls);
        return panel;
    }

    /// <summary>Araç çubuğunda dikey ayırıcı.</summary>
    public static Control Separator() => new Label { Width = 1, Height = 28, BackColor = Theme.Border, Margin = new Padding(6, 5, 6, 3) };

    public static Label ToolbarLabel(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 10, 2, 3) };

    /// <summary>"Etiket : kontrol" satırlarından oluşan iki sütunlu düzen.</summary>
    public static TableLayoutPanel Fields(int labelWidth = 170)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Padding = new Padding(14, 12, 14, 6)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    public static T AddRow<T>(this TableLayoutPanel table, string label, T control) where T : Control
    {
        var row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) }, 0, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new Padding(3, 4, 3, 4);
        table.Controls.Add(control, 1, row);
        return control;
    }

    /// <summary>İki sütunu kaplayan satır (açıklama, onay kutusu vb.).</summary>
    public static T AddWide<T>(this TableLayoutPanel table, T control) where T : Control
    {
        var row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Margin = new Padding(3, 6, 3, 6);
        table.Controls.Add(control, 0, row);
        table.SetColumnSpan(control, 2);
        return control;
    }

    public static TextBox Text(int maxLength = 100, bool password = false, bool multiline = false, int lines = 3) => new()
    {
        MaxLength = maxLength,
        UseSystemPasswordChar = password,
        Multiline = multiline,
        Height = multiline ? 18 * lines + 8 : 27,
        ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None
    };

    public static NumericUpDown Money(decimal max = 999_999_999_999m, decimal min = 0m) => new()
    {
        DecimalPlaces = 2,
        ThousandsSeparator = true,
        Minimum = min,
        Maximum = max,
        Increment = 100,
        TextAlign = HorizontalAlignment.Right
    };

    public static NumericUpDown Number(decimal min, decimal max, int decimals = 0, decimal increment = 1) => new()
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Increment = increment,
        TextAlign = HorizontalAlignment.Right
    };

    public static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList };

    public static DateTimePicker Date(DateTime? value = null) => new()
    {
        Format = DateTimePickerFormat.Short,
        Value = value ?? DateTime.Today
    };

    public static Label Hint(string text, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(560, 0),
        ForeColor = color ?? Theme.Muted
    };

    /// <summary>Form başlığı şeridi.</summary>
    public static Label Header(string text, string? subtitle = null)
    {
        var label = new Label
        {
            Text = subtitle is null ? text : $"{text}{Environment.NewLine}{subtitle}",
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = subtitle is null ? 44 : 62,
            Padding = new Padding(14, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.Title,
            ForeColor = Color.White,
            BackColor = Theme.Primary
        };
        return label;
    }

    /// <summary>Alt kısımdaki Kaydet / İptal düğmeleri.</summary>
    public static FlowLayoutPanel DialogButtons(Form form, string okText, EventHandler onOk, out Button okButton)
    {
        var cancel = Button("İptal", (_, _) => { form.DialogResult = DialogResult.Cancel; form.Close(); });
        okButton = Button(okText, onOk, ButtonKind.Primary);

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = Theme.Surface
        };
        panel.Controls.Add(cancel);
        panel.Controls.Add(okButton);
        form.CancelButton = cancel;
        return panel;
    }

    /// <summary>
    /// Yerleşimi tek yerde kurar: <paramref name="fill"/> ortayı kaplar, <paramref name="tops"/> yukarıdan aşağı,
    /// <paramref name="bottoms"/> aşağıdan yukarı sıralanır. (WinForms, yerleşimi Z sırasına göre yaptığı için ekleme sırası önemlidir.)
    /// </summary>
    public static void Layout(Control parent, Control? fill, Control[] tops, params Control[] bottoms)
    {
        if (fill is not null)
        {
            fill.Dock = DockStyle.Fill;
            parent.Controls.Add(fill);
        }
        for (var i = tops.Length - 1; i >= 0; i--)
        {
            tops[i].Dock = DockStyle.Top;
            parent.Controls.Add(tops[i]);
        }
        for (var i = bottoms.Length - 1; i >= 0; i--)
        {
            bottoms[i].Dock = DockStyle.Bottom;
            parent.Controls.Add(bottoms[i]);
        }
    }

    // ---------- ComboBox yardımcıları ----------

    public static void SetOptions<T>(this ComboBox combo, IEnumerable<T> items, Func<T, string> text)
    {
        combo.BeginUpdate();
        combo.Items.Clear();
        foreach (var item in items)
            combo.Items.Add(new Option<T>(item, text(item)));
        combo.EndUpdate();
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    public static bool TryGetSelected<T>(this ComboBox combo, out T value)
    {
        if (combo.SelectedItem is Option<T> option)
        {
            value = option.Value;
            return true;
        }
        value = default!;
        return false;
    }

    public static T GetSelected<T>(this ComboBox combo, string fieldName) =>
        combo.TryGetSelected<T>(out var value) ? value : throw new ValidationException($"{fieldName} seçilmelidir.");

    public static void SelectWhere<T>(this ComboBox combo, Func<T, bool> predicate)
    {
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is Option<T> option && predicate(option.Value))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    // ---------- Dönüşümler ----------

    public static DateOnly ToDateOnly(this DateTimePicker picker) => DateOnly.FromDateTime(picker.Value.Date);

    public static void SetDate(this DateTimePicker picker, DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);
        if (value < picker.MinDate) value = picker.MinDate;
        if (value > picker.MaxDate) value = picker.MaxDate;
        picker.Value = value;
    }

    public static string? NullIfEmpty(this TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();

    /// <summary>Boş bırakılabilen ondalık alanı okur (Türkçe biçim: 12.500,75).</summary>
    public static decimal? ParseOptionalDecimal(this TextBox box, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(box.Text)) return null;
        if (decimal.TryParse(box.Text.Trim(), System.Globalization.NumberStyles.Number,
                             System.Globalization.CultureInfo.CurrentCulture, out var value))
            return value;
        throw new ValidationException($"{fieldName} sayısal bir değer olmalıdır (ör. 25.000,00).");
    }
}
