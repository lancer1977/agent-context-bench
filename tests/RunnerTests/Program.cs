using System.Diagnostics;
using System.Text;
using System.Text.Json;

if (args.Length < 1 || !File.Exists(args[0])) { Console.Error.WriteLine("usage: RunnerTests <cli.dll>"); return 2; }
var dll = Path.GetFullPath(args[0]);
var tmpRoot = Path.Combine(Path.GetTempPath(), "acb-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tmpRoot);
int failures = 0, run = 0;
const string Secret = "SECRETCONTENT";

(int Code, string Out, string Err) Cli(params string[] a)
{
    var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    psi.ArgumentList.Add(dll);
    foreach (var x in a) psi.ArgumentList.Add(x);
    using var p = Process.Start(psi)!;
    var o = p.StandardOutput.ReadToEndAsync();
    var e = p.StandardError.ReadToEndAsync();
    if (!p.WaitForExit(15000)) { p.Kill(); throw new TimeoutException(); }
    return (p.ExitCode, o.Result, e.Result);
}

string NewRoot(params (string Name, byte[] Data)[] files)
{
    var dir = Path.Combine(tmpRoot, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    foreach (var (n, d) in files)
    {
        var f = Path.Combine(dir, n);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllBytes(f, d);
    }
    return dir;
}

byte[] Bytes(int n) => Enumerable.Repeat((byte)'a', n).ToArray();

void Test(string name, Action body)
{
    run++;
    try { body(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
}

void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); }

JsonElement Json(string root, params string[] a)
{
    var r = Cli(new[] { "--root", root }.Concat(a).Append("--json").ToArray());
    Check(r.Code == 0, "exit " + r.Code + " stderr=" + r.Err);
    return JsonDocument.Parse(r.Out).RootElement;
}

void Metrics(JsonElement e, long before, long after, long delta, double? pct)
{
    Check(e.GetProperty("beforeBytes").GetInt64() == before, "beforeBytes " + e.GetProperty("beforeBytes"));
    Check(e.GetProperty("afterBytes").GetInt64() == after, "afterBytes " + e.GetProperty("afterBytes"));
    Check(e.GetProperty("deltaBytes").GetInt64() == delta, "deltaBytes " + e.GetProperty("deltaBytes"));
    var p = e.GetProperty("deltaPercent");
    if (pct is null) Check(p.ValueKind == JsonValueKind.Null, "percent should be null");
    else Check(p.ValueKind == JsonValueKind.Number && Math.Abs(p.GetDouble() - pct.Value) < 1e-9, "percent " + p);
}

void Rejected(string root, params string[] a)
{
    var r = Cli(new[] { "--root", root }.Concat(a).ToArray());
    Check(r.Code == 2, "expected exit 2 got " + r.Code);
    Check(r.Out.Length == 0, "stdout must be empty");
    Check(r.Err.Length > 0, "stderr should explain");
    foreach (var leak in new[] { Secret, "secretfile", root, "outside" })
        Check(!r.Err.Contains(leak, StringComparison.OrdinalIgnoreCase), "error leaked " + leak);
}

Test("unicode, BOM and line endings counted as raw bytes", () =>
{
    var uni = new byte[] { 0x68, 0xC3, 0xA9, 0x6C, 0x6C, 0x6F, 0xE2, 0x9C, 0x93, 0xF0, 0x9F, 0x98, 0x80 }; // h e-acute llo check emoji = 13
    var bom = new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0x62, 0x63 }; // 6
    var eol = Encoding.ASCII.GetBytes("a\r\nb\nc\r"); // 7
    var root = NewRoot(("u.txt", uni), ("b.txt", bom), ("e.txt", eol));
    var j = Json(root, "--before", "policy=u.txt", "--before", "discovery=b.txt", "--before", "task=e.txt");
    Metrics(j.GetProperty("total"), 26, 0, -26, -100);
    Metrics(j.GetProperty("categories").GetProperty("policy"), 13, 0, -13, -100);
    Metrics(j.GetProperty("categories").GetProperty("discovery"), 6, 0, -6, -100);
    Metrics(j.GetProperty("categories").GetProperty("task"), 7, 0, -7, -100);
});

Test("categories, rounding, growth, zero baseline, same path on both sides", () =>
{
    var root = NewRoot(("shared.txt", Bytes(10)), ("r.txt", Bytes(20)), ("t.txt", Bytes(5)), ("n.txt", Bytes(15)), ("g.txt", Bytes(3)));
    var j = Json(root, "--before", "policy=shared.txt", "--before", "discovery=r.txt", "--before", "task=t.txt",
        "--after", "policy=n.txt", "--after", "discovery=shared.txt", "--after", "discovery=g.txt");
    var c = j.GetProperty("categories");
    Metrics(j.GetProperty("total"), 35, 28, -7, -20);
    Metrics(c.GetProperty("policy"), 10, 15, 5, 50);
    Metrics(c.GetProperty("discovery"), 20, 13, -7, -35);
    Metrics(c.GetProperty("task"), 5, 0, -5, -100);
    var g = Json(root, "--before", "policy=g.txt", "--before", "task=t.txt", "--after", "policy=r.txt", "--after", "task=n.txt", "--after", "discovery=shared.txt");
    Metrics(g.GetProperty("total"), 8, 45, 37, 462.5);
    Metrics(g.GetProperty("categories").GetProperty("discovery"), 0, 10, 10, null);
    var third = Json(root, "--before", "policy=g.txt", "--before", "policy=r.txt", "--before", "task=t.txt", "--after", "policy=g.txt", "--after", "task=shared.txt", "--after", "task=n.txt");
    Metrics(third.GetProperty("total"), 28, 28, 0, 0);
    var sign = Json(root, "--before", "policy=n.txt", "--after", "policy=g.txt", "--after", "policy=t.txt");
    Metrics(sign.GetProperty("total"), 15, 8, -7, -46.67);
});

Test("zero files on both sides is valid with null percentages", () =>
{
    var root = NewRoot();
    var j = Json(root);
    Metrics(j.GetProperty("total"), 0, 0, 0, null);
    foreach (var k in new[] { "policy", "discovery", "task" }) Metrics(j.GetProperty("categories").GetProperty(k), 0, 0, 0, null);
});

Test("default human output succeeds without disclosing names or contents", () =>
{
    var root = NewRoot(("secretfile.txt", Encoding.UTF8.GetBytes(Secret)));
    var r = Cli("--root", root, "--before", "policy=secretfile.txt", "--after", "policy=secretfile.txt");
    Check(r.Code == 0 && r.Out.Length > 0 && r.Err.Length == 0, "human exit/streams");
    Check(!r.Out.TrimStart().StartsWith('{'), "human output must not be JSON");
    Check(r.Out.Contains("13"), "human output should show byte count");
    foreach (var leak in new[] { Secret, "secretfile", root }) Check(!r.Out.Contains(leak), "leaked " + leak);
    var j = Cli("--root", root, "--before", "policy=secretfile.txt", "--json");
    foreach (var leak in new[] { Secret, "secretfile", root }) Check(!j.Out.Contains(leak), "json leaked " + leak);
});

Test("duplicate normalized path in one side is rejected", () =>
{
    var root = NewRoot(("secretfile.txt", Bytes(4)));
    Rejected(root, "--before", "policy=secretfile.txt", "--before", "task=./secretfile.txt");
    Rejected(root, "--after", "policy=secretfile.txt", "--after", "policy=sub/../secretfile.txt");
});

Test("malformed UTF-8 is rejected without disclosure", () =>
{
    var root = NewRoot(("secretfile.txt", Encoding.UTF8.GetBytes(Secret).Concat(new byte[] { 0xFF, 0xC3 }).ToArray()));
    Rejected(root, "--before", "policy=secretfile.txt");
});

Test("traversal, absolute, missing and bad category are rejected", () =>
{
    var root = NewRoot(("secretfile.txt", Bytes(4)));
    var outside = NewRoot(("outside.txt", Bytes(4)));
    Rejected(root, "--before", "policy=../" + Path.GetFileName(outside) + "/outside.txt");
    Rejected(root, "--before", "policy=" + Path.Combine(outside, "outside.txt"));
    Rejected(root, "--after", "policy=missing.txt");
    Rejected(root, "--before", "other=secretfile.txt");
    Rejected(Path.Combine(root, "nope"), "--before", "policy=secretfile.txt");
    Rejected(root, "--before", "policy=secretfile.txt", "--bogus");
    var none = Cli("--before", "policy=secretfile.txt");
    Check(none.Code == 2 && none.Out.Length == 0, "missing --root must exit 2");
});

Test("symlinks under root are rejected where supported", () =>
{
    var root = NewRoot(("outside.txt", Bytes(4)));
    var outside = NewRoot(("outside.txt", Encoding.UTF8.GetBytes(Secret)));
    try
    {
        File.CreateSymbolicLink(Path.Combine(root, "secretfile.txt"), Path.Combine(outside, "outside.txt"));
        Directory.CreateSymbolicLink(Path.Combine(root, "linkdir"), outside);
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException) { return; }
    Rejected(root, "--before", "policy=secretfile.txt");
    Rejected(root, "--after", "policy=linkdir/outside.txt");
});

Test("streaming UTF-8 handles split code points and rejects incomplete sequences", () =>
{
    var root = NewRoot(("valid", [.. Bytes(81919), 0xc3, 0xa9]), ("bad", [.. Bytes(81919), 0xc3]));
    Metrics(Json(root, "--before", "policy=valid").GetProperty("total"), 81921, 0, -81921, -100);
    Rejected(root, "--before", "policy=valid", "--after", "task=bad");
});

Test("--help prints usage on stdout and exits 0", () =>
{
    var r = Cli("--help");
    Check(r.Code == 0 && r.Out.Contains("--root") && r.Out.Contains("--before") && r.Out.Contains("--json"), "help content");
});

try { Directory.Delete(tmpRoot, true); } catch { }
Console.WriteLine($"{run - failures}/{run} passed");
return failures == 0 ? 0 : 1;
