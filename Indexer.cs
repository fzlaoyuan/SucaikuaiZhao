using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public static class Indexer
{
    static readonly string cache = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SucaikuaiZhao", "Index");
    static readonly string config = Path.Combine(cache, "检索目录.txt");
    public static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    public static string LoadError;
    public static string[] roots = LoadRoots();

    public static string Normalize(string input)
    {
        string path = input.Trim().Trim('"').Trim().Replace('/', '\\');
        if (Regex.IsMatch(path, @"^[a-zA-Z]:?$"))
            path = path.Substring(0, 1) + @":\";
        if (!Regex.IsMatch(path, @"^[a-zA-Z]:\\"))
            throw new ArgumentException(@"请填写盘符或完整路径，例如 D:\ 或 D:\Assets。");
        path = Path.GetFullPath(path);
        string root = Path.GetPathRoot(path);
        path = path.TrimEnd('\\');
        path = path.Length < root.Length ? root : path;
        return char.ToUpperInvariant(path[0]) + path.Substring(1);
    }
    public static bool Under(string file, string folder)
    {
        return file.StartsWith(folder.EndsWith("\\") ? folder : folder + "\\",
                               StringComparison.OrdinalIgnoreCase);
    }
    public static bool IsCache(string path)
    {
        return Paths.Equals(path, cache) || Under(path, cache);
    }
    static string[] LoadRoots()
    {
        try
        {
            if (File.Exists(config))
                return File.ReadAllLines(config)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(Normalize)
                    .Distinct(Paths)
                    .ToArray();
        }
        catch (Exception ex)
        {
            LoadError = "目录设置读取失败，请重新添加目录。\r\n" + ex.Message;
        }
        return new string[0];
    }
    static void WriteLines(string file, IEnumerable<string> lines)
    {
        Directory.CreateDirectory(cache);
        string tmp = file + ".tmp";
        File.WriteAllLines(tmp, lines, new UTF8Encoding(true));
        if (File.Exists(file))
            File.Replace(tmp, file, null);
        else
            File.Move(tmp, file);
    }
    public static void SaveRoots(IEnumerable<string> items)
    {
        var updated = items.Select(Normalize).Distinct(Paths).ToArray();
        WriteLines(config, updated);
        roots = updated;
    }
    static string FileName(string path)
    {
        using (var hash = System.Security.Cryptography.SHA256.Create())
        {
            string id =
                BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))
                    .Replace("-", "");
            return Path.Combine(cache, "位置_" + id + ".txt");
        }
    }
    public static IEnumerable<string> Read(string path)
    {
        string file = FileName(path);
        if (!File.Exists(file))
            return Enumerable.Empty<string>();
        return File.ReadLines(file).Where(s => Under(s, path));
    }
    static void Walk(DirectoryInfo dir, List<string> rows, List<string> errors, HashSet<string> failed,
                     HashSet<string> all, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        try
        {
            foreach (var f in dir.EnumerateFileSystemInfos())
            {
                stop.ThrowIfCancellationRequested();
                try
                {
                    if (Paths.Equals(f.FullName, cache) || Paths.Equals(f.Name, "$RECYCLE.BIN") ||
                        Paths.Equals(f.Name, "System Volume Information"))
                        continue;
                    if ((f.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    bool folder = f is DirectoryInfo;
                    rows.Add(f.FullName + "\t" + (folder ? -1 : ((FileInfo)f).Length) + "\t" +
                             f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    if (folder && !all.Contains(f.FullName))
                        Walk((DirectoryInfo)f, rows, errors, failed, all, stop);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed.Add(f.FullName);
                    errors.Add(ex.Message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            failed.Add(dir.FullName);
            errors.Add(ex.Message);
        }
    }
    static bool WasUnavailable(string file, HashSet<string> failed)
    {
        for (string p = file; p != null; p = Path.GetDirectoryName(p))
            if (failed.Contains(p))
                return true;
        return false;
    }
    public static string Scan(string root, string[] all, CancellationToken stop)
    {
        var rows = new List<string>();
        var errors = new List<string>();
        var failed = new HashSet<string>(Paths);
        Walk(new DirectoryInfo(root), rows, errors, failed, new HashSet<string>(all, Paths), stop);
        stop.ThrowIfCancellationRequested();
        string file = FileName(root);
        WriteLines(file + ".log", errors);
        if (errors.Count > 0 && rows.Count == 0)
            return "无法访问，保留旧索引";
        if (errors.Count > 0)
        {
            var seen = new HashSet<string>(rows.Select(s => s.Split('\t')[0]), Paths);
            foreach (var row in Read(root))
            {
                var path = row.Split('\t')[0];
                if (!seen.Contains(path) && WasUnavailable(path, failed))
                    rows.Add(row);
            }
        }
        stop.ThrowIfCancellationRequested();
        WriteLines(file, rows);
        return rows.Count + " 项" +
               (errors.Count > 0 ? "，跳过 " + errors.Count + " 处，部分沿用旧记录" : "");
    }
}
