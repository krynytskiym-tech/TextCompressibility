// TextCompressibility — стисливість текстових файлів.
// Курсова робота, Криницький Максим, ФЕІ-33, ЛНУ імені Івана Франка.
// Алгоритм стисливості взято з програми ZahirnyiCompressibility:
// очищення тексту (TextCleaner) і стиснення LZString.CompressToUTF16 (порт lz-string 1.4.4).
// Для кожного файлу: читання (UTF-8 / UTF-16 за BOM або Windows-1251) -> очищення -> стиснення ->
// K = (розмір − стиснутий розмір) / розмір, розміри в байтах UTF-8.
// Для групи текстів: середнє K, стандартне відхилення, rms % = STDEV / середнє · 100, мінімум і максимум.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

static class LZ
{
    // Порт lz-string 1.4.4 compressToUTF16 (той самий результат, що LZStringCSharp)
    public static string CompressToUTF16(string input)
    {
        return Compress(input, 15) + " ";
    }

    static string Compress(string uncompressed, int bitsPerChar)
    {
        if (uncompressed == null) return "";
        var dictionary = new Dictionary<string, int>();
        var toCreate = new HashSet<string>();
        string w = "";
        int enlargeIn = 2, dictSize = 3, numBits = 2;
        var data = new StringBuilder(uncompressed.Length / 3 + 16);
        int dataVal = 0, dataPosition = 0;
        int value;

        Action<int> writeBit = null;
        writeBit = delegate (int bit)
        {
            dataVal = (dataVal << 1) | bit;
            if (dataPosition == bitsPerChar - 1)
            {
                dataPosition = 0;
                data.Append((char)(dataVal + 32));
                dataVal = 0;
            }
            else dataPosition++;
        };
        Action<int, int> writeBits = delegate (int count, int v)
        {
            for (int i = 0; i < count; i++) { writeBit(v & 1); v >>= 1; }
        };

        Action<string> emitW = delegate (string ww)
        {
            if (toCreate.Contains(ww))
            {
                int c0 = ww[0];
                if (c0 < 256)
                {
                    writeBits(numBits, 0);
                    writeBits(8, c0);
                }
                else
                {
                    writeBits(numBits, 1);
                    writeBits(16, c0);
                }
                enlargeIn--;
                if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
                toCreate.Remove(ww);
            }
            else
            {
                writeBits(numBits, dictionary[ww]);
            }
            enlargeIn--;
            if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
        };

        for (int ii = 0; ii < uncompressed.Length; ii++)
        {
            string c = uncompressed[ii].ToString();
            if (!dictionary.ContainsKey(c))
            {
                dictionary[c] = dictSize++;
                toCreate.Add(c);
            }
            string wc = w + c;
            if (dictionary.ContainsKey(wc))
            {
                w = wc;
            }
            else
            {
                emitW(w);
                dictionary[wc] = dictSize++;
                w = c;
            }
        }
        if (w != "") emitW(w);

        value = 2;
        writeBits(numBits, value);

        while (true)
        {
            dataVal = (dataVal << 1);
            if (dataPosition == bitsPerChar - 1)
            {
                data.Append((char)(dataVal + 32));
                break;
            }
            else dataPosition++;
        }
        return data.ToString();
    }
}

// Результати для одного тексту
class Row
{
    public string File, Folder, Encoding;
    public long FileSize, Chars, Words, Sentences, Size, Comp;
    public double Seconds;
    public double K0 { get { return Program.K(Size, Comp); } }
}

static class Program
{
    const string ResultsDirName = "Стисливість_результати";

    // ---------- 1. Читання файлу: UTF-8 / UTF-16 (за BOM) або Windows-1251 ----------
    static readonly int[] Cp1251 = {
        0x0402,0x0403,0x201A,0x0453,0x201E,0x2026,0x2020,0x2021,0x20AC,0x2030,0x0409,0x2039,0x040A,0x040C,0x040B,0x040F,
        0x0452,0x2018,0x2019,0x201C,0x201D,0x2022,0x2013,0x2014,0x0098,0x2122,0x0459,0x203A,0x045A,0x045C,0x045B,0x045F,
        0x00A0,0x040E,0x045E,0x0408,0x00A4,0x0490,0x00A6,0x00A7,0x0401,0x00A9,0x0404,0x00AB,0x00AC,0x00AD,0x00AE,0x0407,
        0x00B0,0x00B1,0x0406,0x0456,0x0491,0x00B5,0x00B6,0x00B7,0x0451,0x2116,0x0454,0x00BB,0x0458,0x0405,0x0455,0x0457 };

