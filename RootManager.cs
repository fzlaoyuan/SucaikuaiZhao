using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

sealed class RootManager : Form
{
    readonly ComboBox input = new ComboBox();
    readonly ListBox places = new ListBox();
    readonly Label caption = new Label(), notice = new Label();
    readonly Button remove;
    readonly Color teal = Color.FromArgb(0, 111, 103);
    public string[] SelectedPaths
    {
        get {
            return places.Items.Cast<string>().ToArray();
        }
    }

    Button ActionButton(string title, int x, int y, int width, Action run, bool main = false)
    {
        var button =
            new Button { Text = title, FlatStyle = FlatStyle.Flat, BackColor = main ? teal : Color.White,
                         ForeColor = main ? Color.White : teal, Cursor = Cursors.Hand };
        button.FlatAppearance.BorderColor = teal;
        button.SetBounds(x, y, width, 36);
        button.Click += (s, e) => run();
        Controls.Add(button);
        return button;
    }

    public RootManager(Form parent)
    {
        Text = "素材快找  ·  管理目录";
        Icon = parent.Icon;
        Font = parent.Font;
        BackColor = parent.BackColor;
        ForeColor = parent.ForeColor;
        ClientSize = new Size(692, 521);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(new Label { Text = "添加盘符或文件夹",
                                 Font = new Font(Font.FontFamily, 14, FontStyle.Bold), ForeColor = teal,
                                 Bounds = new Rectangle(22, 17, 360, 33) });
        Controls.Add(
            new Label { Text = @"下拉选择盘符，或输入完整路径（如 D:\Assets）。只选素材文件夹，更新会更快。",
                        Bounds = new Rectangle(24, 56, 650, 26) });
        input.SetBounds(25, 92, 412, 30);
        input.Items.AddRange(Directory.GetLogicalDrives());
        input.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && !input.DroppedDown)
            {
                AddInput();
                e.SuppressKeyPress = true;
            }
        };
        Controls.Add(input);
        ActionButton("浏览文件夹", 449, 87, 108, Browse);
        ActionButton("加入列表", 567, 87, 100, () => AddInput(), true);
        notice.SetBounds(24, 134, 646, 28);
        notice.AutoEllipsis = true;
        caption.SetBounds(24, 174, 500, 26);
        caption.ForeColor = teal;
        places.SetBounds(25, 202, 642, 219);
        places.IntegralHeight = false;
        places.ItemHeight = 24;
        places.HorizontalScrollbar = true;
        places.BorderStyle = BorderStyle.FixedSingle;
        places.Items.AddRange(Indexer.roots);
        Controls.AddRange(new Control[] { notice, caption, places });
        remove = ActionButton("移除选中", 25, 463, 108, RemoveSelected);
        places.SelectedIndexChanged += (s, e) => remove.Enabled = places.SelectedIndex >= 0;
        Controls.Add(
            new Label { Text = "移除只改变检索范围，原件保留在原位置。已包含的子目录仍可通过上级目录检索。",
                        Bounds = new Rectangle(24, 429, 645, 27) });
        CancelButton = ActionButton("取消", 434, 463, 90, () => DialogResult = DialogResult.Cancel);
        ActionButton("保存并更新", 536, 463, 131, Save, true);
        Notice("添加后会同时检索所有子文件夹，重叠的结果只显示一次。", false);
        Shown += (s, e) => input.Focus();
    }
    void Notice(string text, bool error)
    {
        notice.Text = text;
        notice.ForeColor = error ? Color.Firebrick : teal;
        caption.Text = "检索目录  ·  " + places.Items.Count + " 个位置";
        remove.Enabled = places.SelectedIndex >= 0;
    }
    void Browse()
    {
        using (var dialog = new FolderBrowserDialog { Description = "选择素材所在的盘或文件夹",
                                                      ShowNewFolderButton = false })
        {
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                input.Text = dialog.SelectedPath;
                AddInput();
            }
        }
    }
    bool AddInput()
    {
        try
        {
            string path = Indexer.Normalize(input.Text);
            int index = Array.FindIndex(SelectedPaths, p => Indexer.Paths.Equals(p, path));
            if (index >= 0)
            {
                places.SelectedIndex = index;
                input.Text = "";
                Notice("这个位置已在列表中，无需重复添加。", false);
                return true;
            }
            if (Indexer.IsCache(path))
                throw new ArgumentException("请选择素材所在的目录，程序索引目录会自动跳过。");
            if (!Directory.Exists(path))
                throw new ArgumentException("无法访问该位置，请检查盘符是否连接、路径是否正确。");
            places.SelectedIndex = places.Items.Add(path);
            input.Text = "";
            Notice(path.Length == 3 ? "已加入整盘，首次扫描可能较久。点击“保存并更新”生效。"
                                    : "已加入列表，点击“保存并更新”生效。",
                   false);
            return true;
        }
        catch (Exception ex)
        {
            Notice(ex.Message, true);
            input.Focus();
            return false;
        }
    }
    void RemoveSelected()
    {
        int pos = places.SelectedIndex;
        if (pos < 0)
            return;
        places.Items.RemoveAt(pos);
        places.SelectedIndex = -1;
        Notice("已从列表移除。点击“保存并更新”生效，点击“取消”可放弃本次更改。", false);
    }
    void Save()
    {
        if (!string.IsNullOrWhiteSpace(input.Text) && !AddInput())
            return;
        try
        {
            if (!Indexer.roots.SequenceEqual(SelectedPaths, Indexer.Paths))
                Indexer.SaveRoots(SelectedPaths);
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            Notice("无法保存目录设置。" + ex.Message, true);
        }
    }
}
