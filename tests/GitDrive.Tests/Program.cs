using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GitDrive.Application;
using GitDrive.Core;
using GitDrive.Infrastructure;

var tests = new (string Name, Func<Task> Run)[]
{
    ("Encrypted devices, backup challenge, rotation and verified migration", TestKeyRecovery),
    ("Encrypted age sync, locked startup, history and tamper rejection", TestAge),
    ("Performance presets, parallel scans, invalidation and checkout reuse", TestPerformance),
    ("Repository browser verifies namespaces, accounts and branch layout", TestCatalog),
    ("Private Git caches preserve long Windows paths", TestLongPaths),
    ("Portable update selection, digest guards, rollback and preference restore", TestUpdates),
    ("Recovery from all five persisted transaction boundaries", TestAllPhases),
    ("Busy files, Unicode collisions, hard links and case-only renames", TestFileIssues),
    ("Portable dashboard preferences, alert quiet hours and nested pause gates", TestDashboard),
    ("Space reservations, provider sizes and quota thresholds", TestCapacity),
    ("History footprint, stale cleanup, disabling and private optimization", TestCacheReview),
    ("Concurrent history, offline reuse, comparison, selective restore and export", TestBrowser),
    ("Recovery backup protection, stale review and verified cleanup", TestBackupRetention),
    ("Final pass, profile diagnostics, interrupted maintenance and drive loss", TestSafeRemoval),
    ("Event-only scheduling, missed interval and power gate", TestTriggers),
    ("Direct HTTPS limiter restricts the endpoint and relays both directions", TestRelay),
    ("Calendar slots, quiet hours, launch triggers, queue priority and throttling", TestRunRules),
    ("Portable profile export, restore, failed imports, variables and volume checks", TestTransferSettings),
    ("PortableApps keeps profile data outside replacement folders", TestPortableApps),
    ("Scheduled passes wait one interval and JSON saves retry brief locks", TestScheduled),
    ("Backup roots, selective preview, inbound protection and both mirrors", TestModes),
    ("Manual mode waits for explicit requests", TestManual),
    ("Persistent cache, invalidation, full scans and locked files", TestIncremental),
    ("Journal restart, disk budgets and owned spool cleanup", TestJournal),
    ("Suspension and network reconnect gate background sync", TestLifecycle),
    ("Conflict choices, stale edits, progress planning and private diagnostics", TestVisibility),
    ("History drains the active sync, skips queued passes and releases review waits", TestHistoryHandoff),
    ("Staging retries temporary locks and preserves cancellation and permanent errors", TestStagingLocks),
    ("Portable profiles isolate state, relocate folders and reject missing catalogs", TestProfiles),
    ("Two active profile workers sync independently", TestParallelProfiles),
    ("Private index locks survive active use and are archived only after abandonment", TestIndexLock),
    ("Storage measures excluded folders, duplicate content and shared archive savings", TestStorageReport),
    ("Integrity checks detect damaged remote parts despite a healthy cache and preserve local edits", TestAudit),
    ("Historical versions, archive export, deletion recovery and guarded snapshot rollback", TestRecoveryHistory),
    ("Safety holds risky changes and preserves excluded copies", TestSafety),
    ("App-relative tools take priority and incomplete bundles fail closed", TestBundledToolResolution),
    ("Codeberg API limits credential renewal to account reads and never retries creation", TestCodebergHttp),
    ("All three providers sign in through the browser and create private empty repositories", TestRepositoryCreation),
    ("Creation rejects changed accounts, unverified repositories and uncertain failures", TestRepositoryCreationGuards),
    ("Provider credentials stay scoped and plaintext fallback is rejected", TestProviderCredentials),
    ("Browser credential profiles preserve settings and reject other hosts", TestProviderProfiles),
    ("Native Git receives only the selected host's scoped CLI credential helper", TestProviderGitHelper),
    ("Missing remote and empty commits bootstrap local files despite stale state", TestEmptyRemoteRecovery),
    ("A managed empty snapshot still propagates intentional deletions", TestManagedEmpty),
    ("Re-initialize archives stale state, preserves files and honors the lease", TestReinitialize),
    ("History reset retains the reviewed current files and only rewrites its branch", TestHistoryReset),
    ("History reset rejects changed remote/local state and protected branches", TestHistoryResetGuards),
    ("Ordinary clones expose original files and accept manual Git edits", TestReadableRepository),
    ("Standalone PowerShell recovers numbered gzip parts and rejects unsafe input", TestStandaloneRecovery),
    ("Three-way changes, deletes and deterministic conflict copies", TestMerge),
    ("Unsafe paths and incompatible manifests fail closed", TestValidation),
    ("Real 80 MB boundary, streaming compression, 50 MB parts and integrity", TestStorage),
    ("Incoming files cannot overwrite edits made during download", TestConcurrentEdit),
    ("Corrupt downloads cannot cause local deletions", TestFailedDownload),
    ("Two-device Git sync: add, edit, rename, delete, conflict and offline recovery", TestGitSync),
    ("A rejected concurrent push refreshes and merges without force", TestPushRace),
    ("An interrupted baseline save recovers without duplicate conflict copies", TestRecovery),
    ("Unmanaged repositories and profile rebinding are rejected", TestRepositoryGuard),
    ("Missing established folders cannot publish mass deletions", TestMissingRoot),
    ("File changes trigger automatic background synchronization", TestWatcher),
    ("Git accounts are isolated per cache and can change without rebinding", TestGitAccounts),
    ("Private-repository errors explain account access and sign-in", TestGitAccessErrors)
};
if (args is ["--benchmark", var count, var profiles, var rename, var megabytes])
{
    await BenchmarkAsync(int.Parse(count), int.Parse(profiles), int.Parse(rename), int.Parse(megabytes));
    return 0;
}
if (args.Length == 1)
{
    tests = tests.Where(test => test.Name.Contains(args[0], StringComparison.OrdinalIgnoreCase)).ToArray();
    if (tests.Length == 0) throw new ArgumentException("No matching checks.");
}
var failed = 0;
foreach (var (name, run) in tests)
{
    var timer = Stopwatch.StartNew();
    try { await run(); Console.WriteLine($"PASS {name} ({timer.Elapsed.TotalSeconds:F1}s)"); }
    catch (Exception exception) { failed++; Console.Error.WriteLine($"FAIL {name}\n{exception}"); }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} checks passed.");
return failed == 0 ? 0 : 1;

static async Task BenchmarkAsync(int count, int profiles, int rename, int megabytes)
{
    if (count is < 1 or > 200000 || profiles is < 1 or > 10 || rename < 0 || rename > count || megabytes is < 0 or > 5000)
        throw new ArgumentOutOfRangeException(nameof(count));
    await Task.WhenAll(Enumerable.Range(1, profiles).Select(id => Task.Run(async () =>
    {
        using var box = new TestDirectory();
        var root = box.At("visible");
        var files = new LocalWorkspace(root, true) { Cache = new HashCache(box.At("cache.json")) };
        var baseline = new Manifest();
        for (var i = 0; i < count; i++)
        {
            var name = $"file{i}.txt";
            File.WriteAllText(Path.Combine(root, name), $"test {i}");
        }
        foreach (var (path, fp) in await files.ScanForSyncAsync(baseline, baseline, true, default))
            baseline.Files[path] = new(fp.Sha256, fp.Length, "raw", [new(fp.Length, fp.Sha256)]);
        Console.WriteLine($"Profile {id} cold {files.LastScan}");
        await files.ScanForSyncAsync(baseline, baseline, false, default);
        Check(files.LastScan?.Cached == count);
        Console.WriteLine($"Profile {id} warm {files.LastScan}");
        for (var i = 0; i < rename; i++) File.Move(box.At($"visible/file{i}.txt"), box.At($"visible/moved{i}.txt"));
        await files.ScanForSyncAsync(baseline, baseline, false, default);
        Check(files.LastScan?.Cached == count - rename);
        Console.WriteLine($"Profile {id} after {rename} renames {files.LastScan}");
        if (megabytes == 0) return;
        var source = box.At("large.bin");
        using (var stream = File.Create(source))
        {
            var random = new Random(123);
            var buffer = new byte[1000000];
            for (int n = 0; n < megabytes; n++) { random.NextBytes(buffer); stream.Write(buffer); }
        }
        var expected = await Hashing.FileAsync(source, default);
        var store = new ObjectStore(box.At("repo"), box.At("staging"));
        var timer = Stopwatch.StartNew();
        var entry = await store.CaptureAsync(source, expected, default);
        await store.RestoreAsync(entry, box.At("copy.bin"), default);
        Check(await Hashing.FileAsync(box.At("copy.bin"), default) == expected);
        Console.WriteLine($"Profile {id} {megabytes} MB round trip {entry.Parts.Count} parts in {timer.Elapsed}");
    })));
}

static async Task TestKeyRecovery()
{
    using var box = new TestDirectory();
    var pass = Guid.NewGuid().ToString();
    var path = box.At("owner.age");
    using var owner = await AgeIdentity.CreateAsync(path,pass,default);
    var backup = box.At("backup.age");
    File.Copy(path,backup);
    await owner.VerifyBackupAsync(backup,pass,default);
    await owner.ChangePasswordAsync(path,pass+"updated",default);
    using var unlocked = await AgeIdentity.UnlockAsync(path,pass+"updated",default);
    Check(unlocked.Recipient == owner.Recipient);
    await Throws<InvalidDataException>(()=>AgeIdentity.UnlockAsync(path,pass,default));
    using var second = await AgeIdentity.CreateAsync(box.At("second.age"),pass,default);
    await Throws<InvalidDataException>(()=>second.VerifyBackupAsync(backup,pass,default));
    await owner.SetRecipientsAsync([second.Recipient],default);
    await second.SetRecipientsAsync([owner.Recipient],default);
    var remote = box.At("private.git");
    await Git("init","--bare","--initial-branch=gitdrive",remote);
    var source = Directory.CreateDirectory(box.At("original")).FullName;
    File.WriteAllText(box.At("original/notes"),"before");
    using (var large=File.Create(box.At("original/archive"))) large.SetLength(80000001);
    var profile = new SyncProfile(remote,"gitdrive",box.At("copied"),TrustedBare:true,EncryptionKey:owner.Recipient,DeviceKeys:second.Recipient);
    var copy = await SnapshotCopy.ReviewAsync(source,profile,box.At("draft"),default);
    File.WriteAllText(box.At("original/notes"),"after");
    await Throws<IOException>(()=>copy.CopyAsync(owner,default));
    copy = await SnapshotCopy.ReviewAsync(source,profile,box.At("draft"),default);
    await copy.CopyAsync(owner,default);
    Check(new FileInfo(box.At("copied/archive")).Length==80000001);
    if (Environment.GetEnvironmentVariable("GITDRIVE_RECOVERY_TEST") is string runner)
    {
        await Git("clone","--branch","gitdrive",remote,box.At("clone"));
        var start=new ProcessStartInfo(runner) { UseShellExecute=false, RedirectStandardInput=true, CreateNoWindow=true };
        start.Environment["GITDRIVE_TEST_CLONE"]=Path.GetDirectoryName(backup);
        using var recovery=Process.Start(start) ?? throw new IOException("Missing Go test runner.");
        await recovery.StandardInput.WriteLineAsync(pass);
        recovery.StandardInput.Close();
        await recovery.WaitForExitAsync();
        Check(recovery.ExitCode==0);
    }
    Check(File.ReadAllText(box.At("copied/notes"))=="after");
    Check((await GitRepository.InspectAsync(box.At("probe"),profile,true,default,owner)).Initialized==true);
    await Throws<IOException>(()=>GitRepository.InspectAsync(box.At("probe"),profile with {EncryptionKey=null,DeviceKeys=null},true,default));
    var refused=await SnapshotCopy.ReviewAsync(source,profile with {Folder=box.At("refused")},box.At("draft"),default);
    await Throws<IOException>(()=>refused.CopyAsync(owner,default));
    using (var device=new SyncSession(profile with {Folder=box.At("device"),EncryptionKey=second.Recipient,DeviceKeys=owner.Recipient},box.At("two"),identity:second))
    {
        await device.Engine.SyncAsync();
        Check(File.ReadAllText(box.At("device/notes"))=="after");
    }
    Check(!Directory.Exists(box.At("two/vault-staging")));
    using var mismatch=new SyncSession(profile with { Folder=box.At("wrong"),DeviceKeys=null },box.At("mismatch"),identity:unlocked);
    await Throws<InvalidDataException>(()=>mismatch.Engine.SyncAsync());
    var plain=box.At("plain.git");
    await Git("init","--bare","--initial-branch=gitdrive",plain);
    var reverse=await SnapshotCopy.ReviewAsync(profile.Folder,profile with {RemoteUrl=plain,Folder=box.At("plain"),EncryptionKey=null,DeviceKeys=null},box.At("reverse"),default);
    await reverse.CopyAsync(null,default);
    Check((await Git("--git-dir",plain,"show","gitdrive:notes")).Trim()=="after");
}

static async Task TestAge()
{
    using var box = new TestDirectory();
    var remote = box.At("test.git");
    await Git("init","--bare","--initial-branch=gitdrive",remote);
    var pass = Guid.NewGuid().ToString();
    var key = box.At("identity.age");
    using var identity = await AgeIdentity.CreateAsync(key, pass, default);
    await Throws<InvalidDataException>(()=>AgeIdentity.UnlockAsync(key,pass+"x",default));
    var profile = new SyncProfile(remote,"gitdrive",box.At("files"),TrustedBare:true,EncryptionKey:identity.Recipient);
    await Throws<IOException>(()=>Task.Run(()=>{using var locked=new SyncSession(profile,box.At("state"));}));
    using var a = new SyncSession(profile,box.At("state"),identity:identity);
    File.WriteAllText(box.At("files/private-name.txt"),"secret message");
    File.WriteAllText(box.At("files/empty"),"");
    await a.Engine.SyncAsync();
    var tree=await Git("--git-dir",remote,"ls-tree","-r","--name-only","gitdrive");
    Check(tree.Contains("manifest.age") && !tree.Contains("private-name") && !tree.Contains("manifest.json"));
    await a.Engine.SyncAsync();
    Check((await Git("--git-dir",remote,"rev-list","--count","gitdrive")).Trim()=="1");
    using var other=await AgeIdentity.UnlockAsync(key,pass,default);
    using var b = new SyncSession(profile with { Folder=box.At("second") },box.At("b"),identity:other);
    await b.Engine.SyncAsync();
    Check(File.ReadAllText(box.At("second/private-name.txt"))=="secret message");
    File.WriteAllText(box.At("files/private-name.txt"),"version two");
    await a.Engine.SyncAsync();
    using(var history=new HistoryBrowser(profile,box.At("state"),identity:identity))
    {
        var list=await history.Reader.OpenAsync(default);
        Check(list.Count==2);
        await history.Reader.FilesAsync(list[1],default);
        Directory.CreateDirectory(box.At("export"));
        await history.Reader.ExportSnapshotAsync(list[1],box.At("export"),default);
        Check(File.ReadAllText(box.At("export/private-name.txt"))=="secret message");
    }
    await Git("clone","--branch","gitdrive",remote,box.At("clone"));
    File.AppendAllText(Directory.GetFiles(box.At("clone/.gitdrive/objects"),"*.bin",SearchOption.AllDirectories)[0],"bad");
    await Git("-C",box.At("clone"),"-c","user.name=Test","-c","user.email=test@example.invalid","commit","-am","damage");
    await Git("-C",box.At("clone"),"push");
    await Throws<InvalidDataException>(()=>b.Engine.SyncAsync());
    Check(File.ReadAllText(box.At("second/private-name.txt"))=="secret message");
}