    static string ReadText(string path, out string enc)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { enc = "UTF-8"; return new UTF8Encoding(false).GetString(b, 3, b.Length - 3); }
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { enc = "UTF-16LE"; return Encoding.Unicode.GetString(b, 2, b.Length - 2); }
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { enc = "UTF-16BE"; return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2); }
        try { enc = "UTF-8"; return new UTF8Encoding(false, true).GetString(b); }
        catch (DecoderFallbackException) { }
        enc = "Windows-1251";
        var sb = new StringBuilder(b.Length);
        foreach (byte x in b)
        {
            if (x < 0x80) sb.Append((char)x);
            else if (x < 0xC0) sb.Append((char)Cp1251[x - 0x80]);
            else sb.Append((char)(0x0410 + x - 0xC0));
        }
        return sb.ToString();
    }

    // ---------- 2. Очищення тексту (як TextCleaner у ZahirnyiCompressibility) ----------
    static readonly Regex RegexSpaces = new Regex(@"\s+");
    static readonly Regex Regex1 = new Regex(@"[^\s\w?!.]|[\r\n]|[ ]{2,}");
    static readonly Regex Regex2 = new Regex(@"[?!]");
    static readonly Regex Regex3 = new Regex(@"[.]{2,}");
    public static bool ExactTextCleaner = false;   // ключ /tc

    public static string Clean(string text)
    {
        string r = ExactTextCleaner ? text : RegexSpaces.Replace(text, " ");
        r = Regex1.Replace(r, string.Empty);   // прибрати все, крім букв, цифр, пробілів і . ? !
        r = Regex2.Replace(r, ".");            // ? і ! -> крапка (кінець речення)
        r = Regex3.Replace(r, string.Empty);   // багатокрапки прибрати
        return r.ToLower();
    }

    // ---------- 3. Стиснення і коефіцієнт стисливості ----------
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static long Bytes(string s) { return Utf8.GetByteCount(s); }
    static long CompBytes(string s) { return Utf8.GetByteCount(LZ.CompressToUTF16(s)); }
    public static double K(long size, long comp) { return size == 0 ? 0 : (double)(size - comp) / size; }

    static Row Process(string path, string root)
    {
        var sw = Stopwatch.StartNew();
        var row = new Row();
        string raw = ReadText(path, out row.Encoding);
        string o = Clean(raw);
        row.File = Path.GetFileName(path);
        string dir = Path.GetDirectoryName(path);
        row.Folder = dir.Length > root.Length ? dir.Substring(root.Length).TrimStart('\\', '/') : "";
        row.Chars = o.Length;
        row.Words = o.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
        row.Sentences = o.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries).Length;
        if (o.Length == 0) throw new Exception(M("після очищення текст порожній", "text is empty after cleaning"));
        row.FileSize = new FileInfo(path).Length;
        row.Size = Bytes(o);
        row.Comp = CompBytes(o);
        row.Seconds = sw.Elapsed.TotalSeconds;
        return row;
    }

    // ---------- 4. Статистика групи текстів: середнє, STDEV (n − 1), rms % = STDEV / середнє · 100 ----------
    static string GroupLine(string name, List<Row> g, string sep, CultureInfo cult)
    {
        int n = g.Count;
        double mean = g.Average(r => r.K0);
        double sd = n > 1 ? Math.Sqrt(g.Sum(r => (r.K0 - mean) * (r.K0 - mean)) / (n - 1)) : 0;
        return string.Join(sep, new[] { "\"" + name + "\"", n.ToString(), mean.ToString("0.000000", cult), sd.ToString("0.000000", cult),
            (mean == 0 ? 0 : 100 * sd / Math.Abs(mean)).ToString("0.00", cult), g.Min(r => r.K0).ToString("0.000000", cult), g.Max(r => r.K0).ToString("0.000000", cult) });
    }

    // ---------- збирання файлів ----------
    static IEnumerable<string> TxtFiles(string dir)
    {
        foreach (var f in Directory.GetFiles(dir, "*.txt").OrderBy(x => x, StringComparer.Ordinal)) yield return f;
        foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (Path.GetFileName(d).StartsWith(ResultsDirName)) continue;   // власні результати не обробляємо
            foreach (var f in TxtFiles(d)) yield return f;
        }
    }

    // Мова повідомлень у консолі: українська, якщо кодова сторінка консолі вміє кирилицю, інакше англійська
    static bool Uk = true;
    static string M(string uk, string en) { return Uk ? uk : en; }
    static void DetectConsole()
    {
        try
        {
            var e = Encoding.GetEncoding(Console.OutputEncoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            e.GetBytes("Українська їєґ");
            Uk = true;
        }
        catch { Uk = false; }
    }

    static void Usage()
    {
        Console.WriteLine(M("TextCompressibility — стисливість текстових файлів (LZString)", "TextCompressibility - compressibility of text files (LZString)"));
        Console.WriteLine(M("Використання:", "Usage:"));
        Console.WriteLine(M("  TextCompressibility.exe <папка або файли .txt> [ключі]", "  TextCompressibility.exe <folder or .txt files> [options]"));
        Console.WriteLine(M("  (або перетягніть папку чи файли на значок програми, або запустіть без параметрів)", "  (or drag a folder/files onto the program icon, or run it without parameters)"));
        Console.WriteLine(M("Ключі:", "Options:"));
        Console.WriteLine(M("  /out:<папка>   куди записати результати", "  /out:<folder>  where to write the results"));
        Console.WriteLine(M("  /min:<байт>    обробляти лише файли не менші за вказаний розмір (за замовчуванням усі)", "  /min:<bytes>   process only files of at least this size (default: all files)"));
        Console.WriteLine(M("  /tc            очищення точно як TextCleaner (перенос рядка видаляється без пробілу)", "  /tc            clean exactly like TextCleaner (line breaks removed without a space)"));
        Console.WriteLine(M("  /nopause       не чекати Enter у кінці", "  /nopause       do not wait for Enter at the end"));
    }

    static int Main(string[] args)
    {
        DetectConsole();
        var cult = CultureInfo.CurrentCulture;
        string sep = cult.TextInfo.ListSeparator;
        if (sep == cult.NumberFormat.NumberDecimalSeparator) sep = ";";
        bool pause = true;
        long minSize = 0;
        string outDir = null;
        var inputs = new List<string>();
        foreach (var a in args)
        {
            string l = a.ToLowerInvariant();
            if (l == "/?" || l == "-h" || l == "--help") { Usage(); return 0; }
            else if (l.StartsWith("/out:")) outDir = a.Substring(5);
            else if (l.StartsWith("/min:")) minSize = long.Parse(a.Substring(5));
            else if (l == "/tc") ExactTextCleaner = true;
            else if (l == "/nopause") pause = false;
            else inputs.Add(a.Trim(new[] { '"' }));
        }
        if (inputs.Count == 0)
        {
            Usage();
            string here = AppDomain.CurrentDomain.BaseDirectory;
            Console.WriteLine();
            Console.Write(M("Введіть шлях до папки з текстами або до файлу .txt\n(Enter — папка, де лежить програма: ", "Enter the path to a folder with texts or to a .txt file\n(Enter = the folder of the program: ") + here + "): ");
            string s = (Console.ReadLine() ?? "").Trim().Trim(new[] { '"' });
            inputs.Add(s.Length == 0 ? here : s);
        }

        var files = new List<KeyValuePair<string, string>>();   // файл -> корінь (для назви підпапки)
        foreach (var inp in inputs)
        {
            string p = Path.GetFullPath(inp);
            if (Directory.Exists(p)) foreach (var f in TxtFiles(p)) files.Add(new KeyValuePair<string, string>(f, p.TrimEnd('\\', '/')));
            else if (File.Exists(p)) files.Add(new KeyValuePair<string, string>(p, Path.GetDirectoryName(p)));
            else Console.WriteLine(M("Не знайдено: ", "Not found: ") + p);
        }
        int found = files.Count;
        files = files.Where(f => new FileInfo(f.Key).Length >= minSize).ToList();
        if (files.Count == 0)
        {
            Console.WriteLine(M("Немає файлів .txt для обробки.", "No .txt files to process."));
            if (pause) { Console.WriteLine(M("Натисніть Enter...", "Press Enter...")); Console.ReadLine(); }
            return 1;
        }
        if (outDir == null)
        {
            string first = Path.GetFullPath(inputs[0]).TrimEnd('\\', '/');
            outDir = Directory.Exists(first)
                ? Path.Combine(Path.GetDirectoryName(first) ?? first, ResultsDirName + "_" + Path.GetFileName(first))
                : Path.Combine(Path.GetDirectoryName(first), ResultsDirName);
        }
        outDir = Path.GetFullPath(outDir);
        Directory.CreateDirectory(outDir);

        Console.WriteLine();
        Console.WriteLine(M("Файлів .txt: ", ".txt files: ") + found + (minSize > 0 ? M(", з них не менших за ", ", of them at least ") + minSize + M(" байт: ", " bytes: ") + files.Count : ""));
        Console.WriteLine(M("Результати: ", "Results: ") + outDir);
        Console.WriteLine();

        var results = new List<Row>();
        var errors = new List<string>();
        object sync = new object();
        int done = 0;
        var total = Stopwatch.StartNew();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, f =>
        {
            try
            {
                var r = Process(f.Key, f.Value);
                lock (sync) { results.Add(r); done++; Console.WriteLine(string.Format(cult, "[{0}/{1}] {2}  K = {3:0.0000}  ({4:0.0} " + M("с", "s") + ")", done, files.Count, r.File, r.K0, r.Seconds)); }
            }
            catch (Exception ex)
            {
                lock (sync) { errors.Add(f.Key + ": " + ex.Message); done++; Console.WriteLine(M("ПОМИЛКА ", "ERROR ") + f.Key + ": " + ex.Message); }
            }
        });
        results = results.OrderBy(r => r.Folder, StringComparer.Ordinal).ThenBy(r => r.File, StringComparer.Ordinal).ToList();

        // ---------- таблиця по текстах ----------
        Func<string, string> Q = s => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder();
        string[] hdr = { "№", "Файл", "Підпапка (група)", "Кодування", "Розмір файлу, байт", "Символів", "Слів", "Речень",
            "Розмір очищеного тексту, байт", "Стиснутий, байт", "K = (розмір − стиснутий) / розмір", "Час, с" };
        sb.AppendLine(string.Join(sep, hdr.Select(Q)));
        int no = 0;
        foreach (var r in results)
        {
            no++;
            sb.AppendLine(string.Join(sep, new[] { no.ToString(), Q(r.File), Q(r.Folder), r.Encoding, r.FileSize.ToString(), r.Chars.ToString(), r.Words.ToString(),
                r.Sentences.ToString(), r.Size.ToString(), r.Comp.ToString(), r.K0.ToString("0.0000000000", cult), r.Seconds.ToString("0.00", cult) }));
        }
        string csv = Path.Combine(outDir, "стисливість.csv");
        File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(true));

        // ---------- статистика групи (і кожної підпапки) ----------
        var g = new StringBuilder();
        string[] gh = { "Група", "Текстів", "K, середнє", "STDEV", "rms, % (STDEV / середнє)", "K мін.", "K макс." };
        g.AppendLine(string.Join(sep, gh.Select(Q)));
        if (results.Count > 0)
        {
            g.AppendLine(GroupLine(M("усі тексти", "all texts"), results, sep, cult));
            var groups = results.GroupBy(r => r.Folder).ToList();
            if (groups.Count > 1) foreach (var gr in groups) g.AppendLine(GroupLine(gr.Key == "" ? "(корінь)" : gr.Key, gr.ToList(), sep, cult));
        }
        string gcsv = Path.Combine(outDir, "стисливість_групи.csv");
        File.WriteAllText(gcsv, g.ToString(), new UTF8Encoding(true));

        Console.WriteLine();
        if (results.Count > 0)
        {
            double mean = results.Average(r => r.K0);
            double sd = results.Count > 1 ? Math.Sqrt(results.Sum(r => (r.K0 - mean) * (r.K0 - mean)) / (results.Count - 1)) : 0;
            Console.WriteLine(string.Format(cult, M("Оброблено текстів: {0}; K = {1:0.0000} ± {2:0.0000} (rms {3:0.00} %)", "Texts processed: {0}; K = {1:0.0000} +/- {2:0.0000} (rms {3:0.00} %)"),
                results.Count, mean, sd, mean == 0 ? 0 : 100 * sd / Math.Abs(mean)));
        }
        if (errors.Count > 0) Console.WriteLine(M("Помилок: ", "Errors: ") + errors.Count);
        Console.WriteLine(string.Format(cult, M("Час: {0:0.0} с", "Time: {0:0.0} s"), total.Elapsed.TotalSeconds));
        Console.WriteLine(M("Таблиця по текстах: ", "Per-text table: ") + csv);
        Console.WriteLine(M("Статистика групи: ", "Group statistics: ") + gcsv);
        if (pause) { Console.WriteLine(M("Натисніть Enter...", "Press Enter...")); Console.ReadLine(); }
        return errors.Count > 0 && results.Count == 0 ? 1 : 0;
    }
}
