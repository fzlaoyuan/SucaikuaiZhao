using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Collections.Generic;

partial class Finder
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Factory
    {
        [PreserveSig]
        int GetImage(Size size, uint flags, out IntPtr bitmap);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id,
                                                  [MarshalAs(UnmanagedType.Interface)] out Factory factory);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    static Bitmap Preview(string path)
    {
        Bitmap result = new Bitmap(156, 100);
        using (var g = Graphics.FromImage(result))
        {
            g.Clear(Color.White);
            Factory f = null;
            IntPtr h = IntPtr.Zero;
            try
            {
                Guid id = typeof(Factory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out f) == 0 &&
                    f.GetImage(new Size(156, 156), 0, out h) == 0 && h != IntPtr.Zero)
                {
                    using (var b = Image.FromHbitmap(h))
                    {
                        double scale = Math.Min(156d / b.Width, 100d / b.Height);
                        int w = Math.Max(1, (int)(b.Width * scale)),
                            height = Math.Max(1, (int)(b.Height * scale));
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(b, (156 - w) / 2, (100 - height) / 2, w, height);
                        return result;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (h != IntPtr.Zero)
                    DeleteObject(h);
                if (f != null)
                    Marshal.ReleaseComObject(f);
            }
            TextRenderer.DrawText(g, Path.GetExtension(path).ToUpperInvariant(), SystemFonts.MessageBoxFont,
                                  new Rectangle(0, 0, 156, 100), teal,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        return result;
    }
    ImageList thumbs = new ImageList { ImageSize = new Size(156, 100), ColorDepth = ColorDepth.Depth32Bit };
    Timer pulse = new Timer { Interval = 300 };
    List<ListViewItem> owners = new List<ListViewItem>();
    Button toggle;
    bool busy;
    string pref = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                               "SucaikuaiZhao", "list.txt");
    void Setup()
    {
        var blank = new Bitmap(156, 100);
        using (var g = Graphics.FromImage(blank))
        {
            g.Clear(Color.WhiteSmoke);
            g.DrawString("···", Font, Brushes.Gray, 70, 40);
        }
        thumbs.Images.Add(blank);
        list.LargeImageList = thumbs;
        var force = thumbs.Handle;
        blank.Dispose();
        toggle = Btn("", 795, 16, 128, () => SetMode(list.View != View.LargeIcon, true));
        toggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        SetMode(!File.Exists(pref), false);
        pulse.Tick += (s, e) => NextThumb();
        FormClosed += (s, e) =>
        {
            pulse.Dispose();
            thumbs.Dispose();
        };
    }
    void SetMode(bool grid, bool save)
    {
        list.View = grid ? View.LargeIcon : View.Details;
        if (grid)
            SendMessage(list.Handle, 0x1035, IntPtr.Zero, new IntPtr((157 << 16) | 194));
        else
            Columns();
        toggle.Text = grid ? "切换到列表" : "切换到缩略图";
        pulse.Enabled = grid;
        if (list.SelectedItems.Count > 0)
            list.SelectedItems[0].EnsureVisible();
        if (save)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(pref));
                if (grid)
                    File.Delete(pref);
                else
                    File.WriteAllText(pref, "list");
            }
            catch
            {
            }
    }
    void NextThumb()
    {
        if (busy || submitted.Length == 0 || WindowState == FormWindowState.Minimized ||
            list.View != View.LargeIcon)
            return;
        pulse.Interval = 350;
        var area = list.ClientRectangle;
        var visible = new List<ListViewItem>();
        foreach (ListViewItem item in list.Items)
        {
            var rect = item.Bounds;
            if (rect.Top >= area.Bottom)
                break;
            if (rect.IntersectsWith(area))
                visible.Add(item);
        }
        var target = visible.FirstOrDefault(i => i.ImageIndex <= 0);
        if (target == null)
            return;
        int slot = owners.FindIndex(i => i.ListView == null || !visible.Contains(i));
        if (slot < 0)
            slot = owners.Count;
        if (slot >= 128)
            return;
        busy = true;
        string path = ((Entry)target.Tag).path;
        Task.Factory.StartNew(() => Preview(path))
            .ContinueWith(
                t =>
                {
                    busy = false;
                    if (t.IsFaulted)
                        return;
                    using (var bmp = t.Result)
                    {
                        if (IsDisposed || target.ListView != list || list.View != View.LargeIcon)
                            return;
                        if (slot == owners.Count)
                        {
                            thumbs.Images.Add(bmp);
                            owners.Add(target);
                        }
                        else
                        {
                            if (owners[slot].ListView == list)
                                owners[slot].ImageIndex = 0;
                            thumbs.Images[slot + 1] = bmp;
                            owners[slot] = target;
                        }
                        target.ImageIndex = slot + 1;
                        pulse.Interval = 45;
                    }
                },
                TaskScheduler.FromCurrentSynchronizationContext());
    }
}