static async Task TestPerformance()
{
    using var box = new TestDirectory();
    var prefs = new PerformanceOptions(ScanMode.Maximum, ArchiveMode.Maximum);
    Check(prefs.Workers(false) is >= 1 and <= 8 && new PerformanceOptions().Workers(true) == 1);
    Check(prefs.Level("IMG.JPG") == System.IO.Compression.CompressionLevel.NoCompression);
    Check(prefs.Level("doc.txt") == System.IO.Compression.CompressionLevel.SmallestSize);
    var root = box.At("visible");
    var files = new LocalWorkspace(root, true) { Cache = new HashCache(box.At("cache.json")), Performance = prefs };
    var entries = Enumerable.Range(0, 100).Select(i => ($"file{i}", i.ToString())).ToArray();
    foreach (var (name, value) in entries) File.WriteAllText(Path.Combine(root, name), value);
    var baseline = ManifestOf(entries);
    var full = await files.ScanForSyncAsync(baseline, baseline, true, default);
    files.Invalidate("file42");
    var partial = await files.ScanForSyncAsync(baseline, baseline, false, default);
    Check(files.LastScan?.Cached == 99 && full.SequenceEqual(partial));
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = new SyncSession(new(remote, "gitdrive", box.At("sync"), TrustedBare: true, Performance: prefs), box.At("data"));
    File.WriteAllText(box.At("sync/a"), "preserve");
    for (var i = 0; i < 5; i++) File.WriteAllText(box.At($"sync/keep{i}"), "unchanged");
    await session.Engine.SyncAsync();
    File.Move(box.At("sync/a"), box.At("sync/b"));
    await session.Engine.SyncAsync();
    Check(session.ReusedParts >= 6 && File.ReadAllText(box.At("data/repository/b")) == "preserve");
}

static async Task TestCatalog()
{
    using var box = new TestDirectory();
    var data = box.At("data");
    var mock = new ScriptedProviderCommands();
    var api = new RepositoryCatalog(data, "gitlab", "", runner: mock);
    const string user = """{"username":"alice","id":7}""";
    const string groups = """[{"full_path":"team/sub","id":8}]""";
    const string project = """{"path_with_namespace":"team/sub/docs","http_url_to_repo":"https://gitlab.com/team/sub/docs.git","namespace":{"id":8},"visibility":"private","permissions":{"group_access":{"access_level":30}}}""";
    foreach (var json in new[] { user, groups, user, groups, project, user, "[" + project + "]", user.Replace("alice","bob") })
        mock.Responses.Enqueue(new(0, json));
    await api.ConnectAsync(false, null, default);
    var result = await api.CreateAsync((await api.OwnersAsync(default))[1], "docs", true, default);
    Check(result.Permission == "write" && mock.Calls.Last().Input!.Contains("namespace_id"));
    Check((await api.BrowseAsync(default)).Single() == result);
    await Throws<IOException>(() => api.BrowseAsync(default));
    var bare = box.At("test.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", bare);
    var profile = new SyncProfile(bare, "gitdrive", box.At("visible"), TrustedBare: true);
    await Throws<ArgumentException>(() => GitRepository.InspectAsync(data, profile with { Folder = bare }, true, default));
    Check((await GitRepository.InspectAsync(data, profile, true, default)).Initialized == false);
    using var session = new SyncSession(profile, data);
    Directory.CreateDirectory(profile.Folder);
    File.WriteAllText(box.At("visible/test.txt"), "test");
    await session.Engine.SyncAsync();
    Check((await GitRepository.InspectAsync(data, profile, true, default)).Initialized == true);
    Check(!Directory.EnumerateFileSystemEntries(data, "probe-*").Any());
}

static async Task TestLongPaths()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    var deep = string.Concat(Enumerable.Repeat("folder-with-names-12345/", 14)) + "note.txt";
    var source = box.At("a-visible/" + deep);
    Directory.CreateDirectory(Path.GetDirectoryName(source)!);
    File.WriteAllText(source, "long path");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(File.ReadAllText(box.At("b-visible/" + deep)) == "long path");
}

static async Task TestUpdates()
{
    using var box = new TestDirectory();
    var root = box.At("client");
    var data = box.At("client/GitDriveData");
    Directory.CreateDirectory(data);
    var digest = Convert.ToHexStringLower(SHA256.HashData("zip"u8));
    object Asset(string name) => new { name, size = 3, digest = "sha256:" + digest,
        browser_download_url = "https://github.com/myTselectionPublic/GitDrive/releases/download/1.21.0/" + name };
    var json = JsonSerializer.Serialize(new[] { new { tag_name = "1.21.0", draft = false, prerelease = false, body = "News",
        assets = new[] { Asset("GitDrive-1.21.0-win-x64.zip"), Asset("GitDrivePortable_1.21.0_English.paf.exe") } } });
    var zip = UpdatePackage.Parse(json, false, false).Single();
    Check(!zip.Installer && UpdatePackage.Parse(json, true, false).Single().Installer);
    Check(UpdatePackage.Parse(json.Replace("github.com", "wrong.invalid"), false, false).Length == 0);
    var preview = json.Replace("prerelease\":false", "prerelease\":true");
    Check(UpdatePackage.Parse(preview, false, false).Length == 0 && UpdatePackage.Parse(preview, false, true).Length == 1);
    var progress = new Progress<double>();
    await Throws<InvalidDataException>(() => zip.StoreAsync(data, new MemoryStream("bad"u8.ToArray()), progress, default));
    Check(!UpdatePackage.Downloads(data).Any());
    var file = await zip.StoreAsync(data, new MemoryStream("zip"u8.ToArray()), progress, default);
    File.WriteAllText(file, "bad");
    await Throws<InvalidDataException>(() => zip.OpenVerifiedAsync(file, default));

    using var catalog = new PortableProfiles(root);
    catalog.Add("Home");
    var settings = Path.Combine(data, "dashboard.json");
    await JsonFiles.WriteAsync(settings, new DashboardSettings(Theme: "Dark", CheckOnLaunch: true));
    catalog.Backup(box.At("transfer.json"));
    await JsonFiles.WriteAsync(settings, new DashboardSettings());
    catalog.ImportSettings(box.At("transfer.json"), true);
    var view = await JsonFiles.ReadAsync<DashboardSettings>(settings);
    Check(view.Theme == "Dark" && !view.CheckOnLaunch && view.PausedUntil == DateTimeOffset.MaxValue);
    var profiles = File.ReadAllText(Path.Combine(root, "profiles.json"));
    Directory.CreateDirectory(box.At("client/Files"));
    File.WriteAllText(box.At("client/Files/keep.txt"), "mine");
    MemoryStream Bundle(string version, string? extra = null)
    {
        var stream = new MemoryStream();
        using (var bundle = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            void Add(string name, string content)
            {
                using var output = new StreamWriter(bundle.CreateEntry(name).Open());
                output.Write(content);
            }
            Add("GitDrive.Desktop.exe", version);
            Add("tools/toolchain.json", """{"format":"gitdrive-toolchain","version":1,"platform":"win-x64"}""");
            foreach (var name in new[] { "git/cmd/git.exe", "gh/bin/gh.exe", "glab/bin/glab.exe" }) Add("tools/" + name, version);
            if (extra != null) Add(extra, "wrong");
        }
        stream.Position = 0;
        return stream;
    }
    await Throws<InvalidDataException>(() => Task.Run(() => PortableUpgrade.Stage(root, Bundle("bad", "profiles.json"))));
    await Throws<InvalidDataException>(() => Task.Run(() => PortableUpgrade.Stage(root, Bundle("bad", "tools/../Files/keep.txt"))));
    var old = PortableUpgrade.Stage(root, Bundle("old"));
    var exe = Path.Combine(root, "GitDrive.Desktop.exe");
    File.Move(Path.Combine(old, "GitDrive.Desktop.exe"), exe);
    Directory.Move(Path.Combine(old, "tools"), Path.Combine(root, "tools"));
    var stage = PortableUpgrade.Stage(root, Bundle("new"));
    if (Environment.GetEnvironmentVariable("GITDRIVE_TEST_UPGRADE_ZIP") is { Length: > 0 } path)
    {
        using var actual = File.OpenRead(path);
        var extracted = PortableUpgrade.Stage(root, actual);
        Check(File.Exists(Path.Combine(extracted, "tools.sha256.json")));
        PortableUpgrade.DiscardStage(root, extracted);
    }
    var seal = PortableUpgrade.Seal(stage);
    await Throws<IOException>(() => Task.Run(() => PortableUpgrade.Swap(root, stage, seal, "1.20.0", [],
        name => { if (name == "GitDrive.Desktop.exe") throw new IOException("injected replacement failure"); })));
    Check(File.ReadAllText(exe) == "old");
    PortableUpgrade.Swap(root, stage, seal, "1.20.0", []);
    Check(File.ReadAllText(exe) == "new");
    var backup = PortableUpgrade.Previous(root)!.Value;
    PortableUpgrade.Swap(root, backup.Path, backup.Record.Digest, "1.21.0", []);
    Check(File.ReadAllText(exe) == "old" && File.ReadAllText(Path.Combine(root, "profiles.json")) == profiles);
    var previous = PortableUpgrade.Previous(root)!.Value;
    var reviewed = PortableUpgrade.ReviewBackup(root, previous.Path);
    var extra = Path.Combine(previous.Path, "unrelated");
    File.WriteAllText(extra, "retain");
    await Throws<IOException>(() => Task.Run(() => PortableUpgrade.RemoveBackup(root, previous.Path, reviewed)));
    Check(File.Exists(extra));
    File.Delete(extra);
    PortableUpgrade.RemoveBackup(root, previous.Path, reviewed);
    Check(!Directory.Exists(previous.Path));
    Check(File.ReadAllText(box.At("client/Files/keep.txt")) == "mine");
}

static async Task TestAllPhases()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    foreach (var phase in Enum.GetValues<SyncPhase>())
    {
        using (var a = Device(box, "a", remote))
        {
            File.WriteAllText(box.At("a-visible/note"), phase.ToString());
            ((SyncJournal)a.Engine.Journal!).AfterCheckpoint = p =>
            {
                if (p == phase) throw new IOException("Simulated interruption");
            };
            await Throws<IOException>(() => a.Engine.SyncAsync());
            Check(a.Engine.Journal.Interrupted);
        }
        using var restarted = Device(box, "a", remote);
        await restarted.Engine.SyncAsync();
        Check(!restarted.Engine.Journal!.Interrupted && File.ReadAllText(box.At("a-state/repository/note")) == phase.ToString());
    }
}

static async Task TestFileIssues()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    var file = box.At("a-visible/Note.txt");
    File.WriteAllText(file, "base");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    if (OperatingSystem.IsWindows())
    {
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            File.WriteAllText(box.At("a-visible/other"), "available");
            await Throws<DeferredFilesException>(() => a.Engine.SyncAsync());
            Check(File.ReadAllText(box.At("a-state/repository/other")) == "available");
            Check(File.ReadAllText(box.At("a-state/repository/Note.txt")) == "base");
        }
        var link = box.At("a-visible/linked");
        using var tool = Process.Start(new ProcessStartInfo("fsutil.exe") { UseShellExecute = false, ArgumentList = { "hardlink", "create", link, file } })!;
        await tool.WaitForExitAsync();
        Check(tool.ExitCode == 0);
        await Throws<FileIssueException>(() => a.Engine.SyncAsync());
        File.Delete(link);
    }
    File.Move(file, box.At("a-visible/note.txt"));
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(Directory.GetFiles(box.At("b-visible")).Any(f => Path.GetFileName(f) == "note.txt" && File.ReadAllText(f) == "base"));
    File.WriteAllText(box.At("a-visible/café"), "one");
    File.WriteAllText(box.At("a-visible/cafe\u0301"), "two");
    await Throws<FileIssueException>(() => a.Engine.SyncAsync());
}

static async Task TestDashboard()
{
    using var box = new TestDirectory();
    var prefs = new DashboardSettings(Theme: "Dark", Scale: 110, QuietStart: "22:30", QuietEnd: "06:00");
    Check(!prefs.Allows(Alert.Conflict, new TimeOnly(23, 45)) && !prefs.Allows(Alert.Conflict, new TimeOnly(4, 30)));
    Check(prefs.Allows(Alert.Conflict, new TimeOnly(6, 0)) && !prefs.Allows(Alert.Completed, new TimeOnly(12, 0)));
    var id = Guid.NewGuid();
    var gate = new AlertGate();
    var now = DateTimeOffset.Now.Date.AddHours(12);
    Check(gate.TryShow(id, Alert.Conflict, prefs, now) && !gate.TryShow(id, Alert.Conflict, prefs, now.AddMinutes(2)));
    Check(gate.TryShow(id, Alert.Conflict, prefs, now.AddMinutes(5)));
    await JsonFiles.WriteAsync(box.At("dashboard.json"), prefs);
    Check((await JsonFiles.ReadAsync<DashboardSettings>(box.At("dashboard.json"))).Validate().Theme == "Dark");
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var s = Device(box, "a", remote);
    await using var worker = new SyncWorker(s.Engine, box.At("a-visible"), TimeSpan.FromSeconds(60));
    worker.PauseGroupUntil(DateTimeOffset.MaxValue);
    await Throws<IOException>(() => worker.FinalPassAsync(default));
    worker.PauseUntil(DateTimeOffset.UtcNow.AddMinutes(30));
    worker.PauseGroupUntil(null);
    await Throws<IOException>(() => worker.FinalPassAsync(default));
    var history = new ActivityHistory(box.At("events"));
    history.Append(SyncEventKind.Completed, new(1, 0, DateTimeOffset.Now)
        { Duration = TimeSpan.FromSeconds(8), LogicalBytes = 100, Changes = [new("Upload", "private-name.txt", 100)] });
    history.Load();
    Check(history.Entries.Single().Bytes == 100 && !File.ReadAllText(box.At("events/activity.json")).Contains("private-name"));
}

static async Task TestCapacity()
{
    using var box = new TestDirectory();
    var data = box.At("data");
    var policy = new StorageLimits(20, 100);
    await policy.SaveAsync(data, default);
    Check(policy.Threshold(74_999_999) == 0 && policy.Threshold(75_000_000) == 75 &&
        policy.Threshold(90_000_000) == 90 && policy.Threshold(100_000_000) == 95);
    Check(StorageInspector.ParseUsage("github", """{"size":12}""") == 12288);
    Check(StorageInspector.ParseUsage("gitlab", """{"statistics":{"repository_size":42}}""") == 42);
    Check(StorageInspector.ParseUsage("codeberg", """{"size":4}""") == 4096);
    var one = new SyncJournal(data, data) { Available = _ => 25_000_000 };
    var two = new SyncJournal(data, data) { Available = _ => 25_000_000 };
    PendingChange[] plan = [new("Upload", "x", 1_000_000)];
    try
    {
        one.ReserveSpace(plan);
        one.ReserveSpace(plan);
        await Throws<SpaceException>(() => Task.Run(() => two.ReserveSpace(plan)));
        one.ReleaseSpace();
        two.ReserveSpace(plan);
    }
    finally { one.ReleaseSpace(); two.ReleaseSpace(); }
}

static async Task TestCacheReview()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    var data = box.At("state");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("files"));
    using var s = new SyncSession(profile, data, true);
    File.WriteAllText(box.At("files/a"), "original");
    await s.Engine.SyncAsync();
    using (var history = new HistoryBrowser(profile, data, true))
    {
        var list = await history.Reader.OpenAsync(default);
        await history.Reader.FilesAsync(list.Single(), default);
        await Throws<IOException>(() => Task.Run(() => s.Storage.Review(default)));
    }
    var stats = await s.Storage.CapacityAsync(default);
    Check(stats.Categories.Single(c => c.Label == "Offline history").Bytes > 0 && stats.Total == stats.Categories.Sum(c => c.Bytes));
    var spool = SpoolCleanup.Create(box.At("state/staging"), "restore-");
    File.WriteAllText(spool, "temporary");
    var cleanup = s.Storage.Review(default).Single(c => c.Key == "spools");
    Check(File.Exists(spool));
    s.Storage.Clean(cleanup, default);
    Check(!File.Exists(spool));
    var preview = s.Storage.Review(default).Single(c => c.Key == "index");
    File.WriteAllText(box.At("state/history/index/log.json"), "changed");
    await Throws<IOException>(() => Task.Run(() => s.Storage.Clean(preview, default)));
    s.Storage.Clean(s.Storage.Review(default).Single(c => c.Key == "history"), default);
    Check(!Directory.Exists(box.At("state/history/repository")));
    await s.Storage.ConfigureAsync(new(HistoryEnabled: false), default);
    await Throws<IOException>(() => Task.Run(() => { using var denied = new HistoryBrowser(profile, data, true); }));
    var head = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    Check((await s.Storage.AnalyzeAsync(default)).Commits == 1);
    await s.Storage.OptimizeAsync(default);
    Check(File.ReadAllText(box.At("files/a")) == "original" && head == await Git("--git-dir", remote, "rev-parse", "gitdrive"));
}

