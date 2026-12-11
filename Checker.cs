using System.Net; using System.Net.Http; using System.Text.Json;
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
}

public sealed class ApiClient {
  static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(10) };
  static ApiClient() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("RokoriPulse/0.1 (unofficial)");
  public async Task<Result> CheckAsync(string name, string birthday, CancellationToken ct) {
    var url = "https://auth.rokori.com/v2/usernames/validate?username=" + Uri.EscapeDataString(name)
            + "&birthday=" + Uri.EscapeDataString(birthday) + "&context=Signup";
    for (int attempt = 0; ; attempt++) {
      try {
        using var resp = await Http.GetAsync(url, ct);
        if (resp.StatusCode == HttpStatusCode.TooManyRequests || (int)resp.StatusCode >= 500) {
          if (attempt >= 4) return new(name, Outcome.Error, $"HTTP {(int)resp.StatusCode}", DateTime.Now);
          var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
          await Task.Delay(wait, ct); continue;
        }
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        int code = doc.RootElement.GetProperty("code").GetInt32();
        string msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
        return new(name, code == 0 ? Outcome.Available : code == 1 ? Outcome.Taken : Outcome.Invalid, msg, DateTime.Now);
      } catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
      catch (Exception ex) when (attempt < 2) { _ = ex; await Task.Delay(TimeSpan.FromSeconds(2 << attempt), ct); }
      catch (Exception ex) { return new(name, Outcome.Error, ex is JsonException or KeyNotFoundException ? "Unexpected response" : "Network error", DateTime.Now); }
    }
  }
}
