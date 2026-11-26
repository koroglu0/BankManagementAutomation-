using BankManagement.UI.Forms;

namespace BankManagement.UI.Infrastructure;

/// <summary>Formların ana pencere içinde (MDI) açılması. Aynı anahtarla açık form varsa öne getirilir.</summary>
public static class Nav
{
    public static MainForm? Main { get; set; }

    public static void Open(string key, Func<Form> create)
    {
        if (Main is null)
        {
            using var form = create();
            form.ShowDialog();
            return;
        }
        Main.ShowChild(key, create);
    }
}