static async Task TestBrowser()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    var data = box.At("state");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("local"));
    using var s = new SyncSession(profile, data, true);
    Directory.CreateDirectory(box.At("local/sub"));
    File.WriteAllText(box.At("local/sub/a"), "one");
    File.WriteAllText(box.At("local/sub/b"), "two");
    File.WriteAllText(box.At("local/other"), "stay");
    await s.Engine.SyncAsync();
    using (var browser = new HistoryBrowser(profile, data, true))
    {
        var reader = browser.Reader;
        var first = (await reader.OpenAsync(default)).Single();
        Check(first.Author == "GitDrive");
        File.Move(box.At("local/sub/b"), box.At("local/sub/c"));
        File.WriteAllText(box.At("local/sub/a"), "three");
        await Approve(s);
        var log = await reader.OpenAsync(default);
        Check(log.Count == 2 && log[1] == first);
        var changes = await reader.CompareAsync(first, log[0], default);
        Check(changes.Any(c => c.Kind == "Renamed") && changes.Any(c => c.Kind == "Modified"));
        Check((await reader.SearchAsync("GitDrive", "sub/c", null, null, default)).Single() == log[0]);
        await Throws<InvalidOperationException>(() => reader.PrepareAsync(first, null, default));
    }
    Directory.Move(remote, box.At("offline"));
    using (var browser = new HistoryBrowser(profile, data, true))
    {
        var log = await browser.Reader.OpenAsync(default);
        Check(browser.Offline && log.Count == 2);
        Directory.CreateDirectory(box.At("export"));
        await browser.Reader.ExportSnapshotAsync(log[1], box.At("export"), default);
        Check(File.ReadAllText(box.At("export/sub/a")) == "one");
        await Throws<IOException>(() => browser.Reader.ExportSnapshotAsync(log[1], box.At("export"), default));
    }
    Directory.Move(box.At("offline"), remote);
    File.WriteAllText(box.At("local/other"), "pending");
    var history = await s.Recovery.OpenAsync(default);
    var review = await s.Recovery.PrepareSelectionAsync(history[1], ["sub/a", "sub/b"], default);
    await s.Recovery.ApplyAsync(review.Id, default);
    Check(File.ReadAllText(box.At("local/other")) == "pending" && File.ReadAllText(box.At("local/sub/a")) == "one");
    Check(File.Exists(box.At("local/sub/b")) && File.Exists(box.At("local/sub/c")));
    Check((await Git("--git-dir", remote, "show", "gitdrive:other")).Trim() == "stay");
}

static async Task TestBackupRetention()
{
    using var box = new TestDirectory();
    var folder = box.At("local");
    var local = new LocalWorkspace(folder, true) { BackupRoot = box.At("state/recovery-backups") };
    var retention = new BackupRetention(box.At("state"));
    File.WriteAllText(box.At("local/note"), "save");
    for (int i = 0; i < 3; i++)
        await local.BackupAsync(["note"], await local.ScanAsync(default), default);
    var all = await retention.PreviewAsync(default);
    Check(all.Length == 3 && all.All(x => !x.Remove));
    await retention.SaveAsync(new(Keep: 1, Protected: [all[2].Id]), default);
    await Throws<IOException>(() => retention.CleanAsync(all, default));
    var preview = await retention.PreviewAsync(default);
    Check(preview.Single(x => x.Remove).Id == all[1].Id);
    var target = box.At($"state/recovery-backups/{all[1].Id:N}/note");
    File.WriteAllText(target, "edit");
    await Throws<IOException>(() => retention.CleanAsync(preview, default));
    File.WriteAllText(target, "save");
    await retention.CleanAsync(preview, default);
    Check(!File.Exists(target) && (await retention.PreviewAsync(default)).Length == 2);
}

static async Task TestSafeRemoval()
{
    using var box = new TestDirectory();
    var remote = box.At("sensitive-name.git");
    var data = box.At("private");
    var profile = new SyncProfile(remote, "gitdrive", box.At("visible"), Policy: new(Timing: SyncTiming.Manual));
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using (var s = new SyncSession(profile, data, true))
    {
        await using var worker = new SyncWorker(s.Engine, profile.Folder, TimeSpan.FromMinutes(5));
        worker.Start();
        await File.WriteAllTextAsync(box.At("visible/item"), "pending");
        await worker.FinalPassAsync(default);
        Check((await Git("--git-dir", remote, "show", "gitdrive:item")).Trim() == "pending");
        worker.PauseUntil(DateTimeOffset.Now.AddMinutes(5));
        await Throws<IOException>(() => worker.FinalPassAsync(default));
        File.Delete(box.At("visible/item"));
        s.Engine.CheckAvailability = () => throw new DirectoryNotFoundException();
        await Throws<DirectoryNotFoundException>(() => s.Engine.SyncAsync());
        Check((await Git("--git-dir", remote, "show", "gitdrive:item")).Trim() == "pending");
    }
    var report = await ProfileDiagnostics.RunAsync(profile, data, default, true);
    Check(report.Contains("Reachable") && !report.Contains("sensitive-name") && !report.Contains(data));
    var id = Guid.NewGuid();
    var backup = Directory.CreateDirectory(Path.Combine(data, "maintenance-backups", id.ToString("N")));
    await JsonFiles.WriteAsync(box.At("private/reinitialize.json"), new { id, names = new[] { "baseline.json" } });
    File.Move(box.At("private/baseline.json"), Path.Combine(backup.FullName, "baseline.json"));
    using (var reopened = new SyncSession(profile, data, true)) Check(File.Exists(box.At("private/baseline.json")));
    foreach (var name in new[] { "restore.json", "reset.json" })
    {
        await new SyncJournal(data, profile.Folder, name).BeginAsync(default);
        await Throws<IOException>(() => { using var blocked = new SyncSession(profile, data, true); return Task.CompletedTask; });
        ProfileDiagnostics.Acknowledge(profile, data);
        Check(!ProfileDiagnostics.Pending(data));
    }
}

static async Task TestBundledToolResolution()
{
    using var box = new TestDirectory();
    var app = box.At("application space-é");
    Directory.CreateDirectory(app);
    Check(NativeTools.Executable("git", app) == "git");
    var root = Path.Combine(app, "tools");
    Directory.CreateDirectory(root);
    await Throws<IOException>(() => { NativeTools.Executable("git", app); return Task.CompletedTask; });
    var manifest = Path.Combine(root, "toolchain.json");
    await JsonFiles.WriteAsync(manifest, new { format = "gitdrive-toolchain", version = 1, platform = "win-x64" });
    foreach (var relative in new[] { "git/cmd/git.exe", "gh/bin/gh.exe", "glab/bin/glab.exe", "gitdrive.gitconfig" })
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "fixture only");
    }
    Check(NativeTools.Executable("git", app) == Path.Combine(root, "git", "cmd", "git.exe"));
    Check(NativeTools.Executable("gh", app) == Path.Combine(root, "gh", "bin", "gh.exe"));
    var before = Environment.GetEnvironmentVariable("PATH");
    var start = new ProcessStartInfo("git");
    start.Environment["PATH"] = "Z:\\unrelated-tools";
    start.Environment["GIT_EXEC_PATH"] = "Z:\\wrong-installation";
    start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
    NativeTools.ConfigureEnvironment(start, app);
    Check(start.Environment["PATH"]!.StartsWith(Path.Combine(root, "git", "cmd")));
    Check(start.Environment["GIT_CONFIG_SYSTEM"] == Path.Combine(root, "gitdrive.gitconfig"));
    Check(!start.Environment.ContainsKey("GIT_EXEC_PATH") && !start.Environment.ContainsKey("GIT_CONFIG_NOSYSTEM"));
    Check(Environment.GetEnvironmentVariable("PATH") == before, "Parent PATH must remain unchanged");
    File.Delete(Path.Combine(root, "glab", "bin", "glab.exe"));
    await Throws<IOException>(() => { NativeTools.ConfigureEnvironment(start, app); return Task.CompletedTask; });
    await File.WriteAllTextAsync(manifest, "{\"format\":\"unknown\"}");
    await Throws<IOException>(() => { NativeTools.Executable("git", app); return Task.CompletedTask; });
}

static async Task TestCodebergHttp()
{
    var erases = 0;
    Task<string> Credential(bool erase)
    {
        if (erase) erases++;
        return Task.FromResult(Guid.NewGuid().ToString("N"));
    }
    var handler = new CodebergHandler();
    using var client = new HttpClient(handler);
    handler.Statuses.Enqueue(System.Net.HttpStatusCode.Unauthorized);
    handler.Statuses.Enqueue(System.Net.HttpStatusCode.OK);
    Check((await Codeberg.SendAsync(client, Credential, null, true, default)).ExitCode == 0);
    Check(erases == 1 && handler.Calls.Count == 2 && handler.Calls.All(call => call == ("GET", "https://codeberg.org/api/v1/user", null)));
    var body = JsonSerializer.Serialize(new { name = "demo", @private = true });
    foreach (var status in new[] { System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.Redirect, System.Net.HttpStatusCode.Created })
    {
        var before = handler.Calls.Count;
        handler.Statuses.Enqueue(status);
        var result = await Codeberg.SendAsync(client, Credential, body, false, default);
        Check((result.ExitCode == 0) == (status == System.Net.HttpStatusCode.Created));
        Check(handler.Calls.Count == before + 1 && erases == 1 && handler.Calls[^1] == ("POST", "https://codeberg.org/api/v1/user/repos", body));
    }
}

static async Task TestRepositoryCreation()
{
    foreach (var provider in new[] { "github", "gitlab", "codeberg" })
    {
        var commands = new ScriptedProviderCommands();
        if (provider != "codeberg")
        {
            commands.Responses.Enqueue(new(0, "helper available"));
            commands.Responses.Enqueue(new(0, ""));
        }
        commands.Responses.Enqueue(new(0, AccountJson(provider)));
        commands.Responses.Enqueue(new(0, AccountJson(provider)));
        commands.Responses.Enqueue(new(0, RepositoryJson(provider)));
        var service = new HostedRepositoryProvisioner(commands);
        BrowserSignInPrompt? prompt = null;
        var account = await service.SignInAsync(provider, new ImmediateProgress<BrowserSignInPrompt>(value => prompt = value), default);
        Check(account == new HostedAccount(provider, "alice", 42));
        if (provider != "codeberg") Check(commands.Calls[1].Arguments.Contains("--web") && !commands.Calls[1].Arguments.Contains("--insecure-storage"));
        if (provider == "github") Check(prompt == new BrowserSignInPrompt("https://github.com/login/device", "ABCD-1234"));
        else Check(prompt is null);
        var created = await service.CreateAsync(account, new("GitDrive"), default);
        Check(created.IsPrivate && created.RemoteUrl == $"https://{ProviderCli.Host(provider)}/alice/GitDrive.git");
        using var body = JsonDocument.Parse(commands.Calls[^1].Input!);
        Check(provider != "gitlab" ? body.RootElement.GetProperty("private").GetBoolean() : body.RootElement.GetProperty("visibility").GetString() == "private");
        Check(!body.RootElement.GetProperty(provider != "gitlab" ? "auto_init" : "initialize_with_readme").GetBoolean());
        Check(commands.Calls.Count(call => call.Arguments.Contains("POST")) == 1);
        Check(commands.Calls.All(call => call.Input is null || !call.Input.Contains("token")));
    }
}
static string AccountJson(string provider, string username = "alice", long id = 42) => JsonSerializer.Serialize(new Dictionary<string, object>
{ [provider != "gitlab" ? "login" : "username"] = username, ["id"] = id });
static string RepositoryJson(string provider, bool isPrivate = true, string? url = null) => provider != "gitlab"
    ? JsonSerializer.Serialize(new { clone_url = url ?? $"https://{ProviderCli.Host(provider)}/alice/GitDrive.git", @private = isPrivate, owner = new { id = 42 } })
    : JsonSerializer.Serialize(new { http_url_to_repo = url ?? "https://gitlab.com/alice/GitDrive.git", visibility = isPrivate ? "private" : "public", @namespace = new { path = "alice", kind = "user" } });
static async Task TestRepositoryCreationGuards()
{
    foreach (var provider in new[] { "github", "gitlab", "codeberg" })
    {
        var account = new HostedAccount(provider, "alice", 42);
        var commands = new ScriptedProviderCommands();
        var service = new HostedRepositoryProvisioner(commands);
        await Throws<ArgumentException>(() => service.CreateAsync(account, new("../other"), default));
        Check(commands.Calls.Count == 0);
        commands.Responses.Enqueue(new(0, AccountJson(provider, "bob", 43)));
        await Throws<IOException>(() => service.CreateAsync(account, new("GitDrive"), default));
        Check(commands.Calls.All(call => !call.Arguments.Contains("POST")));
        foreach (var response in new[]
        {
            new ProviderCommandResult(0, RepositoryJson(provider, false)),
            new ProviderCommandResult(0, RepositoryJson(provider, url: "https://example.invalid/alice/GitDrive.git")),
            new ProviderCommandResult(0, "{\"unexpected\":true}"),
            new ProviderCommandResult(1, "raw diagnostics must never be shown")
        })
        {
            commands.Responses.Enqueue(new(0, AccountJson(provider)));
            commands.Responses.Enqueue(response);
            var before = commands.Calls.Count;
            try { await service.CreateAsync(account, new("GitDrive"), default); throw new Exception("Expected rejection"); }
            catch (IOException exception) { Check(!exception.Message.Contains("raw diagnostics")); }
            Check(commands.Calls.Count == before + 2, "Creation must never retry its POST");
        }
        commands.Responses.Enqueue(new(0, AccountJson(provider)));
        commands.Responses.Enqueue(new(0, RepositoryJson(provider, false)));
        Check(!(await service.CreateAsync(account, new("GitDrive", false), default)).IsPrivate, "Public requires an explicit opt-in");
    }
}
static Task TestProviderCredentials()
{
    using var box = new TestDirectory();
    var start = new ProcessStartInfo("git");
    start.Environment["GH_TOKEN"] = "test-only-placeholder";
    start.Environment["GITLAB_TOKEN"] = "test-only-placeholder";
    start.Environment["GH_DEBUG"] = "api";
    start.Environment["GIT_CONFIG_COUNT"] = "2";
    ProviderCli.ConfigureEnvironment(start, box.At("state"), "gitlab");
    Check(!start.Environment.ContainsKey("GH_TOKEN") && !start.Environment.ContainsKey("GITLAB_TOKEN") && !start.Environment.ContainsKey("GH_DEBUG") && !start.Environment.ContainsKey("GIT_CONFIG_COUNT"));
    Check(start.Environment["GIT_CONFIG_GLOBAL"]!.StartsWith(box.At("state")));
    foreach (var provider in new[] { "github", "gitlab", "codeberg" })
    {
        if (provider == "codeberg") continue;
        var directory = ProviderCli.ConfigurationDirectory(box.At("state"), provider);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, provider == "github" ? "hosts.yml" : "config.yml");
        File.WriteAllText(path, "user: alice\nuse_keyring: true\ntoken: \"\"\n");
        ProviderCli.CheckCredentialFiles(box.At("state"), provider);
        Check(File.Exists(path));
        File.WriteAllText(path, "user: alice\noauth_token: test-only-placeholder\n");
        try { ProviderCli.CheckCredentialFiles(box.At("state"), provider); throw new Exception("Expected plaintext rejection"); }
        catch (IOException exception) { Check(!exception.Message.Contains("test-only-placeholder")); }
        Check(!File.Exists(path));
    }
    return Task.CompletedTask;
}
static async Task TestProviderProfiles()
{
    using var box = new TestDirectory();
    foreach (var provider in new[] { "github", "gitlab", "codeberg" })
    {
        var profile = new SyncProfile($"https://{ProviderCli.Host(provider)}/alice/GitDrive.git", "gitdrive", box.At("visible"), GitUsername: "alice", CredentialProvider: provider);
        profile.Validate(box.At("state"));
        await JsonFiles.WriteAsync(box.At("settings.json"), profile);
        Check((await JsonFiles.ReadAsync<SyncProfile>(box.At("settings.json"))) == profile);
        await Throws<ArgumentException>(() => { (profile with { RemoteUrl = "https://example.invalid/repo.git" }).Validate(box.At("state")); return Task.CompletedTask; });
        await Throws<ArgumentException>(() => { (profile with { CredentialProvider = "unknown" }).Validate(box.At("state")); return Task.CompletedTask; });
    }
    await File.WriteAllTextAsync(box.At("legacy-settings.json"), JsonSerializer.Serialize(new { remoteUrl = "https://github.com/alice/GitDrive.git", branch = "gitdrive", folder = box.At("visible"), pollSeconds = 60 }));
    Check((await JsonFiles.ReadAsync<SyncProfile>(box.At("legacy-settings.json"))).CredentialProvider is null);
}
static async Task TestProviderGitHelper()
{
    using var box = new TestDirectory();
    foreach (var provider in new[] { "github", "gitlab", "codeberg" })
    {
        var start = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        var host = ProviderCli.Host(provider);
        foreach (var argument in new[] { "config", "--get-all", $"credential.https://{host}.helper" }) start.ArgumentList.Add(argument);
        ProviderCli.ConfigureGitCredentials(start, box.At("state"), provider, $"https://{host}/alice/GitDrive.git");
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Check(process.ExitCode == 0, await error);
        var helpers = (await output).Replace("\r", "").Split('\n');
        Check(helpers[0] == "" && helpers[1] == (provider == "codeberg" ? "manager" : $"!{ProviderCli.Tool(provider)} auth git-credential"));
        if (provider == "codeberg")
        {
            Check(start.ArgumentList.Contains("credential.https://codeberg.org.oauthAuthorizeEndpoint=/login/oauth/authorize"));
            Check(start.Environment["GCM_INTERACTIVE"] == "never" && start.Environment["GCM_NAMESPACE"]!.StartsWith("GitDrive-"));
            Check(!Codeberg.Supports("https://codeberg.org.evil.invalid/repo") && Codeberg.Supports("https://codeberg.org/alice/demo.git"));
        }
        Check(!File.Exists(box.At("state/provider-auth/gitconfig")), "Querying scoped credentials must not write a global Git config");
    }
}

