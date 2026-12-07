using System;
using System.Windows.Forms;

// 系统 MessageBox 的替身：按钮文字跟随界面语言（英文界面不会出现"确定/是/否"）。
// 提供与 MessageBox.Show 相同的常用重载，返回 DialogResult。
public static class UiBox
{
    public static DialogResult Show(string text, string caption)
    {
        return Core(null, text, caption, MessageBoxButtons.OK);
    }

    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons)
    {
        return Core(null, text, caption, buttons);
    }

    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        return Core(null, text, caption, buttons);
    }

    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
    {
        return Core(null, text, caption, buttons);
    }

    public static DialogResult Show(IWin32Window owner, string text, string caption)
    {
        return Core(owner, text, caption, MessageBoxButtons.OK);
    }

    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons)
    {
        return Core(owner, text, caption, buttons);
    }

    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        return Core(owner, text, caption, buttons);
    }

    private static DialogResult Core(IWin32Window owner, string text, string caption, MessageBoxButtons buttons)
    {
        bool ask = buttons == MessageBoxButtons.YesNo || buttons == MessageBoxButtons.YesNoCancel;
        string ok = ask ? I18n.L("是", "Yes") : (buttons == MessageBoxButtons.OKCancel ? I18n.L("确定", "OK") : I18n.L("确定", "OK"));
        string cancel = ask ? I18n.L("否", "No") : I18n.L("取消", "Cancel");
        using (var dlg = new ApplyDialog(caption ?? "", "", text ?? "", ok, cancel, !ask, DialogResult.No))
        {
            DialogResult r = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            if (!ask) return DialogResult.OK;
            return r == DialogResult.OK ? DialogResult.Yes : DialogResult.No;
        }
    }
}
