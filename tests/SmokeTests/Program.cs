using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;
using DuplicateFileFinder.ViewModels;
using DuplicateFileFinder.Views;
using InlineRun = System.Windows.Documents.Run;

namespace DuplicateFileFinder.SmokeTests;

public sealed class HelpAboutTestViewModel
{
    public string VersionLabel => "Version 1.2.3";
}

/// <summary>
/// Console smoke tests for scanning, file removal and removal-command workflows. Run with:
///   dotnet run --project tests/SmokeTests
/// A temporary folder is created, populated with fixtures and deleted afterwards.
/// </summary>
internal static class Program
{
    private static int _failures;
    private static int _passes;

    [STAThread]
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        if (args.Length >= 2 && args[0] == "--make-fixtures")
        {
            MakeFixtures(args[1]);
            return 0;
        }

        string root = Path.Combine(Path.GetTempPath(), "openCode", "dff_smoke_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (args.Contains("--logging-only", StringComparer.Ordinal))
            {
                TestRollingFileLog(root);
            }
            else if (args.Contains("--logging-integration-only", StringComparer.Ordinal))
            {
                TestSettingsLogging(root);
                TestModeSessionLogging(root);
            }
            else if (args.Contains("--individual-removal-only", StringComparer.Ordinal))
            {
                TestIndividualRemovalConfirmations(root);
            }
            else if (args.Contains("--batch-removal-only", StringComparer.Ordinal))
            {
                TestBatchRemovalConfirmations(root);
            }
            else if (args.Contains("--removal-only", StringComparer.Ordinal))
            {
                TestRemoval(root);
            }
            else if (args.Contains("--recycle-failure-only", StringComparer.Ordinal))
            {
                TestRecycleFailureDiagnostics(root);
            }
            else if (args.Contains("--help-localization-only", StringComparer.Ordinal))
            {
                TestHelpAboutLocalization();
            }
            else
            {
                TestRollingFileLog(root);
                TestHelpAboutLocalization();
                TestDuplicateScan(root);
                TestPhotoScan(root);
                TestVideoScan(root);
                TestRemoval(root);
                TestRecycleFailureDiagnostics(root);
                TestIndividualRemovalConfirmations(root);
                TestBatchRemovalConfirmations(root);
                TestSettings(root);
                TestSettingsLogging(root);
                TestModeSessionLogging(root);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("UNEXPECTED EXCEPTION: " + ex);
            _failures++;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }

        Console.WriteLine();
        Console.WriteLine($"Passed: {_passes}, Failed: {_failures}");
        return _failures == 0 ? 0 : 1;
    }

    private static void Check(bool condition, string name, string? detail = null)
    {
        if (condition)
        {
            _passes++;
            Console.WriteLine($"  PASS  {name}");
        }
        else
        {
            _failures++;
            Console.WriteLine($"  FAIL  {name}{(detail is null ? "" : " -> " + detail)}");
        }
    }

    private static void TestRollingFileLog(string root)
    {
        Console.WriteLine("Rolling file log");

        string logDirectory = Path.Combine(root, "log-levels");
        var logger = new RollingFileLog(logDirectory, 512);
        logger.Info("scan.started", "scan", "mode=duplicates count=2; nota=ação 🧪\nsecond-line");
        logger.Error("scan.failed", "scan", new InvalidOperationException("PRIVATE_EXCEPTION_MESSAGE"), "mode=photos");

        string logText = File.ReadAllText(logger.CurrentFilePath, Encoding.UTF8);
        string[] lines = File.ReadAllLines(logger.CurrentFilePath, Encoding.UTF8);
        Check(lines.Length == 2, "Log entries remain single-line");
        Check(Regex.IsMatch(lines[0], @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} [+-]\d{2}:\d{2} INFO "), "Log includes timestamp, offset and INFO level");
        Check(logText.Contains("event=scan.started operation=scan", StringComparison.Ordinal) && logText.Contains("ação 🧪", StringComparison.Ordinal), "Log records operation and multibyte text");
        Check(logText.Contains("ERROR event=scan.failed", StringComparison.Ordinal) && logText.Contains("exception=InvalidOperationException hresult=0x", StringComparison.Ordinal), "Error records exception type and HResult");
        Check(!logText.Contains("PRIVATE_EXCEPTION_MESSAGE", StringComparison.Ordinal), "Error omits raw exception message");
        Check(new FileInfo(logger.CurrentFilePath).Length <= 512, "Log file remains within its configured byte limit");

        var restartedLogger = new RollingFileLog(logDirectory, 512);
        restartedLogger.Info("app.resumed", "startup");
        string restartedText = File.ReadAllText(restartedLogger.CurrentFilePath, Encoding.UTF8);
        Check(restartedText.Contains("event=scan.started", StringComparison.Ordinal) && restartedText.Contains("event=app.resumed", StringComparison.Ordinal), "Logger resumes the active file after restart");

        string rotationDirectory = Path.Combine(root, "log-rotation");
        Directory.CreateDirectory(rotationDirectory);
        string unrelatedPath = Path.Combine(rotationDirectory, "keep.txt");
        string outOfRangePath = Path.Combine(rotationDirectory, "app.10.log");
        File.WriteAllText(unrelatedPath, "unrelated sentinel", Encoding.UTF8);
        File.WriteAllText(outOfRangePath, "out-of-range sentinel", Encoding.UTF8);
        const int smallLimit = 160;
        var rotatingLogger = new RollingFileLog(rotationDirectory, smallLimit);
        for (int sequence = 0; sequence < 12; sequence++)
            rotatingLogger.Info($"rotate-{sequence:D2}", "synthetic", new string('x', 500));

        Check(new FileInfo(rotatingLogger.CurrentFilePath).Length == smallLimit, "Entry can fill the exact configured byte limit");
        Check(rotatingLogger.CurrentFilePath == Path.Combine(rotationDirectory, "app.log"), "Active log target remains stable after rotation");
        Check(File.ReadAllText(rotatingLogger.CurrentFilePath, Encoding.UTF8).Contains("event=rotate-11", StringComparison.Ordinal), "Active file contains the newest entry");
        Check(File.ReadAllText(Path.Combine(rotationDirectory, "app.1.log"), Encoding.UTF8).Contains("event=rotate-10", StringComparison.Ordinal), "Newest history file contains the previous entry");
        Check(File.ReadAllText(Path.Combine(rotationDirectory, "app.9.log"), Encoding.UTF8).Contains("event=rotate-02", StringComparison.Ordinal), "Nine historical files retain the expected oldest entry");
        bool historiesWithinLimit = Enumerable.Range(1, 9).All(index => new FileInfo(Path.Combine(rotationDirectory, $"app.{index}.log")).Length <= smallLimit);
        Check(historiesWithinLimit, "All historical files stay within the byte limit");
        Check(!File.ReadAllText(rotatingLogger.CurrentFilePath, Encoding.UTF8).Contains("rotate-01", StringComparison.Ordinal) &&
              !File.ReadAllText(Path.Combine(rotationDirectory, "app.9.log"), Encoding.UTF8).Contains("rotate-01", StringComparison.Ordinal), "Oldest entries are discarded after ten files");
        Check(File.ReadAllText(unrelatedPath, Encoding.UTF8) == "unrelated sentinel" && File.ReadAllText(outOfRangePath, Encoding.UTF8) == "out-of-range sentinel", "Rotation preserves unrelated files");

        string concurrentDirectory = Path.Combine(root, "log-concurrent");
        var concurrentLogger = new RollingFileLog(concurrentDirectory, 100_000);
        Parallel.For(0, 80, index => concurrentLogger.Info("parallel.write", "synthetic", $"index={index:D2}"));
        string[] concurrentLines = File.ReadAllLines(concurrentLogger.CurrentFilePath, Encoding.UTF8);
        Check(concurrentLines.Length == 80, "Concurrent log writes keep every entry");
        Check(concurrentLines.Select(line => Regex.Match(line, @"index=(\d{2})").Groups[1].Value).Distinct().Count() == 80, "Concurrent log writes are not interleaved or duplicated");

        string unavailablePath = Path.Combine(root, "blocked-log-destination");
        File.WriteAllText(unavailablePath, "destination sentinel", Encoding.UTF8);
        var unavailableLogger = new RollingFileLog(unavailablePath, 512);
        unavailableLogger.Info("write.failed", "synthetic");
        unavailableLogger.Error("write.failed", "synthetic", new IOException("PRIVATE_IO_MESSAGE"));
        Check(File.ReadAllText(unavailablePath, Encoding.UTF8) == "destination sentinel", "Unavailable destination does not disrupt the caller or overwrite its file");
    }

    private static void TestHelpAboutLocalization()
    {
        Console.WriteLine("Help About localization");
        var application = new App();
        application.InitializeComponent();
        LocalizationService localization = App.Localization;
        string originalLanguage = localization.LanguageCode;

        try
        {
            localization.SetLanguage("pt-BR");
            var dataContext = new HelpAboutTestViewModel();
            var helpView = new HelpView { DataContext = dataContext };
            TextBlock? aboutBlock = FindAboutDescriptionBlock(helpView);
            Check(aboutBlock is not null, "Help About description block exists");
            if (aboutBlock is null) return;
            InlineRun? versionRun = aboutBlock.Inlines.FirstInline as InlineRun;
            InlineRun? descriptionRun = aboutBlock.Inlines.LastInline as InlineRun;
            Check(versionRun is not null, "Help About version Run exists");
            Check(descriptionRun is not null, "Help About description Run exists");
            if (versionRun is null || descriptionRun is null) return;
            aboutBlock.DataContext = dataContext;
            versionRun.DataContext = dataContext;
            Binding? versionBinding = BindingOperations.GetBinding(versionRun, InlineRun.TextProperty);
            Check(versionBinding?.Mode == BindingMode.OneWay && versionBinding.Path?.Path == "VersionLabel",
                "Help About version binding remains one-way");
            UpdateAboutBindings(aboutBlock);

            Check(descriptionRun.Text == localization["HelpAboutDescription"], "Help About description loads in Portuguese");

            localization.SetLanguage("en-US");
            UpdateAboutBindings(aboutBlock);
            Check(descriptionRun.Text == localization["HelpAboutDescription"], "Help About description updates to English");

            localization.SetLanguage("pt-BR");
            UpdateAboutBindings(aboutBlock);
            Check(descriptionRun.Text == localization["HelpAboutDescription"], "Help About description updates back to Portuguese");
        }
        finally
        {
            localization.SetLanguage(originalLanguage);
        }
    }

    private static TextBlock? FindAboutDescriptionBlock(DependencyObject root)
    {
        if (root is TextBlock textBlock && textBlock.Inlines.Count == 2 &&
            textBlock.Inlines.FirstInline is InlineRun versionRun &&
            BindingOperations.GetBinding(versionRun, InlineRun.TextProperty)?.Path.Path == "VersionLabel")
        {
            return textBlock;
        }

        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject childDependency) continue;
            TextBlock? result = FindAboutDescriptionBlock(childDependency);
            if (result is not null) return result;
        }