static async Task TestEmptyRemoteRecovery()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var device = Device(box, "a", remote);
    await File.WriteAllTextAsync(box.At("a-visible/current.txt"), "current local content");
    await device.Engine.SyncAsync();
    await Git("--git-dir", remote, "update-ref", "-d", "refs/heads/gitdrive");
    await JsonFiles.WriteAsync(box.At("a-state/baseline.json"), new { format = "gitdrive", version = 1, files = new Dictionary<string, object>() });
    await device.Engine.SyncAsync();
    Check(await File.ReadAllTextAsync(box.At("a-visible/current.txt")) == "current local content");
    Check(await Git("--git-dir", remote, "show", "gitdrive:current.txt") == "current local content");
    Check((await JsonFiles.ReadAsync<Manifest>(box.At("a-state/baseline.json"))).Version == 2);

    var emptyRemote = box.At("empty-commit.git");
    var seed = box.At("seed");
    await Git("init", "--bare", "--initial-branch=gitdrive", emptyRemote);
    await Git("init", "--initial-branch=gitdrive", seed);
    await Git("-C", seed, "-c", "user.name=Tests", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false", "commit", "--allow-empty", "-m", "Empty tree");
    await Git("-C", seed, "push", emptyRemote, "HEAD:gitdrive");
    using var other = Device(box, "b", emptyRemote);
    await File.WriteAllTextAsync(box.At("b-visible/keep.txt"), "preserve me");
    await JsonFiles.WriteAsync(box.At("b-state/baseline.json"), new { format = "gitdrive", version = 1, files = new Dictionary<string, object>() });
    await other.Engine.SyncAsync();
    Check(await Git("--git-dir", emptyRemote, "show", "gitdrive:keep.txt") == "preserve me");
    Check(await Git("--git-dir", emptyRemote, "rev-list", "--count", "gitdrive") == "2", "Bootstrap must preserve the existing empty commit's history");
}
static async Task TestManagedEmpty()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await File.WriteAllTextAsync(box.At("a-visible/note"), "delete intentionally");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    File.Delete(box.At("b-visible/note"));
    await Approve(b);
    await Approve(a);
    Check(!File.Exists(box.At("a-visible/note")), "A valid empty manifest must still represent deletions");
}
static async Task TestHistoryHandoff()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var source = Device(box, "a", remote);
    await File.WriteAllTextAsync(box.At("a-visible/notes.txt"), "incoming");
    await source.Engine.SyncAsync();
    var head = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    using (var target = Device(box, "b", remote))
    {
        await using var worker = new SyncWorker(target.Engine, box.At("b-visible"), TimeSpan.FromMinutes(10));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = 0;
        worker.StatusChanged += status =>
        {
            if (status.IsError) started.TrySetException(new IOException(status.Message));
            else if (status.Result is not null) completed++;
            else started.TrySetResult();
        };
        worker.Start();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        worker.RequestSync();
        await worker.FinishCurrentPassAsync(default).WaitAsync(TimeSpan.FromMinutes(2));
        Check(completed == 1 && await File.ReadAllTextAsync(box.At("b-visible/notes.txt")) == "incoming");
        Check(File.Exists(box.At("b-state/baseline.json")));
    }
    using var reopened = Device(box, "b", remote);
    Check((await reopened.Recovery.OpenAsync(default)).Single().Id == head);
    File.Delete(box.At("b-visible/notes.txt"));
    await using var waiting = new SyncWorker(reopened.Engine, box.At("b-visible"), TimeSpan.FromMinutes(10));
    var review = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    waiting.StatusChanged += status =>
    {
        if (status.Review is not null) review.TrySetResult();
        else if (status.IsError) review.TrySetException(new IOException(status.Message));
    };
    waiting.Start();
    await review.Task.WaitAsync(TimeSpan.FromMinutes(2));
    await waiting.FinishCurrentPassAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == head, "Opening history must not approve a deletion");
}

static async Task TestStagingLocks()
{
    if (!OperatingSystem.IsWindows()) return;
    using var box = new TestDirectory();
    var path = box.At("staging/cache-test");
    Directory.CreateDirectory(path);
    var file = Path.Combine(path, "part-000000.bin");
    using (var held = File.Create(file))
    {
        var retry = SafeFileSystem.RetrySharingViolationAsync(() => File.Delete(file), default);
        Check(!retry.IsCompleted, "A sharing violation should be retried");
        held.Dispose();
        await retry;
        Check(!File.Exists(file));
    }
    var attempts = 0;
    await SafeFileSystem.RetrySharingViolationAsync(() =>
    {
        if (++attempts == 1) throw new UnauthorizedAccessException("Temporary scanner lock");
        Directory.Move(path, box.At("staging/installed"));
    }, default);
    Check(attempts == 2);
    using var cancelled = new CancellationTokenSource();
    await Throws<OperationCanceledException>(() => SafeFileSystem.RetrySharingViolationAsync(() =>
    {
        cancelled.Cancel();
        throw new UnauthorizedAccessException();
    }, cancelled.Token));
    await Throws<UnauthorizedAccessException>(() => SafeFileSystem.RetrySharingViolationAsync(() => throw new UnauthorizedAccessException(), default));
    await Throws<InvalidDataException>(() => SafeFileSystem.RetrySharingViolationAsync(() => throw new InvalidDataException(), default));
}

static async Task TestTriggers()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    foreach (var trigger in new[] { "reconnect", "drive", "catchup" })
    {
        var missed = trigger == "catchup";
        var profile = new SyncProfile(remote, "gitdrive", box.At(trigger), Policy: new(
            Timing: missed ? SyncTiming.Interval : SyncTiming.Events,
            Rules: new RunRules(OnReconnect: trigger == "reconnect", OnDrive: trigger == "drive", CatchUp: missed)));
        using var session = new SyncSession(profile, box.At(trigger + "-state"), true);
        var path = box.At(trigger + "-schedule.json");
        if (missed) await JsonFiles.WriteAsync(path, new { lastRun = DateTimeOffset.UtcNow.AddDays(-1) });
        var power = 0;
        await using var worker = new SyncWorker(session.Engine, profile.Folder, TimeSpan.FromMinutes(5))
        {
            Restriction = () => Volatile.Read(ref power) == 1 ? null : "Battery",
            DriveReturned = trigger == "drive",
            ScheduleFile = path
        };
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.StatusChanged += status =>
        {
            if (status.Message == "Battery") blocked.TrySetResult();
            if (status.Result != null) completed.TrySetResult();
            if (status.IsError && !status.Offline) completed.TrySetException(new Exception(status.Message));
        };
        worker.Start();
        await blocked.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(!completed.Task.IsCompleted);
        Volatile.Write(ref power, 1);
        if (trigger == "reconnect") worker.SetConnectivity(false);
        worker.SetConnectivity(true);
        await completed.Task.WaitAsync(TimeSpan.FromMinutes(1));
    }
}

static async Task TestRelay()
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var ct = timeout.Token;
    using var origin = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    origin.Start();
    var endpoint = (System.Net.IPEndPoint)origin.LocalEndpoint;
    await using var limiter = new TransferLimiter(new Uri($"https://{endpoint}/test"), new(UploadKiB: 16, DownloadKiB: 32));
    var port = new Uri(limiter.Address).Port;
    using (var wrong = new System.Net.Sockets.TcpClient())
    {
        await wrong.ConnectAsync(System.Net.IPAddress.Loopback, port, ct);
        await wrong.GetStream().WriteAsync("CONNECT example.invalid:443 HTTP/1.1\r\n\r\n"u8.ToArray(), ct);
        Check(await wrong.GetStream().ReadAsync(new byte[1], ct) == 0);
        Check(!origin.Pending());
    }
    using var client = new System.Net.Sockets.TcpClient();
    await client.ConnectAsync(System.Net.IPAddress.Loopback, port, ct);
    var request = System.Text.Encoding.ASCII.GetBytes($"CONNECT {endpoint} HTTP/1.1\r\n\r\n");
    var local = client.GetStream();
    await local.WriteAsync(request, ct);
    using var remote = await origin.AcceptTcpClientAsync(ct);
    var header = new byte["HTTP/1.1 200 Connection established\r\n\r\n"u8.Length];
    await local.ReadExactlyAsync(header, ct);
    Check(header.AsSpan().SequenceEqual("HTTP/1.1 200 Connection established\r\n\r\n"u8));
    var payload = RandomNumberGenerator.GetBytes(8192);
    var buffer = new byte[payload.Length];
    await local.WriteAsync(payload, ct);
    await remote.GetStream().ReadExactlyAsync(buffer, ct);
    Check(buffer.SequenceEqual(payload));
    await remote.GetStream().WriteAsync(payload, ct);
    await local.ReadExactlyAsync(buffer, ct);
    Check(buffer.SequenceEqual(payload));
}

static async Task TestRunRules()
{
    var rules = new RunRules("Mon,Fri 12:00\n08:00\nSun 16:00", QuietFrom: "21:30", QuietTo: "06:00");
    rules.Validate(SyncTiming.Calendar);
    var monday = new DateTime(2026, 12, 21, 8, 0, 0);
    Check(rules.Next(monday) == monday.AddHours(4));
    Check(rules.Next(monday.AddHours(4)) == monday.AddDays(1));
    Check(rules.Quiet(monday.AddHours(-3)) && rules.Quiet(monday.AddHours(14)) && !rules.Quiet(monday));
    await Throws<ArgumentException>(() => { new RunRules("Fri 25:00").Validate(SyncTiming.Calendar); return Task.CompletedTask; });

    var queue = new TransferQueue { Limit = 1 };
    var slot = await queue.EnterAsync(1, default);
    var low = queue.EnterAsync(0, default);
    var high = queue.EnterAsync(2, default);
    using var cancel = new CancellationTokenSource();
    var dropped = queue.EnterAsync(2, cancel.Token);
    cancel.Cancel();
    await Throws<OperationCanceledException>(() => dropped);
    slot.Dispose();
    (await high.WaitAsync(TimeSpan.FromSeconds(2))).Dispose();
    (await low.WaitAsync(TimeSpan.FromSeconds(2))).Dispose();

    using var source = new MemoryStream(new byte[4096]);
    using var dest = new MemoryStream();
    var sw = Stopwatch.StartNew();
    await new TransferLimiter.Pacer(8).CopyAsync(source, dest, default);
    Check(sw.ElapsedMilliseconds >= 375 && dest.Length == 4096);

    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = new SyncSession(new(remote,"gitdrive",box.At("files"),
        Policy: new(Timing: SyncTiming.Calendar, Rules: rules with { AtStartup = true, QuietFrom = "", QuietTo = "" })), box.At("state"), true);
    await using var worker = new SyncWorker(session.Engine,box.At("files"),TimeSpan.FromSeconds(30))
        { Queue = queue, AtLaunch = true, ScheduleFile = box.At("last.json") };
    var pass = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    worker.StatusChanged += status =>
    {
        if (status.Message.StartsWith("Paused until", StringComparison.Ordinal)) paused.TrySetResult();
        if (status.Result != null) pass.TrySetResult();
        if (status.IsError) pass.TrySetException(new Exception(status.Message));
    };
    worker.PauseUntil(DateTimeOffset.Now.AddMinutes(2));
    worker.Start();
    await paused.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(!File.Exists(box.At("last.json")));
    worker.PauseUntil(null);
    await pass.Task.WaitAsync(TimeSpan.FromMinutes(1));
    Check(File.Exists(box.At("last.json")));
}

static async Task TestTransferSettings()
{
    using var box = new TestDirectory();
    var volume = "ABC";
    using var a = new PortableProfiles(box.At("source"), volumeId: _ => volume);
    var first = a.Add("Home");
    var other = a.Add("Away");
    var folder = a.ResolvePath("%APPDIR%/Files/Home");
    Check(folder == box.At("source/Files/Home"));
    Check(a.ResolvePath("%DRIVE%/Work") == Path.Combine(Path.GetPathRoot(folder)!, "Work"));
    await Throws<IOException>(() => Task.FromResult(a.ResolvePath("%APPDIR%/../bad")));
    var external = Directory.CreateDirectory(box.At("photos")).FullName;
    a.Connect(first.Id, new("https://example.invalid/home", "gitdrive", folder, Policy: new(SyncMode.Backup),
        Sources: [new("Photos", external)]));
    a.Personalize(other.Id, true, "X", "#112233");
    var single = box.At("single.json");
    a.Backup(single, first.Id);
    var all = a.BackupNow();
    Check(!File.ReadAllText(single).Contains("Away"));
    using var b = new PortableProfiles(box.At("dest/Data"), box.At("dest"), _ => volume);
    var item = b.ImportSettings(single, false).Single();
    Check(item.Id != first.Id && item.AwaitingReview && item.Connection!.Folder == box.At("dest/Data/Files/Home"));
    await Throws<IOException>(() => Task.FromResult(b.ImportSettings(single, false)));
    Check(b.List.Profiles.Length == 1);
    var restored = b.ImportSettings(all, true);
    Check(restored.Length == 2 && b.Get(other.Id).Disabled && b.Get(other.Id).Symbol == "X");
    volume = "WRONG";
    await Throws<DirectoryNotFoundException>(() => { b.EnsureAvailable(restored[0].Connection!, true); return Task.CompletedTask; });
    var invalid = box.At("invalid.json");
    await File.WriteAllTextAsync(invalid, File.ReadAllText(single).Replace("https://", "https://user:pass@"));
    await Throws<ArgumentException>(() => Task.FromResult(b.ImportSettings(invalid, true)));
    Check(b.List.Profiles.Length == 2);
}

