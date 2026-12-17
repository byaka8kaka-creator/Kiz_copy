using KizCopy;
using System.Runtime.CompilerServices;

int checks = 0;
void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? reason = null)
{
    if (!ok) throw new Exception(reason);
    checks++;
}

const string sample = "0100000000000000215TEST193DEMO";
const string prefix = "010000000000000021";
var extended = prefix + "5\"Mt)w91EE1292" + Convert.ToBase64String(Enumerable.Range(0,32).Select(x => (byte)x).ToArray());
var a = Mark.Parse(sample)!;
var b = Mark.Parse(extended)!;
Check(a.Payload == sample.Insert(24, "\x1d"));
Check(b.Payload == extended.Insert(30, "\x1d").Insert(24, "\x1d"));
Check(Mark.Parse(a.Payload)?.Payload == a.Payload);
Check(Mark.Parse(b.Payload)?.Payload == b.Payload);
Check(a.Profile == "КИЗ-30" && b.Profile == "КИЗ-76");
Check(a.Encode().Width == 20);
Check(b.Encode().Width > 20);
foreach (var value in new[] { "", "4600000000000", "https://example.org/", sample[1..],
    sample + " ", sample.Insert(22, "\x1d"), sample.Replace("93","92"), sample.Replace("21","22"),
    sample.Replace("TEST","ТЕСТ"), sample.Replace("000021", "000121"),
    extended.Insert(24, "\x1d"), extended.Replace("92","99"), extended[..^1] + "!" })
    Check(Mark.Parse(value) == null);

var scan = new ScanBuffer();
scan.Add(sample[..5], false);
scan.Add(sample[5..], true);
Check(scan.Finish(true).Status == Outcome.Layout);
scan.Add(sample.Replace("TEST","ТЕСТ"), true);
Check(scan.Finish(true).Status == Outcome.Layout);
scan.Add(sample, true);
Check(scan.Finish(true).Code?.Payload == a.Payload);
Check(scan.Finish(true).Status == Outcome.Empty);
scan.Add(extended + new string('x', 5000), true);
Check(scan.Finish(true).Status == Outcome.Invalid);
scan.Add(sample, true);
scan.Clear();
Check(scan.Finish(true).Status == Outcome.Empty);

var guard = new PrintGuard();
Check(guard.Reserve(a, 0, 3));
Check(!guard.Reserve(a, 5000, 3));
guard.Sent(a, 5001);
Check(guard.Reserve(b, 6000, 3));
Check(!guard.Reserve(Mark.Parse(a.Payload)!, 8000, 3));
Check(guard.Reserve(a, 8001, 3));
guard.CancelPending();
Check(guard.Reserve(b, 8002, 3));

foreach (int dpi in new[] {203,300,600})
{
    var p = new Label().Fit(36, dpi);
    Check(p.Side == 36*p.Pitch && p.Pitch >= 2 && p.Left == p.Top && p.Left >= p.Pitch);
    try { new Label(X: 5).Fit(36, dpi); Check(false); }
    catch (ArgumentException) { checks++; }
}
var saved = new Settings("Printer", new Label(X: -0.5), 300, 3, false, true);
saved.Validate();
Check(System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(saved)) == saved);
foreach (var bad in new[] {saved with {Printer = ""}, saved with {Timeout = 1}, saved with {Seconds = -1}, saved with {Paper = new Label(Size: 30)}})
{
    try { bad.Validate(); Check(false); }
    catch (ArgumentException) { checks++; }
}

var batch = new PrintGuard();
for (int i = 0; i < 100; i++)
{
    var code = Mark.Parse($"{prefix}5{i:D5}93a;+)")!;
    Check(batch.Reserve(code, i, 3));
    Check(code.Encode().Width > 0);
    batch.Sent(code, i);
}

if (args.Length != 0)
{
    int count = 0;
    foreach (var raw in File.ReadLines(args[0]))
    {
        count++;
        var code = Mark.Parse(raw) ?? throw new Exception($"Invalid sample {count}");
        var matrix = code.Encode();
        Check(Mark.Parse(code.Payload)?.Payload == code.Payload);
        if (args.Length < 2) continue;
        var p = new Label().Fit(matrix.Width, 203);
        using var img = File.Create(Path.Combine(args[1], $"{count}.pgm"));
        img.Write("P5\n240 240\n255\n"u8);
        for (int y = 0; y < 240; y++)
            for (int x = 0; x < 240; x++)
                img.WriteByte(x >= p.Left && y >= p.Top && x < p.Left+p.Side && y < p.Top+p.Side
                    && matrix[(x-p.Left)/p.Pitch,(y-p.Top)/p.Pitch] ? (byte)0 : (byte)255);
    }
    Console.WriteLine($"{count} external samples verified");
}
Console.WriteLine($"{checks} checks passed");
