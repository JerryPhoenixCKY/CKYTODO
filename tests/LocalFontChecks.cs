using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Dayfold;

static class LocalFontChecks
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Type Library = typeof(TodoItem).Assembly.GetType("Dayfold.LocalFonts", true);

    static object Open(string directory)
    {
        return Activator.CreateInstance(Library, Instance, null, new object[] { directory }, null);
    }

    static object Call(object library, string method, params object[] args)
    {
        return Library.GetMethod(method, Instance).Invoke(library, args);
    }

    static object Read(object choice, string name)
    {
        return choice.GetType().InvokeMember(name, Instance | BindingFlags.GetField | BindingFlags.GetProperty, null, choice, null);
    }

    static object[] Choices(object library, string method = "ImportedFonts")
    {
        return ((IEnumerable)Call(library, method)).Cast<object>().ToArray();
    }

    static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }

    static void Reject<T>(Action action, string reason) where T : Exception
    {
        try { action(); }
        catch (TargetInvocationException e) { if (e.InnerException is T) return; throw; }
        throw new InvalidOperationException(reason);
    }

    static void Selected(object library, string lang, object expected)
    {
        object actual = Call(library, "Current", lang);
        Require(expected == null ? actual == null : actual != null && Equals(Read(actual, "Id"), Read(expected, "Id")),
            "Unexpected font selection for " + lang);
    }

    // Read known redistributable faces from the built app, independent of the invoking directory.
    static byte[] Fixture(string file)
    {
        var resources = new ResourceManager("CKYTODO.g", typeof(TodoItem).Assembly);
        using (var stream = resources.GetStream("fonts/" + file, CultureInfo.InvariantCulture))
        using (var bytes = new MemoryStream()) {
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }
    }

    static IEnumerable<GlyphRun> Runs(Drawing drawing)
    {
        var glyphs = drawing as GlyphRunDrawing;
        if (glyphs != null) yield return glyphs.GlyphRun;
        var group = drawing as DrawingGroup;
        if (group != null)
            foreach (var child in group.Children)
                foreach (var run in Runs(child)) yield return run;
    }

    static void CheckFace(object choice, byte[] original, string language = "zh")
    {
        Require((bool)Read(choice, "Imported") && !string.IsNullOrWhiteSpace((string)Read(choice, "Name")), "Missing font metadata");
        var family = (FontFamily)choice.GetType().GetMethod("WithFallback", Instance).Invoke(choice, new object[] { language });
        var label = new FormattedText("Task 09", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16, Brushes.Black, 1.0);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen()) drawing.DrawText(label, new Point());
        var runs = Runs(visual.Drawing).ToArray();
        Require(runs.Length > 0 && runs.All(run => run.GlyphIndices.All(index => index != 0) &&
            run.GlyphTypeface.FontUri.IsFile && File.ReadAllBytes(run.GlyphTypeface.FontUri.LocalPath).SequenceEqual(original)),
            "WPF must draw the imported file, not a bundled face of the same name or a system fallback");
    }

    static void CheckLibrary(string root)
    {
        string directory = Path.Combine(root, "本機, fonts");
        var library = Open(directory);
        var regular = Fixture("spacegrotesk-regular.ttf");
        var mono = Fixture("spacemono-regular.ttf");
        var source = Path.Combine(root, "字體 #1.TTF");
        File.WriteAllBytes(source, regular);
        // Like the settings picker, import on a worker and draw on the STA thread.
        object first = Task.Run(() => Call(library, "Import", source)).GetAwaiter().GetResult();
        Selected(library, "zh", null);
        Call(library, "Apply", "zh", first);
        var renamed = Path.Combine(root, "copy.ttf");
        File.Move(source, renamed);
        Selected(library, "zh", Call(library, "Import", renamed));
        File.Delete(renamed);
        Require(Choices(library).Length == 1, "Duplicate font imported under a new file name");

        File.WriteAllBytes(source, mono);
        object second = Call(library, "Import", source);
        File.Delete(source);
        Require(Choices(library).Length == 2, "Two different fonts with the same input file name must coexist");
        Selected(library, "zh", first);
        Selected(library, "zh-Hant", null);
        Call(library, "Apply", "zh-Hant", second);
        var system = Choices(library, "SystemFonts").First(c => !(bool)Read(c, "Imported"));
        Call(library, "Apply", "en", system);

        File.WriteAllText(source, "invalid font");
        Reject<InvalidDataException>(() => Call(library, "Import", source), "Accepted malformed font");
        File.WriteAllBytes(source, regular.Take(64).ToArray());
        Reject<InvalidDataException>(() => Call(library, "Import", source), "Accepted a truncated TrueType font");
        Reject<InvalidOperationException>(() => Call(library, "Remove", first), "Removed an active font");
        library = Open(directory);
        Require(Choices(library).Length == 2, "Invalid import changed the stored font library");
        Selected(library, "zh", first);
        Selected(library, "zh-Hant", second);
        Selected(library, "en", system);
        CheckFace(Call(library, "Current", "zh"), regular);
        CheckFace(Call(library, "Current", "zh-Hant"), mono, "zh-Hant");

        // Simulate a missing or substituted file without writing to WPF's cached faces.
        foreach (bool replace in new[] { false, true }) {
            string copy = Path.Combine(root, replace ? "substituted" : "missing");
            foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories)) {
                var target = Path.Combine(copy, file.Substring(directory.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                var bytes = File.ReadAllBytes(file);
                if (!bytes.SequenceEqual(regular)) File.WriteAllBytes(target, bytes);
                else if (replace) File.WriteAllBytes(target, mono);
            }
            var damaged = Open(copy);
            Selected(damaged, "zh", null);
            Selected(damaged, "zh-Hant", second);
            Require(Choices(damaged).Length == 1, "Damaged library should list only its intact face");
        }

        Call(library, "Apply", "zh", second);
        Selected(Open(directory), "zh", second);
        Call(library, "Apply", "zh", null);
        library = Open(directory);
        Selected(library, "zh", null);
        Selected(library, "zh-Hant", second);
        Selected(library, "en", system);
        Require(Choices(library).Length == 2, "Reset must keep imported fonts available for reuse");

        // A TrueType-outline OpenType file can have the same family name as an earlier weight.
        var bold = Fixture("spacegrotesk-bold.ttf");
        string alternate = Path.Combine(root, "bold.otf");
        File.WriteAllBytes(alternate, bold);
        var weight = Call(library, "Import", alternate);
        File.Delete(alternate);
        CheckFace(weight, bold);
        CheckFace(first, regular);
        Call(library, "Remove", weight);
        Require(Choices(library).Length == 2, "Removing one weight should leave the other fonts in place");
        CheckFace(first, regular);
    }

    [STAThread]
    static int Main()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CKYFont-" + Guid.NewGuid().ToString("N")));
        try {
            CheckLibrary(root.FullName);
            Console.WriteLine("PASS  Local fonts, rendered faces, duplicate imports, language preferences, reset and damaged font recovery");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { root.Delete(true); }
    }
}