static async Task TestPortableApps()
{
    using var box = new TestDirectory();
    var bin = Directory.CreateDirectory(box.At("Portable/App/GitDrive")).FullName;
    Check(PortableProfiles.ProfileRoot(bin) == bin);
    await File.WriteAllTextAsync(Path.Combine(bin, "GitDrive.PortableApps"), "");
    await Throws<IOException>(() => Task.FromResult(PortableProfiles.ProfileRoot(bin)));
    Directory.CreateDirectory(box.At("Portable/App/AppInfo"));
    await File.WriteAllTextAsync(box.At("Portable/App/AppInfo/appinfo.ini"), "");
    await File.WriteAllTextAsync(box.At("Portable/GitDrivePortable.exe"), "");
    var root = PortableProfiles.ProfileRoot(bin);
    Check(root == box.At("Portable/Data"));
    Guid id;
    using (var store = new PortableProfiles(root, box.At("Portable")))
    {
        id = store.Add("USB").Id;
        await Throws<IOException>(() => { store.CheckFolder(id, bin); return Task.CompletedTask; });
        store.Connect(id, new("https://example.invalid/portable.git", "gitdrive", store.DefaultFolder(id)));
        Directory.CreateDirectory(store.DefaultFolder(id));
        await File.WriteAllTextAsync(Path.Combine(store.DefaultFolder(id), "example.txt"), "keep");
    }
    await SafeFileSystem.RetrySharingViolationAsync(() => Directory.Move(box.At("Portable"), box.At("USB")), default);
    using var moved = new PortableProfiles(PortableProfiles.ProfileRoot(box.At("USB/App/GitDrive")), box.At("USB"));
    Check(await File.ReadAllTextAsync(Path.Combine(moved.Get(id).Connection!.Folder, "example.txt")) == "keep");
}

static async Task TestProfiles()
{
    using var box = new TestDirectory();
    var root = box.At("app");
    var connection = new SyncProfile("https://example.invalid/a.git", "gitdrive", box.At("external"));
    var orphan = Directory.CreateDirectory(box.At("orphan/GitDriveData/profiles/old"));
    await File.WriteAllTextAsync(Path.Combine(orphan.FullName, "settings.json"), "{}");
    await Throws<IOException>(() => { using var missing = new PortableProfiles(box.At("orphan")); return Task.CompletedTask; });
    Check(!File.Exists(box.At("orphan/profiles.json")));
    Guid id;
    using (var store = new PortableProfiles(root))
    {
        await Throws<IOException>(() => { using var other = new PortableProfiles(root); return Task.CompletedTask; });
        var original = store.Add("Original");
        store.Connect(original.Id, connection);
        using (var state = new SyncSession(connection, store.State(original.Id)))
            await JsonFiles.WriteAsync(Path.Combine(store.State(original.Id), "baseline.json"), new Manifest());
        var copy = store.Add("Copy", connection);
        Check(copy.Connection is null && copy.Draft?.Folder == "" && copy.Draft.RemoteUrl == connection.RemoteUrl);
        store.Remove(copy.Id);
        var next = store.Add("Travel");
        id = next.Id;
        await Throws<IOException>(() => Task.FromResult(store.Add("travel")));
        await Throws<IOException>(() => { store.CheckFolder(id, box.At("external/sub")); return Task.CompletedTask; });
        await Throws<IOException>(() => { store.CheckFolder(id, box.At("app/tools")); return Task.CompletedTask; });
        var photos = Directory.CreateDirectory(box.At("app/Files/Photos")).FullName;
        var portable = connection with { Folder = store.DefaultFolder(id), Sources = [new("Photos", photos)],
            Policy = new(SyncMode.Backup, SyncTiming.Interval, 37, true) };
        store.Connect(id, portable);
        store.Startup(id, true);
        if (OperatingSystem.IsWindows())
        {
            using var block = File.Open(Path.Combine(root, "profiles.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
            await Throws<IOException>(() => { store.Rename(id, "Locked"); return Task.CompletedTask; });
            Check(store.Get(id).Name == "Travel");
        }
        store.Rename(id, "Road");
        store.Icons(true);
        using var session = new SyncSession(portable, store.State(id));
        await File.WriteAllTextAsync(Path.Combine(portable.Folder, "keep"), "original");
        store.Remove(original.Id);
        Check(File.Exists(Path.Combine(store.State(original.Id), "baseline.json")));
        var disk = await JsonFiles.ReadAsync<ProfileList>(Path.Combine(root, "profiles.json"));
        Check(!Path.IsPathRooted(disk.Profiles.Single().Connection!.Folder));
        Check(!Path.IsPathRooted(disk.Profiles.Single().Connection!.Sources!.Single().Folder));
    }
    var relocated = box.At("moved");
    // Windows may briefly retain the just-written profile files after the fixture closes.
    await SafeFileSystem.RetrySharingViolationAsync(() => Directory.Move(root, relocated), default);
    using var reopened = new PortableProfiles(relocated);
    var entry = reopened.Get(id);
    Check(entry.Name == "Road" && entry.Startup && reopened.List.SeparateIcons);
    Check(entry.Connection!.Sources!.Single().Folder == box.At("moved/Files/Photos"));
    Check(entry.Connection.Policy == new SyncPolicy(SyncMode.Backup, SyncTiming.Interval, 37, true));
    using var moved = new SyncSession(entry.Connection!, reopened.State(id));
    Check(await File.ReadAllTextAsync(Path.Combine(entry.Connection!.Folder, "keep")) == "original");
}

static async Task TestParallelProfiles()
{
    using var box = new TestDirectory();
    async Task Run(string name)
    {
        var remote = box.At(name + ".git");
        await Git("init", "--bare", "--initial-branch=gitdrive", remote);
        using var session = Device(box, name, remote);
        var folder = box.At(name + "-visible");
        await File.WriteAllTextAsync(Path.Combine(folder, "same.txt"), name);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var worker = new SyncWorker(session.Engine, folder, TimeSpan.FromMinutes(10), session.Storage);
        worker.StatusChanged += status =>
        {
            if (status.IsError) done.TrySetException(new IOException(status.Message));
            if (status.Result is not null) done.TrySetResult();
        };
        worker.Start();
        await done.Task.WaitAsync(TimeSpan.FromMinutes(2));
        Check(await Git("--git-dir", remote, "show", "gitdrive:same.txt") == name);
    }
    await Task.WhenAll(Run("one"), Run("two"));
}

static async Task TestIndexLock()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = Device(box, "a", remote);
    var visible = box.At("a-visible/keep.txt");
    await File.WriteAllTextAsync(visible, "original");
    await session.Engine.SyncAsync();
    var head = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    var path = box.At("a-state/repository/.git/index.lock");
    await File.WriteAllTextAsync(path, "preserve");
    await Throws<IOException>(() => session.Engine.SyncAsync());
    Check(File.Exists(path), "Fresh lock moved");
    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
    using (var held = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        await Throws<IOException>(() => session.Engine.SyncAsync());
    var owner = box.At("a-state/repository.owner");
    var identity = await File.ReadAllTextAsync(owner);
    await File.WriteAllTextAsync(owner, "different");
    await Throws<IOException>(() => session.Engine.SyncAsync());
    await File.WriteAllTextAsync(owner, identity);
    await Throws<IOException>(() => new GitRepository(box.At("a-state/repository"), remote, "gitdrive").RefreshAsync(default));
    Check(await File.ReadAllTextAsync(path) == "preserve", "Unleased cache modified");
    if (OperatingSystem.IsWindows())
    {
        await session.Engine.SyncAsync();
        Check(!File.Exists(path));
        var archived = Directory.GetFiles(Path.GetDirectoryName(path)!, "index.lock.orphan-*").Single();
        Check(await File.ReadAllTextAsync(archived) == "preserve");
        await File.WriteAllBytesAsync(path, []);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        await session.Engine.SyncAsync();
        Check(!File.Exists(path) && File.Exists(archived));
    }
    Check(await File.ReadAllTextAsync(visible) == "original");
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == head);
}

static async Task TestReinitialize()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("visible"));
    using (var session = new SyncSession(profile, box.At("state"), true))
    {
        await File.WriteAllTextAsync(box.At("visible/keep.txt"), "keep original bytes");
        await session.Engine.SyncAsync();
        await Throws<IOException>(() => ProfileMaintenance.ReinitializeAsync(profile, box.At("state"), allowLocalRemoteForTests: true));
    }
    await JsonFiles.WriteAsync(box.At("state/settings.json"), profile);
    await File.WriteAllTextAsync(box.At("state/baseline.json"), "{\"format\":\"gitdrive\",\"version\":1,\"files\":{}}");
    var original = await Hashing.FileAsync(box.At("visible/keep.txt"));
    var binding = await File.ReadAllTextAsync(box.At("state/binding.json"));
    var settings = await File.ReadAllTextAsync(box.At("state/settings.json"));
    var before = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    using (var held = new FileStream(box.At("state/baseline.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        await Throws<IOException>(() => ProfileMaintenance.ReinitializeAsync(profile, box.At("state"), allowLocalRemoteForTests: true));
    Check(Directory.Exists(box.At("state/repository/.git")) && File.Exists(box.At("state/repository.owner")), "A failed move must restore prior state");
    var reset = await ProfileMaintenance.ReinitializeAsync(profile, box.At("state"), allowLocalRemoteForTests: true);
    Check(reset.ArchivedItems == 5 && Directory.Exists(Path.Combine(reset.BackupDirectory, "repository", ".git")));
    Check(File.Exists(Path.Combine(reset.BackupDirectory, "hash-cache.json")) && !File.Exists(box.At("state/hash-cache.json")),
        "Re-initialization must archive the old hash cache with the baseline");
    Check(File.Exists(Path.Combine(reset.BackupDirectory, "baseline.json")) && !File.Exists(box.At("state/baseline.json")));
    Check(await Hashing.FileAsync(box.At("visible/keep.txt")) == original);
    Check(await File.ReadAllTextAsync(box.At("state/binding.json")) == binding && await File.ReadAllTextAsync(box.At("state/settings.json")) == settings);
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == before, "Re-initialize itself must not write remote history");
    using (var session = new SyncSession(profile, box.At("state"), true)) await session.Engine.SyncAsync();
    Check((await JsonFiles.ReadAsync<Manifest>(box.At("state/baseline.json"))).Version == 2);
    Check(await Hashing.FileAsync(box.At("visible/keep.txt")) == original);
}
static async Task TestHistoryReset()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await File.WriteAllTextAsync(box.At("a-visible/note"), "first version");
    await a.Engine.SyncAsync();
    await File.WriteAllTextAsync(box.At("a-visible/note"), "second version");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    await File.WriteAllTextAsync(box.At("a-visible/note"), "unsynced local edit");
    await File.WriteAllTextAsync(box.At("a-visible/added"), "unsynced addition");
    await File.WriteAllTextAsync(box.At("b-visible/note"), "concurrent remote edit");
    await b.Engine.SyncAsync();
    var old = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    await Git("--git-dir", remote, "update-ref", "refs/heads/other", old);
    await Git("--git-dir", remote, "update-ref", "refs/tags/archive", old);
    var preview = await a.Engine.PrepareHistoryResetAsync();
    Check(preview.Files == 3 && preview.Conflicts == 1 && preview.PreviousCommits >= 3);
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == old, "Preparation must never push");
    await Throws<ArgumentException>(() => a.Engine.ApplyHistoryResetAsync(preview.Id, "wrong branch"));
    await a.Engine.ApplyHistoryResetAsync(preview.Id, "gitdrive");
    Check(await Git("--git-dir", remote, "rev-list", "--count", "gitdrive") == "1");
    Check((await Git("--git-dir", remote, "rev-list", "--parents", "-n", "1", "gitdrive")).Split(' ').Length == 1);
    Check(await Git("--git-dir", remote, "rev-parse", "refs/heads/other") == old && await Git("--git-dir", remote, "rev-parse", "refs/tags/archive") == old);
    Check(await File.ReadAllTextAsync(box.At("a-visible/note")) == "concurrent remote edit");
    Check(await File.ReadAllTextAsync(Directory.GetFiles(box.At("a-visible"), "*conflict*").Single()) == "unsynced local edit");
    Check(await File.ReadAllTextAsync(box.At("a-visible/added")) == "unsynced addition");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(await Git("--git-dir", remote, "rev-list", "--count", "gitdrive") == "1", "No-op reconnect must not reintroduce old history");
}
static async Task TestHistoryResetGuards()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await File.WriteAllTextAsync(box.At("a-visible/note"), "base");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    var preview = await a.Engine.PrepareHistoryResetAsync();
    await File.WriteAllTextAsync(box.At("b-visible/peer"), "peer update");
    await b.Engine.SyncAsync();
    var current = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    await Throws<IOException>(() => a.Engine.ApplyHistoryResetAsync(preview.Id, "gitdrive"));
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == current, "The exact lease must reject a newer remote");
    await Throws<InvalidOperationException>(() => a.Engine.ApplyHistoryResetAsync(preview.Id, "gitdrive"));
    preview = await a.Engine.PrepareHistoryResetAsync();
    await File.WriteAllTextAsync(box.At("a-visible/note"), "edited after review");
    await Throws<IOException>(() => a.Engine.ApplyHistoryResetAsync(preview.Id, "gitdrive"));
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == current);
    Check(await File.ReadAllTextAsync(box.At("a-visible/note")) == "edited after review");
    preview = await a.Engine.PrepareHistoryResetAsync();
    await Git("--git-dir", remote, "config", "receive.denyNonFastForwards", "true");
    await Throws<IOException>(() => a.Engine.ApplyHistoryResetAsync(preview.Id, "gitdrive"));
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == current, "Server rejection must preserve the remote head");
}

