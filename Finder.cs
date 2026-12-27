using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
class Entry
{
    public string path, name, date, key, parent, size, type;
    public Entry(string row)
    {
        var a = row.Split('\t');
        path = a[0];
        name = Path.GetFileName(path);
        date = a[2];
        long b = long.Parse(a[1]);
        size = b < 0             ? ""
               : b >= 1073741824 ? (b / 1073741824d).ToString("0.##") + " GB"
               : b >= 1048576    ? (b / 1048576d).ToString("0.##") + " MB"
                                 : Math.Ceiling(b / 1024d) + " KB";
        string ext = Path.GetExtension(name).ToLowerInvariant();
        type = b < 0 ? "文件夹"
               : ("|.mp4|.mov|.avi|.mkv|.mpg|.mpeg|.wmv|.m4v|.flv|.webm|.mts|.mxf|.vob|")
                       .Contains("|" + ext + "|")
                   ? "视频"
                   : "其他";
        key = Norm(name);
        parent = Norm(Path.GetDirectoryName(path));
    }
    public static string Norm(string s)
    {
        return s.ToUpperInvariant().Replace(" ", "").Replace("_", "").Replace("-", "").Replace("－", "");
    }
    public int Rank(string[] words)
    {
        int r = 0;
        foreach (string w in words)
        {
            int i = key.IndexOf(w, StringComparison.Ordinal);
            if (i < 0)
            {
                if (!parent.Contains(w))
                    return 99;
                r += 8;
                continue;
            }
            int end = i + w.Length;
            if (char.IsDigit(w[w.Length - 1]) && ((end < key.Length && char.IsDigit(key[end])) ||
                                                  (i > 0 && char.IsDigit(key[i - 1]) && char.IsDigit(w[0]))))
                r += 4;
            else if (i > 0 && !(i <= 3 && key.Take(i).All(char.IsLetter)))
                r += 2;
        }
        return r;
    }
}
partial class Finder : Form
{
    QueryBox q = new QueryBox();
    ComboBox kind = new ComboBox(), source = new ComboBox();
    ListView list = new ListView();
    Label status = new Label(), detail = new Label(), count = new Label();
    Button refresh, locate, preview, copyFiles, copyPaths, selectAll;
    List<Entry> data = new List<Entry>();
    Dictionary<string, string> notes = new Dictionary<string, string>(Indexer.Paths);
    readonly object scanLock = new object();
    System.Threading.CancellationTokenSource pendingScan;
    bool choosingSource;
    bool changingSelection;
    class QueryBox : TextBox
    {
        public bool composing;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10D)
                composing = true;
            base.WndProc(ref m);
            if (m.Msg == 0x10E)
                composing = false;
        }
    }
    string submitted = "";
    void Submit()
    {
        if (q.composing)
            return;
        submitted = q.Text.Trim();
        Search();
        q.Focus();
    }
    void Pending()
    {
        if (list.Items.Count > 0)
            list.Items.Clear();
        ShowSelection();
        count.Text = "等待搜索";
        detail.Text = "输入编号或标题，按回车或点击“搜索”。";
    }
    static Color teal = Color.FromArgb(0, 111, 103);
    void Put(Control c, int x, int y, int w, int h, bool stretch = false)
    {
        c.SetBounds(x, y, w, h);
        Controls.Add(c);
        if (stretch)
            c.Anchor |= AnchorStyles.Right;
    }
    Button Btn(string title, int x, int y, int width, Action act, bool primary = false)
    {
        var b =
            new Button { Text = title, FlatStyle = FlatStyle.Flat, BackColor = primary ? teal : Color.White,
                         ForeColor = primary ? Color.White : teal, Cursor = Cursors.Hand };
        b.FlatAppearance.BorderColor = teal;
        b.Click += (s, e) => act();
        Put(b, x, y, width, 36);
        return b;
    }
    public Finder()
    {
        Text = "素材快找   |   本地素材检索";
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(243, 247, 248);
        ForeColor = Color.FromArgb(27, 49, 61);
        Icon = SystemIcons.Application;
        ClientSize = new Size(1100, 665);
        MinimumSize = new Size(1000, 605);
        StartPosition = FormStartPosition.CenterScreen;
        var mark = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
        Put(mark, 25, 18, 32, 32);
        mark.Disposed += (s, e) => mark.Image.Dispose();
        Put(new Label { Text = "素材快找", Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
                        ForeColor = teal },
            61, 15, 110, 40);
        Put(new Label { Text = "输入编号或标题后按回车，如 A001 海报",
                        TextAlign = ContentAlignment.MiddleLeft },
            174, 16, 365, 36);
        Btn("管理目录", 608, 16, 116, ManageFolders).Anchor = AnchorStyles.Top | AnchorStyles.Right;
        refresh = Btn("更新索引  F5", 935, 16, 140, () => Scan());
        refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        q.Font = new Font(Font.FontFamily, 15);
        Put(q, 26, 70, 420, 38, true);
        Btn("搜索", 456, 70, 90, Submit, true).Anchor = AnchorStyles.Top | AnchorStyles.Right;
        kind.Items.AddRange(new[] { "全部类型", "视频", "文件夹", "其他" });
        source.Items.Add("全部位置");
        source.Items.AddRange(Indexer.roots);
        Put(kind, 562, 74, 125, 32);
        Put(source, 700, 74, 375, 32);
        foreach (var c in new[] { kind, source })
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.SelectedIndex = 0;
            c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            c.SelectedIndexChanged += (s, e) =>
            {
                if (!choosingSource)
                    Search();
            };
        }
        Put(count, 25, 122, 300, 29);
        Put(status, 330, 122, 745, 29, true);
        status.TextAlign = ContentAlignment.TopRight;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.MultiSelect = true;
        list.HideSelection = false;
        list.ShowItemToolTips = true;
        list.BorderStyle = BorderStyle.FixedSingle;
        foreach (var t in new[] { "文件名", "大小", "修改时间", "所在文件夹" })
            list.Columns.Add(t);
        Put(list, 25, 151, 1050, 378, true);
        list.Anchor |= AnchorStyles.Bottom;
        list.Resize += (s, e) => Columns();
        Columns();
        Put(detail, 25, 539, 1050, 48, true);
        detail.AutoEllipsis = true;
        detail.Anchor = AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
        list.SelectedIndexChanged += (s, e) => ShowSelection();
        list.DoubleClick += (s, e) => Use(0);
        list.ItemDrag += DragOriginal;
        Put(new Label { Text = "从空白处拖动框选，或按 Ctrl 点选", ForeColor = teal,
                        TextAlign = ContentAlignment.MiddleRight },
            817, 608, 258, 36);
        Controls[Controls.Count - 1].Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        locate = Btn("定位原件", 25, 608, 116, () => Use(0));
        copyFiles = Btn("复制文件", 151, 608, 140, () => Use(1), true);
        copyPaths = Btn("复制路径", 301, 608, 110, () => Use(2));
        preview = Btn("打开预览", 421, 608, 106, () => Use(3));
        selectAll = Btn("全选", 537, 608, 75, SelectResults);
        foreach (var b in new[] { locate, copyFiles, copyPaths, preview, selectAll,
                                  Btn("索引详情", 622, 608, 100, Info) })
            b.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        ShowSelection();
        KeyPreview = true;
        KeyDown += (s, e) =>
        {
            if (q.composing)
                return;
            if (list.Focused && e.KeyData == (Keys.Control | Keys.A))
                SelectResults();
            else if (list.Focused && e.KeyData == (Keys.Control | Keys.C))
                Use(1);
            else if (e.KeyCode == Keys.Enter)
            {
                if (q.Focused)
                    Submit();
                else if (list.Focused)
                    Use(0);
                else
                    return;
            }
            else if (e.KeyCode == Keys.F5)
                Scan();
            else if (e.Control && e.KeyCode == Keys.F)
            {
                q.Focus();
                q.SelectAll();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                q.Clear();
                q.Focus();
            }
            else if (e.KeyCode == Keys.Down && q.Focused && list.Items.Count > 0)
            {
                list.Focus();
                list.Items[0].Focused = true;
            }
            else
                return;
            e.SuppressKeyPress = true;
        };
        q.TextChanged += (s, e) =>
        {
            submitted = "";
            Pending();
        };
        Setup();
        Height = Math.Min(Height, Screen.PrimaryScreen.WorkingArea.Height);
        Shown += (s, e) =>
        {
            q.Focus();
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1)
            {
                q.Text = args[1];
                q.SelectAll();
                submitted = q.Text.Trim();
            }
            if (Indexer.LoadError != null)
                MessageBox.Show(this, Indexer.LoadError);
            UpdateIndex(Indexer.roots, true);
        };
        FormClosing += (s, e) =>
        {
            if (pendingScan != null)
                pendingScan.Cancel();
        };
    }
    void Columns()
    {
        list.Columns[0].Width = (list.Width - 288) * 55 / 100;
        list.Columns[1].Width = 98;
        list.Columns[2].Width = 160;
        list.Columns[3].Width = list.Width - 288 - list.Columns[0].Width;
    }
    void ManageFolders()
    {
        var old = Indexer.roots;
        using (var dlg = new RootManager(this))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK || old == Indexer.roots)
                return;
        }
        string[] roots = Indexer.roots;
        var added = roots.Except(old, Indexer.Paths).ToArray();
        var removed = old.Except(roots, Indexer.Paths).ToArray();
        foreach (string path in removed)
            notes.Remove(path);
        choosingSource = true;
        source.Items.Clear();
        source.Items.Add("全部位置");
        source.Items.AddRange(roots);
        source.SelectedIndex = 0;
        choosingSource = false;
        var affected =
            roots.Where(r => !refresh.Enabled || added.Concat(removed).Any(p => Indexer.Under(p, r)));
        var work = added.Concat(affected).Distinct(Indexer.Paths).ToArray();
        data.Clear();
        Search();
        UpdateIndex(work, true);
    }
    static List<Entry> ReadIndex(string[] roots, System.Threading.CancellationToken stop)
    {
        var entries = new List<Entry>();
        var seen = new HashSet<string>(Indexer.Paths);
        foreach (string root in roots)
        {
            foreach (string row in Indexer.Read(root))
            {
                stop.ThrowIfCancellationRequested();
                var entry = new Entry(row);
                if (seen.Add(entry.path))
                    entries.Add(entry);
            }
        }
        return entries;
    }
    void Scan()
    {
        if (refresh.Enabled)
            UpdateIndex(Indexer.roots, false);
    }
    async void UpdateIndex(string[] work, bool loadFirst)
    {
        if (pendingScan != null)
            pendingScan.Cancel();
        var cts = new System.Threading.CancellationTokenSource();
        pendingScan = cts;
        var stop = cts.Token;
        var roots = Indexer.roots;
        refresh.Enabled = false;
        try
        {
            if (loadFirst)
            {
                status.Text = "正在读取本地索引…";
                var cached = await Task.Run(() => ReadIndex(roots, stop), stop);
                stop.ThrowIfCancellationRequested();
                data = cached;
                Search(true);
            }
            for (int i = 0; i < work.Length; i++)
            {
                var path = work[i];
                status.Text = "后台更新 " + (i + 1) + "/" + work.Length + "   " + path;
                notes[path] = "正在更新";
                try
                {
                    var report = await Task.Run(
                        () =>
                        {
                            lock (scanLock)
                            {
                                return Indexer.Scan(path, roots, stop);
                            }
                        },
                        stop);
                    stop.ThrowIfCancellationRequested();
                    notes[path] = report;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    notes[path] = ex.Message;
                }
            }
            if (work.Length > 0)
            {
                var fresh = await Task.Run(() => ReadIndex(roots, stop), stop);
                stop.ThrowIfCancellationRequested();
                data = fresh;
                Search(true);
            }
            bool issues = roots.Any(p => notes.ContainsKey(p) && !Regex.IsMatch(notes[p], @"^\d+ 项$"));
            status.Text = roots.Length == 0 ? "点击“管理目录”添加检索位置"
                                            : roots.Length + " 个位置   ·   已索引 " + data.Count +
                                                  " 项   ·   " + DateTime.Now.ToString("HH:mm") +
                                                  (issues ? "   部分未更新，请查看索引详情" : "   更新完成");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!stop.IsCancellationRequested)
                status.Text = "更新失败，请按 F5 重试。" + ex.Message;
        }
        finally
        {
            if (pendingScan == cts)
            {
                pendingScan = null;
                if (!IsDisposed)
                    refresh.Enabled = true;
            }
            cts.Dispose();
        }
    }
    void Info()
    {
        MessageBox.Show(
            Indexer.roots.Length == 0
                ? "请先在“管理目录”中添加位置。"
                : string.Join(
                      "\r\n\r\n",
                      Indexer.roots.Select(r => r + "    " + (notes.ContainsKey(r) ? notes[r] : "等待更新"))),
            "索引详情");
    }
    void Search(bool preserve = false)
    {
        if (submitted.Length == 0)
        {
            Pending();
            return;
        }
        var words = Regex.Split(submitted, @"\s+").Select(Entry.Norm).Where(x => x.Length > 0).ToArray();
        string filter = kind.Text;
        string scope = source.SelectedIndex > 0 ? source.Text : null;
        var results = data.Where(x => (kind.SelectedIndex == 0 || filter == x.type) &&
                                      (scope == null || Indexer.Under(x.path, scope)))
                          .Select(x => new { v = x, r = x.Rank(words) })
                          .Where(x => x.r < 99)
                          .ToList();
        if (words.Length == 0)
        {
            Pending();
            return;
        }
        count.Text = (words.Length == 0 ? "最近修改" : "找到 " + results.Count + " 项") +
                     (results.Count > 500 ? "   ·   显示前 500 项" : "");
        var previous =
            preserve && list.Items.Count > 0
                ? new HashSet<string>(SelectedEntries().Select(x => x.path), StringComparer.OrdinalIgnoreCase)
                : null;
        changingSelection = true;
        list.BeginUpdate();
        list.Items.Clear();
        detail.Text = "";
        foreach (var t in results.OrderBy(x => x.r)
                     .ThenBy(x => words.Length == 0 || x.v.type == "视频" ? 0 : 1)
                     .ThenByDescending(x => x.v.date, StringComparer.Ordinal)
                     .Take(500))
        {
            var x = t.v;
            list.Items.Add(new ListViewItem(new[] { x.name, x.size, x.date, Path.GetDirectoryName(x.path) }) {
                ImageIndex = 0, Tag = x,
                ToolTipText = x.name + "\r\n" + x.size + "   " + x.date + "\r\n" + x.path,
                ForeColor = x.type == "文件夹" ? teal : ForeColor
            });
        }
        list.EndUpdate();
        if (previous != null)
        {
            foreach (ListViewItem item in list.Items)
                if (previous.Contains(((Entry)item.Tag).path))
                    item.Selected = true;
            if (list.SelectedItems.Count > 0)
                list.SelectedItems[0].EnsureVisible();
        }
        else if (list.Items.Count > 0)
            list.Items[0].Selected = true;
        changingSelection = false;
        ShowSelection();
        if (list.Items.Count == 0)
            detail.Text = "没有匹配项，请检查筛选条件或按 F5 更新索引。";
    }
    Entry[] SelectedEntries()
    {
        return list.SelectedItems.Cast<ListViewItem>().Select(item => (Entry)item.Tag).ToArray();
    }
    void SelectResults()
    {
        if (list.Items.Count == 0)
            return;
        changingSelection = true;
        list.BeginUpdate();
        try
        {
            foreach (ListViewItem item in list.Items)
                item.Selected = true;
        }
        finally
        {
            list.EndUpdate();
            changingSelection = false;
        }
        list.Focus();
        ShowSelection();
    }
    void ShowSelection()
    {
        if (changingSelection)
            return;
        int n = list.SelectedItems.Count;
        locate.Enabled = preview.Enabled = n == 1;
        copyFiles.Enabled = copyPaths.Enabled = n > 0;
        selectAll.Enabled = list.Items.Count > 0;
        copyFiles.Text = n > 1 ? "复制所选 (" + n + ")" : "复制文件";
        if (n == 0)
        {
            detail.Text = "从空白处按住鼠标左键拖动框选，或按住 Ctrl 逐个点选。";
            return;
        }
        if (n == 1)
        {
            var x = (Entry)list.SelectedItems[0].Tag;
            detail.Text = x.size + "   " + x.path;
            return;
        }
        int folders = SelectedEntries().Count(x => x.type == "文件夹");
        detail.Text = "已选 " + n + " 项" +
                      (folders > 0 ? "，含 " + folders +
                                         " 个文件夹。复制文件夹时会包含其中所有内容，已选子项不重复复制。"
                                   : "。拖动任一选中项或按 Ctrl+C 即可一起复制。") +
                      "\r\n按 Ctrl 点击可增减选择，按 Shift 点击可连续选择。";
    }
    static string[] TransferPaths(Entry[] entries)
    {
        var folders = new HashSet<string>(entries.Where(x => x.type == "文件夹").Select(x => x.path),
                                          StringComparer.OrdinalIgnoreCase);
        return entries.Select(x => x.path)
            .Where(path =>
                   {
                       if (folders.Count > 0)
                           for (string p = Path.GetDirectoryName(path); p != null;
                                p = Path.GetDirectoryName(p))
                               if (folders.Contains(p))
                                   return false;
                       return true;
                   })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
    static bool Accessible(string[] paths)
    {
        string missing = paths.FirstOrDefault(p => !File.Exists(p) && !Directory.Exists(p));
        if (missing == null)
            return true;
        MessageBox.Show("无法访问以下原件，本次操作已取消。请检查磁盘或按 F5 更新索引。\r\n" + missing);
        return false;
    }
    static DataObject CopyData(string[] paths)
    {
        var files = new System.Collections.Specialized.StringCollection();
        files.AddRange(paths);
        var payload = new DataObject();
        payload.SetFileDropList(files);
        payload.SetData("Preferred DropEffect", false,
                        new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        return payload;
    }
    void DragOriginal(object sender, ItemDragEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        var item = e.Item as ListViewItem;
        if (item == null || item.ListView != list)
            return;
        var selected = item.Selected ? SelectedEntries() : new[] { (Entry)item.Tag };
        try
        {
            var paths = TransferPaths(selected);
            if (paths.Length > 0 && Accessible(paths))
                list.DoDragDrop(CopyData(paths), DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法拖出文件，请使用复制文件按钮。\r\n" + ex.Message);
        }
    }
    void Use(int mode)
    {
        var selected = SelectedEntries();
        if (selected.Length == 0)
            return;
        try
        {
            if (mode == 2)
            {
                Clipboard.SetText(string.Join(Environment.NewLine, selected.Select(v => v.path)));
                status.Text = "已复制 " + selected.Length + " 条完整路径";
                return;
            }
            if (mode == 1)
            {
                var paths = TransferPaths(selected);
                if (!Accessible(paths))
                    return;
                Clipboard.SetDataObject(CopyData(paths), true, 5, 80);
                status.Text = "已复制 " + paths.Length + " 项，可按 Ctrl+V 粘贴";
                return;
            }
            if (selected.Length != 1 || !Accessible(new[] { selected[0].path }))
                return;
            var x = selected[0];
            if (mode == 0)
                Process.Start("explorer.exe", "/select,\"" + x.path + "\"");
            if (mode == 3)
            {
                if (x.type == "视频" ||
                    Regex.IsMatch(x.name, @"\.(png|jpg|jpeg|bmp|gif|webp|wav|mp3)$", RegexOptions.IgnoreCase))
                    Process.Start(x.path);
                else
                    Use(0);
            }
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message);
        }
    }
    [STAThread]
    static void Main()
    {
        using (var mutex = new System.Threading.Mutex(false, "Local\\SucaikuaiZhao_Public"))
        {
            if (!mutex.WaitOne(0))
            {
                MessageBox.Show("素材快找已在运行，请从任务栏打开。");
                return;
            }
            Application.EnableVisualStyles();
            Application.Run(new Finder());
        }
    }
}
