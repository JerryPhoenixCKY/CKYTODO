using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Dayfold
{
    internal sealed class LocalFontChoice
    {
        public readonly string Id, Name;
        public readonly FontFamily Family;
        public readonly bool Imported;

        internal LocalFontChoice(string id, string name, FontFamily family, bool imported)
        {
            Id = id; Name = name; Family = family; Imported = imported;
        }

        public FontFamily WithFallback(string language)
        {
            string fallback = language == UiLang.Hant
                ? "Microsoft JhengHei UI, Microsoft JhengHei, Noto Sans CJK TC, Noto Sans TC, Microsoft YaHei UI"
                : "Microsoft YaHei UI, Microsoft JhengHei UI";
            return new FontFamily(Family.Source + ", " + fallback + ", Segoe UI, Segoe UI Symbol");
        }

        public override string ToString() { return Name; }
    }

    // Keep machine-specific selections separate from transferable task backups.
    internal sealed class LocalFonts
    {
        const int MaxBytes = 64 * 1024 * 1024;
        static readonly Regex FileId = new Regex(@"\A[a-f0-9]{64}\.(ttf|otf)\z", RegexOptions.CultureInvariant);
        static readonly string[] Languages = { "zh", UiLang.Hant, "en" };
        readonly string directory;
        List<LocalFontChoice> system;
        string systemLanguage;

        internal LocalFonts(string directory) { this.directory = Path.GetFullPath(directory); }

        static InvalidDataException InvalidFont()
        {
            return new InvalidDataException(UiLang.Pick("请选择有效的 TTF 或 OTF 字体文件（最大 64 MB）。",
                "Choose a valid TTF or OTF font file up to 64 MB."));
        }

        static void CheckPath(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(UiLang.Pick("本机字体库不支持文件链接。", "The font library cannot use linked files."));
        }

        static string Identify(Stream stream)
        {
            if (stream.Length < 12 || stream.Length > MaxBytes) throw InvalidFont();
            // Single-face sfnt files. A TrueType outline can also use the .otf extension.
            int signature = 0;
            for (int i = 0; i < 4; i++) signature = (signature << 8) | stream.ReadByte();
            if (signature != 0x00010000 && signature != 0x74727565 && signature != 0x4F54544F) throw InvalidFont();
            stream.Position = 0;
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() +
                    (signature == 0x4F54544F ? ".otf" : ".ttf");
        }

        static string PreferredName(IDictionary<CultureInfo, string> names)
        {
            string value;
            if (names.TryGetValue(UiLang.Culture, out value)) return value;
            if (UiLang.Traditional && names.TryGetValue(CultureInfo.GetCultureInfo("zh-TW"), out value)) return value;
            if (names.TryGetValue(CultureInfo.GetCultureInfo("en-US"), out value)) return value;
            return names.Values.FirstOrDefault();
        }

        static bool ValidName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= 200 && !name.Any(Char.IsControl);
        }

        static GlyphTypeface TypefaceOf(FontFamily family)
        {
            GlyphTypeface face;
            var type = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            return type.TryGetGlyphTypeface(out face) && !face.Symbol && face.GlyphCount > 1 ? face : null;
        }

        // WPF caches the contents of directories it has already read. Give a new
        // import its own directory so it is visible immediately in this process.
        string FontPath(string id)
        {
            if (!FileId.IsMatch(id)) throw InvalidFont();
            return Path.Combine(directory, id.Substring(0, 16), id);
        }

        LocalFontChoice ReadFont(string id)
        {
            CheckPath(directory);
            string path = FontPath(id);
            CheckPath(Path.GetDirectoryName(path));
            CheckPath(path);
            using (var input = File.OpenRead(path))
            {
                if (Identify(input) != id) throw InvalidFont();
                try {
                    var uri = new Uri(path);
                    var face = new GlyphTypeface(uri);
                    var names = face.FamilyNames;
                    string name = PreferredName(names), source;
                    // Keep the resource identifier stable when the UI language changes.
                    if (!names.TryGetValue(CultureInfo.GetCultureInfo("en-US"), out source)) source = names.Values.FirstOrDefault();
                    if (!ValidName(name) || !ValidName(source)) throw InvalidFont();
                    // Point at one file, not its whole folder. A second weight or
                    // release of the same family must not silently win the match.
                    var family = new FontFamily(uri.AbsoluteUri.Replace(",", "%2C") + "#" + Uri.EscapeDataString(source));
                    var resolved = TypefaceOf(family);
                    if (resolved == null || !resolved.FontUri.IsFile ||
                        !String.Equals(resolved.FontUri.LocalPath, path, StringComparison.OrdinalIgnoreCase)) throw InvalidFont();
                    string style = PreferredName(face.FaceNames);
                    if (ValidName(style) && (face.Weight != FontWeights.Normal || face.Style != FontStyles.Normal ||
                        face.Stretch != FontStretches.Normal)) name += " · " + style;
                    return new LocalFontChoice(id, name, family, true);
                } catch (InvalidDataException) { throw; }
                catch (Exception) { throw InvalidFont(); }
            }
        }

        public List<LocalFontChoice> ImportedFonts()
        {
            var items = new List<LocalFontChoice>();
            if (Directory.Exists(directory)) {
                try {
                    CheckPath(directory);
                    foreach (string folder in Directory.EnumerateDirectories(directory))
                    {
                        if (!Regex.IsMatch(Path.GetFileName(folder), @"\A[a-f0-9]{16}\z")) continue;
                        try {
                            CheckPath(folder);
                            foreach (string file in Directory.EnumerateFiles(folder))
                            {
                                string id = Path.GetFileName(file);
                                if (FileId.IsMatch(id) && FontPath(id) == file) items.Add(ReadFont(id));
                            }
                        }
                        catch (Exception) { /* A damaged font must not hide the remaining choices. */ }
                    }
                } catch (Exception ex) { Diagnostics.Record("font-library", ex); }
            }
            return items.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Id).ToList();
        }

        public List<LocalFontChoice> SystemFonts()
        {
            if (system == null || systemLanguage != UiLang.Code)
            {
                var items = new List<LocalFontChoice>();
                foreach (var family in Fonts.SystemFontFamilies)
                {
                    try {
                        string source = family.Source;
                        if (!ValidName(source) || source.IndexOfAny(new[] { '#', ',' }) >= 0 || TypefaceOf(family) == null) continue;
                        string name;
                        if (!family.FamilyNames.TryGetValue(XmlLanguage.GetLanguage(UiLang.Culture.Name), out name) &&
                            !(UiLang.Traditional && family.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("zh-TW"), out name)))
                            name = source;
                        items.Add(new LocalFontChoice("system:" + source, name, family, false));
                    } catch (Exception) { /* Skip unavailable or broken system faces. */ }
                }
                system = items.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                systemLanguage = UiLang.Code;
            }
            return new List<LocalFontChoice>(system);
        }

        public LocalFontChoice Import(string file)
        {
            string ext = Path.GetExtension(file);
            if (!String.Equals(ext, ".ttf", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(ext, ".otf", StringComparison.OrdinalIgnoreCase)) throw InvalidFont();
            using (var input = File.OpenRead(file))
            {
                string id = Identify(input);
                Directory.CreateDirectory(directory);
                CheckPath(directory);
                string target = FontPath(id);
                string folder = Path.GetDirectoryName(target);
                Directory.CreateDirectory(folder);
                CheckPath(folder);
                if (File.Exists(target)) return ReadFont(id);
                string staged = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try {
                    input.Position = 0;
                    using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write)) input.CopyTo(output);
                    File.Move(staged, target);
                    try { return ReadFont(id); }
                    catch { File.Delete(target); RemoveEmptyFolder(folder); throw; }
                } finally { if (File.Exists(staged)) File.Delete(staged); }
            }
        }

        string SelectionPath(string language)
        {
            if (!Languages.Contains(language)) throw new ArgumentException("language");
            return Path.Combine(directory, language + ".txt");
        }

        string SavedId(string language)
        {
            string path = SelectionPath(language);
            if (!File.Exists(path)) return null;
            CheckPath(directory);
            CheckPath(path);
            return new FileInfo(path).Length <= 1024 ? File.ReadAllText(path) : null;
        }

        LocalFontChoice Resolve(string id)
        {
            if (String.IsNullOrEmpty(id)) return null;
            if (id.StartsWith("system:", StringComparison.Ordinal)) return SystemFonts().FirstOrDefault(f => f.Id == id);
            return FileId.IsMatch(id) ? ReadFont(id) : null;
        }

        public LocalFontChoice Current(string language)
        {
            try { return Resolve(SavedId(language)); }
            catch (Exception ex) { Diagnostics.Record("font-load", ex); return null; }
        }

        public void Apply(string language, LocalFontChoice choice)
        {
            string path = SelectionPath(language);
            if (choice == null && !File.Exists(path)) return;
            Directory.CreateDirectory(directory);
            CheckPath(directory);
            if (File.Exists(path)) CheckPath(path);
            if (choice == null) { File.Delete(path); return; }
            var verified = Resolve(choice.Id);
            if (verified == null || !verified.Family.Equals(choice.Family)) throw InvalidFont();
            string staged = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllText(staged, choice.Id);
                if (File.Exists(path)) File.Replace(staged, path, null);
                else File.Move(staged, path);
            } finally { if (File.Exists(staged)) File.Delete(staged); }
        }

        public bool InUse(LocalFontChoice choice)
        {
            return choice != null && Languages.Any(code => SavedId(code) == choice.Id);
        }

        public void Remove(LocalFontChoice choice)
        {
            if (choice == null || !choice.Imported || !FileId.IsMatch(choice.Id) || InUse(choice))
                throw new InvalidOperationException(UiLang.Pick("只能移除未使用的已导入字体。", "Only unused imported fonts can be removed."));
            if (!ReadFont(choice.Id).Family.Equals(choice.Family)) throw InvalidFont();
            string path = FontPath(choice.Id);
            File.Delete(path);
            RemoveEmptyFolder(Path.GetDirectoryName(path));
        }

        static void RemoveEmptyFolder(string folder)
        {
            try { Directory.Delete(folder, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
