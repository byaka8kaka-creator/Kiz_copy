using System.Text;

namespace KizCopy;

public enum Outcome { Empty, Layout, Invalid, Valid }

public sealed class ScanBuffer
{
    readonly StringBuilder text = new();
    bool wrongLayout;
    public bool Active => text.Length > 0;

    public void Add(string chunk, bool english)
    {
        wrongLayout |= !english || chunk.Any(c => c is >= '\u0400' and <= '\u052f');
        // Keep one overflow character so the prefix of a long scan cannot be accepted.
        text.Append(chunk, 0, Math.Min(chunk.Length, 79 - text.Length));
    }

    public void Clear()
    {
        text.Clear();
        wrongLayout = false;
    }

    public (Outcome Status, Mark? Code) Finish(bool english)
    {
        if (!Active) return (Outcome.Empty, null);
        var bad = wrongLayout || !english;
        Mark? code = bad ? null : Mark.Parse(text.ToString());
        Clear();
        return (bad ? Outcome.Layout : code == null ? Outcome.Invalid : Outcome.Valid, code);
    }
}

// Access from the UI thread only. Reserve while queued, start the timer after spooling.
public sealed class PrintGuard
{
    readonly HashSet<string> pending = [];
    readonly Dictionary<string, long> sent = [];

    public bool Reserve(Mark code, long now, int seconds)
    {
        foreach (var key in sent.Where(pair => now - pair.Value >= seconds * 1000L)
                                .Select(pair => pair.Key).ToArray())
            sent.Remove(key);
        return !sent.ContainsKey(code.Payload) && pending.Add(code.Payload);
    }

    public void Sent(Mark code, long now)
    {
        pending.Remove(code.Payload);
        sent[code.Payload] = now;
    }

    public void CancelPending() => pending.Clear();
}