static async Task TestGitAccounts()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("a-visible"), GitUsername: "first-account");
    using (var a = new SyncSession(profile, box.At("a-state"), true)) await a.Engine.SyncAsync();
    Check(await Git("-C", box.At("a-state/repository"), "config", "--local", "--get", "credential.username") == "first-account");
    using (var b = new SyncSession(new(remote, "gitdrive", box.At("b-visible"), GitUsername: "second-account"), box.At("b-state"), true))
        await b.Engine.SyncAsync();
    Check(await Git("-C", box.At("b-state/repository"), "config", "--local", "--get", "credential.username") == "second-account");
    Check(await Git("-C", box.At("a-state/repository"), "config", "--local", "--get", "credential.username") == "first-account");
    var baseline = await File.ReadAllTextAsync(box.At("a-state/baseline.json"));
    using (var a = new SyncSession(profile with { GitUsername = "replacement-account" }, box.At("a-state"), true)) await a.Engine.SyncAsync();
    Check(await Git("-C", box.At("a-state/repository"), "config", "--local", "--get", "credential.username") == "replacement-account");
    Check(await File.ReadAllTextAsync(box.At("a-state/baseline.json")) == baseline, "Changing authentication must preserve the baseline");
    using (var a = new SyncSession(profile with { GitUsername = null }, box.At("a-state"), true)) await a.Engine.SyncAsync();
    Check(!(await Git("-C", box.At("a-state/repository"), "config", "--local", "--list")).Contains("credential.username="), "Clearing selection must restore default credential selection");
    await JsonFiles.WriteAsync(box.At("old-settings.json"), new Dictionary<string, object>
    { ["remoteUrl"] = "https://github.com/example/storage.git", ["branch"] = "gitdrive", ["folder"] = box.At("old-visible"), ["pollSeconds"] = 60 });
    var old = await JsonFiles.ReadAsync<SyncProfile>(box.At("old-settings.json"));
    Check(old.GitUsername is null, "Existing settings must load without a selected account");
    await JsonFiles.WriteAsync(box.At("new-settings.json"), old with { GitUsername = "selected-account" });
    Check((await JsonFiles.ReadAsync<SyncProfile>(box.At("new-settings.json"))).GitUsername == "selected-account");
}
static async Task TestReadableRepository()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var device = Device(box, "a", remote);
    await device.Engine.SyncAsync();
    Directory.CreateDirectory(box.At("a-visible/Documents"));
    Directory.CreateDirectory(box.At("a-visible/objects"));
    await File.WriteAllTextAsync(box.At("a-visible/Documents/note.txt"), "readable directly");
    await File.WriteAllTextAsync(box.At("a-visible/manifest.json"), "an ordinary user file");
    await File.WriteAllTextAsync(box.At("a-visible/objects/readme.txt"), "user objects folder");
    await File.WriteAllTextAsync(box.At("a-visible/.gitignore"), "ignored.txt\n.gitdrive/\n");
    await File.WriteAllTextAsync(box.At("a-visible/ignored.txt"), "must still sync");
    await File.WriteAllTextAsync(box.At("a-visible/.gitattributes"), "payload.blocked filter=gitdrive_test_forbidden_filter\n");
    await File.WriteAllTextAsync(box.At("a-visible/payload.blocked"), "keep these bytes\n");
    await Git("-C", box.At("a-state/repository"), "config", "filter.gitdrive_test_forbidden_filter.clean", "gitdrive-command-that-must-not-run");
    await Git("-C", box.At("a-state/repository"), "config", "filter.gitdrive_test_forbidden_filter.smudge", "gitdrive-command-that-must-not-run");
    await Git("-C", box.At("a-state/repository"), "config", "filter.gitdrive_test_forbidden_filter.required", "true");
    await device.Engine.SyncAsync();
    await Git("-c", "core.autocrlf=false", "clone", "--branch", "gitdrive", remote, box.At("ordinary-clone"));
    Check(await File.ReadAllTextAsync(box.At("ordinary-clone/Documents/note.txt")) == "readable directly");
    Check(await File.ReadAllTextAsync(box.At("ordinary-clone/manifest.json")) == "an ordinary user file");
    Check(await File.ReadAllTextAsync(box.At("ordinary-clone/objects/readme.txt")) == "user objects folder");
    Check(await File.ReadAllTextAsync(box.At("ordinary-clone/ignored.txt")) == "must still sync");
    Check(await Hashing.FileAsync(box.At("ordinary-clone/payload.blocked")) == await Hashing.FileAsync(box.At("a-visible/payload.blocked")));
    Check(!Directory.Exists(box.At("ordinary-clone/.gitdrive/archives")), "Small files must not create archived/hashed copies in Git");
    File.Delete(box.At("ordinary-clone/Documents/note.txt"));
    await File.WriteAllTextAsync(box.At("ordinary-clone/ignored.txt"), "edited using ordinary Git");
    await File.WriteAllTextAsync(box.At("ordinary-clone/added.txt"), "added using ordinary Git");
    await Git("-C", box.At("ordinary-clone"), "add", "--all");
    await Git("-C", box.At("ordinary-clone"), "-c", "user.name=Tests", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false", "commit", "-m", "ordinary Git changes");
    await Git("-C", box.At("ordinary-clone"), "push", "origin", "gitdrive");
    await device.Engine.SyncAsync();
    Check(!File.Exists(box.At("a-visible/Documents/note.txt")));
    Check(await File.ReadAllTextAsync(box.At("a-visible/ignored.txt")) == "edited using ordinary Git");
    Check(await File.ReadAllTextAsync(box.At("a-visible/added.txt")) == "added using ordinary Git");
}
static async Task TestStandaloneRecovery()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var store = new ObjectStore(box.At("cache/repository"), box.At("cache/staging"));
    var repository = new GitRepository(box.At("cache/repository"), remote, "gitdrive", contentStore: store);
    await repository.RefreshAsync(default);
    await File.WriteAllTextAsync(box.At("small.txt"), "usable without the app");
    var small = await store.CaptureAsync(box.At("small.txt"), await Hashing.FileAsync(box.At("small.txt")), default);
    using (var largeFile = File.Create(box.At("large.bin"))) largeFile.SetLength(80_000_001);
    var large = await store.CaptureAsync(box.At("large.bin"), await Hashing.FileAsync(box.At("large.bin")), default);
    // Two small valid fragments exercise standalone numeric concatenation without an 80 MB Git pack.
    var compressed = await File.ReadAllBytesAsync(ObjectStore.PartPath(store.ObjectDirectory(large.Sha256), 0));
    var pieces = new[] { compressed[..(compressed.Length / 2)], compressed[(compressed.Length / 2)..] };
    var partInfo = new List<PartInfo>();
    for (var i = 0; i < pieces.Length; i++)
    {
        await File.WriteAllBytesAsync(ObjectStore.PartPath(store.ObjectDirectory(large.Sha256), i), pieces[i]);
        partInfo.Add(new(pieces[i].Length, Convert.ToHexStringLower(SHA256.HashData(pieces[i]))));
    }
    large = large with { Parts = partInfo };
    await JsonFiles.WriteAsync(Path.Combine(store.ObjectDirectory(large.Sha256), "entry.json"), large);
    var manifest = new Manifest();
    manifest.Files["Documents/readme.txt"] = small;
    manifest.Files["Large/recording.bin"] = large;
    Check(await repository.PublishAsync(manifest, default));
    await Git("clone", "--branch", "gitdrive", remote, box.At("clone"));
    Check(!File.Exists(box.At("clone/Large/recording.bin")));
    Check(File.Exists(box.At("clone/" + RepositoryLayout.PartPath(large, 0))) && File.Exists(box.At("clone/" + RepositoryLayout.PartPath(large, 1))));
    var script = box.At("clone/.gitdrive/restore.ps1");
    await Recover(script, box.At("recovered"));
    Check(await File.ReadAllTextAsync(box.At("recovered/Documents/readme.txt")) == "usable without the app");
    Check(await Hashing.FileAsync(box.At("recovered/Large/recording.bin")) == large.Fingerprint);
    await Throws<IOException>(() => Recover(script, box.At("recovered")));
    await Throws<IOException>(() => Recover(script, box.At("clone/unsafe-output")));
    var firstPart = box.At("clone/" + RepositoryLayout.PartPath(large, 0));
    using (var corrupt = new FileStream(firstPart, FileMode.Open, FileAccess.ReadWrite)) corrupt.WriteByte(0);
    await Throws<IOException>(() => Recover(script, box.At("corrupt-output")));
    Check(!File.Exists(box.At("corrupt-output/Large/recording.bin")));
    var malicious = new Manifest();
    malicious.Files["../escaped.bin"] = large;
    await JsonFiles.WriteAsync(box.At("clone/.gitdrive/manifest.json"), malicious);
    await Throws<IOException>(() => Recover(script, box.At("unsafe-manifest-output")));
    Check(!File.Exists(box.At("escaped.bin")));
}
static async Task Recover(string script, string destination)
{
    var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in new[] { "-NoProfile", "-File", script, "-Destination", destination }) start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    await output;
    var detail = await error;
    if (process.ExitCode != 0) throw new IOException(detail);
}
static async Task TestGitAccessErrors()
{
    const string remote = "https://github.com/example/storage.git";
    foreach (var error in new[] { "remote: Repository not found.", "fatal: Authentication failed", "fatal: could not read Username: terminal prompts disabled", "The requested URL returned error: 403" })
    {
        var message = GitErrorMessages.Describe("ls-remote", remote, "selected-account", error);
        Check(message.Contains("selected-account") && message.Contains("lacks access") && message.Contains("Sign in to GitHub"));
    }
    Check(GitErrorMessages.Describe("fetch", remote, null, "Repository not found").Contains("default saved account"));
    Check(GitErrorMessages.Describe("push", remote, null, "quota exceeded").Contains("Options → Storage"), "Quota rejections should direct users to storage tools");
    Check(GitErrorMessages.Describe("push", remote, null, "connection reset").Contains("connection reset"), "Unrelated errors must retain their details");
    Check(!GitErrorMessages.Describe("fetch", "https://gitlab.example/repo.git", null, "Authentication failed").Contains("Sign in to GitHub"));
    GitHubAuthentication.ValidateUsername("valid-account");
    foreach (var invalid in new[] { "-option", "user@example.com", "name:password", "name\nvalue", "ghp_not_a_username", new string('a', 40) })
        await Throws<ArgumentException>(() => { GitHubAuthentication.ValidateUsername(invalid); return Task.CompletedTask; });
    Check(!GitHubAuthentication.IsSupportedRemote("https://github.com.example/repo.git"));
    Check(!GitHubAuthentication.IsSupportedRemote("git@github.com:example/repo.git"));
}

static Fingerprint Finger(string text) => new(Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))), System.Text.Encoding.UTF8.GetByteCount(text));
static FileEntry Entry(string text)
{
    var f = Finger(text);
    return new(f.Sha256, f.Length, "raw", [new(f.Length, f.Sha256)]);
}
static Manifest ManifestOf(params (string Path, string Content)[] files)
{
    var result = new Manifest();
    foreach (var (path, text) in files) result.Files.Add(path, Entry(text));
    return result;
}
static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
static async Task Throws<T>(Func<Task> run) where T : Exception
{
    try { await run(); } catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}
static async Task TestIncremental()
{
    using var box = new TestDirectory();
    var root = box.At("visible");
    var cache = new HashCache(box.At("hash-cache.json"));
    var files = new LocalWorkspace(root, true) { Cache = cache };
    var path = box.At("visible/doc");
    File.WriteAllText(path, "old");
    var baseTree = ManifestOf(("doc", "old"));
    await files.ScanForSyncAsync(baseTree, baseTree, true, default);
    cache = new HashCache(box.At("hash-cache.json"));
    files = new LocalWorkspace(root) { Cache = cache };
    await files.ScanForSyncAsync(baseTree, baseTree, false, default);
    Check(cache.Hits == 1);
    var modified = File.GetLastWriteTimeUtc(path);
    File.WriteAllText(path, "new");
    File.SetLastWriteTimeUtc(path, modified);
    var results = await files.ScanForSyncAsync(baseTree, new(), false, default);
    Check(cache.Hits == 0 && results["doc"] == Finger("new"), "Remote deletion must force fresh hash");
    await files.ScanForSyncAsync(baseTree, baseTree, false, default);
    Check(cache.Hits == 0);
    files.Invalidate("doc");
    var newer = ManifestOf(("doc", "new"));
    await files.ScanForSyncAsync(newer, newer, false, default);
    Check(cache.Hits == 0);
    await files.ScanForSyncAsync(newer, newer, true, default);
    Check(cache.Hits == 0);
    if (OperatingSystem.IsWindows())
    {
        using var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        var read = Hashing.FileAsync(path);
        await Task.Delay(120);
        held.Dispose();
        Check(await read == Finger("new"));
    }
}

static async Task TestJournal()
{
    using var box = new TestDirectory();
    var dir = box.At("a-state");
    Directory.CreateDirectory(dir);
    var budget = new SyncJournal(dir, box.At("a-visible")) { Available = _ => 18_000_000 };
    await Throws<SpaceException>(() => Task.Run(() => budget.CheckSpace([new("Upload", "doc", 2_000_000)])));
    var staging = box.At("a-state/staging");
    Directory.CreateDirectory(staging);
    var spool = SpoolCleanup.Create(staging, "capture-");
    Directory.CreateDirectory(spool);
    File.WriteAllText(Path.Combine(spool, "part-000001.bin"), "stale");
    var other = Path.Combine(staging, "restore-" + Guid.NewGuid().ToString("N"));
    File.WriteAllText(other, "unowned");
    var unexpected = SpoolCleanup.Create(staging, "cache-");
    Directory.CreateDirectory(unexpected);
    File.WriteAllText(Path.Combine(unexpected, "personal"), "keep");
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using (var first = Device(box, "a", remote))
    {
        Check(!Directory.Exists(spool) && File.Exists(other) && File.Exists(Path.Combine(unexpected, "personal")));
        File.WriteAllText(box.At("a-visible/note"), "before");
        await first.Engine.SyncAsync();
        var journal = first.Engine.Journal!;
        Check(!journal.Interrupted);
        await journal.BeginAsync(default);
        await journal.CheckpointAsync(SyncPhase.Apply, default);
    }
    File.WriteAllText(box.At("a-visible/note"), "after");
    using var next = Device(box, "a", remote);
    Check(next.Engine.Journal!.Interrupted);
    await next.Engine.SyncAsync(incremental: true);
    Check(!next.Engine.Journal.Interrupted && await Git("--git-dir", remote, "show", "gitdrive:note") == "after");
}

static async Task TestScheduled()
{
    using var box = new TestDirectory();
    var path = box.At("settings.json");
    await JsonFiles.WriteAsync(path, new SyncPolicy());
    var schedule = new SyncPolicy(Timing: SyncTiming.Interval, IntervalMinutes: 1);
    Task save;
    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        save = JsonFiles.WriteAsync(path, schedule);
        await Task.Delay(150);
    }
    await save;
    Check(await JsonFiles.ReadAsync<SyncPolicy>(path) == schedule);

    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = new SyncSession(new(remote, "gitdrive", box.At("local"), Policy: schedule), box.At("state"), true);
    await using var worker = new SyncWorker(session.Engine, box.At("local"), TimeSpan.FromSeconds(1));
    var synced = new TaskCompletionSource();
    var timer = Stopwatch.StartNew();
    worker.StatusChanged += status =>
    {
        if (status.Result != null) synced.TrySetResult();
        if (status.IsError) synced.TrySetException(new Exception(status.Message));
    };
    worker.Start();
    await File.WriteAllTextAsync(box.At("local/example"), "scheduled");
    await synced.Task.WaitAsync(TimeSpan.FromMinutes(2));
    Check(timer.Elapsed >= TimeSpan.FromSeconds(59));
}

static async Task TestManual()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = new SyncSession(new(remote, "gitdrive", box.At("local"), Policy: new(Timing: SyncTiming.Manual)), box.At("state"), true);
    await using var worker = new SyncWorker(session.Engine, box.At("local"), TimeSpan.FromSeconds(1));
    var ready = new TaskCompletionSource();
    var synced = new TaskCompletionSource();
    worker.StatusChanged += status =>
    {
        if (status.Message.StartsWith("Manual only", StringComparison.Ordinal)) ready.TrySetResult();
        if (status.Result != null) synced.TrySetResult();
    };
    worker.Start();
    await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
    await File.WriteAllTextAsync(box.At("local/test"), "manual");
    worker.SetConnectivity(true);
    await Task.Delay(1500);
    Check(!File.Exists(box.At("state/baseline.json")));
    worker.RequestSync();
    await synced.Task.WaitAsync(TimeSpan.FromSeconds(60));
}

static async Task TestModes()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    Directory.CreateDirectory(box.At("extra/deep"));
    await File.WriteAllTextAsync(box.At("extra/deep/example.txt"), "extra");
    await File.WriteAllTextAsync(box.At("extra/deep/private.bin"), "skip");
    var profile = new SyncProfile(remote, "gitdrive", box.At("main"));
    using (var seed = new SyncSession(profile, box.At("state"), true))
    {
        await File.WriteAllTextAsync(box.At("main/keep.txt"), "keep");
        await seed.Engine.SyncAsync();
    }
    File.Delete(box.At("main/keep.txt"));
    var backup = profile with { Policy = new(SyncMode.Backup, Preview: true, Folders: "Docs/deep", Includes: "*.txt"),
        Sources = [new("Docs", box.At("extra"))] };
    using (var sender = new SyncSession(backup, box.At("state"), true))
    {
        Guid approval;
        try { await sender.Engine.SyncAsync(); throw new Exception("No preview"); }
        catch (ReviewRequiredException e) { approval = e.Review.Id; Check(e.Review.Changes.Length == 1); }
        await File.WriteAllTextAsync(box.At("extra/deep/example.txt"), "changed");
        await Throws<ReviewRequiredException>(() => sender.Engine.SyncAsync(approval: approval));
        await Approve(sender);
        Check(!File.Exists(box.At("main/keep.txt")));
    }
    var retired = await new JsonSyncState(box.At("state/baseline.json")).LoadAsync(default);
    Check(!retired.Files.ContainsKey("Docs/deep/example.txt"));
    using (var sender = new SyncSession(backup with { Policy = new(SyncMode.Backup, Includes: "*.txt") }, box.At("state"), true))
    {
        await File.WriteAllTextAsync(box.At("extra/deep/example.txt"), "new backup");
        await sender.Engine.SyncAsync();
        Check(!File.Exists(box.At("main/keep.txt")));
    }
    var receiver = profile with { Folder = box.At("dest"), Policy = new(SyncMode.Download) };
    var head = await Git("-C", remote, "rev-parse", "HEAD");
    using (var download = new SyncSession(receiver, box.At("other"), true))
    {
        await File.WriteAllTextAsync(box.At("dest/extra"), "local");
        await File.WriteAllTextAsync(box.At("dest/keep.txt"), "original");
        await Approve(download);
        Check(File.Exists(box.At("dest/extra")) && await File.ReadAllTextAsync(box.At("dest/keep.txt")) == "keep");
        Check(await File.ReadAllTextAsync(box.At("dest/Docs/deep/example.txt")) == "new backup");
        Check(!File.Exists(box.At("dest/Docs/deep/private.bin")));
        Check(File.ReadAllText(Directory.GetFiles(box.At("other/recovery-backups"), "keep.txt", SearchOption.AllDirectories).Single()) == "original");
    }
    using (var mirror = new SyncSession(receiver with { Policy = new(SyncMode.MirrorToLocal) }, box.At("other"), true))
    {
        await Approve(mirror);
        Check(!File.Exists(box.At("dest/extra")));
        Check(head == await Git("-C", remote, "rev-parse", "HEAD"));
    }
    using var send = new SyncSession(profile with { Policy = new(SyncMode.MirrorToRemote) }, box.At("state"), true);
    await File.WriteAllTextAsync(box.At("main/new"), "mirror");
    await Approve(send);
    Check(!(await Git("-C", remote, "ls-tree", "-r", "--name-only", "HEAD")).Contains("keep.txt"));
}