        return null;
    }

    private static void UpdateAboutBindings(TextBlock aboutBlock)
    {
        foreach (InlineRun run in aboutBlock.Inlines.OfType<InlineRun>())
        {
            BindingOperations.GetBindingExpression(run, InlineRun.TextProperty)?.UpdateTarget();
        }
    }

    // ------------------------------------------------------------------ duplicates
    private static void TestDuplicateScan(string root)
    {
        Console.WriteLine("Duplicate scan");
        string dir = Path.Combine(root, "dups");
        string sub = Path.Combine(dir, "sub");
        Directory.CreateDirectory(sub);

        var random = new Random(1234);
        byte[] big = new byte[90_000];
        random.NextBytes(big);
        File.WriteAllBytes(Path.Combine(dir, "report.pdf"), big);
        File.WriteAllBytes(Path.Combine(dir, "report - copy.pdf"), big);
        File.WriteAllBytes(Path.Combine(sub, "report (final).pdf"), big);
        // Same size, different content: must NOT be grouped.
        byte[] other = new byte[big.Length];
        random.NextBytes(other);
        File.WriteAllBytes(Path.Combine(dir, "same-size-different.pdf"), other);

        byte[] small = "hello duplicate world"u8.ToArray();
        File.WriteAllBytes(Path.Combine(dir, "notes.txt"), small);
        File.WriteAllBytes(Path.Combine(sub, "notes copy.txt"), small);

        // Exactly 16 KB (quick-hash boundary) duplicated.
        byte[] border = new byte[16 * 1024];
        random.NextBytes(border);
        File.WriteAllBytes(Path.Combine(dir, "border-a.dat"), border);
        File.WriteAllBytes(Path.Combine(sub, "border-b.dat"), border);

        // Unique files and empty files.
        File.WriteAllText(Path.Combine(dir, "unique-1.txt"), "one");
        File.WriteAllText(Path.Combine(dir, "unique-2.txt"), "two two");
        File.WriteAllBytes(Path.Combine(dir, "empty1.txt"), []);
        File.WriteAllBytes(Path.Combine(dir, "empty2.txt"), []);

        var service = new DuplicateScanService();
        var options = new ScanOptions { MinimumDuplicateBytes = 1, IncludeHiddenFiles = false };
        var progress = new List<ScanProgress>();
        var reporter = new SyncProgress<ScanProgress>(progress.Add);
        var groups = service.ScanAsync([new FolderSpec(dir, true)], options, reporter, CancellationToken.None).GetAwaiter().GetResult();

        Console.WriteLine("    groups: " + string.Join(" | ", groups.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n)))));
        Check(groups.Count == 3, "finds exactly 3 duplicate groups", $"got {groups.Count}: " + string.Join(" | ", groups.Select(g => $"{g.Files[0].Name} x{g.Files.Count}")));
        var bigGroup = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "report.pdf"));
        Check(bigGroup is not null && bigGroup.Files.Count == 3, "large file group has 3 copies");
        Check(bigGroup is not null && !bigGroup.Files.Any(f => f.Name == "same-size-different.pdf"), "same-size different content is excluded");
        Check(bigGroup is not null && bigGroup.Best.Created <= bigGroup.Files.Min(f => f.Created), "best copy is the oldest one");
        var smallGroup = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "notes.txt"));
        Check(smallGroup is not null && smallGroup.Files.Count == 2, "small file group has 2 copies");
        var borderGroup = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "border-a.dat"));
        Check(borderGroup is not null && borderGroup.Files.Count == 1 + 1, "16 KB group has 2 copies");
        Check(!groups.Any(g => g.Files.Any(f => f.Name.StartsWith("empty"))), "empty files are ignored");
        Check(progress.Count > 0 && progress[^1].Percent >= 100, "progress reaches 100%", progress.Count > 0 ? progress[^1].ToString() : "none");

        // Minimum size filter.
        var filtered = service.ScanAsync([new FolderSpec(dir, true)], options with { MinimumDuplicateBytes = 1024 }, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(filtered.Count == 2, "minimum size filter removes the small text group", $"got {filtered.Count}");

        // Subfolder exclusion.
        var topOnly = service.ScanAsync([new FolderSpec(dir, false)], options, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(topOnly.First(g => g.Files.Any(f => f.Name == "report.pdf")).Files.Count == 2, "excluding subfolders leaves 2 large copies");

        // Cancellation.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try { service.ScanAsync([new FolderSpec(dir, true)], options, null, cts.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "cancellation is honoured");

        // Comparison modes: same file name and same base name.
        string byName = Path.Combine(root, "byname");
        Directory.CreateDirectory(Path.Combine(byName, "a"));
        Directory.CreateDirectory(Path.Combine(byName, "b"));
        File.WriteAllText(Path.Combine(byName, "a", "photo.jpg"), "different content a");
        File.WriteAllText(Path.Combine(byName, "b", "photo.jpg"), "different content b");
        File.WriteAllText(Path.Combine(byName, "a", "photo.png"), "different content c");
        File.WriteAllText(Path.Combine(byName, "a", "notes.txt"), "notes in folder a");
        File.WriteAllText(Path.Combine(byName, "b", "NOTES.txt"), "notes in folder b");
        File.WriteAllText(Path.Combine(byName, "a", "unique.txt"), "unique file");
        var nameFolder = new[] { new FolderSpec(byName, true) };

        var byContent = service.ScanAsync(nameFolder, options, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(byContent.Count == 0, "same content mode does not group different files with equal names", $"got {byContent.Count}");

        var byFileName = service.ScanAsync(nameFolder, options with { DuplicateMatchMode = DuplicateMatchMode.SameFileName }, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    same file name groups: " + (byFileName.Count == 0 ? "(none)" : string.Join(" | ", byFileName.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));
        Check(byFileName.Count == 2, "same file name mode groups equal names (case-insensitive)", $"got {byFileName.Count}");
        var photoNameGroup = byFileName.FirstOrDefault(g => g.Files.Any(f => f.Name == "photo.jpg"));
        Check(photoNameGroup is not null && photoNameGroup.Files.Count == 2 && photoNameGroup.Files.All(f => f.Name == "photo.jpg"), "same file name excludes a different extension");
        var notesNameGroup = byFileName.FirstOrDefault(g => g.Files.Any(f => f.Name == "notes.txt"));
        Check(notesNameGroup is not null && notesNameGroup.Files.Count == 2, "same file name ignores letter case");
        Check(photoNameGroup is not null && photoNameGroup.Best.Created <= photoNameGroup.Files.Min(f => f.Created), "same file name keeps the oldest copy");

        var byBaseName = service.ScanAsync(nameFolder, options with { DuplicateMatchMode = DuplicateMatchMode.SameBaseName }, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    same base name groups: " + (byBaseName.Count == 0 ? "(none)" : string.Join(" | ", byBaseName.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));
        var photoBaseGroup = byBaseName.FirstOrDefault(g => g.Files.Any(f => f.Name == "photo.jpg"));
        Check(byBaseName.Count == 2, "same base name mode returns two groups", $"got {byBaseName.Count}");
        Check(photoBaseGroup is not null && photoBaseGroup.Files.Count == 3, "same base name groups photo.jpg and photo.png", photoBaseGroup is null ? "missing" : photoBaseGroup.Files.Count.ToString());
        Check(photoBaseGroup is not null && !photoBaseGroup.Files.Any(f => f.Name == "unique.txt"), "same base name excludes unrelated names");
    }

    // ------------------------------------------------------------------ photos
    private static void TestPhotoScan(string root)
    {
        Console.WriteLine("Photo scan");
        string dir = Path.Combine(root, "photos");
        Directory.CreateDirectory(dir);

        WritePng(Path.Combine(dir, "mountains.png"), MakeArt(480, 360, ArtScene.Mountains, 1.0));
        WritePng(Path.Combine(dir, "mountains-bright.png"), MakeArt(480, 360, ArtScene.Mountains, 1.12));
        WriteJpeg(Path.Combine(dir, "mountains-small.jpg"), MakeArt(200, 150, ArtScene.Mountains, 1.0), 75);
        WritePng(Path.Combine(dir, "mountains-square.png"), MakeArt(300, 300, ArtScene.Mountains, 1.0));
        WritePng(Path.Combine(dir, "city.png"), MakeArt(480, 360, ArtScene.City, 1.0));
        WritePng(Path.Combine(dir, "city-bright.png"), MakeArt(480, 360, ArtScene.City, 1.12));
        WritePng(Path.Combine(dir, "beach.png"), MakeArt(480, 360, ArtScene.Beach, 1.0));
        WritePng(Path.Combine(dir, "solid-red.png"), Solid(120, 120, 220, 30, 30));
        WritePng(Path.Combine(dir, "solid-blue.png"), Solid(120, 120, 30, 60, 220));
        // Byte-for-byte copy for the "Identical" match level.
        File.Copy(Path.Combine(dir, "mountains.png"), Path.Combine(dir, "mountains-copy.png"));
        File.WriteAllText(Path.Combine(dir, "broken.png"), "this is not really a png");
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "not an image at all");

        var service = new PhotoScanService();
        var options = new ScanOptions { PhotoThreshold = 12, PhotoColorTolerance = 24 };
        // Show raw distances between the reference photo and its variants to tune defaults.
        string[] probeNames = ["mountains.png", "mountains-bright.png", "mountains-small.jpg", "mountains-square.png", "city.png", "city-bright.png", "beach.png"];
        var prints = probeNames.ToDictionary(n => n, n => ImageDecoder.ComputeFingerprint(Path.Combine(dir, n), CancellationToken.None));
        foreach (string n in probeNames.Skip(1))
        {
            var p0 = prints["mountains.png"].Signature; var p1 = prints[n].Signature;
            Console.WriteLine($"    reference vs {n}: dHash={ImageMath.Hamming(p0.DHash, p1.DHash)}, color={ImageMath.ColorDistance(p0.Color, p1.Color)}");
        }
        var groups = service.ScanAsync([new FolderSpec(dir, true)], options, null, CancellationToken.None).GetAwaiter().GetResult();

        string Describe() => string.Join(" | ", groups.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))));
        Console.WriteLine("    groups: " + (groups.Count == 0 ? "(none)" : Describe()));
        var mountains = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "mountains.png"));
        Check(mountains is not null, "mountains original is in a group");
        if (mountains is not null)
        {
            Check(mountains.Files.Any(f => f.Name == "mountains-small.jpg"), "downscaled JPEG joins the group");
            Check(mountains.Files.Any(f => f.Name == "mountains-bright.png"), "brighter copy joins the group");
            Check(mountains.Best.Name == "mountains.png" || mountains.Best.Name == "mountains-bright.png", "best copy has the highest quality", mountains.Best.Name);
            Check(!mountains.Files.Any(f => f.Name == "city.png" || f.Name == "beach.png" || f.Name.StartsWith("solid")), "unrelated images are excluded");
        }
        Check(!groups.Any(g => g.Files.Any(f => f.Name.StartsWith("solid"))), "solid red and solid blue are not grouped");
        Check(!groups.Any(g => g.Files.Any(f => f.Name == "broken.png" || f.Name == "notes.txt")), "unreadable and non-image files are skipped");
        var city = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "city.png"));
        Check(city is not null && city.Files.Any(f => f.Name == "city-bright.png"), "city pair is grouped");
        Check(groups.All(g => g.Files.Count >= 2), "every group has at least two photos");
        var png = groups.SelectMany(g => g.Files).FirstOrDefault(f => f.Name == "mountains.png");
        Check(png is not null && png.Width == 480 && png.Height == 360 && png.ColorDepth is 24 or 32, "image metadata is populated", png is null ? "missing" : $"{png.Width}x{png.Height}x{png.ColorDepth}");

        // Stricter threshold and no color check.
        var strict = service.ScanAsync([new FolderSpec(dir, true)], options with { PhotoThreshold = 0, PhotoColorTolerance = 0 }, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(strict.All(g => g.Files.Count >= 2), "strict scan completes and returns valid groups");
        var loose = service.ScanAsync([new FolderSpec(dir, true)], options with { PhotoThreshold = 16, PhotoColorTolerance = 60 }, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    loose groups: " + (loose.Count == 0 ? "(none)" : string.Join(" | ", loose.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));

        // Named match levels: "Identical" compares the complete content only.
        var exact = service.ScanAsync([new FolderSpec(dir, true)], options with { PhotoExactMatch = true }, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    identical groups: " + (exact.Count == 0 ? "(none)" : string.Join(" | ", exact.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));
        Check(exact.Count == 1, "identical photo level finds only byte-for-byte copies", $"got {exact.Count}");
        var exactGroup = exact.FirstOrDefault();
        Check(exactGroup is not null && exactGroup.Files.Count == 2 && exactGroup.Files.All(f => f.Name is "mountains.png" or "mountains-copy.png"),
            "identical photo level excludes resized, re-saved and brightened copies");
        Check(exactGroup is not null && exactGroup.Best.Name == "mountains.png", "oldest identical photo is recommended", exactGroup?.Best.Name);
        Check(exactGroup is not null && exactGroup.Files.All(f => f.Width == 480 && f.Height == 360), "identical photo level still reports image dimensions");

        // Preset thresholds end-to-end: in a folder with only the original and its brightened copy
        // (dHash distance 5), Very Similar (threshold 4) finds nothing while Somewhat (8) and Slightly (12) group them.
        string levelsDir = Path.Combine(root, "photo-levels");
        Directory.CreateDirectory(levelsDir);
        File.Copy(Path.Combine(dir, "mountains.png"), Path.Combine(levelsDir, "original.png"));
        File.Copy(Path.Combine(dir, "mountains-bright.png"), Path.Combine(levelsDir, "bright.png"));
        var very = service.ScanAsync([new FolderSpec(levelsDir, true)], options with { PhotoThreshold = ComparisonPresets.ThresholdFor(ComparisonLevel.VerySimilar) }, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(very.Count == 0, "very similar level (threshold 4) rejects a brightened copy at distance 5", $"got {very.Count} groups");
        var somewhat = service.ScanAsync([new FolderSpec(levelsDir, true)], options with { PhotoThreshold = ComparisonPresets.ThresholdFor(ComparisonLevel.SomewhatSimilar) }, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(somewhat.Count == 1 && somewhat[0].Files.Count == 2, "somewhat similar level (threshold 8) groups a brightened copy at distance 5", $"got {somewhat.Count} groups");
        var slightly = service.ScanAsync([new FolderSpec(levelsDir, true)], options with { PhotoThreshold = ComparisonPresets.ThresholdFor(ComparisonLevel.SlightlySimilar) }, null, CancellationToken.None).GetAwaiter().GetResult();
        Check(slightly.Count == 1 && slightly[0].Files.Count == 2, "slightly similar level (threshold 12) groups the brightened copy", $"got {slightly.Count} groups");

        // Thumbnail loading.
        BitmapSource? thumb = ImageDecoder.LoadThumbnail(Path.Combine(dir, "mountains.png"), 160);
        Check(thumb is not null && thumb.PixelWidth == 160 && thumb.PixelHeight == 120, "thumbnail keeps aspect ratio", thumb is null ? "null" : $"{thumb.PixelWidth}x{thumb.PixelHeight}");
    }

    // ------------------------------------------------------------------ videos
    private static void TestVideoScan(string root)
    {
        Console.WriteLine("Video scan");
        string? ffmpeg = FindOnPath("ffmpeg.exe");
        if (ffmpeg is null)
        {
            Console.WriteLine("  SKIP  ffmpeg not available");
            return;
        }

        string dir = Path.Combine(root, "videos");
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "clip-a.mp4");
        string aCopy = Path.Combine(dir, "clip-a-copy.mp4");
        string aScaled = Path.Combine(dir, "clip-a-small.mp4");
        string aTrim = Path.Combine(dir, "clip-a-trim.mp4");
        string b = Path.Combine(dir, "clip-b.mp4");
        string c = Path.Combine(dir, "clip-c.mp4");

        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=15:duration=3", "-pix_fmt", "yuv420p", a]);
        File.Copy(a, aCopy);
        Run(ffmpeg, ["-y", "-v", "error", "-i", a, "-vf", "scale=160:120", "-c:v", "libx264", "-pix_fmt", "yuv420p", aScaled]);
        Run(ffmpeg, ["-y", "-v", "error", "-ss", "0.4", "-i", a, "-c:v", "libx264", "-pix_fmt", "yuv420p", aTrim]);
        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "smptebars=size=320x240:rate=15:duration=3", "-pix_fmt", "yuv420p", b]);
        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "testsrc=size=320x240:rate=15:duration=3", "-pix_fmt", "yuv420p", c]);

        var service = new VideoScanService();
        var options = new ScanOptions { VideoThreshold = 8, VideoColorTolerance = 24 };
        var groups = service.ScanAsync([new FolderSpec(dir, true)], options, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    groups: " + (groups.Count == 0 ? "(none)" : string.Join(" | ", groups.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));

        var clipA = groups.FirstOrDefault(g => g.Files.Any(f => f.Name == "clip-a.mp4"));
        Check(clipA is not null, "clip-a is in a group");
        if (clipA is not null)
        {
            Check(clipA.Files.Any(f => f.Name == "clip-a-small.mp4"), "downscaled re-encode is similar");
            Check(clipA.Files.Any(f => f.Name == "clip-a-trim.mp4"), "trimmed copy is similar");
            Check(clipA.Best.Name == "clip-a.mp4", "highest resolution copy is kept", clipA.Best.Name);
            Check(!clipA.Files.Any(f => f.Name == "clip-b.mp4" || f.Name == "clip-c.mp4"), "unrelated videos are excluded");
        }
        var item = clipA?.Files.FirstOrDefault(f => f.Name == "clip-a.mp4");
        Check(item is not null && item.Width == 320 && item.Height == 240 && item.Duration.TotalSeconds > 2.5, "video metadata is populated", item is null ? "missing" : $"{item.Width}x{item.Height} {item.Duration}");

        // Thumbnail extraction.
        byte[]? png = VideoTools.GetThumbnailPngAsync(ffmpeg, a, 0.3, 320, CancellationToken.None).GetAwaiter().GetResult();
        BitmapSource? thumb = png is null ? null : ImageDecoder.DecodeFromBytes(png);
        Check(thumb is not null && thumb.PixelWidth == 320 && thumb.PixelHeight == 240, "video frame thumbnail can be decoded", thumb is null ? "null" : $"{thumb.PixelWidth}x{thumb.PixelHeight}");

        // Duration tolerance: the trimmed copy is shorter, so requiring the same length excludes it.
        string? ffprobe = FindOnPath("ffprobe.exe");
        TimeSpan durationA = ffprobe is null ? TimeSpan.Zero : VideoTools.ProbeAsync(ffprobe, a, CancellationToken.None).GetAwaiter().GetResult()?.Duration ?? TimeSpan.Zero;
        TimeSpan durationTrim = ffprobe is null ? TimeSpan.Zero : VideoTools.ProbeAsync(ffprobe, aTrim, CancellationToken.None).GetAwaiter().GetResult()?.Duration ?? TimeSpan.Zero;
        Console.WriteLine($"    durations: clip-a={durationA.TotalSeconds:0.00}s, clip-a-trim={durationTrim.TotalSeconds:0.00}s");
        Check(VideoSignatureComparer.DurationsMatch(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(13), 2) == false && VideoSignatureComparer.DurationsMatch(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(11.5), 2), "duration tolerance compares video lengths");
        Check(VideoSignatureComparer.DurationsMatch(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10.3), 0) == false && VideoSignatureComparer.DurationsMatch(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), 0), "zero duration tolerance requires equal lengths");

        var strictDuration = service.ScanAsync([new FolderSpec(dir, true)], options with { VideoDurationToleranceSeconds = 0 }, null, CancellationToken.None).GetAwaiter().GetResult();
        var strictA = strictDuration.FirstOrDefault(g => g.Files.Any(f => f.Name == "clip-a.mp4"));
        Check(strictA is not null && !strictA.Files.Any(f => f.Name == "clip-a-trim.mp4"), "zero duration tolerance excludes the trimmed copy", strictA is null ? "no group" : string.Join(",", strictA.Files.Select(f => f.Name)));
        var looseDuration = service.ScanAsync([new FolderSpec(dir, true)], options with { VideoDurationToleranceSeconds = 5 }, null, CancellationToken.None).GetAwaiter().GetResult();
        var looseA = looseDuration.FirstOrDefault(g => g.Files.Any(f => f.Name == "clip-a.mp4"));
        Check(looseA is not null && looseA.Files.Any(f => f.Name == "clip-a-trim.mp4"), "a wider duration tolerance includes the trimmed copy");

        // Named match level "Identical": byte-for-byte copies only.
        var exact = service.ScanAsync([new FolderSpec(dir, true)], options with { VideoExactMatch = true }, null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("    identical groups: " + (exact.Count == 0 ? "(none)" : string.Join(" | ", exact.Select(g => string.Join(",", g.Files.Select(f => f.Name).OrderBy(n => n))))));
        Check(exact.Count == 1, "identical video level finds only byte-for-byte copies", $"got {exact.Count}");
        var exactGroup = exact.FirstOrDefault();
        Check(exactGroup is not null && exactGroup.Files.Count == 2 && exactGroup.Files.All(f => f.Name is "clip-a.mp4" or "clip-a-copy.mp4"),
            "identical video level excludes re-encoded and trimmed copies");
        Check(exactGroup is not null && exactGroup.Files.All(f => f.Width == 320 && f.Height == 240 && f.Duration.TotalSeconds > 2.5), "identical video level still reports video metadata");
    }

    private static void TestRecycleFailureDiagnostics(string root)
    {
        Console.WriteLine("Recycle failure diagnostics");
        string dir = Path.Combine(root, "recycle-failure-diagnostics");
        Directory.CreateDirectory(dir);
        string testId = Path.GetFileName(root);

        string deniedPath = Path.Combine(dir, $"access denied {testId}.txt");
        File.WriteAllText(deniedPath, "synthetic access-denied test file");
        int deniedCalls = 0;
        var deniedService = new FileRemovalService(_ =>
        {
            deniedCalls++;
            return new RecycleAttempt(unchecked((int)0x80070005), RecycleFailureStage.Operation, RecycledItemConfirmed: false);
        });
        RemovalOutcome deniedOutcome = deniedService.RemoveAsync([FileItem.FromPath(deniedPath)], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        string? deniedMessage = deniedOutcome.Errors.Count == 1 ? deniedOutcome.Errors[0].Message : null;
        Check(deniedMessage is not null
            && deniedMessage.Contains("denied access", StringComparison.OrdinalIgnoreCase)
            && deniedMessage.Contains("0x80070005", StringComparison.Ordinal)
            && deniedMessage.Contains("Stage: RecycleItem", StringComparison.Ordinal), "simulated access denied includes its HRESULT and failure stage", deniedMessage);
        Check(deniedCalls == 1 && deniedOutcome.RemovedPaths.Count == 0 && deniedOutcome.FreedBytes == 0 && File.Exists(deniedPath),
            "access denied neither retries nor removes the synthetic file");
        Check(deniedMessage is not null && !deniedMessage.Contains(deniedPath, StringComparison.OrdinalIgnoreCase),
            "recycle error omits the complete file path");

        string transferDeniedPath = Path.Combine(dir, $"transfer denied {testId}.png");
        File.WriteAllBytes(transferDeniedPath, MakeArt(480, 360, ArtScene.Mountains, 1.0));
        int transferDeniedCalls = 0;
        var transferDeniedService = new FileRemovalService(_ =>
        {
            transferDeniedCalls++;
            return new RecycleAttempt(unchecked((int)0x80270021), RecycleFailureStage.Operation, RecycledItemConfirmed: false);
        });
        RemovalOutcome transferDeniedOutcome = transferDeniedService.RemoveAsync([FileItem.FromPath(transferDeniedPath)], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        string? transferDeniedMessage = transferDeniedOutcome.Errors.Count == 1 ? transferDeniedOutcome.Errors[0].Message : null;
        Check(transferDeniedMessage is not null
            && transferDeniedMessage.Contains("denied access", StringComparison.OrdinalIgnoreCase)
            && transferDeniedMessage.Contains("0x80270021", StringComparison.Ordinal)
            && transferDeniedMessage.Contains("Stage: RecycleItem", StringComparison.Ordinal),
            "simulated 0x80270021 includes its HRESULT and RecycleItem stage", transferDeniedMessage);
        Check(transferDeniedCalls == 1
            && transferDeniedOutcome.RemovedPaths.Count == 0
            && transferDeniedOutcome.FreedBytes == 0
            && File.Exists(transferDeniedPath),
            "simulated 0x80270021 neither retries, counts bytes nor alters the synthetic image");
        Check(transferDeniedMessage is not null
            && !transferDeniedMessage.Contains(transferDeniedPath, StringComparison.OrdinalIgnoreCase),
            "simulated 0x80270021 diagnostic omits the complete file path");

        string unavailablePath = Path.Combine(dir, $"no recycle bin {testId}.txt");
        File.WriteAllText(unavailablePath, "synthetic unavailable-destination test file");
        int unavailableCalls = 0;
        var unavailableService = new FileRemovalService(_ =>
        {
            unavailableCalls++;
            return new RecycleAttempt(unchecked((int)0x8027003A), RecycleFailureStage.Operation, RecycledItemConfirmed: false);
        });
        RemovalOutcome unavailableOutcome = unavailableService.RemoveAsync([FileItem.FromPath(unavailablePath)], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        string? unavailableMessage = unavailableOutcome.Errors.Count == 1 ? unavailableOutcome.Errors[0].Message : null;
        Check(unavailableMessage is not null
            && unavailableMessage.Contains("Recycle Bin is unavailable", StringComparison.Ordinal)
            && unavailableMessage.Contains("0x8027003A", StringComparison.Ordinal), "simulated unavailable Recycle Bin includes its HRESULT", unavailableMessage);
        Check(unavailableCalls == 1 && unavailableOutcome.RemovedPaths.Count == 0 && unavailableOutcome.FreedBytes == 0 && File.Exists(unavailablePath),
            "unavailable Recycle Bin neither retries nor removes the synthetic file");

        string cancelledPath = Path.Combine(dir, $"cancelled {testId}.txt");
        File.WriteAllText(cancelledPath, "synthetic cancellation test file");
        int cancelledCalls = 0;
        var cancelledService = new FileRemovalService(_ =>
        {
            cancelledCalls++;
            return new RecycleAttempt(unchecked((int)0x80270000), RecycleFailureStage.Operation, RecycledItemConfirmed: false);
        });
        RemovalOutcome cancelledOutcome = cancelledService.RemoveAsync([FileItem.FromPath(cancelledPath)], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        string? cancelledMessage = cancelledOutcome.Errors.Count == 1 ? cancelledOutcome.Errors[0].Message : null;
        Check(cancelledMessage is not null
            && cancelledMessage.Contains("cancelled", StringComparison.OrdinalIgnoreCase)
            && cancelledMessage.Contains("0x80270000", StringComparison.Ordinal), "simulated cancellation includes its HRESULT", cancelledMessage);
        Check(cancelledCalls == 1 && cancelledOutcome.RemovedPaths.Count == 0 && cancelledOutcome.FreedBytes == 0 && File.Exists(cancelledPath),
            "cancellation neither retries nor removes the synthetic file");
    }

    // ------------------------------------------------------------------ removal
    private static void TestRemoval(string root)
    {
        Console.WriteLine("Removal");
        TestRecycleBinIdentityMatching(root);
        TestRecycleBinLookupRetries();
        string dir = Path.Combine(root, "remove");
        Directory.CreateDirectory(dir);

        string testId = Path.GetFileName(root);
        string recyclePath = Path.Combine(dir, $"recycle (cópia) {testId}.txt");
        string secondRecyclePath = Path.Combine(dir, $"recycle with spaces {testId}.txt");
        string lockedPath = Path.Combine(dir, $"locked {testId}.txt");
        File.WriteAllText(recyclePath, "synthetic file with accents and parentheses");
        File.WriteAllText(secondRecyclePath, "synthetic file with spaces");
        File.WriteAllText(lockedPath, "synthetic file held without delete sharing");
        string readOnlyPermanentPath = Path.Combine(dir, "permanent-read-only.bin");
        File.WriteAllBytes(readOnlyPermanentPath, new byte[300_000]);
        File.SetAttributes(readOnlyPermanentPath, FileAttributes.ReadOnly);
        string directDeletePath = Path.Combine(dir, $"permanent direct delete {testId}.bin");
        byte[] directDeleteContent = System.Text.Encoding.UTF8.GetBytes("synthetic content stays readable through an open handle");
        File.WriteAllBytes(directDeletePath, directDeleteContent);
        string missingPath = Path.Combine(dir, "missing.txt");

        var service = new FileRemovalService();
        var recycleItem = FileItem.FromPath(recyclePath);
        var secondRecycleItem = FileItem.FromPath(secondRecyclePath);
        var lockedItem = FileItem.FromPath(lockedPath);
        var missingItem = new FileItem { Path = missingPath, Name = "missing.txt" };
        using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var recycleOutcome = service.RemoveAsync([recycleItem, lockedItem, missingItem, secondRecycleItem], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
            Check(recycleOutcome.RemovedPaths.Count == 2
                && recycleOutcome.RemovedPaths.Contains(recyclePath)
                && recycleOutcome.RemovedPaths.Contains(secondRecyclePath), "batch recycle reports only confirmed successes",
                string.Join("; ", recycleOutcome.Errors.Select(e => e.Message)));
            Check(recycleOutcome.Errors.Count == 2
                && recycleOutcome.Errors.Any(e => e.Path == lockedPath)
                && recycleOutcome.Errors.Any(e => e.Path == missingPath), "batch recycle reports locked and missing files",
                string.Join("; ", recycleOutcome.Errors.Select(e => e.Message)));
            FileRemovalError? lockedError = recycleOutcome.Errors.FirstOrDefault(e => e.Path == lockedPath);
            Check(lockedError is not null
                && (lockedError.Message.Contains("in use", StringComparison.OrdinalIgnoreCase)
                    || lockedError.Message.Contains("locked", StringComparison.OrdinalIgnoreCase)),
                "locked file is identified as in use", lockedError?.Message);
            FileRemovalError? missingError = recycleOutcome.Errors.FirstOrDefault(e => e.Path == missingPath);
            Check(missingError is not null && missingError.Message.Contains("no longer exists", StringComparison.OrdinalIgnoreCase),
                "missing file is identified", missingError?.Message);
            Check(recycleOutcome.FreedBytes == recycleItem.Size + secondRecycleItem.Size, "batch recycle freed bytes include only confirmed successes");
            Check(File.Exists(lockedPath), "recycle leaves a file locked without delete sharing untouched");
        }

        Check(TryRestoreRecycleBinItem(recyclePath, root), "recycle sends accented parenthesized name to the Recycle Bin");
        Check(TryRestoreRecycleBinItem(secondRecyclePath, root), "recycle sends spaced name to the Recycle Bin");

        string pngBeforeReadPath = Path.Combine(dir, $"photo before read {testId}.png");
        string jpegBeforeReadPath = Path.Combine(dir, $"photo before read {testId}.jpg");
        string pngAfterReadPath = Path.Combine(dir, $"photo after read {testId}.png");
        string jpegAfterReadPath = Path.Combine(dir, $"photo after read {testId}.jpg");
        byte[] imagePixels = MakeArt(480, 360, ArtScene.Mountains, 1.0);
        byte[] jpegPixels = MakeArt(200, 150, ArtScene.Mountains, 1.0);
        WritePng(pngBeforeReadPath, imagePixels);
        WriteJpeg(jpegBeforeReadPath, jpegPixels, 85);
        WritePng(pngAfterReadPath, imagePixels);
        WriteJpeg(jpegAfterReadPath, jpegPixels, 85);
        string[] imagePaths = [pngBeforeReadPath, jpegBeforeReadPath, pngAfterReadPath, jpegAfterReadPath];
        Check(imagePaths.All(File.Exists), "synthetic PNG and JPEG removal targets exist in the isolated test folder");

        foreach (string imagePath in new[] { pngBeforeReadPath, jpegBeforeReadPath })
        {
            FileItem image = FileItem.FromPath(imagePath);
            RemovalOutcome singleImageOutcome = service.RemoveAsync([image], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
            Check(singleImageOutcome.RemovedPaths.Count == 1
                && singleImageOutcome.RemovedPaths.Contains(imagePath)
                && singleImageOutcome.Errors.Count == 0
                && singleImageOutcome.FreedBytes == image.Size,
                $"single un-read image recycle confirms {Path.GetExtension(imagePath)} and counts its bytes",
                string.Join("; ", singleImageOutcome.Errors.Select(e => e.Message)));
            Check(!File.Exists(imagePath) && TryRestoreRecycleBinItem(imagePath, root),
                $"single un-read {Path.GetExtension(imagePath)} image can be restored from the Recycle Bin");
        }

        ImageFingerprint pngFingerprint = ImageDecoder.ComputeFingerprint(pngAfterReadPath, CancellationToken.None);
        BitmapSource pngThumbnail = ImageDecoder.LoadThumbnail(pngAfterReadPath, 160);
        ImageFingerprint jpegFingerprint = ImageDecoder.ComputeFingerprint(jpegAfterReadPath, CancellationToken.None);
        BitmapSource jpegThumbnail = ImageDecoder.LoadThumbnail(jpegAfterReadPath, 160);
        Check(pngFingerprint.Width == 480 && pngFingerprint.Height == 360
            && pngThumbnail.PixelWidth == 160 && pngThumbnail.PixelHeight == 120
            && jpegFingerprint.Width == 200 && jpegFingerprint.Height == 150
            && jpegThumbnail.PixelWidth == 160 && jpegThumbnail.PixelHeight == 120,
            "synthetic PNG and JPEG analysis and thumbnail reads complete before recycle");

        FileItem[] readImageItems = [FileItem.FromPath(pngAfterReadPath), FileItem.FromPath(jpegAfterReadPath)];
        RemovalOutcome readImagesOutcome = service.RemoveAsync(readImageItems, RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        Check(readImagesOutcome.RemovedPaths.Count == 2
            && readImagesOutcome.RemovedPaths.Contains(pngAfterReadPath)
            && readImagesOutcome.RemovedPaths.Contains(jpegAfterReadPath)
            && readImagesOutcome.Errors.Count == 0,
            "batch recycle confirms PNG and JPEG after analysis and thumbnail reads",
            string.Join("; ", readImagesOutcome.Errors.Select(e => e.Message)));
        Check(readImagesOutcome.FreedBytes == readImageItems.Sum(item => item.Size),
            "batch image recycle counts bytes only for confirmed items");
        bool pngAfterReadRestored = !File.Exists(pngAfterReadPath) && TryRestoreRecycleBinItem(pngAfterReadPath, root);
        bool jpegAfterReadRestored = !File.Exists(jpegAfterReadPath) && TryRestoreRecycleBinItem(jpegAfterReadPath, root);
        Check(pngAfterReadRestored && jpegAfterReadRestored,
            "PNG and JPEG recycled after reads are restorable");

        var readOnlyPermanentItem = new FileItem { Path = readOnlyPermanentPath, Name = "permanent-read-only.bin", Size = 300_000 };
        var permanentOutcome = service.RemoveAsync([readOnlyPermanentItem], RemovalMethod.Permanent).GetAwaiter().GetResult();
        Check(permanentOutcome.RemovedPaths.Contains(readOnlyPermanentPath) && !File.Exists(readOnlyPermanentPath), "permanent delete removes read-only files", string.Join("; ", permanentOutcome.Errors.Select(e => e.Message)));
        Check(permanentOutcome.FreedBytes == 300_000, "freed bytes are reported");

        var directDeleteItem = FileItem.FromPath(directDeletePath);
        using (var openHandle = new FileStream(directDeletePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            RemovalOutcome directDeleteOutcome = service.RemoveAsync([directDeleteItem], RemovalMethod.Permanent).GetAwaiter().GetResult();
            openHandle.Position = 0;
            byte[] contentThroughOpenHandle = new byte[directDeleteContent.Length];
            int bytesRead = openHandle.Read(contentThroughOpenHandle);
            Check(directDeleteOutcome.RemovedPaths.Contains(directDeletePath) && directDeleteOutcome.Errors.Count == 0
                && !File.Exists(directDeletePath), "permanent delete removes a file while a read/delete-shared handle is open",
                string.Join("; ", directDeleteOutcome.Errors.Select(e => e.Message)));
            Check(bytesRead == directDeleteContent.Length && contentThroughOpenHandle.SequenceEqual(directDeleteContent),
                "permanent delete leaves content readable and unchanged through an open handle");
        }
        Check(!File.Exists(directDeletePath), "permanently deleted file stays absent after the open handle closes");
    }

    private enum RecycleBinMatchStatus
    {
        NoMatch,
        Unique,
        IncompleteMetadata,
        Ambiguous
    }

    private readonly record struct RecycleBinItemMetadata(string? DisplayName, string? DeletedFrom, string? FileName);

    private readonly record struct RecycleBinMatchResult(
        RecycleBinMatchStatus Status,
        int Index,
        int MatchCount,
        int IncompleteMetadataCount,
        int DirectoryMatchCount,
        int FileNameMatchCount);

    private enum RecycleBinAttemptStatus
    {
        Restored,
        NoMatch,
        IncompleteMetadata,
        Ambiguous,
        CatalogUnavailable,
        RestoreFailed
    }

    private readonly record struct RecycleBinAttemptResult(
        RecycleBinAttemptStatus Status,
        int EntryCount,
        int MatchCount,
        int IncompleteMetadataCount,
        int DirectoryMatchCount,
        int FileNameMatchCount,
        int ErrorCode);

    private static void TestRecycleBinIdentityMatching(string root)
    {
        Console.WriteLine("Recycle Bin identity matching");
        string targetPath = Path.Combine(root, "identity checks", "álbum (teste) 01.png");
        string targetDirectory = Path.GetDirectoryName(Path.GetFullPath(targetPath))!;
        string targetName = Path.GetFileName(targetPath);

        RecycleBinMatchResult hiddenExtension = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata("álbum (teste) 01", targetDirectory, targetName)]);
        Check(hiddenExtension.Status == RecycleBinMatchStatus.Unique && hiddenExtension.Index == 0,
            "Recycle Bin identity uses original metadata when the displayed name hides the extension");

        string extendedPrefix = new string((char)92, 2) + "?" + (char)92;
        RecycleBinMatchResult extendedPath = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata("álbum (teste) 01", extendedPrefix + targetDirectory, targetName)]);
        Check(extendedPath.Status == RecycleBinMatchStatus.Unique && extendedPath.Index == 0,
            "Recycle Bin identity normalizes extended-length original folder paths");

        RecycleBinMatchResult anotherFolder = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata(targetName, Path.Combine(root, "different folder"), targetName)]);
        Check(anotherFolder.Status == RecycleBinMatchStatus.NoMatch,
            "Recycle Bin identity rejects the same original name from another folder");

        RecycleBinMatchResult anotherExtension = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata("álbum (teste) 01", targetDirectory, Path.ChangeExtension(targetName, ".jpg"))]);
        Check(anotherExtension.Status == RecycleBinMatchStatus.NoMatch,
            "Recycle Bin identity rejects a different original extension");

        RecycleBinMatchResult missingFolder = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata(targetName, null, targetName)]);
        RecycleBinMatchResult missingName = ResolveRecycleBinItem(targetPath,
            [new RecycleBinItemMetadata(targetName, targetDirectory, null)]);
        Check(missingFolder.Status == RecycleBinMatchStatus.IncompleteMetadata
            && missingName.Status == RecycleBinMatchStatus.IncompleteMetadata,
            "Recycle Bin identity rejects incomplete original-path metadata");

        RecycleBinItemMetadata matchingEntry = new("álbum (teste) 01", targetDirectory, targetName);
        RecycleBinMatchResult ambiguous = ResolveRecycleBinItem(targetPath, [matchingEntry, matchingEntry]);
        Check(ambiguous.Status == RecycleBinMatchStatus.Ambiguous && ambiguous.MatchCount == 2,
            "Recycle Bin identity rejects ambiguous exact matches");
    }

    private static void TestRecycleBinLookupRetries()
    {
        Console.WriteLine("Recycle Bin lookup retries");
        int delayedAttempts = 0;
        int delayedRestoreRequests = 0;
        int delayedWaits = 0;
        RecycleBinAttemptResult delayedResult = QueryRecycleBinUntilDecision(() =>
        {
            delayedAttempts++;
            if (delayedAttempts == 1)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.NoMatch, 2, 0, 0, 0, 0, 0);
            if (delayedAttempts == 2)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.IncompleteMetadata, 2, 0, 1, 0, 0, 0);

            delayedRestoreRequests++;
            return new RecycleBinAttemptResult(RecycleBinAttemptStatus.Restored, 2, 1, 0, 1, 1, 0);
        }, 5, () => delayedWaits++);
        Check(delayedResult.Status == RecycleBinAttemptStatus.Restored
            && delayedAttempts == 3 && delayedWaits == 2 && delayedRestoreRequests == 1,
            "Recycle Bin lookup finds a delayed item and requests restoration once");

        int expiredAttempts = 0;
        int expiredRestoreRequests = 0;
        int expiredWaits = 0;
        RecycleBinAttemptResult expiredResult = QueryRecycleBinUntilDecision(() =>
        {
            expiredAttempts++;
            return new RecycleBinAttemptResult(RecycleBinAttemptStatus.NoMatch, 2, 0, 0, 0, 0, 0);
        }, 4, () => expiredWaits++);
        Check(expiredResult.Status == RecycleBinAttemptStatus.NoMatch
            && expiredAttempts == 4 && expiredWaits == 3 && expiredRestoreRequests == 0,
            "Recycle Bin lookup expires after a bounded number of attempts without restoring");

        int failedRestoreAttempts = 0;
        int failedRestoreRequests = 0;
        int failedRestoreWaits = 0;
        RecycleBinAttemptResult failedRestoreResult = QueryRecycleBinUntilDecision(() =>
        {
            failedRestoreAttempts++;
            failedRestoreRequests++;
            return new RecycleBinAttemptResult(RecycleBinAttemptStatus.RestoreFailed, 2, 1, 0, 1, 1, unchecked((int)0x80004005));
        }, 5, () => failedRestoreWaits++);
        Check(failedRestoreResult.Status == RecycleBinAttemptStatus.RestoreFailed
            && failedRestoreAttempts == 1 && failedRestoreRequests == 1 && failedRestoreWaits == 0,
            "Recycle Bin lookup does not retry after its single restore request fails");
    }

    private static RecycleBinMatchResult ResolveRecycleBinItem(
        string expectedPath,
        IReadOnlyList<RecycleBinItemMetadata> entries)
    {
        string fullExpectedPath = Path.GetFullPath(expectedPath);
        string? expectedDirectory = Path.GetDirectoryName(fullExpectedPath);
        string expectedFileName = Path.GetFileName(fullExpectedPath);
        if (!TryNormalizeRecycleBinDirectory(expectedDirectory, out string normalizedExpectedDirectory))
            return new RecycleBinMatchResult(RecycleBinMatchStatus.IncompleteMetadata, -1, 0, entries.Count, 0, 0);

        int matchIndex = -1;
        int matchCount = 0;
        int incompleteMetadataCount = 0;
        int directoryMatchCount = 0;
        int fileNameMatchCount = 0;
        for (int index = 0; index < entries.Count; index++)
        {
            RecycleBinItemMetadata entry = entries[index];
            if (!TryNormalizeRecycleBinDirectory(entry.DeletedFrom, out string deletedFrom)
                || string.IsNullOrWhiteSpace(entry.FileName))
            {
                incompleteMetadataCount++;
                continue;
            }

            bool directoryMatches = string.Equals(deletedFrom, normalizedExpectedDirectory, StringComparison.OrdinalIgnoreCase);
            bool fileNameMatches = string.Equals(entry.FileName, expectedFileName, StringComparison.OrdinalIgnoreCase);
            if (directoryMatches) directoryMatchCount++;
            if (fileNameMatches) fileNameMatchCount++;
            if (!directoryMatches || !fileNameMatches) continue;

            matchIndex = index;
            matchCount++;
        }

        if (matchCount > 1)
            return new RecycleBinMatchResult(RecycleBinMatchStatus.Ambiguous, -1, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount);
        if (incompleteMetadataCount > 0)
            return new RecycleBinMatchResult(RecycleBinMatchStatus.IncompleteMetadata, -1, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount);
        if (matchCount == 0)
            return new RecycleBinMatchResult(RecycleBinMatchStatus.NoMatch, -1, 0, 0, directoryMatchCount, fileNameMatchCount);
        return new RecycleBinMatchResult(RecycleBinMatchStatus.Unique, matchIndex, 1, 0, directoryMatchCount, fileNameMatchCount);
    }

    private static bool TryNormalizeRecycleBinDirectory(string? path, out string normalizedPath)
    {
        normalizedPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            string pathWithoutExtendedPrefix = path;
            char directorySeparator = (char)92;
            string extendedPrefix = new string(directorySeparator, 2) + "?" + directorySeparator;
            string extendedUncPrefix = extendedPrefix + "UNC" + directorySeparator;
            if (path.StartsWith(extendedUncPrefix, StringComparison.OrdinalIgnoreCase))
                pathWithoutExtendedPrefix = new string(directorySeparator, 2) + path[extendedUncPrefix.Length..];
            else if (path.StartsWith(extendedPrefix, StringComparison.OrdinalIgnoreCase))
                pathWithoutExtendedPrefix = path[extendedPrefix.Length..];

            if (!Path.IsPathFullyQualified(pathWithoutExtendedPrefix)) return false;
            normalizedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pathWithoutExtendedPrefix));
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool TryRestoreRecycleBinItem(string path, string testRoot)
    {
        if (File.Exists(path) || Directory.Exists(path)) return false;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
            string fullTestRoot = Path.GetFullPath(testRoot);
            string relativePath = Path.GetRelativePath(fullTestRoot, fullPath);
            if (Path.IsPathRooted(relativePath)
                || string.Equals(relativePath, ".", StringComparison.OrdinalIgnoreCase)
                || string.Equals(relativePath, "..", StringComparison.OrdinalIgnoreCase)
                || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || relativePath.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
            {
                Console.WriteLine("Recycle Bin verification failed (stage=target reason=outside-test-root).");
                return false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Recycle Bin verification failed (stage=target code=0x{unchecked((uint)ex.HResult):X8}).");
            return false;
        }

        const int lookupAttempts = 10;
        const int lookupDelayMilliseconds = 100;
        RecycleBinAttemptResult result = QueryRecycleBinUntilDecision(
            () => TryRestoreRecycleBinItemOnce(fullPath),
            lookupAttempts,
            () => Thread.Sleep(lookupDelayMilliseconds));
        if (result.Status == RecycleBinAttemptStatus.Restored) return true;

        WriteRecycleBinFailure(result);
        return false;
    }

    private static RecycleBinAttemptResult QueryRecycleBinUntilDecision(
        Func<RecycleBinAttemptResult> query,
        int maxAttempts,
        Action? waitBeforeRetry)
    {
        if (maxAttempts <= 0) throw new ArgumentOutOfRangeException(nameof(maxAttempts));

        RecycleBinAttemptResult result = new(RecycleBinAttemptStatus.NoMatch, 0, 0, 0, 0, 0, 0);
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            result = query();
            if (result.Status != RecycleBinAttemptStatus.NoMatch
                && result.Status != RecycleBinAttemptStatus.IncompleteMetadata) return result;

            if (attempt + 1 < maxAttempts) waitBeforeRetry?.Invoke();
        }

        return result;
    }

    private static RecycleBinAttemptResult TryRestoreRecycleBinItemOnce(string path)
    {
        object? shell = null;
        object? recycleBin = null;
        object? items = null;
        var shellItems = new List<object?>();
        int entryCount = 0;
        int matchCount = 0;
        int incompleteMetadataCount = 0;
        int directoryMatchCount = 0;
        int fileNameMatchCount = 0;
        bool restoreAttempted = false;
        try
        {
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.CatalogUnavailable, 0, 0, 0, 0, 0, 0);

            shell = Activator.CreateInstance(shellType);
            if (shell is null)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.CatalogUnavailable, 0, 0, 0, 0, 0, 0);

            dynamic shellAutomation = shell;
            recycleBin = shellAutomation.Namespace(10);
            if (recycleBin is null)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.CatalogUnavailable, 0, 0, 0, 0, 0, 0);

            dynamic recycleFolder = recycleBin;
            items = recycleFolder.Items();
            if (items is null)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.CatalogUnavailable, 0, 0, 0, 0, 0, 0);

            dynamic recycleItems = items;
            entryCount = (int)recycleItems.Count;
            var metadata = new List<RecycleBinItemMetadata>(entryCount);
            for (int index = 0; index < entryCount; index++)
            {
                object? item = recycleItems.Item(index);
                shellItems.Add(item);
                if (item is null)
                {
                    metadata.Add(new RecycleBinItemMetadata(null, null, null));
                    continue;
                }

                dynamic shellItem = item;
                string? displayName = shellItem.Name as string;
                string? deletedFrom = shellItem.ExtendedProperty("System.Recycle.DeletedFrom") as string;
                string? originalFileName = shellItem.ExtendedProperty("System.FileName") as string;
                metadata.Add(new RecycleBinItemMetadata(displayName, deletedFrom, originalFileName));
            }

            RecycleBinMatchResult match = ResolveRecycleBinItem(path, metadata);
            matchCount = match.MatchCount;
            incompleteMetadataCount = match.IncompleteMetadataCount;
            directoryMatchCount = match.DirectoryMatchCount;
            fileNameMatchCount = match.FileNameMatchCount;
            if (match.Status == RecycleBinMatchStatus.Ambiguous)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.Ambiguous, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, 0);
            if (match.Status == RecycleBinMatchStatus.IncompleteMetadata)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.IncompleteMetadata, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, 0);
            if (match.Status == RecycleBinMatchStatus.NoMatch)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.NoMatch, entryCount, 0, 0, directoryMatchCount, fileNameMatchCount, 0);
            if (match.Index < 0 || match.Index >= shellItems.Count || shellItems[match.Index] is not { } matchingItem)
                return new RecycleBinAttemptResult(RecycleBinAttemptStatus.CatalogUnavailable, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, 0);

            dynamic recycleItem = matchingItem;
            restoreAttempted = true;
            recycleItem.InvokeVerb("undelete");
            for (int attempt = 0; attempt < 20 && !File.Exists(path); attempt++) Thread.Sleep(50);
            return File.Exists(path)
                ? new RecycleBinAttemptResult(RecycleBinAttemptStatus.Restored, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, 0)
                : new RecycleBinAttemptResult(RecycleBinAttemptStatus.RestoreFailed, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, 0);
        }
        catch (Exception ex)
        {
            RecycleBinAttemptStatus status = restoreAttempted
                ? File.Exists(path) ? RecycleBinAttemptStatus.Restored : RecycleBinAttemptStatus.RestoreFailed
                : RecycleBinAttemptStatus.CatalogUnavailable;
            return new RecycleBinAttemptResult(status, entryCount, matchCount, incompleteMetadataCount, directoryMatchCount, fileNameMatchCount, ex.HResult);
        }
        finally
        {
            foreach (object? item in shellItems) ReleaseComObject(item);
            ReleaseComObject(items);
            ReleaseComObject(recycleBin);
            ReleaseComObject(shell);
        }
    }

    private static void WriteRecycleBinFailure(RecycleBinAttemptResult result)
    {
        string diagnostic = result.Status switch
        {
            RecycleBinAttemptStatus.NoMatch => $"stage=match reason=not-found entries={result.EntryCount} matches={result.MatchCount} folderMatches={result.DirectoryMatchCount} nameMatches={result.FileNameMatchCount}",
            RecycleBinAttemptStatus.IncompleteMetadata => $"stage=metadata reason=missing entries={result.EntryCount} matches={result.MatchCount} incomplete={result.IncompleteMetadataCount} folderMatches={result.DirectoryMatchCount} nameMatches={result.FileNameMatchCount}",
            RecycleBinAttemptStatus.Ambiguous => $"stage=match reason=ambiguous entries={result.EntryCount} matches={result.MatchCount} folderMatches={result.DirectoryMatchCount} nameMatches={result.FileNameMatchCount}",
            RecycleBinAttemptStatus.CatalogUnavailable => $"stage=catalog code=0x{unchecked((uint)result.ErrorCode):X8}",
            RecycleBinAttemptStatus.RestoreFailed => $"stage=restore code=0x{unchecked((uint)result.ErrorCode):X8}",
            _ => "stage=unknown"
        };
        Console.WriteLine($"Recycle Bin verification failed ({diagnostic}).");
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
    }

    private static void TestIndividualRemovalConfirmations(string root)
    {
        Console.WriteLine("Individual removal confirmations");
        string dir = Path.Combine(root, "individual-removal-confirmations");
        Directory.CreateDirectory(dir);
        string testId = Path.GetFileName(root);

        foreach (RemovalMethod method in new[] { RemovalMethod.RecycleBin, RemovalMethod.Permanent })
        {
            foreach (bool legacySetting in new[] { true, false })
            {
                string setting = legacySetting ? "legacy-on" : "legacy-off";
                string declinedPath = Path.Combine(dir, $"{testId}-{method}-{setting}-declined.txt");
                File.WriteAllText(declinedPath, "synthetic confirmation test file");
                var declinedItem = FileItem.FromPath(declinedPath);
                var declineDialogs = new RecordingDialogService { ConfirmResult = false };
                var declineSession = CreateModeSession(root, new AppSettings { ConfirmBeforeCleaning = legacySetting }, declineDialogs);

                InvokeIndividualRemoval(declineSession, declinedItem, method);

                Check(declineDialogs.Confirmations.Count == 1,
                    $"{method} decline asks for confirmation with legacy setting {legacySetting}");
                Check(File.Exists(declinedPath), $"{method} decline preserves the file with legacy setting {legacySetting}");
                Check(HasExpectedIndividualConfirmation(declineDialogs, declinedItem, method),
                    $"{method} confirmation identifies file, size, and action with legacy setting {legacySetting}");

                string acceptedPath = Path.Combine(dir, $"{testId}-{method}-{setting}-accepted.txt");
                File.WriteAllText(acceptedPath, "synthetic confirmation test file");
                var acceptedItem = FileItem.FromPath(acceptedPath);
                var acceptDialogs = new RecordingDialogService { ConfirmResult = true };
                var acceptSession = CreateModeSession(root, new AppSettings { ConfirmBeforeCleaning = legacySetting }, acceptDialogs);

                InvokeIndividualRemoval(acceptSession, acceptedItem, method);

                Check(acceptDialogs.Confirmations.Count == 1,
                    $"{method} acceptance asks for confirmation with legacy setting {legacySetting}");
                bool acceptedRemoval = method == RemovalMethod.RecycleBin
                    ? TryRestoreRecycleBinItem(acceptedPath, root)
                    : !File.Exists(acceptedPath);
                Check(acceptedRemoval, $"{method} acceptance processes the file with legacy setting {legacySetting}");
            }
        }

        string primaryPath = Path.Combine(dir, $"{testId}-reentrant-primary.txt");
        string secondaryPath = Path.Combine(dir, $"{testId}-reentrant-secondary.txt");
        File.WriteAllText(primaryPath, "synthetic primary test file");
        File.WriteAllText(secondaryPath, "synthetic secondary test file");
        var primaryItem = FileItem.FromPath(primaryPath);
        var secondaryItem = FileItem.FromPath(secondaryPath);
        var reentrantDialogs = new RecordingDialogService { ConfirmResult = true };
        var reentrantSession = CreateModeSession(root, new AppSettings { ConfirmBeforeCleaning = false }, reentrantDialogs);
        reentrantDialogs.OnConfirm = () => InvokeIndividualRemoval(reentrantSession, secondaryItem, RemovalMethod.Permanent);

        InvokeIndividualRemoval(reentrantSession, primaryItem, RemovalMethod.RecycleBin);

        Check(reentrantDialogs.Confirmations.Count == 1, "individual removal blocks reentrant removal during confirmation");
        Check(File.Exists(secondaryPath), "reentrant individual removal leaves the second file untouched");
        Check(!File.Exists(primaryPath), "confirmed outer individual removal processes its file");
        Check(TryRestoreRecycleBinItem(primaryPath, root), "reentrant confirmation sends the captured file to the Recycle Bin");
    }

    private static void TestBatchRemovalConfirmations(string root)
    {
        Console.WriteLine("Batch removal confirmations");
        string testId = Path.GetFileName(root);
        foreach (RemovalMethod method in new[] { RemovalMethod.RecycleBin, RemovalMethod.Permanent })
        {
            foreach (bool legacySetting in new[] { true, false })
            {
                string setting = legacySetting ? "legacy-on" : "legacy-off";
                var declineDialogs = new RecordingDialogService { ConfirmResult = false };
                var declineSettings = new AppSettings
                {
                    ConfirmBeforeCleaning = legacySetting,
                    PreferredRemovalMethod = method,
                    MinimumFileSizeKb = 0
                };
                ModeSessionViewModel declineSession = CreateDuplicateScanSession(root, $"{testId}-batch-{method}-{setting}-declined", declineSettings, declineDialogs);
                GroupViewModel? declineGroup = declineSession.Groups.FirstOrDefault(g => g.Files.Count == 3);
                if (declineGroup is null)
                {
                    Check(false, $"{method} decline scan produces a three-file group with legacy setting {legacySetting}");
                    continue;
                }

                FileItem declinedFile = declineGroup.Files[1];
                FileItem secondDeclinedFile = declineGroup.Files[2];
                declinedFile.IsSelected = true;
                secondDeclinedFile.IsSelected = true;
                string[] declinedPaths = declineGroup.Files.Select(f => f.Path).ToArray();
                int previousFoundCount = declineSession.FilesFound;
                bool busyDuringDecline = false;
                declineDialogs.OnConfirm = () =>
                {
                    busyDuringDecline = declineSession.IsRemoving;
                    declineSession.RunRemovalCommand.Execute(null);
                };

                bool declineStarted = ExecuteBatchRemovalAndWait(declineSession);

                Check(declineStarted && busyDuringDecline,
                    $"{method} decline reserves removal state during confirmation with legacy setting {legacySetting}");
                Check(declineDialogs.Confirmations.Count == 1,
                    $"{method} decline prompts only once with legacy setting {legacySetting}");
                Check(HasExpectedBatchConfirmation(declineDialogs, declinedFile, method, 2),
                    $"{method} batch dialog shows count, total size, and action with legacy setting {legacySetting}");
                Check(declinedPaths.All(File.Exists)
                    && declineSession.SelectedCount == 2 && declinedFile.IsSelected && secondDeclinedFile.IsSelected
                    && declineSession.FilesFound == previousFoundCount
                    && declineSession.Groups.Contains(declineGroup),
                    $"{method} decline preserves files, selection, and results with legacy setting {legacySetting}");

                declinedFile.IsSelected = false;
                secondDeclinedFile.IsSelected = false;
                bool emptyStarted = ExecuteBatchRemovalAndWait(declineSession);
                Check(!emptyStarted && declineDialogs.Confirmations.Count == 1 && declinedPaths.All(File.Exists),
                    $"{method} empty selection does not prompt or remove files with legacy setting {legacySetting}");

                var acceptDialogs = new RecordingDialogService { ConfirmResult = true };
                var acceptSettings = new AppSettings
                {
                    ConfirmBeforeCleaning = legacySetting,
                    PreferredRemovalMethod = method,
                    MinimumFileSizeKb = 0
                };
                ModeSessionViewModel acceptSession = CreateDuplicateScanSession(root, $"{testId}-batch-{method}-{setting}-accepted", acceptSettings, acceptDialogs);
                GroupViewModel? acceptGroup = acceptSession.Groups.FirstOrDefault(g => g.Files.Count == 3);
                if (acceptGroup is null)
                {
                    Check(false, $"{method} accept scan produces a three-file group with legacy setting {legacySetting}");
                    continue;
                }

                FileItem selectedAtConfirmation = acceptGroup.Files[1];
                FileItem selectedAfterConfirmation = acceptGroup.Files[0];
                FileItem unchangedFile = acceptGroup.Files[2];
                selectedAtConfirmation.IsSelected = true;
                bool busyDuringAcceptance = false;
                acceptDialogs.OnConfirm = () =>
                {
                    busyDuringAcceptance = acceptSession.IsRemoving;
                    selectedAtConfirmation.IsSelected = false;
                    selectedAfterConfirmation.IsSelected = true;
                };

                bool acceptStarted = ExecuteBatchRemovalAndWait(acceptSession);

                Check(acceptStarted && busyDuringAcceptance && acceptDialogs.Confirmations.Count == 1,
                    $"{method} acceptance confirms once while removal is reserved with legacy setting {legacySetting}");
                Check(HasExpectedBatchConfirmation(acceptDialogs, selectedAtConfirmation, method, 1),
                    $"{method} acceptance dialog reports the captured selection with legacy setting {legacySetting}");
                Check(!File.Exists(selectedAtConfirmation.Path)
                    && File.Exists(selectedAfterConfirmation.Path)
                    && File.Exists(unchangedFile.Path),
                    $"{method} acceptance removes only the captured selection with legacy setting {legacySetting}");
                if (method == RemovalMethod.RecycleBin)
                {
                    Check(TryRestoreRecycleBinItem(selectedAtConfirmation.Path, root),
                        $"{method} batch acceptance sends the selected file to the Recycle Bin with legacy setting {legacySetting}");
                }
                Check(acceptSession.Groups.SelectMany(g => g.Files).Count() == 2,
                    $"{method} acceptance keeps remaining results with legacy setting {legacySetting}");
            }
        }
    }

    private static ModeSessionViewModel CreateDuplicateScanSession(string root, string name, AppSettings settings, RecordingDialogService dialogs)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        byte[] content = new byte[8 * 1024];
        new Random(4321).NextBytes(content);
        for (int i = 0; i < 3; i++) File.WriteAllBytes(Path.Combine(dir, $"{Path.GetFileName(root)}-{name}-copy-{i}.txt"), content);

        var session = CreateModeSession(root, settings, dialogs);
        session.AddFolders([dir]);
        WaitForScanResults(session);
        return session;
    }

    private static void WaitForScanResults(ModeSessionViewModel session)
    {
        var completed = new TaskCompletionSource<ScanPhase>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool scanning = session.Phase == ScanPhase.Scanning;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName != nameof(ModeSessionViewModel.Phase)) return;
            if (session.Phase == ScanPhase.Scanning) scanning = true;
            else if (scanning) completed.TrySetResult(session.Phase);
        };

        session.PropertyChanged += handler;
        try
        {
            session.StartScanCommand.Execute(null);
            if (session.Phase == ScanPhase.Scanning) scanning = true;
            ScanPhase phase = completed.Task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if (phase != ScanPhase.Results) throw new InvalidOperationException($"Scan ended in {phase} instead of results.");
        }
        finally
        {
            session.PropertyChanged -= handler;
        }
    }

    private static bool ExecuteBatchRemovalAndWait(ModeSessionViewModel session)
    {
        int started = 0;
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName != nameof(ModeSessionViewModel.IsRemoving)) return;
            if (session.IsRemoving) Interlocked.Exchange(ref started, 1);
            else if (Volatile.Read(ref started) != 0) completed.TrySetResult(true);
        };

        session.PropertyChanged += handler;
        try
        {
            session.RunRemovalCommand.Execute(null);
            if (Volatile.Read(ref started) == 0) return false;
            completed.Task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            return true;
        }
        finally
        {
            session.PropertyChanged -= handler;
        }
    }

    private static bool HasExpectedBatchConfirmation(RecordingDialogService dialogs, FileItem file, RemovalMethod method, int count)
    {
        if (dialogs.Confirmations.Count == 0) return false;
        ConfirmationRequest request = dialogs.Confirmations[^1];
        string expectedSize = Format.Bytes(file.Size * count);
        bool summaryIsAccurate = request.Details.Contains($"Files: {count:N0}", StringComparison.Ordinal)
            && request.Details.Contains(expectedSize, StringComparison.Ordinal);
        return method == RemovalMethod.Permanent
            ? summaryIsAccurate && request.Title.Contains("permanently", StringComparison.OrdinalIgnoreCase)
                && request.Message.Contains("cannot be undone", StringComparison.OrdinalIgnoreCase)
                && request.ConfirmText == "Delete Permanently" && request.Danger
            : summaryIsAccurate && request.Title.Contains("selected files", StringComparison.OrdinalIgnoreCase)
                && request.Message.Contains("Recycle Bin", StringComparison.OrdinalIgnoreCase)
                && request.ConfirmText == "Clean" && !request.Danger;
    }

    private static ModeSessionViewModel CreateModeSession(string root, AppSettings settings, IDialogService dialogs) =>
        new(ScanMode.DuplicateFiles, settings, new DuplicateScanService(), new PhotoScanService(), new VideoScanService(), new FileRemovalService(), dialogs,
            new RollingFileLog(Path.Combine(root, "session-logs", Guid.NewGuid().ToString("N"))));

    private static void InvokeIndividualRemoval(ModeSessionViewModel session, FileItem file, RemovalMethod method)
    {
        Task operation = method == RemovalMethod.Permanent
            ? session.DeleteFilePermanentlyAsync(file)
            : session.MoveFileToRecycleBinAsync(file);
        operation.GetAwaiter().GetResult();
    }

    private static bool HasExpectedIndividualConfirmation(RecordingDialogService dialogs, FileItem file, RemovalMethod method)
    {
        if (dialogs.Confirmations.Count != 1) return false;
        ConfirmationRequest request = dialogs.Confirmations[0];
        bool identifiesFileAndSize = request.Message.Contains(file.Name, StringComparison.Ordinal)
            && request.Details.Contains(file.Size.ToString(), StringComparison.Ordinal);
        return method == RemovalMethod.Permanent
            ? identifiesFileAndSize && request.Title.Contains("permanently", StringComparison.OrdinalIgnoreCase)
                && request.Message.Contains("cannot be undone", StringComparison.OrdinalIgnoreCase)
                && request.ConfirmText == "Delete Permanently" && request.Danger
            : identifiesFileAndSize && request.Title.Contains("Recycle Bin", StringComparison.OrdinalIgnoreCase)
                && request.Message.Contains("Recycle Bin", StringComparison.OrdinalIgnoreCase)
                && request.ConfirmText.Contains("Recycle Bin", StringComparison.OrdinalIgnoreCase) && !request.Danger;
    }

    private sealed record ConfirmationRequest(string Title, string Message, string Details, string ConfirmText, string CancelText, bool Danger);

    private sealed class RecordingDialogService : IDialogService
    {
        public bool ConfirmResult { get; init; }
        public Action? OnConfirm { get; set; }
        public List<ConfirmationRequest> Confirmations { get; } = [];

        public bool Confirm(string title, string message, string details, string confirmText, string cancelText, bool danger)
        {
            Confirmations.Add(new ConfirmationRequest(title, message, details, confirmText, cancelText, danger));
            Action? onConfirm = OnConfirm;
            OnConfirm = null;
            onConfirm?.Invoke();
            return ConfirmResult;
        }

        public void ShowMessage(string title, string message, string details = "", bool danger = false)
        {
        }
    }

    private static void TestSettingsLogging(string root)
    {
        Console.WriteLine("Settings logging");
        Check(!ShellService.TryOpenFile(Path.Combine(root, "missing-active-log.log")), "Opening a missing active log reports failure");
        Check(typeof(MainViewModel).GetProperty(nameof(MainViewModel.OpenLogFileCommand)) is not null, "Main view model exposes the log-open command");

        var localization = new LocalizationService();
        bool englishLogLabels = localization["OpenLogFile"] == "Open log file"
            && localization["ToastOpenLogFileFailed"] == "Could not open the log file.";
        localization.SetLanguage("pt-BR");
        bool portugueseLogLabels = localization["OpenLogFile"] == "Abrir arquivo de log"
            && localization["ToastOpenLogFileFailed"] == "Não foi possível abrir o arquivo de log.";
        Check(englishLogLabels && portugueseLogLabels, "Log link and failure warning are localized in English and Portuguese");

        string missingSettingsFolder = Path.Combine(root, "settings-not-created");
        var missingLog = new RollingFileLog(Path.Combine(root, "settings-missing-log"));
        new SettingsService(missingLog, missingSettingsFolder).Load();
        Check(!File.Exists(missingLog.CurrentFilePath), "Missing initial settings are not logged as an error");

        string malformedSettingsFolder = Path.Combine(root, "settings-malformed");
        Directory.CreateDirectory(malformedSettingsFolder);
        const string privateSettingsMarker = "PRIVATE_SETTINGS_CONTENT_MARKER";
        File.WriteAllText(Path.Combine(malformedSettingsFolder, "settings.json"), $"{{\"UiLanguage\":\"{privateSettingsMarker}\",", Encoding.UTF8);
        var loadLog = new RollingFileLog(Path.Combine(root, "settings-load-log"));
        new SettingsService(loadLog, malformedSettingsFolder).Load();
        string loadText = File.ReadAllText(loadLog.CurrentFilePath, Encoding.UTF8);
        Check(loadText.Contains("event=settings.load.failed", StringComparison.Ordinal), "Invalid settings are logged as a read failure");
        Check(!loadText.Contains(privateSettingsMarker, StringComparison.Ordinal) && !loadText.Contains(malformedSettingsFolder, StringComparison.Ordinal), "Settings read failure omits content and path");

        string blockedSettingsFolder = Path.Combine(root, "settings-save-blocker");
        File.WriteAllText(blockedSettingsFolder, "synthetic settings destination", Encoding.UTF8);
        var saveLog = new RollingFileLog(Path.Combine(root, "settings-save-log"));
        new SettingsService(saveLog, blockedSettingsFolder).Save(new AppSettings());
        string saveText = File.ReadAllText(saveLog.CurrentFilePath, Encoding.UTF8);
        Check(saveText.Contains("event=settings.save.failed", StringComparison.Ordinal), "Invalid settings destination is logged as a save failure");
        Check(File.ReadAllText(blockedSettingsFolder, Encoding.UTF8) == "synthetic settings destination" && !saveText.Contains(blockedSettingsFolder, StringComparison.Ordinal), "Settings save failure preserves the synthetic blocker and omits its path");
    }

    // ------------------------------------------------------------------ settings
    private static void TestSettings(string root)
    {
        Console.WriteLine("Settings");
        Check(new AppSettings().ConfirmBeforeCleaning, "confirmation setting retains its true default");
        string legacySettingsFolder = Path.Combine(root, "legacy-settings");
        var legacySettingsService = new SettingsService(new RollingFileLog(Path.Combine(root, "legacy-settings-log")), legacySettingsFolder);
        Directory.CreateDirectory(legacySettingsService.AppDataFolder);
        File.WriteAllText(legacySettingsService.SettingsPath,
            "{\"ConfirmBeforeCleaning\":false,\"OverwritePasses\":3,\"Theme\":\"Dark\",\"PreferredRemovalMethod\":\"Permanent\",\"MinimumFileSizeKb\":42,\"IncludeHiddenFiles\":true,\"UiLanguage\":\"pt-BR\"}",
            Encoding.UTF8);
        AppSettings legacySettings = legacySettingsService.Load();
        Check(!legacySettings.ConfirmBeforeCleaning
            && legacySettings.Theme == AppTheme.Dark
            && legacySettings.PreferredRemovalMethod == RemovalMethod.Permanent
            && legacySettings.MinimumFileSizeKb == 42
            && legacySettings.IncludeHiddenFiles
            && legacySettings.UiLanguage == "pt-BR",
            "legacy settings ignore the obsolete overwrite setting and preserve remaining preferences");
        legacySettingsService.Save(legacySettings);
        using JsonDocument serializedLegacySettings = JsonDocument.Parse(File.ReadAllText(legacySettingsService.SettingsPath, Encoding.UTF8));
        JsonElement savedLegacySettings = serializedLegacySettings.RootElement;
        Check(!savedLegacySettings.TryGetProperty("OverwritePasses", out _)
            && !savedLegacySettings.GetProperty(nameof(AppSettings.ConfirmBeforeCleaning)).GetBoolean()
            && savedLegacySettings.GetProperty(nameof(AppSettings.Theme)).GetString() == nameof(AppTheme.Dark)
            && savedLegacySettings.GetProperty(nameof(AppSettings.PreferredRemovalMethod)).GetString() == nameof(RemovalMethod.Permanent)
            && savedLegacySettings.GetProperty(nameof(AppSettings.MinimumFileSizeKb)).GetInt32() == 42
            && savedLegacySettings.GetProperty(nameof(AppSettings.IncludeHiddenFiles)).GetBoolean()
            && savedLegacySettings.GetProperty(nameof(AppSettings.UiLanguage)).GetString() == "pt-BR",
            "saving legacy settings preserves other preferences and omits the obsolete overwrite key");

        var languageSettings = new AppSettings();
        Check(languageSettings.UiLanguage is null, "UI language has no explicit preference by default");
        languageSettings.UiLanguage = " PT-br ";
        Check(languageSettings.UiLanguage == "pt-BR", "UI language codes are normalized");
        languageSettings.UiLanguage = "fr-FR";
        Check(languageSettings.UiLanguage is null, "unsupported UI language falls back to Windows selection");

        AppSettings invalidLanguageSettings = JsonSerializer.Deserialize<AppSettings>("{\"UiLanguage\":\"invalid\",\"MinimumFileSizeKb\":42}")
            ?? throw new InvalidOperationException("Settings with an invalid UI language did not load.");
        Check(invalidLanguageSettings.UiLanguage is null && invalidLanguageSettings.MinimumFileSizeKb == 42,
            "invalid UI language is normalized without discarding other preferences");
        AppSettings savedLanguageSettings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { UiLanguage = "en-US" }))
            ?? throw new InvalidOperationException("Saved UI language settings did not load.");
        Check(savedLanguageSettings.UiLanguage == "en-US", "explicit UI language survives JSON serialization");

        Check(LocalizationService.ResolveLanguage(null, "pt-BR") == "pt-BR"
            && LocalizationService.ResolveLanguage(null, "pt-PT") == "pt-BR"
            && LocalizationService.ResolveLanguage(null, "en-US") == "en-US"
            && LocalizationService.ResolveLanguage(null, "fr-FR") == "en-US",
            "default UI language follows the Windows display language");
        Check(LocalizationService.ResolveLanguage("en-US", "pt-BR") == "en-US"
            && LocalizationService.ResolveLanguage("pt-BR", "en-US") == "pt-BR"
            && LocalizationService.ResolveLanguage("invalid", "pt-BR") == "pt-BR",
            "valid explicit UI language overrides Windows and invalid preference falls back");
        var localization = new LocalizationService();
        bool indexerNotified = false;
        localization.PropertyChanged += (_, e) => indexerNotified |= e.PropertyName == "Item[]";
        localization.SetLanguage("pt-BR");
        Check(localization.LanguageCode == "pt-BR"
            && localization["LanguagePortugueseBrazil"] == "Português (Brasil)"
            && localization["LanguageEnglishUnitedStates"] == "English (United States)"
            && indexerNotified,
            "localization service switches culture and notifies indexer bindings");
        localization.SetLanguage("en-US");
        Check(localization.LanguageCode == "en-US", "localization service switches back to English");

        string[] englishKeys = localization.GetKeys().ToArray();
        localization.SetLanguage("pt-BR");
        string[] portugueseKeys = localization.GetKeys().ToArray();
        bool parameterParity = englishKeys.SequenceEqual(portugueseKeys, StringComparer.Ordinal)
            && englishKeys.All(key => FormatArguments(localization[key]).SequenceEqual(FormatArguments(GetEnglishString(key))));
        Check(parameterParity, "English and Portuguese catalogs have matching keys and format parameters");
        localization.SetLanguage("en-US");
        Check(Format.Bytes(1536, CultureInfo.GetCultureInfo("en-US")) == "1.5 KB"
            && Format.Bytes(1536, CultureInfo.GetCultureInfo("pt-BR")) == "1,5 KB"
            && Format.Count(1234, CultureInfo.GetCultureInfo("en-US")) == "1,234"
            && Format.Count(1234, CultureInfo.GetCultureInfo("pt-BR")) == "1.234",
            "display sizes and counts use the selected culture explicitly");

        var settings = new AppSettings { PhotoThreshold = 99, MinimumFileSizeKb = -5, Theme = AppTheme.Dark };
        Check(settings.PhotoThreshold == 20, "photo threshold is clamped");
        Check(settings.MinimumFileSizeKb == 0, "minimum size is clamped");
        var options = settings.ToScanOptions();
        Check(options.MinimumDuplicateBytes == 0 && options.PhotoThreshold == 20, "scan options snapshot is built");
        Check(FileClassifier.GetCategory(".PDF") == FileCategory.Documents && FileClassifier.GetCategory(".JPG") == FileCategory.Images && FileClassifier.GetCategory(".mkv") == FileCategory.Videos && FileClassifier.GetCategory(".zip") == FileCategory.Others, "file categories");
        Check(FileClassifier.GetIconKind(".xlsx") == FileIconKind.Excel && FileClassifier.GetIconKind(".docx") == FileIconKind.Word, "file icons");

        // Named comparison levels and duplicate comparison modes.
        var levels = new AppSettings();
        Check(levels.PhotoMatchLevel == ComparisonLevel.SlightlySimilar && levels.PhotoThreshold == ComparisonPresets.SlightlyThreshold, "default photo level is Slightly Similar");
        Check(levels.VideoMatchLevel == ComparisonLevel.SomewhatSimilar && levels.VideoThreshold == ComparisonPresets.SomewhatThreshold && levels.VideoDurationToleranceSeconds == ComparisonPresets.SomewhatDurationTolerance, "default video level is Somewhat Similar");
        Check(levels.DuplicateMatchMode == DuplicateMatchMode.SameContent, "default duplicate comparison is Same Content");

        levels.PhotoMatchLevel = ComparisonLevel.VerySimilar;
        Check(levels.PhotoThreshold == ComparisonPresets.VeryThreshold && levels.PhotoMatchLevel == ComparisonLevel.VerySimilar, "photo level sets the similarity threshold");
        levels.PhotoThreshold = 7;
        Check(levels.PhotoMatchLevel == ComparisonLevel.Custom, "changing the photo threshold switches the level to Custom");
        levels.PhotoMatchLevel = ComparisonLevel.Identical;
        Check(levels.PhotoExactOnly && !levels.IsPhotoSimilarityEnabled && levels.PhotoMatchLevel == ComparisonLevel.Identical, "photo Identical level enables exact-content matching");
        Check(levels.ToScanOptions().PhotoExactMatch, "photo exact flag is passed to scans");
        levels.PhotoMatchLevel = ComparisonLevel.SlightlySimilar;
        Check(!levels.PhotoExactOnly && levels.IsPhotoSimilarityEnabled && levels.PhotoThreshold == ComparisonPresets.SlightlyThreshold && levels.PhotoMatchLevel == ComparisonLevel.SlightlySimilar, "leaving photo Identical restores similarity matching");

        levels.VideoMatchLevel = ComparisonLevel.SlightlySimilar;
        Check(levels.VideoThreshold == ComparisonPresets.SlightlyThreshold && levels.VideoDurationToleranceSeconds == ComparisonPresets.SlightlyDurationTolerance && levels.VideoMatchLevel == ComparisonLevel.SlightlySimilar, "video level sets frame threshold and duration tolerance");
        levels.VideoDurationToleranceSeconds = 3;
        Check(levels.VideoMatchLevel == ComparisonLevel.Custom, "changing the duration tolerance switches the video level to Custom");
        levels.VideoMatchLevel = ComparisonLevel.Identical;
        Check(levels.VideoExactOnly && levels.VideoMatchLevel == ComparisonLevel.Identical && levels.ToScanOptions().VideoExactMatch, "video Identical level enables exact-content matching");
        levels.VideoMatchLevel = ComparisonLevel.VerySimilar;
        Check(!levels.VideoExactOnly && levels.IsVideoSimilarityEnabled && levels.VideoThreshold == ComparisonPresets.VeryThreshold && levels.VideoDurationToleranceSeconds == ComparisonPresets.VeryDurationTolerance && levels.VideoMatchLevel == ComparisonLevel.VerySimilar, "leaving video Identical restores similarity matching");
        Check(!levels.ToScanOptions().VideoExactMatch && levels.ToScanOptions().VideoDurationToleranceSeconds == ComparisonPresets.VeryDurationTolerance, "video options snapshot follows the selected level");

        levels.DuplicateMatchMode = DuplicateMatchMode.SameBaseName;
        Check(levels.ToScanOptions().DuplicateMatchMode == DuplicateMatchMode.SameBaseName, "duplicate comparison mode is passed to scans");
        levels.ResetToDefaults();
        Check(levels.PhotoMatchLevel == ComparisonLevel.SlightlySimilar && levels.VideoMatchLevel == ComparisonLevel.SomewhatSimilar && levels.DuplicateMatchMode == DuplicateMatchMode.SameContent, "reset restores the default comparison options");
        levels.UiLanguage = "pt-BR";
        levels.ResetToDefaults();
        Check(levels.UiLanguage is null, "reset clears the explicit UI language preference");
        Check(ComparisonPresets.TryParseLevel("VerySimilar", out ComparisonLevel parsedLevel) && parsedLevel == ComparisonLevel.VerySimilar
            && !ComparisonPresets.TryParseLevel("Custom", out _) && !ComparisonPresets.TryParseLevel("bogus", out _), "level parameters are parsed");

        TestLocalizationWithResults(root);
        TestLocalizedRemovalConfirmations(root);
    }

    private static string GetEnglishString(string key)
    {
        var localization = new LocalizationService();
        return localization[key];
    }

    private static string[] FormatArguments(string value) => Regex.Matches(value, @"\{(?<index>\d+)(?::[^}]+)?\}")
        .Cast<Match>()
        .Select(match => match.Groups["index"].Value)
        .ToArray();

    private static void TestModeSessionLogging(string root)
    {
        Console.WriteLine("Mode session logging");
        const string privateMarker = "PRIVATE_SYNTHETIC_USER_MARKER";
        string folder = Path.Combine(root, privateMarker);
        Directory.CreateDirectory(folder);
        byte[] content = new byte[8 * 1024];
        new Random(2244).NextBytes(content);
        for (int index = 0; index < 3; index++) File.WriteAllBytes(Path.Combine(folder, $"{privateMarker}-copy-{index}.txt"), content);

        var localization = new LocalizationService();
        var dialogs = new RecordingDialogService { ConfirmResult = true };
        var log = new RollingFileLog(Path.Combine(root, "session-operation-log"));
        var removalService = new FileRemovalService(_ => new RecycleAttempt(
            unchecked((int)0x80070005), RecycleFailureStage.Operation, RecycledItemConfirmed: false), localization);
        var session = new ModeSessionViewModel(
            ScanMode.DuplicateFiles,
            new AppSettings(),
            new DuplicateScanService(),
            new PhotoScanService(),
            new VideoScanService(),
            removalService,
            dialogs,
            log,
            localization);
        session.AddFolders([folder]);
        WaitForScanResults(session);

        string scanText = File.ReadAllText(log.CurrentFilePath, Encoding.UTF8);
        Check(scanText.Contains("event=scan.started", StringComparison.Ordinal) && scanText.Contains("event=scan.completed", StringComparison.Ordinal), "Session logs scan start and completion");
        Check(scanText.Contains("mode=DuplicateFiles", StringComparison.Ordinal) && !scanText.Contains(privateMarker, StringComparison.Ordinal), "Session scan logs mode but not synthetic paths or names");

        FileItem selectedFile = session.Groups[0].Files[1];
        selectedFile.IsSelected = true;
        Check(ExecuteBatchRemovalAndWait(session), "Synthetic failed batch removal completes without affecting a file");
        string batchLogText = File.ReadAllText(log.CurrentFilePath, Encoding.UTF8);
        Check(batchLogText.Contains("event=removal.completed_with_errors", StringComparison.Ordinal)
              && batchLogText.Contains("requested=1; removed=0; failed=1", StringComparison.Ordinal), "Batch removal logs complete failure totals before early return");
        Check(File.Exists(selectedFile.Path) && !batchLogText.Contains(privateMarker, StringComparison.Ordinal), "Failed batch removal preserves synthetic file and omits its name and path");

        session.MoveFileToRecycleBinAsync(selectedFile).GetAwaiter().GetResult();
        string singleLogText = File.ReadAllText(log.CurrentFilePath, Encoding.UTF8);
        Check(singleLogText.Split("event=removal.completed_with_errors", StringSplitOptions.None).Length - 1 == 2,
            "Single-file removal flow also logs its failure summary");

        string cancelFolder = Path.Combine(root, "PRIVATE_CANCEL_PATH_MARKER");
        Directory.CreateDirectory(cancelFolder);
        var cancelLog = new RollingFileLog(Path.Combine(root, "session-cancel-log"));
        var cancelSession = new ModeSessionViewModel(
            ScanMode.DuplicateFiles,
            new AppSettings(),
            new DuplicateScanService(),
            new PhotoScanService(),
            new VideoScanService(),
            new FileRemovalService(localization),
            new RecordingDialogService(),
            cancelLog,
            localization);
        cancelSession.AddFolders([cancelFolder]);
        bool cancellationStarted = false;
        var cancellationCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler cancellationHandler = (_, e) =>
        {
            if (e.PropertyName != nameof(ModeSessionViewModel.Phase)) return;
            if (cancelSession.Phase == ScanPhase.Scanning)
            {
                cancellationStarted = true;
                cancelSession.CancelScanCommand.Execute(null);
            }
            else if (cancellationStarted && cancelSession.Phase == ScanPhase.SelectFolders)
            {
                cancellationCompleted.TrySetResult();
            }
        };
        cancelSession.PropertyChanged += cancellationHandler;
        try
        {
            cancelSession.StartScanCommand.Execute(null);
            cancellationCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        }
        finally
        {
            cancelSession.PropertyChanged -= cancellationHandler;
        }

        string cancelText = File.ReadAllText(cancelLog.CurrentFilePath, Encoding.UTF8);
        Check(cancelText.Contains("INFO event=scan.cancelled", StringComparison.Ordinal) && !cancelText.Contains("ERROR event=scan.failed", StringComparison.Ordinal), "Voluntary scan cancellation is logged as INFO");
        Check(!cancelText.Contains("PRIVATE_CANCEL_PATH_MARKER", StringComparison.Ordinal), "Cancelled scan log omits its synthetic path");
    }

    private static void TestLocalizationWithResults(string root)
    {
        Console.WriteLine("Localization with scan results");
        string dir = Path.Combine(root, "localization-results");
        Directory.CreateDirectory(dir);
        byte[] content = new byte[4096];
        new Random(7821).NextBytes(content);
        for (int i = 0; i < 3; i++) File.WriteAllBytes(Path.Combine(dir, $"localized-copy-{i}.txt"), content);

        var localization = new LocalizationService();
        var session = new ModeSessionViewModel(
            ScanMode.DuplicateFiles,
            new AppSettings(),
            new DuplicateScanService(),
            new PhotoScanService(),
            new VideoScanService(),
            new FileRemovalService(localization),
            new RecordingDialogService(),
            new RollingFileLog(Path.Combine(root, "localization-results-log")),
            localization);
        session.AddFolders([dir]);
        WaitForScanResults(session);
        if (session.Groups.Count == 0) throw new InvalidOperationException("Localization test scan did not produce duplicate results.");

        GroupViewModel group = session.Groups[0];
        OptionItem selectedSort = session.SelectedSort;
        FileItem selectedFile = group.Files[1];
        selectedFile.IsSelected = true;
        Check(SpinWait.SpinUntil(() => session.ProgressStage == "Finishing up", TimeSpan.FromSeconds(5)),
            "scan progress reaches a completed stage before switching languages");

        localization.SetLanguage("pt-BR");
        Check(session.Title == "Arquivos duplicados"
            && session.ProgressStage == "Finalizando"
            && session.Groups.Count == 1
            && ReferenceEquals(session.Groups[0], group)
            && ReferenceEquals(group.Files[1], selectedFile)
            && selectedFile.IsSelected
            && ReferenceEquals(session.SelectedSort, selectedSort)
            && group.HeaderSummary.Contains("arquivos", StringComparison.Ordinal)
            && session.SelectedSubText.Contains("selecionados", StringComparison.Ordinal),
            "Portuguese switch updates existing progress/results without replacing groups, sort or selection");

        localization.SetLanguage("en-US");
        Check(session.Title == "Duplicate Files"
            && session.ProgressStage == "Finishing up"
            && ReferenceEquals(session.Groups[0], group)
            && selectedFile.IsSelected
            && group.HeaderSummary.Contains("Files", StringComparison.Ordinal),
            "switching back restores English labels and preserves the same results and selection");
    }

    private static void TestLocalizedRemovalConfirmations(string root)
    {
        Console.WriteLine("Localized removal confirmations");
        string dir = Path.Combine(root, "localized-confirmations");
        Directory.CreateDirectory(dir);
        byte[] content = new byte[2048];
        new Random(5913).NextBytes(content);
        for (int i = 0; i < 3; i++) File.WriteAllBytes(Path.Combine(dir, $"confirmation-copy-{i}.txt"), content);

        var localization = new LocalizationService();
        localization.SetLanguage("pt-BR");
        var dialogs = new RecordingDialogService { ConfirmResult = false };
        var session = new ModeSessionViewModel(
            ScanMode.DuplicateFiles,
            new AppSettings(),
            new DuplicateScanService(),
            new PhotoScanService(),
            new VideoScanService(),
            new FileRemovalService(localization),
            dialogs,
            new RollingFileLog(Path.Combine(root, "localized-confirmations-log")),
            localization);
        session.AddFolders([dir]);
        WaitForScanResults(session);
        FileItem file = session.Groups[0].Files[1];
        file.IsSelected = true;
        session.RunRemovalCommand.Execute(null);
        Check(dialogs.Confirmations.Count == 1
            && dialogs.Confirmations[0].Title == "Limpar os arquivos selecionados?"
            && dialogs.Confirmations[0].Message.Contains("Lixeira", StringComparison.Ordinal)
            && dialogs.Confirmations[0].Details.Contains("Arquivos: 1", StringComparison.Ordinal)
            && dialogs.Confirmations[0].ConfirmText == "Limpar"
            && dialogs.Confirmations[0].CancelText == "Cancelar"
            && !dialogs.Confirmations[0].Danger,
            "Portuguese batch Recycle Bin confirmation preserves its safe indicator and controls");

        session.MoveFileToRecycleBinAsync(file).GetAwaiter().GetResult();
        Check(dialogs.Confirmations.Count == 2
            && dialogs.Confirmations[1].Title == "Mover este arquivo para a Lixeira?"
            && dialogs.Confirmations[1].Message.Contains(file.Name, StringComparison.Ordinal)
            && dialogs.Confirmations[1].ConfirmText == "Mover para a Lixeira"
            && !dialogs.Confirmations[1].Danger,
            "Portuguese single-file Recycle Bin confirmation retains the file name and safe indicator");

        session.DeleteFilePermanentlyAsync(file).GetAwaiter().GetResult();
        Check(dialogs.Confirmations.Count == 3
            && dialogs.Confirmations[2].Title == "Excluir este arquivo permanentemente?"
            && dialogs.Confirmations[2].Message.Contains("não pode ser desfeita pelo aplicativo", StringComparison.Ordinal)
            && dialogs.Confirmations[2].Message.Contains("não garante a eliminação segura dos dados", StringComparison.Ordinal)
            && dialogs.Confirmations[2].ConfirmText == "Excluir permanentemente"
            && dialogs.Confirmations[2].CancelText == "Cancelar"
            && dialogs.Confirmations[2].Danger
            && File.Exists(file.Path),
            "Portuguese permanent-delete confirmation retains its irreversible warning, danger flag and cancel behavior");

        var deniedService = new FileRemovalService(
            _ => new RecycleAttempt(unchecked((int)0x80070005), RecycleFailureStage.SourceItem, RecycledItemConfirmed: false),
            localization);
        RemovalOutcome deniedOutcome = deniedService.RemoveAsync([file], RemovalMethod.RecycleBin).GetAwaiter().GetResult();
        Check(deniedOutcome.Errors.Count == 1
            && deniedOutcome.Errors[0].Message == "O Windows negou acesso ao arquivo de origem (erro 0x80070005). Etapa: criação do item de origem do Shell."
            && File.Exists(file.Path),
            "Portuguese removal errors are localized while retaining the technical error code and file");
        localization.SetLanguage("en-US");
    }

    // ------------------------------------------------------------------ sample data
    /// <summary>Creates a realistic sample folder tree for manual testing and demos.</summary>
    private static void MakeFixtures(string root)
    {
        string docs = Path.Combine(root, "Documents");
        string docsSub = Path.Combine(docs, "Archive");
        string photos = Path.Combine(root, "Photos");
        string videos = Path.Combine(root, "Videos");
        Directory.CreateDirectory(docsSub);
        Directory.CreateDirectory(photos);
        Directory.CreateDirectory(videos);

        // --- Documents: exact duplicates, same-size different content, unique files
        byte[] report = RandomBytes(300_000, 42);
        File.WriteAllBytes(Path.Combine(docs, "annual-report.pdf"), report);
        File.WriteAllBytes(Path.Combine(docs, "annual-report (copy).pdf"), report);
        File.WriteAllBytes(Path.Combine(docsSub, "annual-report-final.pdf"), report);
        File.WriteAllBytes(Path.Combine(docs, "annual-report-old.pdf"), RandomBytes(300_000, 43));

        byte[] budget = RandomBytes(120_000, 7);
        File.WriteAllBytes(Path.Combine(docs, "budget-2026.xlsx"), budget);
        File.WriteAllBytes(Path.Combine(docsSub, "budget-2026 - backup.xlsx"), budget);

        string notes = "Meeting notes\r\n\r\n1. Review the duplicate files found on the shared drive.\r\n2. Keep the best copies of each photo group.\r\n3. Clean the rest to the Recycle Bin.\r\n";
        File.WriteAllText(Path.Combine(docs, "meeting-notes.txt"), notes);
        File.WriteAllText(Path.Combine(docsSub, "meeting-notes (old).txt"), notes);

        File.WriteAllBytes(Path.Combine(docs, "invoice-0426.docx"), RandomBytes(24_500, 11));
        File.WriteAllBytes(Path.Combine(docs, "quarterly-review.pptx"), RandomBytes(410_000, 12));
        File.WriteAllBytes(Path.Combine(docsSub, "design-assets.zip"), RandomBytes(700_000, 13));
        File.WriteAllText(Path.Combine(docs, "todo.txt"), "Buy milk\r\nCall the plumber\r\n");
        Console.WriteLine("Documents created");

        // --- Photos: three scenes with resized / re-compressed / brightened copies
        byte[] mountains = MakeArt(960, 720, ArtScene.Mountains, 1.0);
        SaveJpeg(Path.Combine(photos, "mountains-hike.jpg"), mountains, 960, 720, 92);
        SaveJpeg(Path.Combine(photos, "mountains-hike-small.jpg"), Resize(mountains, 960, 720, 480, 360), 480, 360, 75);
        SaveJpeg(Path.Combine(photos, "mountains-hike-share.jpg"), mountains, 960, 720, 68);
        SavePng(Path.Combine(photos, "mountains-hike-bright.png"), Brighten(mountains, 1.12), 960, 720);
        // Byte-for-byte copy so the "Identical" match level has something to find in the sample data.
        File.Copy(Path.Combine(photos, "mountains-hike.jpg"), Path.Combine(photos, "mountains-hike-copy.jpg"));

        byte[] city = MakeArt(960, 720, ArtScene.City, 1.0);
        SaveJpeg(Path.Combine(photos, "IMG_2041.jpg"), city, 960, 720, 92);
        SaveJpeg(Path.Combine(photos, "IMG_2041-copy.jpg"), city, 960, 720, 80);
        SaveJpeg(Path.Combine(photos, "IMG_2041-small.jpg"), Resize(city, 960, 720, 480, 360), 480, 360, 75);

        byte[] beach = MakeArt(960, 720, ArtScene.Beach, 1.0);
        SaveJpeg(Path.Combine(photos, "beach-sunset.jpg"), beach, 960, 720, 90);
        SaveJpeg(Path.Combine(photos, "beach-sunset-edit.jpg"), Brighten(beach, 1.08), 960, 720, 82);
        SaveJpeg(Path.Combine(photos, "beach-sunset-small.jpg"), Resize(beach, 960, 720, 480, 360), 480, 360, 72);

        // Two unrelated images: a noisy abstract and a checkerboard.
        SavePng(Path.Combine(photos, "abstract-noise.png"), NoiseArt(640, 480, 5), 640, 480);
        SavePng(Path.Combine(photos, "checkerboard.png"), CheckerArt(640, 480), 640, 480);
        File.WriteAllText(Path.Combine(photos, "broken.jpg"), "this is not really a jpeg file");
        Console.WriteLine("Photos created");

        // --- Videos: original + downscaled/trimmed copies + unrelated clips
        string? ffmpeg = FindOnPath("ffmpeg.exe");
        if (ffmpeg is null)
        {
            Console.WriteLine("ffmpeg not found; videos skipped");
            return;
        }

        string clipA = Path.Combine(videos, "vacation-clip.mp4");
        string clipB = Path.Combine(videos, "party-clip.mp4");
        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=20:duration=3", "-pix_fmt", "yuv420p", clipA]);
        // Byte-for-byte copy so the "Identical" match level has something to find in the sample data.
        File.Copy(clipA, Path.Combine(videos, "vacation-clip-copy.mp4"));
        Run(ffmpeg, ["-y", "-v", "error", "-i", clipA, "-vf", "scale=320:180", "-c:v", "libx264", "-pix_fmt", "yuv420p", Path.Combine(videos, "vacation-clip-small.mp4")]);
        Run(ffmpeg, ["-y", "-v", "error", "-ss", "0.3", "-i", clipA, "-c:v", "libx264", "-pix_fmt", "yuv420p", Path.Combine(videos, "vacation-clip-trim.mp4")]);
        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "smptebars=size=640x360:rate=20:duration=3", "-pix_fmt", "yuv420p", clipB]);
        Run(ffmpeg, ["-y", "-v", "error", "-i", clipB, "-vf", "scale=320:180", "-c:v", "libx264", "-pix_fmt", "yuv420p", Path.Combine(videos, "party-clip-small.mp4")]);
        Run(ffmpeg, ["-y", "-v", "error", "-f", "lavfi", "-i", "testsrc=size=640x360:rate=20:duration=3", "-pix_fmt", "yuv420p", Path.Combine(videos, "tutorial-clip.mp4")]);
        Console.WriteLine("Videos created: " + root);
    }

    private static byte[] RandomBytes(int length, int seed)
    {
        var random = new Random(seed);
        byte[] data = new byte[length];
        random.NextBytes(data);
        return data;
    }

    private static byte[] Brighten(byte[] bgra, double factor)
    {
        byte[] result = new byte[bgra.Length];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            result[i] = Clamp(bgra[i] * factor);
            result[i + 1] = Clamp(bgra[i + 1] * factor);
            result[i + 2] = Clamp(bgra[i + 2] * factor);
            result[i + 3] = 255;
        }
        return result;
    }

    private static byte[] Resize(byte[] bgra, int width, int height, int newWidth, int newHeight)
    {
        byte[] result = new byte[newWidth * newHeight * 4];
        double sx = width / (double)newWidth, sy = height / (double)newHeight;
        for (int y = 0; y < newHeight; y++)
        {
            int y0 = Math.Min(height - 1, (int)(y * sy)), y1 = Math.Min(height - 1, y0 + Math.Max(1, (int)sy));
            for (int x = 0; x < newWidth; x++)
            {
                int x0 = Math.Min(width - 1, (int)(x * sx)), x1 = Math.Min(width - 1, x0 + Math.Max(1, (int)sx));
                int b = 0, g = 0, r = 0, n = 0;
                for (int yy = y0; yy <= y1; yy++)
                for (int xx = x0; xx <= x1; xx++)
                {
                    int o = (yy * width + xx) * 4;
                    b += bgra[o]; g += bgra[o + 1]; r += bgra[o + 2]; n++;
                }
                int t = (y * newWidth + x) * 4;
                result[t] = (byte)(b / n); result[t + 1] = (byte)(g / n); result[t + 2] = (byte)(r / n); result[t + 3] = 255;
            }
        }
        return result;
    }

    private static byte[] NoiseArt(int width, int height, int seed)
    {
        var random = new Random(seed);
        byte[] px = new byte[width * height * 4];
        // Soft colored blobs over a noisy background so the image looks organic but stays unique.
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double tx = x / (double)(width - 1), ty = y / (double)(height - 1);
            double blob = Math.Exp(-(((tx - 0.35) * (tx - 0.35)) / 0.03 + ((ty - 0.4) * (ty - 0.4)) / 0.05))
                        + Math.Exp(-(((tx - 0.7) * (tx - 0.7)) / 0.02 + ((ty - 0.65) * (ty - 0.65)) / 0.03));
            int o = (y * width + x) * 4;
            px[o] = Clamp(40 + 90 * blob + random.Next(-40, 40));
            px[o + 1] = Clamp(60 + 120 * Math.Min(1, blob) + random.Next(-40, 40));
            px[o + 2] = Clamp(110 + 100 * Math.Min(1, blob) + random.Next(-40, 40));
            px[o + 3] = 255;
        }
        return px;
    }

    private static byte[] CheckerArt(int width, int height)
    {
        byte[] px = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            bool on = ((x / 40) + (y / 40)) % 2 == 0;
            int o = (y * width + x) * 4;
            px[o] = on ? (byte)230 : (byte)30;
            px[o + 1] = on ? (byte)230 : (byte)30;
            px[o + 2] = on ? (byte)230 : (byte)30;
            px[o + 3] = 255;
        }
        return px;
    }

    private static void SavePng(string path, byte[] bgra, int width, int height)
    {
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void SaveJpeg(string path, byte[] bgra, int width, int height, int quality)
    {
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    // ------------------------------------------------------------------ helpers
    private static string? FindOnPath(string exe)
    {
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim('"'), exe);
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    private static void Run(string exe, string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi)!;
        string err = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"ffmpeg failed: {err}");
    }

    private enum ArtScene { Mountains, City, Beach }

    private static byte[] MakeArt(int width, int height, ArtScene scene, double brightness)
    {
        byte[] px = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            double ty = y / (double)(height - 1);
            for (int x = 0; x < width; x++)
            {
                double tx = x / (double)(width - 1);
                double r, g, b;
                if (scene == ArtScene.Mountains)
                {
                    r = 70 + 150 * ty; g = 140 + 90 * ty; b = 235 - 10 * ty;
                    // sun
                    double dx = tx - 0.74, dy = ty - 0.26;
                    if (dx * dx + dy * dy < 0.015) { r = 255; g = 225; b = 100; }
                    // back mountain
                    double ridge1 = 0.62 - 0.30 * Math.Abs(tx - 0.30) - 0.10 * Math.Sin(tx * 21);
                    if (ty > ridge1) { r = 72; g = 96; b = 132; }
                    // front mountain
                    double ridge2 = 0.72 - 0.26 * Math.Abs(tx - 0.68) - 0.05 * Math.Sin(tx * 31 + 1);
                    if (ty > ridge2) { r = 44; g = 86; b = 78; }
                    // snow cap on front peak
                    if (ty > ridge2 && ty < ridge2 + 0.05 && Math.Abs(tx - 0.68) < 0.6 * (ty - ridge2) + 0.02) { r = 235; g = 242; b = 250; }
                    // ground
                    if (ty > 0.80) { r = 52 + 30 * ty; g = 130 - 20 * ty; b = 64; }
                }
                else if (scene == ArtScene.City)
                {
                    r = 12 + 30 * ty; g = 22 + 40 * ty; b = 70 + 70 * ty;
                    // stars
                    if (((x * 7919 + y * 104729) % 997) == 0 && ty < 0.55) { r = 240; g = 240; b = 220; }
                    // moon
                    double dx = tx - 0.2, dy = ty - 0.18;
                    if (dx * dx + dy * dy < 0.008) { r = 240; g = 232; b = 190; }
                    // buildings with lit windows
                    int building = x * 9 / width;
                    int[] heights = [55, 35, 70, 45, 60, 30, 50, 65, 40];
                    int top = heights[building % heights.Length];
                    if (y > height - top)
                    {
                        r = 26; g = 32; b = 54;
                        if (x % 14 is > 3 and < 10 && y % 16 is > 4 and < 11) { r = 250; g = 205; b = 90; }
                    }
                }
                else
                {
                    r = 90 + 80 * ty; g = 190 - 20 * ty; b = 235;
                    // sun top-left
                    double dx = tx - 0.2, dy = ty - 0.22;
                    if (dx * dx + dy * dy < 0.012) { r = 255; g = 210; b = 90; }
                    // sea
                    if (ty > 0.52) { r = 30 + 20 * Math.Sin(x * 0.2 + y * 0.4); g = 140; b = 190 + 20 * Math.Sin(x * 0.15); }
                    // sand
                    if (ty > 0.74 + 0.04 * Math.Sin(tx * 9)) { r = 235; g = 205; b = 140; }
                }

                int o = (y * width + x) * 4;
                px[o + 0] = Clamp(b * brightness);
                px[o + 1] = Clamp(g * brightness);
                px[o + 2] = Clamp(r * brightness);
                px[o + 3] = 255;
            }
        }
        return px;
    }

    private static byte Clamp(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static byte[] Solid(int w, int h, byte r, byte g, byte b)
    {
        byte[] px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) { px[i * 4] = b; px[i * 4 + 1] = g; px[i * 4 + 2] = r; px[i * 4 + 3] = 255; }
        return px;
    }

    private static void WritePng(string path, byte[] bgra)
    {
        int width = 480, height = 360;
        WritePngWithSize(path, bgra, ref width, ref height);
    }

    private static void WritePngWithSize(string path, byte[] bgra, ref int width, ref int height)
    {
        // Infer dimensions from the fixture naming used above.
        (width, height) = path switch
        {
            _ when path.Contains("solid") => (120, 120),
            _ when path.Contains("square") => (300, 300),
            _ => (480, 360)
        };
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void WriteJpeg(string path, byte[] bgra, int quality)
    {
        int width = 200, height = 150;
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
