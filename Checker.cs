using System.IO; using System.Net; using System.Net.Http; using System.Text.Json;
namespace RokoriPulse;
public enum Outcome { Available, Taken, Invalid, Error }
public record Result(string Name, Outcome Outcome, string Message, DateTime At);

public static class Generator {
  const string V = "aeiou", C = "bcdfghjklmnpqrstvwxyz", L = V + C, D = "0123456789";
  // Pattern letters: C consonant, V vowel, L any letter, D digit; anything else is literal.
  public static string Make(string pattern, int len, string prefix, string suffix) {
    var r = Random.Shared; string body;
    if (string.IsNullOrWhiteSpace(pattern)) body = new string(Enumerable.Range(0, len).Select(_ => L[r.Next(L.Length)]).ToArray());
    else body = string.Concat(pattern.Select(ch => char.ToUpper(ch) switch {
      'C' => C[r.Next(C.Length)], 'V' => V[r.Next(V.Length)], 'L' => L[r.Next(L.Length)], 'D' => D[r.Next(D.Length)], _ => ch }));
    var s = prefix + body + suffix; return s.Length > 20 ? s[..20] : s;
  }
  // Word mix: your word placed at the Start / End / Middle, padded with random letters to the target length.
  public static string Mix(string word, string pos, int len) {
    var r = Random.Shared; word = new string(word.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray()); if (word.Length >= len) return word;
    int fill = len - word.Length; string R(int n) => new string(Enumerable.Range(0, n).Select(_ => L[r.Next(L.Length)]).ToArray());
    if (pos == "End") return R(fill) + word; if (pos == "Middle") { int a = r.Next(fill + 1); return R(a) + word + R(fill - a); } return word + R(fill);
  }
  // Repeats: doubled letters such as aabb / xxyyz.
  public static string Repeats(int len) {
    var r = Random.Shared; var sb = new System.Text.StringBuilder(); int groups = Math.Max(1, len / 2); char prev = ' ';
    for (int g = 0; g < groups; g++) { char c; do c = L[r.Next(L.Length)]; while (c == prev); prev = c; sb.Append(c, g == groups - 1 ? len - sb.Length : 2); }
    return sb.ToString();
  }
  // Leet: swaps letters for look-alike digits (a4 e3 i1 o0 s5 t7), always changing at least one.
  public static string Leet(string w) {
    var r = Random.Shared; var map = new Dictionary<char, char> { ['a'] = '4', ['e'] = '3', ['i'] = '1', ['o'] = '0', ['s'] = '5', ['t'] = '7' }; var cs = w.ToCharArray(); bool any = false;
    for (int i = 0; i < cs.Length; i++) if (map.TryGetValue(cs[i], out var m) && r.Next(10) < 6) { cs[i] = m; any = true; }
    if (!any) for (int i = 0; i < cs.Length; i++) if (map.TryGetValue(cs[i], out var m)) { cs[i] = m; break; }
    return new string(cs);
  }
  // Pronounceable: consonant-vowel syllables, sometimes closed with a consonant.
  public static string Pronounceable(int len, string prefix, string suffix) {
    const string c = "bdfgklmnprstvz", v = "aeiou"; var r = Random.Shared; var sb = new System.Text.StringBuilder();
    while (sb.Length < len) { sb.Append(c[r.Next(c.Length)]).Append(v[r.Next(v.Length)]); if (r.Next(4) == 0) sb.Append(c[r.Next(c.Length)]); }
    var s = prefix + sb.ToString()[..len] + suffix; return s.Length > 20 ? s[..20] : s;
  }
}

public sealed class ApiClient {
  public event Action<TimeSpan>? RateLimited; static long _until;
  static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };
  static ApiClient() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("RokoriPulse/0.1 (unofficial)");
  public async Task<Result> CheckAsync(string name, string birthday, int timeoutSec, int retries, CancellationToken ct) {
    var url = "https://auth.rokori.com/v2/usernames/validate?username=" + Uri.EscapeDataString(name)
            + "&birthday=" + Uri.EscapeDataString(birthday) + "&context=Signup";
    { var g = new DateTime(Interlocked.Read(ref _until)) - DateTime.UtcNow; if (g > TimeSpan.Zero) await Task.Delay(g, ct); } // all workers pause together
    int limited = 0;
    for (int attempt = 0; ; attempt++) {
      try {
        using var tcs = CancellationTokenSource.CreateLinkedTokenSource(ct); tcs.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
        using var resp = await Http.GetAsync(url, tcs.Token);
        if (resp.StatusCode == HttpStatusCode.TooManyRequests) { // never counts as a failure: wait it out, then continue
          var w = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Min(60, 5 * ++limited));
          Interlocked.Exchange(ref _until, Math.Max(Interlocked.Read(ref _until), (DateTime.UtcNow + w).Ticks)); RateLimited?.Invoke(w); await Task.Delay(w, ct); attempt--; continue; }
        if ( (int)resp.StatusCode >= 500) {
          if (attempt >= retries) return new(name, Outcome.Error, $"HTTP {(int)resp.StatusCode}", DateTime.Now);
          var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
          await Task.Delay(wait, ct); continue;
        }
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        int code = doc.RootElement.GetProperty("code").GetInt32();
        string msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
        return new(name, code == 0 ? Outcome.Available : code == 1 ? Outcome.Taken : Outcome.Invalid, msg, DateTime.Now);
      } catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
      catch (Exception ex) when (attempt < retries) { _ = ex; await Task.Delay(TimeSpan.FromSeconds(2 << Math.Min(attempt, 5)), ct); }
      catch (Exception ex) { return new(name, Outcome.Error, ex is JsonException or KeyNotFoundException ? "Unexpected response" : ex is OperationCanceledException ? "Timed out" : "Network error", DateTime.Now); }
    }
  }
}

public static class Words {
  static Dictionary<int, Queue<string>>? _by; static readonly object L = new();
  public static int Count => _by?.Values.Sum(q => q.Count) ?? 0;
  public static void Load() {
    if (_by != null) return; var all = new List<string>();
    using var st = typeof(Words).Assembly.GetManifestResourceStream("words.txt");
    if (st != null) using (var rd = new StreamReader(st)) { string? l; while ((l = rd.ReadLine()) != null) { l = l.Trim().ToLowerInvariant(); if (l.Length is >= 3 and <= 20 && l.All(char.IsAsciiLetter)) all.Add(l); } }
    var r = Random.Shared; _by = all.GroupBy(w => w.Length).ToDictionary(g => g.Key, g => new Queue<string>(g.OrderBy(_ => r.Next())));
  }
  // Range version: picks randomly among the lengths in [min, max] that still have unused words.
  public static string? Next(int min, int max) { lock (L) {
    if (_by == null) return null; var ok = Enumerable.Range(min, Math.Max(1, max - min + 1)).Where(l => _by.GetValueOrDefault(l) is { Count: > 0 }).ToList();
    return ok.Count == 0 ? null : _by[ok[Random.Shared.Next(ok.Count)]].Dequeue(); } }
  public static string? Next(int len) { lock (L) {
    if (_by == null) return null; var q = _by.GetValueOrDefault(len); return q is { Count: > 0 } ? q.Dequeue() : null; } }
}