static async Task TestLifecycle()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var session = Device(box, "a", remote);
    await using var worker = new SyncWorker(session.Engine, box.At("a-visible"), TimeSpan.FromMinutes(5));
    var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var offline = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var synced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    worker.StatusChanged += value =>
    {
        if (value.Message.Contains("Waiting for resume")) paused.TrySetResult();
        if (value.Offline) offline.TrySetResult();
        if (value.Result is not null) synced.TrySetResult();
    };
    worker.SetSuspended(true);
    worker.Start();
    await paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
    worker.SetConnectivity(false);
    worker.SetSuspended(false);
    await offline.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Check(!synced.Task.IsCompleted);
    worker.SetConnectivity(true);
    await synced.Task.WaitAsync(TimeSpan.FromSeconds(90));
}

static async Task TestVisibility()
{
    using var box = new TestDirectory();
    var local = new Dictionary<string, Fingerprint> { ["doc"] = Finger("mine") };
    var remote = ManifestOf(("doc", "theirs"));
    var plan = MergePlanner.Plan(new(), local, remote);
    var monitor = new SyncMonitor();
    monitor.Plan(plan, local, remote);
    Check(monitor.Pending.Any(c => c.Action == "Upload") && monitor.Pending.Any(c => c.Action == "Download"));
    var item = plan.Reviews.Single();
    foreach (var choice in Enum.GetValues<ConflictChoice>())
    {
        var name = choice.ToString();
        using var session = Device(box, name, box.At("offline"));
        await session.Conflicts.RecordAsync(plan.Reviews, default);
        var root = box.At(name + "-visible");
        var original = Path.Combine(root, item.Path);
        var copy = Path.Combine(root, item.Copy!);
        File.WriteAllText(original, "theirs");
        File.WriteAllText(copy, "new edit");
        await Throws<IOException>(() => session.ResolveAsync(item, ConflictChoice.Remote));
        Check(File.ReadAllText(copy) == "new edit");
        File.WriteAllText(copy, "mine");
        var backup = await session.ResolveAsync(item, choice);
        Check(File.ReadAllText(original) == (choice == ConflictChoice.Local ? "mine" : "theirs"));
        Check(File.Exists(copy) == (choice == ConflictChoice.Both));
        if (choice != ConflictChoice.Both) Check(File.ReadAllText(Path.Combine(backup!, "doc")) == "theirs");
        Check((await session.Conflicts.ReadAsync()).Count == 0);
    }
    var history = new ActivityHistory(box.At("log"));
    history.Append(SyncEventKind.Conflict, new(5, 1, DateTimeOffset.Now));
    history.Load();
    Check(history.Search("CONFLICT").Length == 1 && history.Search("doc").Length == 0);
}

static Task TestMerge()
{
    var empty = new Dictionary<string, Fingerprint>();
    var a = new Dictionary<string, Fingerprint> { ["note.txt"] = Finger("a") };
    var b = new Dictionary<string, Fingerprint> { ["note.txt"] = Finger("b") };
    var baseline = ManifestOf(("note.txt", "a"));
    Check(MergePlanner.Plan(new(), a, new()).Files["note.txt"].Fingerprint == Finger("a"));
    Check(MergePlanner.Plan(baseline, a, new()).Files.Count == 0, "Remote deletion should propagate");
    Check(MergePlanner.Plan(baseline, empty, baseline).Files.Count == 0, "Local deletion should propagate");
    Check(MergePlanner.Plan(baseline, b, baseline).Files["note.txt"].Fingerprint == Finger("b"));
    var conflict = MergePlanner.Plan(baseline, b, ManifestOf(("note.txt", "c")));
    Check(conflict.Conflicts == 1 && conflict.Files.Count == 2);
    Check(conflict.Files["note.txt"].Fingerprint == Finger("c"));
    var copy = conflict.Files.Single(x => x.Key != "note.txt");
    Check(copy.Value.SourcePath == "note.txt" && copy.Value.Fingerprint == Finger("b"));
    var retryRemote = ManifestOf(("note.txt", "c"));
    retryRemote.Files[copy.Key] = Entry("b");
    Check(MergePlanner.Plan(baseline, b, retryRemote).Files.Count == 2, "Recovery must reuse a deterministic conflict name");
    Check(MergePlanner.Plan(baseline, b, new()).Files["note.txt"].Fingerprint == Finger("b"), "Edits survive remote delete");
    Check(MergePlanner.Plan(baseline, empty, ManifestOf(("note.txt", "c"))).Files["note.txt"].Fingerprint == Finger("c"), "Remote edits survive local delete");
    return Task.CompletedTask;
}
static async Task TestValidation()
{
    foreach (var path in new[] { "../secret", "/absolute", "a\\b", "a/../b", "CON.txt", "file.", "AUX", "a:b", ".git/config", "folder//file", "bad\0name", "COM¹.txt" })
        await Throws<InvalidDataException>(() => { PathRules.Validate(path); return Task.CompletedTask; });
    await Throws<InvalidDataException>(() => { ManifestOf(("A.txt", "a"), ("a.txt", "b")).Validate(); return Task.CompletedTask; });
    await Throws<InvalidDataException>(() => { ManifestOf(("a", "a"), ("a/b", "b")).Validate(); return Task.CompletedTask; });
    await Throws<InvalidDataException>(() => { new Manifest { Version = 99 }.Validate(); return Task.CompletedTask; });
    await Throws<InvalidDataException>(() => { new Manifest { Version = 1 }.Validate(); return Task.CompletedTask; });
    await Throws<InvalidDataException>(() => { ManifestOf((".gitdrive/user.txt", "reserved")).Validate(); return Task.CompletedTask; });
    using var box = new TestDirectory();
    var profile = new SyncProfile("https://user:token@example.com/repo.git", "gitdrive", box.At("visible"));
    await Throws<ArgumentException>(() => { profile.Validate(box.At("state")); return Task.CompletedTask; });
    await Throws<ArgumentException>(() => { (profile with { RemoteUrl = "ssh://user:token@example.com/repo.git" }).Validate(box.At("state")); return Task.CompletedTask; });
    await Throws<ArgumentException>(() => { (profile with { RemoteUrl = "https://example.com/repo.git", Folder = box.Path }).Validate(box.At("state")); return Task.CompletedTask; });
}
static async Task TestStorage()
{
    using var box = new TestDirectory();
    var store = new ObjectStore(box.At("repo"), box.At("staging"));
    var source = box.At("source.bin");
    var random = new Random(173);
    var buffer = new byte[128 * 1024];
    await using (var stream = File.Create(source))
    {
        long remaining = StorageFormat.CompressionThreshold;
        while (remaining > 0)
        {
            random.NextBytes(buffer);
            var count = (int)Math.Min(buffer.Length, remaining);
            await stream.WriteAsync(buffer.AsMemory(0, count));
            remaining -= count;
        }
    }
    var rawFingerprint = await Hashing.FileAsync(source);
    var raw = await store.CaptureAsync(source, rawFingerprint, default);
    Check(raw.Encoding == "raw" && raw.Parts.Count == 1 && raw.Parts[0].Length == 80_000_000, "Exactly 80 MB must remain raw");
    await store.RestoreAsync(raw, box.At("raw-restored"), default);
    Check(await Hashing.FileAsync(box.At("raw-restored")) == rawFingerprint);
    await using (var stream = new FileStream(source, FileMode.Append)) stream.WriteByte(42);
    var original = await Hashing.FileAsync(source);
    var split = await store.CaptureAsync(source, original, default);
    Check(split.Encoding == "gzip" && split.Parts.Count >= 2);
    Check(split.Parts.All(p => p.Length <= 50_000_000) && split.Parts[0].Length == 50_000_000, "Every actual stored part must respect 50 MB");
    await store.RestoreAsync(split, box.At("restored"), default);
    Check(await Hashing.FileAsync(box.At("restored")) == original);
    using (var corrupt = new FileStream(ObjectStore.PartPath(store.ObjectDirectory(split.Sha256), 0), FileMode.Open, FileAccess.ReadWrite))
    { var first = corrupt.ReadByte(); corrupt.Position = 0; corrupt.WriteByte((byte)(first ^ 255)); }
    await Throws<InvalidDataException>(() => store.RestoreAsync(split, box.At("corrupt-result"), default));
    var empty = box.At("empty");
    await File.WriteAllBytesAsync(empty, []);
    var emptyEntry = await store.CaptureAsync(empty, await Hashing.FileAsync(empty), default);
    await store.RestoreAsync(emptyEntry, box.At("empty-restored"), default);
    Check(new FileInfo(box.At("empty-restored")).Length == 0);
    var zeros = box.At("zeros");
    using (var stream = File.Create(zeros)) stream.SetLength(80_001_024);
    var compressible = await store.CaptureAsync(zeros, await Hashing.FileAsync(zeros), default);
    Check(compressible.Parts.Count == 1 && compressible.Parts[0].Length < 100_000, "Compression must happen before splitting");
    await Throws<InvalidDataException>(() => store.RestoreAsync(compressible with { Length = 80_000_001 }, box.At("bounded-output"), default));
}
static async Task TestConcurrentEdit()
{
    using var box = new TestDirectory();
    var workspace = new LocalWorkspace(box.At("visible"), createIfMissing: true);
    await File.WriteAllTextAsync(box.At("visible/note.txt"), "before");
    var snapshot = await workspace.ScanAsync(default);
    var content = new CallbackContent(async destination =>
    {
        await File.WriteAllTextAsync(destination, "remote");
        await File.WriteAllTextAsync(box.At("visible/note.txt"), "edited while downloading");
    });
    await Throws<IOException>(() => workspace.ApplyAsync(ManifestOf(("note.txt", "remote")), snapshot, content, default));
    Check(await File.ReadAllTextAsync(box.At("visible/note.txt")) == "edited while downloading");
    Check(Directory.GetFiles(workspace.Root).Length == 1, "Temporary files should be cleaned up");
}
static async Task TestFailedDownload()
{
    using var box = new TestDirectory();
    var workspace = new LocalWorkspace(box.At("visible"), createIfMissing: true);
    await File.WriteAllTextAsync(box.At("visible/deleted-remotely.txt"), "keep until the whole download validates");
    var snapshot = await workspace.ScanAsync(default);
    var content = new CallbackContent(_ => throw new InvalidDataException("corrupt remote part"));
    await Throws<InvalidDataException>(() => workspace.ApplyAsync(ManifestOf(("incoming.txt", "data")), snapshot, content, default));
    Check(File.Exists(box.At("visible/deleted-remotely.txt")));
}
static async Task Approve(SyncSession device)
{
    try { await device.Engine.SyncAsync(); throw new Exception("Missing deletion review"); }
    catch (ReviewRequiredException ex) { await device.Engine.SyncAsync(approval: ex.Review.Id); }
}

static async Task TestStorageReport()
{
    using var box = new TestDirectory();
    var folder = box.At("visible");
    var profile = new SyncProfile(box.At("unused.git"), "gitdrive", folder, Safety: new(Exclusions: "*.tmp"));
    using var session = new SyncSession(profile, box.At("state"), true);
    Directory.CreateDirectory(box.At("visible/docs"));
    await File.WriteAllTextAsync(box.At("visible/docs/one"), "same");
    await File.WriteAllTextAsync(box.At("visible/two"), "same");
    await File.WriteAllTextAsync(box.At("visible/docs/other"), "diff");
    await File.WriteAllTextAsync(box.At("visible/skip.tmp"), "same");
    var report = await session.Storage.MeasureAsync(default);
    Check(report.Files == 3 && report.LocalBytes == 12 && report.Folders[0] == new FolderUsage("docs/", 2, 8));
    Check(report.ExtraBytes == 4 && report.Duplicates.Single().Paths.SequenceEqual(["docs/one", "two"]));
    var baseline = new Manifest();
    var entry = new FileEntry(new string('f', 64), 80_000_001, "gzip", [new(50_000_000, new string('a',64)), new(2, new string('b',64))]);
    baseline.Files["a"] = baseline.Files["b"] = entry;
    var metrics = StorageReport.Measure(new Dictionary<string, Fingerprint>(), baseline, 1, 0, 0, 0);
    Check(metrics.SnapshotBytes == 50_000_002 && metrics.ArchiveSavings == 29_999_999);
    await Throws<OperationCanceledException>(() => session.Storage.MeasureAsync(new CancellationToken(true)));
}
static async Task TestAudit()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var device = Device(box, "a", remote);
    using (var stream = File.Create(box.At("a-visible/large"))) stream.SetLength(80_000_001);
    var file = box.At("a-visible/note");
    await File.WriteAllTextAsync(file, "safe");
    await device.Engine.SyncAsync();
    var metrics = await device.Storage.MeasureAsync(default);
    Check(metrics.GitObjects > 0 && metrics.RepositoryBytes > metrics.GitObjects && metrics.ArchiveSavings > 0);
    Check(!(await device.Storage.SettingsAsync(default)).Monthly);
    await device.Storage.SetMonthlyAsync(true, default);
    Check((await device.Storage.SettingsAsync(default)).Due(DateTimeOffset.UtcNow));
    var clone = box.At("manual");
    await Git("clone", "--branch", "gitdrive", remote, clone);
    async Task Push()
    {
        await Git("-C", clone, "add", "--all");
        await Git("-C", clone, "-c", "user.name=Tests", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false", "commit", "-m", "Manual update");
        await Git("-C", clone, "push", "origin", "gitdrive");
    }
    await File.WriteAllTextAsync(box.At("manual/note"), "branch edit");
    await Push();
    await File.WriteAllTextAsync(file, "unpublished");
    var audit = await device.Storage.VerifyAsync(default);
    Check(audit.Files == 2 && audit.Archives == 1 && audit.Parts == 1 && audit.LocalChanges == 1 && audit.MetadataChanges == 1);
    var settings = await device.Storage.SettingsAsync(default);
    Check(!settings.Due(audit.CheckedAt) && settings.Due(audit.CheckedAt.AddMonths(1)));
    var part = Directory.GetFiles(box.At("manual/.gitdrive/archives"), "*.000001", SearchOption.AllDirectories).Single();
    await File.WriteAllTextAsync(part, "damaged");
    await Push();
    var head = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    await Throws<InvalidDataException>(() => device.Storage.VerifyAsync(default));
    Check((await device.Storage.SettingsAsync(default)).LastCheck!.Commit == audit.Commit);
    Check(await File.ReadAllTextAsync(file) == "unpublished");
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == head);
    Check(!Directory.EnumerateFiles(box.At("a-state/staging"), "audit-*").Any());
}

static async Task TestRecoveryHistory()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var device = Device(box, "a", remote);
    var file = box.At("a-visible/note.txt");
    var large = box.At("a-visible/big.bin");
    await File.WriteAllTextAsync(file, "first");
    using (var stream = File.Create(large)) stream.SetLength(80_000_001);
    await device.Engine.SyncAsync();
    await File.WriteAllTextAsync(file, "second");
    File.Delete(large);
    await Approve(device);
    var service = device.Recovery;
    var snapshots = await service.OpenAsync(default);
    Check(snapshots.Count == 2);
    Check(snapshots[0].Subject == "GitDrive: synchronize 1 file(s)" &&
        snapshots[1].Subject == "GitDrive: synchronize 2 file(s)", "Each snapshot needs its own Git subject");
    Check((await service.VersionsAsync("note.txt", default)).Count == 2);
    var deleted = (await service.DeletedAsync(DateTimeOffset.Now.AddDays(-30), default)).Single();
    Check(deleted.Path == "big.bin" && deleted.Source == snapshots[1]);
    await service.ExportAsync(deleted.Source, deleted.Path, box.At("export"), default);
    Check(new FileInfo(box.At("export")).Length == 80_000_001);
    await Throws<IOException>(() => service.ExportAsync(snapshots[0], "note.txt", box.At("export"), default));
    await File.WriteAllTextAsync(file, "unsynced");
    var single = await service.PrepareAsync(deleted.Source, deleted.Path, default);
    await service.ApplyAsync(single.Id, default);
    Check(await File.ReadAllTextAsync(file) == "unsynced" && new FileInfo(large).Length == 80_000_001);
    Check(await Git("--git-dir", remote, "show", "gitdrive:note.txt") == "second");
    snapshots = await service.OpenAsync(default);
    Check((await service.DeletedAsync(DateTimeOffset.Now.AddDays(-30), default)).Count == 0);
    var old = await service.PrepareAsync(snapshots[^1], "note.txt", default);
    await File.WriteAllTextAsync(file, "edit after preview");
    await Throws<IOException>(() => service.ApplyAsync(old.Id, default));
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive") == snapshots[0].Id);
    var preview = await service.PrepareAsync(snapshots[^1], null, default);
    Check(await File.ReadAllTextAsync(Path.Combine(preview.Backup!, "note.txt")) == "edit after preview");
    await service.ApplyAsync(preview.Id, default);
    Check(await File.ReadAllTextAsync(file) == "first");
    Check(await Git("--git-dir", remote, "rev-parse", "gitdrive^") == snapshots[0].Id);
    await Throws<InvalidOperationException>(() => service.ApplyAsync(preview.Id, default));
    await device.Engine.SyncAsync();
    Check(await Git("--git-dir", remote, "rev-list", "--count", "gitdrive") == "4");
    var clone = box.At("manual-history");
    await Git("clone", remote, clone);
    const string subject = "Revise field notes: caf\u00e9 & maps";
    foreach (var message in new[] { subject + "\n\nBody on another line.", "" })
        await Git("-C", clone, "-c", "user.name=Tests", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false",
            "commit", "--allow-empty", "--allow-empty-message", "-m", message);
    await Git("-C", clone, "push", "origin", "gitdrive");
    snapshots = await service.OpenAsync(default);
    Check(snapshots.Count == 6 && snapshots[0].Subject == "" && snapshots[1].Subject == subject &&
        snapshots[2].Subject.StartsWith("GitDrive: restore from ", StringComparison.Ordinal), "Empty, Unicode and restore subjects");
}

static async Task TestSafety()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("files"));
    using (var first = new SyncSession(profile, box.At("state"), true))
    {
        await File.WriteAllTextAsync(box.At("files/doc.txt"), "safe");
        await File.WriteAllTextAsync(box.At("files/ignore.tmp"), "published");
        await first.Engine.SyncAsync();
    }
    var options = new SafetyOptions(SuspiciousCount: 1, Exclusions: "*.tmp\ncache");
    using var second = new SyncSession(profile with { Safety = options }, box.At("state"), true);
    await File.WriteAllTextAsync(box.At("files/ignore.tmp"), "private");
    Directory.CreateDirectory(box.At("files/cache"));
    await File.WriteAllTextAsync(box.At("files/cache/a"), "private");
    await second.Engine.SyncAsync();
    Check(await Git("--git-dir", remote, "show", "gitdrive:ignore.tmp") == "published");
    Check(await File.ReadAllTextAsync(box.At("files/ignore.tmp")) == "private");
    Check(!(await Git("--git-dir", remote, "ls-tree", "-r", "--name-only", "gitdrive")).Contains("cache/a"));
    var data = new byte[8192];
    new Random(42).NextBytes(data);
    await File.WriteAllBytesAsync(box.At("files/doc.txt"), data);
    Guid id;
    try { await second.Engine.SyncAsync(); throw new Exception("Missing overwrite guard"); }
    catch (ReviewRequiredException ex) { id = ex.Review.Id; Check(ex.Message.Contains("random")); }
    File.Delete(box.At("files/doc.txt"));
    await Throws<ReviewRequiredException>(() => second.Engine.SyncAsync(approval: id));
    Check(await Git("--git-dir", remote, "show", "gitdrive:doc.txt") == "safe");
    await Approve(second);
    Check(await Git("--git-dir", remote, "show", "gitdrive:ignore.tmp") == "published");
}

static async Task TestGitSync()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await a.Engine.SyncAsync(); // An empty repository must initialize successfully.
    await File.WriteAllTextAsync(box.At("a-visible/notes.txt"), "version one");
    Directory.CreateDirectory(box.At("a-visible/nested"));
    await File.WriteAllTextAsync(box.At("a-visible/nested/Über こんにちは.txt"), "unicode");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(await File.ReadAllTextAsync(box.At("b-visible/notes.txt")) == "version one");
    Check(await File.ReadAllTextAsync(box.At("b-visible/nested/Über こんにちは.txt")) == "unicode");
    Check(!Directory.Exists(box.At("b-visible/.git")) && !File.Exists(box.At("b-visible/manifest.json")));
    await File.WriteAllTextAsync(box.At("a-visible/notes.txt"), "version two");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(await File.ReadAllTextAsync(box.At("b-visible/notes.txt")) == "version two");
    // Re-adding old content exercises object directories left empty by HEAD pruning.
    await File.WriteAllTextAsync(box.At("a-visible/notes.txt"), "version one");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(await File.ReadAllTextAsync(box.At("b-visible/notes.txt")) == "version one");
    File.Move(box.At("b-visible/nested/Über こんにちは.txt"), box.At("b-visible/renamed.txt"));
    await Approve(b);
    await Approve(a);
    Check(File.Exists(box.At("a-visible/renamed.txt")) && !File.Exists(box.At("a-visible/nested/Über こんにちは.txt")));
    File.Delete(box.At("a-visible/renamed.txt"));
    await Approve(a);
    await Approve(b);
    Check(!File.Exists(box.At("b-visible/renamed.txt")));
    using (var large = File.Create(box.At("a-visible/huge.bin"))) large.SetLength(80_000_001);
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(new FileInfo(box.At("b-visible/huge.bin")).Length == 80_000_001);
    Check(Directory.GetFiles(box.At("b-visible"), "*.bin").Length == 1, "Only the original large file should be visible");
    File.Delete(box.At("b-visible/huge.bin"));
    await Approve(b);
    await Approve(a);
    Check(!File.Exists(box.At("a-visible/huge.bin")));
    await File.WriteAllTextAsync(box.At("a-visible/notes.txt"), "device a");
    await File.WriteAllTextAsync(box.At("b-visible/notes.txt"), "device b");
    await a.Engine.SyncAsync();
    var conflict = await b.Engine.SyncAsync();
    Check(conflict.Conflicts == 1);
    var copy = Directory.GetFiles(box.At("b-visible"), "*conflict*").Single();
    Check(await File.ReadAllTextAsync(copy) == "device b");
    Check(await File.ReadAllTextAsync(box.At("b-visible/notes.txt")) == "device a");
    await a.Engine.SyncAsync();
    Check(Directory.GetFiles(box.At("a-visible"), "*conflict*").Length == 1);
    await Git("-C", box.At("a-state/repository"), "remote", "set-url", "origin", box.At("unavailable.git"));
    await File.WriteAllTextAsync(box.At("a-visible/offline.txt"), "retained offline");
    await Throws<IOException>(() => a.Engine.SyncAsync());
    Check(await File.ReadAllTextAsync(box.At("a-visible/offline.txt")) == "retained offline");
    await Git("-C", box.At("a-state/repository"), "remote", "set-url", "origin", remote);
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    Check(File.Exists(box.At("b-visible/offline.txt")));
    var countBefore = await Git("--git-dir", remote, "rev-list", "--count", "gitdrive");
    await a.Engine.SyncAsync();
    var countAfter = await Git("--git-dir", remote, "rev-list", "--count", "gitdrive");
    Check(countBefore == countAfter, "Idle sync must not create commits");
}
static async Task TestPushRace()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    await File.WriteAllTextAsync(box.At("a-visible/from-a"), "a");
    await File.WriteAllTextAsync(box.At("b-visible/from-b"), "b");
    var racing = new RacingRepository(new GitRepository(box.At("a-state/repository"), remote, "gitdrive"), () => b.Engine.SyncAsync());
    var engine = new SyncEngine(racing, new ObjectStore(box.At("a-state/repository"), box.At("a-state/staging")),
        new LocalWorkspace(box.At("a-visible")), new JsonSyncState(box.At("a-state/baseline.json")));
    await engine.SyncAsync();
    Check(racing.Attempts == 2, "A non-fast-forward rejection must trigger a new merge");
    await b.Engine.SyncAsync();
    Check(File.Exists(box.At("a-visible/from-b")) && File.Exists(box.At("b-visible/from-a")));
}
static async Task TestRecovery()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var a = Device(box, "a", remote);
    using var b = Device(box, "b", remote);
    await File.WriteAllTextAsync(box.At("a-visible/note"), "base");
    await a.Engine.SyncAsync();
    await b.Engine.SyncAsync();
    await File.WriteAllTextAsync(box.At("a-visible/note"), "a edit");
    await File.WriteAllTextAsync(box.At("b-visible/note"), "b edit");
    await a.Engine.SyncAsync();
    var flaky = new FailOnceState(new JsonSyncState(box.At("b-state/baseline.json")));
    var engine = new SyncEngine(new GitRepository(box.At("b-state/repository"), remote, "gitdrive"),
        new ObjectStore(box.At("b-state/repository"), box.At("b-state/staging")), new LocalWorkspace(box.At("b-visible")), flaky);
    await Throws<IOException>(() => engine.SyncAsync());
    await engine.SyncAsync();
    Check(Directory.GetFiles(box.At("b-visible"), "*conflict*").Length == 1);
    Check(await File.ReadAllTextAsync(Directory.GetFiles(box.At("b-visible"), "*conflict*").Single()) == "b edit");
}
static async Task TestRepositoryGuard()
{
    using var box = new TestDirectory();
    var remote = box.At("source.git");
    var seed = box.At("seed");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    await Git("init", "--initial-branch=gitdrive", seed);
    await File.WriteAllTextAsync(box.At("seed/README.md"), "existing source repository");
    await Git("-C", seed, "add", ".");
    await Git("-C", seed, "-c", "user.name=Tests", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false", "commit", "-m", "source");
    await Git("-C", seed, "push", remote, "HEAD:gitdrive");
    var before = await Git("--git-dir", remote, "rev-parse", "gitdrive");
    using (var device = Device(box, "a", remote)) await Throws<InvalidDataException>(() => device.Engine.SyncAsync());
    Check(before == await Git("--git-dir", remote, "rev-parse", "gitdrive"));
    await Throws<IOException>(() =>
    {
        using var rebound = new SyncSession(new(remote, "gitdrive", box.At("other-visible")), box.At("a-state"), true);
        return Task.CompletedTask;
    });
}
static SyncSession Device(TestDirectory box, string name, string remote) => new(new(remote, "gitdrive", box.At(name + "-visible")), box.At(name + "-state"), true);
static async Task TestMissingRoot()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    var profile = new SyncProfile(remote, "gitdrive", box.At("visible") + System.IO.Path.DirectorySeparatorChar);
    using (var session = new SyncSession(profile, box.At("state"), true))
    {
        await session.Engine.SyncAsync();
        Directory.Delete(box.At("visible")); // Empty, explicitly named folder only.
        await Throws<DirectoryNotFoundException>(() => session.Engine.SyncAsync());
    }
    await Throws<DirectoryNotFoundException>(() =>
    {
        using var session = new SyncSession(profile, box.At("state"), true);
        return Task.CompletedTask;
    });
    Check(!Directory.Exists(box.At("visible")), "A missing established folder must not be silently recreated");
}
static async Task TestWatcher()
{
    using var box = new TestDirectory();
    var remote = box.At("remote.git");
    await Git("init", "--bare", "--initial-branch=gitdrive", remote);
    using var device = Device(box, "a", remote);
    var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    await using var worker = new SyncWorker(device.Engine, box.At("a-visible"), TimeSpan.FromMinutes(10));
    worker.StatusChanged += status =>
    {
        if (status.IsError) { first.TrySetException(new IOException(status.Message)); changed.TrySetException(new IOException(status.Message)); }
        else if (status.Result is { Files: 0 }) first.TrySetResult();
        else if (status.Result is { Files: 1 }) changed.TrySetResult();
    };
    worker.Start();
    await first.Task.WaitAsync(TimeSpan.FromSeconds(30));
    await File.WriteAllTextAsync(box.At("a-visible/watched.txt"), "automatic");
    await changed.Task.WaitAsync(TimeSpan.FromSeconds(40));
    using var other = Device(box, "b", remote);
    await other.Engine.SyncAsync();
    Check(await File.ReadAllTextAsync(box.At("b-visible/watched.txt")) == "automatic");
}
static async Task<string> Git(params string[] args)
{
    var info = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in args) info.ArgumentList.Add(argument);
    using var process = Process.Start(info)!;
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    var text = await output;
    if (process.ExitCode != 0) throw new Exception(await error);
    await error;
    return text.Trim();
}

sealed class CallbackContent(Func<string, Task> restore) : IContentStore
{
    public Task<FileEntry> CaptureAsync(string sourcePath, Fingerprint expected, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task RestoreAsync(FileEntry entry, string destination, CancellationToken cancellationToken) => restore(destination);
}
sealed class CodebergHandler : HttpMessageHandler
{
    public Queue<System.Net.HttpStatusCode> Statuses { get; } = new();
    public List<(string, string, string?)> Calls { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization?.Scheme != "Bearer") throw new Exception("Missing Codeberg authorization");
        Calls.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(Statuses.Dequeue()) { Content = new StringContent("{}") };
    }
}

sealed record ProviderCall(string Provider, string[] Arguments, string? Input);
sealed class ScriptedProviderCommands : IProviderCommandRunner
{
    public Queue<ProviderCommandResult> Responses { get; } = new();
    public List<ProviderCall> Calls { get; } = [];
    public Task<ProviderCommandResult> RunAsync(string provider, IReadOnlyList<string> arguments, string? input, bool signingIn, Action<string>? authenticationLine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add(new(provider, arguments.ToArray(), input));
        if (signingIn)
        {
            authenticationLine?.Invoke("! First copy your one-time code: ABCD-1234");
            authenticationLine?.Invoke("other output must not be forwarded");
        }
        return Task.FromResult(Responses.Dequeue());
    }
}
sealed class ImmediateProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
sealed class RacingRepository(ISyncRepository inner, Func<Task> beforeFirstPush) : ISyncRepository
{
    public int Attempts { get; private set; }
    public Task<Manifest> RefreshAsync(CancellationToken cancellationToken) => inner.RefreshAsync(cancellationToken);
    public async Task<bool> PublishAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        if (++Attempts == 1) await beforeFirstPush();
        return await inner.PublishAsync(manifest, cancellationToken);
    }
}
sealed class FailOnceState(ISyncState inner) : ISyncState
{
    private bool fail = true;
    public Task<Manifest> LoadAsync(CancellationToken cancellationToken) => inner.LoadAsync(cancellationToken);
    public Task SaveAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        if (fail) { fail = false; throw new IOException("Simulated interrupted state persistence"); }
        return inner.SaveAsync(manifest, cancellationToken);
    }
}
sealed class TestDirectory : IDisposable
{
    private readonly string parent = System.IO.Path.GetFullPath(System.IO.Path.Combine(Environment.CurrentDirectory, ".tools", "test-runs"));
    public string Path { get; }
    public TestDirectory() { Path = System.IO.Path.Combine(parent, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path); }
    public string At(string relative) => System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
    public void Dispose()
    {
        var target = System.IO.Path.GetFullPath(Path);
        if (!target.StartsWith(parent + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(System.IO.Path.GetFileName(target), "N", out _)) throw new IOException("Unsafe test cleanup path.");
        SafeFileSystem.RejectReparsePoints(target);
        foreach (var entry in Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories))
        {
            SafeFileSystem.RejectReparsePoints(entry);
            if (!Directory.Exists(entry)) File.SetAttributes(entry, FileAttributes.Normal);
        }
        Directory.Delete(target, recursive: true);
    }
}
